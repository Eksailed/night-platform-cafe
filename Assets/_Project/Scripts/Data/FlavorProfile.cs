using System;
using UnityEngine;

namespace NightPlatform.Data
{
    [Serializable]
    public struct FlavorProfile : IEquatable<FlavorProfile>
    {
        public const int MinValue = 0;
        public const int MaxValue = 5;

        [Range(MinValue, MaxValue)] public int warmth;
        [Range(MinValue, MaxValue)] public int energy;
        [Range(MinValue, MaxValue)] public int sweetness;
        [Range(MinValue, MaxValue)] public int spice;
        [Range(MinValue, MaxValue)] public int smoothness;

        public FlavorProfile(int warmth, int energy, int sweetness, int spice, int smoothness)
        {
            this.warmth = warmth;
            this.energy = energy;
            this.sweetness = sweetness;
            this.spice = spice;
            this.smoothness = smoothness;
        }

        public static FlavorProfile Zero => new FlavorProfile(0, 0, 0, 0, 0);

        public static FlavorProfile operator +(FlavorProfile a, FlavorProfile b)
        {
            return new FlavorProfile(
                a.warmth + b.warmth,
                a.energy + b.energy,
                a.sweetness + b.sweetness,
                a.spice + b.spice,
                a.smoothness + b.smoothness
            );
        }

        public FlavorProfile Clamped()
        {
            return new FlavorProfile(
                Mathf.Clamp(warmth, MinValue, MaxValue),
                Mathf.Clamp(energy, MinValue, MaxValue),
                Mathf.Clamp(sweetness, MinValue, MaxValue),
                Mathf.Clamp(spice, MinValue, MaxValue),
                Mathf.Clamp(smoothness, MinValue, MaxValue)
            );
        }

        public FlavorProfile WithIceApplied()
        {
            var clamped = Clamped();
            clamped.warmth = 0;
            return clamped;
        }

        public int ManhattanDistance(FlavorProfile other)
        {
            return Mathf.Abs(warmth - other.warmth)
                 + Mathf.Abs(energy - other.energy)
                 + Mathf.Abs(sweetness - other.sweetness)
                 + Mathf.Abs(spice - other.spice)
                 + Mathf.Abs(smoothness - other.smoothness);
        }

        public bool Equals(FlavorProfile other)
        {
            return warmth == other.warmth
                && energy == other.energy
                && sweetness == other.sweetness
                && spice == other.spice
                && smoothness == other.smoothness;
        }

        public override bool Equals(object obj) => obj is FlavorProfile other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(warmth, energy, sweetness, spice, smoothness);

        public override string ToString()
        {
            return $"Warmth:{warmth} Energy:{energy} Sweet:{sweetness} Spice:{spice} Smooth:{smoothness}";
        }
    }
}
