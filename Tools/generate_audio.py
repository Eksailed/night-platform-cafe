#!/usr/bin/env python3
"""
Procedural Cozy Audio Asset Generator for Night Platform Cafe.

Generates 15 warm, pleasant, click-free 44100 Hz 16-bit PCM WAV assets:
  - Assets/_Project/Audio/Ambient/ (4 files)
  - Assets/_Project/Audio/SFX/     (8 files)
  - Assets/_Project/Audio/Music/   (3 files)

Usage:
    python Tools/generate_audio.py
"""

from __future__ import annotations

import math
import os
import wave
from pathlib import Path
from typing import Iterable, Sequence

import numpy as np
from scipy import signal

SR = 44100
REPO_ROOT = Path(__file__).resolve().parent.parent
AUDIO_ROOT = REPO_ROOT / "Assets" / "_Project" / "Audio"


# ---------------------------------------------------------------------------
# Low-level DSP utilities
# ---------------------------------------------------------------------------

def ensure_stereo(x: np.ndarray) -> np.ndarray:
    """Ensure shape is (N, 2) float64."""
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


def circular_lowpass(x: np.ndarray, cutoff_hz: float, order: int = 2, pad: int = 4096) -> np.ndarray:
    """Apply an IIR low-pass filter seamlessly across a loop boundary (zero seam transient)."""
    n = x.shape[0]
    p = min(pad, n)
    padded = np.concatenate([x[-p:], x], axis=0)
    filtered = lowpass(padded, cutoff_hz, order=order)
    return filtered[p:]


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


def soft_saturate(x: np.ndarray, drive: float = 1.25) -> np.ndarray:
    if drive <= 0.0:
        return x
    return np.tanh(x * drive) / np.tanh(drive)


def pink_noise(n: int, rng: np.random.Generator) -> np.ndarray:
    """Generate unit-RMS pink noise (-3 dB/oct) via spectral shaping."""
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    scale = np.ones_like(freqs)
    nz = freqs > 0
    scale[nz] = 1.0 / np.sqrt(freqs[nz])
    scale[0] = 0.0
    pink = np.fft.irfft(spec * scale, n=n)
    rms = np.sqrt(np.mean(pink ** 2)) + 1e-12
    return pink / rms


def brown_noise(n: int, rng: np.random.Generator) -> np.ndarray:
    """Generate unit-RMS brown noise (-6 dB/oct) via spectral shaping."""
    white = rng.standard_normal(n)
    spec = np.fft.rfft(white)
    freqs = np.fft.rfftfreq(n, d=1.0 / SR)
    scale = np.ones_like(freqs)
    nz = freqs > 0
    scale[nz] = 1.0 / (freqs[nz] + 15.0)
    scale[0] = 0.0
    brown = np.fft.irfft(spec * scale, n=n)
    brown = highpass(brown, 25.0, order=1)
    rms = np.sqrt(np.mean(brown ** 2)) + 1e-12
    return brown / rms


def pan_mono(mono: np.ndarray, pan: float) -> np.ndarray:
    """Constant-power pan mono signal in [-1, 1] -> stereo (N, 2)."""
    p = np.clip(pan, -1.0, 1.0)
    theta = (p + 1.0) * 0.25 * math.pi
    return np.column_stack([mono * math.cos(theta), mono * math.sin(theta)])


def make_seamless_crossfade(audio: np.ndarray, target_samples: int, fade_sec: float = 1.0) -> np.ndarray:
    """
    Take a signal of length >= target_samples + fade_samples and fold its tail
    into the head with an equal-power cosine crossfade for click-free looping.
    """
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
    """
    Fold any samples past loop_samples back into the start of the loop so
    note decays and reverb tails continue seamlessly across the loop boundary.
    """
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


def warm_room_reverb(audio: np.ndarray, wet: float = 0.22, decay: float = 0.42) -> np.ndarray:
    """
    Lightweight warm multi-tap stereo room reverb.
    Preserves natural warmth via gentle low-pass damping on reflections.
    """
    arr = ensure_stereo(audio)
    n = arr.shape[0]
    wet_buf = np.zeros_like(arr)
    # Prime-ish reflection taps in seconds (left, right, gain)
    taps = [
        (0.019, 0.023, 0.45),
        (0.037, 0.043, 0.36),
        (0.061, 0.067, 0.29),
        (0.089, 0.097, 0.23),
        (0.131, 0.149, 0.18),
        (0.181, 0.199, 0.14),
        (0.241, 0.263, 0.10),
        (0.317, 0.347, 0.075),
        (0.419, 0.449, 0.055),
        (0.541, 0.577, 0.038),
    ]
    for dl, dr, g in taps:
        gl = g * (decay / 0.42)
        sl = int(dl * SR)
        sr = int(dr * SR)
        if sl < n:
            wet_buf[sl:, 0] += arr[: n - sl, 0] * gl + arr[: n - sl, 1] * (gl * 0.25)
        if sr < n:
            wet_buf[sr:, 1] += arr[: n - sr, 1] * gl + arr[: n - sr, 0] * (gl * 0.25)
    wet_buf = lowpass(wet_buf, 2800.0, order=2)
    wet_buf = highpass(wet_buf, 110.0, order=1)
    return arr * (1.0 - wet * 0.3) + wet_buf * wet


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
    dur = arr.shape[0] / SR
    size_bytes = path.stat().st_size
    return {
        "path": str(path.relative_to(REPO_ROOT)),
        "duration_s": dur,
        "size_bytes": size_bytes,
        "channels": channels,
        "peak": max_abs,
        "rms": rms,
    }


# ---------------------------------------------------------------------------
# Musical Synthesis Primitives
# ---------------------------------------------------------------------------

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


def synth_rhodes_note(freq: float, dur_sec: float, velocity: float = 0.75) -> np.ndarray:
    """
    Warm Fender Rhodes electric piano tone:
    - Smooth fundamental body + soft 2nd harmonic
    - Gentle bell-like tine attack (3rd & 7th partial) decaying swiftly
    - Soft hammer warmth without harshness
    """
    n = max(int((dur_sec + 0.45) * SR), 1)
    t = np.arange(n, dtype=np.float64) / SR

    # Slight warm detune shimmer
    env_body = (1.0 - np.exp(-t / 0.008)) * np.exp(-t / max(dur_sec * 0.95, 0.35))
    env_2nd = (1.0 - np.exp(-t / 0.006)) * np.exp(-t / max(dur_sec * 0.42, 0.16))
    env_tine = (1.0 - np.exp(-t / 0.0025)) * np.exp(-t / 0.095)
    env_bell = (1.0 - np.exp(-t / 0.002)) * np.exp(-t / 0.045)

    # Release tail after note-off
    rel_start = int(dur_sec * SR)
    if rel_start < n:
        rel_t = np.arange(n - rel_start, dtype=np.float64) / SR
        rel_env = np.exp(-rel_t / 0.11)
        env_body[rel_start:] *= rel_env
        env_2nd[rel_start:] *= rel_env

    # Subtle pitch warmth settling on attack
    phase = 2.0 * math.pi * freq * t
    sig = (
        1.00 * np.sin(phase) * env_body
        + 0.24 * velocity * np.sin(2.0 * phase + 0.1) * env_2nd
        + 0.09 * velocity * np.sin(3.0 * phase) * env_tine
        + 0.035 * (velocity ** 1.4) * np.sin(7.02 * phase) * env_bell
    )
    return sig * velocity * 0.24


