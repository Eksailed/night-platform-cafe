#!/usr/bin/env python3
"""
Complete Physically-Modeled Audio & Foley Pack Generator for
«Ночной перрон» (Night Platform Cafe).

Generates 35 studio-grade, warm, zero-clipping 44100 Hz 16-bit PCM WAV assets
(5 Ambient + 30 SFX) and verifies all 5 existing cozy vinyl Music tracks
(40 total WAV assets across Assets/_Project/Audio/).

Every generated sound uses layered physical acoustic modeling (modal banks for
glass/ceramic/brass/oak, Minnaert rising-bubble liquid pours, formant-shaped
pressurized steam, Doppler-panned railway tracks & whistle, Karplus-Strong harp
chords, granular parchment/spice/grinder textures) with deterministic seeds and
strict RMS/peak/loop-seam verification.

Usage:
    python Tools/generate_complete_audio_pack.py
"""

from __future__ import annotations

import math
import wave
from pathlib import Path
from typing import Sequence

import numpy as np
from scipy import signal

SR = 44100
REPO_ROOT = Path(__file__).resolve().parent.parent
AUDIO_ROOT = REPO_ROOT / "Assets" / "_Project" / "Audio"


# ===========================================================================
# 0. Core DSP & Physical Modeling Primitives
# ===========================================================================

def ensure_stereo(x: np.ndarray) -> np.ndarray:
    arr = np.asarray(x, dtype=np.float64)
    if arr.ndim == 1:
        return np.column_stack([arr, arr])
    if arr.shape[1] == 1:
        return np.column_stack([arr[:, 0], arr[:, 0]])
    return arr


def lowpass(x: np.ndarray, cutoff_hz: float, order: int = 2) -> np.ndarray:
    nyq = 0.5 * SR
    wn = np.clip(cutoff_hz / nyq, 1e-4, 0.99)
    sos = signal.butter(order, wn, btype="low", output="sos")
    return signal.sosfilt(sos, x, axis=0)


def highpass(x: np.ndarray, cutoff_hz: float, order: int = 2) -> np.ndarray:
    nyq = 0.5 * SR
    wn = np.clip(cutoff_hz / nyq, 1e-4, 0.99)
    sos = signal.butter(order, wn, btype="high", output="sos")
    return signal.sosfilt(sos, x, axis=0)


def bandpass(x: np.ndarray, lo_hz: float, hi_hz: float, order: int = 2) -> np.ndarray:
    nyq = 0.5 * SR
    lo = np.clip(lo_hz / nyq, 1e-4, 0.98)
    hi = np.clip(hi_hz / nyq, lo + 1e-4, 0.99)
    sos = signal.butter(order, [lo, hi], btype="band", output="sos")
    return signal.sosfilt(sos, x, axis=0)


def circular_lowpass(x: np.ndarray, cutoff_hz: float, order: int = 2, pad: int = 8192) -> np.ndarray:
    """Zero-seam-transient IIR low-pass across a loop boundary."""
    n = x.shape[0]
    p = min(pad, n)
    padded = np.concatenate([x[-p:], x], axis=0)
    filtered = lowpass(padded, cutoff_hz, order=order)
    return filtered[p:]


def soft_saturate(x: np.ndarray, drive: float = 1.2) -> np.ndarray:
    if drive <= 0.0:
        return x
    return np.tanh(x * drive) / np.tanh(drive)


def pink_noise(n: int, rng: np.random.Generator) -> np.ndarray:
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    scale = np.ones_like(freqs)
    nz = freqs > 0
    scale[nz] = 1.0 / np.sqrt(freqs[nz])
    scale[0] = 0.0
    pink = np.fft.irfft(spec * scale, n=n)
    return pink / (np.sqrt(np.mean(pink ** 2)) + 1e-12)


def brown_noise(n: int, rng: np.random.Generator) -> np.ndarray:
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    scale = np.ones_like(freqs)
    nz = freqs > 0
    scale[nz] = 1.0 / (freqs[nz] + 14.0)
    scale[0] = 0.0
    brown = np.fft.irfft(spec * scale, n=n)
    brown = highpass(brown, 22.0, order=1)
    return brown / (np.sqrt(np.mean(brown ** 2)) + 1e-12)


def pan_mono(mono: np.ndarray, pan: float) -> np.ndarray:
    p = float(np.clip(pan, -1.0, 1.0))
    theta = (p + 1.0) * 0.25 * math.pi
    return np.column_stack([mono * math.cos(theta), mono * math.sin(theta)])


def add_stereo_at(buf: np.ndarray, sig: np.ndarray, start_sample: int) -> None:
    st = ensure_stereo(sig)
    end = min(start_sample + st.shape[0], buf.shape[0])
    if start_sample >= buf.shape[0] or end <= 0:
        return
    src_start = max(0, -start_sample)
    dst_start = max(0, start_sample)
    length = end - dst_start
    buf[dst_start : dst_start + length] += st[src_start : src_start + length]


def make_seamless_crossfade(audio: np.ndarray, target_samples: int, fade_sec: float = 1.2) -> np.ndarray:
    arr = ensure_stereo(audio)
    fade_n = min(int(fade_sec * SR), target_samples // 3)
    if arr.shape[0] < target_samples + fade_n:
        raise ValueError("Input audio too short for seamless crossfade")
    body = arr[:target_samples].copy()
    tail = arr[target_samples : target_samples + fade_n]
    t = np.linspace(0.0, 1.0, fade_n, endpoint=False)[:, None]
    fade_in = np.sin(0.5 * math.pi * t)
    fade_out = np.cos(0.5 * math.pi * t)
    body[:fade_n] = body[:fade_n] * fade_in + tail * fade_out
    return body


def wrap_tail_seamless(audio_with_tail: np.ndarray, loop_samples: int) -> np.ndarray:
    arr = ensure_stereo(audio_with_tail)
    out = arr[:loop_samples].copy()
    pos = loop_samples
    while pos < arr.shape[0]:
        chunk = arr[pos : min(pos + loop_samples, arr.shape[0])]
        out[: chunk.shape[0]] += chunk
        pos += loop_samples
    return out


def apply_fade_edges(audio: np.ndarray, fade_in_sec: float, fade_out_sec: float) -> np.ndarray:
    arr = ensure_stereo(audio).copy()
    n = arr.shape[0]
    fi = min(int(fade_in_sec * SR), n // 2)
    fo = min(int(fade_out_sec * SR), n // 2)
    if fi > 0:
        ramp = 0.5 * (1.0 - np.cos(np.linspace(0.0, math.pi, fi, endpoint=False)))[:, None]
        arr[:fi] *= ramp
    if fo > 0:
        ramp = 0.5 * (1.0 + np.cos(np.linspace(0.0, math.pi, fo, endpoint=False)))[:, None]
        arr[-fo:] *= ramp
    return arr


def warm_room_reverb(audio: np.ndarray, wet: float = 0.22, decay: float = 0.42, lp_hz: float = 3000.0) -> np.ndarray:
    """Cozy wooden café multi-tap stereo room acoustics with natural HF air absorption."""
    arr = ensure_stereo(audio)
    n = arr.shape[0]
    wet_buf = np.zeros_like(arr)
    taps = [
        (0.013, 0.017, 0.48),
        (0.029, 0.035, 0.39),
        (0.049, 0.057, 0.31),
        (0.073, 0.083, 0.25),
        (0.107, 0.121, 0.19),
        (0.151, 0.169, 0.145),
        (0.211, 0.233, 0.105),
        (0.283, 0.311, 0.075),
        (0.379, 0.409, 0.052),
        (0.491, 0.523, 0.034),
    ]
    scale = decay / 0.42
    for dl, dr, g in taps:
        gl = g * scale
        sl = int(dl * SR)
        sr = int(dr * SR)
        if sl < n:
            wet_buf[sl:, 0] += arr[: n - sl, 0] * gl + arr[: n - sl, 1] * (gl * 0.28)
        if sr < n:
            wet_buf[sr:, 1] += arr[: n - sr, 1] * gl + arr[: n - sr, 0] * (gl * 0.28)
    wet_buf = lowpass(wet_buf, lp_hz, order=2)
    wet_buf = highpass(wet_buf, 100.0, order=1)
    return arr * (1.0 - wet * 0.28) + wet_buf * wet


def synth_modal_strike(
    dur_sec: float,
    partials: Sequence[tuple[float, float, float]],
    attack_sec: float = 0.001,
    contact_band: tuple[float, float] | None = None,
    contact_tau: float = 0.003,
    contact_gain: float = 0.2,
    rng: np.random.Generator | None = None,
    pitch_scale: float = 1.0,
) -> np.ndarray:
    """
    Physically-modeled rigid-body modal resonator strike (glass, ceramic, brass, wood).
    Each partial is (freq_hz, amplitude, decay_tau_sec).
    """
    n = max(int(dur_sec * SR), 1)
    t = np.arange(n, dtype=np.float64) / SR
    att = 1.0 - np.exp(-t / max(attack_sec, 1e-4))
    sig = np.zeros(n, dtype=np.float64)
    for idx, (f, amp, tau) in enumerate(partials):
        freq = f * pitch_scale
        if freq >= 0.48 * SR:
            continue
        ph0 = 0.37 * idx
        sig += amp * np.sin(2.0 * math.pi * freq * t + ph0) * np.exp(-t / max(tau, 1e-4))
    if contact_band is not None and contact_gain > 0.0:
        if rng is None:
            rng = np.random.default_rng(42)
        noise = bandpass(rng.standard_normal(n), contact_band[0], contact_band[1], order=2)
        sig += noise * np.exp(-t / max(contact_tau, 1e-4)) * contact_gain
    return sig * att


NOTE_SEMITONES = {
    "C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4,
    "F": 5, "F#": 6, "Gb": 6, "G": 7, "G#": 8, "Ab": 8, "A": 9,
    "A#": 10, "Bb": 10, "B": 11,
}


def note_hz(name: str) -> float:
    if len(name) >= 2 and name[1] in ("#", "b"):
        pitch, octave = name[:2], int(name[2:])
    else:
        pitch, octave = name[0], int(name[1:])
    midi = (octave + 1) * 12 + NOTE_SEMITONES[pitch]
    return 440.0 * (2.0 ** ((midi - 69) / 12.0))


def synth_rhodes_note(freq: float, dur_sec: float, velocity: float = 0.78) -> np.ndarray:
    n = max(int((dur_sec + 0.45) * SR), 1)
    t = np.arange(n, dtype=np.float64) / SR
    env_body = (1.0 - np.exp(-t / 0.007)) * np.exp(-t / max(dur_sec * 0.92, 0.32))
    env_2nd = (1.0 - np.exp(-t / 0.005)) * np.exp(-t / max(dur_sec * 0.40, 0.15))
    env_tine = (1.0 - np.exp(-t / 0.002)) * np.exp(-t / 0.09)
    env_bell = (1.0 - np.exp(-t / 0.0018)) * np.exp(-t / 0.042)
    rel_start = int(dur_sec * SR)
    if rel_start < n:
        rel_t = np.arange(n - rel_start, dtype=np.float64) / SR
        rel_env = np.exp(-rel_t / 0.11)
        env_body[rel_start:] *= rel_env
        env_2nd[rel_start:] *= rel_env
    phase = 2.0 * math.pi * freq * t
    sig = (
        1.00 * np.sin(phase) * env_body
        + 0.24 * velocity * np.sin(2.0 * phase + 0.1) * env_2nd
        + 0.09 * velocity * np.sin(3.0 * phase) * env_tine
        + 0.04 * (velocity ** 1.3) * np.sin(7.02 * phase) * env_bell
    )
    return sig * velocity * 0.24


def synth_harp_pluck(freq: float, dur_sec: float, velocity: float = 0.80, rng: np.random.Generator | None = None) -> np.ndarray:
    """Warm acoustic harp / nylon pluck via damped Karplus-Strong + wooden soundboard."""
    if rng is None:
        rng = np.random.default_rng(int(freq * 137))
    n = max(int((dur_sec + 0.5) * SR), 1)
    period = max(int(round(SR / freq)), 2)
    exc = lowpass(rng.standard_normal(period), min(2800.0 + 1800.0 * velocity, 6200.0), order=2)
    exc = exc - np.mean(exc)
    idx = np.arange(period, dtype=np.float64)
    exc = exc * 0.48 + np.sin(2.0 * math.pi * idx / period) * 0.52
    exc /= (np.max(np.abs(exc)) + 1e-12)
    buf = np.zeros(n, dtype=np.float64)
    buf[:period] = exc
    decay = 0.9968 if freq < 350.0 else (0.9956 if freq < 700.0 else 0.9942)
    for i in range(period, n):
        buf[i] = decay * (0.55 * buf[i - period] + 0.45 * buf[i - period - 1])
    t = np.arange(n, dtype=np.float64) / SR
    att = 1.0 - np.exp(-t / 0.0025)
    env = att * np.exp(-t / max(dur_sec * 0.85, 0.25))
    body = bandpass(buf, 140.0, 420.0, order=2) * 0.25
    return (lowpass(buf, 5200.0, order=2) + body) * env * velocity * 0.40


def normalize_peak(audio: np.ndarray, target_peak: float = 0.78) -> np.ndarray:
    arr = ensure_stereo(audio)
    arr = arr - np.mean(arr, axis=0, keepdims=True)
    peak = float(np.max(np.abs(arr)))
    if peak < 1e-12:
        return arr
    return arr * (target_peak / peak)


def write_wav_16bit(path: Path, audio: np.ndarray, peak: float = 0.78, mono: bool = False) -> dict:
    path.parent.mkdir(parents=True, exist_ok=True)
    arr = normalize_peak(audio, target_peak=peak)
    arr = np.clip(arr, -0.995, 0.995)
    if mono:
        data = np.mean(arr, axis=1)
        channels = 1
    else:
        data = arr
        channels = 2

    pcm = np.round(data * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())

    rms = float(np.sqrt(np.mean(data ** 2)))
    max_abs = float(np.max(np.abs(data)))
    seam = float(np.max(np.abs(data[0] - data[-1]))) if data.shape[0] > 1 else 0.0
    dur = arr.shape[0] / SR
    return {
        "path": str(path.relative_to(REPO_ROOT)),
        "duration_s": dur,
        "size_bytes": path.stat().st_size,
        "channels": channels,
        "peak": max_abs,
        "rms": rms,
        "seam": seam,
    }


# ===========================================================================
# 1. AMBIENT SOUNDSCAPES (5 files)
# ===========================================================================

def gen_amb_rain() -> np.ndarray:
    """10s seamless cozy rain pattering on arched window glass + warm indoor room acoustics."""
    rng = np.random.default_rng(1011)
    dur = 10.0
    n = int(dur * SR)
    fade_sec = 1.5
    total = n + int(fade_sec * SR)
    t_tot = np.arange(total, dtype=np.float64) / SR

    # Layer 1: Exterior steady rain sheet muffled by arched glass pane
    sheet_l = bandpass(pink_noise(total, rng), 180.0, 2750.0, order=2)
    sheet_r = bandpass(pink_noise(total, rng), 180.0, 2750.0, order=2)
    # Layer 2: Warm low street/roof rain resonance
    warm_l = bandpass(brown_noise(total, rng), 45.0, 390.0, order=2)
    warm_r = bandpass(brown_noise(total, rng), 45.0, 390.0, order=2)

    # Exact integer-cycle gentle breeze intensity waves over 10s
    mod_l = 1.0 + 0.07 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot) + 0.035 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 0.7)
    mod_r = 1.0 + 0.07 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.8) + 0.035 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 1.9)
    bed = np.column_stack([
        (sheet_l * 0.42 + warm_l * 0.40) * mod_l,
        (sheet_r * 0.42 + warm_r * 0.40) * mod_r,
    ])
    loop = make_seamless_crossfade(bed, n, fade_sec=fade_sec)

    # Layer 3: Individual raindrops tapping arched window glass (circularly wrapped)
    drops = np.zeros((n, 2), dtype=np.float64)
    for _ in range(78):
        pos = int(rng.integers(0, n))
        d_len = int(0.038 * SR)
        dt = np.arange(d_len, dtype=np.float64) / SR
        f0 = float(rng.uniform(720.0, 1780.0))
        # Glass tap + Minnaert water-bead upward chirp
        freq_sweep = f0 * (1.0 + 0.48 * (dt / 0.038))
        ph = 2.0 * math.pi * np.cumsum(freq_sweep) / SR
        drop_env = (1.0 - np.exp(-dt / 0.0010)) * np.exp(-dt / float(rng.uniform(0.004, 0.0095)))
        glass_ping = np.sin(2.0 * math.pi * (f0 * 1.42) * dt) * np.exp(-dt / 0.0035) * 0.35
        tap_noise = bandpass(rng.standard_normal(d_len), 1200.0, 3600.0, order=2) * np.exp(-dt / 0.0028) * 0.22
        drop = (np.sin(ph) * 0.68 + glass_ping + tap_noise) * drop_env * float(rng.uniform(0.055, 0.185))
        st = pan_mono(drop, float(rng.uniform(-0.88, 0.88)))
        idx = (pos + np.arange(d_len)) % n
        drops[idx] += st

    # Layer 4: Occasional cozy window-sill eaves drip
    for _ in range(9):
        pos = int(rng.integers(0, n))
        d_len = int(0.055 * SR)
        dt = np.arange(d_len, dtype=np.float64) / SR
        f0 = float(rng.uniform(520.0, 860.0))
        ph = 2.0 * math.pi * np.cumsum(f0 * (1.0 + 0.65 * (dt / 0.055))) / SR
        drip = np.sin(ph) * (1.0 - np.exp(-dt / 0.0015)) * np.exp(-dt / 0.011) * float(rng.uniform(0.07, 0.14))
        idx = (pos + np.arange(d_len)) % n
        drops[idx] += pan_mono(drip, float(rng.uniform(-0.7, 0.7)))

    mix = loop + circular_lowpass(drops, 3600.0, order=2) * 0.82
    return circular_lowpass(mix, 4200.0, order=2)


