using System;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Shift
{
    public enum DynamicShiftEventType
    {
        None = 0,
        ExpressDelayRush = 1,
        NightCriticVisit = 2,
        StormSpiceCraving = 3,
        MidnightJazzCalm = 4
    }

    public sealed class DynamicShiftEventInfo
    {
        public DynamicShiftEventType Type { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string ShortRule { get; set; }
        public float DurationSeconds { get; set; }
        public float RemainingSeconds { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class ShiftEventDirector
    {
        private const float NightOneTriggerProgress = 0.34f;
        private const float NightOneDurationSeconds = 85f;
        private const float MinTriggerProgress = 0.28f;
        private const float MaxTriggerProgress = 0.48f;
        private const float MinDurationSeconds = 75f;
        private const float MaxDurationSeconds = 90f;

        private static readonly DynamicShiftEventType[] NightTwoPlusRotation =
        {
            DynamicShiftEventType.ExpressDelayRush,
            DynamicShiftEventType.NightCriticVisit,
            DynamicShiftEventType.MidnightJazzCalm,
            DynamicShiftEventType.StormSpiceCraving
        };

        private float _triggerProgress01 = NightOneTriggerProgress;
        private float _plannedDurationSeconds = NightOneDurationSeconds;

        public DynamicShiftEventInfo ActiveEvent { get; private set; } = CreateInactiveInfo();
        public DynamicShiftEventType PlannedEventType { get; private set; } = DynamicShiftEventType.None;
        public bool HasTriggeredThisNight { get; private set; }
        public bool CriticBonusAvailable { get; private set; }

        public event Action<DynamicShiftEventInfo> OnEventStarted;
        public event Action<DynamicShiftEventInfo> OnEventEnded;

        public void ConfigureNight(int nightNumber, WeatherType weather, int seed = 0)
        {
            ActiveEvent = CreateInactiveInfo();
            HasTriggeredThisNight = false;
            CriticBonusAvailable = false;

            int safeNight = Math.Max(1, nightNumber);
            if (safeNight == 1)
            {
                PlannedEventType = DynamicShiftEventType.StormSpiceCraving;
                _triggerProgress01 = NightOneTriggerProgress;
                _plannedDurationSeconds = NightOneDurationSeconds;
                return;
            }

            int rotationOffset = ((seed % NightTwoPlusRotation.Length) + NightTwoPlusRotation.Length) % NightTwoPlusRotation.Length;
            int rotationIndex = (safeNight - 2 + rotationOffset) % NightTwoPlusRotation.Length;
            PlannedEventType = NightTwoPlusRotation[rotationIndex];

            int combinedSeed = unchecked(safeNight * 6151 + (int)weather * 997 + seed * 104729 + 4219);
            System.Random rng = new System.Random(combinedSeed);

            _triggerProgress01 = MinTriggerProgress + (float)rng.NextDouble() * (MaxTriggerProgress - MinTriggerProgress);
            _plannedDurationSeconds = MinDurationSeconds + (float)rng.NextDouble() * (MaxDurationSeconds - MinDurationSeconds);
        }

        public void Tick(float deltaTime, float shiftProgress01)
        {
            if (!HasTriggeredThisNight && PlannedEventType != DynamicShiftEventType.None && shiftProgress01 >= _triggerProgress01)
            {
                HasTriggeredThisNight = true;
                ActiveEvent = new DynamicShiftEventInfo
                {
                    Type = PlannedEventType,
                    Title = GetEventTitle(PlannedEventType),
                    Description = GetEventDescription(PlannedEventType),
                    ShortRule = GetEventRule(PlannedEventType),
                    DurationSeconds = _plannedDurationSeconds,
                    RemainingSeconds = _plannedDurationSeconds,
                    IsActive = true
                };
                CriticBonusAvailable = PlannedEventType == DynamicShiftEventType.NightCriticVisit;
                OnEventStarted?.Invoke(ActiveEvent);
                return;
            }

            if (ActiveEvent == null || !ActiveEvent.IsActive || deltaTime <= 0f)
            {
                return;
            }

            ActiveEvent.RemainingSeconds = Mathf.Max(0f, ActiveEvent.RemainingSeconds - deltaTime);
            if (ActiveEvent.RemainingSeconds <= 0f)
            {
                ActiveEvent.RemainingSeconds = 0f;
                ActiveEvent.IsActive = false;
                CriticBonusAvailable = false;
                OnEventEnded?.Invoke(ActiveEvent);
            }
        }

        public float GetPatienceDrainMultiplier()
        {
            if (ActiveEvent != null && ActiveEvent.IsActive && ActiveEvent.Type == DynamicShiftEventType.MidnightJazzCalm)
            {
                return 0.70f;
            }

            return 1f;
        }

        public float GetTipMultiplier(bool isHurriedGuest, bool hasLatteArt)
        {
            if (ActiveEvent == null || !ActiveEvent.IsActive)
            {
                return 1f;
            }

            if (ActiveEvent.Type == DynamicShiftEventType.ExpressDelayRush)
            {
                return isHurriedGuest ? 2.0f : 1.5f;
            }

            if (ActiveEvent.Type == DynamicShiftEventType.MidnightJazzCalm && hasLatteArt)
            {
                return 1.25f;
            }

            return 1f;
        }

        public float GetSpiceRevenueMultiplier(bool hasSpiceOrWarmAddin)
        {
            if (ActiveEvent != null &&
                ActiveEvent.IsActive &&
                ActiveEvent.Type == DynamicShiftEventType.StormSpiceCraving &&
                hasSpiceOrWarmAddin)
            {
                return 1.40f;
            }

            return 1f;
        }

        public bool TryConsumeCriticBonus(bool isIdeal, out int bonusCoins, out float bonusReputation)
        {
            if (ActiveEvent != null &&
                ActiveEvent.IsActive &&
                ActiveEvent.Type == DynamicShiftEventType.NightCriticVisit &&
                CriticBonusAvailable)
            {
                CriticBonusAvailable = false;
                if (isIdeal)
                {
                    bonusCoins = 120;
                    bonusReputation = 0.35f;
                }
                else
                {
                    bonusCoins = 35;
                    bonusReputation = 0.10f;
                }

                return true;
            }

            bonusCoins = 0;
            bonusReputation = 0f;
            return false;
        }

        public static string GetEventTitle(DynamicShiftEventType type)
        {
            switch (type)
            {
                case DynamicShiftEventType.ExpressDelayRush:
                    return "Задержка скорого";
                case DynamicShiftEventType.NightCriticVisit:
                    return "Ночной обозреватель";
                case DynamicShiftEventType.StormSpiceCraving:
                    return "Непогода на перегоне";
                case DynamicShiftEventType.MidnightJazzCalm:
                    return "Полуночный джаз";
                default:
                    return string.Empty;
            }
        }

        public static string GetEventRule(DynamicShiftEventType type)
        {
            switch (type)
            {
                case DynamicShiftEventType.ExpressDelayRush:
                    return "Чаевые ×2 спешащим гостям и ×1.5 остальным";
                case DynamicShiftEventType.NightCriticVisit:
                    return "Бонус за следующего гостя: +120 ₽ и +0.35★ за идеал";
                case DynamicShiftEventType.StormSpiceCraving:
                    return "+40% выручки за напитки со специями, мёдом и корицей";
                case DynamicShiftEventType.MidnightJazzCalm:
                    return "Терпение убывает на 30% медленнее, +25% к чаевым за латте-арт";
                default:
                    return string.Empty;
            }
        }

        public static string GetEventDescription(DynamicShiftEventType type)
        {
            switch (type)
            {
                case DynamicShiftEventType.ExpressDelayRush:
                    return "Скорый поезд задержался на пути — к стойке спешат пассажиры, готовые щедро отблагодарить за быстрый кофе.";
                case DynamicShiftEventType.NightCriticVisit:
                    return "За стойкой гость из путевого журнала. Следующая поданная чашка попадёт в заметку о кофейне.";
                case DynamicShiftEventType.StormSpiceCraving:
                    return "На перегоне усилилась непогода — гости охотнее берут согревающие напитки со специями, мёдом и корицей.";
                case DynamicShiftEventType.MidnightJazzCalm:
                    return "На станции воцарился мягкий джаз — гости никуда не торопятся и особенно ценят красивый латте-арт.";
                default:
                    return string.Empty;
            }
        }

        private static DynamicShiftEventInfo CreateInactiveInfo()
        {
            return new DynamicShiftEventInfo
            {
                Type = DynamicShiftEventType.None,
                Title = string.Empty,
                Description = string.Empty,
                ShortRule = string.Empty,
                DurationSeconds = 0f,
                RemainingSeconds = 0f,
                IsActive = false
            };
        }
    }
}
