using System;
using System.Collections.Generic;
using System.Text;
using NightPlatform.Data;

namespace NightPlatform.Shift
{
    public class OrderGenerator
    {
        private readonly struct MoodTemplate
        {
            public readonly FlavorConstraint Constraint;
            public readonly string MalePrompt;
            public readonly string FemalePrompt;
            public readonly string ElderlyManPrompt;
            public readonly string ElderlyWomanPrompt;
            public readonly string HintSummary;
            public readonly int BasePrice;
            public readonly bool RequiresIce;

            public MoodTemplate(
                FlavorConstraint constraint,
                string malePrompt,
                string femalePrompt,
                string elderlyManPrompt,
                string elderlyWomanPrompt,
                string hintSummary,
                int basePrice,
                bool requiresIce = false)
            {
                Constraint = constraint;
                MalePrompt = malePrompt;
                FemalePrompt = femalePrompt;
                ElderlyManPrompt = elderlyManPrompt;
                ElderlyWomanPrompt = elderlyWomanPrompt;
                HintSummary = hintSummary;
                BasePrice = basePrice;
                RequiresIce = requiresIce;
            }

            public string GetPromptFor(GuestPersona persona)
            {
                switch (persona)
                {
                    case GuestPersona.Female:
                        return FemalePrompt;
                    case GuestPersona.ElderlyMan:
                        return ElderlyManPrompt;
                    case GuestPersona.ElderlyWoman:
                        return ElderlyWomanPrompt;
                    default:
                        return MalePrompt;
                }
            }
        }