def synth_warm_bass(freq: float, dur_sec: float, velocity: float = 0.75) -> np.ndarray:
    """Cozy upright/warm electric lo-fi bass."""
    n = max(int((dur_sec + 0.22) * SR), 1)
    t = np.arange(n, dtype=np.float64) / SR
    env = (1.0 - np.exp(-t / 0.012)) * np.exp(-t / max(dur_sec * 0.85, 0.30))
    env_h = (1.0 - np.exp(-t / 0.008)) * np.exp(-t / 0.14)

    rel_start = int(dur_sec * SR)
    if rel_start < n:
        rel_t = np.arange(n - rel_start, dtype=np.float64) / SR
        env[rel_start:] *= np.exp(-rel_t / 0.065)

    p = 2.0 * math.pi * freq * t
    sig = (0.85 * np.sin(p) + 0.30 * np.sin(2.0 * p) * env_h + 0.08 * np.sin(3.0 * p) * env_h) * env
    return lowpass(sig, 380.0, order=2) * velocity * 0.38


def synth_acoustic_guitar_pluck(freq: float, dur_sec: float, velocity: float = 0.72, rng: np.random.Generator | None = None) -> np.ndarray:
    """
    Warm nylon/acoustic fingerpicked guitar string via damped Karplus-Strong
    plus gentle wooden body resonance.
    """
    if rng is None:
        rng = np.random.default_rng(int(freq * 100))
    n = max(int((dur_sec + 0.55) * SR), 1)
    delay_f = SR / freq
    period = max(int(round(delay_f)), 2)

    # Warm finger-plucked excitation (low-passed noise + smooth triangular pluck)
    exc = rng.standard_normal(period)
    exc = lowpass(exc, min(2200.0 + 1400.0 * velocity, 5500.0), order=2)
    # Remove DC and add warm fundamental impulse
    exc = exc - np.mean(exc)
    idx = np.arange(period, dtype=np.float64)
    exc = exc * 0.55 + np.sin(2.0 * math.pi * idx / period) * 0.45
    exc /= (np.max(np.abs(exc)) + 1e-12)

    # Karplus-Strong loop with warm damping
    buf = np.zeros(n, dtype=np.float64)
    buf[:period] = exc
    # Slightly longer sustain for lower strings
    decay = 0.9965 if freq < 220.0 else (0.9952 if freq < 440.0 else 0.9938)
    # 2-point weighted average filter gives authentic nylon warmth
    w0, w1 = 0.58, 0.42
    for i in range(period, n):
        buf[i] = decay * (w0 * buf[i - period] + w1 * buf[i - period - 1])

    # Gentle wooden guitar body warmth (low-passed + subtle body resonance)
    body = bandpass(buf, 95.0, 260.0, order=2) * 0.32
    sig = lowpass(buf, 3400.0, order=2) + body
    # Soft finger attack & smooth end release
    t = np.arange(n, dtype=np.float64) / SR
    att = 1.0 - np.exp(-t / 0.004)
    rel_start = int(dur_sec * SR)
    env = att.copy()
    if rel_start < n:
        rel_t = np.arange(n - rel_start, dtype=np.float64) / SR
        env[rel_start:] *= np.exp(-rel_t / 0.16)
    return sig * env * velocity * 0.36


def synth_warm_pad_chord(freqs: Sequence[float], dur_sec: float, velocity: float = 0.25) -> np.ndarray:
    """Lush slow-breathing warm stereo pad chord."""
    n = max(int((dur_sec + 1.2) * SR), 1)
    t = np.arange(n, dtype=np.float64) / SR
    # Smooth swell in, hold, smooth swell out
    att = 1.0 - np.exp(-t / 0.65)
    env = att.copy()
    rel_start = int(dur_sec * SR)
    if rel_start < n:
        rel_t = np.arange(n - rel_start, dtype=np.float64) / SR
        env[rel_start:] *= np.exp(-rel_t / 0.55)

    out = np.zeros((n, 2), dtype=np.float64)
    for i, f in enumerate(freqs):
        # Slightly detuned stereo pair for cozy analog width
        l = np.sin(2.0 * math.pi * (f * 0.9985) * t + i * 0.7) + 0.18 * np.sin(4.0 * math.pi * (f * 0.9985) * t)
        r = np.sin(2.0 * math.pi * (f * 1.0015) * t + i * 1.3) + 0.18 * np.sin(4.0 * math.pi * (f * 1.0015) * t)
        out[:, 0] += l
        out[:, 1] += r
    out = out / max(len(freqs), 1)
    out = lowpass(out, 1100.0, order=2)
    return out * env[:, None] * velocity


def make_vinyl_crackle_bed(loop_samples: int, rng: np.random.Generator, crackle_count: int = 18, level: float = 0.022) -> np.ndarray:
    """Seamless warm lo-fi vinyl surface hiss + occasional delicate dust crackles."""
    fade_sec = 0.8
    total = loop_samples + int(fade_sec * SR)
    hiss_l = bandpass(pink_noise(total, rng), 350.0, 3400.0, order=2) * 0.45
    hiss_r = bandpass(pink_noise(total, rng), 350.0, 3400.0, order=2) * 0.45
    bed = make_seamless_crossfade(np.column_stack([hiss_l, hiss_r]), loop_samples, fade_sec=fade_sec)

    # Gentle vinyl dust pops (circularly placed)
    pops = np.zeros((loop_samples, 2), dtype=np.float64)
    pop_len = int(0.004 * SR)
    pt = np.arange(pop_len, dtype=np.float64) / SR
    for _ in range(crackle_count):
        pos = int(rng.integers(0, loop_samples))
        amp = float(rng.uniform(0.18, 0.55)) * float(rng.choice([-1.0, 1.0]))
        pan = float(rng.uniform(-0.7, 0.7))
        pop_sig = np.exp(-pt / 0.00045) * np.sin(2.0 * math.pi * rng.uniform(1800.0, 4200.0) * pt) * amp
        st = pan_mono(pop_sig, pan)
        idx = (pos + np.arange(pop_len)) % loop_samples
        pops[idx] += st
    pops = circular_lowpass(pops, 5200.0, order=2)
    return (bed * 0.65 + pops * 0.55) * level


def add_stereo_at(buf: np.ndarray, sig: np.ndarray, start_sample: int) -> None:
    st = ensure_stereo(sig)
    end = min(start_sample + st.shape[0], buf.shape[0])
    if start_sample >= buf.shape[0] or end <= 0:
        return
    src_start = max(0, -start_sample)
    dst_start = max(0, start_sample)
    length = end - dst_start
    buf[dst_start : dst_start + length] += st[src_start : src_start + length]


# ---------------------------------------------------------------------------
# 1. Ambient Loops
# ---------------------------------------------------------------------------

