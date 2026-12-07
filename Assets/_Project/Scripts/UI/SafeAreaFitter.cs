using UnityEngine;

namespace NightPlatform.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _lastSafeArea = Rect.zero;
        private int _lastWidth = -1;
        private int _lastHeight = -1;
        private ScreenOrientation _lastOrientation = ScreenOrientation.AutoRotation;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            ForceRefresh();
        }

        private void OnEnable()
        {
            if (_rectTransform == null)
                _rectTransform = GetComponent<RectTransform>();
            ForceRefresh();
        }

        private void Update()
        {
            if (Screen.safeArea != _lastSafeArea
                || Screen.width != _lastWidth
                || Screen.height != _lastHeight
                || Screen.orientation != _lastOrientation)
            {
                ForceRefresh();
            }
        }

        public void ForceRefresh()
        {
            if (_rectTransform == null)
                _rectTransform = GetComponent<RectTransform>();

            int screenW = Screen.width;
            int screenH = Screen.height;
            if (screenW <= 0 || screenH <= 0)
                return;

            Rect safe = Screen.safeArea;
            _lastSafeArea = safe;
            _lastWidth = screenW;
            _lastHeight = screenH;
            _lastOrientation = Screen.orientation;

            Vector2 anchorMin = new Vector2(
                Mathf.Clamp01(safe.xMin / screenW),
                Mathf.Clamp01(safe.yMin / screenH));
            Vector2 anchorMax = new Vector2(
                Mathf.Clamp01(safe.xMax / screenW),
                Mathf.Clamp01(safe.yMax / screenH));

            _rectTransform.anchorMin = anchorMin;
            _rectTransform.anchorMax = anchorMax;
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
