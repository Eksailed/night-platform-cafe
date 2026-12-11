# «Ночной перрон» (Night Platform Cafe) — Complete Audio & Foley Catalog

All **40** audio assets in `Assets/_Project/Audio/` are studio-normalized **44.1 kHz, 16-bit PCM WAV** files with zero clipping (`peak <= 0.80`), zero DC offset, and verified seamless loop seams (`<= 0.011`) on all 9 looping beds (4 weather ambients + 5 vinyl music tracks).

- **Source & License:** 100% original **CC0 / Public Domain** physically-modeled procedural acoustic synthesis authored specifically for Night Platform Cafe (`Tools/generate_complete_audio_pack.py` and existing vinyl loops in `Assets/_Project/Audio/Music/`). No external copyrighted samples, logins, or attribution restrictions.

---

## 1. Ambient Soundscapes (`Assets/_Project/Audio/Ambient/`) — 5 files

| File | Serialized Field | Duration | Ch | Peak | RMS | Seam | Sound Design & Usage |
| :--- | :--- | ---: | :---: | ---: | ---: | ---: | :--- |
| `Ambient/amb_rain.wav` | `rainLoopClip` | 10.00s | Stereo | 0.580 | 0.119 | 0.0105 | Seamless rain sheet through arched window glass + 78 glass-pane droplet impacts & eaves drips (`WeatherType.Rain`) |
| `Ambient/amb_snow.wav` | `snowLoopClip` | 10.00s | Stereo | 0.540 | 0.113 | 0.0023 | Seamless muffled winter snowfall hush + breathing eaves gusts & frosted air whisper (`WeatherType.Snowstorm`) |
| `Ambient/amb_clear.wav` | `stationAmbientClip` | 10.00s | Stereo | 0.450 | 0.112 | 0.0030 | Seamless peaceful night railway station ambience, faint lamp transformer hum & night breeze (`WeatherType.Clear`) |
| `Ambient/amb_fog.wav` | `fogLoopClip` | 10.00s | Stereo | 0.500 | 0.110 | 0.0031 | **NEW** Seamless damp misty night hush, hollow canopy resonance & distant muffled foghorn echo (`WeatherType.Fog`) |
| `Ambient/amb_train_pass.wav` | `trainPassSfx` | 5.80s | Stereo | 0.780 | 0.124 | 0.0000 | Left-to-right Doppler locomotive rumble, double-bogie track clacks, pneumatic brake hiss & mellow distant two-tone whistle |

---

## 2. Crafting & Barista Foley (`Assets/_Project/Audio/SFX/`) — 11 files

| File | Serialized Field | Playback Method | Duration | Ch | Peak | RMS | Sound Design & Usage |
| :--- | :--- | :--- | ---: | :---: | ---: | ---: | :--- |
| `SFX/sfx_pour_coffee.wav` | `pourCoffeeSfx` | `PlayPourCoffee()` | 0.78s | Stereo | 0.740 | 0.159 | Rich espresso/coffee pour into glass mug with rising cavity resonance & Minnaert bubbles |
| `SFX/sfx_pour.wav` | `pourSfx` | `PlayPour()` | 0.78s | Stereo | 0.740 | 0.159 | Legacy default pour alias synced with upgraded coffee pour (100% backwards-compatible) |
| `SFX/sfx_pour_milk.wav` | `pourMilkSfx` | `PlayPourMilk()` | 0.84s | Stereo | 0.720 | 0.150 | Creamy thicker milk/cream/foam pour with deeper glug-swirl modulation |
| `SFX/sfx_pour_water.wav` | `pourWaterSfx` | `PlayPourWater()` | 0.82s | Stereo | 0.720 | 0.135 | Steaming hot water from copper gooseneck kettle with delicate steam sizzle |
| `SFX/sfx_ice_clink.wav` | `iceClinkSfx` | `PlayIceClink()` | 0.64s | Stereo | 0.780 | 0.107 | Crisp crystalline ice cubes dropping & clinking inside glass mug + tiny splash plop |
| `SFX/sfx_spice_sprinkle.wav` | `spiceSprinkleSfx` | `PlaySpiceSprinkle()` | 0.54s | Stereo | 0.700 | 0.049 | Tactile double wrist-flick glass spice shaker + fine cinnamon/cardamom sprinkle dust |
| `SFX/sfx_pastry_plate.wav` | `pastryPlateSfx` | `PlayPastryPlate()` | 0.68s | Stereo | 0.760 | 0.072 | Delicate glass cloche lift, soft flaky pastry settle & ceramic saucer placed on oak bar |
| `SFX/sfx_grinder_whir.wav` | `grinderWhirSfx` | `PlayGrinder()` | 0.92s | Stereo | 0.740 | 0.151 | Warm brass coffee grinder burr whir + 72 stochastic roasted bean crunches |
| `SFX/sfx_brew_steam.wav` | `brewSteamSfx` | `PlayBrewSteam()` | 1.38s | Stereo | 0.740 | 0.206 | Brass valve click, vibratory espresso pump hum, pressurized steam wand hiss & micro-froth |
| `SFX/sfx_dump_sink.wav` | `dumpSinkSfx` | `PlayDumpSink()` | 0.78s | Stereo | 0.740 | 0.118 | Liquid pour-out splash into stainless bar sink, downward drain glugs & rinse swish |
| `SFX/sfx_mug_serve.wav` | `mugServeSfx` | `PlayMugServe()` | 0.42s | Stereo | 0.780 | 0.087 | Satisfying ceramic/glass mug placed firmly onto solid oak counter + liquid settle |