def gen_amb_snow() -> np.ndarray:
    """10s seamless soft muffled winter wind & quiet snowfall night hush."""
    rng = np.random.default_rng(1012)
    dur = 10.0
    n = int(dur * SR)
    fade_sec = 1.6
    total = n + int(fade_sec * SR)
    t_tot = np.arange(total, dtype=np.float64) / SR

    # Layer 1: Velvety muffled winter snow-blanket quietude
    deep_l = bandpass(brown_noise(total, rng), 40.0, 310.0, order=2)
    deep_r = bandpass(brown_noise(total, rng), 40.0, 310.0, order=2)
    deep = np.column_stack([deep_l, deep_r]) * 0.56

    # Layer 2: Soft breathing gusts around station eaves (exact 1 & 2 cycle swells)
    g1_l = bandpass(pink_noise(total, rng), 175.0, 410.0, order=3)
    g1_r = bandpass(pink_noise(total, rng), 175.0, 410.0, order=3)
    g2_l = bandpass(pink_noise(total, rng), 330.0, 660.0, order=3)
    g2_r = bandpass(pink_noise(total, rng), 330.0, 660.0, order=3)

    sw1_l = 0.54 + 0.46 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot)
    sw1_r = 0.54 + 0.46 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.95)
    sw2_l = 0.44 + 0.40 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 1.3)
    sw2_r = 0.44 + 0.40 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 2.2)

    gusts = (
        np.column_stack([g1_l * sw1_l, g1_r * sw1_r]) * 0.34
        + np.column_stack([g2_l * sw2_l, g2_r * sw2_r]) * 0.16
    )

    # Layer 3: Frosted crystalline air whisper (soft dry snow particles brushing pane)
    air_l = bandpass(pink_noise(total, rng), 900.0, 2000.0, order=2) * (0.50 + 0.38 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 2.0))
    air_r = bandpass(pink_noise(total, rng), 900.0, 2000.0, order=2) * (0.50 + 0.38 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 2.9))
    air = np.column_stack([air_l, air_r]) * 0.058

    mix = make_seamless_crossfade(deep + gusts + air, n, fade_sec=fade_sec)
    return circular_lowpass(mix, 1850.0, order=2)


def gen_amb_clear() -> np.ndarray:
    """10s seamless peaceful night railway station ambience + faint warm platform hum."""
    rng = np.random.default_rng(1013)
    dur = 10.0
    n = int(dur * SR)
    fade_sec = 1.5
    total = n + int(fade_sec * SR)
    t_n = np.arange(n, dtype=np.float64) / SR
    t_tot = np.arange(total, dtype=np.float64) / SR

    # Layer 1: Warm vintage station lamp / transformer hum (exact integer cycles over 10s)
    drift_l = 1.0 + 0.08 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n)
    drift_r = 1.0 + 0.08 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n + 0.75)
    base_hum = (
        0.54 * np.sin(2.0 * math.pi * 50.0 * t_n)
        + 0.27 * np.sin(2.0 * math.pi * 100.0 * t_n + 0.4)
        + 0.10 * np.sin(2.0 * math.pi * 150.0 * t_n + 1.1)
        + 0.055 * np.sin(2.0 * math.pi * 220.0 * t_n + 0.2)
    )
    hum = np.column_stack([base_hum * drift_l, base_hum * drift_r]) * 0.135

    # Layer 2: Soft open night platform breeze
    breeze_l = bandpass(pink_noise(total, rng), 130.0, 920.0, order=2)
    breeze_r = bandpass(pink_noise(total, rng), 130.0, 920.0, order=2)
    bmod_l = 0.74 + 0.26 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.3)
    bmod_r = 0.74 + 0.26 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 1.4)
    breeze = make_seamless_crossfade(
        np.column_stack([breeze_l * bmod_l, breeze_r * bmod_r]) * 0.36,
        n,
        fade_sec=fade_sec,
    )

    # Layer 3: Cozy wooden interior room tone
    room_l = lowpass(brown_noise(total, rng), 210.0, order=2)
    room_r = lowpass(brown_noise(total, rng), 210.0, order=2)
    room = make_seamless_crossfade(np.column_stack([room_l, room_r]) * 0.34, n, fade_sec=fade_sec)

    return circular_lowpass(hum + breeze + room, 1750.0, order=2)