def gen_amb_rain() -> np.ndarray:
    """~8s seamless cozy indoor rain on glass."""
    rng = np.random.default_rng(1001)
    dur = 8.0
    n = int(dur * SR)
    fade_sec = 1.2
    total = n + int(fade_sec * SR)

    # Layer 1: Warm steady rain sheet (stereo pink noise filtered softly)
    p_l = bandpass(pink_noise(total, rng), 180.0, 2900.0, order=2)
    p_r = bandpass(pink_noise(total, rng), 180.0, 2900.0, order=2)
    steady = np.column_stack([p_l, p_r]) * 0.42

    # Layer 2: Cozy indoor low-frequency rain rumble outside the window
    b_l = lowpass(brown_noise(total, rng), 420.0, order=2)
    b_r = lowpass(brown_noise(total, rng), 420.0, order=2)
    warmth = np.column_stack([b_l, b_r]) * 0.38

    # Gentle periodic breath modulation (exact 1 and 2 cycles over 8s)
    t_tot = np.arange(total, dtype=np.float64) / SR
    mod_l = 1.0 + 0.06 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot) + 0.03 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 0.8)
    mod_r = 1.0 + 0.06 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.6) + 0.03 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 1.9)
    bed = (steady + warmth) * np.column_stack([mod_l, mod_r])
    loop = make_seamless_crossfade(bed, n, fade_sec=fade_sec)

    # Layer 3: Gentle raindrops tapping on window glass (circularly wrapped)
    drops = np.zeros((n, 2), dtype=np.float64)
    for _ in range(52):
        pos = int(rng.integers(0, n))
        d_len = int(0.032 * SR)
        dt = np.arange(d_len, dtype=np.float64) / SR
        f0 = float(rng.uniform(750.0, 1650.0))
        # Tiny water-drop upward chirp + soft glass tap
        freq_sweep = f0 * (1.0 + 0.45 * (dt / 0.032))
        phase = 2.0 * math.pi * np.cumsum(freq_sweep) / SR
        drop_env = (1.0 - np.exp(-dt / 0.0012)) * np.exp(-dt / float(rng.uniform(0.0045, 0.009)))
        tap_noise = bandpass(rng.standard_normal(d_len), 1100.0, 3200.0, order=2) * np.exp(-dt / 0.003) * 0.25
        drop = (np.sin(phase) * 0.75 + tap_noise) * drop_env * float(rng.uniform(0.06, 0.19))
        st = pan_mono(drop, float(rng.uniform(-0.85, 0.85)))
        idx = (pos + np.arange(d_len)) % n
        drops[idx] += st

    mix = loop + circular_lowpass(drops, 3400.0, order=2) * 0.85
    return circular_lowpass(mix, 4200.0, order=2)


def gen_amb_snow() -> np.ndarray:
    """~8s seamless warm indoor-attenuated winter wind ambience."""
    rng = np.random.default_rng(1002)
    dur = 8.0
    n = int(dur * SR)
    fade_sec = 1.4
    total = n + int(fade_sec * SR)
    t_tot = np.arange(total, dtype=np.float64) / SR

    # Layer 1: Deep velvety cozy low wind rumble
    deep_l = bandpass(brown_noise(total, rng), 45.0, 340.0, order=2)
    deep_r = bandpass(brown_noise(total, rng), 45.0, 340.0, order=2)
    deep = np.column_stack([deep_l, deep_r]) * 0.55

    # Layer 2: Soft breathing mid-low wind bands modulated by exact periodic swells
    band1_l = bandpass(pink_noise(total, rng), 180.0, 420.0, order=3)
    band1_r = bandpass(pink_noise(total, rng), 180.0, 420.0, order=3)
    band2_l = bandpass(pink_noise(total, rng), 340.0, 680.0, order=3)
    band2_r = bandpass(pink_noise(total, rng), 340.0, 680.0, order=3)

    sw1_l = 0.55 + 0.45 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot)
    sw1_r = 0.55 + 0.45 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.9)
    sw2_l = 0.45 + 0.40 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 1.4)
    sw2_r = 0.45 + 0.40 * np.sin(2.0 * math.pi * (2.0 / dur) * t_tot + 2.3)

    gusts = (
        np.column_stack([band1_l * sw1_l, band1_r * sw1_r]) * 0.34
        + np.column_stack([band2_l * sw2_l, band2_r * sw2_r]) * 0.16
    )

    # Layer 3: Whisper-soft snowy air texture (very gentle high-mid)
    air_l = bandpass(pink_noise(total, rng), 850.0, 1850.0, order=2) * (0.5 + 0.35 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 2.1))
    air_r = bandpass(pink_noise(total, rng), 850.0, 1850.0, order=2) * (0.5 + 0.35 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 3.0))
    air = np.column_stack([air_l, air_r]) * 0.055

    mix = make_seamless_crossfade(deep + gusts + air, n, fade_sec=fade_sec)
    return circular_lowpass(mix, 1900.0, order=2)


def gen_amb_clear() -> np.ndarray:
    """~8s seamless quiet warm distant railway station night hum + subtle night breeze."""
    rng = np.random.default_rng(1003)
    dur = 8.0
    n = int(dur * SR)
    fade_sec = 1.2
    total = n + int(fade_sec * SR)
    t_n = np.arange(n, dtype=np.float64) / SR

    # Layer 1: Subtle warm distant station electrical hum (exact integer cycles over 8s!)
    # 50 Hz = 400 cycles/8s, 100 Hz = 800 cycles/8s, 150 Hz = 1200 cycles/8s
    hum_drift_l = 1.0 + 0.08 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n)
    hum_drift_r = 1.0 + 0.08 * np.sin(2.0 * math.pi * (1.0 / dur) * t_n + 0.7)
    base_hum = (
        0.55 * np.sin(2.0 * math.pi * 50.0 * t_n)
        + 0.28 * np.sin(2.0 * math.pi * 100.0 * t_n + 0.4)
        + 0.10 * np.sin(2.0 * math.pi * 150.0 * t_n + 1.1)
        + 0.06 * np.sin(2.0 * math.pi * 220.0 * t_n + 0.2)  # cozy warm station lamp resonance
    )
    hum = np.column_stack([base_hum * hum_drift_l, base_hum * hum_drift_r]) * 0.14

    # Layer 2: Soft night breeze / distant platform air
    breeze_l = bandpass(pink_noise(total, rng), 140.0, 950.0, order=2)
    breeze_r = bandpass(pink_noise(total, rng), 140.0, 950.0, order=2)
    t_tot = np.arange(total, dtype=np.float64) / SR
    b_mod_l = 0.75 + 0.25 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 0.3)
    b_mod_r = 0.75 + 0.25 * np.sin(2.0 * math.pi * (1.0 / dur) * t_tot + 1.3)
    breeze = make_seamless_crossfade(
        np.column_stack([breeze_l * b_mod_l, breeze_r * b_mod_r]) * 0.36,
        n,
        fade_sec=fade_sec,
    )

    # Layer 3: Very quiet deep night room tone
    room_l = lowpass(brown_noise(total, rng), 210.0, order=2)
    room_r = lowpass(brown_noise(total, rng), 210.0, order=2)
    room = make_seamless_crossfade(np.column_stack([room_l, room_r]) * 0.32, n, fade_sec=fade_sec)

    return circular_lowpass(hum + breeze + room, 1800.0, order=2)


