using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Cozy tactile animation controller for the craft station:
    /// - Smooth rising liquid pours (0 -> 1 over 0.28s) with gentle podstakannik settle wobble
    /// - Pooled spice sparkles & tumbling translucent ice cubes (0.42s arc into the glass)
    /// - Espresso machine warm mechanical hum-vibration & periodic rising steam puffs while brewing
    /// - Copper gooseneck kettle pour tilt (-16 deg & spring-back over 0.36s) with warm droplets
    /// - Cozy serve mug upward glide (+34px, 1.06x pop, golden star gleam) with clean snap-back
    /// </summary>
    public class CupCraftAnimator : MonoBehaviour
    {
        public enum CupLayerSlot
        {
            Base = 0,
            Liquid = 1,
            AddIn = 2
        }

        private enum ParticleKind
        {
            Sparkle,
            IceCube,
            SteamPuff,
            WaterDroplet,
            ServeStar
        }

        private struct LayerAnimState
        {
            public Image Image;
            public bool PoseCaptured;
            public Vector2 OrigAnchorMin;
            public Vector2 OrigAnchorMax;
            public Vector2 OrigOffsetMin;
            public Vector2 OrigOffsetMax;
            public bool Animating;
            public float Elapsed;
            public bool LastObservedActive;
            public Color LastObservedColor;
        }

        private struct ParticleItem
        {
            public bool Active;
            public ParticleKind Kind;
            public RectTransform Rect;
            public Image Image;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Gravity;
            public float SwayAmplitude;
            public float SwayFrequency;
            public float SwayPhase;
            public float RotationDeg;
            public float AngularVelocity;
            public float BaseSize;
            public float StartScale;
            public float EndScale;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
        }

        [Header("Mug & Props (Optional)")]
        [SerializeField] private RectTransform mugVisualRoot;
        [SerializeField] private RectTransform espressoMachineRect;
        [SerializeField] private RectTransform hotWaterKettleRect;

        [Header("Cup Liquid Layers (Optional)")]
        [SerializeField] private Image cupBaseLayer;
        [SerializeField] private Image cupLiquidLayer;
        [SerializeField] private Image cupAddInLayer;

        [Header("Particles (Optional)")]
        [SerializeField] private Sprite particleSprite;

        private const int LayerCount = 3;
        private const int MaxParticlePoolSize = 40;

        private const float PourDuration = 0.28f;
        private const float MugWobbleDuration = 0.34f;
        private const float MugWobbleScaleDelta = 0.03f;

        private const float IngredientParticleDuration = 0.42f;

        private const float BrewHumAmplitudeX = 1.6f;
        private const float BrewHumAmplitudeY = 0.8f;
        private const float BrewSteamInterval = 0.18f;

        private const float KettleTiltAngleDeg = -16f;
        private const float KettleTiltDuration = 0.36f;

        private const float ServeGlideHeight = 34f;
        private const float ServeGlidePopDelta = 0.06f;
        private const float ServeGlideDuration = 0.34f;

        private static readonly Color WarmGoldenAmber = new Color(1.00f, 0.86f, 0.44f, 0.96f);
        private static readonly Color SoftSteamIvory = new Color(0.98f, 0.96f, 0.91f, 0.48f);
        private static readonly Color KettleDropletColor = new Color(0.86f, 0.94f, 0.99f, 0.82f);
        private static readonly Color ServeStarGold = new Color(1.00f, 0.88f, 0.42f, 0.96f);
        private static readonly Color ServeStarCream = new Color(1.00f, 0.97f, 0.78f, 0.94f);

        private static Sprite s_softCircleSprite;
        private static Sprite s_iceCubeSprite;
        private static Sprite s_starGleamSprite;

        private readonly LayerAnimState[] _layers = new LayerAnimState[LayerCount];
        private ParticleItem[] _particles;
        private RectTransform _particleContainer;
        private int _activeParticleCount;

        private bool _mugPoseCaptured;
        private Vector2 _mugRestPos;
        private Vector3 _mugRestScale = Vector3.one;

        private bool _espressoPoseCaptured;
        private Vector2 _espressoRestPos;

        private bool _kettlePoseCaptured;
        private Quaternion _kettleRestRotation = Quaternion.identity;

        private bool _mugWobbleActive;
        private float _mugWobbleElapsed;
        private float _mugWobbleIntensity = 1f;

        private bool _serveGlideActive;
        private float _serveGlideElapsed;

        private bool _isBrewingActive;
        private float _brewHumElapsed;
        private float _brewSteamTimer;
        private bool _brewSteamToggle;

        private bool _kettleTiltActive;
        private float _kettleTiltElapsed;

        private void Awake()
        {
            CaptureAllRestPoses();
        }

        private void OnDisable()
        {
            _isBrewingActive = false;
            _brewHumElapsed = 0f;
            _brewSteamTimer = 0f;

            _mugWobbleActive = false;
            _mugWobbleElapsed = 0f;

            _serveGlideActive = false;
            _serveGlideElapsed = 0f;

            _kettleTiltActive = false;
            _kettleTiltElapsed = 0f;

            RestoreAllRestPoses();
            ClearAllParticles();
        }

        /// <summary>
        /// Binds missing references from CraftStationView without overwriting explicitly serialized fields.
        /// </summary>
        public void BindFallbackReferences(
            Image fallbackBaseLayer,
            Image fallbackLiquidLayer,
            Image fallbackAddInLayer,
            RectTransform fallbackKettleRect)
        {
            if (cupBaseLayer == null && fallbackBaseLayer != null)
                cupBaseLayer = fallbackBaseLayer;
            if (cupLiquidLayer == null && fallbackLiquidLayer != null)
                cupLiquidLayer = fallbackLiquidLayer;
            if (cupAddInLayer == null && fallbackAddInLayer != null)
                cupAddInLayer = fallbackAddInLayer;
            if (hotWaterKettleRect == null && fallbackKettleRect != null)
                hotWaterKettleRect = fallbackKettleRect;

            if (mugVisualRoot == null)
            {
                if (cupBaseLayer != null && cupBaseLayer.transform.parent != null)
                {
                    Transform candidate = cupBaseLayer.transform.parent;
                    if (candidate.GetComponent<Mask>() != null && candidate.parent != null)
                        candidate = candidate.parent;
                    mugVisualRoot = candidate as RectTransform;
                }

                if (mugVisualRoot == null)
                {
                    Transform foundMug = transform.Find("CenterCupZone/MugVisualRoot");
                    if (foundMug != null)
                        mugVisualRoot = foundMug as RectTransform;
                }
            }

            if (espressoMachineRect == null)
            {
                Transform foundMachine = transform.Find("EspressoMachineZone/BrassEspressoMachine");
                if (foundMachine != null)
                    espressoMachineRect = foundMachine as RectTransform;
            }

            CaptureAllRestPoses();
        }

        /// <summary>
        /// Smoothly rises the specified cup liquid layer from 0 -> 1 over 0.28s with a cozy settle wobble.
        /// </summary>
        public void PlayLayerPour(CupLayerSlot slot)
        {
            int idx = (int)slot;
            if (idx < 0 || idx >= LayerCount)
                return;

            CaptureAllRestPoses();

            Image img = GetLayerImage(slot);
            if (img == null)
                return;

            CaptureLayerPoseIfNeeded(idx, img);

            if (!Application.isPlaying)
            {
                RestoreLayerPose(idx);
                SyncLayerObservation(idx, img);
                return;
            }

            if (_serveGlideActive)
                FinishServeGlideImmediate();

            _layers[idx].Animating = true;
            _layers[idx].Elapsed = 0f;
            SyncLayerObservation(idx, img);

            // Start cleanly from the bottom edge of the layer so there is no 1-frame full-height flash
            ApplyLayerPourProgress(idx, 0f);
            TriggerMugWobble(1f);
        }

        /// <summary>
        /// Cancels any active pour on the slot and restores its exact resting anchors.
        /// </summary>
        public void ResetLayer(CupLayerSlot slot)
        {
            int idx = (int)slot;
            if (idx < 0 || idx >= LayerCount)
                return;

            Image img = GetLayerImage(slot);
            if (img != null)
                CaptureLayerPoseIfNeeded(idx, img);

            _layers[idx].Animating = false;
            _layers[idx].Elapsed = 0f;
            RestoreLayerPose(idx);

            if (img != null)
                SyncLayerObservation(idx, img);
        }

        /// <summary>
        /// Cancels all layer pour animations and restores exact resting anchors for all layers.
        /// </summary>
        public void ResetAllLayers()
        {
            ResetLayer(CupLayerSlot.Base);
            ResetLayer(CupLayerSlot.Liquid);
            ResetLayer(CupLayerSlot.AddIn);
        }

        /// <summary>
        /// Spawns 5-7 lightweight pooled UI sparkles (for spices/syrups) or tumbling translucent ice cubes
        /// above the mug rim that arc/fall into the glass over 0.42s and fade smoothly.
        /// </summary>
        public void SpawnIngredientParticles(Color tint, bool isIce)
        {
            if (!Application.isPlaying)
                return;

            CaptureAllRestPoses();
            EnsureParticlePool();
            if (_particleContainer == null)
                return;

            Vector2 rimCenter;
            float spreadX;
            if (TryGetLocalPointFromRect(mugVisualRoot, new Vector2(0.50f, 0.88f), out rimCenter))
            {
                Vector2 leftEdge;
                Vector2 rightEdge;
                if (TryGetLocalPointFromRect(mugVisualRoot, new Vector2(0.22f, 0.88f), out leftEdge) &&
                    TryGetLocalPointFromRect(mugVisualRoot, new Vector2(0.78f, 0.88f), out rightEdge))
                {
                    spreadX = Mathf.Max(22f, Mathf.Abs(rightEdge.x - leftEdge.x) * 0.5f);
                }
                else
                {
                    spreadX = 40f;
                }
            }
            else
            {
                rimCenter = new Vector2(0f, 36f);
                spreadX = 40f;
            }

            int count = Random.Range(5, 8); // 5-7 particles
            for (int i = 0; i < count; i++)
            {
                float normalizedIndex = count > 1 ? ((i / (float)(count - 1)) * 2f - 1f) : 0f;
                float xJitter = Random.Range(-spreadX * 0.25f, spreadX * 0.25f);
                float offsetX = (normalizedIndex * spreadX * 0.82f) + xJitter;
                float offsetY = Random.Range(6f, 24f);

                if (isIce)
                {
                    Color cubeTint = Color.Lerp(tint, new Color(0.90f, 0.97f, 1f, 0.94f), Random.Range(0.05f, 0.35f));
                    cubeTint.a = Mathf.Clamp(tint.a, 0.72f, 0.95f);

                    SpawnPooledParticle(
                        kind: ParticleKind.IceCube,
                        sprite: GetIceCubeSprite(),
                        position: rimCenter + new Vector2(offsetX, offsetY + 8f),
                        velocity: new Vector2(-offsetX * 0.75f + Random.Range(-16f, 16f), Random.Range(24f, 52f)),
                        gravity: Random.Range(-640f, -520f),
                        swayAmp: 0f,
                        swayFreq: 0f,
                        rotationDeg: Random.Range(0f, 360f),
                        angularVel: (Random.value < 0.5f ? -1f : 1f) * Random.Range(190f, 350f),
                        baseSize: Random.Range(13f, 18f),
                        startScale: 0.85f,
                        endScale: 0.92f,
                        color: cubeTint,
                        duration: IngredientParticleDuration + Random.Range(-0.03f, 0.04f));
                }
                else
                {
                    Color sparkleTint = Color.Lerp(tint, WarmGoldenAmber, Random.Range(0.22f, 0.48f));
                    sparkleTint.a = 0.95f;

                    SpawnPooledParticle(
                        kind: ParticleKind.Sparkle,
                        sprite: particleSprite != null ? particleSprite : GetSoftCircleSprite(),
                        position: rimCenter + new Vector2(offsetX, offsetY),
                        velocity: new Vector2(-offsetX * 0.95f + Random.Range(-18f, 18f), Random.Range(18f, 44f)),
                        gravity: Random.Range(-450f, -340f),
                        swayAmp: Random.Range(3f, 7f),
                        swayFreq: Random.Range(9f, 14f),
                        rotationDeg: Random.Range(0f, 360f),
                        angularVel: Random.Range(-140f, 140f),
                        baseSize: Random.Range(8.5f, 14f),
                        startScale: 0.75f,
                        endScale: 0.45f,
                        color: sparkleTint,
                        duration: IngredientParticleDuration + Random.Range(-0.03f, 0.04f));
                }
            }

            if (isIce)
                TriggerMugWobble(0.65f);
        }

        /// <summary>
        /// Toggles espresso machine warm hum-vibration (+/-1.6px X, +/-0.8px Y) and periodic rising steam puffs (0.18s).
        /// Restores exact resting anchoredPosition immediately when deactivated.
        /// </summary>
        public void SetBrewingActive(bool active)
        {
            CaptureAllRestPoses();

            if (!Application.isPlaying)
                active = false;

            if (_isBrewingActive == active)
                return;

            _isBrewingActive = active;

            if (_isBrewingActive)
            {
                _brewHumElapsed = 0f;
                // Emit the first steam puff almost immediately, then every 0.18s
                _brewSteamTimer = BrewSteamInterval - 0.04f;
            }
            else
            {
                RestoreEspressoRestPose();
            }
        }

        /// <summary>
        /// Gently tilts the copper kettle -16 degrees toward the mug and springs back to 0 over 0.36s,
        /// spawning 4 tiny warm steam/water droplets.
        /// </summary>
        public void PlayKettleTilt()
        {
            if (!Application.isPlaying)
                return;

            CaptureAllRestPoses();
            _kettleTiltActive = true;
            _kettleTiltElapsed = 0f;

            SpawnKettleDroplets();
        }

        /// <summary>
        /// Plays a cozy serve flourish on mugVisualRoot: glides gently upward +34px with a subtle 1.06x pop
        /// and soft golden star gleam, then snaps cleanly back for the next empty cup.
        /// </summary>
        public void PlayServeGlide()
        {
            if (!Application.isPlaying)
                return;

            CaptureAllRestPoses();
            _mugWobbleActive = false;
            _mugWobbleElapsed = 0f;
            _serveGlideActive = true;
            _serveGlideElapsed = 0f;

            SpawnServeStarGleam();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f)
                return;

            ObserveExternalLayerChanges();
            UpdateLayerPours(dt);
            UpdateMugTransform(dt);
            UpdateEspressoBrewHum(dt);
            UpdateKettleTilt(dt);
            UpdateParticles(dt);
        }

        private void ObserveExternalLayerChanges()
        {
            for (int i = 0; i < LayerCount; i++)
            {
                Image img = GetLayerImage((CupLayerSlot)i);
                if (img == null)
                    continue;

                CaptureLayerPoseIfNeeded(i, img);

                bool isActive = img.gameObject.activeSelf;
                Color currentColor = img.color;

                if (!isActive)
                {
                    if (_layers[i].Animating || _layers[i].LastObservedActive)
                    {
                        _layers[i].Animating = false;
                        _layers[i].Elapsed = 0f;
                        RestoreLayerPose(i);
                    }

                    _layers[i].LastObservedActive = false;
                    _layers[i].LastObservedColor = currentColor;
                    continue;
                }

                bool becameVisible = !_layers[i].LastObservedActive;
                bool colorChanged = !ColorsNearlyEqual(currentColor, _layers[i].LastObservedColor);

                if (becameVisible || colorChanged)
                {
                    PlayLayerPour((CupLayerSlot)i);
                }
                else
                {
                    _layers[i].LastObservedActive = true;
                    _layers[i].LastObservedColor = currentColor;
                }
            }
        }

        private void UpdateLayerPours(float dt)
        {
            for (int i = 0; i < LayerCount; i++)
            {
                if (!_layers[i].Animating)
                    continue;

                Image img = _layers[i].Image;
                if (img == null || !img.gameObject.activeSelf)
                {
                    _layers[i].Animating = false;
                    _layers[i].Elapsed = 0f;
                    RestoreLayerPose(i);
                    continue;
                }

                _layers[i].Elapsed += dt;
                float t = Mathf.Clamp01(_layers[i].Elapsed / PourDuration);
                float eased = EaseOutCubic(t);
                ApplyLayerPourProgress(i, eased);

                if (t >= 1f)
                {
                    _layers[i].Animating = false;
                    _layers[i].Elapsed = 0f;
                    RestoreLayerPose(i);
                }
            }
        }

        private void UpdateMugTransform(float dt)
        {
            if (mugVisualRoot == null)
                return;

            CaptureMugPoseIfNeeded();

            if (_serveGlideActive)
            {
                _serveGlideElapsed += dt;
                float t = Mathf.Clamp01(_serveGlideElapsed / ServeGlideDuration);

                if (t >= 1f)
                {
                    FinishServeGlideImmediate();
                    return;
                }

                // Smooth upward glide (+34px) with subtle 1.06x pop crest
                float glideEased = EaseOutCubic(t);
                float popCurve = Mathf.Sin(t * Mathf.PI);
                float scaleFactor = 1f + (ServeGlidePopDelta * popCurve);

                mugVisualRoot.anchoredPosition = _mugRestPos + new Vector2(0f, ServeGlideHeight * glideEased);
                mugVisualRoot.localScale = _mugRestScale * scaleFactor;
                return;
            }

            if (_mugWobbleActive)
            {
                _mugWobbleElapsed += dt;
                float t = Mathf.Clamp01(_mugWobbleElapsed / MugWobbleDuration);

                if (t >= 1f)
                {
                    _mugWobbleActive = false;
                    _mugWobbleElapsed = 0f;
                    mugVisualRoot.anchoredPosition = _mugRestPos;
                    mugVisualRoot.localScale = _mugRestScale;
                    return;
                }

                // Cozy damped settle wobble: starts at (1.03, 0.97) and settles gently back to (1, 1)
                float decay = (1f - t) * (1f - t);
                float wave = Mathf.Cos(t * Mathf.PI * 2.5f) * decay * _mugWobbleIntensity;
                float sx = 1f + (MugWobbleScaleDelta * wave);
                float sy = 1f - (MugWobbleScaleDelta * wave);

                mugVisualRoot.anchoredPosition = _mugRestPos;
                mugVisualRoot.localScale = new Vector3(_mugRestScale.x * sx, _mugRestScale.y * sy, _mugRestScale.z);
            }
        }

        private void UpdateEspressoBrewHum(float dt)
        {
            if (!_isBrewingActive)
                return;

            _brewHumElapsed += dt;

            if (espressoMachineRect != null)
            {
                CaptureEspressoPoseIfNeeded();
                float humX = ((Mathf.Sin(_brewHumElapsed * 62f) * 0.72f) + (Mathf.Sin(_brewHumElapsed * 103f) * 0.28f)) * BrewHumAmplitudeX;
                float humY = ((Mathf.Cos(_brewHumElapsed * 77f) * 0.68f) + (Mathf.Sin(_brewHumElapsed * 127f) * 0.32f)) * BrewHumAmplitudeY;
                espressoMachineRect.anchoredPosition = _espressoRestPos + new Vector2(humX, humY);
            }

            _brewSteamTimer += dt;
            if (_brewSteamTimer >= BrewSteamInterval)
            {
                _brewSteamTimer -= BrewSteamInterval;
                SpawnBrewSteamPuff();
            }
        }

        private void UpdateKettleTilt(float dt)
        {
            if (!_kettleTiltActive)
                return;

            if (hotWaterKettleRect == null)
            {
                _kettleTiltActive = false;
                return;
            }

            CaptureKettlePoseIfNeeded();
            _kettleTiltElapsed += dt;
            float t = Mathf.Clamp01(_kettleTiltElapsed / KettleTiltDuration);

            if (t >= 1f)
            {
                _kettleTiltActive = false;
                _kettleTiltElapsed = 0f;
                hotWaterKettleRect.localRotation = _kettleRestRotation;
                return;
            }

            const float tiltInRatio = 0.36f;
            float angleDeg;
            if (t <= tiltInRatio)
            {
                float u = t / tiltInRatio;
                angleDeg = KettleTiltAngleDeg * EaseOutCubic(u);
            }
            else
            {
                float u = (t - tiltInRatio) / (1f - tiltInRatio);
                float decay = (1f - u) * (1f - u);
                // Cozy damped spring-back from -16 deg through a subtle overshoot to exact 0 deg
                angleDeg = KettleTiltAngleDeg * Mathf.Cos(u * Mathf.PI * 1.18f) * decay;
            }

            hotWaterKettleRect.localRotation = _kettleRestRotation * Quaternion.Euler(0f, 0f, angleDeg);
        }

        private void UpdateParticles(float dt)
        {
            if (_particles == null || _activeParticleCount == 0)
                return;

            for (int i = 0; i < _particles.Length; i++)
            {
                if (!_particles[i].Active)
                    continue;

                ParticleItem p = _particles[i];
                p.Elapsed += dt;

                if (p.Elapsed >= p.Duration || p.Rect == null || p.Image == null)
                {
                    DeactivateParticle(i);
                    continue;
                }

                float t = Mathf.Clamp01(p.Elapsed / p.Duration);

                p.Velocity.y += p.Gravity * dt;
                p.Position += p.Velocity * dt;
                p.RotationDeg += p.AngularVelocity * dt;

                float swayX = p.SwayAmplitude > 0f
                    ? Mathf.Sin((p.Elapsed * p.SwayFrequency) + p.SwayPhase) * p.SwayAmplitude
                    : 0f;

                p.Rect.anchoredPosition = p.Position + new Vector2(swayX, 0f);
                p.Rect.localEulerAngles = new Vector3(0f, 0f, p.RotationDeg);

                float scale = Mathf.Lerp(p.StartScale, p.EndScale, t);
                float alphaFactor;

                switch (p.Kind)
                {
                    case ParticleKind.SteamPuff:
                        alphaFactor = Mathf.Sin(t * Mathf.PI);
                        break;

                    case ParticleKind.ServeStar:
                        float twinkle = 0.84f + (0.24f * Mathf.Sin(t * Mathf.PI * 3.5f));
                        scale *= twinkle;
                        alphaFactor = t < 0.16f ? (t / 0.16f) : (1f - ((t - 0.16f) / 0.84f));
                        alphaFactor = Mathf.Clamp01(alphaFactor);
                        break;

                    case ParticleKind.IceCube:
                        alphaFactor = t < 0.12f ? (t / 0.12f) : (t > 0.68f ? (1f - ((t - 0.68f) / 0.32f)) : 1f);
                        break;

                    default:
                        // Sparkle & WaterDroplet: brisk fade-in, smooth fade-out over the last 38%
                        alphaFactor = t < 0.14f ? (t / 0.14f) : (t > 0.62f ? (1f - ((t - 0.62f) / 0.38f)) : 1f);
                        if (p.Kind == ParticleKind.Sparkle)
                            scale *= 0.90f + (0.16f * Mathf.Sin(t * Mathf.PI * 4f));
                        break;
                }

                p.Rect.localScale = new Vector3(scale, scale, 1f);

                Color c = p.BaseColor;
                c.a = p.BaseColor.a * Mathf.Clamp01(alphaFactor);
                p.Image.color = c;

                _particles[i] = p;
            }
        }

        private void SpawnBrewSteamPuff()
        {
            EnsureParticlePool();
            if (_particleContainer == null)
                return;

            Vector2 origin = Vector2.zero;
            bool hasOrigin = false;

            bool preferMachine = _brewSteamToggle;
            _brewSteamToggle = !_brewSteamToggle;

            if (preferMachine && espressoMachineRect != null)
            {
                hasOrigin = TryGetLocalPointFromRect(
                    espressoMachineRect,
                    new Vector2(Random.Range(0.46f, 0.72f), Random.Range(0.62f, 0.80f)),
                    out origin);
            }

            if (!hasOrigin && mugVisualRoot != null)
            {
                hasOrigin = TryGetLocalPointFromRect(
                    mugVisualRoot,
                    new Vector2(Random.Range(0.32f, 0.68f), 0.88f),
                    out origin);
            }

            if (!hasOrigin && espressoMachineRect != null)
            {
                hasOrigin = TryGetLocalPointFromRect(
                    espressoMachineRect,
                    new Vector2(Random.Range(0.46f, 0.72f), Random.Range(0.62f, 0.80f)),
                    out origin);
            }

            if (!hasOrigin)
                return;

            Color puffColor = SoftSteamIvory;
            puffColor.a = Random.Range(0.36f, 0.52f);

            SpawnPooledParticle(
                kind: ParticleKind.SteamPuff,
                sprite: particleSprite != null ? particleSprite : GetSoftCircleSprite(),
                position: origin,
                velocity: new Vector2(Random.Range(-10f, 12f), Random.Range(44f, 66f)),
                gravity: 6f,
                swayAmp: Random.Range(6f, 12f),
                swayFreq: Random.Range(4.2f, 6.2f),
                rotationDeg: Random.Range(0f, 360f),
                angularVel: Random.Range(-32f, 32f),
                baseSize: Random.Range(16f, 24f),
                startScale: 0.62f,
                endScale: 1.55f,
                color: puffColor,
                duration: Random.Range(0.58f, 0.76f));
        }

        private void SpawnKettleDroplets()
        {
            EnsureParticlePool();
            if (_particleContainer == null)
                return;

            Vector2 spoutOrigin;
            bool hasOrigin = TryGetLocalPointFromRect(hotWaterKettleRect, new Vector2(0.16f, 0.72f), out spoutOrigin);
            if (!hasOrigin)
                hasOrigin = TryGetLocalPointFromRect(mugVisualRoot, new Vector2(0.68f, 0.90f), out spoutOrigin);
            if (!hasOrigin)
                return;

            // 2 warm water droplets arcing gently toward the mug + 2 tiny warm steam puffs rising
            for (int i = 0; i < 2; i++)
            {
                SpawnPooledParticle(
                    kind: ParticleKind.WaterDroplet,
                    sprite: particleSprite != null ? particleSprite : GetSoftCircleSprite(),
                    position: spoutOrigin + new Vector2(Random.Range(-6f, 4f), Random.Range(-4f, 8f)),
                    velocity: new Vector2(Random.Range(-74f, -40f), Random.Range(14f, 36f)),
                    gravity: Random.Range(-420f, -340f),
                    swayAmp: 0f,
                    swayFreq: 0f,
                    rotationDeg: 0f,
                    angularVel: 0f,
                    baseSize: Random.Range(7f, 10f),
                    startScale: 0.95f,
                    endScale: 0.50f,
                    color: KettleDropletColor,
                    duration: Random.Range(0.32f, 0.40f));
            }

            for (int i = 0; i < 2; i++)
            {
                Color warmSteam = SoftSteamIvory;
                warmSteam.a = 0.50f;
                SpawnPooledParticle(
                    kind: ParticleKind.SteamPuff,
                    sprite: particleSprite != null ? particleSprite : GetSoftCircleSprite(),
                    position: spoutOrigin + new Vector2(Random.Range(-10f, 6f), Random.Range(2f, 12f)),
                    velocity: new Vector2(Random.Range(-22f, -4f), Random.Range(38f, 58f)),
                    gravity: 4f,
                    swayAmp: Random.Range(4f, 8f),
                    swayFreq: Random.Range(4.5f, 6.5f),
                    rotationDeg: Random.Range(0f, 360f),
                    angularVel: Random.Range(-40f, 40f),
                    baseSize: Random.Range(12f, 17f),
                    startScale: 0.65f,
                    endScale: 1.45f,
                    color: warmSteam,
                    duration: Random.Range(0.42f, 0.54f));
            }
        }

        private void SpawnServeStarGleam()
        {
            EnsureParticlePool();
            if (_particleContainer == null)
                return;

            Vector2 center;
            if (!TryGetLocalPointFromRect(mugVisualRoot, new Vector2(0.50f, 0.68f), out center))
                return;

            Sprite starSprite = particleSprite != null ? particleSprite : GetStarGleamSprite();
            const int starCount = 6;
            for (int i = 0; i < starCount; i++)
            {
                float angle = ((i / (float)starCount) * Mathf.PI * 2f) + Random.Range(-0.22f, 0.22f);
                float radiusX = Random.Range(24f, 52f);
                float radiusY = Random.Range(16f, 40f);
                Vector2 offset = new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
                Color starColor = (i % 2 == 0) ? ServeStarGold : ServeStarCream;

                SpawnPooledParticle(
                    kind: ParticleKind.ServeStar,
                    sprite: starSprite,
                    position: center + offset,
                    velocity: new Vector2(offset.x * 0.55f, Random.Range(34f, 66f)),
                    gravity: -28f,
                    swayAmp: Random.Range(2f, 5f),
                    swayFreq: Random.Range(5f, 8f),
                    rotationDeg: Random.Range(0f, 45f),
                    angularVel: Random.Range(-90f, 90f),
                    baseSize: Random.Range(12f, 18f),
                    startScale: 0.55f,
                    endScale: 1.15f,
                    color: starColor,
                    duration: Random.Range(0.38f, 0.50f));
            }
        }

        private void TriggerMugWobble(float intensity)
        {
            if (mugVisualRoot == null || _serveGlideActive)
                return;

            CaptureMugPoseIfNeeded();
            _mugWobbleActive = true;
            _mugWobbleElapsed = 0f;
            _mugWobbleIntensity = Mathf.Clamp(intensity, 0.25f, 1.35f);
        }

        private void FinishServeGlideImmediate()
        {
            _serveGlideActive = false;
            _serveGlideElapsed = 0f;
            RestoreMugRestPose();
        }

        private void EnsureParticlePool()
        {
            if (_particleContainer == null)
            {
                var containerGo = new GameObject("CraftAnimParticles", typeof(RectTransform), typeof(LayoutElement));
                containerGo.transform.SetParent(transform, false);
                containerGo.transform.SetAsLastSibling();

                var le = containerGo.GetComponent<LayoutElement>();
                le.ignoreLayout = true;

                _particleContainer = containerGo.GetComponent<RectTransform>();
                _particleContainer.anchorMin = Vector2.zero;
                _particleContainer.anchorMax = Vector2.one;
                _particleContainer.offsetMin = Vector2.zero;
                _particleContainer.offsetMax = Vector2.zero;
            }

            if (_particles == null)
                _particles = new ParticleItem[MaxParticlePoolSize];
        }

        private void SpawnPooledParticle(
            ParticleKind kind,
            Sprite sprite,
            Vector2 position,
            Vector2 velocity,
            float gravity,
            float swayAmp,
            float swayFreq,
            float rotationDeg,
            float angularVel,
            float baseSize,
            float startScale,
            float endScale,
            Color color,
            float duration)
        {
            if (_particles == null || _particleContainer == null)
                return;

            int slot = AcquireParticleSlot();
            ParticleItem p = _particles[slot];

            if (p.Rect == null || p.Image == null)
            {
                var go = new GameObject($"CraftParticle_{slot}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_particleContainer, false);
                p.Rect = go.GetComponent<RectTransform>();
                p.Rect.anchorMin = new Vector2(0.5f, 0.5f);
                p.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                p.Rect.pivot = new Vector2(0.5f, 0.5f);

                p.Image = go.GetComponent<Image>();
                p.Image.raycastTarget = false;
            }

            if (!p.Active)
                _activeParticleCount++;

            p.Active = true;
            p.Kind = kind;
            p.Position = position;
            p.Velocity = velocity;
            p.Gravity = gravity;
            p.SwayAmplitude = swayAmp;
            p.SwayFrequency = swayFreq;
            p.SwayPhase = Random.Range(0f, Mathf.PI * 2f);
            p.RotationDeg = rotationDeg;
            p.AngularVelocity = angularVel;
            p.BaseSize = baseSize;
            p.StartScale = startScale;
            p.EndScale = endScale;
            p.BaseColor = color;
            p.Elapsed = 0f;
            p.Duration = Mathf.Max(0.08f, duration);

            p.Image.sprite = sprite;
            p.Image.preserveAspect = true;
            p.Image.color = new Color(color.r, color.g, color.b, 0f);
            p.Rect.sizeDelta = new Vector2(baseSize, baseSize);
            p.Rect.anchoredPosition = position;
            p.Rect.localEulerAngles = new Vector3(0f, 0f, rotationDeg);
            p.Rect.localScale = new Vector3(startScale, startScale, 1f);

            if (!p.Rect.gameObject.activeSelf)
                p.Rect.gameObject.SetActive(true);

            _particles[slot] = p;
        }

        private int AcquireParticleSlot()
        {
            int recycleCandidate = 0;
            float highestProgress = -1f;

            for (int i = 0; i < _particles.Length; i++)
            {
                if (!_particles[i].Active)
                    return i;

                float progress = _particles[i].Duration > 0f
                    ? (_particles[i].Elapsed / _particles[i].Duration)
                    : 1f;
                if (progress > highestProgress)
                {
                    highestProgress = progress;
                    recycleCandidate = i;
                }
            }

            return recycleCandidate;
        }

        private void DeactivateParticle(int index)
        {
            if (_particles == null || index < 0 || index >= _particles.Length)
                return;

            if (_particles[index].Active)
            {
                _particles[index].Active = false;
                if (_activeParticleCount > 0)
                    _activeParticleCount--;
            }

            if (_particles[index].Rect != null && _particles[index].Rect.gameObject.activeSelf)
                _particles[index].Rect.gameObject.SetActive(false);
        }

        private void ClearAllParticles()
        {
            if (_particles == null)
                return;

            for (int i = 0; i < _particles.Length; i++)
                DeactivateParticle(i);

            _activeParticleCount = 0;
        }

        private bool TryGetLocalPointFromRect(RectTransform source, Vector2 normalizedPos, out Vector2 localPos)
        {
            localPos = Vector2.zero;
            if (source == null || _particleContainer == null)
                return false;

            Rect r = source.rect;
            Vector3 sourceLocal = new Vector3(
                Mathf.Lerp(r.xMin, r.xMax, normalizedPos.x),
                Mathf.Lerp(r.yMin, r.yMax, normalizedPos.y),
                0f);
            Vector3 world = source.TransformPoint(sourceLocal);
            Vector3 local = _particleContainer.InverseTransformPoint(world);
            localPos = new Vector2(local.x, local.y);
            return true;
        }

        private Image GetLayerImage(CupLayerSlot slot)
        {
            switch (slot)
            {
                case CupLayerSlot.Base: return cupBaseLayer;
                case CupLayerSlot.Liquid: return cupLiquidLayer;
                case CupLayerSlot.AddIn: return cupAddInLayer;
                default: return null;
            }
        }

        private void CaptureAllRestPoses()
        {
            CaptureMugPoseIfNeeded();
            CaptureEspressoPoseIfNeeded();
            CaptureKettlePoseIfNeeded();

            for (int i = 0; i < LayerCount; i++)
            {
                Image img = GetLayerImage((CupLayerSlot)i);
                if (img != null)
                    CaptureLayerPoseIfNeeded(i, img);
            }
        }

        private void CaptureMugPoseIfNeeded()
        {
            if (_mugPoseCaptured || mugVisualRoot == null)
                return;

            _mugRestPos = mugVisualRoot.anchoredPosition;
            Vector3 s = mugVisualRoot.localScale;
            _mugRestScale = s.sqrMagnitude > 0.0001f ? s : Vector3.one;
            _mugPoseCaptured = true;
        }

        private void CaptureEspressoPoseIfNeeded()
        {
            if (_espressoPoseCaptured || espressoMachineRect == null)
                return;

            _espressoRestPos = espressoMachineRect.anchoredPosition;
            _espressoPoseCaptured = true;
        }

        private void CaptureKettlePoseIfNeeded()
        {
            if (_kettlePoseCaptured || hotWaterKettleRect == null)
                return;

            _kettleRestRotation = hotWaterKettleRect.localRotation;
            _kettlePoseCaptured = true;
        }

        private void CaptureLayerPoseIfNeeded(int index, Image img)
        {
            if (img == null)
                return;

            if (_layers[index].PoseCaptured && ReferenceEquals(_layers[index].Image, img))
                return;

            RectTransform rt = img.rectTransform;
            _layers[index].Image = img;
            _layers[index].OrigAnchorMin = rt.anchorMin;
            _layers[index].OrigAnchorMax = rt.anchorMax;
            _layers[index].OrigOffsetMin = rt.offsetMin;
            _layers[index].OrigOffsetMax = rt.offsetMax;
            _layers[index].PoseCaptured = true;
            _layers[index].LastObservedActive = img.gameObject.activeSelf;
            _layers[index].LastObservedColor = img.color;
        }

        private void SyncLayerObservation(int index, Image img)
        {
            if (img == null)
                return;

            _layers[index].LastObservedActive = img.gameObject.activeSelf;
            _layers[index].LastObservedColor = img.color;
        }

        private void ApplyLayerPourProgress(int index, float progress01)
        {
            if (!_layers[index].PoseCaptured || _layers[index].Image == null)
                return;

            RectTransform rt = _layers[index].Image.rectTransform;
            Vector2 origMin = _layers[index].OrigAnchorMin;
            Vector2 origMax = _layers[index].OrigAnchorMax;

            float yMax = Mathf.Lerp(origMin.y, origMax.y, Mathf.Clamp01(progress01));
            rt.anchorMin = origMin;
            rt.anchorMax = new Vector2(origMax.x, yMax);
            rt.offsetMin = _layers[index].OrigOffsetMin;
            rt.offsetMax = _layers[index].OrigOffsetMax;
        }

        private void RestoreLayerPose(int index)
        {
            if (!_layers[index].PoseCaptured || _layers[index].Image == null)
                return;

            RectTransform rt = _layers[index].Image.rectTransform;
            rt.anchorMin = _layers[index].OrigAnchorMin;
            rt.anchorMax = _layers[index].OrigAnchorMax;
            rt.offsetMin = _layers[index].OrigOffsetMin;
            rt.offsetMax = _layers[index].OrigOffsetMax;
        }

        private void RestoreMugRestPose()
        {
            if (_mugPoseCaptured && mugVisualRoot != null)
            {
                mugVisualRoot.anchoredPosition = _mugRestPos;
                mugVisualRoot.localScale = _mugRestScale;
            }
        }

        private void RestoreEspressoRestPose()
        {
            if (_espressoPoseCaptured && espressoMachineRect != null)
                espressoMachineRect.anchoredPosition = _espressoRestPos;
        }

        private void RestoreKettleRestPose()
        {
            if (_kettlePoseCaptured && hotWaterKettleRect != null)
                hotWaterKettleRect.localRotation = _kettleRestRotation;
        }

        private void RestoreAllRestPoses()
        {
            RestoreMugRestPose();
            RestoreEspressoRestPose();
            RestoreKettleRestPose();

            for (int i = 0; i < LayerCount; i++)
            {
                _layers[i].Animating = false;
                _layers[i].Elapsed = 0f;
                RestoreLayerPose(i);
            }
        }

        private static bool ColorsNearlyEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.004f &&
                   Mathf.Abs(a.g - b.g) < 0.004f &&
                   Mathf.Abs(a.b - b.b) < 0.004f &&
                   Mathf.Abs(a.a - b.a) < 0.004f;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - (inv * inv * inv);
        }

        private static Sprite GetSoftCircleSprite()
        {
            if (s_softCircleSprite != null)
                return s_softCircleSprite;

            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha *= alpha;
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            s_softCircleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_softCircleSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_softCircleSprite;
        }

        private static Sprite GetIceCubeSprite()
        {
            if (s_iceCubeSprite != null)
                return s_iceCubeSprite;

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool corner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                    if (corner)
                    {
                        pixels[(y * size) + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    bool isBorder = x <= 1 || x >= size - 2 || y <= 1 || y >= size - 2;
                    bool isHighlight = (x >= 2 && x <= 5 && y >= size - 6 && y <= size - 3);
                    byte alpha = isHighlight ? (byte)255 : (isBorder ? (byte)235 : (byte)190);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            s_iceCubeSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_iceCubeSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_iceCubeSprite;
        }

        private static Sprite GetStarGleamSprite()
        {
            if (s_starGleamSprite != null)
                return s_starGleamSprite;

            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs((x - half) / half);
                    float ny = Mathf.Abs((y - half) / half);
                    float core = Mathf.Clamp01(1f - Mathf.Sqrt((nx * nx) + (ny * ny)) * 1.45f);
                    float horizontalRay = Mathf.Clamp01(1f - nx) * Mathf.Clamp01(1f - ny * 4.5f);
                    float verticalRay = Mathf.Clamp01(1f - ny) * Mathf.Clamp01(1f - nx * 4.5f);
                    float intensity = Mathf.Clamp01(Mathf.Max(core, Mathf.Max(horizontalRay, verticalRay)));
                    byte a = (byte)Mathf.RoundToInt(intensity * 255f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            s_starGleamSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            s_starGleamSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_starGleamSprite;
        }
    }
}