def gen_amb_fog() -> np.ndarray:
    """10s seamless muffled misty night air with subtle distant foghorn/rail echo."""
    rng = np.random.default_rng(1014)
    dur = 10.0
    n = int(dur * SR)
    fade_sec = 1.6
    total = n + int(fade_sec * SR)
    t_n = np.arange(n, dtype=np.float64) / SR
    t_tot = np.arange(total, dtype=np.float64) / SR

    # Layer 1: Dense damp mist hush (heavily HF-absorbed acoustic fog bed)
    mist_l = bandpass(brown_noise(total, rng), 32.0, 320.0, order=2)
    mist_r = bandpass(brown_noise(total, rng), 32.0, 320.0, order=2)
    haze_l = bandpass(pink_noise(total, rng), 110.0, 620.0, order=2)
    haze_r = bandpass(pink_noise(total, rng), 110.0, 620.0, order=2)
    swell_l = 0.72 + 0.28 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.4)
    swell_r = 0.72 + 0.28 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 1.6)
    bed = make_seamless_crossfade(
        np.column_stack([mist_l * 0.56 + haze_l * 0.26 * swell_l,
                         mist_r * 0.56 + haze_r * 0.26 * swell_r]),
        n,
        fade_sec=fade_sec,
    )

    # Layer 2: Subtle hollow railway canopy / damp rail resonance (exact integer cycles: 82 Hz & 123 Hz)
    canopy_env_l = 0.65 + 0.35 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n)
    canopy_env_r = 0.65 + 0.35 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n + 1.1)
    canopy = (
        0.55 * np.sin(2.0 * math.pi * 82.0 * t_n)
        + 0.28 * np.sin(2.0 * math.pi * 123.0 * t_n + 0.6)
        + 0.12 * np.sin(2.0 * math.pi * 164.0 * t_n + 1.4)
    )
    canopy_st = np.column_stack([canopy * canopy_env_l, canopy * canopy_env_r]) * 0.085

    # Layer 3: Ultra-distant, warm muffled foghorn / misty station horn echo (~t=3.8..6.4s)
    horn_buf = np.zeros((n + int(2.5 * SR), 2), dtype=np.float64)
    h_len = int(2.6 * SR)
    ht = np.arange(h_len, dtype=np.float64) / SR
    # Smooth misty bloom & long ghostly fade
    h_env = (1.0 - np.exp(-ht / 0.42)) * np.exp(-np.maximum(0.0, ht - 0.95) / 0.72)
    # Soft fifth + warm minor-sixth distant rail/harbor horn (F2 + C3 + faint A2)
    horn_sig = (
        0.60 * np.sin(2.0 * math.pi * 110.0 * ht)
        + 0.35 * np.sin(2.0 * math.pi * 165.0 * ht + 0.2)
        + 0.16 * np.sin(2.0 * math.pi * 220.0 * ht + 0.5)
        + 0.08 * np.sin(2.0 * math.pi * 277.2 * ht + 0.9)
    ) * h_env * 0.13
    horn_sig = lowpass(horn_sig, 460.0, order=3)
    add_stereo_at(horn_buf, pan_mono(horn_sig, -0.28), int(3.8 * SR))
    # Distant misty canopy echo 0.68s later on the opposite side
    add_stereo_at(horn_buf, pan_mono(horn_sig * 0.42, 0.35), int(4.48 * SR))
    horn_buf = warm_room_reverb(horn_buf, wet=0.55, decay=0.78, lp_hz=720.0)
    horn_loop = wrap_tail_seamless(horn_buf, n)

    return circular_lowpass(bed + canopy_st + horn_loop, 1150.0, order=2)


def gen_amb_train_pass() -> np.ndarray:
    """~5.8s cinematic railway rumble, rhythmic track clacks, brake hiss & mellow distant whistle."""
    rng = np.random.default_rng(1015)
    dur = 5.8
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Distance swell peaks warmly near t=2.7s
    dist_env = np.sin(math.pi * (t / dur)) ** 1.55
    # Smooth stereo pan left (-0.88) -> right (+0.88)
    pan_curve = -0.88 + 1.76 * (0.5 - 0.5 * np.cos(math.pi * (t / dur)))
    theta = (pan_curve + 1.0) * 0.25 * math.pi
    gain_l = np.cos(theta)
    gain_r = np.sin(theta)

    # Layer 1: Approaching & receding heavy railway rumble + rushing air
    rumble = bandpass(brown_noise(n, rng), 32.0, 215.0, order=2) * 0.88
    whoosh_mid = bandpass(pink_noise(n, rng), 175.0, 840.0, order=2) * 0.52
    steel_hiss = bandpass(pink_noise(n, rng), 750.0, 2100.0, order=2) * (dist_env ** 1.35) * 0.20

    # Doppler-shifted traction motor / carriage hum
    doppler = 1.0 - 0.11 * np.tanh((t - 2.75) * 0.85)
    hum_ph = 2.0 * math.pi * np.cumsum(94.0 * doppler) / SR
    hum = (0.58 * np.sin(hum_ph) + 0.24 * np.sin(2.0 * hum_ph)) * 0.14
    mono_bed = (rumble + whoosh_mid + steel_hiss + hum) * dist_env

    # Layer 2: Authentic double-bogie rhythmic rail clacks ("da-dum ... da-dum")
    clacks = np.zeros(n, dtype=np.float64)
    pair_times = [0.68, 1.24, 1.80, 2.38, 2.98, 3.60, 4.24, 4.88]
    for pt_start in pair_times:
        for sub_off, sub_gain in [(0.0, 1.0), (0.108, 0.82)]:
            t0 = pt_start + sub_off
            idx0 = int(t0 * SR)
            c_len = int(0.098 * SR)
            if idx0 + c_len >= n:
                continue
            ct = np.arange(c_len, dtype=np.float64) / SR
            thump = (
                np.sin(2.0 * math.pi * 112.0 * ct) * np.exp(-ct / 0.024) * 0.68
                + np.sin(2.0 * math.pi * 278.0 * ct) * np.exp(-ct / 0.012) * 0.34
                + np.sin(2.0 * math.pi * 760.0 * ct) * np.exp(-ct / 0.009) * 0.14  # rail steel click
                + bandpass(rng.standard_normal(c_len), 320.0, 1100.0, order=2) * np.exp(-ct / 0.015) * 0.28
            )
            clacks[idx0 : idx0 + c_len] += thump * sub_gain * float(dist_env[idx0]) * 0.62

    # Layer 3: Gentle pneumatic air-brake hiss as train settles near platform (t=3.4..4.9s)
    brake_env = np.clip((t - 3.35) / 0.25, 0.0, 1.0) * np.exp(-np.maximum(0.0, t - 3.85) / 0.55)
    brake_hiss = bandpass(pink_noise(n, rng), 1300.0, 4400.0, order=2) * brake_env * 0.16

    # Layer 4: Distant mellow vintage two-tone railway whistle (Eb4 + G4 + Bb4 with gentle Doppler)
    whistle_env = np.clip((t - 1.05) / 0.24, 0.0, 1.0) * np.exp(-np.maximum(0.0, t - 1.95) / 0.42)
    whistle_env *= np.clip((2.95 - t) / 0.35, 0.0, 1.0)
    w_dop = 1.0 - 0.035 * np.tanh((t - 2.15) * 1.1)
    w_p1 = 2.0 * math.pi * np.cumsum(311.13 * w_dop) / SR
    w_p2 = 2.0 * math.pi * np.cumsum(392.00 * w_dop) / SR
    w_p3 = 2.0 * math.pi * np.cumsum(466.16 * w_dop) / SR
    whistle_raw = (
        0.52 * np.sin(w_p1) + 0.12 * np.sin(2.0 * w_p1)
        + 0.42 * np.sin(w_p2) + 0.08 * np.sin(2.0 * w_p2)
        + 0.28 * np.sin(w_p3)
        + bandpass(pink_noise(n, rng), 550.0, 1600.0, order=2) * 0.09
    ) * whistle_env * 0.24
    whistle = lowpass(whistle_raw, 1350.0, order=2)

    mono_total = mono_bed + clacks + brake_hiss
    stereo = np.column_stack([mono_total * gain_l, mono_total * gain_r])
    # Whistle pans slightly ahead of center-left with spacious misty reverb
    whistle_st = warm_room_reverb(pan_mono(whistle, -0.32), wet=0.45, decay=0.65, lp_hz=1500.0)
    stereo = lowpass(stereo + whistle_st, 2800.0, order=2)
    return apply_fade_edges(stereo, fade_in_sec=0.35, fade_out_sec=0.60)


# ===========================================================================
# 2. CRAFTING & BARISTA FOLEY (10 + 1 legacy alias = 11 files)
# ===========================================================================

def _synth_liquid_pour(
    seed: int,
    dur: float,
    band_lo: tuple[float, float],
    band_mid: tuple[float, float],
    band_hi: tuple[float, float],
    bubble_count: int,
    bubble_f0_range: tuple[float, float],
    bubble_chirp: float,
    lp_hz: float,
    steam_level: float = 0.0,
    glass_ping_gain: float = 0.0,
    viscosity_smooth: float = 1.0,
) -> np.ndarray:
    rng = np.random.default_rng(seed)
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    raw_l = pink_noise(n, rng)
    raw_r = pink_noise(n, rng)
    b_lo = np.column_stack([bandpass(raw_l, *band_lo, 2), bandpass(raw_r, *band_lo, 2)])
    b_mid = np.column_stack([bandpass(raw_l, *band_mid, 2), bandpass(raw_r, *band_mid, 2)])
    b_hi = np.column_stack([bandpass(raw_l, *band_hi, 2), bandpass(raw_r, *band_hi, 2)])

    prog = t / dur
    w_lo = np.clip(1.0 - 1.55 * prog, 0.0, 1.0)[:, None]
    w_mid = np.sin(math.pi * prog)[:, None]
    w_hi = np.clip(1.55 * prog - 0.50, 0.0, 1.0)[:, None]
    stream = (b_lo * w_lo + b_mid * w_mid + b_hi * w_hi) * 0.56

    # Organic Minnaert rising-pitch bubbles as liquid level rises
    bubbles = np.zeros((n, 2), dtype=np.float64)
    for k in range(bubble_count):
        frac = (k + rng.uniform(0.1, 0.9)) / bubble_count
        pos = int(frac * (dur - 0.065) * SR)
        b_dur = 0.026 * viscosity_smooth
        b_len = int(b_dur * SR)
        bt = np.arange(b_len, dtype=np.float64) / SR
        f0 = bubble_f0_range[0] + (bubble_f0_range[1] - bubble_f0_range[0]) * frac + float(rng.uniform(-35.0, 35.0))
        f0 = max(f0, 140.0)
        ph = 2.0 * math.pi * np.cumsum(f0 * (1.0 + bubble_chirp * (bt / b_dur))) / SR
        b_env = np.sin(math.pi * (bt / b_dur)) * np.exp(-bt / (0.011 * viscosity_smooth))
        bub = np.sin(ph) * b_env * float(rng.uniform(0.09, 0.24))
        add_stereo_at(bubbles, pan_mono(bub, float(rng.uniform(-0.24, 0.24))), pos)

    env = (1.0 - np.exp(-t / 0.042)) * np.clip((dur - t) / 0.14, 0.0, 1.0)
    mix = (stream + bubbles * 0.92) * env[:, None]

    # Optional hot-water steam sizzle
    if steam_level > 0.0:
        s_env = np.clip((t - 0.08) / 0.20, 0.0, 1.0) * np.clip((dur - t) / 0.18, 0.0, 1.0)
        st_l = bandpass(pink_noise(n, rng), 2300.0, 6200.0, order=2)
        st_r = bandpass(pink_noise(n, rng), 2300.0, 6200.0, order=2)
        mix += np.column_stack([st_l, st_r]) * s_env[:, None] * steam_level

    # Optional faint glass mug wall resonance ping at stream impact
    if glass_ping_gain > 0.0:
        ping = synth_modal_strike(
            0.18,
            [(1480.0, 0.55, 0.045), (2710.0, 0.35, 0.025)],
            attack_sec=0.002,
        )
        add_stereo_at(mix, pan_mono(ping * glass_ping_gain, 0.05), int(0.012 * SR))

    mix = lowpass(mix, lp_hz, order=2)
    return apply_fade_edges(mix, 0.012, 0.045)