def gen_amb_train_pass() -> np.ndarray:
    """~5s one-shot stereo-panned distant train passing whoosh + rhythmic soft rail clack."""
    rng = np.random.default_rng(1004)
    dur = 5.0
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Smooth distance envelope (peaks gently near t=2.45s)
    dist_env = np.sin(math.pi * (t / dur)) ** 1.65
    # Smooth stereo pan from left (-0.85) to right (+0.85)
    pan_curve = -0.85 + 1.70 * (0.5 - 0.5 * np.cos(math.pi * (t / dur)))
    theta = (pan_curve + 1.0) * 0.25 * math.pi
    gain_l = np.cos(theta)
    gain_r = np.sin(theta)

    # Layer 1: Low distant locomotive/carriage rumble + rushing air whoosh
    rumble = bandpass(brown_noise(n, rng), 35.0, 210.0, order=2) * 0.85
    whoosh_mid = bandpass(pink_noise(n, rng), 180.0, 820.0, order=2) * 0.55
    whoosh_hi = bandpass(pink_noise(n, rng), 650.0, 1750.0, order=2) * (dist_env ** 1.3) * 0.22
    # Subtle Doppler-ish carriage hum
    hum_freq = 92.0 - 11.0 * np.tanh((t - 2.45) * 0.9)
    hum_phase = 2.0 * math.pi * np.cumsum(hum_freq) / SR
    hum = (np.sin(hum_phase) * 0.6 + np.sin(2.0 * hum_phase) * 0.25) * 0.14

    mono_bed = (rumble + whoosh_mid + whoosh_hi + hum) * dist_env

    # Layer 2: Rhythmic soft rail clacks ("da-dum, da-dum")
    clacks = np.zeros(n, dtype=np.float64)
    pair_times = [0.75, 1.33, 1.91, 2.49, 3.07, 3.65, 4.23]
    for pt_start in pair_times:
        for sub_offset, sub_gain in [(0.0, 1.0), (0.115, 0.82)]:
            t0 = pt_start + sub_offset
            idx0 = int(t0 * SR)
            c_len = int(0.095 * SR)
            if idx0 + c_len >= n:
                continue
            ct = np.arange(c_len, dtype=np.float64) / SR
            thump = (
                np.sin(2.0 * math.pi * 115.0 * ct) * np.exp(-ct / 0.022) * 0.70
                + np.sin(2.0 * math.pi * 285.0 * ct) * np.exp(-ct / 0.011) * 0.35
                + bandpass(rng.standard_normal(c_len), 320.0, 950.0, order=2) * np.exp(-ct / 0.014) * 0.30
            )
            env_at = float(dist_env[idx0])
            clacks[idx0 : idx0 + c_len] += thump * sub_gain * env_at * 0.58

    mono_total = mono_bed + clacks
    stereo = np.column_stack([mono_total * gain_l, mono_total * gain_r])
    stereo = lowpass(stereo, 2200.0, order=2)
    return apply_fade_edges(stereo, fade_in_sec=0.35, fade_out_sec=0.55)


# ---------------------------------------------------------------------------
# 2. SFX (8 files)
# ---------------------------------------------------------------------------

def gen_sfx_pour() -> np.ndarray:
    """~0.70s soft filtered liquid pour stream into a warm ceramic mug."""
    rng = np.random.default_rng(2001)
    dur = 0.72
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Crossfade between 3 bandpass bands to smoothly raise the resonant mug pitch as it fills
    raw_l = pink_noise(n, rng)
    raw_r = pink_noise(n, rng)
    b_lo = np.column_stack([bandpass(raw_l, 480.0, 1150.0, 2), bandpass(raw_r, 480.0, 1150.0, 2)])
    b_mid = np.column_stack([bandpass(raw_l, 820.0, 1850.0, 2), bandpass(raw_r, 820.0, 1850.0, 2)])
    b_hi = np.column_stack([bandpass(raw_l, 1250.0, 2750.0, 2), bandpass(raw_r, 1250.0, 2750.0, 2)])

    prog = t / dur
    w_lo = np.clip(1.0 - 1.6 * prog, 0.0, 1.0)[:, None]
    w_mid = np.sin(math.pi * prog)[:, None]
    w_hi = np.clip(1.6 * prog - 0.55, 0.0, 1.0)[:, None]
    stream = (b_lo * w_lo + b_mid * w_mid + b_hi * w_hi) * 0.55

    # Soft organic liquid bubbles/glugs rising in pitch with fill level
    bubbles = np.zeros((n, 2), dtype=np.float64)
    for k in range(22):
        frac = (k + rng.uniform(0.1, 0.9)) / 22.0
        pos = int(frac * (dur - 0.06) * SR)
        b_len = int(0.028 * SR)
        bt = np.arange(b_len, dtype=np.float64) / SR
        f0 = 360.0 + 420.0 * frac + float(rng.uniform(-45.0, 45.0))
        f_chirp = f0 * (1.0 + 0.55 * (bt / 0.028))
        ph = 2.0 * math.pi * np.cumsum(f_chirp) / SR
        env = np.sin(math.pi * (bt / 0.028)) * np.exp(-bt / 0.011)
        bub = np.sin(ph) * env * float(rng.uniform(0.09, 0.22))
        add_stereo_at(bubbles, pan_mono(bub, float(rng.uniform(-0.25, 0.25))), pos)

    # Gentle mug-stream envelope
    env = (1.0 - np.exp(-t / 0.045)) * np.clip((dur - t) / 0.14, 0.0, 1.0)
    mix = (stream + bubbles * 0.9) * env[:, None]
    mix = lowpass(mix, 3600.0, order=2)
    return apply_fade_edges(mix, 0.015, 0.045)


def gen_sfx_brew_steam() -> np.ndarray:
    """~1.30s espresso extraction hum + soft milk steamer hiss."""
    rng = np.random.default_rng(2002)
    dur = 1.32
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Layer 1: Warm low espresso pump hum (softly fades in & settles)
    pump_env = (1.0 - np.exp(-t / 0.06)) * np.exp(-np.maximum(0.0, t - 0.85) / 0.22)
    pump = (
        0.65 * np.sin(2.0 * math.pi * 98.0 * t)
        + 0.30 * np.sin(2.0 * math.pi * 196.0 * t + 0.3)
        + 0.14 * np.sin(2.0 * math.pi * 294.0 * t + 0.7)
        + 0.10 * bandpass(brown_noise(n, rng), 70.0, 260.0, 2)
    ) * pump_env * 0.36
    pump_st = ensure_stereo(lowpass(pump, 420.0, order=2))

    # Layer 2: Soft warm milk-steamer hiss (enters around 0.16s, peaks warmly ~0.65s, soft fade)
    steam_env = np.clip((t - 0.12) / 0.26, 0.0, 1.0) ** 1.3 * np.clip((dur - t) / 0.34, 0.0, 1.0) ** 1.2
    s_l = bandpass(pink_noise(n, rng), 1100.0, 4800.0, order=2)
    s_r = bandpass(pink_noise(n, rng), 1100.0, 4800.0, order=2)
    # Warm steam-wand formant around 2.2 kHz
    f_l = bandpass(s_l, 1750.0, 2750.0, order=2) * 0.5
    f_r = bandpass(s_r, 1750.0, 2750.0, order=2) * 0.5
    steam = np.column_stack([s_l + f_l, s_r + f_r]) * steam_env[:, None] * 0.34

    # Layer 3: Cozy micro-frothing milk texture
    froth_mod = 0.65 + 0.35 * np.sin(2.0 * math.pi * 21.0 * t + 0.5 * np.sin(2.0 * math.pi * 3.2 * t))
    froth_l = bandpass(pink_noise(n, rng), 380.0, 1100.0, order=2) * froth_mod
    froth_r = bandpass(pink_noise(n, rng), 380.0, 1100.0, order=2) * froth_mod
    froth = np.column_stack([froth_l, froth_r]) * steam_env[:, None] * 0.18

    mix = soft_saturate(pump_st + steam + froth, drive=1.15)
    mix = lowpass(mix, 5400.0, order=2)
    return apply_fade_edges(mix, 0.02, 0.08)