        private static readonly MoodTemplate[] WarmSpicyTemplates =
        {
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2),
                "Замёрз на перроне... Сделайте что-нибудь горячее и пряное, чтобы согреться.",
                "Замёрзла на перроне... Сделайте что-нибудь горячее и пряное, чтобы согреться.",
                "Ох, продрог я на перроне, дружок... Свари-ка что-нибудь горячее да с пряностями!",
                "Ох, совсем прозябла на ветру, милок... Согрей меня чем-нибудь горячим и пряным!",
                "Тепло ≥ 4, Пряность ≥ 2",
                155),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, maxSweetness: 1),
                "Ветер с путей пробирает до костей. Хочу горячего, пряного и не сладкого.",
                "Продрогла под этим ветром... Сделайте, пожалуйста, что-нибудь горячее, пряное и несладкое.",
                "Ветер с путей нынче злой, голубчик. Налей мне горячего, пряного — только без лишнего сахара.",
                "На улице стужа прямо до костей, родной. Приготовь горячий, пряный напиток, но не сладкий.",
                "Тепло ≥ 4, Пряность ≥ 2, Сладость ≤ 1",
                160),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, minSmoothness: 2),
                "В такую непогоду хочется мягкого согревающего напитка с пряностями.",
                "Так промокла и устала в дороге... Хочется мягкого согревающего напитка с пряностями.",
                "Хорошо у тебя за стойкой, тепло. Сделай, друг, мягкий согревающий напиток с пряным духом.",
                "В такую непогоду и выходить не хочется, милый. Угости мягким согревающим напитком с пряностями.",
                "Тепло ≥ 4, Пряность ≥ 2, Мягкость ≥ 2",
                160),
            new MoodTemplate(
                BuildConstraint(minWarmth: 4, minSpice: 2, minSweetness: 2),
                "На улице настоящая стужа — согрейте чем-нибудь горячим, пряным и чуть сладким.",
                "Совсем замёрзла, пока шла к вокзалу! Согрейте чем-нибудь горячим, пряным и сладеньким.",
                "Зима не шутит, парень — согрей старика чем-нибудь горячим, пряным да чуток сладким.",
                "Ох и холодрыга сегодня, золотце! Свари что-нибудь горячее, пряное и с тёплой сладостью.",
                "Тепло ≥ 4, Пряность ≥ 2, Сладость ≥ 2",
                160)
        };

        private static readonly MoodTemplate[] GeneralMoodTemplates =
        {
            new MoodTemplate(
                BuildConstraint(minEnergy: 3, maxSweetness: 1),
                "Впереди ещё полдороги, устал и глаза слипаются. Нужно что-то бодрящее и без лишней сладости.",
                "Впереди ещё полдороги, так устала... Нужно что-то бодрящее и без лишней сладости.",
                "Долгий перегон впереди, дружок — не дай задремать! Сделай покрепче и без сахара.",
                "Ох, уморилась я в пути, милый. Взбодри меня чем-нибудь крепким, только не слишком сладким.",
                "Бодрость ≥ 3, Сладость ≤ 1",
                150),
            new MoodTemplate(
                BuildConstraint(minSweetness: 3, minSmoothness: 3),
                "Длинный был день... Хочется чего-нибудь нежного, мягкого и сладкого.",
                "Такой длинный день выдался... Порадуйте чем-нибудь нежным, мягким и сладким.",
                "Душа просит уюта, парень. Сделай-ка мне что-нибудь мягкое, нежное и сладкое.",
                "Побалуй старушку, родной — хочется чего-нибудь нежного, мягкого да сладенького!",
                "Сладость ≥ 3, Мягкость ≥ 3",
                155),
            new MoodTemplate(
                BuildConstraint(minWarmth: 3, minSmoothness: 3, maxEnergy: 2),
                "Жду пересадку. Можно что-то тёплое, мягкое и не слишком крепкое?",
                "Жду свою пересадку. Можно что-нибудь тёплое, мягкое и не слишком крепкое?",
                "Жду состав не спеша, голубчик. Налей что-нибудь тёплое, мягкое — да помягче для сердца.",
                "Сижу жду поезд, милок. Свари что-нибудь тёплое, нежное и не крепкое на ночь глядя.",
                "Тепло ≥ 3, Мягкость ≥ 3, Бодрость ≤ 2",
                150),
            new MoodTemplate(
                BuildConstraint(minWarmth: 3, minEnergy: 3),
                "Ночной поезд задерживается — помогите не уснуть, но хочется чего-то тёплого.",
                "Мой поезд задерживается, а спать уже хочется... Помогите взбодриться чем-нибудь тёплым.",
                "Поезд опаздывает, друг — свари что-нибудь тёплое и бодрое, чтобы скоротать ночку.",
                "Задержали наш поезд, милый. Помоги не уснуть — сделай что-нибудь тёплое и бодрящее.",
                "Тепло ≥ 3, Бодрость ≥ 3",
                150),
            new MoodTemplate(
                BuildConstraint(maxWarmth: 0, minSmoothness: 2),
                "В вагоне было ужасно душно. Сделайте, пожалуйста, что-нибудь холодное и мягкое со льдом.",
                "В вагоне было так душно, еле доехала... Сделайте что-нибудь холодное и мягкое со льдом.",
                "Ух, натопили в купе как в бане, дружок! Освежи чем-нибудь холодным и мягким со льдом.",
                "Ох и душно же в вагоне было, родной! Подай что-нибудь прохладное, мягкое со льдом.",
                "Холодный (Тепло = 0), Мягкость ≥ 2",
                160,
                requiresIce: true)
        };

        public OrderSpec GenerateOrder(
            WeatherType weather,
            PatienceType patience,
            IIngredientAvailability availability,
            IReadOnlyList<RecipeSO> allRecipes,
            System.Random rng,
            CustomerSO customer = null,
            int nightNumber = 1)
        {
            rng ??= new System.Random();
            GuestPersona persona = GuestSpeechPersona.Resolve(customer);

            bool wantsPastry = availability != null
                && availability.IsPastryUnlocked
                && rng.NextDouble() < 0.30;

            List<RecipeSO> unlockedRecipes = FilterUnlockedRecipes(allRecipes, availability);

            if (nightNumber >= 2 && patience != PatienceType.Rushed && unlockedRecipes.Count >= 2)
            {
                double groupChance = nightNumber <= 4 ? 0.22 : (nightNumber <= 8 ? 0.28 : 0.34);
                if (rng.NextDouble() < groupChance)
                {
                    return BuildGroupOrder(unlockedRecipes, weather, patience, persona, availability, wantsPastry, nightNumber, rng);
                }
            }

            bool useDirectRecipe = unlockedRecipes.Count > 0 && rng.NextDouble() < 0.50;

            if (useDirectRecipe)
            {
                return BuildDirectRecipeOrder(unlockedRecipes, weather, patience, persona, wantsPastry, rng);
            }

            return BuildMoodOrder(weather, patience, persona, availability, wantsPastry, rng);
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

        private static OrderSpec BuildGroupOrder(
            List<RecipeSO> unlockedRecipes,
            WeatherType weather,
            PatienceType patience,
            GuestPersona persona,
            IIngredientAvailability availability,
            bool wantsPastryOnLast,
            int nightNumber,
            System.Random rng)
        {
            int groupSize = nightNumber >= 5 && rng.NextDouble() >= 0.65 ? 3 : 2;
            var remainingRecipes = new List<RecipeSO>(unlockedRecipes);
            var items = new List<OrderSpec>(groupSize);
            var spokenLabels = new List<string>(groupSize);
            var hintParts = new StringBuilder();
            hintParts.Append($"Компания ({groupSize}): ");

            for (int i = 0; i < groupSize; i++)
            {
                bool itemWantsPastry = wantsPastryOnLast && i == groupSize - 1;
                OrderSpec itemSpec;
                string spokenName;

                if (remainingRecipes.Count > 0)
                {
                    RecipeSO chosen = PickRecipeForWeather(remainingRecipes, weather, rng);
                    remainingRecipes.Remove(chosen);

                    string recipeName = string.IsNullOrEmpty(chosen.displayName) ? chosen.id : chosen.displayName;
                    string itemPrompt = FormatRecipePrompt(recipeName, patience, persona, rng);
                    if (itemWantsPastry)
                    {
                        itemPrompt += FormatPastryAddon(persona);
                    }

                    itemSpec = OrderSpec.FromRecipe(chosen, itemPrompt, itemWantsPastry);
                    if (itemWantsPastry)
                    {
                        itemSpec.hintSummary = string.IsNullOrEmpty(itemSpec.hintSummary)
                            ? "Выпечка"
                            : $"{itemSpec.hintSummary} + Выпечка";
                    }

                    spokenName = recipeName;
                }
                else
                {
                    itemSpec = BuildMoodOrder(weather, patience, persona, availability, itemWantsPastry, rng);
                    spokenName = !string.IsNullOrEmpty(itemSpec.hintSummary)
                        ? itemSpec.hintSummary
                        : "напиток по настроению";
                }

                items.Add(itemSpec);
                spokenLabels.Add(spokenName);

                if (i > 0)
                {
                    hintParts.Append(" · ");
                }

                string itemHint = !string.IsNullOrEmpty(itemSpec.hintSummary) ? itemSpec.hintSummary : spokenName;
                hintParts.Append($"{i + 1}. {itemHint}");
            }

            string prompt = FormatGroupPrompt(spokenLabels, persona, rng);
            if (wantsPastryOnLast)
            {
                prompt += FormatPastryAddon(persona);
            }

            return OrderSpec.FromGroup(items, prompt, hintParts.ToString());
        }

        private static string FormatGroupPrompt(List<string> drinkNames, GuestPersona persona, System.Random rng)
        {
            int pick = rng.Next(2);
            if (drinkNames.Count >= 3)
            {
                string r1 = drinkNames[0];
                string r2 = drinkNames[1];
                string r3 = drinkNames[2];

                switch (persona)
                {
                    case GuestPersona.ElderlyWoman:
                        return pick == 0
                            ? $"Нас трое в купе не спит, милок — согреешь компанию? Сначала «{r1}», потом «{r2}», и ещё «{r3}»!"
                            : $"Ох, на всё наше купе беру, родной! Приготовь по очереди: «{r1}», «{r2}» и «{r3}».";
                    case GuestPersona.ElderlyMan:
                        return pick == 0
                            ? $"Нас трое из соседнего вагона вышло, дружок — согреешь компанию? Сначала «{r1}», потом «{r2}», да ещё «{r3}»!"
                            : $"Большая компания у нас в купе, мастер! Свари-ка по порядку: «{r1}», «{r2}» и «{r3}».";
                    case GuestPersona.Female:
                        return pick == 0
                            ? $"Нас трое из соседнего вагона — согреете нашу компанию? Сначала «{r1}», потом «{r2}», и ещё «{r3}»!"
                            : $"Решили устроить ночное чаепитие в купе! Можно по очереди «{r1}», «{r2}» и «{r3}»?";
                    default: // Male
                        return pick == 0
                            ? $"Нас трое из соседнего вагона — согреете компанию? Сначала «{r1}», потом «{r2}», и ещё «{r3}»!"
                            : $"Целое купе проснулось на перегоне! Сделайте по очереди: «{r1}», «{r2}» и «{r3}».";
                }
            }

            string d1 = drinkNames.Count > 0 ? drinkNames[0] : "Эспрессо";
            string d2 = drinkNames.Count > 1 ? drinkNames[1] : "Латте";

            switch (persona)
            {
                case GuestPersona.ElderlyWoman:
                    return pick == 0
                        ? $"Мы с попутчицей вдвоём в купе едем, милок! Приготовь нам по очереди: «{d1}» и «{d2}», пожалуйста."
                        : $"На двоих в вагон несу, родной! Свари сначала «{d1}», а следом «{d2}».";
                case GuestPersona.ElderlyMan:
                    return pick == 0
                        ? $"Мы с приятелем вдвоём в купе едем, дружок! Приготовь нам по очереди: «{d1}» и «{d2}»."
                        : $"Вышел за напитками на двоих, мастер. Свари-ка сначала «{d1}», потом «{d2}»!";
                case GuestPersona.Female:
                    return pick == 0
                        ? $"Мы едем вдвоём в купе! Приготовьте нам по очереди: «{d1}» и «{d2}», пожалуйста."
                        : $"Подруга ждёт в вагоне — возьму на двоих! Сделайте сначала «{d1}», а потом «{d2}».";
                default: // Male
                    return pick == 0
                        ? $"Мы едем вдвоём в купе! Приготовьте нам по очереди: «{d1}» и «{d2}»."
                        : $"С попутчиком вышли размяться на перрон. Сделайте нам «{d1}», а следом «{d2}»!";
            }
        }

        private static OrderSpec BuildDirectRecipeOrder(
            List<RecipeSO> unlockedRecipes,
            WeatherType weather,
            PatienceType patience,
            GuestPersona persona,
            bool wantsPastry,
            System.Random rng)
        {
            RecipeSO chosen = PickRecipeForWeather(unlockedRecipes, weather, rng);
            string recipeName = string.IsNullOrEmpty(chosen.displayName) ? chosen.id : chosen.displayName;
            string prompt = FormatRecipePrompt(recipeName, patience, persona, rng);

            if (wantsPastry)
            {
                prompt += FormatPastryAddon(persona);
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
            GuestPersona persona,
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

            string prompt = template.GetPromptFor(persona);
            if (patience == PatienceType.Rushed)
            {
                prompt = (persona == GuestPersona.ElderlyWoman
                    ? "Ой, скоро мой поезд объявляют! "
                    : (persona == GuestPersona.ElderlyMan ? "Скоро посадка, дружок! " : "Скоро посадка! ")) + prompt;
            }

            string hint = template.HintSummary;
            if (wantsPastry)
            {
                prompt += FormatPastryAddon(persona);
                hint += " + Выпечка";
            }

            return OrderSpec.FromMood(template.Constraint, prompt, hint, template.BasePrice, wantsPastry);
        }

        private static string FormatPastryAddon(GuestPersona persona)
        {
            switch (persona)
            {
                case GuestPersona.ElderlyWoman:
                    return " И булочку какую-нибудь свежую в дорогу, милок.";
                case GuestPersona.ElderlyMan:
                    return " И свежей выпечки к нему прихвачу, дружок.";
                case GuestPersona.Female:
                    return " И что-нибудь вкусненькое из выпечки с собой.";
                default:
                    return " И возьму что-нибудь из выпечки в дорогу.";
            }
        }

        private static string FormatRecipePrompt(string recipeName, PatienceType patience, GuestPersona persona, System.Random rng)
        {
            int pick = rng.Next(2);
            switch (persona)
            {
                case GuestPersona.ElderlyWoman:
                    switch (patience)
                    {
                        case PatienceType.Rushed:
                            return pick == 0
                                ? $"Ой, мой поезд скоро уходит, милок! Успеешь сварить «{recipeName}»?"
                                : $"Тороплюсь на посадку, родной — сделай поскорее «{recipeName}», пожалуйста.";
                        case PatienceType.Relaxed:
                            return pick == 0
                                ? $"Как у вас уютно, золотце… Я не спешу, приготовь-ка мне «{recipeName}»."
                                : $"Присела отдохнуть с дороги. Свари старушке «{recipeName}», милый.";
                        default:
                            return pick == 0
                                ? $"Здравствуй, голубчик! Можно мне чашечку «{recipeName}»?"
                                : $"Добрый вечер, родной. Приготовь, пожалуйста, «{recipeName}».";
                    }

                case GuestPersona.ElderlyMan:
                    switch (patience)
                    {
                        case PatienceType.Rushed:
                            return pick == 0
                                ? $"Скоро мой состав трогается, дружок! Сделаем быстро «{recipeName}»?"
                                : $"Спешу к вагону, парень — налей-ка побыстрее «{recipeName}»!";
                        case PatienceType.Relaxed:
                            return pick == 0
                                ? $"Никуда не тороплюсь, голубчик… Свари-ка по старинке «{recipeName}»."
                                : $"Хорошо здесь в ночную пору. Подай неспешно «{recipeName}», друг.";
                        default:
                            return pick == 0
                                ? $"Добрый вечер, дружок! Приготовь мне «{recipeName}», будь добр."
                                : $"Здравствуй, мастер. Налей-ка «{recipeName}», если не затруднит.";
                    }

                case GuestPersona.Female:
                    switch (patience)
                    {
                        case PatienceType.Rushed:
                            return pick == 0
                                ? $"Ой, скоро посадка! Успеем сделать «{recipeName}» с собой?"
                                : $"Мой поезд через пару минут — можно быстро «{recipeName}», пожалуйста?";
                        case PatienceType.Relaxed:
                            return pick == 0
                                ? $"Как у вас тепло и пахнет кофе… Я не спешу, сделайте «{recipeName}», пожалуйста."
                                : $"Наконец-то добралась до стойки! Приготовьте неспешно «{recipeName}».";
                        default:
                            return pick == 0
                                ? $"Добрый вечер! Можно мне «{recipeName}», пожалуйста?"
                                : $"Здравствуйте! Сделайте мне «{recipeName}», если можно.";
                    }

                default: // Male
                    switch (patience)
                    {
                        case PatienceType.Rushed:
                            return pick == 0
                                ? $"Скоро посадка! Можно быстро «{recipeName}»?"
                                : $"Мой поезд через пару минут — успеем сделать «{recipeName}»?";
                        case PatienceType.Relaxed:
                            return pick == 0
                                ? $"Я никуда не спешу... Приготовьте, пожалуйста, «{recipeName}»."
                                : $"Как у вас тепло. Можно неспешно «{recipeName}»?";
                        default:
                            return pick == 0
                                ? $"Добрый вечер. Сделаете «{recipeName}», пожалуйста?"
                                : $"Мне бы «{recipeName}», если можно.";
                    }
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