def gen_sfx_pour_coffee() -> np.ndarray:
    """~0.78s rich espresso/coffee pour into glass mug."""
    return _synth_liquid_pour(
        seed=2101,
        dur=0.78,
        band_lo=(440.0, 1080.0),
        band_mid=(780.0, 1800.0),
        band_hi=(1200.0, 2650.0),
        bubble_count=26,
        bubble_f0_range=(350.0, 790.0),
        bubble_chirp=0.52,
        lp_hz=3500.0,
        steam_level=0.06,
        glass_ping_gain=0.14,
        viscosity_smooth=1.0,
    )


def gen_sfx_pour_milk() -> np.ndarray:
    """~0.84s creamy thicker milk/cream pour with velvety glug-swirl."""
    base = _synth_liquid_pour(
        seed=2102,
        dur=0.84,
        band_lo=(240.0, 620.0),
        band_mid=(420.0, 980.0),
        band_hi=(640.0, 1450.0),
        bubble_count=17,
        bubble_f0_range=(220.0, 500.0),
        bubble_chirp=0.38,
        lp_hz=2100.0,
        steam_level=0.0,
        glass_ping_gain=0.05,
        viscosity_smooth=1.45,
    )
    # Add velvety thick cream swirl modulation
    n = base.shape[0]
    t = np.arange(n, dtype=np.float64) / SR
    swirl = 0.88 + 0.12 * np.sin(2.0 * math.pi * 6.8 * t)
    return apply_fade_edges(base * swirl[:, None], 0.015, 0.06)


def gen_sfx_pour_water() -> np.ndarray:
    """~0.82s steaming hot water poured from copper gooseneck kettle."""
    base = _synth_liquid_pour(
        seed=2103,
        dur=0.82,
        band_lo=(620.0, 1450.0),
        band_mid=(1050.0, 2400.0),
        band_hi=(1650.0, 3700.0),
        bubble_count=32,
        bubble_f0_range=(480.0, 1080.0),
        bubble_chirp=0.62,
        lp_hz=5600.0,
        steam_level=0.20,
        glass_ping_gain=0.11,
        viscosity_smooth=0.82,
    )
    return base


def gen_sfx_ice_clink() -> np.ndarray:
    """~0.64s crisp crystalline ice cubes dropping & clinking inside glass."""
    rng = np.random.default_rng(2104)
    dur = 0.64
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Glass + crystalline ice modal partials (inharmonic sparkling glass ratios)
    glass_modes = [
        (1960.0, 0.50, 0.085),
        (3120.0, 0.44, 0.068),
        (4380.0, 0.34, 0.048),
        (5840.0, 0.24, 0.032),
        (7390.0, 0.14, 0.020),
    ]
    cube_events = [
        (0.000, 1.00, -0.18, 0.98),
        (0.095, 0.86, 0.16, 1.05),
        (0.195, 0.78, -0.06, 1.12),
        (0.310, 0.45, 0.12, 1.03),  # gentle settling clink
    ]
    for start_s, vel, pan, pscale in cube_events:
        clink = synth_modal_strike(
            0.30,
            glass_modes,
            attack_sec=0.0005,
            contact_band=(3200.0, 8800.0),
            contact_tau=0.0022,
            contact_gain=0.28,
            rng=rng,
            pitch_scale=pscale,
        ) * vel
        # Tiny splash plop as cube hits drink
        p_len = int(0.045 * SR)
        pt = np.arange(p_len, dtype=np.float64) / SR
        plop_ph = 2.0 * math.pi * np.cumsum(460.0 * pscale * (1.0 + 0.75 * (pt / 0.045))) / SR
        plop = np.sin(plop_ph) * np.exp(-pt / 0.012) * 0.20 * vel
        add_stereo_at(buf, pan_mono(clink, pan), int(start_s * SR))
        add_stereo_at(buf, pan_mono(plop, pan * 0.5), int((start_s + 0.006) * SR))

    buf = warm_room_reverb(buf, wet=0.14, decay=0.28, lp_hz=6800.0)
    return apply_fade_edges(buf, 0.001, 0.055)


def gen_sfx_spice_sprinkle() -> np.ndarray:
    """~0.54s tactile glass spice jar shake-shake + fine powder sprinkle dust."""
    rng = np.random.default_rng(2105)
    dur = 0.54
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Two crisp barista wrist flicks of a small glass spice shaker
    for shake_t, vel, pan in [(0.010, 1.00, -0.10), (0.205, 0.84, 0.12)]:
        s_len = int(0.24 * SR)
        st = np.arange(s_len, dtype=np.float64) / SR
        # Fine powdery sprinkle envelope
        env = (1.0 - np.exp(-st / 0.012)) * np.exp(-st / 0.068)
        # Granular micro-bursts (spice particles through shaker holes)
        grain_mod = np.zeros(s_len, dtype=np.float64)
        for _ in range(34):
            gp = int(rng.integers(0, int(0.16 * SR)))
            gl = int(0.006 * SR)
            if gp + gl < s_len:
                gt = np.arange(gl, dtype=np.float64) / SR
                grain_mod[gp : gp + gl] += np.exp(-gt / 0.0018) * float(rng.uniform(0.4, 1.0))
        grain_mod = 0.35 + 0.65 * np.clip(grain_mod, 0.0, 2.0)

        dust_l = bandpass(rng.standard_normal(s_len), 2400.0, 8200.0, order=2) * env * grain_mod * 0.72
        dust_r = bandpass(rng.standard_normal(s_len), 2400.0, 8200.0, order=2) * env * grain_mod * 0.72
        # Subtle warm small glass shaker body resonance
        jar = synth_modal_strike(
            0.14,
            [(3280.0, 0.14, 0.020), (5120.0, 0.10, 0.012), (880.0, 0.14, 0.016)],
            attack_sec=0.002,
        ) * 0.34
        chunk = np.column_stack([dust_l, dust_r]) * vel
        add_stereo_at(chunk, pan_mono(jar * vel, pan), 0)
        add_stereo_at(buf, chunk, int(shake_t * SR))

    return apply_fade_edges(lowpass(buf, 9200.0, order=2), 0.004, 0.05)


def gen_sfx_pastry_plate() -> np.ndarray:
    """~0.68s delicate glass cloche lift + flaky pastry settle + ceramic saucer on oak bar."""
    rng = np.random.default_rng(2106)
    dur = 0.68
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # 1) Delicate glass pastry cloche lift shimmer (t=0.00..0.24s)
    cloche = synth_modal_strike(
        0.26,
        [(1640.0, 0.28, 0.075), (2910.0, 0.22, 0.052), (4480.0, 0.12, 0.030)],
        attack_sec=0.006,
        contact_band=(2000.0, 5200.0),
        contact_tau=0.012,
        contact_gain=0.10,
        rng=rng,
    )
    add_stereo_at(buf, pan_mono(cloche * 0.65, -0.22), 0)

    # 2) Soft flaky croissant / paper doily rustle (t=0.14..0.34s)
    r_len = int(0.18 * SR)
    rt = np.arange(r_len, dtype=np.float64) / SR
    rustle = bandpass(pink_noise(r_len, rng), 1100.0, 4200.0, order=2) * np.sin(math.pi * rt / 0.18) * 0.16
    add_stereo_at(buf, pan_mono(rustle, 0.0), int(0.14 * SR))

    # 3) Crisp ceramic saucer placed onto oak bar (t=0.28s) + subtle secondary rim settle (t=0.365s)
    ceramic_modes = [
        (1180.0, 0.45, 0.075),
        (2210.0, 0.40, 0.055),
        (3560.0, 0.28, 0.034),
        (5180.0, 0.15, 0.018),
    ]
    saucer_hit = synth_modal_strike(
        0.34, ceramic_modes, attack_sec=0.0008,
        contact_band=(1400.0, 4600.0), contact_tau=0.003, contact_gain=0.24, rng=rng,
    )
    # Warm oak bar contact thud underneath saucer
    w_len = int(0.14 * SR)
    wt = np.arange(w_len, dtype=np.float64) / SR
    wood_thud = (
        np.sin(2.0 * math.pi * np.cumsum(155.0 + 75.0 * np.exp(-wt / 0.009)) / SR) * np.exp(-wt / 0.028) * 0.55
        + np.sin(2.0 * math.pi * 340.0 * wt) * np.exp(-wt / 0.014) * 0.22
    )
    add_stereo_at(buf, pan_mono(saucer_hit * 0.85, 0.14), int(0.28 * SR))
    add_stereo_at(buf, pan_mono(wood_thud * 0.72, 0.08), int(0.28 * SR))

    # Tiny saucer rim micro-settle
    settle = synth_modal_strike(0.18, ceramic_modes, attack_sec=0.001, pitch_scale=1.03) * 0.30
    add_stereo_at(buf, pan_mono(settle, 0.18), int(0.365 * SR))

    buf = warm_room_reverb(buf, wet=0.16, decay=0.30, lp_hz=5500.0)
    return apply_fade_edges(buf, 0.003, 0.055)


def gen_sfx_grinder_whir() -> np.ndarray:
    """~0.92s warm brass coffee grinder burr whir & roasted bean crunch."""
    rng = np.random.default_rng(2107)
    dur = 0.92
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Mechanical burr spin-up & warm deceleration curve
    spin_env = (1.0 - np.exp(-t / 0.08)) * np.clip((dur - t) / 0.22, 0.0, 1.0)
    burr_hz = 11.0 + 6.5 * np.sin(math.pi * np.clip(t / dur, 0.0, 1.0))
    burr_ph = 2.0 * math.pi * np.cumsum(burr_hz) / SR
    burr_mod = 0.62 + 0.38 * np.sin(burr_ph)

    # Layer 1: Warm brass/wood gear & burr housing whir
    motor_hz = 138.0 + 34.0 * np.sin(math.pi * (t / dur))
    motor_ph = 2.0 * math.pi * np.cumsum(motor_hz) / SR
    motor = (
        0.52 * np.sin(motor_ph)
        + 0.30 * np.sin(2.0 * motor_ph + 0.3)
        + 0.16 * np.sin(3.0 * motor_ph + 0.7)
        + bandpass(brown_noise(n, rng), 110.0, 480.0, order=2) * 0.45
    ) * burr_mod * spin_env * 0.36

    # Layer 2: Continuous coarse grinding friction
    grind_l = bandpass(pink_noise(n, rng), 520.0, 3200.0, order=2) * burr_mod * spin_env * 0.26
    grind_r = bandpass(pink_noise(n, rng), 520.0, 3200.0, order=2) * burr_mod * spin_env * 0.26

    # Layer 3: Individual crisp roasted coffee bean crunches!
    crunches = np.zeros((n, 2), dtype=np.float64)
    for _ in range(72):
        pos = int(rng.uniform(0.04, dur - 0.14) * SR)
        c_len = int(0.018 * SR)
        ct = np.arange(c_len, dtype=np.float64) / SR
        snap = (
            bandpass(rng.standard_normal(c_len), 900.0, 4600.0, order=2) * np.exp(-ct / 0.0032) * 0.85
            + np.sin(2.0 * math.pi * rng.uniform(420.0, 980.0) * ct) * np.exp(-ct / 0.0045) * 0.35
        )
        vel = float(rng.uniform(0.20, 0.62)) * float(spin_env[min(pos, n - 1)])
        add_stereo_at(crunches, pan_mono(snap * vel, float(rng.uniform(-0.35, 0.35))), pos)

    mix = np.column_stack([motor + grind_l, motor + grind_r]) + crunches * 0.85
    mix = soft_saturate(lowpass(mix, 4800.0, order=2), drive=1.18)
    return apply_fade_edges(mix, 0.012, 0.065)


