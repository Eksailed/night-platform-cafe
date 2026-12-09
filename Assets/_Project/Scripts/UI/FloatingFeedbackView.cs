using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Spawns lightweight pooled floating feedback badges (coins, reputation, recipe discovery, cat purr)
    /// that rise with cubic-out easing and fade smoothly inside a UI container.
    /// </summary>
    public class FloatingFeedbackView : MonoBehaviour
    {
        private sealed class BadgeInstance
        {
            public GameObject Root;
            public RectTransform Rect;
            public Text Label;
            public CanvasGroup CanvasGroup;
            public Vector2 StartPosition;
            public float Elapsed;
            public float Lifetime;
            public float RiseDistance;
        }

        [Header("Container & Layout")]
        [SerializeField] private RectTransform badgeContainer;
        [SerializeField] private int fontSize = 26;
        [SerializeField] private int maxPoolSize = 12;

        [Header("Motion")]
        [SerializeField] private float riseDistance = 90f;
        [SerializeField] private float duration = 1.25f;
        [SerializeField] private float consecutiveStaggerY = 34f;
        [SerializeField] private float staggerWindowSeconds = 0.35f;
        [SerializeField] private bool useUnscaledTime = true;

        private static readonly Color IdealRewardColor = new Color(1.00f, 0.86f, 0.42f, 1f);
        private static readonly Color GoodRewardColor = new Color(0.95f, 0.92f, 0.82f, 1f);
        private static readonly Color NegativeRewardColor = new Color(0.92f, 0.52f, 0.44f, 1f);
        private static readonly Color DiscoveryColor = new Color(0.99f, 0.82f, 0.36f, 1f);
        private static readonly Color CatPurrColor = new Color(0.98f, 0.78f, 0.56f, 1f);
        private static readonly Color OutlineColor = new Color(0.06f, 0.05f, 0.08f, 0.88f);
        private static readonly Color ShadowColor = new Color(0.02f, 0.02f, 0.04f, 0.55f);

        private readonly List<BadgeInstance> _activeBadges = new List<BadgeInstance>();
        private readonly Queue<BadgeInstance> _pooledBadges = new Queue<BadgeInstance>();

        private Font _cachedFont;
        private float _lastSpawnTime = -10f;
        private int _staggerIndex;

        public int ActiveBadgeCount => _activeBadges.Count;

        private void Awake()
        {
            EnsureFontLoaded();
            if (badgeContainer == null)
                badgeContainer = transform as RectTransform;
        }

        public void Configure(RectTransform container)
        {
            if (container != null)
                badgeContainer = container;
        }

        public void SpawnBadge(string text, Color color, Vector2? anchoredOffset = null)
        {
            if (string.IsNullOrEmpty(text))
                return;

            RectTransform container = badgeContainer != null ? badgeContainer : transform as RectTransform;
            if (container == null)
                return;

            EnsureFontLoaded();

            BadgeInstance badge = AcquireBadge(container);
            badge.Label.text = text;
            badge.Label.color = color;
            badge.Label.fontSize = Mathf.Max(14, fontSize);

            float now = useUnscaledTime ? Time.unscaledTime : Time.time;
            Vector2 startPos;
            if (anchoredOffset.HasValue)
            {
                startPos = anchoredOffset.Value;
            }
            else
            {
                if (now - _lastSpawnTime <= staggerWindowSeconds)
                {
                    _staggerIndex = (_staggerIndex + 1) % 3;
                }
                else
                {
                    _staggerIndex = 0;
                }

                startPos = new Vector2(0f, -_staggerIndex * consecutiveStaggerY);
            }
            _lastSpawnTime = now;

            badge.StartPosition = startPos;
            badge.Elapsed = 0f;
            badge.Lifetime = Mathf.Max(0.25f, duration);
            badge.RiseDistance = riseDistance;

            badge.Rect.anchoredPosition = startPos;
            badge.Rect.localScale = new Vector3(0.86f, 0.86f, 1f);
            badge.CanvasGroup.alpha = 0f;
            badge.Root.transform.SetAsLastSibling();
            badge.Root.SetActive(true);

            _activeBadges.Add(badge);
        }

        public void ShowServeReward(int coins, float starDelta, bool ideal)
        {
            string coinPart = coins >= 0 ? $"+{coins}₽" : $"{coins}₽";
            string prefix = ideal ? "✦ " : string.Empty;

            string starPart = string.Empty;
            if (Mathf.Abs(starDelta) >= 0.005f)
            {
                string sign = starDelta > 0f ? "+" : "-";
                string formattedStars = Mathf.Abs(starDelta).ToString("0.00", CultureInfo.InvariantCulture);
                starPart = $"  ★{sign}{formattedStars}";
            }

            Color badgeColor;
            if (starDelta < -0.005f)
                badgeColor = NegativeRewardColor;
            else if (ideal)
                badgeColor = IdealRewardColor;
            else
                badgeColor = GoodRewardColor;

            SpawnBadge($"{prefix}{coinPart}{starPart}", badgeColor);
        }

        public void ShowRecipeDiscovered(string recipeName)
        {
            string safeName = string.IsNullOrWhiteSpace(recipeName) ? "новый напиток" : recipeName.Trim();
            SpawnBadge($"✦ Новый рецепт: {safeName}!", DiscoveryColor, new Vector2(0f, 38f));
        }

        public void ShowCatPurr()
        {
            SpawnBadge("♪ Мурр…", CatPurrColor, new Vector2(0f, 12f));
        }

        public void ClearAll()
        {
            for (int i = _activeBadges.Count - 1; i >= 0; i--)
            {
                RecycleBadge(_activeBadges[i]);
            }
            _activeBadges.Clear();
        }

        private void Update()
        {
            if (_activeBadges.Count == 0)
                return;

            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;

            for (int i = _activeBadges.Count - 1; i >= 0; i--)
            {
                BadgeInstance badge = _activeBadges[i];
                if (badge == null || badge.Root == null)
                {
                    _activeBadges.RemoveAt(i);
                    continue;
                }

                badge.Elapsed += dt;
                float t = Mathf.Clamp01(badge.Elapsed / badge.Lifetime);

                // Smooth cubic-out rise (~90px over 1.25s)
                float inv = 1f - t;
                float easeOutCubic = 1f - (inv * inv * inv);
                badge.Rect.anchoredPosition = badge.StartPosition + new Vector2(0f, badge.RiseDistance * easeOutCubic);

                // Subtle pop-in scale during initial 16% of lifetime
                float scaleT = Mathf.Clamp01(t / 0.16f);
                float scaleEase = 1f - (1f - scaleT) * (1f - scaleT);
                float scale = Mathf.Lerp(0.86f, 1.0f, scaleEase);
                badge.Rect.localScale = new Vector3(scale, scale, 1f);

                // Quick fade-in, hold, then smooth cubic fade-out
                float alpha;
                if (t < 0.12f)
                {
                    alpha = t / 0.12f;
                }
                else if (t < 0.55f)
                {
                    alpha = 1f;
                }
                else
                {
                    float fadeT = (t - 0.55f) / 0.45f;
                    float fadeInv = 1f - Mathf.Clamp01(fadeT);
                    alpha = fadeInv * fadeInv;
                }

                badge.CanvasGroup.alpha = alpha;

                if (t >= 1f)
                {
                    _activeBadges.RemoveAt(i);
                    RecycleBadge(badge);
                }
            }
        }

        private BadgeInstance AcquireBadge(RectTransform container)
        {
            while (_pooledBadges.Count > 0)
            {
                BadgeInstance pooled = _pooledBadges.Dequeue();
                if (pooled != null && pooled.Root != null)
                {
                    if (pooled.Rect.parent != container)
                        pooled.Rect.SetParent(container, false);
                    return pooled;
                }
            }

            if (_activeBadges.Count >= Mathf.Max(1, maxPoolSize))
            {
                BadgeInstance oldest = _activeBadges[0];
                _activeBadges.RemoveAt(0);
                if (oldest != null && oldest.Root != null)
                {
                    if (oldest.Rect.parent != container)
                        oldest.Rect.SetParent(container, false);
                    return oldest;
                }
            }

            return CreateBadgeInstance(container);
        }

        private BadgeInstance CreateBadgeInstance(RectTransform container)
        {
            var go = new GameObject("FloatingBadge", typeof(RectTransform), typeof(CanvasGroup), typeof(Text), typeof(Outline), typeof(Shadow));
            go.transform.SetParent(container, false);

            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(420f, 48f);

            var group = go.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var label = go.GetComponent<Text>();
            label.font = _cachedFont;
            label.fontSize = Mathf.Max(14, fontSize);
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = OutlineColor;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var shadow = go.GetComponent<Shadow>();
            shadow.effectColor = ShadowColor;
            shadow.effectDistance = new Vector2(0f, -2.5f);

            go.SetActive(false);

            return new BadgeInstance
            {
                Root = go,
                Rect = rect,
                Label = label,
                CanvasGroup = group
            };
        }

        private void RecycleBadge(BadgeInstance badge)
        {
            if (badge == null || badge.Root == null)
                return;

            badge.Root.SetActive(false);
            if (_pooledBadges.Count < Mathf.Max(1, maxPoolSize))
            {
                _pooledBadges.Enqueue(badge);
            }
            else
            {
                Destroy(badge.Root);
            }
        }

        private void EnsureFontLoaded()
        {
            if (_cachedFont == null)
                _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