def gen_sfx_serve_ideal() -> np.ndarray:
    """~0.92s warm cozy Rhodes/bell arpeggio chime (Fmaj9: F4-A4-C5-E5-G5)."""
    dur = 0.94
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    notes = [("F4", 0.00, -0.30, 0.78),
             ("A4", 0.068, -0.15, 0.82),
             ("C5", 0.136, 0.00, 0.86),
             ("E5", 0.204, 0.16, 0.88),
             ("G5", 0.272, 0.30, 0.92)]

    for name, start_s, pan, vel in notes:
        freq = note_hz(name)
        rem = dur - start_s - 0.04
        tone = synth_rhodes_note(freq, max(rem, 0.35), velocity=vel)
        # Add a tiny warm celesta bell sparkle on the top notes
        m = tone.shape[0]
        tt = np.arange(m, dtype=np.float64) / SR
        bell = np.sin(2.0 * math.pi * freq * 2.0 * tt) * np.exp(-tt / 0.14) * (0.14 * vel)
        st = pan_mono(tone + bell, pan)
        add_stereo_at(buf, st, int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.26, decay=0.45)
    buf = lowpass(buf, 5800.0, order=2)
    return apply_fade_edges(buf, 0.004, 0.12)


def gen_sfx_serve_good() -> np.ndarray:
    """~0.62s warm pleasant two-note chime (C5 -> G5)."""
    dur = 0.64
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    for name, start_s, pan, vel in [("C5", 0.00, -0.18, 0.82), ("G5", 0.105, 0.18, 0.88)]:
        freq = note_hz(name)
        tone = synth_rhodes_note(freq, dur - start_s - 0.06, velocity=vel)
        m = tone.shape[0]
        tt = np.arange(m, dtype=np.float64) / SR
        shimmer = np.sin(2.0 * math.pi * freq * 2.0 * tt) * np.exp(-tt / 0.10) * (0.10 * vel)
        add_stereo_at(buf, pan_mono(tone + shimmer, pan), int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.22, decay=0.38)
    buf = lowpass(buf, 5200.0, order=2)
    return apply_fade_edges(buf, 0.004, 0.10)


def gen_sfx_serve_mismatch() -> np.ndarray:
    """~0.52s soft muted warm woodblock/marimba gentle low interval (D4 -> A3)."""
    rng = np.random.default_rng(2005)
    dur = 0.52
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    for freq, start_s, pan, vel in [(note_hz("D4"), 0.00, -0.14, 0.82), (note_hz("A3"), 0.135, 0.14, 0.76)]:
        m = int(0.36 * SR)
        t = np.arange(m, dtype=np.float64) / SR
        # Warm marimba bar: sine fundamental + soft 4x wooden overtone + muted mallet knock
        att = 1.0 - np.exp(-t / 0.003)
        body = np.sin(2.0 * math.pi * freq * t) * np.exp(-t / 0.095) * att
        bar_ov = np.sin(2.0 * math.pi * (freq * 3.98) * t) * np.exp(-t / 0.018) * 0.14
        mallet = bandpass(rng.standard_normal(m), 420.0, 1150.0, order=2) * np.exp(-t / 0.007) * 0.16
        sig = lowpass(body + bar_ov + mallet, 1900.0, order=2) * vel
        add_stereo_at(buf, pan_mono(sig, pan), int(start_s * SR))

    buf = warm_room_reverb(buf, wet=0.16, decay=0.32)
    return apply_fade_edges(buf, 0.003, 0.08)


def gen_sfx_coin() -> np.ndarray:
    """~0.35s crisp warm brass coin clink."""
    rng = np.random.default_rng(2006)
    dur = 0.36
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)

    # Two closely-spaced brass coin impacts
    hits = [
        (0.000, 1.00, -0.12, 1.00),
        (0.056, 0.78, 0.14, 1.045),
    ]
    # Warm brass modal frequencies (Hz, gain, decay_s)
    partials = [
        (2340.0, 0.55, 0.115),
        (3680.0, 0.42, 0.085),
        (5190.0, 0.28, 0.062),
        (6720.0, 0.16, 0.042),
        (1180.0, 0.18, 0.032),  # warm metallic body
    ]
    for start_s, vel, pan, pitch_mul in hits:
        m = int(0.30 * SR)
        t = np.arange(m, dtype=np.float64) / SR
        att = 1.0 - np.exp(-t / 0.0008)
        sig = np.zeros(m, dtype=np.float64)
        for f, g, tau in partials:
            sig += g * np.sin(2.0 * math.pi * (f * pitch_mul) * t) * np.exp(-t / tau)
        # Tiny crisp contact transient
        click = bandpass(rng.standard_normal(m), 2600.0, 6800.0, order=2) * np.exp(-t / 0.0022) * 0.25
        hit = (sig + click) * att * vel
        add_stereo_at(buf, pan_mono(hit, pan), int(start_s * SR))

    buf = lowpass(buf, 8400.0, order=2)
    return apply_fade_edges(buf, 0.001, 0.045)


def gen_sfx_ui_click() -> np.ndarray:
    """~0.09s soft warm wooden UI tap."""
    rng = np.random.default_rng(2007)
    dur = 0.090
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Pitch-dropping warm wooden tap + cavity resonance
    f_drop = 410.0 + 210.0 * np.exp(-t / 0.006)
    ph = 2.0 * math.pi * np.cumsum(f_drop) / SR
    body = np.sin(ph) * np.exp(-t / 0.014) * 0.72
    cavity = np.sin(2.0 * math.pi * 1120.0 * t) * np.exp(-t / 0.008) * 0.24
    snap = bandpass(rng.standard_normal(n), 800.0, 2400.0, order=2) * np.exp(-t / 0.0032) * 0.22
    att = 1.0 - np.exp(-t / 0.0012)

    sig = lowpass((body + cavity + snap) * att, 3000.0, order=2)
    return apply_fade_edges(ensure_stereo(sig), 0.001, 0.018)