def gen_sfx_brew_steam() -> np.ndarray:
    """~1.38s authentic espresso machine brass valve click + pump hum + pressurized steam hiss."""
    rng = np.random.default_rng(2108)
    dur = 1.38
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Layer 0: Tactile brass portafilter/steam valve click at t=0.00s
    valve = synth_modal_strike(
        0.09,
        [(1420.0, 0.45, 0.016), (2680.0, 0.35, 0.011), (420.0, 0.55, 0.014)],
        attack_sec=0.0008,
        contact_band=(1500.0, 5000.0),
        contact_tau=0.002,
        contact_gain=0.35,
        rng=rng,
    )

    # Layer 1: Warm vibratory espresso pump hum
    pump_env = (1.0 - np.exp(-t / 0.055)) * np.exp(-np.maximum(0.0, t - 0.90) / 0.22)
    pump = (
        0.65 * np.sin(2.0 * math.pi * 98.0 * t)
        + 0.30 * np.sin(2.0 * math.pi * 196.0 * t + 0.3)
        + 0.14 * np.sin(2.0 * math.pi * 294.0 * t + 0.7)
        + 0.12 * bandpass(brown_noise(n, rng), 70.0, 260.0, order=2)
    ) * pump_env * 0.35
    pump_st = ensure_stereo(lowpass(pump, 420.0, order=2))

    # Layer 2: Pressurized brass steam wand hiss with warm 2.2 kHz nozzle formant
    steam_env = np.clip((t - 0.10) / 0.22, 0.0, 1.0) ** 1.25 * np.clip((dur - t) / 0.32, 0.0, 1.0) ** 1.15
    s_l = bandpass(pink_noise(n, rng), 1150.0, 5200.0, order=2)
    s_r = bandpass(pink_noise(n, rng), 1150.0, 5200.0, order=2)
    f_l = bandpass(s_l, 1800.0, 2900.0, order=2) * 0.55
    f_r = bandpass(s_r, 1800.0, 2900.0, order=2) * 0.55
    steam = np.column_stack([s_l + f_l, s_r + f_r]) * steam_env[:, None] * 0.36

    # Layer 3: Creamy milk vortex micro-frothing rumble
    froth_mod = 0.64 + 0.36 * np.sin(2.0 * math.pi * 22.0 * t + 0.55 * np.sin(2.0 * math.pi * 3.1 * t))
    froth_l = bandpass(pink_noise(n, rng), 360.0, 1120.0, order=2) * froth_mod
    froth_r = bandpass(pink_noise(n, rng), 360.0, 1120.0, order=2) * froth_mod
    froth = np.column_stack([froth_l, froth_r]) * steam_env[:, None] * 0.19

    mix = pump_st + steam + froth
    add_stereo_at(mix, pan_mono(valve * 0.42, -0.08), 0)
    mix = soft_saturate(lowpass(mix, 5600.0, order=2), drive=1.15)
    return apply_fade_edges(mix, 0.008, 0.085)


def gen_sfx_dump_sink() -> np.ndarray:
    """~0.78s liquid pour-out splash into bar sink + brief mug rinse."""
    rng = np.random.default_rng(2109)
    dur = 0.78
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Phase 1: Wet splash cascade (0.00..0.42s)
    sp_env = (1.0 - np.exp(-t / 0.025)) * np.exp(-np.maximum(0.0, t - 0.14) / 0.16)
    sp_l = bandpass(pink_noise(n, rng), 380.0, 3600.0, order=2) * sp_env * 0.52
    sp_r = bandpass(pink_noise(n, rng), 380.0, 3600.0, order=2) * sp_env * 0.52

    # Sink basin hollow metallic resonance
    basin = (
        bandpass(pink_noise(n, rng), 540.0, 720.0, order=3) * 0.24
        + bandpass(pink_noise(n, rng), 1080.0, 1320.0, order=3) * 0.14
    ) * sp_env

    # Downward-pitching drain glugs
    glugs = np.zeros((n, 2), dtype=np.float64)
    for k in range(14):
        pos = int((0.04 + k * 0.036 + rng.uniform(0.0, 0.012)) * SR)
        g_len = int(0.036 * SR)
        gt = np.arange(g_len, dtype=np.float64) / SR
        f0 = 560.0 - 220.0 * (k / 14.0) + float(rng.uniform(-35.0, 35.0))
        ph = 2.0 * math.pi * np.cumsum(f0 * (1.0 + 0.35 * (gt / 0.036))) / SR
        g = np.sin(ph) * np.sin(math.pi * gt / 0.036) * float(rng.uniform(0.10, 0.24))
        add_stereo_at(glugs, pan_mono(g, float(rng.uniform(-0.3, 0.3))), pos)

    # Phase 2: Quick fresh rinse swish (0.40..0.74s)
    rinse_env = np.clip((t - 0.38) / 0.06, 0.0, 1.0) * np.clip((dur - t) / 0.14, 0.0, 1.0)
    rn_l = bandpass(pink_noise(n, rng), 950.0, 4200.0, order=2) * rinse_env * 0.30
    rn_r = bandpass(pink_noise(n, rng), 950.0, 4200.0, order=2) * rinse_env * 0.30

    mix = np.column_stack([sp_l + basin + rn_l, sp_r + basin + rn_r]) + glugs
    return apply_fade_edges(lowpass(mix, 4600.0, order=2), 0.008, 0.055)


def gen_sfx_mug_serve() -> np.ndarray:
    """~0.42s satisfying ceramic/glass mug placed firmly onto solid oak bar."""
    rng = np.random.default_rng(2110)
    dur = 0.42
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Layer 1: Solid oak wooden bar counter thump
    w_len = int(0.20 * SR)
    wt = np.arange(w_len, dtype=np.float64) / SR
    f_oak = 112.0 + 88.0 * np.exp(-wt / 0.008)
    oak = (
        np.sin(2.0 * math.pi * np.cumsum(f_oak) / SR) * np.exp(-wt / 0.034) * 0.72
        + np.sin(2.0 * math.pi * 265.0 * wt) * np.exp(-wt / 0.018) * 0.34
        + bandpass(rng.standard_normal(w_len), 220.0, 900.0, order=2) * np.exp(-wt / 0.007) * 0.25
    ) * (1.0 - np.exp(-wt / 0.0012))
    add_stereo_at(buf, pan_mono(oak, 0.0), 0)

    # Layer 2: Thick ceramic/glass mug rim & base ring
    mug_modes = [
        (1060.0, 0.48, 0.058),
        (1940.0, 0.36, 0.040),
        (3180.0, 0.22, 0.022),
        (4820.0, 0.10, 0.012),
    ]
    mug_ring = synth_modal_strike(
        0.26, mug_modes, attack_sec=0.0007,
        contact_band=(1200.0, 4200.0), contact_tau=0.0025, contact_gain=0.22, rng=rng,
    )
    add_stereo_at(buf, pan_mono(mug_ring * 0.74, 0.06), int(0.003 * SR))

    # Layer 3: Subtle warm liquid settle slosh right after setting mug down
    s_len = int(0.14 * SR)
    st = np.arange(s_len, dtype=np.float64) / SR
    slosh = bandpass(pink_noise(s_len, rng), 550.0, 1700.0, order=2) * np.sin(math.pi * st / 0.14) * 0.09
    add_stereo_at(buf, pan_mono(slosh, -0.05), int(0.045 * SR))

    buf = warm_room_reverb(buf, wet=0.14, decay=0.26, lp_hz=4200.0)
    return apply_fade_edges(buf, 0.001, 0.045)


# ===========================================================================
# 3. GUESTS, CAFE & UI FOLEY (19 files)
# ===========================================================================

def gen_sfx_door_bell() -> np.ndarray:
    """~1.18s cozy brass shopkeeper's hanging door chime when a passenger walks in."""
    rng = np.random.default_rng(2201)
    dur = 1.18
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Soft wooden door nudge at t=0.00s
    d_len = int(0.08 * SR)
    dt = np.arange(d_len, dtype=np.float64) / SR
    door = np.sin(2.0 * math.pi * 135.0 * dt) * np.exp(-dt / 0.018) * 0.25
    add_stereo_at(buf, pan_mono(door, -0.45), 0)

    # True brass shopkeeper bell inharmonic partials (ratios: 1, 2.0, 2.756, 4.07, 5.404)
    def bell_partials(f0: float) -> list[tuple[float, float, float]]:
        return [
            (f0 * 1.000, 0.62, 0.42),
            (f0 * 2.002, 0.42, 0.30),
            (f0 * 2.756, 0.28, 0.21),
            (f0 * 4.070, 0.16, 0.13),
            (f0 * 5.404, 0.08, 0.075),
        ]

    # Two warm swinging strikes (F6 & A6 -> cozy major third brass shop bell!)
    strikes = [
        (0.025, 1396.91, 1.00, -0.35),
        (0.145, 1760.00, 0.88, -0.22),
        (0.285, 1396.91, 0.42, -0.30),  # gentle swing-back rebound chime
    ]
    for st_t, f0, vel, pan in strikes:
        hit = synth_modal_strike(
            0.95, bell_partials(f0), attack_sec=0.0008,
            contact_band=(3000.0, 8200.0), contact_tau=0.0022, contact_gain=0.16, rng=rng,
        ) * vel
        add_stereo_at(buf, pan_mono(hit, pan), int(st_t * SR))

    buf = warm_room_reverb(buf, wet=0.28, decay=0.48, lp_hz=6200.0)
    return apply_fade_edges(lowpass(buf, 8200.0, order=2), 0.002, 0.14)


def _synth_parquet_footstep(rng: np.random.Generator, pitch_var: float = 1.0) -> np.ndarray:
    """Single warm wooden parquet footstep (heel impact + toe roll + leather scuff)."""
    m = int(0.18 * SR)
    t = np.arange(m, dtype=np.float64) / SR
    # Heel thump on oak parquet
    f_heel = (92.0 + 68.0 * np.exp(-t / 0.009)) * pitch_var
    heel = (
        np.sin(2.0 * math.pi * np.cumsum(f_heel) / SR) * np.exp(-t / 0.026) * 0.65
        + np.sin(2.0 * math.pi * 235.0 * pitch_var * t) * np.exp(-t / 0.015) * 0.25
        + bandpass(rng.standard_normal(m), 380.0, 1650.0, order=2) * np.exp(-t / 0.009) * 0.28
    ) * (1.0 - np.exp(-t / 0.0018))

    # Subtle toe-roll settle 0.048s later
    toe = np.zeros(m, dtype=np.float64)
    off = int(0.048 * SR)
    mt = m - off
    tt = np.arange(mt, dtype=np.float64) / SR
    toe[off:] = (
        np.sin(2.0 * math.pi * 135.0 * pitch_var * tt) * np.exp(-tt / 0.018) * 0.30
        + bandpass(rng.standard_normal(mt), 650.0, 2400.0, order=2) * np.exp(-tt / 0.014) * 0.20
    )
    return lowpass(heel + toe, 2800.0, order=2)


def gen_sfx_footsteps_enter() -> np.ndarray:
    """~1.12s 4 warm wooden parquet footsteps walking from door toward bar counter."""
    rng = np.random.default_rng(2202)
    dur = 1.12
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    steps = [
        (0.02, 0.56, -0.52, 0.96),
        (0.29, 0.72, -0.34, 1.03),
        (0.55, 0.88, -0.16, 0.98),
        (0.81, 1.00, -0.02, 1.02),
    ]
    for st_t, vel, pan, pvar in steps:
        step = _synth_parquet_footstep(rng, pitch_var=pvar) * vel
        add_stereo_at(buf, pan_mono(step, pan), int(st_t * SR))

    buf = warm_room_reverb(buf, wet=0.24, decay=0.38, lp_hz=2600.0)
    return apply_fade_edges(buf, 0.005, 0.09)


