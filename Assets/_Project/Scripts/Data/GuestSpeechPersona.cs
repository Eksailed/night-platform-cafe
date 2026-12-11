using System;
using System.Collections.Generic;

namespace NightPlatform.Data
{
    /// <summary>
    /// Four natural Russian speaker archetypes used to adapt greetings,
    /// drink requests, reactions, and farewells to each guest's gender & age.
    /// </summary>
    public enum GuestPersona
    {
        Male,
        Female,
        ElderlyMan,
        ElderlyWoman
    }

    public static class GuestSpeechPersona
    {
        private static readonly HashSet<string> MasculineNameExceptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Илья", "Никита", "Данила", "Кузьма", "Лука", "Фома", "Савва", "Никола"
        };

        private static readonly HashSet<string> FeminineNonStandardNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Любовь", "Николь", "Адель"
        };

        private static readonly HashSet<string> ElderlyMaleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cust_matvey",
            "cust_story_07", // Часовщик
            "cust_story_11", // Букинист
            "cust_story_15", // Почтмейстер
            "cust_story_17", // Гроссмейстер
            "cust_story_20", // Смотритель моста
            "gen_conductor", // Аркадий
            "gen_pass_06",   // Владимир (дирижёр)
            "gen_pass_14",   // Евгений (архивариус)
            "gen_pass_20",   // Геннадий (капитан буксира)
            "gen_pass_28",   // Леонид (историк архитектуры)
            "gen_pass_40",   // Семён (настройщик роялей)
            "gen_pass_52",   // Георгий (коллекционер пластинок)
        };

        private static readonly HashSet<string> ElderlyFemaleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cust_vera",     // Вера Павловна
            "cust_story_09", // Марфа (пекарь)
            "gen_grandma",   // Нина Ивановна
            "gen_librarian", // Тамара
            "gen_pass_11",   // Галина Сергеевна
            "gen_pass_17",   // Людмила
            "gen_pass_23",   // Зоя Ивановна
            "gen_pass_37",   // Раиса
            "gen_pass_57",   // Зинаида
        };

        public static bool IsFemale(GuestPersona persona)
        {
            return persona == GuestPersona.Female || persona == GuestPersona.ElderlyWoman;
        }

        public static bool IsElderly(GuestPersona persona)
        {
            return persona == GuestPersona.ElderlyMan || persona == GuestPersona.ElderlyWoman;
        }

        public static GuestPersona Resolve(CustomerSO customer)
        {
            if (customer == null)
                return GuestPersona.Male;

            if (!string.IsNullOrEmpty(customer.id))
            {
                if (ElderlyFemaleIds.Contains(customer.id))
                    return GuestPersona.ElderlyWoman;
                if (ElderlyMaleIds.Contains(customer.id))
                    return GuestPersona.ElderlyMan;
            }

            bool feminine = IsFeminineName(customer.displayName);
            bool elderlyByNameOrRole = LooksElderly(customer.displayName, customer.roleSubtitle);

            if (feminine)
                return elderlyByNameOrRole ? GuestPersona.ElderlyWoman : GuestPersona.Female;

            return elderlyByNameOrRole ? GuestPersona.ElderlyMan : GuestPersona.Male;
        }

        public static bool IsFeminineName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return false;

            string[] parts = displayName.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return false;

            string first = parts[0];
            if (MasculineNameExceptions.Contains(first))
                return false;
            if (FeminineNonStandardNames.Contains(first))
                return true;

            if (parts.Length >= 2)
            {
                string second = parts[1];
                if (second.EndsWith("вна", StringComparison.OrdinalIgnoreCase)
                    || second.EndsWith("чна", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (second.EndsWith("вич", StringComparison.OrdinalIgnoreCase)
                    || second.EndsWith("ич", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            char last = char.ToLowerInvariant(first[first.Length - 1]);
            return last == 'а' || last == 'я';
        }

        private static bool LooksElderly(string displayName, string roleSubtitle)
        {
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                string[] parts = displayName.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    string second = parts[1];
                    // Russian Name + Patronymic strongly signals respected senior guest
                    if (second.EndsWith("вна", StringComparison.OrdinalIgnoreCase)
                        || second.EndsWith("чна", StringComparison.OrdinalIgnoreCase)
                        || second.EndsWith("вич", StringComparison.OrdinalIgnoreCase)
                        || second.EndsWith("ич", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(roleSubtitle))
            {
                string role = roleSubtitle.ToLowerInvariant();
                if (role.Contains("ветеран") || role.Contains("пенсионер") || role.Contains("бабуш")
                    || role.Contains("дедуш") || role.Contains("часовщик") || role.Contains("букинист")
                    || role.Contains("почтмейстер") || role.Contains("гроссмейстер")
                    || role.Contains("архивариус") || role.Contains("антиквар") || role.Contains("смотритель"))
                    return true;
            }

            return false;
        }
    }
}
