using System;
using System.Collections.Generic;
using NightPlatform.Data;
using UnityEngine;

namespace NightPlatform.Editor
{
    /// <summary>
    /// Declarative specification for one dialogue stage of a story regular.
    /// Converts cleanly into a runtime <see cref="CustomerDialogueStage"/> once RecipeSO assets exist.
    /// </summary>
    [Serializable]
    public sealed class StoryStageSpec
    {
        public int stageIndex;
        public bool usePatienceOverride;
        public PatienceType stagePatienceOverride;
        public string[] introLines;

        public bool isMoodOrder;
        public string recipeId;
        public FlavorConstraint moodConstraint;
        public string orderPrompt;
        public string moodHintSummary;
        public int moodBasePrice;
        public bool wantsPastry;

        public string idealReactionLine;
        public string goodReactionLine;
        public string mismatchReactionLine;
        public string timeoutLeaveLine;
        public string storyRewardId;

        public CustomerDialogueStage ToDialogueStage(Dictionary<string, RecipeSO> recMap)
        {
            OrderSpec order;
            if (isMoodOrder)
            {
                order = OrderSpec.FromMood(
                    moodConstraint,
                    orderPrompt,
                    moodHintSummary,
                    moodBasePrice > 0 ? moodBasePrice : 165,
                    wantsPastry);
            }
            else
            {
                RecipeSO recipe = null;
                if (recMap != null && !string.IsNullOrEmpty(recipeId))
                {
                    recMap.TryGetValue(recipeId, out recipe);
                }

                order = OrderSpec.FromRecipe(recipe, orderPrompt, wantsPastry);
            }

            return new CustomerDialogueStage
            {
                stageIndex = stageIndex,
                usePatienceOverride = usePatienceOverride,
                stagePatienceOverride = stagePatienceOverride,
                introLines = introLines,
                scriptedOrder = order,
                idealReactionLine = idealReactionLine,
                goodReactionLine = goodReactionLine,
                mismatchReactionLine = mismatchReactionLine,
                timeoutLeaveLine = timeoutLeaveLine,
                storyRewardId = storyRewardId
            };
        }
    }

    /// <summary>
    /// Declarative specification for an expanded story regular (cust_story_07 .. cust_story_20).
    /// </summary>
    [Serializable]
    public sealed class StoryCustomerSpec
    {
        public string id;
        public string displayName;
        public string roleSubtitle;
        public PatienceType defaultPatienceType;
        public Color accentColor;
        public string artKey;
        public List<StoryStageSpec> stages = new List<StoryStageSpec>();

        public List<CustomerDialogueStage> BuildDialogueStages(Dictionary<string, RecipeSO> recMap)
        {
            var result = new List<CustomerDialogueStage>(stages.Count);
            for (int i = 0; i < stages.Count; i++)
            {
                result.Add(stages[i].ToDialogueStage(recMap));
            }
            return result;
        }
    }

    /// <summary>
    /// Declarative specification for an expanded unique generic passenger (gen_pass_01 .. gen_pass_68).
    /// </summary>
    [Serializable]
    public sealed class GenericCustomerSpec
    {
        public string id;
        public string displayName;
        public string roleSubtitle;
        public PatienceType defaultPatienceType;
        public Color accentColor;
        public string artKey;
    }

    /// <summary>
    /// Expanded V2 guest catalog providing 82 brand-new illustrated guests:
    ///   - 14 Story Regulars (cust_story_07 .. cust_story_20) -> 20 Story Regulars total
    ///   - 68 Unique Generic Passengers (gen_pass_01 .. gen_pass_68) -> 80 Generic Passengers total
    /// Combined with the original 6 story + 12 generic guests = 100 distinct illustrated guests!
    /// </summary>
    public static class NightPlatformGuestCatalog
    {
        private static StoryStageSpec RecipeStage(
            int index,
            string[] intro,
            string recipeId,
            string prompt,
            string ideal,
            string good,
            string mismatch,
            string timeout,
            bool wantsPastry = false,
            bool usePatienceOverride = false,
            PatienceType patienceOverride = PatienceType.Standard,
            string rewardId = null)
        {
            return new StoryStageSpec
            {
                stageIndex = index,
                usePatienceOverride = usePatienceOverride,
                stagePatienceOverride = patienceOverride,
                introLines = intro,
                isMoodOrder = false,
                recipeId = recipeId,
                moodConstraint = FlavorConstraint.Unconstrained,
                orderPrompt = prompt,
                moodHintSummary = string.Empty,
                moodBasePrice = 0,
                wantsPastry = wantsPastry,
                idealReactionLine = ideal,
                goodReactionLine = good,
                mismatchReactionLine = mismatch,
                timeoutLeaveLine = timeout,
                storyRewardId = rewardId
            };
        }

        private static StoryStageSpec MoodStage(
            int index,
            string[] intro,
            FlavorConstraint constraint,
            string prompt,
            string hintSummary,
            int basePrice,
            string ideal,
            string good,
            string mismatch,
            string timeout,
            bool wantsPastry = false,
            bool usePatienceOverride = false,
            PatienceType patienceOverride = PatienceType.Standard,
            string rewardId = null)
        {
            return new StoryStageSpec
            {
                stageIndex = index,
                usePatienceOverride = usePatienceOverride,
                stagePatienceOverride = patienceOverride,
                introLines = intro,
                isMoodOrder = true,
                recipeId = null,
                moodConstraint = constraint,
                orderPrompt = prompt,
                moodHintSummary = hintSummary,
                moodBasePrice = basePrice,
                wantsPastry = wantsPastry,
                idealReactionLine = ideal,
                goodReactionLine = good,
                mismatchReactionLine = mismatch,
                timeoutLeaveLine = timeout,
                storyRewardId = rewardId
            };
        }

        private static FlavorConstraint Constraint(
            int minWarmth = 0, int maxWarmth = 5,
            int minEnergy = 0, int maxEnergy = 5,
            int minSweetness = 0, int maxSweetness = 5,
            int minSpice = 0, int maxSpice = 5,
            int minSmoothness = 0, int maxSmoothness = 5)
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