def gen_sfx_cat_purr() -> np.ndarray:
    """~1.80s cozy low-frequency cat purr (~25 Hz modulated breathy purr, gentle fade in/out)."""
    rng = np.random.default_rng(2008)
    dur = 1.80
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR

    # Two gentle breath phases (inhale ~0.0-0.88s, exhale ~0.92-1.78s)
    inhale = np.exp(-0.5 * ((t - 0.48) / 0.27) ** 2)
    exhale = np.exp(-0.5 * ((t - 1.32) / 0.28) ** 2) * 0.88
    breath_env = np.clip(inhale + exhale, 0.0, 1.0)

    # Organic ~25.5 Hz purr oscillation with tiny slow pitch drift
    purr_hz = 25.5 + 0.9 * np.sin(2.0 * math.pi * 0.55 * t)
    purr_phase = 2.0 * math.pi * np.cumsum(purr_hz) / SR

    # Warm harmonic glottal rumble (fundamental + 2nd/3rd/4th softly rolled off)
    rumble = (
        0.52 * np.sin(purr_phase)
        + 0.36 * np.sin(2.0 * purr_phase + 0.3)
        + 0.20 * np.sin(3.0 * purr_phase + 0.7)
        + 0.11 * np.sin(4.0 * purr_phase + 1.1)
    )

    # Amplitude-modulated breathy throat resonance (gives unmistakable cozy cat purr texture)
    pulse_mod = (0.5 + 0.5 * np.sin(purr_phase)) ** 1.45
    throat_l = bandpass(pink_noise(n, rng), 115.0, 520.0, order=2) * pulse_mod
    throat_r = bandpass(pink_noise(n, rng), 115.0, 520.0, order=2) * pulse_mod
    air_l = bandpass(pink_noise(n, rng), 450.0, 1200.0, order=2) * pulse_mod * 0.18
    air_r = bandpass(pink_noise(n, rng), 450.0, 1200.0, order=2) * pulse_mod * 0.18

    mix = np.column_stack([
        (rumble * 0.55 + throat_l * 0.58 + air_l) * breath_env,
        (rumble * 0.55 + throat_r * 0.58 + air_r) * breath_env,
    ])
    mix = lowpass(mix, 950.0, order=2)
    mix = soft_saturate(mix, drive=1.15)
    return apply_fade_edges(mix, fade_in_sec=0.22, fade_out_sec=0.30)


# ---------------------------------------------------------------------------
# 3. Cozy Lo-Fi Vinyl Music Loops (3 files)
# ---------------------------------------------------------------------------

def add_soft_brush_pulse(buf: np.ndarray, beat_times: Iterable[float], rng: np.random.Generator, gain: float = 0.055) -> None:
    """Whisper-soft cozy lo-fi brushed shaker/hat groove."""
    for idx, bt in enumerate(beat_times):
        pos = int(bt * SR)
        m = int(0.055 * SR)
        t = np.arange(m, dtype=np.float64) / SR
        accent = 1.0 if idx % 2 == 0 else 0.62
        sh = bandpass(rng.standard_normal(m), 2600.0, 6200.0, order=2)
        env = (1.0 - np.exp(-t / 0.004)) * np.exp(-t / 0.016)
        st = pan_mono(sh * env * gain * accent, 0.22 if idx % 2 == 0 else -0.18)
        add_stereo_at(buf, st, pos)


def add_soft_kick_rim(buf: np.ndarray, bar_count: int, bar_sec: float, beat_sec: float, rng: np.random.Generator, swing: float = 0.0) -> None:
    """Very warm muted lo-fi felt kick & gentle wooden rim click."""
    for bar in range(bar_count):
        b0 = bar * bar_sec
        # Soft muffled felt kick on beat 1 and gentle syncopated ghost on beat 3.5 (or 3)
        for offset, vel in [(0.0, 0.17), (2.5 + swing * 0.12, 0.11)]:
            pos = int((b0 + offset * beat_sec) * SR)
            m = int(0.16 * SR)
            t = np.arange(m, dtype=np.float64) / SR
            f = 52.0 + 48.0 * np.exp(-t / 0.025)
            ph = 2.0 * math.pi * np.cumsum(f) / SR
            kick = np.sin(ph) * np.exp(-t / 0.065) * (1.0 - np.exp(-t / 0.004)) * vel
            add_stereo_at(buf, ensure_stereo(lowpass(kick, 180.0, 2)), pos)

        # Gentle cozy wooden snare/rim brush on beats 2 and 4
        for offset, vel in [(1.0, 0.075), (3.0, 0.070)]:
            pos = int((b0 + offset * beat_sec) * SR)
            m = int(0.07 * SR)
            t = np.arange(m, dtype=np.float64) / SR
            rim = (
                np.sin(2.0 * math.pi * 340.0 * t) * np.exp(-t / 0.010) * 0.45
                + bandpass(rng.standard_normal(m), 900.0, 3200.0, order=2) * np.exp(-t / 0.022) * 0.55
            ) * vel
            add_stereo_at(buf, pan_mono(rim, -0.10), pos)


