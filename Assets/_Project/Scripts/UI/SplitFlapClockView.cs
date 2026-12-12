using System;
using UnityEngine;
using UnityEngine.UI;

namespace NightPlatform.UI
{
    /// <summary>
    /// Vintage railway split-flap departure-board clock displaying 4 HHMM digits
    /// with a subtle 0.14s vertical scale-Y flip pulse whenever an individual digit changes.
    /// </summary>
    public class SplitFlapClockView : MonoBehaviour
    {
        private const int DigitCount = 4;
        private const float FlipDurationSeconds = 0.11f;

        private static readonly string[] DigitStrings =
        {
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9"
        };

        [Header("Split-Flap Display")]
        [SerializeField] private Text[] digitTexts;
        [SerializeField] private Text colonText;
        [SerializeField] private RectTransform[] flapTiles;

        private readonly char[] _currentDigits = new char[DigitCount];
        private readonly char[] _parseBuffer = new char[DigitCount];
        private readonly float[] _flipTimers = new float[DigitCount];
        private string _lastRawTime;
        private bool _hasInitialized;

        private void Awake()
        {
            ResetAllFlapScales();
            if (colonText != null)
                colonText.text = ":";
        }

        private void OnEnable()
        {
            ResetAllFlapScales();
        }

        private void OnDisable()
        {
            ResetAllFlapScales();
        }

        public void SetTime(string hhmm)
        {
            string source = string.IsNullOrEmpty(hhmm) ? "22:00" : hhmm;
            if (_hasInitialized && string.Equals(_lastRawTime, source, StringComparison.Ordinal))
                return;

            _lastRawTime = source;
            if (!_hasInitialized)
                ResetAllFlapScales();

            char d0, d1, d2, d3;
            ParseFourDigits(source, out d0, out d1, out d2, out d3);

            if (colonText != null && colonText.text != ":")
                colonText.text = ":";

            ApplyDigit(0, d0);
            ApplyDigit(1, d1);
            ApplyDigit(2, d2);
            ApplyDigit(3, d3);

            _hasInitialized = true;
        }

        private void Update()
        {
            if (flapTiles == null || flapTiles.Length == 0)
                return;

            float dt = Mathf.Max(0f, Time.unscaledDeltaTime);

            int tileCount = Mathf.Min(DigitCount, flapTiles.Length);
            for (int i = 0; i < tileCount; i++)
            {
                RectTransform tile = flapTiles[i];
                if (tile == null)
                {
                    _flipTimers[i] = 0f;
                    continue;
                }

                if (_flipTimers[i] <= 0f)
                {
                    if (tile.localScale != Vector3.one)
                        tile.localScale = Vector3.one;
                    continue;
                }

                if (dt <= 0f)
                    continue;

                _flipTimers[i] = Mathf.Max(0f, _flipTimers[i] - dt);

                if (_flipTimers[i] <= 0f)
                {
                    tile.localScale = Vector3.one;
                }
                else
                {
                    float progress = 1f - (_flipTimers[i] / FlipDurationSeconds);
                    float flipDip = Mathf.Sin(progress * Mathf.PI);
                    float scaleY = Mathf.Lerp(1f, 0.58f, flipDip);
                    tile.localScale = new Vector3(1f, scaleY, 1f);
                }
            }
        }

        private void ApplyDigit(int index, char digit)
        {
            bool changed = !_hasInitialized || _currentDigits[index] != digit;
            if (!changed)
                return;

            bool shouldAnimate = _hasInitialized;
            _currentDigits[index] = digit;

            if (digitTexts != null && index < digitTexts.Length && digitTexts[index] != null)
            {
                digitTexts[index].text = FormatDigit(digit);
            }

            if (flapTiles != null && index < flapTiles.Length && flapTiles[index] != null)
            {
                flapTiles[index].localScale = Vector3.one;
                if (shouldAnimate)
                {
                    _flipTimers[index] = FlipDurationSeconds;
                }
                else
                {
                    _flipTimers[index] = 0f;
                }
            }
        }

        private void ResetAllFlapScales()
        {
            for (int i = 0; i < DigitCount; i++)
                _flipTimers[i] = 0f;

            if (flapTiles == null)
                return;

            int tileCount = Mathf.Min(DigitCount, flapTiles.Length);
            for (int i = 0; i < tileCount; i++)
            {
                if (flapTiles[i] != null)
                    flapTiles[i].localScale = Vector3.one;
            }
        }

        private void ParseFourDigits(string input, out char d0, out char d1, out char d2, out char d3)
        {
            int count = 0;

            for (int i = 0; i < input.Length && count < DigitCount; i++)
            {
                char ch = input[i];
                if (ch >= '0' && ch <= '9')
                {
                    _parseBuffer[count] = ch;
                    count++;
                }
            }

            if (count == 0)
            {
                d0 = '2';
                d1 = '2';
                d2 = '0';
                d3 = '0';
                return;
            }

            if (count < DigitCount)
            {
                int shift = DigitCount - count;
                for (int i = DigitCount - 1; i >= 0; i--)
                {
                    _parseBuffer[i] = i >= shift ? _parseBuffer[i - shift] : '0';
                }
            }

            d0 = _parseBuffer[0];
            d1 = _parseBuffer[1];
            d2 = _parseBuffer[2];
            d3 = _parseBuffer[3];
        }

        private static string FormatDigit(char digit)
        {
            int idx = digit - '0';
            if (idx >= 0 && idx < DigitStrings.Length)
                return DigitStrings[idx];
            return digit.ToString();
        }
    }
}
