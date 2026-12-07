using System;
using System.Collections.Generic;
using NightPlatform.Data;

namespace NightPlatform.Shift
{
    public class OrderGenerator
    {
        private readonly struct MoodTemplate
        {
            public readonly FlavorConstraint Constraint;
            public readonly string Prompt;
            public readonly string HintSummary;
            public readonly int BasePrice;
            public readonly bool RequiresIce;

            public MoodTemplate(
                FlavorConstraint constraint,
                string prompt,
                string hintSummary,
                int basePrice,
                bool requiresIce = false)
            {
                Constraint = constraint;
                Prompt = prompt;
                HintSummary = hintSummary;
                BasePrice = basePrice;
                RequiresIce = requiresIce;
            }
        }

        private static readonly MoodTemplate[] WarmSpicyTemplates =
        {
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2),
                "Замёрз на перроне... Сделайте что-нибудь горячее и пряное, чтобы согреться.",
                "Тепло ≥ 4, Пряность ≥ 2",
                155),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, maxSweetness: 1),
                "Ветер с путей пробирает до костей. Хочу горячего, пряного и не сладкого.",
                "Тепло ≥ 4, Пряность ≥ 2, Сладость ≤ 1",
                160),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, minSmoothness: 2),
                "В такую непогоду хочется мягкого согревающего напитка с пряностями.",
                "Тепло ≥ 4, Пряность ≥ 2, Мягкость ≥ 2",
                160),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, minSweetness: 2),
                "На улице настоящая стужа — согрейте чем-нибудь горячим, пряным и чуть сладким.",
                "Тепло ≥ 4, Пряность ≥ 2, Сладость ≥ 2",
                160)
        };

        private static readonly MoodTemplate[] GeneralMoodTemplates =
        {
            new MoodTemplate(
                BuildConstraint(minEnergy: 3, maxSweetness: 1),
                "Впереди ещё полдороги, глаза слипаются. Нужно что-то бодрящее и без лишней сладости.",
                "Бодрость ≥ 3, Сладость ≤ 1",
                150),
            new MoodTemplate(
                BuildConstraint(minSweetness: 3, minSmoothness: 3),
                "Длинный был день... Хочется чего-нибудь нежного, мягкого и сладкого.",
                "Сладость ≥ 3, Мягкость ≥ 3",
                155),
            new MoodTemplate(
                BuildConstraint(minWarmth: 3, minSmoothness: 3, maxEnergy: 2),
                "Жду пересадку. Можно что-то тёплое, мягкое и не слишком крепкое?",
                "Тепло ≥ 3, Мягкость ≥ 3, Бодрость ≤ 2",
                150),
            new MoodTemplate(
                BuildConstraint(minWarmth: 3, minEnergy: 3),
                "Ночной поезд задерживается — помогите не уснуть, но хочется чего-то тёплого.",
                "Тепло ≥ 3, Бодрость ≥ 3",
                150),
            new MoodTemplate(
                BuildConstraint(maxWarmth: 0, minSmoothness: 2),
                "В вагоне было ужасно душно. Сделайте, пожалуйста, что-нибудь холодное и мягкое со льдом.",
                "Холодный (Тепло = 0), Мягкость ≥ 2",
                160,
                requiresIce: true)
        };

        public OrderSpec GenerateOrder(
            WeatherType weather,
            PatienceType patience,
            IIngredientAvailability availability,
            IReadOnlyList<RecipeSO> allRecipes,
            System.Random rng)
        {
            rng ??= new System.Random();

            bool wantsPastry = availability != null
                && availability.IsPastryUnlocked
                && rng.NextDouble() < 0.30;

            List<RecipeSO> unlockedRecipes = FilterUnlockedRecipes(allRecipes, availability);
            bool useDirectRecipe = unlockedRecipes.Count > 0 && rng.NextDouble() < 0.50;

            if (useDirectRecipe)
            {
                return BuildDirectRecipeOrder(unlockedRecipes, weather, patience, wantsPastry, rng);
            }

            return BuildMoodOrder(weather, patience, availability, wantsPastry, rng);
        }

        public List<RecipeSO> FilterUnlockedRecipes(
            IReadOnlyList<RecipeSO> allRecipes,
            IIngredientAvailability availability)
        {
            var result = new List<RecipeSO>();
            if (allRecipes == null || allRecipes.Count == 0)
            {
                return result;
            }

            for (int i = 0; i < allRecipes.Count; i++)
            {
                RecipeSO recipe = allRecipes[i];
                if (IsRecipeUnlocked(recipe, availability))
                {
                    result.Add(recipe);
                }
            }

            return result;
        }

        public static bool IsRecipeUnlocked(RecipeSO recipe, IIngredientAvailability availability)
        {
            if (recipe == null || recipe.requiredBase == null)
            {
                return false;
            }

            if (availability == null)
            {
                return true;
            }

            if (!availability.IsUnlocked(recipe.requiredBase.id))
            {
                return false;
            }

            if (recipe.requiredLiquid != null && !availability.IsUnlocked(recipe.requiredLiquid.id))
            {
                return false;
            }

            if (recipe.requiresIce && !availability.IsIceUnlocked)
            {
                return false;
            }

            if (recipe.requiredAddIns != null)
            {
                for (int i = 0; i < recipe.requiredAddIns.Count; i++)
                {
                    IngredientSO addIn = recipe.requiredAddIns[i];
                    if (addIn != null && !availability.IsUnlocked(addIn.id))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static OrderSpec BuildDirectRecipeOrder(
            List<RecipeSO> unlockedRecipes,
            WeatherType weather,
            PatienceType patience,
            bool wantsPastry,
            System.Random rng)
        {
            RecipeSO chosen = PickRecipeForWeather(unlockedRecipes, weather, rng);
            string recipeName = string.IsNullOrEmpty(chosen.displayName) ? chosen.id : chosen.displayName;
            string prompt = FormatRecipePrompt(recipeName, patience, rng);

            if (wantsPastry)
            {
                prompt += " И что-нибудь к напитку из выпечки.";
            }

            OrderSpec spec = OrderSpec.FromRecipe(chosen, prompt, wantsPastry);
            if (wantsPastry)
            {
                spec.hintSummary = string.IsNullOrEmpty(spec.hintSummary)
                    ? "Выпечка"
                    : $"{spec.hintSummary} + Выпечка";
            }

            return spec;
        }

        private static RecipeSO PickRecipeForWeather(
            List<RecipeSO> unlockedRecipes,
            WeatherType weather,
            System.Random rng)
        {
            bool isColdWeather = weather == WeatherType.Rain || weather == WeatherType.Snowstorm;
            if (isColdWeather && rng.NextDouble() < 0.75)
            {
                var warmRecipes = new List<RecipeSO>();
                var warmSpicyRecipes = new List<RecipeSO>();

                for (int i = 0; i < unlockedRecipes.Count; i++)
                {
                    RecipeSO candidate = unlockedRecipes[i];
                    FlavorProfile expected = candidate.ComputeExpectedFlavor();
                    if (expected.warmth >= 4 && expected.spice >= 2)
                    {
                        warmSpicyRecipes.Add(candidate);
                    }
                    else if (expected.warmth >= 3 && !candidate.requiresIce)
                    {
                        warmRecipes.Add(candidate);
                    }
                }

                if (warmSpicyRecipes.Count > 0)
                {
                    return warmSpicyRecipes[rng.Next(warmSpicyRecipes.Count)];
                }

                if (warmRecipes.Count > 0)
                {
                    return warmRecipes[rng.Next(warmRecipes.Count)];
                }
            }

            return unlockedRecipes[rng.Next(unlockedRecipes.Count)];
        }

        private static OrderSpec BuildMoodOrder(
            WeatherType weather,
            PatienceType patience,
            IIngredientAvailability availability,
            bool wantsPastry,
            System.Random rng)
        {
            double warmSpicyChance = weather switch
            {
                WeatherType.Rain => 0.85,
                WeatherType.Snowstorm => 0.85,
                WeatherType.Fog => 0.45,
                _ => 0.15
            };

            MoodTemplate template;
            if (rng.NextDouble() < warmSpicyChance)
            {
                template = WarmSpicyTemplates[rng.Next(WarmSpicyTemplates.Length)];
            }
            else
            {
                bool allowIce = availability == null || availability.IsIceUnlocked;
                bool isColdWeather = weather == WeatherType.Rain || weather == WeatherType.Snowstorm;

                var eligible = new List<MoodTemplate>(GeneralMoodTemplates.Length);
                for (int i = 0; i < GeneralMoodTemplates.Length; i++)
                {
                    MoodTemplate candidate = GeneralMoodTemplates[i];
                    if (candidate.RequiresIce && (!allowIce || isColdWeather))
                    {
                        continue;
                    }

                    eligible.Add(candidate);
                }

                template = eligible.Count > 0
                    ? eligible[rng.Next(eligible.Count)]
                    : WarmSpicyTemplates[0];
            }

            string prompt = template.Prompt;
            if (patience == PatienceType.Rushed)
            {
                prompt = "Скоро посадка! " + prompt;
            }

            string hint = template.HintSummary;
            if (wantsPastry)
            {
                prompt += " И возьму что-нибудь из выпечки в дорогу.";
                hint += " + Выпечка";
            }

            return OrderSpec.FromMood(template.Constraint, prompt, hint, template.BasePrice, wantsPastry);
        }

        private static string FormatRecipePrompt(string recipeName, PatienceType patience, System.Random rng)
        {
            switch (patience)
            {
                case PatienceType.Rushed:
                    return rng.Next(2) == 0
                        ? $"Скоро посадка! Можно быстро «{recipeName}»?"
                        : $"Мой поезд через пару минут — успеем сделать «{recipeName}»?";
                case PatienceType.Relaxed:
                    return rng.Next(2) == 0
                        ? $"Я никуда не спешу... Приготовьте, пожалуйста, «{recipeName}»."
                        : $"Как у вас тепло. Можно неспешно «{recipeName}»?";
                default:
                    return rng.Next(2) == 0
                        ? $"Добрый вечер. Сделаете «{recipeName}», пожалуйста?"
                        : $"Мне бы «{recipeName}», если можно.";
            }
        }

        private static FlavorConstraint BuildConstraint(
            int minWarmth = 0,
            int maxWarmth = 5,
            int minEnergy = 0,
            int maxEnergy = 5,
            int minSweetness = 0,
            int maxSweetness = 5,
            int minSpice = 0,
            int maxSpice = 5,
            int minSmoothness = 0,
            int maxSmoothness = 5)
        {
            return new FlavorConstraint
            {
                minWarmth = minWarmth,
                maxWarmth = maxWarmth,
                minEnergy = minEnergy,
                maxEnergy = maxEnergy,
                minSweetness = minSweetness,
                maxSweetness = maxSweetness,
                minSpice = minSpice,
                maxSpice = maxSpice,
                minSmoothness = minSmoothness,
                maxSmoothness = maxSmoothness
            };
        }
    }
}