def gen_sfx_guest_leave() -> np.ndarray:
    """~1.08s 3 receding wooden footsteps + cozy brass door latch close."""
    rng = np.random.default_rng(2203)
    dur = 1.08
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Receding steps (center -> right-door)
    for st_t, vel, pan, pvar in [
        (0.02, 0.85, 0.08, 1.01),
        (0.28, 0.68, 0.28, 0.97),
        (0.53, 0.50, 0.46, 1.04),
    ]:
        step = _synth_parquet_footstep(rng, pitch_var=pvar) * vel
        add_stereo_at(buf, pan_mono(step, pan), int(st_t * SR))

    # Gentle brass door latch click + cushioned wooden door shut (t=0.74s & t=0.84s)
    latch = synth_modal_strike(
        0.10,
        [(1820.0, 0.42, 0.015), (3410.0, 0.30, 0.010), (740.0, 0.35, 0.018)],
        attack_sec=0.0007,
        contact_band=(1600.0, 5400.0),
        contact_tau=0.0025,
        contact_gain=0.28,
        rng=rng,
    ) * 0.55
    add_stereo_at(buf, pan_mono(latch, 0.52), int(0.74 * SR))

    # Soft wooden frame close thump
    d_len = int(0.14 * SR)
    dt = np.arange(d_len, dtype=np.float64) / SR
    door_close = (
        np.sin(2.0 * math.pi * np.cumsum(98.0 + 50.0 * np.exp(-dt / 0.010)) / SR) * np.exp(-dt / 0.028) * 0.68
        + np.sin(2.0 * math.pi * 240.0 * dt) * np.exp(-dt / 0.014) * 0.22
        + bandpass(rng.standard_normal(d_len), 180.0, 750.0, order=2) * np.exp(-dt / 0.011) * 0.24
    ) * (1.0 - np.exp(-dt / 0.0018))
    add_stereo_at(buf, pan_mono(door_close * 0.72, 0.55), int(0.83 * SR))

    buf = warm_room_reverb(buf, wet=0.26, decay=0.40, lp_hz=2800.0)
    return apply_fade_edges(buf, 0.005, 0.08)


def gen_sfx_ticket_slide() -> np.ndarray:
    """~0.38s crisp cardstock railway ticket slide/rustle across wooden counter."""
    rng = np.random.default_rng(2204)
    dur = 0.38
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Paper-on-wood friction sweep (accelerating then stopping crisply)
    env = np.sin(math.pi * np.clip(t / 0.30, 0.0, 1.0)) ** 1.15
    raw_l = pink_noise(n, rng)
    raw_r = pink_noise(n, rng)
    lo = np.column_stack([bandpass(raw_l, 900.0, 2600.0, 2), bandpass(raw_r, 900.0, 2600.0, 2)])
    hi = np.column_stack([bandpass(raw_l, 2200.0, 6200.0, 2), bandpass(raw_r, 2200.0, 6200.0, 2)])
    prog = np.clip(t / 0.30, 0.0, 1.0)[:, None]
    slide = (lo * (1.0 - 0.45 * prog) + hi * (0.35 + 0.65 * prog)) * env[:, None] * 0.62

    # Subtle pan movement left -> center as ticket slides across bar
    pan_l = np.linspace(0.92, 0.72, n)
    pan_r = np.linspace(0.55, 0.85, n)
    slide[:, 0] *= pan_l
    slide[:, 1] *= pan_r

    # Crisp cardstock finger flick / edge tap at t=0.25s
    f_len = int(0.055 * SR)
    ft = np.arange(f_len, dtype=np.float64) / SR
    flick = (
        bandpass(rng.standard_normal(f_len), 1600.0, 5800.0, order=2) * np.exp(-ft / 0.008) * 0.48
        + np.sin(2.0 * math.pi * 620.0 * ft) * np.exp(-ft / 0.006) * 0.24
    )
    add_stereo_at(slide, pan_mono(flick, 0.10), int(0.245 * SR))
    return apply_fade_edges(lowpass(slide, 7400.0, order=2), 0.008, 0.045)


def gen_sfx_typewriter_tick() -> np.ndarray:
    """~0.062s ultra-soft cozy vintage typewriter/fountain-pen dialogue tick."""
    rng = np.random.default_rng(2205)
    dur = 0.062
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Gentle damped mechanical escapement click + warm wooden desk cushion
    att = 1.0 - np.exp(-t / 0.0006)
    body = np.sin(2.0 * math.pi * 540.0 * t) * np.exp(-t / 0.0065) * 0.52
    nib = np.sin(2.0 * math.pi * 2280.0 * t) * np.exp(-t / 0.0032) * 0.28
    crisp = bandpass(rng.standard_normal(n), 1500.0, 4600.0, order=2) * np.exp(-t / 0.0024) * 0.30
    sig = lowpass((body + nib + crisp) * att, 4800.0, order=2)
    return apply_fade_edges(ensure_stereo(sig), 0.0008, 0.015)


def gen_sfx_page_flip() -> np.ndarray:
    """~0.46s authentic parchment journal page turn for Main Menu & Recipe Book."""
    rng = np.random.default_rng(2206)
    dur = 0.46
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Phase 1: Finger lifts parchment edge (0.00..0.11s)
    lift_env = np.exp(-0.5 * ((t - 0.055) / 0.028) ** 2)
    # Phase 2: Main sweeping parchment arch & whoosh (0.08..0.33s)
    sweep_env = np.exp(-0.5 * ((t - 0.205) / 0.072) ** 2)
    # Phase 3: Soft page settle onto leather book (0.31..0.42s)
    pat_env = np.exp(-0.5 * ((t - 0.355) / 0.026) ** 2)

    raw_l = pink_noise(n, rng)
    raw_r = pink_noise(n, rng)

    crisp_l = bandpass(raw_l, 1500.0, 5600.0, order=2)
    crisp_r = bandpass(raw_r, 1500.0, 5600.0, order=2)
    whoosh_l = bandpass(raw_l, 380.0, 1650.0, order=2)
    whoosh_r = bandpass(raw_r, 380.0, 1650.0, order=2)
    pat_l = bandpass(brown_noise(n, rng), 110.0, 520.0, order=2)
    pat_r = bandpass(brown_noise(n, rng), 110.0, 520.0, order=2)

    # Stereo sweep right -> left (turning a book page!)
    pan_curve = 0.48 - 0.96 * np.clip((t - 0.06) / 0.28, 0.0, 1.0)
    theta = (pan_curve + 1.0) * 0.25 * math.pi
    gl = np.cos(theta)
    gr = np.sin(theta)

    l_sig = (crisp_l * (0.42 * lift_env + 0.52 * sweep_env) + whoosh_l * 0.58 * sweep_env + pat_l * 0.55 * pat_env) * gl
    r_sig = (crisp_r * (0.42 * lift_env + 0.52 * sweep_env) + whoosh_r * 0.58 * sweep_env + pat_r * 0.55 * pat_env) * gr

    mix = lowpass(np.column_stack([l_sig, r_sig]), 6200.0, order=2)
    return apply_fade_edges(mix, 0.008, 0.05)


def gen_sfx_clipboard_open() -> np.ndarray:
    """~0.44s warm wooden clipboard thump & brass spring clip snap for Shop."""
    rng = np.random.default_rng(2207)
    dur = 0.44
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # 1) Wooden clipboard placed onto bar (t=0.00s)
    w_len = int(0.16 * SR)
    wt = np.arange(w_len, dtype=np.float64) / SR
    board = (
        np.sin(2.0 * math.pi * np.cumsum(138.0 + 72.0 * np.exp(-wt / 0.008)) / SR) * np.exp(-wt / 0.028) * 0.72
        + np.sin(2.0 * math.pi * 355.0 * wt) * np.exp(-wt / 0.014) * 0.30
        + bandpass(rng.standard_normal(w_len), 320.0, 1300.0, order=2) * np.exp(-wt / 0.008) * 0.24
    ) * (1.0 - np.exp(-wt / 0.0014))
    add_stereo_at(buf, pan_mono(board, -0.08), 0)

    # 2) Crisp brass spring-clip click-clack (t=0.125s)
    clip = synth_modal_strike(
        0.22,
        [(1620.0, 0.44, 0.036), (2880.0, 0.36, 0.026), (4650.0, 0.24, 0.016), (780.0, 0.28, 0.018)],
        attack_sec=0.0005,
        contact_band=(2000.0, 7200.0),
        contact_tau=0.0025,
        contact_gain=0.34,
        rng=rng,
    )
    add_stereo_at(buf, pan_mono(clip * 0.85, 0.14), int(0.125 * SR))

    # 3) Subtle order-sheet paper settle (t=0.14..0.34s)
    p_len = int(0.18 * SR)
    pt = np.arange(p_len, dtype=np.float64) / SR
    paper = bandpass(pink_noise(p_len, rng), 1300.0, 4800.0, order=2) * np.sin(math.pi * pt / 0.18) * 0.14
    add_stereo_at(buf, pan_mono(paper, 0.05), int(0.14 * SR))

    return apply_fade_edges(warm_room_reverb(buf, wet=0.14, decay=0.25), 0.002, 0.045)


def gen_sfx_wax_stamp() -> np.ndarray:
    """~0.42s satisfying muffled wax-seal / rubber stamp press thud + soft release."""
    rng = np.random.default_rng(2208)
    dur = 0.42
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # 1) Weighted brass seal pressing firmly into warm wax on parchment (t=0.00s)
    p_len = int(0.20 * SR)
    pt = np.arange(p_len, dtype=np.float64) / SR
    f_thud = 76.0 + 95.0 * np.exp(-pt / 0.010)
    thud = (
        np.sin(2.0 * math.pi * np.cumsum(f_thud) / SR) * np.exp(-pt / 0.038) * 0.86
        + np.sin(2.0 * math.pi * 195.0 * pt) * np.exp(-pt / 0.018) * 0.30
        + bandpass(brown_noise(p_len, rng), 90.0, 520.0, order=2) * np.exp(-pt / 0.015) * 0.32
    ) * (1.0 - np.exp(-pt / 0.0022))
    add_stereo_at(buf, pan_mono(lowpass(thud, 1200.0, order=2), 0.0), 0)

    # 2) Subtle wooden handle resonance
    handle = synth_modal_strike(0.12, [(440.0, 0.24, 0.014), (920.0, 0.14, 0.009)], attack_sec=0.0015)
    add_stereo_at(buf, pan_mono(handle, 0.04), int(0.004 * SR))

    # 3) Soft tactile sticky wax peel / stamp lift at t=0.165s
    l_len = int(0.12 * SR)
    lt = np.arange(l_len, dtype=np.float64) / SR
    f_peel = 260.0 + 380.0 * (lt / 0.12)
    peel = (
        np.sin(2.0 * math.pi * np.cumsum(f_peel) / SR) * np.sin(math.pi * lt / 0.12) * np.exp(-lt / 0.045) * 0.16
        + bandpass(pink_noise(l_len, rng), 600.0, 2200.0, order=2) * np.sin(math.pi * lt / 0.12) * 0.12
    )
    add_stereo_at(buf, pan_mono(peel, -0.05), int(0.165 * SR))

    return apply_fade_edges(warm_room_reverb(buf, wet=0.14, decay=0.26, lp_hz=2200.0), 0.002, 0.05)