def gen_vinyl_default() -> np.ndarray:
    """
    Slow cozy lo-fi Rhodes chord loop: Fmaj7 -> Em7 -> Dm7 -> Cmaj7 (~72 BPM).
    4 bars = 13.333s (or 5? No, 4 exact musical bars at 60/72 -> wait: 16s at 60 BPM vs 13.33s at 72 BPM).
    We render exact 4 bars at 72.0 BPM (13.333s) with cyclic tail wrapping for a 100% seamless loop.
    """
    rng = np.random.default_rng(3001)
    bpm = 72.0
    beat_sec = 60.0 / bpm
    bar_sec = 4.0 * beat_sec
    bars = 4
    loop_sec = bars * bar_sec  # 13.3333 s
    loop_n = int(round(loop_sec * SR))
    buf = np.zeros((loop_n + int(2.5 * SR), 2), dtype=np.float64)

    chords = [
        # (chord_notes, bass_notes_per_beat, melody_notes_(beat, note, dur_beats, vel))
        (["F3", "A3", "C4", "E4", "G4"], [(0.0, "F2", 2.2), (2.5, "C3", 1.2)], [(1.5, "A4", 1.2, 0.42), (3.0, "G4", 0.9, 0.36)]),
        (["E3", "G3", "B3", "D4", "G4"], [(0.0, "E2", 2.2), (2.5, "B2", 1.2)], [(1.5, "E4", 1.1, 0.38), (3.0, "D4", 0.9, 0.36)]),
        (["D3", "F3", "A3", "C4", "E4"], [(0.0, "D2", 2.2), (2.5, "A2", 1.2)], [(1.0, "F4", 1.0, 0.40), (2.5, "E4", 1.3, 0.40)]),
        (["C3", "E3", "G3", "B3", "D4"], [(0.0, "C2", 2.0), (2.0, "G2", 1.2), (3.5, "E2", 0.5)], [(1.5, "G4", 1.5, 0.42), (3.25, "E4", 0.7, 0.34)]),
    ]

    for bar_i, (c_notes, bass_events, mel_events) in enumerate(chords):
        bar_t = bar_i * bar_sec
        # Main Rhodes chord rolled gently on beat 1
        for k, n_name in enumerate(c_notes):
            strum = k * 0.022 + float(rng.uniform(-0.003, 0.003))
            vel = 0.62 + 0.08 * (k / len(c_notes))
            tone = synth_rhodes_note(note_hz(n_name), 2.4 * beat_sec, velocity=vel)
            pan = -0.35 + 0.70 * (k / max(len(c_notes) - 1, 1))
            add_stereo_at(buf, pan_mono(tone, pan), int((bar_t + strum) * SR))

        # Soft syncopated Rhodes comping re-voicing on beat 2.5
        for k, n_name in enumerate(c_notes[1:]):
            strum = k * 0.016
            tone = synth_rhodes_note(note_hz(n_name), 1.35 * beat_sec, velocity=0.38)
            pan = -0.25 + 0.50 * (k / max(len(c_notes) - 2, 1))
            add_stereo_at(buf, pan_mono(tone, pan), int((bar_t + 2.5 * beat_sec + strum) * SR))

        # Warm bass
        for b_off, b_note, b_dur in bass_events:
            btone = synth_warm_bass(note_hz(b_note), b_dur * beat_sec, velocity=0.72)
            add_stereo_at(buf, pan_mono(btone, 0.0), int((bar_t + b_off * beat_sec) * SR))

        # Delicate high Rhodes melody sparkle
        for m_off, m_note, m_dur, m_vel in mel_events:
            mtone = synth_rhodes_note(note_hz(m_note), m_dur * beat_sec, velocity=m_vel)
            add_stereo_at(buf, pan_mono(mtone, 0.28), int((bar_t + m_off * beat_sec) * SR))

    # Subtle cozy lo-fi drums & brushed pulse
    add_soft_kick_rim(buf, bars, bar_sec, beat_sec, rng)
    shaker_times = [i * (beat_sec * 0.5) for i in range(bars * 8)]
    add_soft_brush_pulse(buf, shaker_times, rng, gain=0.032)

    # Warm room glue & cyclic wrap for 100% seamless loop
    buf = warm_room_reverb(buf, wet=0.26, decay=0.46)
    loop = wrap_tail_seamless(buf, loop_n)

    # Subtle periodic stereo Rhodes tremolo (exact integer cycles over loop!)
    t = np.arange(loop_n, dtype=np.float64) / SR
    trem_hz = 12.0 / loop_sec  # ~0.9 Hz slow warm autopan
    loop[:, 0] *= 0.94 + 0.06 * np.sin(2.0 * math.pi * trem_hz * t)
    loop[:, 1] *= 0.94 - 0.06 * np.sin(2.0 * math.pi * trem_hz * t)

    # Gentle vinyl warmth & tape saturation
    vinyl = make_vinyl_crackle_bed(loop_n, rng, crackle_count=20, level=0.022)
    mix = soft_saturate(circular_lowpass(loop, 3600.0, order=2) + vinyl, drive=1.18)
    return mix


def gen_vinyl_midnight_jazz() -> np.ndarray:
    """
    Mellow late-night jazz Rhodes loop: Am9 -> D9 -> Gmaj9 -> E7 (~68 BPM).
    4 bars = 14.118s, seamless cyclic tail-wrapped loop.
    """
    rng = np.random.default_rng(3002)
    bpm = 68.0
    beat_sec = 60.0 / bpm
    bar_sec = 4.0 * beat_sec
    bars = 4
    loop_sec = bars * bar_sec  # 14.1176 s
    loop_n = int(round(loop_sec * SR))
    buf = np.zeros((loop_n + int(2.6 * SR), 2), dtype=np.float64)

    # Jazz chord voicings + walking upright bass + late-night melodic phrases
    progression = [
        # Am9
        (["G3", "B3", "C4", "E4"],
         [(0.0, "A2", 0.95), (1.0, "C3", 0.95), (2.0, "E3", 0.95), (3.0, "Eb3", 0.90)],
         [(0.58, "G4", 0.9, 0.36), (1.58, "E4", 1.1, 0.38), (3.0, "D4", 0.85, 0.34)]),
        # D9
        (["F#3", "A3", "C4", "E4"],
         [(0.0, "D2", 0.95), (1.0, "F#2", 0.95), (2.0, "A2", 0.95), (3.0, "Ab2", 0.90)],
         [(0.58, "E4", 0.85, 0.36), (2.0, "C4", 1.1, 0.36), (3.58, "A4", 0.7, 0.34)]),
        # Gmaj9
        (["F#3", "A3", "B3", "D4"],
         [(0.0, "G2", 0.95), (1.0, "B2", 0.95), (2.0, "D3", 0.95), (3.0, "F2", 0.90)],
         [(0.0, "B4", 1.2, 0.40), (1.58, "A4", 0.9, 0.36), (2.58, "F#4", 1.1, 0.35)]),
        # E7 (warm jazz turnaround E7b13/E9)
        (["G#3", "C4", "D4", "F#4"],
         [(0.0, "E2", 0.95), (1.0, "G#2", 0.95), (2.0, "B2", 0.95), (3.0, "Bb2", 0.90)],
         [(1.0, "G#4", 0.95, 0.36), (2.58, "F#4", 0.85, 0.34), (3.58, "E4", 0.6, 0.32)]),
    ]

    for bar_i, (voicing, walking_bass, mel) in enumerate(progression):
        bar_t = bar_i * bar_sec
        # Swung jazz comping: beat 1 and beat 2.58 (lazy swing feel)
        for comp_beat, comp_dur, base_vel in [(0.0, 1.9, 0.58), (2.58, 1.35, 0.42)]:
            for k, n_name in enumerate(voicing):
                strum = k * 0.020
                tone = synth_rhodes_note(note_hz(n_name), comp_dur * beat_sec, velocity=base_vel + 0.04 * k)
                pan = -0.32 + 0.64 * (k / max(len(voicing) - 1, 1))
                add_stereo_at(buf, pan_mono(tone, pan), int((bar_t + comp_beat * beat_sec + strum) * SR))

        # Smooth walking upright bass
        for b_off, b_note, b_dur in walking_bass:
            btone = synth_warm_bass(note_hz(b_note), b_dur * beat_sec, velocity=0.70)
            add_stereo_at(buf, pan_mono(btone, -0.05), int((bar_t + b_off * beat_sec) * SR))

        # Velvety midnight Rhodes lead notes
        for m_off, m_note, m_dur, m_vel in mel:
            mtone = synth_rhodes_note(note_hz(m_note), m_dur * beat_sec, velocity=m_vel)
            add_stereo_at(buf, pan_mono(mtone, 0.24), int((bar_t + m_off * beat_sec) * SR))

    # Whisper-quiet jazz ride brush pattern (spang-a-lang swung)
    ride_times = []
    for bar_i in range(bars):
        b0 = bar_i * bar_sec
        for off in [0.0, 1.0, 1.62, 2.0, 3.0, 3.62]:
            ride_times.append(b0 + off * beat_sec)
    add_soft_brush_pulse(buf, ride_times, rng, gain=0.036)

    buf = warm_room_reverb(buf, wet=0.28, decay=0.48)
    loop = wrap_tail_seamless(buf, loop_n)

    # Gentle stereo Rhodes suitcase tremolo (exact integer cycles)
    t = np.arange(loop_n, dtype=np.float64) / SR
    trem_hz = 16.0 / loop_sec  # ~1.13 Hz mellow suitcase vibe
    loop[:, 0] *= 0.92 + 0.08 * np.sin(2.0 * math.pi * trem_hz * t)
    loop[:, 1] *= 0.92 - 0.08 * np.sin(2.0 * math.pi * trem_hz * t)

    vinyl = make_vinyl_crackle_bed(loop_n, rng, crackle_count=22, level=0.024)
    mix = soft_saturate(circular_lowpass(loop, 3400.0, order=2) + vinyl, drive=1.20)
    return mix