> **Smart Routing Helper:** `AudioAtmosphereController.PlayIngredientAdd(IngredientSO ingredient)` automatically plays `PlayPastryPlate()`, `PlaySpiceSprinkle()`, `PlayPourWater()`, `PlayPourMilk()`, or `PlayPourCoffee()` based on ingredient category & ID.

---

## 3. Guests, Café & UI Foley (`Assets/_Project/Audio/SFX/`) — 19 files

| File | Serialized Field | Playback Method | Duration | Ch | Peak | RMS | Sound Design & Usage |
| :--- | :--- | :--- | ---: | :---: | ---: | ---: | :--- |
| `SFX/sfx_door_bell.wav` | `doorBellSfx` | `PlayDoorBell()` | 1.18s | Stereo | 0.780 | 0.121 | Cozy brass shopkeeper's hanging door chime (F6 + A6 inharmonic brass bell partials) |
| `SFX/sfx_footsteps_enter.wav` | `footstepsEnterSfx` | `PlayFootstepsEnter()` | 1.12s | Stereo | 0.740 | 0.098 | 4 approaching wooden parquet footsteps panning door → bar counter |
| `SFX/sfx_guest_leave.wav` | `guestLeaveSfx` | `PlayGuestLeave()` | 1.08s | Stereo | 0.720 | 0.096 | 3 receding footsteps + gentle brass door latch click & wooden frame shut |
| `SFX/sfx_ticket_slide.wav` | `ticketSlideSfx` | `PlayTicketSlide()` | 0.38s | Stereo | 0.700 | 0.118 | Crisp cardstock railway ticket sliding across oak bar + corner flick |
| `SFX/sfx_typewriter_tick.wav` | `typewriterTickSfx` | `PlayTypewriterTick()` | 0.06s | Mono | 0.520 | 0.080 | Ultra-soft vintage typewriter/pen-nib dialogue character tick |
| `SFX/sfx_page_flip.wav` | `pageFlipSfx` | `PlayPageFlip()` | 0.46s | Stereo | 0.720 | 0.115 | Authentic parchment page turn panning right → left (Main Menu journal & Recipe Book) |
| `SFX/sfx_clipboard_open.wav` | `clipboardOpenSfx` | `PlayClipboardOpen()` | 0.44s | Stereo | 0.760 | 0.085 | Wooden clipboard thump + brass spring-clip click + order sheet settle (Shop overlay) |
| `SFX/sfx_wax_stamp.wav` | `waxStampSfx` | `PlayWaxStamp()` | 0.42s | Stereo | 0.780 | 0.116 | Muffled weighted brass wax-seal stamp thud + sticky wax release ("Куплено" & Main Menu seal) |
| `SFX/sfx_shop_buy.wav` | `shopBuySfx` | `PlayShopBuy()` | 0.88s | Stereo | 0.800 | 0.136 | Vintage mechanical brass cash register bell ("cha-ching!") + 3 cascading coins |
| `SFX/sfx_coin.wav` | `coinSfx` | `PlayCoin()` | 0.40s | Stereo | 0.780 | 0.136 | Bright warm clinking brass coins (3 staggered metallic pings) |
| `SFX/sfx_serve_ideal.wav` | `serveIdealSfx` | `PlayServeChime(Ideal)` | 1.06s | Stereo | 0.800 | 0.149 | Warm triumphant acoustic-harp & Rhodes/celesta Fmaj9 arpeggio chord |
| `SFX/sfx_serve_good.wav` | `serveStandardSfx` | `PlayServeChime(Good)` | 0.68s | Stereo | 0.780 | 0.171 | Pleasant cozy two-note warm chime (C5 → G5) |
| `SFX/sfx_serve_mismatch.wav` | `serveMismatchSfx` | `PlayServeChime(Mismatch)` | 0.54s | Stereo | 0.740 | 0.192 | Gentle sympathetic muted wooden marimba dip (D4 → A3) |
| `SFX/sfx_patience_warn.wav` | `patienceWarnSfx` | `PlayPatienceWarn()` | 0.54s | Stereo | 0.720 | 0.053 | Subtle vintage brass pocket-watch escapement tick-tock warning |
| `SFX/sfx_cat_purr.wav` | `catPurrSfx` | `PlayCatPurr()` | 1.88s | Stereo | 0.740 | 0.233 | Cozy warm ~25.5 Hz breathing cat purr + affectionate rising chirp ("mrrp!") |
| `SFX/sfx_dawn_chime.wav` | `dawnChimeSfx` | `PlayDawnChime()` | 1.82s | Stereo | 0.780 | 0.175 | Peaceful golden sunrise morning railway station chime (C5–E5–G5–B5–C6 + warm pad) |
| `SFX/sfx_ui_click.wav` | `uiClickSfx` | `PlayUiClick()` | 0.08s | Mono | 0.720 | 0.133 | Crisp warm wooden/brass tactile click |
| `SFX/sfx_ui_hover.wav` | `uiHoverSfx` | `PlayUiHover()` | 0.05s | Mono | 0.380 | 0.087 | Ultra-subtle featherlight wooden hover tick |
| `SFX/sfx_pause_sign.wav` | `pauseSignSfx` | `PlayPauseSign()` | 0.58s | Stereo | 0.740 | 0.087 | Delicate brass hanging chain rattle + wooden "Пауза" plaque double tap |