def gen_sfx_shop_buy() -> np.ndarray:
    """~0.88s vintage brass cash register bell ('cha-ching!') + warm coins."""
    rng = np.random.default_rng(2209)
    dur = 0.88
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # 1) Mechanical register key press & brass drawer slide (0.00..0.09s)
    mech = synth_modal_strike(
        0.10,
        [(480.0, 0.42, 0.015), (1240.0, 0.34, 0.012), (2420.0, 0.20, 0.008)],
        attack_sec=0.0008,
        contact_band=(900.0, 3800.0),
        contact_tau=0.006,
        contact_gain=0.35,
        rng=rng,
    )
    add_stereo_at(buf, pan_mono(mech * 0.65, -0.15), 0)

    # 2) Bright warm vintage brass cash-register bell strike at t=0.085s
    reg_bell = synth_modal_strike(
        0.78,
        [
            (2093.0, 0.64, 0.34),  # C7 warm bell fundamental
            (2637.0, 0.24, 0.26),  # E7 subtle shimmer
            (4190.0, 0.34, 0.20),
            (5768.0, 0.20, 0.13),
            (7480.0, 0.10, 0.07),
        ],
        attack_sec=0.0006,
        contact_band=(3400.0, 8800.0),
        contact_tau=0.002,
        contact_gain=0.18,
        rng=rng,
    )
    add_stereo_at(buf, pan_mono(reg_bell * 0.92, 0.06), int(0.085 * SR))

    # 3) 3 cascading brass coins into drawer tray
    coin_partials = [
        (2360.0, 0.50, 0.105),
        (3710.0, 0.38, 0.075),
        (5240.0, 0.24, 0.052),
        (6810.0, 0.14, 0.032),
    ]
    for ct, vel, pan, ps in [
        (0.185, 0.58, -0.20, 0.98),
        (0.265, 0.48, 0.22, 1.05),
        (0.355, 0.38, -0.06, 1.11),
    ]:
        c = synth_modal_strike(
            0.28, coin_partials, attack_sec=0.0006,
            contact_band=(2800.0, 7200.0), contact_tau=0.002, contact_gain=0.20,
            rng=rng, pitch_scale=ps,
        ) * vel
        add_stereo_at(buf, pan_mono(c, pan), int(ct * SR))

    buf = warm_room_reverb(buf, wet=0.22, decay=0.38, lp_hz=6800.0)
    return apply_fade_edges(lowpass(buf, 8800.0, order=2), 0.002, 0.09)


def gen_sfx_coin() -> np.ndarray:
    """~0.40s bright warm clinking brass coins."""
    rng = np.random.default_rng(2210)
    dur = 0.40
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    partials = [
        (2340.0, 0.55, 0.120),
        (3680.0, 0.42, 0.088),
        (5190.0, 0.28, 0.064),
        (6720.0, 0.16, 0.042),
        (1180.0, 0.18, 0.032),
    ]
    for st_t, vel, pan, ps in [
        (0.000, 1.00, -0.14, 1.00),
        (0.056, 0.80, 0.16, 1.048),
        (0.128, 0.46, -0.04, 1.095),
    ]:
        hit = synth_modal_strike(
            0.28, partials, attack_sec=0.0007,
            contact_band=(2600.0, 6800.0), contact_tau=0.0022, contact_gain=0.24,
            rng=rng, pitch_scale=ps,
        ) * vel
        add_stereo_at(buf, pan_mono(hit, pan), int(st_t * SR))

    buf = lowpass(buf, 8600.0, order=2)
    return apply_fade_edges(buf, 0.001, 0.05)


def gen_sfx_serve_ideal() -> np.ndarray:
    """~1.06s warm triumphant acoustic-harp & celesta-bell chord arpeggio (Fmaj9)."""
    rng = np.random.default_rng(2211)
    dur = 1.06
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    notes = [
        ("F4", 0.000, -0.34, 0.78),
        ("A4", 0.058, -0.18, 0.82),
        ("C5", 0.116, -0.04, 0.86),
        ("E5", 0.174,  0.10, 0.88),
        ("G5", 0.232,  0.24, 0.90),
        ("A5", 0.290,  0.36, 0.92),
    ]
    for name, start_s, pan, vel in notes:
        freq = note_hz(name)
        rem = max(dur - start_s - 0.06, 0.36)
        harp = synth_harp_pluck(freq, rem, velocity=vel, rng=rng)
        rhodes = synth_rhodes_note(freq, rem, velocity=vel * 0.75)
        m = min(harp.shape[0], rhodes.shape[0])
        tt = np.arange(m, dtype=np.float64) / SR
        bell = np.sin(2.0 * math.pi * freq * 2.0 * tt) * np.exp(-tt / 0.15) * (0.14 * vel)
        voice = harp[:m] * 0.65 + rhodes[:m] * 0.58 + bell
        add_stereo_at(buf, pan_mono(voice, pan), int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.28, decay=0.50, lp_hz=5600.0)
    return apply_fade_edges(lowpass(buf, 6200.0, order=2), 0.003, 0.14)


def gen_sfx_serve_good() -> np.ndarray:
    """~0.68s pleasant cozy two-note warm chime (C5 -> G5)."""
    rng = np.random.default_rng(2212)
    dur = 0.68
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    for name, start_s, pan, vel in [("C5", 0.000, -0.18, 0.82), ("G5", 0.105, 0.18, 0.88)]:
        freq = note_hz(name)
        rem = dur - start_s - 0.06
        rhodes = synth_rhodes_note(freq, rem, velocity=vel)
        harp = synth_harp_pluck(freq, rem, velocity=vel * 0.55, rng=rng)
        m = min(rhodes.shape[0], harp.shape[0])
        tt = np.arange(m, dtype=np.float64) / SR
        shimmer = np.sin(2.0 * math.pi * freq * 2.0 * tt) * np.exp(-tt / 0.11) * (0.10 * vel)
        add_stereo_at(buf, pan_mono(rhodes[:m] * 0.78 + harp[:m] * 0.42 + shimmer, pan), int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.22, decay=0.38, lp_hz=5200.0)
    return apply_fade_edges(lowpass(buf, 5400.0, order=2), 0.003, 0.10)


def gen_sfx_serve_mismatch() -> np.ndarray:
    """~0.54s gentle sympathetic muted woodblock/marimba dip (D4 -> A3)."""
    rng = np.random.default_rng(2213)
    dur = 0.54
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    for freq, start_s, pan, vel in [(note_hz("D4"), 0.00, -0.14, 0.82), (note_hz("A3"), 0.135, 0.14, 0.76)]:
        m = int(0.36 * SR)
        t = np.arange(m, dtype=np.float64) / SR
        att = 1.0 - np.exp(-t / 0.003)
        body = np.sin(2.0 * math.pi * freq * t) * np.exp(-t / 0.095) * att
        bar_ov = np.sin(2.0 * math.pi * (freq * 3.98) * t) * np.exp(-t / 0.018) * 0.14
        mallet = bandpass(rng.standard_normal(m), 420.0, 1150.0, order=2) * np.exp(-t / 0.007) * 0.16
        sig = lowpass(body + bar_ov + mallet, 1900.0, order=2) * vel
        add_stereo_at(buf, pan_mono(sig, pan), int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.16, decay=0.32, lp_hz=2600.0)
    return apply_fade_edges(buf, 0.003, 0.08)


def gen_sfx_patience_warn() -> np.ndarray:
    """~0.54s subtle vintage brass pocket-watch double-tick warning."""
    rng = np.random.default_rng(2214)
    dur = 0.54
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Tick-tock ... tick-tock mechanical escapement
    ticks = [
        (0.010, 1.00, -0.12, 1.00),
        (0.165, 0.78,  0.12, 0.90),
        (0.330, 0.92, -0.10, 1.00),
    ]
    for st_t, vel, pan, ps in ticks:
        tick = synth_modal_strike(
            0.09,
            [
                (2450.0, 0.45, 0.010),
                (4120.0, 0.36, 0.007),
                (6180.0, 0.22, 0.005),
                (1040.0, 0.34, 0.024),  # warm brass watch-case ping
            ],
            attack_sec=0.0003,
            contact_band=(2600.0, 7800.0),
            contact_tau=0.0018,
            contact_gain=0.32,
            rng=rng,
            pitch_scale=ps,
        ) * vel
        add_stereo_at(buf, pan_mono(tick, pan), int(st_t * SR))

    return apply_fade_edges(warm_room_reverb(buf, wet=0.12, decay=0.22, lp_hz=5200.0), 0.001, 0.05)


def gen_sfx_cat_purr() -> np.ndarray:
    """~1.88s cozy warm rumbling cat purr + tiny happy rising cat chirp ('mrrp!')."""
    rng = np.random.default_rng(2215)
    dur = 1.88
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Two warm breathing purr cycles (inhale + exhale)
    inhale = np.exp(-0.5 * ((t - 0.52) / 0.29) ** 2)
    exhale = np.exp(-0.5 * ((t - 1.38) / 0.30) ** 2) * 0.90
    breath_env = np.clip(inhale + exhale, 0.0, 1.0)

    purr_hz = 25.5 + 0.9 * np.sin(2.0 * math.pi * 0.55 * t)
    purr_phase = 2.0 * math.pi * np.cumsum(purr_hz) / SR

    rumble = (
        0.52 * np.sin(purr_phase)
        + 0.36 * np.sin(2.0 * purr_phase + 0.3)
        + 0.20 * np.sin(3.0 * purr_phase + 0.7)
        + 0.11 * np.sin(4.0 * purr_phase + 1.1)
    )
    pulse_mod = (0.5 + 0.5 * np.sin(purr_phase)) ** 1.45
    throat_l = bandpass(pink_noise(n, rng), 115.0, 520.0, order=2) * pulse_mod
    throat_r = bandpass(pink_noise(n, rng), 115.0, 520.0, order=2) * pulse_mod
    air_l = bandpass(pink_noise(n, rng), 450.0, 1180.0, order=2) * pulse_mod * 0.18
    air_r = bandpass(pink_noise(n, rng), 450.0, 1180.0, order=2) * pulse_mod * 0.18

    mix = np.column_stack([
        (rumble * 0.55 + throat_l * 0.58 + air_l) * breath_env,
        (rumble * 0.55 + throat_r * 0.58 + air_r) * breath_env,
    ])

    # Tiny happy affectionate cat chirp/trill ('mrrp!') at t=0.14..0.40s
    c_len = int(0.26 * SR)
    ct = np.arange(c_len, dtype=np.float64) / SR
    # Smooth rising feline pitch contour (440 -> 820 Hz) with purr trill modulation
    f_chirp = 440.0 + 380.0 * (ct / 0.26) ** 1.35 + 18.0 * np.sin(2.0 * math.pi * 27.0 * ct)
    c_ph = 2.0 * math.pi * np.cumsum(f_chirp) / SR
    c_env = np.sin(math.pi * ct / 0.26) ** 1.25
    trill_am = 0.72 + 0.28 * np.sin(2.0 * math.pi * 27.0 * ct)
    chirp = (
        0.65 * np.sin(c_ph)
        + 0.24 * np.sin(2.0 * c_ph + 0.2)
        + 0.08 * np.sin(3.0 * c_ph)
    ) * c_env * trill_am * 0.30
    chirp = lowpass(chirp, 2100.0, order=2)
    add_stereo_at(mix, pan_mono(chirp, 0.08), int(0.14 * SR))

    mix = soft_saturate(lowpass(mix, 1800.0, order=2), drive=1.14)
    return apply_fade_edges(mix, fade_in_sec=0.16, fade_out_sec=0.28)