        /// <summary>
        /// Returns 14 brand-new story regulars (cust_story_07 .. cust_story_20),
        /// each with 3 full multi-night dialogue stages.
        /// </summary>
        public static List<StoryCustomerSpec> GetExpandedStoryCustomers()
        {
            return new List<StoryCustomerSpec>
            {
                // 07. Григорий Семёнович — Часовщик с вокзальной башни
                new StoryCustomerSpec
                {
                    id = "cust_story_07",
                    displayName = "Григорий Семёнович",
                    roleSubtitle = "Часовщик с вокзальной башни",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.85f, 0.65f, 0.28f),
                    artKey = "char_story_07",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Добрый вечер, юноша. Только спустился с башни — смазывал главный маятник 1912 года.",
                                "На морозе латунь поёт иначе, а руки совсем застыли — без горячей кружки пружину не удержать."
                            },
                            "rec_black_tea",
                            "Налейте мне станционного чёрного чая — простого и горячего, как старый механизм.",
                            "Точность до секунды! Крепкий, честный вкус — словно башенные часы пошли ровно.",
                            "Хороший чай, согрел ладони. Благодарю вас.",
                            "Занятная смесь, но для башенного холода всё горячее впрок.",
                            "Пробьёт полночь без меня — пора наверх, проверять анкер!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Представляете, в глубине часового футляра я нашёл латунную капсулу с запиской первого мастера.",
                                "Он писал: «Пока на первом пути светится буфет, вокзал не постареет»."
                            },
                            Constraint(minWarmth: 3, minEnergy: 2, minSpice: 1),
                            "Соберите что-нибудь тёплое, бодрящее и с лёгкой пряностью — сегодня долгая калибровка.",
                            "Тепло ≥ 3 · Бодрость ≥ 2 · Пряность ≥ 1",
                            175,
                            "Безупречный ход! Пряность будит память лучше любого боя курантов.",
                            "Славно получилось, ровно и тепло.",
                            "Чуть спешит по вкусу, как неотрегулированный баланс, но спасибо!",
                            "Пойду заводить гири, зайду на следующей неделе."),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Слышите этот ровный медный звон в полночь? Башенные часы снова идут секунда в секунду!",
                                "Приглашаю вас поднять чашку за то, чтобы время на нашей станции всегда текло мягко."
                            },
                            "rec_cinnamon_raf",
                            "Отметим это дело рафом с корицей — хочется настоящего праздника.",
                            "Изумительно! Бархат и латунное тепло. Пусть этот вкус запомнит вся станция!",
                            "Очень нежно и уютно, спасибо за добрую компанию.",
                            "Не совсем раф, но в такую торжественную ночь я ничуть не в обиде.",
                            "До следующего боя курантов, друг мой!")
                    }
                },

                // 08. Элеонора — Оперная певица
                new StoryCustomerSpec
                {
                    id = "cust_story_08",
                    displayName = "Элеонора",
                    roleSubtitle = "Оперная певица",
                    defaultPatienceType = PatienceType.Standard,
                    accentColor = new Color(0.66f, 0.31f, 0.47f),
                    artKey = "char_story_08",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Ах, какой сквозняк на перроне! Поезд из консерваторских гастролей опоздал на час.",
                                "Через два дня зимняя премьера, а связки просят тепла и нежности."
                            },
                            "rec_classic_cocoa",
                            "Сделайте мне тёплое какао, пожалуйста — мягкое, без резкой горечи.",
                            "Браво! Какая шелковистая нота — голос буквально расправил крылья!",
                            "Очень мило и мягко, благодарю вас.",
                            "Немного не та тональность для певицы, но согреться помогло.",
                            "Шофёр уже ждёт у входа, увы — до встречи!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Генеральная репетиция шла до полуночи, дирижёр требовал от меня огня в третьем акте.",
                                "Знаете, в вашей тихой кофейне дышится свободнее, чем в любой гримёрке."
                            },
                            Constraint(minWarmth: 3, minSweetness: 2, minSmoothness: 3),
                            "Подарите мне что-нибудь тёплое, сладкое и исключительно мягкое — для бархатного тембра.",
                            "Тепло ≥ 3 · Сладость ≥ 2 · Мягкость ≥ 3",
                            185,
                            "Восхитительно! Прямо как адажио в тёплом зале при свечах.",
                            "Очень приятно, связки говорят вам спасибо.",
                            "Резковато для сопрано, но ваш уют компенсирует всё.",
                            "Убегаю отдыхать перед премьерой — пожелайте ни пуха!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Три выхода на бис и море белых роз! Премьера прошла ошеломительно!",
                                "Я не могла уехать на ночном поезде, не разделив с вами этот триумф."
                            },
                            "rec_vanilla_raf",
                            "Классический ванильный раф, маэстро! За овации и ваш золотой фонарь!",
                            "Дивный шедевр! Если откроете кофейню в фойе театра — я ваш первый меценат!",
                            "Прелестно и нарядно, спасибо за поддержку!",
                            "Неожиданная импровизация, но сегодня я счастлива и готова простить всё!",
                            "Поезд зовёт на новые гастроли — до возвращения!")
                    }
                },

                // 09. Марфа Петровна — Хозяйка ночной пекарни
                new StoryCustomerSpec
                {
                    id = "cust_story_09",
                    displayName = "Марфа Петровна",
                    roleSubtitle = "Хозяйка ночной пекарни",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.81f, 0.42f, 0.24f),
                    artKey = "char_story_09",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Здравствуй, родной! У меня в пекарне за углом опара подходит — выскочила на минутку перевести дух.",
                                "Пахнет у тебя тут на весь переулок: кофейное зерно с корицей — прямо песня!"
                            },
                            "rec_cinnamon_cappuccino",
                            "Сделай-ка мне капучино с корицей — посмотрю, как коллега со специями дружит.",
                            "Ох, золотые руки! И пенка пышная, как моя сдоба, и корица свежайшая!",
                            "Вкусно, душевно! Сразу видно — с любовью варишь.",
                            "Ну, ничего страшного, первый блин бывает комом — главное, горячо!",
                            "Ой, тесто в расстойке убежит! Побежала к печам!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Помнишь, я всё искала пряность для зимних рогаликов? Вчера попробовала добавить щепотку кардамона.",
                                "Так первые пассажиры на рассвете весь противень за десять минут расхватали!"
                            },
                            Constraint(minWarmth: 3, minSweetness: 2, minSpice: 1),
                            "Угости меня чем-нибудь горячим, сладеньким и пряным — под стать зимней выпечке!",
                            "Тепло ≥ 3 · Сладость ≥ 2 · Пряность ≥ 1",
                            180,
                            "Ах, какая красота! Будто в рождественскую булочную зашла!",
                            "Очень славно, согревает до самой души.",
                            "Чуть скромнее по аромату, чем я ждала, но всё равно спасибо, милый.",
                            "Пора вынимать багеты из печи — загляну ещё!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Принесла тебе к стойке тёплую плетёнку — пускай гости знают, что у нас на улице дружба ремёсел.",
                                "Пока наши окна светятся рядом в три часа ночи, городу не страшен никакой мороз."
                            },
                            "rec_honey_oat_latte",
                            "А мне, пожалуйста, медовый овсяный латте — уж очень хвалят его твои гости.",
                            "Медовая сказка! Вот это настоящее мастерство — низкий тебе поклон!",
                            "Мягкий и добрый напиток, как раз для ночной смены.",
                            "Не совсем овсяный медовый, но я всё равно к тебе как к родному хожу!",
                            "Пора открывать ставни пекарни — доброго тебе утра!")
                    }
                },

                // 10. Арсений — Астроном из обсерватории
                new StoryCustomerSpec
                {
                    id = "cust_story_10",
                    displayName = "Арсений",
                    roleSubtitle = "Астроном из обсерватории",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.34f, 0.45f, 0.72f),
                    artKey = "char_story_10",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Привет! Еду последней электричкой на холм, в обсерваторию — сегодня окно в облаках обещают.",
                                "На куполе минус двенадцать, без правильного топлива до рассвета не досижу."
                            },
                            "rec_americano",
                            "Можно мне американо? Чистый и горячий, чтобы не прозевать транзит кометы.",
                            "Отлично! Ясность ума — сто процентов, прямо как при нулевой облачности.",
                            "Хороший кофе, точно поможет не заснуть у окуляра.",
                            "Странная орбита вкуса, но кофеин работает — спасибо!",
                            "Электричка на холм уже на втором пути — бегу!"),
                        RecipeStage(
                            1,
                            new[]
                            {
                                "Три ночи подряд небо было затянуто пеленой, я уже почти отчаялся поймать хвост кометы.",
                                "А сейчас вышел на платформу — и между фонарями увидел яркий Орион!"
                            },
                            "rec_black_filter",
                            "Сварите чёрный фильтр-кофе, пожалуйста — он идеально подходит для долгих наблюдений.",
                            "Чистейший вкус, без единой лишней помехи! Словно прозрачное зимнее небо.",
                            "Ровный и бодрый фильтр, благодарю!",
                            "Не совсем фильтр, но сегодня у меня слишком хорошее настроение, чтобы спорить.",
                            "Надо успеть открыть купол до полуночи — до скорого!"),
                        MoodStage(
                            2,
                            new[]
                            {
                                "Я поймал её! Комета прошла точно по расчётной дуге — оставил вам её набросок на салфетке!",
                                "Удивительно: в бесконечном космосе самый тёплый маяк всё равно здесь, на вашем перроне."
                            },
                            Constraint(minWarmth: 3, minEnergy: 2, minSmoothness: 2),
                            "Сделайте что-нибудь тёплое, бодрое и мягкое — отметить удачную ночь наблюдений!",
                            "Тепло ≥ 3 · Бодрость ≥ 2 · Мягкость ≥ 2",
                            185,
                            "Космический баланс! Назову следующую открытую звёздочку в честь вашей кофейни.",
                            "Очень уютно и бодрит, спасибо!",
                            "Чуть не совпало с расчётами, но вечер всё равно незабываемый.",
                            "Поеду проявлять снимки — увидимся под ясным небом!")
                    }
                },

                // 11. Иосиф Маркович — Букинист-антиквар
                new StoryCustomerSpec
                {
                    id = "cust_story_11",
                    displayName = "Иосиф Маркович",
                    roleSubtitle = "Букинист-антиквар",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.56f, 0.23f, 0.27f),
                    artKey = "char_story_11",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Добрейшего вечера. Возвращаюсь с аукциона редких изданий — раздобыл железнодорожный альманах 1924 года.",
                                "Старые страницы любят тишину, тёплый свет и неспешный глоток."
                            },
                            "rec_latte",
                            "Приготовьте мне классический латте, будьте любезны — почитаю в уголке.",
                            "Изысканно! Мягкий, как сафьяновый переплёт редкого тома.",
                            "Весьма достойный латте, благодарю вас.",
                            "Своеобразное издание рецепта, но согревает исправно.",
                            "Простите, нужно успеть запереть книжную лавку на ночь."),
                        RecipeStage(
                            1,
                            new[]
                            {
                                "Знаете, что я обнаружил между страниц того альманаха? Рукописный листок рецептов здешнего буфета!",
                                "Оказывается, сто лет назад тут варили кофе с кардамоном специально для почтовых курьеров."
                            },
                            "rec_cardamom_filter",
                            "Не найдётся ли у вас фильтра с кардамоном? Хочу прикоснуться к живой истории!",
                            "Потрясающе! Словно открыл сундук с письмами начала века — настоящий аромат эпохи!",
                            "Очень благородная пряность, спасибо!",
                            "Не совсем тот исторический состав, но дух места чувствуется.",
                            "Оставлю вам копию той страницы в следующий раз — пора на поезд!"),
                        MoodStage(
                            2,
                            new[]
                            {
                                "Я переплёл ту старую заметку в аккуратную кожаную обложку — пусть хранится у вас за стойкой.",
                                "Хорошие книги и хорошие кофейни живут тем, что люди возвращаются к ним снова и снова."
                            },
                            Constraint(minWarmth: 3, minSpice: 2, minSmoothness: 2),
                            "Угостите меня пряным, мягким и по-настоящему согревающим напитком — на долгую память.",
                            "Тепло ≥ 3 · Пряность ≥ 2 · Мягкость ≥ 2",
                            205,
                            "Бесценный экземпляр! Лучшая глава в моей зимней коллекции впечатлений.",
                            "Замечательно и душевно, благодарю от всего сердца.",
                            "Пусть и с вольным переводом, но тепло здесь искреннее.",
                            "Добрых вам читателей и гостей, мой друг!")
                    }
                },

                // 12. Светлана — Водитель ночного трамвая
                new StoryCustomerSpec
                {
                    id = "cust_story_12",
                    displayName = "Светлана",
                    roleSubtitle = "Водитель ночного трамвая",
                    defaultPatienceType = PatienceType.Rushed,
                    accentColor = new Color(0.24f, 0.50f, 0.59f),
                    artKey = "char_story_12",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Привет! Мой трамвай на кольце у вокзала стоит ровно четыре минуты — и снова в рейс!",
                                "Снег метёт на стрелки, глаза слипаются, выручай скорей!"
                            },
                            "rec_espresso",
                            "Один крепкий эспрессо, пожалуйста — времени в обрез!",
                            "Молния! Вот это заряд — до самого депо хватит! Спасибо!",
                            "Быстро и бодро, выручил!",
                            "Чуть мягче, чем нужно за контроллером, но некогда — побежала!",
                            "Звонок! Мне пора на линию — в другой раз!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Rushed),
                        MoodStage(
                            1,
                            new[]
                            {
                                "На ночном маршруте публика особенная: кто с завода, кто с концерта, кто просто влюблённый.",
                                "А мне так приятно видеть твою тёплую витрину на каждом круге — будто кто-то ждёт."
                            },
                            Constraint(minWarmth: 3, minEnergy: 3, maxSweetness: 2),
                            "Сделай что-нибудь очень бодрое, горячее и не слишком сладкое — ещё два круга по городу!",
                            "Тепло ≥ 3 · Бодрость ≥ 3 · Сладость ≤ 2",
                            165,
                            "В самую десятку! Рельсы сами запоют после такого глотка!",
                            "Отлично бодрит, спасибо за скорость!",
                            "Сладковато для смены, но горячее в мороз — уже спасение.",
                            "Светофор переключился — лечу в кабину!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Rushed),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Угадай что? Сегодня у меня выходной! Первый спокойный вечер за весь декабрь!",
                                "Пришла к тебе пешком, без расписания — наконец-то посижу и никуда не побегу."
                            },
                            "rec_caramel_latte",
                            "Налей мне карамельный латте — хочу почувствовать себя обычным пассажиром.",
                            "Какое блаженство! Оказывается, ночь прекрасна, когда на неё смотришь не через лобовое стекло.",
                            "Очень вкусно и уютно, спасибо за этот отдых!",
                            "Не совсем карамельный, но в выходной мне всё в радость!",
                            "Пойду прогуляюсь по тихому снегу — до следующей смены!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Relaxed)
                    }
                },

                // 13. Ксения — Ботаник из оранжереи
                new StoryCustomerSpec
                {
                    id = "cust_story_13",
                    displayName = "Ксения",
                    roleSubtitle = "Ботаник из оранжереи",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.35f, 0.59f, 0.39f),
                    artKey = "char_story_13",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Добрый вечер! Везла саженцы розмарина в городскую оранжерею — на платформе так холодно, что прячу их за пазухой.",
                                "У вас тут воздух тёплый и влажный от пара, как в тропическом крыле!"
                            },
                            "rec_vanilla_latte",
                            "Можно мне ванильный латте? Очень люблю натуральный аромат стручковой ванили.",
                            "Ммм, настоящий цветочный шлейф! Даже веточка в кармане будто ожила!",
                            "Очень нежно и приятно, спасибо.",
                            "Немного другой букет, но всё равно приятно погреться.",
                            "Боюсь, саженцы замёрзнут — поспешу под стекло оранжереи!"),
                        RecipeStage(
                            1,
                            new[]
                            {
                                "Вы не поверите: наш старый лимонный куст впервые за пять лет набрал бутоны посреди зимы!",
                                "Видимо, тепло заразительно — от вашего окна до самой оранжереи дотянулось."
                            },
                            "rec_mint_green_tea",
                            "Заварите мне мятный зелёный чай, пожалуйста — хочется свежей зелёной ноты.",
                            "Чистая весна в чашке! Пахнет утренней росой и свежим листом.",
                            "Лёгкий и спокойный вкус, благодарю вас!",
                            "Не совсем мятный зелёный, но мне всё равно у вас хорошо.",
                            "Пора проверять термометры в теплице — скоро вернусь!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Расцвёл! Весь зимний сад пахнет цитрусом, а я принесла вам свежую веточку на удачу!",
                                "Пусть посреди снега у вас на стойке всегда живёт кусочек лета."
                            },
                            "rec_citrus_spiced_tea",
                            "Налейте зимний цитрусовый чай — отпразднуем декабрьское цветение!",
                            "Изумительно! Апельсиновая цедра и корица звучат прямо как наша оранжерея в цвету!",
                            "Очень солнечно и тепло, спасибо огромное!",
                            "Немного не цитрусовый чай, но за доброту — букет благодарностей!",
                            "До встречи! Заходите весной смотреть, как завяжутся плоды!")
                    }
                },

                // 14. Руслан — Джазовый саксофонист
                new StoryCustomerSpec
                {
                    id = "cust_story_14",
                    displayName = "Руслан",
                    roleSubtitle = "Джазовый саксофонист",
                    defaultPatienceType = PatienceType.Standard,
                    accentColor = new Color(0.77f, 0.48f, 0.21f),
                    artKey = "char_story_14",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Вечер добрый, шеф! Только закончил ночной сет в подвальном клубе у депо.",
                                "Медь саксофона на улице стынет за секунду, а душа просит такого же густого ритма."
                            },
                            "rec_cappuccino",
                            "Собери-ка мне классический капучино — с плотной пенкой, как хороший джазовый стандарт.",
                            "О да, вот это грув! Бархатная пенка и чистый удар эспрессо — блеск!",
                            "Хороший ритм, мне нравится!",
                            "Немного фри-джаз вышел, но смелость уважаю!",
                            "Последний ночной автобус уходит — поймаю его на бегу!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Пишу новую пьесу — «Блюз третьего пути». Там в начале звучит шипение пара, прямо как у твоей кофемашины.",
                                "Иногда лучшие мелодии рождаются не на сцене, а в очереди за ночным кофе."
                            },
                            Constraint(minWarmth: 3, minEnergy: 2, minSpice: 1, minSmoothness: 2),
                            "Сыграй мне импровизацию: тёплую, бодрую, мягкую и с пряной искоркой!",
                            "Тепло ≥ 3 · Бодрость ≥ 2 · Пряность ≥ 1 · Мягкость ≥ 2",
                            195,
                            "Чистое золото! Это не напиток — это соло на тенор-саксофоне в полночь!",
                            "Звучит достойно, есть характер!",
                            "Чуть мимо гармонии, но всё равно душевно посидели.",
                            "Увидимся после следующего джема, приятель!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Вчера сыграли «Блюз третьего пути» на бис — весь зал притих, будто реально услышал ночной поезд.",
                                "Если не против, как-нибудь сыграю здесь тихую коду прямо под снегопад!"
                            },
                            "rec_station_spiced_raf",
                            "Фирменный пряный станционный раф, маэстро — за вдохновение и тёплый свет!",
                            "Вот это хит! Кардамон, корица, сливки — идеальный финал для идеального вечера!",
                            "Шикарно, по-домашнему и с размахом!",
                            "Не совсем фирменный раф, но за атмосферу ставлю высший балл!",
                            "Береги этот свет, друг — скоро снова загляну!")
                    }
                },

                // 15. Пётр Алексеевич — Почтмейстер ночной сортировки
                new StoryCustomerSpec
                {
                    id = "cust_story_15",
                    displayName = "Пётр Алексеевич",
                    roleSubtitle = "Почтмейстер ночной сортировки",
                    defaultPatienceType = PatienceType.Rushed,
                    accentColor = new Color(0.28f, 0.41f, 0.62f),
                    artKey = "char_story_15",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Здравия желаю! Почтовый вагон прибывает через двенадцать минут, триста мешков на разгрузку.",
                                "Цифровой век, говорят, а рукописных писем зимой меньше не становится — люди скучают."
                            },
                            "rec_americano",
                            "Мне бы американо поскорее — пока штемпели греются в сортировочной.",
                            "Точно по расписанию! Крепко, ясно, без единой задержки!",
                            "Отлично, выручили почтовую службу!",
                            "Сортировка слегка перепутала посылку, но горячо — и то ладно!",
                            "Почтовый состав подают на путь — бегу принимать мешки!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Rushed),
                        RecipeStage(
                            1,
                            new[]
                            {
                                "Храню в сумке один старый конверт с сургучной печатью — три года искал адресата по всем веткам.",
                                "Сегодня в списках пассажиров вдруг мелькнула та самая фамилия!"
                            },
                            "rec_ginger_honey_tea",
                            "Сделайте имбирно-медовый чай — горло першит от мороза, а надо ещё разыскать адресата.",
                            "Ох, пробирает до самых костей — в лучшем смысле! Сил прибавилось вдвое!",
                            "Добрый согревающий чай, благодарю вас!",
                            "Не совсем имбирный, но для ночного дежурства сойдёт.",
                            "Поезд уже тормозит — побежал на перрон!"),
                        MoodStage(
                            2,
                            new[]
                            {
                                "Вручил! Вы бы видели глаза той женщины, когда она узнала почерк своего брата!",
                                "Ради одной такой минуты стоит тридцать лет таскать тяжёлые почтовые сумки."
                            },
                            Constraint(minWarmth: 4, minSweetness: 1, minSpice: 1),
                            "Сегодня у меня на душе праздник — угостите чем-нибудь очень горячим, пряным и чуть сладким!",
                            "Тепло ≥ 4 · Пряность ≥ 1 · Сладость ≥ 1",
                            190,
                            "Высший сорт! Отправил бы вам благодарственную телеграмму, да вот стою прямо перед вами!",
                            "Очень вкусно, спасибо за тепло и участие.",
                            "Немного не по бланку, но радость от этого не меньше!",
                            "Спокойной смены! И пишите близким письма от руки — они греют не хуже кофе!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Standard)
                    }
                },

                // 16. Валерия — Актриса камерного театра
                new StoryCustomerSpec
                {
                    id = "cust_story_16",
                    displayName = "Валерия",
                    roleSubtitle = "Актриса камерного театра",
                    defaultPatienceType = PatienceType.Standard,
                    accentColor = new Color(0.74f, 0.26f, 0.33f),
                    artKey = "char_story_16",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Добрый вечер… не обращайте внимания, если я буду шептать реплики вполголоса.",
                                "Учу монолог про женщину, которая ждёт поезд на маленьком полустанке — ваш зал прямо декорация!"
                            },
                            "rec_oat_latte",
                            "Можно овсяный латте? Хочется чего-то лёгкого и бархатного на вечер.",
                            "Идеально! Будто луч софита мягко лёг на сцену — спасибо!",
                            "Очень нежно и вкусно.",
                            "Неожиданный режиссёрский ход, но мне всё равно тепло.",
                            "Моя электричка уходит — дорепетирую в вагоне!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Режиссёр говорит, что я играю прощание слишком громко, а настоящая грусть — тихая.",
                                "Посидела вчера у вашего окна, посмотрела на настоящих пассажиров… и вдруг всё поняла."
                            },
                            Constraint(minWarmth: 3, minSweetness: 2, minSmoothness: 2),
                            "Сделайте что-нибудь тёплое, сладкое и мягкое — как тихий свет в пустом зрительном зале.",
                            "Тепло ≥ 3 · Сладость ≥ 2 · Мягкость ≥ 2",
                            180,
                            "Ах… именно эта интонация! Ни одного лишнего жеста, чистое чувство.",
                            "Спасибо, вы удивительно тонко чувствуете настроение.",
                            "Чуть драматичнее, чем я просила, но в театре это даже полезно!",
                            "Бегу на прогон — спасибо за вдохновение!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "На вчерашнем спектакле зал молчал целую минуту после финала, а потом взорвался аплодисментами!",
                                "Знаете, в том монологе я мысленно держала в руках именно вашу тёплую кружку."
                            },
                            "rec_citrus_raf",
                            "Апельсиновый раф, пожалуйста — сегодня мне хочется ярких красок!",
                            "Восхитительный фейерверк вкуса! Вы — настоящий соавтор моей лучшей роли!",
                            "Ярко и нежно, благодарю вас!",
                            "Не совсем апельсиновый раф, но сегодня я готова аплодировать вам просто так!",
                            "Обязательно оставлю вам контрамарку на следующий спектакль!")
                    }
                },

                // 17. Борис Львович — Шахматный гроссмейстер
                new StoryCustomerSpec
                {
                    id = "cust_story_17",
                    displayName = "Борис Львович",
                    roleSubtitle = "Шахматный гроссмейстер",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.43f, 0.49f, 0.58f),
                    artKey = "char_story_17",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Добрый вечер. Играю партию по переписке со старым другом из-за Урала — сорок второй ход.",
                                "Позиция острая, а дома слишком тихо; стук поездов помогает думать."
                            },
                            "rec_black_filter",
                            "Чёрный фильтр-кофе, пожалуйста — чистая логика без отвлекающих деталей.",
                            "Гроссмейстерский уровень! Ни единой неточности во вкусе.",
                            "Строго и качественно, благодарю.",
                            "Любопытный гамбит, хотя я предпочитаю классическую теорию.",
                            "Флажок на часах падает — пора домой к доске!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Вчера всю ночь считал жертву ладьи на e6 — красиво, но рискованно.",
                                "Иногда, чтобы увидеть победный эндшпиль, нужно просто сменить угол зрения."
                            },
                            Constraint(minWarmth: 3, minEnergy: 3, maxSweetness: 1),
                            "Сварите что-нибудь горячее, максимально бодрое и почти без сахара — для остроты расчёта.",
                            "Тепло ≥ 3 · Бодрость ≥ 3 · Сладость ≤ 1",
                            170,
                            "Блестящий ход! Кажется, я только что нашёл форсированный мат в четыре хода!",
                            "Чётко и бодро, как хороший дебют.",
                            "Слишком мягкая защита для такой позиции, но спасибо.",
                            "Запишу вариант на открытке — до следующей встречи!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Пришла ответная открытка: друг сдался и приписал «Красивейшая жертва за десять лет!».",
                                "Разделите со мной победу — за ясную голову и тёплый стол в углу зала."
                            },
                            "rec_spiced_cocoa",
                            "Удивите вас? Сегодня закажу пряное какао — после победы можно позволить себе романтику.",
                            "Шах и мат зимнему холоду! Великолепная партия, мой дорогой бариста!",
                            "Очень достойно и тепло, спасибо вам!",
                            "Неожиданная перестановка ходов, но итог всё равно приятный.",
                            "До новой партии! Скоро начнём реванш.")
                    }
                },

                // 18. Дарья — Метеоролог северной станции
                new StoryCustomerSpec
                {
                    id = "cust_story_18",
                    displayName = "Дарья",
                    roleSubtitle = "Метеоролог северной станции",
                    defaultPatienceType = PatienceType.Standard,
                    accentColor = new Color(0.30f, 0.61f, 0.69f),
                    artKey = "char_story_18",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Привет! Приехала с северного метеопоста сдать журналы — ветер на путях уже пятнадцать метров в секунду!",
                                "Барометр падает стремительно: к концу недели ждите настоящую метель."
                            },
                            "rec_ginger_honey_tea",
                            "Спасите меня имбирно-медовым чаем — щёки ещё горят от северного ветра!",
                            "Огонь! Сразу +20 по Цельсию внутри — то, что доктор и синоптик прописали!",
                            "Отлично согревает, спасибо!",
                            "По шкале тепла чуть ниже прогноза, но всё равно приятно!",
                            "Мне ещё на телеграф сводку передавать — убегаю!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "В управлении сначала не поверили моему прогнозу про циклон, но я настояла на штормовом предупреждении.",
                                "Волнуюсь ужасно — вдруг ошиблась в расчётах давления?"
                            },
                            Constraint(minWarmth: 4, minSweetness: 1, minSpice: 2),
                            "Сделайте что-нибудь максимально горячее и пряное — согреться и успокоить нервы.",
                            "Тепло ≥ 4 · Пряность ≥ 2 · Сладость ≥ 1",
                            195,
                            "Настоящий антициклон в кружке! Вы прямо возвращаете веру в себя!",
                            "Очень тепло и пряно, спасибо за поддержку!",
                            "Лёгкий бриз вместо шторма, но всё равно уютно.",
                            "Пойду проверять свежую сводку со спутников — до встречи!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Циклон ударил точно в 02:15, как я и рассчитала! Все ночные поезда успели перевести на безопасные пути!",
                                "Теперь на станции к моим прогнозам прислушиваются с первого слова."
                            },
                            "rec_creamy_cocoa",
                            "Отпразднуем сливочным карамельным какао — заслужила самый уютный десерт в городе!",
                            "Невероятно нежно! Лучший прогноз на сегодня: стопроцентное счастье в вашей кофейне!",
                            "Вкуснотища! Спасибо, что верили в меня!",
                            "Не совсем сливочное какао, но сегодня я сияю ярче северного сияния!",
                            "Увидимся при ясной погоде — берегите тепло!")
                    }
                },

                // 19. Андрей — Шеф вагона-ресторана
                new StoryCustomerSpec
                {
                    id = "cust_story_19",
                    displayName = "Андрей",
                    roleSubtitle = "Шеф вагона-ресторана",
                    defaultPatienceType = PatienceType.Rushed,
                    accentColor = new Color(0.84f, 0.55f, 0.23f),
                    artKey = "char_story_19",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Салют, коллега! У нашего скорого пятнадцать минут на смену локомотива — выбежал прямо в кителе!",
                                "Накормил двести пассажиров ужином, а самому выпить нормальный кофе в вагоне негде!"
                            },
                            "rec_espresso",
                            "Дай-ка мне чистый эспрессо — оценю обжарку и руку мастера!",
                            "Браво, шеф! Крема золотая, тело плотное — на кухне бы тебя с руками оторвали!",
                            "Достойный шот, респект коллеге!",
                            "Немного не мой соус, но за старание жму руку!",
                            "Тепловоз прицепили — лечу на кухню, а то бульон убежит!",
                            usePatienceOverride: true,
                            patienceOverride: PatienceType.Rushed),
                        RecipeStage(
                            1,
                            new[]
                            {
                                "Весь перегон думал о твоей стойке: маленькое меню, свежие специи, живой разговор с каждым гостем.",
                                "Знаешь, я ведь тоже мечтаю когда-нибудь сойти с рельсов и открыть своё тихое бистро."
                            },
                            "rec_cinnamon_raf",
                            "Сваргань мне раф с корицей — хочу подсмотреть секрет твоей сливочной текстуры!",
                            "Фантастика! Шёлк, а не текстура — я в полном гастрономическом восторге!",
                            "Очень вкусно и сбалансировано, молодец!",
                            "Чуть не тот рецепт, но на моей кухне импровизации тоже случаются!",
                            "Проводница машет флажком — бегу в вагон-ресторан!"),
                        MoodStage(
                            2,
                            new[]
                            {
                                "Решился! Весной сдаю последний маршрут и беру в аренду уютный зал на набережной!",
                                "Первым делом поставлю там такую же латунную кофемашину — на память о наших ночных пересадках."
                            },
                            Constraint(minWarmth: 3, minEnergy: 2, minSweetness: 2, minSmoothness: 2),
                            "Собери мне авторский тост: тёплый, бодрый, сладкий и бархатный — за мечту!",
                            "Тепло ≥ 3 · Бодрость ≥ 2 · Сладость ≥ 2 · Мягкость ≥ 2",
                            200,
                            "Три звезды Мишлен на ночном перроне! Жду тебя на открытии почётным гостем!",
                            "Шикарно получилось, спасибо за вдохновение!",
                            "Экспериментальная подача, но душевность на высоте!",
                            "До встречи на открытии! Держи марку, коллега!")
                    }
                },

                // 20. Фёдор Иванович — Смотритель разводного моста
                new StoryCustomerSpec
                {
                    id = "cust_story_20",
                    displayName = "Фёдор Иванович",
                    roleSubtitle = "Смотритель разводного моста",
                    defaultPatienceType = PatienceType.Relaxed,
                    accentColor = new Color(0.72f, 0.53f, 0.26f),
                    artKey = "char_story_20",
                    stages = new List<StoryStageSpec>
                    {
                        RecipeStage(
                            0,
                            new[]
                            {
                                "Доброй ночки, парень. Я со старого железного моста через реку — сменился на полчаса, зашёл погреться.",
                                "Над водой туман стоит стеной, а ваши жёлтые окна от самого быка видны, точно маяк."
                            },
                            "rec_black_tea",
                            "Плесни-ка мне станционного чёрного чая — покрепче, по-речному.",
                            "Эх, хорошо пошёл! Сразу речная сырость из костей вышла. Спасибо!",
                            "Добротный чай, благодарствую.",
                            "Чудной напиток для старого смотрителя, но горячий — и ладно.",
                            "Пора на пост — баржа с углём просит проход!"),
                        MoodStage(
                            1,
                            new[]
                            {
                                "Вчера река начала схватываться первым льдом — всю ночь слушал, как льдины об опоры поют.",
                                "И каждый раз, когда скорый громыхает по пролёту, думаю: куда все эти люди спешат?"
                            },
                            Constraint(minWarmth: 4, minSpice: 1, minSmoothness: 1),
                            "Сделай что-нибудь по-настоящему горячее, с пряным духом и мягким теплом.",
                            "Тепло ≥ 4 · Пряность ≥ 1 · Мягкость ≥ 1",
                            185,
                            "Вот это якорь в бурю! Будто у тёплой печки в сторожке посидел.",
                            "Ладно сварено, согрело до самой бороды!",
                            "Немного мягче, чем я привык на ветру, но за доброту спасибо.",
                            "Туман густеет — пойду проверять сигнальные огни на мосту!"),
                        RecipeStage(
                            2,
                            new[]
                            {
                                "Знаешь, я сорок лет зажигаю фонари на мосту, чтобы суда и поезда не сбились с пути.",
                                "А теперь вижу: ты здесь делаешь точно то же самое — только для человеческих сердец."
                            },
                            "rec_station_spiced_raf",
                            "Налей мне твой знаменитый пряный станционный раф — за двух ночных смотрителей!",
                            "Поклон тебе до земли! Лучше огня в зимнюю ночь я в жизни не пробовал!",
                            "Очень душевно и богато по вкусу, спасибо!",
                            "Пусть и не по уставу, а всё равно душа поёт в твоих стенах!",
                            "Свети ярко, друг! А я буду подмигивать тебе фонарём с моста!")
                    }
                }
            };
        }

        /// <summary>
        /// Returns 68 brand-new unique generic passengers (gen_pass_01 .. gen_pass_68),
        /// matching 1-to-1 with the generated portraits char_pass_01 .. char_pass_68.
        /// Combined with the original 12 generic passengers = 80 unique generic passengers!
        /// </summary>
        public static List<GenericCustomerSpec> GetExpandedGenericCustomers()
        {
            GenericCustomerSpec Make(int num, string name, string role, PatienceType patience, float r, float g, float b)
            {
                return new GenericCustomerSpec
                {
                    id = $"gen_pass_{num:00}",
                    displayName = name,
                    roleSubtitle = role,
                    defaultPatienceType = patience,
                    accentColor = new Color(r, g, b),
                    artKey = $"char_pass_{num:00}"
                };
            }

            return new List<GenericCustomerSpec>
            {
                Make(1,  "Полина",           "Реставратор картин",              PatienceType.Relaxed,  0.76f, 0.56f, 0.42f),
                Make(2,  "Олег",             "Ночной диспетчер",                PatienceType.Rushed,   0.38f, 0.54f, 0.72f),
                Make(3,  "Аглая",            "Флорист с букетом",               PatienceType.Relaxed,  0.46f, 0.72f, 0.54f),
                Make(4,  "Максим",           "Инженер мостов",                  PatienceType.Standard, 0.48f, 0.58f, 0.68f),
                Make(5,  "Екатерина",        "Путешественник-блогер",           PatienceType.Standard, 0.84f, 0.58f, 0.36f),
                Make(6,  "Владимир",         "Дирижёр камерного оркестра",      PatienceType.Relaxed,  0.60f, 0.46f, 0.68f),
                Make(7,  "Надежда",          "Переводчица с французского",      PatienceType.Relaxed,  0.74f, 0.46f, 0.54f),
                Make(8,  "Сергей",           "Мастер по ремонту часов",         PatienceType.Relaxed,  0.78f, 0.62f, 0.36f),
                Make(9,  "Варвара",          "Иллюстратор детских книг",        PatienceType.Relaxed,  0.86f, 0.64f, 0.44f),
                Make(10, "Николай",          "Геолог из экспедиции",            PatienceType.Standard, 0.56f, 0.64f, 0.44f),
                Make(11, "Галина Сергеевна", "Учительница литературы",          PatienceType.Relaxed,  0.68f, 0.52f, 0.64f),
                Make(12, "Роман",            "Звукорежиссёр кино",              PatienceType.Standard, 0.44f, 0.52f, 0.70f),
                Make(13, "Юлия",             "Кондитер-шоколатье",              PatienceType.Standard, 0.76f, 0.48f, 0.34f),
                Make(14, "Евгений",          "Архивариус железной дороги",      PatienceType.Relaxed,  0.64f, 0.54f, 0.44f),
                Make(15, "Инна",             "Стеклодув-художник",              PatienceType.Standard, 0.42f, 0.70f, 0.74f),
                Make(16, "Павел",            "Фельдшер скорой помощи",          PatienceType.Rushed,   0.36f, 0.64f, 0.68f),
                Make(17, "Людмила",          "Коллекционер винтажных открыток", PatienceType.Relaxed,  0.78f, 0.56f, 0.60f),
                Make(18, "Антон",            "Велокурьер ночного города",       PatienceType.Rushed,   0.88f, 0.56f, 0.28f),
                Make(19, "Милана",           "Виолончелистка",                  PatienceType.Relaxed,  0.66f, 0.42f, 0.52f),
                Make(20, "Геннадий",         "Капитан буксира",                 PatienceType.Standard, 0.34f, 0.50f, 0.70f),
                Make(21, "Алиса",            "Графический дизайнер",            PatienceType.Standard, 0.68f, 0.52f, 0.82f),
                Make(22, "Станислав",        "Театральный критик",              PatienceType.Relaxed,  0.58f, 0.42f, 0.48f),
                Make(23, "Зоя Ивановна",     "Вышивальщица гобеленов",          PatienceType.Relaxed,  0.78f, 0.50f, 0.46f),
                Make(24, "Вадим",            "Оператор маяка",                  PatienceType.Relaxed,  0.40f, 0.60f, 0.72f),
                Make(25, "Кристина",         "Балерина после репетиции",        PatienceType.Standard, 0.84f, 0.64f, 0.68f),
                Make(26, "Богдан",           "Плотник-краснодеревщик",          PatienceType.Standard, 0.74f, 0.52f, 0.34f),
                Make(27, "Татьяна",          "Ветеринар ночной клиники",        PatienceType.Rushed,   0.44f, 0.68f, 0.58f),
                Make(28, "Леонид",           "Историк архитектуры",             PatienceType.Relaxed,  0.62f, 0.56f, 0.48f),
                Make(29, "Ольга",            "Журналистка газеты",              PatienceType.Rushed,   0.78f, 0.44f, 0.42f),
                Make(30, "Артём",            "Инди-разработчик игр",            PatienceType.Standard, 0.48f, 0.62f, 0.84f),
                Make(31, "Елена",            "Керамист из мастерской",          PatienceType.Relaxed,  0.80f, 0.58f, 0.42f),
                Make(32, "Юрий",             "Пилот грузового рейса",           PatienceType.Rushed,   0.38f, 0.54f, 0.76f),
                Make(33, "Диана",            "Парфюмер-технолог",               PatienceType.Relaxed,  0.72f, 0.50f, 0.74f),
                Make(34, "Михаил",           "Картограф-топограф",              PatienceType.Standard, 0.54f, 0.64f, 0.48f),
                Make(35, "Снежана",          "Инструктор по фигурному катанию", PatienceType.Standard, 0.48f, 0.74f, 0.82f),
                Make(36, "Константин",       "Дипломатический курьер",          PatienceType.Rushed,   0.46f, 0.50f, 0.66f),
                Make(37, "Раиса",            "Хозяйка антикварной лавки",       PatienceType.Relaxed,  0.72f, 0.46f, 0.42f),
                Make(38, "Глеб",             "Сварщик-монтажник",               PatienceType.Standard, 0.82f, 0.56f, 0.30f),
                Make(39, "Яна",              "Студентка-филолог",               PatienceType.Relaxed,  0.64f, 0.54f, 0.76f),
                Make(40, "Семён",            "Настройщик роялей",               PatienceType.Relaxed,  0.58f, 0.54f, 0.62f),
                Make(41, "Вероника",         "Фотожурналист в дороге",          PatienceType.Rushed,   0.78f, 0.52f, 0.38f),
                Make(42, "Иван",             "Егерь заповедника",               PatienceType.Relaxed,  0.42f, 0.62f, 0.42f),
                Make(43, "Наталья",          "Экскурсовод по старому городу",   PatienceType.Relaxed,  0.76f, 0.60f, 0.40f),
                Make(44, "Филипп",           "Бариста-путешественник",          PatienceType.Standard, 0.72f, 0.50f, 0.34f),
                Make(45, "Анна",             "Скрипичный мастер",               PatienceType.Relaxed,  0.74f, 0.52f, 0.44f),
                Make(46, "Валерий",          "Инженер-связист",                 PatienceType.Rushed,   0.40f, 0.58f, 0.72f),
                Make(47, "Лидия",            "Дизайнер шляпок",                 PatienceType.Relaxed,  0.78f, 0.48f, 0.62f),
                Make(48, "Егор",             "Сноубордист на пересадке",        PatienceType.Standard, 0.38f, 0.68f, 0.78f),
                Make(49, "Маргарита",        "Ювелир-гравёр",                   PatienceType.Relaxed,  0.82f, 0.68f, 0.38f),
                Make(50, "Александр",        "Судовой механик",                 PatienceType.Standard, 0.42f, 0.54f, 0.68f),
                Make(51, "Ульяна",           "Аспирантка-биолог",               PatienceType.Standard, 0.46f, 0.70f, 0.56f),
                Make(52, "Георгий",          "Коллекционер пластинок",          PatienceType.Relaxed,  0.70f, 0.54f, 0.40f),
                Make(53, "Лариса",           "Модельер зимних пальто",          PatienceType.Standard, 0.76f, 0.44f, 0.56f),
                Make(54, "Виталий",          "Водитель-дальнобойщик",           PatienceType.Rushed,   0.78f, 0.56f, 0.36f),
                Make(55, "Карина",           "Актриса дубляжа",                 PatienceType.Standard, 0.80f, 0.52f, 0.64f),
                Make(56, "Степан",           "Кузнец художественной ковки",     PatienceType.Standard, 0.76f, 0.46f, 0.32f),
                Make(57, "Зинаида",          "Агроном-селекционер",             PatienceType.Relaxed,  0.54f, 0.68f, 0.42f),
                Make(58, "Никита",           "Астрофотограф",                   PatienceType.Relaxed,  0.38f, 0.52f, 0.78f),
                Make(59, "Жанна",            "Режиссёр документального кино",   PatienceType.Standard, 0.68f, 0.46f, 0.52f),
                Make(60, "Эдуард",           "Сомелье чая и специй",            PatienceType.Relaxed,  0.76f, 0.58f, 0.36f),
                Make(61, "Майя",             "Аниматор кукольного театра",      PatienceType.Relaxed,  0.86f, 0.60f, 0.46f),
                Make(62, "Тарас",            "Полярный радист",                 PatienceType.Standard, 0.42f, 0.62f, 0.74f),
                Make(63, "Елизавета",        "Редактор книжного издательства",  PatienceType.Relaxed,  0.64f, 0.48f, 0.68f),
                Make(64, "Захар",            "Стеклоочиститель высоток",        PatienceType.Rushed,   0.46f, 0.68f, 0.76f),
                Make(65, "Ирина",            "Преподаватель фортепиано",        PatienceType.Relaxed,  0.70f, 0.54f, 0.66f),
                Make(66, "Давид",            "Скульптор по камню",              PatienceType.Relaxed,  0.64f, 0.60f, 0.54f),
                Make(67, "Алёна",            "Декоратор витрин",                PatienceType.Standard, 0.84f, 0.62f, 0.48f),
                Make(68, "Всеволод",         "Поэт-романтик",                   PatienceType.Relaxed,  0.56f, 0.50f, 0.74f)
            };
        }
    }
}