---

## 4. Cozy Café Vinyl Music (`Assets/_Project/Audio/Music/`) — 5 files (Preserved & Verified)

| File | Serialized Field | Vinyl ID | Duration | Ch | Peak | RMS | Seam |
| :--- | :--- | :--- | ---: | :---: | ---: | ---: | ---: |
| `Music/vinyl_default.wav` | `defaultLoFiTrack` | *(default)* | 13.33s | Stereo | 0.760 | 0.155 | 0.0023 |
| `Music/vinyl_ilya.wav` | `ilyaVinylTrack` | `reward_vinyl_ilya` | 12.63s | Stereo | 0.760 | 0.172 | 0.0025 |
| `Music/vinyl_midnight_jazz.wav` | `midnightJazzTrack` | `music_midnight_jazz` | 14.12s | Stereo | 0.760 | 0.160 | 0.0013 |
| `Music/vinyl_rainy_lofi.wav` | `rainyLofiTrack` | `music_rainy_lofi` | 14.12s | Stereo | 0.760 | 0.188 | 0.0033 |
| `Music/vinyl_station_waltz.wav` | `stationWaltzTrack` | `music_station_waltz` | 13.33s | Stereo | 0.760 | 0.175 | 0.0053 |

---

## 5. Quick Editor & Gameplay Wiring Guide (for Coordinator Integration)

### A. `NightPlatformContentGenerator.cs`
`AudioAtmosphereController.AudioClipBindings` exposes the exact `(FieldName, RelativePath)` list for all 40 clips:
```csharp
foreach (var binding in AudioAtmosphereController.AudioClipBindings)
{
    var prop = audioSo.FindProperty(binding.FieldName);
    if (prop != null)
        prop.objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/" + binding.RelativePath);
}
```

### B. Recommended Gameplay & UI Hooks (`CafeGameController.cs` & UI Views)
- **Guest Arrives (`HandleGuestArrivedAtSlot`):** `audioController.PlayDoorBell();` + `audioController.PlayFootstepsEnter();`
- **Guest Leaves / Timeout (`HandleAdvanceDialogue` post-reaction / `HandleGuestTimedOutAtSlot`):** `audioController.PlayGuestLeave();`
- **Guest Ticket Switch (`HandleGuestSlotSelected`):** `audioController.PlayTicketSlide();`
- **Ingredient Added (`HandleIngredientClicked`):** `audioController.PlayIngredientAdd(ingredient);` (auto-routes Coffee / Milk / Water / Spice / Pastry!)
- **Ice Toggle (`HandleIceToggled`):** `audioController.PlayIceClink();`
- **Brew Start (`HandleBrewHoldStarted`):** `audioController.PlayGrinder();` (for espresso/filter base) + `audioController.PlayBrewSteam();`
- **Dump Cup (`HandleDumpCup`):** `audioController.PlayDumpSink();`
- **Serve Cup (`HandleServeCup`):** `audioController.PlayMugServe();` + `audioController.PlayServeChime(eval.Tier);` + `audioController.PlayCoin();`
- **Low Patience Warning (`RefreshLiveShiftHud`, once per guest below 25%):** `audioController.PlayPatienceWarn();`
- **Recipe Book Open/Close (`HandleOpenRecipeBook` / `HandleCloseRecipeBook`):** `audioController.PlayPageFlip();`
- **Shop Open/Close (`HandleOpenShopDuringShift` / `BeginEveningPrep`):** `audioController.PlayClipboardOpen();`
- **Shop Purchase (`HandlePurchaseUpgrade`):** `audioController.PlayShopBuy();` + `audioController.PlayWaxStamp();`
- **Pause Menu Toggle (`HandleOpenPauseMenu` / `HandleClosePauseMenu`):** `audioController.PlayPauseSign();`
- **Night Completed (`HandleNightCompleted`):** `audioController.PlayDawnChime();`
- **Main Menu Journal / Seal / Hover:** `PlayPageFlip()`, `PlayWaxStamp()`, `PlayUiHover()`, `PlayTypewriterTick()`