def gen_vinyl_ilya() -> np.ndarray:
    """
    Warm acoustic fingerpicked guitar arpeggio + soft warm pad in D major (~76 BPM).
    4 bars = 12.632s, seamless cyclic tail-wrapped loop.
    """
    rng = np.random.default_rng(3003)
    bpm = 76.0
    beat_sec = 60.0 / bpm
    bar_sec = 4.0 * beat_sec
    bars = 4
    loop_sec = bars * bar_sec  # 12.6316 s
    loop_n = int(round(loop_sec * SR))
    buf = np.zeros((loop_n + int(2.8 * SR), 2), dtype=np.float64)

    # Warm D major progression: Dmaj7 -> Bm7 -> Gmaj7 -> A6/9
    # Each bar has an 8-eighth-note fingerpicking pattern + soft pad voicing + warm bass root
    bars_spec = [
        # Dmaj7
        (["D3", "A3", "D4", "F#4", "C#5", "F#4", "D4", "A3"],
         ["D3", "F#3", "A3", "C#4"], "D2"),
        # Bm7
        (["B2", "F#3", "B3", "D4", "A4", "D4", "B3", "F#3"],
         ["B2", "D3", "F#3", "A3"], "B1"),
        # Gmaj7
        (["G2", "D3", "G3", "B3", "F#4", "B3", "G3", "D3"],
         ["G2", "B2", "D3", "F#3"], "G2"),
        # A6/9 (resolves gently back to Dmaj7)
        (["A2", "E3", "A3", "C#4", "F#4", "E4", "C#4", "E3"],
         ["A2", "C#3", "E3", "F#3"], "A2"),
    ]

    eighth_sec = beat_sec * 0.5
    for bar_i, (arp_notes, pad_notes, bass_root) in enumerate(bars_spec):
        bar_t = bar_i * bar_sec

        # Soft warm breathing pad under the bar
        pad = synth_warm_pad_chord([note_hz(x) for x in pad_notes], bar_sec * 0.96, velocity=0.19)
        add_stereo_at(buf, pad, int(bar_t * SR))

        # Gentle deep warm bass support on beat 1 and soft beat 3
        b1 = synth_warm_bass(note_hz(bass_root), 2.1 * beat_sec, velocity=0.45)
        add_stereo_at(buf, pan_mono(b1, 0.0), int(bar_t * SR))

        # Acoustic fingerpicked guitar arpeggio (humanized timing & velocity)
        for step_i, g_note in enumerate(arp_notes):
            human_shift = float(rng.uniform(-0.006, 0.006)) if step_i > 0 else 0.0
            t_note = bar_t + step_i * eighth_sec + human_shift
            # Bass thumb stronger on step 0, lyrical peak on step 4
            vel_map = [0.80, 0.58, 0.64, 0.70, 0.78, 0.62, 0.60, 0.54]
            vel = vel_map[step_i] * float(rng.uniform(0.95, 1.05))
            # Let bass thumb ring across the whole bar, arpeggio notes ring warmly 3-4 eighths
            ring_dur = bar_sec * 0.90 if step_i == 0 else eighth_sec * 3.6
            pluck = synth_acoustic_guitar_pluck(note_hz(g_note), ring_dur, velocity=vel, rng=rng)
            pan = -0.22 + 0.08 * (step_i % 5)
            add_stereo_at(buf, pan_mono(pluck, pan), int(t_note * SR))

    buf = warm_room_reverb(buf, wet=0.30, decay=0.50)
    loop = wrap_tail_seamless(buf, loop_n)

    vinyl = make_vinyl_crackle_bed(loop_n, rng, crackle_count=16, level=0.018)
    mix = soft_saturate(circular_lowpass(loop, 4200.0, order=2) + vinyl, drive=1.12)
    return mix


# ---------------------------------------------------------------------------
# Entrypoint
# ---------------------------------------------------------------------------

def main() -> None:
    jobs = [
        # Ambient
        (AUDIO_ROOT / "Ambient" / "amb_rain.wav", gen_amb_rain, 0.58, False),
        (AUDIO_ROOT / "Ambient" / "amb_snow.wav", gen_amb_snow, 0.55, False),
        (AUDIO_ROOT / "Ambient" / "amb_clear.wav", gen_amb_clear, 0.45, False),
        (AUDIO_ROOT / "Ambient" / "amb_train_pass.wav", gen_amb_train_pass, 0.76, False),
        # SFX
        (AUDIO_ROOT / "SFX" / "sfx_pour.wav", gen_sfx_pour, 0.72, False),
        (AUDIO_ROOT / "SFX" / "sfx_brew_steam.wav", gen_sfx_brew_steam, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_ideal.wav", gen_sfx_serve_ideal, 0.80, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_good.wav", gen_sfx_serve_good, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_serve_mismatch.wav", gen_sfx_serve_mismatch, 0.74, False),
        (AUDIO_ROOT / "SFX" / "sfx_coin.wav", gen_sfx_coin, 0.78, False),
        (AUDIO_ROOT / "SFX" / "sfx_ui_click.wav", gen_sfx_ui_click, 0.72, True),
        (AUDIO_ROOT / "SFX" / "sfx_cat_purr.wav", gen_sfx_cat_purr, 0.72, False),
        # Music
        (AUDIO_ROOT / "Music" / "vinyl_default.wav", gen_vinyl_default, 0.76, False),
        (AUDIO_ROOT / "Music" / "vinyl_midnight_jazz.wav", gen_vinyl_midnight_jazz, 0.76, False),
        (AUDIO_ROOT / "Music" / "vinyl_ilya.wav", gen_vinyl_ilya, 0.76, False),
    ]

    print(f"Generating {len(jobs)} procedural WAV audio assets into {AUDIO_ROOT} ...")
    for out_path, fn, peak, is_mono in jobs:
        audio = fn()
        info = write_wav_16bit(out_path, audio, peak=peak, mono=is_mono)
        ch = "mono" if info["channels"] == 1 else "stereo"
        print(
            f"  OK  {info['path']:<48} "
            f"{info['duration_s']:6.2f}s | {info['size_bytes']/1024:7.1f} KB | "
            f"{ch:<6} | peak={info['peak']:.2f} | rms={info['rms']:.3f}"
        )

    print("All 15 WAV files generated successfully.")


if __name__ == "__main__":
    main()