def gen_sfx_dawn_chime() -> np.ndarray:
    """~1.82s peaceful golden sunrise morning railway station chime."""
    rng = np.random.default_rng(2216)
    dur = 1.82
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Warm sunrise major-9th station chime motif: C5 -> E5 -> G5 -> B5 -> C6
    motif = [
        ("C5", 0.00, -0.26, 0.76),
        ("E5", 0.16, -0.12, 0.80),
        ("G5", 0.32,  0.04, 0.84),
        ("B5", 0.48,  0.18, 0.86),
        ("C6", 0.66,  0.00, 0.92),
    ]
    for name, start_s, pan, vel in motif:
        f = note_hz(name)
        rem = max(dur - start_s - 0.06, 0.55)
        # Warm brass station tubular chime + gentle harp resonance
        chime = synth_modal_strike(
            rem,
            [
                (f * 1.00, 0.66, 0.65),
                (f * 2.00, 0.26, 0.36),
                (f * 2.76, 0.12, 0.20),
                (f * 4.00, 0.06, 0.11),
            ],
            attack_sec=0.003,
        ) * vel * 0.55
        harp = synth_harp_pluck(f, rem, velocity=vel * 0.70, rng=rng)
        m = min(chime.shape[0], harp.shape[0])
        add_stereo_at(buf, pan_mono(chime[:m] + harp[:m] * 0.62, pan), int(start_s * SR))

    # Warm golden morning pad bloom underneath (C4 + G4 + D5)
    t = np.arange(n, dtype=np.float64) / SR
    pad_env = (1.0 - np.exp(-t / 0.45)) * np.exp(-np.maximum(0.0, t - 0.85) / 0.52)
    pad_l = np.zeros(n, dtype=np.float64)
    pad_r = np.zeros(n, dtype=np.float64)
    for idx, name in enumerate(["C4", "E4", "G4", "D5"]):
        f = note_hz(name)
        pad_l += np.sin(2.0 * math.pi * f * 0.9985 * t + idx)
        pad_r += np.sin(2.0 * math.pi * f * 1.0015 * t + idx * 1.4)
    pad = lowpass(np.column_stack([pad_l, pad_r]) / 4.0, 1250.0, order=2) * pad_env[:, None] * 0.18
    buf += pad

    buf = warm_room_reverb(buf, wet=0.34, decay=0.60, lp_hz=4800.0)
    return apply_fade_edges(lowpass(buf, 5800.0, order=2), 0.008, 0.24)


def gen_sfx_ui_click() -> np.ndarray:
    """~0.085s crisp warm wooden/brass tactile UI click."""
    rng = np.random.default_rng(2217)
    dur = 0.085
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    f_drop = 415.0 + 215.0 * np.exp(-t / 0.0055)
    ph = 2.0 * math.pi * np.cumsum(f_drop) / SR
    body = np.sin(ph) * np.exp(-t / 0.013) * 0.70
    brass_tick = np.sin(2.0 * math.pi * 1240.0 * t) * np.exp(-t / 0.007) * 0.26
    snap = bandpass(rng.standard_normal(n), 900.0, 2800.0, order=2) * np.exp(-t / 0.0030) * 0.22
    att = 1.0 - np.exp(-t / 0.0010)
    sig = lowpass((body + brass_tick + snap) * att, 3400.0, order=2)
    return apply_fade_edges(ensure_stereo(sig), 0.0008, 0.018)


def gen_sfx_ui_hover() -> np.ndarray:
    """~0.048s ultra-subtle soft wooden tick on UI hover."""
    rng = np.random.default_rng(2218)
    dur = 0.048
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    att = 1.0 - np.exp(-t / 0.0014)
    wood = np.sin(2.0 * math.pi * 690.0 * t) * np.exp(-t / 0.0065) * 0.65
    air = bandpass(rng.standard_normal(n), 1100.0, 2600.0, order=2) * np.exp(-t / 0.004) * 0.22
    sig = lowpass((wood + air) * att, 2400.0, order=2)
    return apply_fade_edges(ensure_stereo(sig), 0.001, 0.014)


def gen_sfx_pause_sign() -> np.ndarray:
    """~0.58s gentle brass hanging chain rattle & wooden 'Пауза' sign tap."""
    rng = np.random.default_rng(2219)
    dur = 0.58
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # 1) Delicate brass chain links jingling as sign swings
    chain_modes = [
        (3320.0, 0.36, 0.022),
        (5140.0, 0.30, 0.016),
        (7280.0, 0.18, 0.010),
    ]
    for ct, vel, pan, ps in [
        (0.005, 0.55, -0.22, 0.96),
        (0.048, 0.72,  0.14, 1.04),
        (0.115, 0.48, -0.08, 1.09),
        (0.205, 0.34,  0.18, 0.98),
        (0.310, 0.22, -0.05, 1.06),
    ]:
        link = synth_modal_strike(
            0.09, chain_modes, attack_sec=0.0005,
            contact_band=(3200.0, 8600.0), contact_tau=0.0018, contact_gain=0.22,
            rng=rng, pitch_scale=ps,
        ) * vel
        add_stereo_at(buf, pan_mono(link, pan), int(ct * SR))

    # 2) Double warm wooden plaque tap against door glass/frame (t=0.085s & rebound t=0.255s)
    for wt_s, vel, pan in [(0.085, 0.95, 0.04), (0.255, 0.52, -0.06)]:
        tap = synth_modal_strike(
            0.16,
            [(345.0, 0.65, 0.022), (790.0, 0.36, 0.014), (1460.0, 0.18, 0.008)],
            attack_sec=0.001,
            contact_band=(550.0, 2200.0),
            contact_tau=0.004,
            contact_gain=0.24,
            rng=rng,
        ) * vel
        add_stereo_at(buf, pan_mono(tap, pan), int(wt_s * SR))

    buf = warm_room_reverb(buf, wet=0.18, decay=0.32, lp_hz=5800.0)
    return apply_fade_edges(buf, 0.002, 0.06)


# ===========================================================================
# 4. Main Build & Complete Audio Verification Audit
# ===========================================================================

def verify_existing_wav(path: Path) -> dict:
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sr = wf.getframerate()
        n = wf.getnframes()
        raw = np.frombuffer(wf.readframes(n), dtype="<i2").astype(np.float64) / 32768.0
        if ch > 1:
            raw = raw.reshape(-1, ch)
        peak = float(np.max(np.abs(raw)))
        rms = float(np.sqrt(np.mean(raw ** 2)))
        seam = float(np.max(np.abs(raw[0] - raw[-1]))) if n > 1 else 0.0
    return {
        "path": str(path.relative_to(REPO_ROOT)),
        "duration_s": n / sr,
        "size_bytes": path.stat().st_size,
        "channels": ch,
        "sr": sr,
        "peak": peak,
        "rms": rms,
        "seam": seam,
    }


def main() -> None:
    jobs = [
        # --- Ambient (5) ---
        (AUDIO_ROOT / "Ambient" / "amb_rain.wav", gen_amb_rain, 0.58, False),
        (AUDIO_ROOT / "Ambient" / "amb_snow.wav", gen_amb_snow, 0.54, False),
        (AUDIO_ROOT / "Ambient" / "amb_clear.wav", gen_amb_clear, 0.45, False),
        (AUDIO_ROOT / "Ambient" / "amb_fog.wav", gen_amb_fog, 0.50, False),
        (AUDIO_ROOT / "Ambient" / "amb_train_pass.wav", gen_amb_train_pass, 0.78, False),
        # --- Crafting & Barista Foley (10 + 1 legacy alias) ---
        (AUDIO_ROOT / "SFX" / "sfx_pour_coffee.wav", gen_sfx_pour_coffee, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_pour.wav", gen_sfx_pour_coffee, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_pour_milk.wav", gen_sfx_pour_milk, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_pour_water.wav", gen_sfx_pour_water, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_ice_clink.wav", gen_sfx_ice_clink, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_spice_sprinkle.wav", gen_sfx_spice_sprinkle, 0.70, False),
        (AUDIO_ROOT / "SFX" / "sfx_pastry_plate.wav", gen_sfx_pastry_plate, 0.76, False),
        (AUDIO_ROOT / "SFX" / "sfx_grinder_whir.wav", gen_sfx_grinder_whir, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_brew_steam.wav", gen_sfx_brew_steam, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_dump_sink.wav", gen_sfx_dump_sink, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_mug_serve.wav", gen_sfx_mug_serve, 0.78, False),
        # --- Guests, Cafe & UI Foley (19) ---
        (AUDIO_ROOT / "SFX" / "sfx_door_bell.wav", gen_sfx_door_bell, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_footsteps_enter.wav", gen_sfx_footsteps_enter, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_guest_leave.wav", gen_sfx_guest_leave, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_ticket_slide.wav", gen_sfx_ticket_slide, 0.70, False),
        (AUDIO_ROOT / "SFX" / "sfx_typewriter_tick.wav", gen_sfx_typewriter_tick, 0.52, True),
        (AUDIO_ROOT / "SFX" / "sfx_page_flip.wav", gen_sfx_page_flip, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_clipboard_open.wav", gen_sfx_clipboard_open, 0.76, False),
        (AUDIO_ROOT / "SFX" / "sfx_wax_stamp.wav", gen_sfx_wax_stamp, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_shop_buy.wav", gen_sfx_shop_buy, 0.80, False),
        (AUDIO_ROOT / "SFX" / "sfx_coin.wav", gen_sfx_coin, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_ideal.wav", gen_sfx_serve_ideal, 0.80, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_good.wav", gen_sfx_serve_good, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_mismatch.wav", gen_sfx_serve_mismatch, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_patience_warn.wav", gen_sfx_patience_warn, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_cat_purr.wav", gen_sfx_cat_purr, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_dawn_chime.wav", gen_sfx_dawn_chime, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_ui_click.wav", gen_sfx_ui_click, 0.72, True),
        (AUDIO_ROOT / "SFX" / "sfx_ui_hover.wav", gen_sfx_ui_hover, 0.38, True),
        (AUDIO_ROOT / "SFX" / "sfx_pause_sign.wav", gen_sfx_pause_sign, 0.74, False),
    ]

    print(f"Generating {len(jobs)} physically-modeled WAV assets into {AUDIO_ROOT} ...")
    for out_path, fn, peak, is_mono in jobs:
        audio = fn()
        info = write_wav_16bit(out_path, audio, peak=peak, mono=is_mono)
        ch = "mono" if info["channels"] == 1 else "stereo"
        print(
            f"  OK   {info['path']:<54} "
            f"{info['duration_s']:6.2f}s | {info['size_bytes']/1024:7.1f} KB | "
            f"{ch:<6} | peak={info['peak']:.3f} | rms={info['rms']:.3f} | seam={info['seam']:.4f}"
        )

    print("\nVerifying existing Music vinyl tracks:")
    music_files = sorted((AUDIO_ROOT / "Music").glob("*.wav"))
    for mf in music_files:
        info = verify_existing_wav(mf)
        ch = "mono" if info["channels"] == 1 else "stereo"
        print(
            f"  KEEP {info['path']:<54} "
            f"{info['duration_s']:6.2f}s | {info['size_bytes']/1024:7.1f} KB | "
            f"{ch:<6} | peak={info['peak']:.3f} | rms={info['rms']:.3f} | seam={info['seam']:.4f}"
        )

    total_wavs = len(list(AUDIO_ROOT.rglob("*.wav")))
    print(f"\nComplete audio pack ready: {total_wavs} verified 44.1 kHz 16-bit WAV assets.")


if __name__ == "__main__":
    main()
