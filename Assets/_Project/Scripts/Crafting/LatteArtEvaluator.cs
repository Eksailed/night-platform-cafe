using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Crafting
{
    public struct LatteArtResult
    {
        public LatteArtPattern Pattern;
        public float AccuracyNormalized;
        public int Stars;
        public string RussianFeedback;
    }

    /// <summary>
    /// Pure geometric stroke-vs-template evaluator for top-down circular latte-art foam drawing
    /// in normalized cup coordinates [-1, 1] x [-1, 1] (radius &lt;= 1).
    /// </summary>
    public static class LatteArtEvaluator
    {
        public const int MinStrokePoints = 8;
        public const float CoverageTolerance = 0.24f;
        public const float PrecisionTolerance = 0.28f;

        public const float ThreeStarThreshold = 0.80f;
        public const float TwoStarThreshold = 0.62f;
        public const float OneStarThreshold = 0.45f;

        private const int MaxPrecisionSamples = 512;

        private static readonly Vector2[][] HeartStrokes = BuildHeartStrokes();
        private static readonly Vector2[][] LeafStrokes = BuildLeafStrokes();
        private static readonly Vector2[][] TulipStrokes = BuildTulipStrokes();

        private static readonly Vector2[] HeartPoints = FlattenStrokes(HeartStrokes);
        private static readonly Vector2[] LeafPoints = FlattenStrokes(LeafStrokes);
        private static readonly Vector2[] TulipPoints = FlattenStrokes(TulipStrokes);
        private static readonly Vector2[] EmptyPoints = Array.Empty<Vector2>();
        private static readonly Vector2[][] EmptyStrokes = Array.Empty<Vector2[]>();

        /// <summary>
        /// Returns uniformly sampled normalized template coordinates for the requested pattern.
        /// </summary>
        public static IReadOnlyList<Vector2> GetTemplatePoints(LatteArtPattern pattern)
        {
            switch (pattern)
            {
                case LatteArtPattern.Heart:
                    return HeartPoints;
                case LatteArtPattern.Leaf:
                    return LeafPoints;
                case LatteArtPattern.Tulip:
                    return TulipPoints;
                default:
                    return EmptyPoints;
            }
        }

        /// <summary>
        /// Returns individual continuous template sub-strokes (used for smooth stencil rendering and auto-pour).
        /// </summary>
        public static IReadOnlyList<Vector2[]> GetTemplateStrokes(LatteArtPattern pattern)
        {
            switch (pattern)
            {
                case LatteArtPattern.Heart:
                    return HeartStrokes;
                case LatteArtPattern.Leaf:
                    return LeafStrokes;
                case LatteArtPattern.Tulip:
                    return TulipStrokes;
                default:
                    return EmptyStrokes;
            }
        }

        /// <summary>
        /// Evaluates player stroke points against the selected latte-art template using
        /// bidirectional Chamfer-like coverage + precision with smooth Gaussian falloff.
        /// </summary>
        public static LatteArtResult Evaluate(LatteArtPattern pattern, IReadOnlyList<Vector2> strokePoints)
        {
            IReadOnlyList<Vector2> template = GetTemplatePoints(pattern);
            if (strokePoints == null || strokePoints.Count < MinStrokePoints || template.Count == 0)
            {
                return CreatePresetResult(pattern, 0f);
            }

            int templateCount = template.Count;
            int strokeCount = strokePoints.Count;

            // Coverage: fraction of template points covered by drawn stroke points (smooth Gaussian falloff)
            float coverageSigma = CoverageTolerance * 0.72f;
            float invCoverageDenom = 0.5f / (coverageSigma * coverageSigma);
            float coverageSum = 0f;
            for (int i = 0; i < templateCount; i++)
            {
                Vector2 tp = template[i];
                float minDistSq = float.MaxValue;
                for (int j = 0; j < strokeCount; j++)
                {
                    Vector2 diff = tp - strokePoints[j];
                    float distSq = diff.sqrMagnitude;
                    if (distSq < minDistSq)
                        minDistSq = distSq;
                }

                coverageSum += Mathf.Exp(-minDistSq * invCoverageDenom);
            }

            float coverage = coverageSum / templateCount;

            // Precision: fraction of drawn stroke points staying reasonably close to the template
            float precisionSigma = PrecisionTolerance * 0.58f;
            float invPrecisionDenom = 0.5f / (precisionSigma * precisionSigma);
            int stride = strokeCount > MaxPrecisionSamples
                ? Mathf.CeilToInt(strokeCount / (float)MaxPrecisionSamples)
                : 1;

            float precisionSum = 0f;
            int sampledCount = 0;
            for (int j = 0; j < strokeCount; j += stride)
            {
                Vector2 sp = strokePoints[j];
                float minDistSq = float.MaxValue;
                for (int i = 0; i < templateCount; i++)
                {
                    Vector2 diff = sp - template[i];
                    float distSq = diff.sqrMagnitude;
                    if (distSq < minDistSq)
                        minDistSq = distSq;
                }

                precisionSum += Mathf.Exp(-minDistSq * invPrecisionDenom);
                sampledCount++;
            }

            float precision = sampledCount > 0 ? precisionSum / sampledCount : 0f;

            float combined = Mathf.Clamp01(coverage * 0.62f + precision * 0.38f);

            // Slight cozy boost curve so neat hand-drawn shapes reliably land in 0.78..0.96,
            // while gating low-coverage blobs or messy full-cup scribbles cleanly.
            float score = combined > 0.25f
                ? Mathf.Clamp01(Mathf.Pow(combined, 0.88f))
                : combined;

            if (coverage < 0.30f)
            {
                float coverageGate = Mathf.Clamp01(coverage / 0.30f);
                score *= Mathf.Lerp(0.55f, 1f, coverageGate);
            }

            if (precision < 0.62f)
            {
                float precisionGate = Mathf.Clamp01(precision / 0.62f);
                score *= Mathf.Lerp(0.35f, 1f, precisionGate * precisionGate);
            }

            return CreatePresetResult(pattern, Mathf.Clamp01(score));
        }

        /// <summary>
        /// Builds a LatteArtResult from a normalized accuracy score [0..1] (also used by Simplified Auto-Pour).
        /// </summary>
        public static LatteArtResult CreatePresetResult(LatteArtPattern pattern, float accuracyNormalized)
        {
            float clamped = Mathf.Clamp01(accuracyNormalized);
            int stars = CalculateStars(clamped);
            return new LatteArtResult
            {
                Pattern = pattern,
                AccuracyNormalized = clamped,
                Stars = stars,
                RussianFeedback = GetRussianFeedback(stars)
            };
        }

        public static int CalculateStars(float accuracyNormalized)
        {
            if (accuracyNormalized >= ThreeStarThreshold) return 3;
            if (accuracyNormalized >= TwoStarThreshold) return 2;
            if (accuracyNormalized >= OneStarThreshold) return 1;
            return 0;
        }

        public static string GetRussianFeedback(int stars)
        {
            switch (stars)
            {
                case 3:
                    return "Шедевр латте-арта!";
                case 2:
                    return "Красивый узор!";
                case 1:
                    return "Симпатичный рисунок";
                default:
                    return "Пенка перемешалась";
            }
        }

        public static string GetPatternDisplayName(LatteArtPattern pattern)
        {
            switch (pattern)
            {
                case LatteArtPattern.Heart:
                    return "Сердечко";
                case LatteArtPattern.Leaf:
                    return "Лист";
                case LatteArtPattern.Tulip:
                    return "Тюльпан";
                default:
                    return "Без узора";
            }
        }

        private static Vector2[][] BuildHeartStrokes()
        {
            // Classic barista heart centered cleanly inside cup foam (r ~ 0.55)
            const int denseSamples = 160;
            const int uniformSamples = 48;
            var raw = new Vector2[denseSamples + 1];

            const float scale = 0.55f / 16f;
            const float yOffset = 0.085f;

            for (int i = 0; i <= denseSamples; i++)
            {
                float t = (i / (float)denseSamples) * Mathf.PI * 2f;
                float sinT = Mathf.Sin(t);
                float x = 16f * sinT * sinT * sinT;
                float y = 13f * Mathf.Cos(t)
                    - 5f * Mathf.Cos(2f * t)
                    - 2f * Mathf.Cos(3f * t)
                    - Mathf.Cos(4f * t);
                raw[i] = new Vector2(x * scale, y * scale + yOffset);
            }

            Vector2[] resampled = ResamplePolyline(raw, uniformSamples);
            return new[] { resampled };
        }

        private static Vector2[][] BuildLeafStrokes()
        {
            // Graceful barista rosetta / leaf: 3 pairs of sweeping sinusoidal leaf lobes + central stem pull-through
            Vector2[] bottomLobes = BuildSinusoidalLeafPair(centerY: -0.32f, halfWidth: 0.48f, archLift: 0.14f, tipLift: 0.05f, sampleCount: 16);
            Vector2[] middleLobes = BuildSinusoidalLeafPair(centerY: -0.02f, halfWidth: 0.40f, archLift: 0.13f, tipLift: 0.05f, sampleCount: 14);
            Vector2[] upperLobes = BuildSinusoidalLeafPair(centerY: 0.26f, halfWidth: 0.28f, archLift: 0.11f, tipLift: 0.04f, sampleCount: 12);

            // Central stem pull-through from top bud down to bottom base
            var stemRaw = new Vector2[20];
            for (int i = 0; i < stemRaw.Length; i++)
            {
                float t = i / (float)(stemRaw.Length - 1);
                float y = Mathf.Lerp(0.56f, -0.56f, t);
                float gentleCurveX = Mathf.Sin(t * Mathf.PI) * 0.02f;
                stemRaw[i] = new Vector2(gentleCurveX, y);
            }

            Vector2[] stem = ResamplePolyline(stemRaw, 15);

            return new[]
            {
                bottomLobes,
                middleLobes,
                upperLobes,
                stem
            };
        }

        private static Vector2[] BuildSinusoidalLeafPair(
            float centerY,
            float halfWidth,
            float archLift,
            float tipLift,
            int sampleCount)
        {
            const int denseSamples = 64;
            var raw = new Vector2[denseSamples];
            for (int i = 0; i < denseSamples; i++)
            {
                float u = Mathf.Lerp(-1f, 1f, i / (float)(denseSamples - 1));
                float absU = Mathf.Abs(u);
                float x = u * halfWidth;
                float y = centerY + Mathf.Sin(absU * Mathf.PI) * archLift + absU * tipLift;
                raw[i] = new Vector2(x, y);
            }

            return ResamplePolyline(raw, sampleCount);
        }

        private static Vector2[][] BuildTulipStrokes()
        {
            // 3 stacked crescent tulip petals (bottom wide -> middle -> top bud) + central pull-through line
            Vector2[] bottomPetal = BuildCrescentPetal(centerY: -0.14f, halfWidth: 0.48f, dipDepth: 0.30f, sampleCount: 17);
            Vector2[] middlePetal = BuildCrescentPetal(centerY: 0.10f, halfWidth: 0.37f, dipDepth: 0.24f, sampleCount: 14);
            Vector2[] topPetal = BuildCrescentPetal(centerY: 0.31f, halfWidth: 0.25f, dipDepth: 0.18f, sampleCount: 11);

            var pullThroughRaw = new[]
            {
                new Vector2(0f, 0.54f),
                new Vector2(0f, -0.54f)
            };
            Vector2[] pullThrough = ResamplePolyline(pullThroughRaw, 14);

            return new[]
            {
                bottomPetal,
                middlePetal,
                topPetal,
                pullThrough
            };
        }

        private static Vector2[] BuildCrescentPetal(
            float centerY,
            float halfWidth,
            float dipDepth,
            int sampleCount)
        {
            const int denseSamples = 64;
            var raw = new Vector2[denseSamples];
            for (int i = 0; i < denseSamples; i++)
            {
                float u = Mathf.Lerp(-1f, 1f, i / (float)(denseSamples - 1));
                float angle = u * (Mathf.PI * 0.5f);
                float x = Mathf.Sin(angle) * halfWidth;
                float y = centerY - Mathf.Cos(angle) * dipDepth;
                raw[i] = new Vector2(x, y);
            }

            return ResamplePolyline(raw, sampleCount);
        }

        private static Vector2[] ResamplePolyline(Vector2[] source, int targetCount)
        {
            if (source == null || source.Length == 0 || targetCount <= 0)
                return Array.Empty<Vector2>();

            if (source.Length == 1 || targetCount == 1)
                return new[] { source[0] };

            var cumulativeLengths = new float[source.Length];
            cumulativeLengths[0] = 0f;
            float totalLength = 0f;

            for (int i = 1; i < source.Length; i++)
            {
                totalLength += Vector2.Distance(source[i - 1], source[i]);
                cumulativeLengths[i] = totalLength;
            }

            var result = new Vector2[targetCount];
            if (totalLength <= 1e-5f)
            {
                for (int i = 0; i < targetCount; i++)
                    result[i] = source[0];
                return result;
            }

            int segIndex = 0;
            for (int i = 0; i < targetCount; i++)
            {
                float targetDist = (i / (float)(targetCount - 1)) * totalLength;
                while (segIndex < source.Length - 2 && cumulativeLengths[segIndex + 1] < targetDist)
                {
                    segIndex++;
                }

                float segStart = cumulativeLengths[segIndex];
                float segEnd = cumulativeLengths[segIndex + 1];
                float segLen = segEnd - segStart;
                float t = segLen > 1e-6f ? Mathf.Clamp01((targetDist - segStart) / segLen) : 0f;
                result[i] = Vector2.Lerp(source[segIndex], source[segIndex + 1], t);
            }

            return result;
        }

        private static Vector2[] FlattenStrokes(Vector2[][] strokes)
        {
            int total = 0;
            for (int i = 0; i < strokes.Length; i++)
                total += strokes[i].Length;

            var flat = new Vector2[total];
            int offset = 0;
            for (int i = 0; i < strokes.Length; i++)
            {
                Array.Copy(strokes[i], 0, flat, offset, strokes[i].Length);
                offset += strokes[i].Length;
            }

            return flat;
        }
    }
}
