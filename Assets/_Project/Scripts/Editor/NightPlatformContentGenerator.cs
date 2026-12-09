using System.Collections.Generic;
using System.IO;
using NightPlatform.Atmosphere;
using NightPlatform.Core;
using NightPlatform.Data;
using NightPlatform.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPlatform.Editor
{
    public static class NightPlatformContentGenerator
    {
        private const string ProjectRoot = "Assets/_Project";
        private const string DataRoot = ProjectRoot + "/Data";
        private const string IngredientsDir = DataRoot + "/Ingredients";
        private const string RecipesDir = DataRoot + "/Recipes";
        private const string CustomersDir = DataRoot + "/Customers";
        private const string UpgradesDir = DataRoot + "/Upgrades";
        private const string NightsDir = DataRoot + "/Nights";
        private const string ScenesDir = ProjectRoot + "/Scenes";
        private const string GeneratedArtDir = ProjectRoot + "/Art/Generated";
        private const string UiArtDir = ProjectRoot + "/Art/UI";
        private const string WhiteSpritePath = UiArtDir + "/ui_white.png";

        // Cozy Night Platform Palette
        private static readonly Color ColNightBg = new Color(0.06f, 0.09f, 0.16f, 1f);
        private static readonly Color ColPanelDark = new Color(0.11f, 0.10f, 0.12f, 0.94f);
        private static readonly Color ColWoodDark = new Color(0.19f, 0.13f, 0.10f, 0.96f);
        private static readonly Color ColWoodMid = new Color(0.27f, 0.18f, 0.13f, 0.96f);
        private static readonly Color ColAmber = new Color(0.84f, 0.56f, 0.22f, 1f);
        private static readonly Color ColAmberSoft = new Color(0.95f, 0.80f, 0.48f, 1f);
        private static readonly Color ColCream = new Color(0.97f, 0.93f, 0.85f, 1f);
        private static readonly Color ColMuted = new Color(0.76f, 0.71f, 0.64f, 1f);
        private static readonly Color ColTeal = new Color(0.24f, 0.44f, 0.52f, 1f);
        private static readonly Color ColDangerSoft = new Color(0.56f, 0.24f, 0.22f, 1f);
        private static readonly Color ColSuccessSoft = new Color(0.28f, 0.52f, 0.32f, 1f);

        private static Font _uiFont;
        private static Sprite _whiteSprite;

        [MenuItem("NightPlatform/Generate All Content & Scenes")]
        public static void BuildAllFromMenu()
        {
            BuildAllInternal();
            Debug.Log("[NightPlatform] All Russian content assets, MainMenu.unity, and Cafe.unity generated successfully!");
        }

        public static void BuildAllFromBatchMode()
        {
            BuildAllInternal();
            Debug.Log("[NightPlatform] BatchMode generation finished successfully.");
        }

        private static void BuildAllInternal()
        {
            EnsureFolders();
            _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _whiteSprite = EnsureWhiteSprite();
            var artSprites = ImportAndLoadGeneratedArt();

            var ingredients = GenerateIngredients();
            var recipes = GenerateRecipes(ingredients);
            var (storyCustomers, genericCustomers) = GenerateCustomers(recipes, artSprites);
            var upgrades = GenerateUpgrades();
            var nights = GenerateNights(storyCustomers);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string mainMenuPath = ScenesDir + "/MainMenu.unity";
            string cafeScenePath = ScenesDir + "/Cafe.unity";

            BuildMainMenuScene(mainMenuPath, artSprites);
            BuildCafeScene(
                cafeScenePath,
                artSprites,
                new List<IngredientSO>(ingredients.Values),
                recipes,
                storyCustomers,
                genericCustomers,
                upgrades,
                nights);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(mainMenuPath, true),
                new EditorBuildSettingsScene(cafeScenePath, true)
            };

            NightPlatformBuildTools.ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void EnsureFolders()
        {
            string[] dirs =
            {
                ProjectRoot,
                ProjectRoot + "/Art",
                UiArtDir,
                DataRoot,
                IngredientsDir,
                RecipesDir,
                CustomersDir,
                UpgradesDir,
                NightsDir,
                ScenesDir
            };

            for (int i = 0; i < dirs.Length; i++)
            {
                if (!Directory.Exists(dirs[i]))
                    Directory.CreateDirectory(dirs[i]);
            }
            AssetDatabase.Refresh();
        }

        private static Sprite EnsureWhiteSprite()
        {
            if (!File.Exists(WhiteSpritePath))
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var pixels = new Color[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(WhiteSpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(WhiteSpritePath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureSpriteImporter(WhiteSpritePath);
            return AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
        }

        private static Dictionary<string, Sprite> ImportAndLoadGeneratedArt()
        {
            var dict = new Dictionary<string, Sprite>();
            if (!Directory.Exists(GeneratedArtDir))
                return dict;

            string[] files = Directory.GetFiles(GeneratedArtDir, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                ConfigureSpriteImporter(assetPath);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                {
                    string key = Path.GetFileNameWithoutExtension(assetPath);
                    dict[key] = sprite;
                }
            }
            return dict;
        }

        private static void ConfigureSpriteImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                dirty = true;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                dirty = true;
            }
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                dirty = true;
            }
            if (importer.filterMode != FilterMode.Bilinear)
            {
                importer.filterMode = FilterMode.Bilinear;
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
        }

        private static T CreateOrLoadAsset<T>(string assetPath) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
                return existing;

            T instance = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(instance, assetPath);
            return instance;
        }

        #region Ingredients

        private static Dictionary<string, IngredientSO> GenerateIngredients()
        {
            var map = new Dictionary<string, IngredientSO>();
            AudioClip defaultPour = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_pour.wav");

            void Add(string id, string name, IngredientCategory cat, FlavorProfile flavor, Color col, int cost, bool starter)
            {
                string path = $"{IngredientsDir}/Ing_{id}.asset";
                var asset = CreateOrLoadAsset<IngredientSO>(path);
                asset.id = id;
                asset.displayName = name;
                asset.category = cat;
                asset.flavorVector = flavor;
                asset.layerColor = col;
                asset.unlockCost = cost;
                asset.isUnlockedByDefault = starter;
                if (defaultPour != null) asset.pourSfx = defaultPour;
                EditorUtility.SetDirty(asset);
                map[id] = asset;
            }

            // 5 Bases (3 starters: Espresso, Black Tea, Cocoa)
            Add("base_espresso", "Эспрессо", IngredientCategory.Base, new FlavorProfile(3, 4, 0, 0, 1), new Color(0.24f, 0.14f, 0.08f), 0, true);
            Add("base_filter", "Фильтр-кофе", IngredientCategory.Base, new FlavorProfile(3, 3, 0, 0, 2), new Color(0.32f, 0.20f, 0.12f), 140, false);
            Add("base_black_tea", "Чёрный чай", IngredientCategory.Base, new FlavorProfile(3, 2, 0, 0, 2), new Color(0.46f, 0.22f, 0.10f), 0, true);
            Add("base_green_tea", "Зелёный чай", IngredientCategory.Base, new FlavorProfile(2, 2, 0, 0, 3), new Color(0.48f, 0.62f, 0.34f), 130, false);
            Add("base_cocoa", "Какао", IngredientCategory.Base, new FlavorProfile(3, 0, 3, 0, 3), new Color(0.38f, 0.22f, 0.15f), 0, true);

            // 5 Liquids (3 starters: Hot Water, Milk, Milk Foam)
            Add("liq_water", "Горячая вода", IngredientCategory.Liquid, new FlavorProfile(1, 0, 0, 0, 1), new Color(0.68f, 0.78f, 0.86f), 0, true);
            Add("liq_milk", "Молоко", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 2), new Color(0.95f, 0.92f, 0.86f), 0, true);
            Add("liq_foam", "Молочная пена", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 3), new Color(0.99f, 0.97f, 0.93f), 0, true);
            Add("liq_oat_milk", "Овсяное молоко", IngredientCategory.Liquid, new FlavorProfile(1, 0, 1, 0, 3), new Color(0.89f, 0.83f, 0.72f), 160, false);
            Add("liq_cream", "Сливки", IngredientCategory.Liquid, new FlavorProfile(1, 0, 2, 0, 3), new Color(0.98f, 0.93f, 0.80f), 180, false);

            // 8 Add-ins (3 starters: Cinnamon, Vanilla, Honey)
            Add("addin_cinnamon", "Корица", IngredientCategory.AddIn, new FlavorProfile(1, 0, 0, 2, 0), new Color(0.66f, 0.34f, 0.16f), 0, true);
            Add("addin_vanilla", "Ваниль", IngredientCategory.AddIn, new FlavorProfile(0, 0, 2, 0, 1), new Color(0.95f, 0.86f, 0.58f), 0, true);
            Add("addin_honey", "Мёд", IngredientCategory.AddIn, new FlavorProfile(1, 0, 2, 0, 1), new Color(0.92f, 0.66f, 0.16f), 0, true);
            Add("addin_caramel", "Карамель", IngredientCategory.AddIn, new FlavorProfile(0, 0, 3, 0, 1), new Color(0.76f, 0.44f, 0.14f), 150, false);
            Add("addin_cardamom", "Кардамон", IngredientCategory.AddIn, new FlavorProfile(1, 0, 0, 3, 0), new Color(0.48f, 0.56f, 0.36f), 160, false);
            Add("addin_ginger", "Имбирь", IngredientCategory.AddIn, new FlavorProfile(2, 0, 0, 3, 0), new Color(0.84f, 0.68f, 0.34f), 170, false);
            Add("addin_mint", "Мята", IngredientCategory.AddIn, new FlavorProfile(0, 0, 0, 1, 2), new Color(0.32f, 0.72f, 0.48f), 140, false);
            Add("addin_citrus", "Апельсиновая цедра", IngredientCategory.AddIn, new FlavorProfile(0, 0, 1, 2, 0), new Color(0.94f, 0.54f, 0.16f), 160, false);

            // 3 Pastries (unlocked by equip_pastry_case)
            Add("pastry_croissant", "Круассан", IngredientCategory.Pastry, new FlavorProfile(1, 0, 1, 0, 2), new Color(0.86f, 0.64f, 0.32f), 0, false);
            Add("pastry_cinnamon_bun", "Булочка с корицей", IngredientCategory.Pastry, new FlavorProfile(1, 0, 2, 2, 1), new Color(0.74f, 0.46f, 0.24f), 0, false);
            Add("pastry_lemon_cake", "Лимонный кекс", IngredientCategory.Pastry, new FlavorProfile(0, 0, 2, 1, 1), new Color(0.94f, 0.84f, 0.38f), 0, false);

            return map;
        }

        #endregion

        #region Recipes (26 unique Russian recipes)

        private static List<RecipeSO> GenerateRecipes(Dictionary<string, IngredientSO> ing)
        {
            var list = new List<RecipeSO>();

            void Add(string id, string name, string desc, string baseId, string liqId, bool ice, int price, params string[] addIns)
            {
                string path = $"{RecipesDir}/Rec_{id}.asset";
                var r = CreateOrLoadAsset<RecipeSO>(path);
                r.id = id;
                r.displayName = name;
                r.description = desc;
                r.requiredBase = ing[baseId];
                r.requiredLiquid = string.IsNullOrEmpty(liqId) ? null : ing[liqId];
                r.requiresIce = ice;
                r.basePrice = price;
                r.requiredAddIns = new List<IngredientSO>();
                for (int i = 0; i < addIns.Length; i++)
                    r.requiredAddIns.Add(ing[addIns[i]]);
                EditorUtility.SetDirty(r);
                list.Add(r);
            }

            // Espresso & Milk classics
            Add("rec_espresso", "Эспрессо", "Крепкий шот без лишних слов — выбор машинистов перед ночным рейсом.", "base_espresso", null, false, 100);
            Add("rec_americano", "Американо", "Классический эспрессо с горячей водой для спокойной дороги.", "base_espresso", "liq_water", false, 115);
            Add("rec_latte", "Латте", "Нежный кофе с тёплым молоком.", "base_espresso", "liq_milk", false, 140);
            Add("rec_cappuccino", "Капучино", "Эспрессо под густой шапкой взбитой молочной пены.", "base_espresso", "liq_foam", false, 145);
            Add("rec_vanilla_latte", "Ванильный латте", "Мягкий латте с тёплым ароматом ванили.", "base_espresso", "liq_milk", false, 165, "addin_vanilla");
            Add("rec_cinnamon_cappuccino", "Капучино с корицей", "Воздушный капучино, присыпанный душистой корицей.", "base_espresso", "liq_foam", false, 165, "addin_cinnamon");
            Add("rec_caramel_latte", "Карамельный латте", "Сладкий латте с тягучей карамелью.", "base_espresso", "liq_milk", false, 175, "addin_caramel");
            Add("rec_oat_latte", "Овсяный латте", "Бархатный латте на нежном овсяном молоке.", "base_espresso", "liq_oat_milk", false, 170);
            Add("rec_honey_oat_latte", "Медовый овсяный латте", "Уютное сочетание овсяного молока и цветочного мёда.", "base_espresso", "liq_oat_milk", false, 190, "addin_honey");

            // Raf signatures
            Add("rec_cinnamon_raf", "Раф с корицей", "Сливочный эспрессо с согревающей корицей.", "base_espresso", "liq_cream", false, 200, "addin_cinnamon");
            Add("rec_vanilla_raf", "Классический ванильный раф", "Густой сливочный кофе с ванилью.", "base_espresso", "liq_cream", false, 195, "addin_vanilla");
            Add("rec_station_spiced_raf", "Пряный станционный раф", "Фирменный рецепт ночного перрона: сливки, корица и кардамон.", "base_espresso", "liq_cream", false, 235, "addin_cinnamon", "addin_cardamom");
            Add("rec_citrus_raf", "Апельсиновый раф", "Яркий сливочный раф с апельсиновой цедрой и ванилью.", "base_espresso", "liq_cream", false, 230, "addin_citrus", "addin_vanilla");

            // Iced coffee drinks
            Add("rec_iced_latte", "Айс-латте", "Освежающий холодный латте со льдом.", "base_espresso", "liq_milk", true, 160);
            Add("rec_iced_caramel_latte", "Айс-карамель латте", "Холодный латте со льдом и сладкой карамелью.", "base_espresso", "liq_milk", true, 190, "addin_caramel");
            Add("rec_iced_raf", "Айс-раф", "Холодный сливочный раф с ванилью и льдом.", "base_espresso", "liq_cream", true, 210, "addin_vanilla");

            // Filter coffee
            Add("rec_black_filter", "Чёрный фильтр-кофе", "Чистый, ровный вкус для долгой работы в зале ожидания.", "base_filter", null, false, 125);
            Add("rec_cardamom_filter", "Фильтр с кардамоном", "Ароматный фильтр-кофе с восточной пряностью кардамона.", "base_filter", null, false, 155, "addin_cardamom");

            // Cocoa
            Add("rec_classic_cocoa", "Тёплое какао", "Домашнее молочное какао, согревающее с первого глотка.", "base_cocoa", "liq_milk", false, 140);
            Add("rec_spiced_cocoa", "Пряное какао", "Шоколадное какао с корицей и ванилью.", "base_cocoa", "liq_milk", false, 180, "addin_cinnamon", "addin_vanilla");
            Add("rec_creamy_cocoa", "Сливочное карамельное какао", "Десертное какао на сливках с карамелью.", "base_cocoa", "liq_cream", false, 195, "addin_caramel");

            // Teas
            Add("rec_black_tea", "Станционный чёрный чай", "Крепкий горячий чай, как в вагоне-ресторане.", "base_black_tea", "liq_water", false, 95);
            Add("rec_ginger_honey_tea", "Имбирно-медовый чай", "Надёжное спасение от промозглого дождя на перроне.", "base_black_tea", "liq_water", false, 165, "addin_ginger", "addin_honey");
            Add("rec_citrus_spiced_tea", "Зимний цитрусовый чай", "Чёрный чай с апельсиновой цедрой и корицей.", "base_black_tea", "liq_water", false, 170, "addin_citrus", "addin_cinnamon");
            Add("rec_mint_green_tea", "Мятный зелёный чай", "Лёгкий и спокойный зелёный чай со свежей мятой.", "base_green_tea", "liq_water", false, 140, "addin_mint");
            Add("rec_iced_citrus_tea", "Холодный цитрусовый чай", "Освежающий зелёный чай со льдом, цедрой и мятой.", "base_green_tea", "liq_water", true, 185, "addin_citrus", "addin_mint");

            return list;
        }

        #endregion

        #region Customers (6 Story + 6 Generic)

        private static (List<CustomerSO> story, List<CustomerSO> generic) GenerateCustomers(
            List<RecipeSO> recipes,
            Dictionary<string, Sprite> artSprites)
        {
            var recMap = new Dictionary<string, RecipeSO>();
            for (int i = 0; i < recipes.Count; i++) recMap[recipes[i].id] = recipes[i];

            var story = new List<CustomerSO>();
            var generic = new List<CustomerSO>();

            CustomerSO BuildCustomer(
                string id,
                string name,
                string role,
                bool isStory,
                PatienceType defaultPatience,
                Color accent,
                string artKey,
                List<CustomerDialogueStage> stages)
            {
                string path = $"{CustomersDir}/Cust_{id}.asset";
                var c = CreateOrLoadAsset<CustomerSO>(path);
                c.id = id;
                c.displayName = name;
                c.roleSubtitle = role;
                c.isStoryCharacter = isStory;
                c.defaultPatienceType = defaultPatience;
                c.accentColor = accent;
                c.portraits = new List<MoodPortrait>();

                if (!string.IsNullOrEmpty(artKey) && artSprites.TryGetValue(artKey, out Sprite sp) && sp != null)
                {
                    c.portraits.Add(new MoodPortrait { mood = CustomerMood.Neutral, portrait = sp });
                    c.portraits.Add(new MoodPortrait { mood = CustomerMood.Happy, portrait = sp });
                    c.portraits.Add(new MoodPortrait { mood = CustomerMood.Tired, portrait = sp });
                    c.portraits.Add(new MoodPortrait { mood = CustomerMood.Thoughtful, portrait = sp });
                }

                c.dialogueStages = stages ?? new List<CustomerDialogueStage>();
                EditorUtility.SetDirty(c);
                return c;
            }

            // 1. Матвей (машинист ночного экспресса)
            var matveyStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Rushed,
                    introLines = new[]
                    {
                        "Вечер добрый! Вы тут новенький? Хорошо, что кофейня снова светится в ночи.",
                        "У меня экспресс через десять минут, надо быстро взбодриться."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_espresso"], "Один чистый эспрессо, пожалуйста — без молока, покрепче."),
                    idealReactionLine = "Вот это по-настоящему крепко! Как раз до конечной хватит. Спасибо!",
                    goodReactionLine = "Неплохо, бодрит. Увидимся на следующей смене!",
                    mismatchReactionLine = "Хм, мягковато для кабины локомотива, но согреет. Бегу на состав!",
                    timeoutLeaveLine = "Свисток дают — пора в кабину! В следующий раз зайду пораньше."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Rushed,
                    introLines = new[]
                    {
                        "Тридцать лет вожу ночной экспресс по этой ветке.",
                        "В тумане фонари вашей стойки видны ещё со стрелки — сразу на душе теплее."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_americano"], "Сделайте мне американо — сегодня долгий перегон."),
                    idealReactionLine = "Точно в цель! Пахнет дорогой и домом одновременно.",
                    goodReactionLine = "Хороший кофе, выручили перед рейсом.",
                    mismatchReactionLine = "Не совсем американо, но горячо — и на том спасибо!",
                    timeoutLeaveLine = "Диспетчер вызывает, не успеваю дождаться! До встречи."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Rushed,
                    introLines = new[]
                    {
                        "Знаете, руководство уже подписало приказ — в конце месяца ухожу на пенсию.",
                        "Передаю локомотив молодому сменщику, а сам всё не могу привыкнуть к тишине."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 3, maxEnergy = 5, minSweetness = 0, maxSweetness = 1, minSpice = 0, maxSpice = 5, minSmoothness = 0, maxSmoothness = 5 },
                        "Сварите что-нибудь горячее, бодрое и не сладкое — по старой привычке.",
                        "Тепло ≥ 3 · Бодрость ≥ 3 · Сладость ≤ 1",
                        160),
                    idealReactionLine = "Именно такой вкус я и буду вспоминать вечерами. Благодарю от души!",
                    goodReactionLine = "Хорошо получилось, крепко и тепло.",
                    mismatchReactionLine = "Сладковато для меня, но за компанию спасибо.",
                    timeoutLeaveLine = "Время отправления! Простите, бегу!"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Standard,
                    introLines = new[]
                    {
                        "Мой последний ночной рейс сдан! Представляете — сегодня я никуда не спешу.",
                        "Пришёл просто посидеть у окна и послушать, как уходят поезда."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_cinnamon_cappuccino"], "Налейте мне капучино с корицей — отмечу новую главу жизни."),
                    idealReactionLine = "Какая нежная пенка! Знаете, теперь я буду вашим самым спокойным завсегдатаем.",
                    goodReactionLine = "Очень уютно. Спасибо, что разделяете со мной этот вечер.",
                    mismatchReactionLine = "Забавный эксперимент для праздника, но главное — тепло здесь.",
                    timeoutLeaveLine = "Пожалуй, пойду встречу рассвет на перроне. До завтра!"
                }
            };
            story.Add(BuildCustomer("cust_matvey", "Матвей", "Машинист ночного экспресса", true, PatienceType.Rushed, new Color(0.90f, 0.64f, 0.32f), "char_matvey", matveyStages));

            // 2. Алина (студентка-архитектор)
            var alinaStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    introLines = new[]
                    {
                        "Привет! У вас тут такой свет, будто можно спокойно чертить до самого утра.",
                        "Пишу диплом про старые вокзалы, а дома не пишется совсем."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_vanilla_latte"], "Можно мне ванильный латте? Хочется сладкого и бодрящего."),
                    idealReactionLine = "Вау, идеальный баланс! Сразу появились силы на чертежи.",
                    goodReactionLine = "Вкусно и мягко, спасибо!",
                    mismatchReactionLine = "Ой, немного непривычно, но кофеин всё равно спасёт.",
                    timeoutLeaveLine = "Пойду поищу розетку в зале ожидания."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    introLines = new[]
                    {
                        "Руководитель сказал, что мой проект «слишком мечтательный»…",
                        "Иногда кажется, что я вообще не справлюсь с защитой."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 2, maxWarmth = 5, minEnergy = 2, maxEnergy = 5, minSweetness = 2, maxSweetness = 5, minSpice = 0, maxSpice = 5, minSmoothness = 2, maxSmoothness = 5 },
                        "Сделайте что-нибудь сладкое, мягкое и бодрое — мне нужна поддержка.",
                        "Бодрость ≥ 2 · Сладость ≥ 2 · Мягкость ≥ 2",
                        170),
                    idealReactionLine = "Ммм… будто тёплое одеяло в кружке! Перерисую фасад ещё раз — и всё получится.",
                    goodReactionLine = "Спасибо, стало гораздо спокойнее.",
                    mismatchReactionLine = "Суровый вкус, прямо как наш декан! Но спасибо.",
                    timeoutLeaveLine = "Вернусь чуть позже с эскизами."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    introLines = new[]
                    {
                        "Представляете, я добавила в проект маленькую ночную кофейню прямо у первого пути!",
                        "Все чертежи готовы, осталась только финальная вычитка."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_cappuccino"], "Капучино, пожалуйста — хочу сохранить ясную голову."),
                    idealReactionLine = "Пенка как облако! Вы вдохновили половину моего диплома, честное слово.",
                    goodReactionLine = "То, что нужно для финального рывка!",
                    mismatchReactionLine = "Не совсем капучино, но я уже на таком адреналине, что всё вкусно!",
                    timeoutLeaveLine = "Пойду распечатаю листы, скоро вернусь."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    introLines = new[]
                    {
                        "Я защитилась на отлично! Комиссия отдельно похвалила «тёплую световую среду у перрона»!",
                        "Это и ваша победа тоже — без ваших ночных смен ничего бы не вышло."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 3, maxSweetness = 5, minSpice = 0, maxSpice = 5, minSmoothness = 3, maxSmoothness = 5 },
                        "Угостите чем-нибудь праздничным — очень сладким, мягким и тёплым!",
                        "Тепло ≥ 3 · Сладость ≥ 3 · Мягкость ≥ 3",
                        195),
                    idealReactionLine = "Потрясающе! Обязательно пришлю вам открытку с моего первого реального объекта!",
                    goodReactionLine = "Как вкусно! Спасибо за эти двенадцать ночей уюта.",
                    mismatchReactionLine = "Пусть и не десерт, зато атмосфера бесценна!",
                    timeoutLeaveLine = "Увидимся ещё на этом перроне!"
                }
            };
            story.Add(BuildCustomer("cust_alina", "Алина", "Студентка-архитектор", true, PatienceType.Relaxed, new Color(0.68f, 0.56f, 0.86f), "char_alina", alinaStages));

            // 3. Илья (уличный музыкант — дарит пластинку на stageIndex 2!)
            var ilyaStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    introLines = new[]
                    {
                        "Салют! За окном дождь стучит прямо в ритме три четверти, вы слышали?",
                        "Жду пересадку после уличного концерта — пальцы совсем замёрзли."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_classic_cocoa"], "Налейте тёплого какао, чтобы согреть руки."),
                    idealReactionLine = "О-о-о, вот это бархат! Прямо захотелось достать гитару и набросать мелодию.",
                    goodReactionLine = "Согревает отлично, спасибо!",
                    mismatchReactionLine = "Своеобразная импровизация, как в авангардном джазе!",
                    timeoutLeaveLine = "Пойду проверю чехол с гитарой."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    introLines = new[]
                    {
                        "Я всё-таки записал ту мелодию — назвал её «Последний вагон на восток».",
                        "На следующей неделе печатаю крошечный тираж на виниле."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 2, maxSweetness = 5, minSpice = 1, maxSpice = 5, minSmoothness = 2, maxSmoothness = 5 },
                        "Смешайте что-нибудь согревающее, сладкое и с лёгкой пряностью.",
                        "Тепло ≥ 3 · Сладость ≥ 2 · Пряность ≥ 1 · Мягкость ≥ 2",
                        175),
                    idealReactionLine = "Чистое вдохновение! В этом вкусе слышен треск тёплой пластинки.",
                    goodReactionLine = "Очень душевно вышло, спасибо!",
                    mismatchReactionLine = "Немного мимо нот, но всё равно приятно погреться.",
                    timeoutLeaveLine = "Заскочу ещё, когда пластинки будут готовы."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    introLines = new[]
                    {
                        "Смотрите, что я привёз из студии! Первый экземпляр моей виниловой пластинки.",
                        "Она родилась здесь, под шум ваших дождей — хочу подарить её вашей кофейне!"
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_spiced_cocoa"], "Отпразднуем пряным какао с корицей и ванилью?"),
                    idealReactionLine = "Волшебно! Пусть эта музыка звучит тут для каждого усталого путника.",
                    goodReactionLine = "Вкусно! Рад, что пластинка нашла свой дом.",
                    mismatchReactionLine = "Не совсем пряное какао, но подарок всё равно ваш — от чистого сердца!",
                    timeoutLeaveLine = "Оставлю пластинку у стойки в следующий раз.",
                    storyRewardId = "reward_vinyl_ilya"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    introLines = new[]
                    {
                        "Слышу знакомые аккорды! Как же круто звучит моя запись в этом зале.",
                        "Меня позвали в тур по северным городам, но перед дорогой я не мог не зайти."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_latte"], "Сделайте мне классический латте — на добрую дорогу."),
                    idealReactionLine = "Идеально! До встречи после гастролей, берегите этот тёплый огонёк.",
                    goodReactionLine = "Мягко и по-домашнему. Спасибо за всё!",
                    mismatchReactionLine = "Ну, в туре всякое бывает — главное, что душевно!",
                    timeoutLeaveLine = "Поезд скоро, прощаюсь до возвращения!"
                }
            };
            story.Add(BuildCustomer("cust_ilya", "Илья", "Уличный музыкант", true, PatienceType.Relaxed, new Color(0.38f, 0.76f, 0.72f), "char_ilya", ilyaStages));

            // 4. Вера Павловна (дежурная по станции — дарит станционного кота на stageIndex 2 / Ночь 5!)
            var veraStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    introLines = new[]
                    {
                        "Доброй ночи! Я Вера Павловна, дежурная по станции. Слежу, чтобы пути были чисты.",
                        "Рада, что кофейня снова работает — ночным пассажирам нужно тёплое место."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_black_tea"], "Налейте мне станционного чёрного чая, покрепче."),
                    idealReactionLine = "Вот это настоящий вокзальный чай! Сразу силы на обход появились.",
                    goodReactionLine = "Хороший чаёк, благодарю!",
                    mismatchReactionLine = "Ой, это не совсем чай, но спасибо за старание.",
                    timeoutLeaveLine = "Пора встречать скорый на третьем пути — зайду позже!"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    introLines = new[]
                    {
                        "Представляете, у багажного отделения прибился рыжий кот — совсем ручной и вежливый.",
                        "Подкармливаю его на посту, а он всё смотрит в сторону ваших тёплых окон."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 1, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 0, maxSpice = 5, minSmoothness = 1, maxSmoothness = 5 },
                        "Хочется чего-нибудь горячего, слегка сладкого и мягкого.",
                        "Тепло ≥ 3 · Сладость ≥ 1 · Мягкость ≥ 1",
                        155),
                    idealReactionLine = "Какая прелесть! Пожалуй, в следующую дождливую ночь принесу вам этого рыжего гостя.",
                    goodReactionLine = "Очень приятно, согрелась!",
                    mismatchReactionLine = "Немного резковато, но в такую погоду всё горячее кстати.",
                    timeoutLeaveLine = "Обход зовёт, бегу на перрон!"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    introLines = new[]
                    {
                        "Смотрите, кого я привела под полой шинели! На улице ливень, а ему так нравится ваш подоконник.",
                        "Рыжик тихий, никому не мешает — а гости от одного его мурчания улыбаются!"
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_latte"], "Сделайте мне тёплый латте, пока Рыжик устраивается у окна."),
                    idealReactionLine = "Замечательно! Смотрите, он уже свернулся калачиком — можете его погладить!",
                    goodReactionLine = "Спасибо! Рыжик точно принесёт вашей кофейне удачу.",
                    mismatchReactionLine = "Ну ничего, зато у вас теперь есть самый уютный помощник!",
                    timeoutLeaveLine = "На посту вызывают, загляну чуть позже!",
                    storyRewardId = "reward_station_cat"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    introLines = new[]
                    {
                        "Зашла проведать Рыжика — гляжу, совсем расцвёл на вашем подоконнике!",
                        "Вокзал за эти две недели будто ожил. Даже жалоб на задержки стало меньше."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 4, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 1, maxSpice = 5, minSmoothness = 1, maxSmoothness = 5 },
                        "Порадуйте меня чем-нибудь очень тёплым и пряным на смену!",
                        "Тепло ≥ 4 · Пряность ≥ 1 · Сладость ≥ 1",
                        185),
                    idealReactionLine = "Вы — настоящее сердце этой станции! Спасибо за тепло и заботу.",
                    goodReactionLine = "Очень вкусно, благодарю от всей смены!",
                    mismatchReactionLine = "Ничего страшного, главное — Рыжик доволен!",
                    timeoutLeaveLine = "Пора на обход, спокойной вам ночи!"
                }
            };
            story.Add(BuildCustomer("cust_vera", "Вера Павловна", "Дежурная по станции", true, PatienceType.Standard, new Color(0.84f, 0.48f, 0.36f), "char_vera", veraStages));

            // 5. Даниил (командировочный программист — от Rushed к Relaxed!)
            var daniilStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Rushed,
                    introLines = new[]
                    {
                        "Так, дедлайн горит, ноутбук садится, поезд через пятнадцать минут…",
                        "Извините, можно максимально быстро?"
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_americano"], "Американо, пожалуйста — нужно дотянуть до созвона."),
                    idealReactionLine = "Супер, прямо спас! Лечу на посадку!",
                    goodReactionLine = "Отлично, спасибо за скорость!",
                    mismatchReactionLine = "Ладно, некогда разбираться — беру как есть, спасибо!",
                    timeoutLeaveLine = "Ой, всё, посадка заканчивается! Извините, бегу!"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Rushed,
                    introLines = new[]
                    {
                        "Снова командировка, снова три чата сразу…",
                        "Хотя знаете — в прошлый раз ваш кофе был единственной спокойной минутой за день."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 2, maxWarmth = 5, minEnergy = 3, maxEnergy = 5, minSweetness = 0, maxSweetness = 3, minSpice = 0, maxSpice = 5, minSmoothness = 1, maxSmoothness = 5 },
                        "Что-нибудь бодрое, но чуть мягче — без перебора со сладостью.",
                        "Бодрость ≥ 3 · Мягкость ≥ 1 · Сладость ≤ 3",
                        165),
                    idealReactionLine = "Вот это баланс! Даже пульс замедлился. Спасибо!",
                    goodReactionLine = "То, что надо перед дорогой.",
                    mismatchReactionLine = "Слишком сладко для рабочего режима, но выручит.",
                    timeoutLeaveLine = "Объявили мой путь, простите — побежал!"
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Standard,
                    introLines = new[]
                    {
                        "Поставил телефон на авиарежим на полчаса. Оказывается, мир не рухнул!",
                        "Сегодня даже никуда не бегу — взял билет с запасом."
                    },
                    scriptedOrder = OrderSpec.FromRecipe(recMap["rec_cinnamon_cappuccino"], "Можно капучино с корицей? Хочу почувствовать вкус, а не просто кофеин."),
                    idealReactionLine = "Невероятно! Я и забыл, что кофе можно пить медленно.",
                    goodReactionLine = "Очень приятно. Кажется, я начинаю понимать этот ритм.",
                    mismatchReactionLine = "Неожиданно, но сегодня я даже не злюсь — просто отдохну.",
                    timeoutLeaveLine = "Ладно, пора на платформу, спасибо за тишину."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    usePatienceOverride = true,
                    stagePatienceOverride = PatienceType.Relaxed,
                    introLines = new[]
                    {
                        "Взял неделю отпуска — впервые за два года. Приехал на вокзал просто так, без ноутбука.",
                        "Вы научили меня самой важной вещи: не пропускать жизнь на бегу."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 1, maxSpice = 5, minSmoothness = 2, maxSmoothness = 5 },
                        "Удивите чем-нибудь уютным, тёплым, мягким и с пряной ноткой — времени у меня полно.",
                        "Тепло ≥ 3 · Пряность ≥ 1 · Мягкость ≥ 2",
                        190),
                    idealReactionLine = "Настоящее удовольствие! Спасибо за этот островок покоя.",
                    goodReactionLine = "Тёплый, спокойный вечер — лучшего отпуска и не придумать.",
                    mismatchReactionLine = "Даже если не по формуле — здесь всё равно хорошо.",
                    timeoutLeaveLine = "До новых встреч!"
                }
            };
            story.Add(BuildCustomer("cust_daniil", "Даниил", "Командировочный программист", true, PatienceType.Rushed, new Color(0.42f, 0.62f, 0.84f), "char_daniil", daniilStages));

            // 6. Пассажир в пальто (загадочный гость в дождливые/снежные ночи)
            var strangerStages = new List<CustomerDialogueStage>
            {
                new CustomerDialogueStage
                {
                    stageIndex = 0,
                    introLines = new[]
                    {
                        "В дождь старый вокзал пахнет железом, озоном и чьими-то забытыми письмами.",
                        "Редко встретишь бариста, который умеет слушать тишину."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 0, maxSweetness = 2, minSpice = 1, maxSpice = 5, minSmoothness = 0, maxSmoothness = 5 },
                        "Согрейте меня пряным напитком — без лишней сладости.",
                        "Тепло ≥ 3 · Пряность ≥ 1 · Сладость ≤ 2",
                        180),
                    idealReactionLine = "Безупречно… точно так варили здесь сорок лет назад, когда открыли это крыло.",
                    goodReactionLine = "Достойно. В вашей кружке есть характер.",
                    mismatchReactionLine = "Слишком сладко для дождливой ночи, но тепло — уже искусство.",
                    timeoutLeaveLine = "До следующей непогоды."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 1,
                    introLines = new[]
                    {
                        "Метель всегда прячет рельсы, и кажется, что станция плывёт посреди океана.",
                        "Знаете, раньше на этом месте стояла маленькая будка смотрителя с самоваром."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 4, maxWarmth = 5, minEnergy = 1, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 2, maxSpice = 5, minSmoothness = 0, maxSmoothness = 5 },
                        "Мне нужно настоящее пламя против метели — очень тёплое и пряное.",
                        "Тепло ≥ 4 · Пряность ≥ 2 · Сладость ≥ 1",
                        205),
                    idealReactionLine = "Изумительно. Будто снова горит та самая латунная лампа у первого пути.",
                    goodReactionLine = "Согревает глубже, чем кажется.",
                    mismatchReactionLine = "Немного мягче, чем нужно в буран, но спасибо за приют.",
                    timeoutLeaveLine = "Снег заметает следы — увидимся снова."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 2,
                    introLines = new[]
                    {
                        "Когда-то мой отец строил свод этого перрона, а мама держала здесь кофейный буфет.",
                        "Он закрылся много лет назад… пока однажды вечером в окнах снова не зажёгся янтарный свет."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 3, maxWarmth = 5, minEnergy = 2, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 2, maxSpice = 5, minSmoothness = 2, maxSmoothness = 5 },
                        "Соберите напиток со сливочной или молочной мягкостью, бодростью и пряностью.",
                        "Тепло ≥ 3 · Бодрость ≥ 2 · Пряность ≥ 2 · Мягкость ≥ 2",
                        220),
                    idealReactionLine = "Вот он… вкус памяти. Вы даже не представляете, что вы вернули этому вокзалу.",
                    goodReactionLine = "Очень близко к тому самому рецепту из детства.",
                    mismatchReactionLine = "Времена меняются, но сам жест заботы остаётся прежним.",
                    timeoutLeaveLine = "До нашей последней встречи этой зимой."
                },
                new CustomerDialogueStage
                {
                    stageIndex = 3,
                    introLines = new[]
                    {
                        "Двенадцатая ночь. Метель стихает, и все истории этого перрона наконец сошлись в одной точке.",
                        "Мой поезд сегодня всё-таки приходит — я уезжаю со спокойным сердцем, зная, что маяк в надёжных руках."
                    },
                    scriptedOrder = OrderSpec.FromMood(
                        new FlavorConstraint { minWarmth = 4, maxWarmth = 5, minEnergy = 0, maxEnergy = 5, minSweetness = 1, maxSweetness = 5, minSpice = 2, maxSpice = 5, minSmoothness = 2, maxSmoothness = 5 },
                        "На прощание — ваш лучший согревающий, пряный и мягкий напиток.",
                        "Тепло ≥ 4 · Пряность ≥ 2 · Мягкость ≥ 2",
                        250),
                    idealReactionLine = "Прощайте, хранитель ночного перрона. Пусть свет за этим окном никогда не гаснет.",
                    goodReactionLine = "Спасибо за каждый тихий час этой зимы. Счастливых смен!",
                    mismatchReactionLine = "Неважно, что в кружке — важно, что двери всегда открыты для путников.",
                    timeoutLeaveLine = "Счастливого пути этой кофейне."
                }
            };
            story.Add(BuildCustomer("cust_stranger", "Пассажир в пальто", "Ночной наблюдатель", true, PatienceType.Relaxed, new Color(0.54f, 0.56f, 0.78f), "char_stranger", strangerStages));

            // 6 Generic Passengers
            generic.Add(BuildCustomer("gen_conductor", "Оксана", "Проводница скорого", false, PatienceType.Rushed, new Color(0.76f, 0.44f, 0.46f), null, null));
            generic.Add(BuildCustomer("gen_student", "Артём", "Студент с рюкзаком", false, PatienceType.Standard, new Color(0.46f, 0.68f, 0.54f), null, null));
            generic.Add(BuildCustomer("gen_photographer", "Лена", "Ночной фотограф", false, PatienceType.Relaxed, new Color(0.72f, 0.60f, 0.44f), null, null));
            generic.Add(BuildCustomer("gen_courier", "Тимур", "Экспресс-курьер", false, PatienceType.Rushed, new Color(0.86f, 0.58f, 0.28f), null, null));
            generic.Add(BuildCustomer("gen_grandma", "Нина Ивановна", "Пассажирка с чемоданом", false, PatienceType.Relaxed, new Color(0.66f, 0.54f, 0.62f), null, null));
            generic.Add(BuildCustomer("gen_traveler", "Сергей", "Командировочный", false, PatienceType.Standard, new Color(0.48f, 0.58f, 0.68f), null, null));

            return (story, generic);
        }

        #endregion

        #region Upgrades (Shop + Story-Only Rewards)

        private static List<UpgradeSO> GenerateUpgrades()
        {
            var list = new List<UpgradeSO>();

            void Add(string id, string name, string desc, UpgradeType type, int cost, string targetId, float tipBonus = 0f, float sweetBonus = 0f, bool storyOnly = false)
            {
                string path = $"{UpgradesDir}/Upg_{id}.asset";
                var u = CreateOrLoadAsset<UpgradeSO>(path);
                u.id = id;
                u.displayName = name;
                u.description = desc;
                u.type = type;
                u.cost = cost;
                u.targetId = targetId;
                u.tipBonusPercent = tipBonus;
                u.brewSweetSpotBonus = sweetBonus;
                u.isStoryOnly = storyOnly;
                EditorUtility.SetDirty(u);
                list.Add(u);
            }

            // Ingredient unlocks (one-time permanent unlock)
            Add("upg_ing_ice", "Лёд и холодные стаканы", "Открывает переключатель льда для айс-латте, айс-рафа и холодного чая.", UpgradeType.Ingredient, 150, "ice");
            Add("upg_ing_filter", "Воронка для фильтр-кофе", "Открывает базу «Фильтр-кофе».", UpgradeType.Ingredient, 140, "base_filter");
            Add("upg_ing_green_tea", "Листовой зелёный чай", "Открывает базу «Зелёный чай».", UpgradeType.Ingredient, 130, "base_green_tea");
            Add("upg_ing_oat_milk", "Овсяное молоко", "Открывает нежное растительное молоко.", UpgradeType.Ingredient, 160, "liq_oat_milk");
            Add("upg_ing_cream", "Сливки для рафа", "Открывает сливки — основу фирменных рафов.", UpgradeType.Ingredient, 180, "liq_cream");
            Add("upg_ing_caramel", "Карамельный сироп", "Открывает добавку «Карамель».", UpgradeType.Ingredient, 150, "addin_caramel");
            Add("upg_ing_cardamom", "Молотый кардамон", "Открывает пряную добавку «Кардамон».", UpgradeType.Ingredient, 160, "addin_cardamom");
            Add("upg_ing_ginger", "Корень имбиря", "Открывает согревающую добавку «Имбирь».", UpgradeType.Ingredient, 170, "addin_ginger");
            Add("upg_ing_mint", "Свежая мята", "Открывает освежающую добавку «Мята».", UpgradeType.Ingredient, 140, "addin_mint");
            Add("upg_ing_citrus", "Апельсиновая цедра", "Открывает ароматную добавку «Апельсиновая цедра».", UpgradeType.Ingredient, 160, "addin_citrus");

            // Equipment
            Add("equip_grinder_mk2", "Кофемолка Mk2", "Расширяет золотую зону пролива эспрессо.", UpgradeType.Equipment, 260, "grinder_mk2", 0f, 0.14f);
            Add("equip_steamer_mk2", "Паровик Mk2", "Делает пенку ровнее и добавляет комфорт в проливе.", UpgradeType.Equipment, 240, "steamer_mk2", 0.04f, 0.08f);
            Add("equip_pastry_case", "Витрина с выпечкой", "Открывает круассан, булочку с корицей и лимонный кекс (+бонус к чеку).", UpgradeType.Equipment, 320, "pastry_case", 0.05f, 0f);
            Add("equip_vinyl_player", "Виниловый проигрыватель", "Появляется на стойке и наполняет зал тёплым звуком.", UpgradeType.Equipment, 280, "vinyl_player", 0.05f, 0f);

            // Purchasable Decor
            Add("decor_fairy_lights", "Тёплая гирлянда", "Мягкие огоньки вдоль панорамного окна.", UpgradeType.Decor, 200, "decor_fairy_lights", 0.05f);
            Add("decor_plants", "Растения на полке", "Живая зелень делает ночную стойку ещё уютнее.", UpgradeType.Decor, 220, "decor_plants", 0.05f);
            Add("decor_neon_sign", "Неоновая вывеска «КОФЕ»", "Тёплое свечение, заметное прямо с перрона.", UpgradeType.Decor, 300, "decor_neon_sign", 0.07f);
            Add("decor_curtains", "Уютные шторы", "Тяжёлые тёплые портьеры по краям окна.", UpgradeType.Decor, 250, "decor_curtains", 0.05f);

            // Purchasable Music
            Add("music_midnight_jazz", "Пластинка «Полночный джаз»", "Дополнительная спокойная пластинка для проигрывателя.", UpgradeType.Music, 190, "music_midnight_jazz", 0.03f);

            // Story-Only Rewards (NEVER sold in shop!)
            Add("reward_station_cat", "Станционный кот Рыжик", "Подарок Веры Павловны в 5-ю ночь. Живёт на подоконнике и мурчит, если погладить.", UpgradeType.Decor, 0, "reward_station_cat", 0.05f, 0f, true);
            Add("reward_vinyl_ilya", "Авторская пластинка Ильи", "Подарок уличного музыканта на 3-й встрече.", UpgradeType.Music, 0, "reward_vinyl_ilya", 0.04f, 0f, true);

            return list;
        }

        #endregion

        #region 12 Curated Nights

        private static List<NightConfigSO> GenerateNights(List<CustomerSO> story)
        {
            var cust = new Dictionary<string, CustomerSO>();
            for (int i = 0; i < story.Count; i++) cust[story[i].id] = story[i];

            var nights = new List<NightConfigSO>();

            void Add(int num, string title, WeatherType weather, NightEventType ev, string forecast, float[] trains, int generics, float secPerHour, params string[] storyIds)
            {
                string path = $"{NightsDir}/Night_{num:00}.asset";
                var n = CreateOrLoadAsset<NightConfigSO>(path);
                n.nightNumber = num;
                n.nightTitle = title;
                n.weather = weather;
                n.eventType = ev;
                n.forecastNote = forecast;
                n.trainArrivalHours = trains;
                n.genericGuestCount = generics;
                n.realSecondsPerGameHour = secPerHour;
                n.scheduledStoryCustomers = new List<CustomerSO>();
                for (int i = 0; i < storyIds.Length; i++)
                    n.scheduledStoryCustomers.Add(cust[storyIds[i]]);
                EditorUtility.SetDirty(n);
                nights.Add(n);
            }

            // 6 Rain/Snowstorm nights (1, 3, 5, 7, 10, 12) >= 4 required!
            // Every one of the 6 story guests appears exactly 4 times across Nights 1..12.
            // Vera reaches stage 2 on Night 5 -> grants Station Cat!
            // Ilya reaches stage 2 on Night 7 -> grants Ilya's Vinyl!
            // Stranger appears only on Rain/Snowstorm nights (3, 7, 10, 12)!
            Add(1, "Первая смена", WeatherType.Rain, NightEventType.None,
                "Мелкий дождь за окном. Спокойное знакомство со стойкой и первыми завсегдатаями.",
                new[] { 22.5f, 24.0f, 25.8f, 27.2f }, 2, 34f, "cust_matvey", "cust_vera");

            Add(2, "Звёздный перегон", WeatherType.Clear, NightEventType.None,
                "Ясное холодное небо. Ждём ночную студентку и спешащего командировочного.",
                new[] { 22.6f, 24.1f, 25.6f, 27.3f }, 3, 35f, "cust_alina", "cust_daniil");

            Add(3, "Ночной ливень", WeatherType.Rain, NightEventType.DelayedExpress,
                "Скорый №14 задерживается — в зале будет больше неспешных гостей.",
                new[] { 22.5f, 23.9f, 25.5f, 27.0f }, 3, 36f, "cust_ilya", "cust_stranger");

            Add(4, "Туман над путями", WeatherType.Fog, NightEventType.None,
                "Густой туман укрыл перрон. Огни кофейни служат ориентиром для поездов.",
                new[] { 22.7f, 24.2f, 25.7f, 27.4f }, 3, 36f, "cust_matvey", "cust_vera");

            Add(5, "Тёплый подоконник", WeatherType.Rain, NightEventType.None,
                "Промозглый дождь. Вера Павловна обещала привести необычного пушистого гостя!",
                new[] { 22.6f, 24.0f, 25.8f, 27.2f }, 3, 36f, "cust_vera", "cust_alina");

            Add(6, "Час пик электричек", WeatherType.Clear, NightEventType.RushHour,
                "Много пересадок и торопливых пассажиров — быстрая подача принесёт щедрые чаевые.",
                new[] { 22.4f, 23.7f, 25.1f, 26.6f, 27.7f }, 4, 36f, "cust_daniil", "cust_ilya");

            Add(7, "Первый снегопад", WeatherType.Snowstorm, NightEventType.QuietSnowfall,
                "За окном кружит снег. Идеальный вечер для тёплой музыки и пряных напитков.",
                new[] { 22.6f, 24.2f, 25.9f, 27.3f }, 3, 36f, "cust_ilya", "cust_stranger");

            Add(8, "Поздний экспресс", WeatherType.Fog, NightEventType.DelayedExpress,
                "Туман задержал составы — у гостей есть время поговорить по душам.",
                new[] { 22.5f, 24.0f, 25.6f, 27.2f }, 4, 36f, "cust_matvey", "cust_daniil");

            Add(9, "Морозная ясность", WeatherType.Clear, NightEventType.RushHour,
                "Оживлённая ночь перед выходными. Алина готовится к защите диплома.",
                new[] { 22.4f, 23.8f, 25.2f, 26.8f }, 4, 36f, "cust_alina", "cust_vera");

            Add(10, "Осенняя оттепель", WeatherType.Rain, NightEventType.DelayedExpress,
                "Дождь стучит по стеклу. Старые воспоминания вокзала оживают за стойкой.",
                new[] { 22.6f, 24.1f, 25.7f, 27.3f }, 4, 36f, "cust_stranger", "cust_ilya");

            Add(11, "Прощальный рейс", WeatherType.Fog, NightEventType.None,
                "Тихая туманная ночь. Матвей и Даниил заходят уже совсем без спешки.",
                new[] { 22.7f, 24.3f, 25.9f, 27.4f }, 3, 36f, "cust_matvey", "cust_daniil");

            Add(12, "Огни двенадцатой ночи", WeatherType.Snowstorm, NightEventType.QuietSnowfall,
                "Финальная ночь истории. Снег за окном и тёплый финал всех судеб перрона.",
                new[] { 22.5f, 24.0f, 25.7f, 27.2f }, 4, 38f, "cust_alina", "cust_stranger");

            return nights;
        }

        #endregion

        #region Scene 1: MainMenu.unity

        private static void BuildMainMenuScene(string scenePath, Dictionary<string, Sprite> artSprites)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            artSprites = ImportAndLoadGeneratedArt();
            _whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);

            // Camera
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = ColNightBg;
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            // EventSystem (New Input System)
            CreateEventSystem();

            // Canvas
            var canvas = CreateResponsiveCanvas("MainMenuCanvas");

            // Full-bleed background
            var bgImg = CreateImage(canvas.transform, "Background", ColNightBg, artSprites.TryGetValue("bg_night_station", out Sprite bgSp) ? bgSp : _whiteSprite);
            StretchFull(bgImg.rectTransform);
            if (bgSp != null)
            {
                bgImg.color = new Color(0.62f, 0.64f, 0.72f, 1f);
                bgImg.preserveAspect = false;
            }

            // Dark cozy vignette overlay
            var dim = CreateImage(canvas.transform, "Vignette", new Color(0.04f, 0.06f, 0.12f, 0.55f), _whiteSprite);
            StretchFull(dim.rectTransform);

            // SafeArea container
            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(canvas.transform, false);
            StretchFull(safeGo.GetComponent<RectTransform>());

            // Center Card
            var card = CreateImage(safeGo.transform, "MenuCard", ColPanelDark, _whiteSprite);
            var cardRt = card.rectTransform;
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(780f, 760f);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(48, 48, 44, 40);
            vlg.spacing = 20f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = CreateText(card.transform, "Title", "НОЧНОЙ ПЕРРОН", 56, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(title.gameObject, 74f);

            var subtitle = CreateText(card.transform, "Subtitle", "Уютная 2D-кофейня у ночного вокзала · 22:00 – 05:00", 24, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetLayoutHeight(subtitle.gameObject, 38f);

            var statusText = CreateText(card.transform, "StatusNote", "Добро пожаловать за стойку!", 22, FontStyle.Italic, ColCream, TextAnchor.MiddleCenter);
            SetLayoutHeight(statusText.gameObject, 36f);

            var (continueBtn, continueLbl) = CreateButton(card.transform, "ContinueButton", "Продолжить", ColAmber, 112f, 28);
            var (newGameBtn, _) = CreateButton(card.transform, "NewGameButton", "Новая игра", ColTeal, 112f, 28);

            // Settings Row: Simplified Brewing Toggle
            var simplifiedToggle = CreateToggle(card.transform, "SimplifiedBrewToggle", "Упрощённая варка (идеальный пролив одним тапом)", 66f);

            // Master Volume Slider
            var volumeRow = new GameObject("VolumeRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            volumeRow.transform.SetParent(card.transform, false);
            SetLayoutHeight(volumeRow, 64f);
            var volHlg = volumeRow.GetComponent<HorizontalLayoutGroup>();
            volHlg.spacing = 18f;
            volHlg.childAlignment = TextAnchor.MiddleLeft;
            volHlg.childControlWidth = true;
            volHlg.childControlHeight = true;
            volHlg.childForceExpandWidth = false;

            var volLbl = CreateText(volumeRow.transform, "Label", "Громкость звука", 23, FontStyle.Normal, ColCream, TextAnchor.MiddleLeft);
            volLbl.gameObject.AddComponent<LayoutElement>().minWidth = 220f;
            var volSlider = CreateSlider(volumeRow.transform, "VolumeSlider");
            volSlider.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var (quitBtn, _) = CreateButton(card.transform, "QuitButton", "Выход", ColDangerSoft, 92f, 25);

            // Wire MainMenuController
            var ctrlGo = new GameObject("MainMenuController", typeof(MainMenuController));
            var ctrl = ctrlGo.GetComponent<MainMenuController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("continueButton").objectReferenceValue = continueBtn;
            so.FindProperty("continueButtonLabel").objectReferenceValue = continueLbl;
            so.FindProperty("newGameButton").objectReferenceValue = newGameBtn;
            so.FindProperty("quitButton").objectReferenceValue = quitBtn;
            so.FindProperty("simplifiedBrewToggle").objectReferenceValue = simplifiedToggle;
            so.FindProperty("masterVolumeSlider").objectReferenceValue = volSlider;
            so.FindProperty("statusNoteText").objectReferenceValue = statusText;
            so.FindProperty("cafeSceneName").stringValue = "Cafe";
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        #endregion

        #region Scene 2: Cafe.unity

        private static void BuildCafeScene(
            string scenePath,
            Dictionary<string, Sprite> artSprites,
            List<IngredientSO> allIngredients,
            List<RecipeSO> allRecipes,
            List<CustomerSO> storyCustomers,
            List<CustomerSO> genericCustomers,
            List<UpgradeSO> allUpgrades,
            List<NightConfigSO> curatedNights)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Reload all ScriptableObject catalogs from AssetDatabase AFTER NewScene(Single)
            // so Unity never serializes unloaded in-memory references as {fileID: 0}.
            allIngredients = LoadAssetsOfType<IngredientSO>(IngredientsDir, (a, b) => string.CompareOrdinal(a.id, b.id));
            allRecipes = LoadAssetsOfType<RecipeSO>(RecipesDir, (a, b) => string.CompareOrdinal(a.id, b.id));
            var reloadedCustomers = LoadAssetsOfType<CustomerSO>(CustomersDir, (a, b) => string.CompareOrdinal(a.id, b.id));
            storyCustomers = reloadedCustomers.FindAll(c => c != null && c.isStoryCharacter);
            genericCustomers = reloadedCustomers.FindAll(c => c != null && !c.isStoryCharacter);
            allUpgrades = LoadAssetsOfType<UpgradeSO>(UpgradesDir, (a, b) => string.CompareOrdinal(a.id, b.id));
            curatedNights = LoadAssetsOfType<NightConfigSO>(NightsDir, (a, b) => a.nightNumber.CompareTo(b.nightNumber));
            artSprites = ImportAndLoadGeneratedArt();
            _whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);

            // 1. Camera
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = ColNightBg;
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            // 2. 2D URP Lighting
            var lightsRoot = new GameObject("Lighting2D");
            var globalLight = CreateLight2D(lightsRoot.transform, "GlobalNightLight", Light2D.LightType.Global, new Color(0.24f, 0.30f, 0.52f), 0.38f, Vector3.zero, 0f);
            var counterLamp = CreateLight2D(lightsRoot.transform, "CounterWarmLamp", Light2D.LightType.Point, new Color(1.0f, 0.74f, 0.38f), 1.15f, new Vector3(0f, -0.5f, 0f), 8.5f);
            var fairyLight = CreateLight2D(lightsRoot.transform, "FairyLights2D", Light2D.LightType.Point, new Color(1.0f, 0.85f, 0.48f), 0.75f, new Vector3(-2.5f, 2.8f, 0f), 6.0f);
            fairyLight.enabled = false;
            var trainHeadlight = CreateLight2D(lightsRoot.transform, "TrainHeadlight2D", Light2D.LightType.Point, new Color(1.0f, 0.94f, 0.76f), 0f, new Vector3(-11f, 2.2f, 0f), 7.0f);

            // 3. Weather Particle Systems
            var fxRoot = new GameObject("WeatherFX");
            var rainPs = CreateWeatherParticles(fxRoot.transform, "RainParticles", true);
            var snowPs = CreateWeatherParticles(fxRoot.transform, "SnowParticles", false);

            // 4. Audio Controller (wired with all 15 procedural WAV assets)
            var audioGo = new GameObject("AudioAtmosphereController", typeof(AudioAtmosphereController));
            var musicSrc = CreateAudioSource(audioGo.transform, "MusicSource", true);
            var ambientSrc = CreateAudioSource(audioGo.transform, "WeatherAmbientSource", true);
            var sfxSrc = CreateAudioSource(audioGo.transform, "SfxSource", false);
            var audioCtrl = audioGo.GetComponent<AudioAtmosphereController>();
            var audioSo = new SerializedObject(audioCtrl);
            audioSo.FindProperty("musicSource").objectReferenceValue = musicSrc;
            audioSo.FindProperty("weatherAmbientSource").objectReferenceValue = ambientSrc;
            audioSo.FindProperty("sfxSource").objectReferenceValue = sfxSrc;
            audioSo.FindProperty("defaultLoFiTrack").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Music/vinyl_default.wav");
            audioSo.FindProperty("ilyaVinylTrack").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Music/vinyl_ilya.wav");
            audioSo.FindProperty("midnightJazzTrack").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Music/vinyl_midnight_jazz.wav");
            audioSo.FindProperty("rainLoopClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Ambient/amb_rain.wav");
            audioSo.FindProperty("snowLoopClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Ambient/amb_snow.wav");
            audioSo.FindProperty("stationAmbientClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Ambient/amb_clear.wav");
            audioSo.FindProperty("trainPassSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/Ambient/amb_train_pass.wav");
            audioSo.FindProperty("pourSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_pour.wav");
            audioSo.FindProperty("brewSteamSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_brew_steam.wav");
            audioSo.FindProperty("serveIdealSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_serve_ideal.wav");
            audioSo.FindProperty("serveStandardSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_serve_good.wav");
            audioSo.FindProperty("serveMismatchSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_serve_mismatch.wav");
            audioSo.FindProperty("catPurrSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_cat_purr.wav");
            audioSo.FindProperty("coinSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_coin.wav");
            audioSo.FindProperty("uiClickSfx").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_ui_click.wav");
            audioSo.ApplyModifiedPropertiesWithoutUndo();

            // 5. EventSystem
            CreateEventSystem();

            // 6. Responsive Canvas (1920x1080 Expand)
            var canvas = CreateResponsiveCanvas("CafeCanvas");

            // 6A. Full-Bleed Atmospheric Backdrop (extends up to 21:9 with zero black bars)
            var backdropRoot = new GameObject("FullBleedBackdrop", typeof(RectTransform));
            backdropRoot.transform.SetParent(canvas.transform, false);
            StretchFull(backdropRoot.GetComponent<RectTransform>());

            Sprite windowSp = artSprites.TryGetValue("bg_night_station", out Sprite wSp) ? wSp : _whiteSprite;
            var windowBg = CreateImage(backdropRoot.transform, "WindowBackground", wSp != null ? Color.white : new Color(0.08f, 0.13f, 0.24f, 1f), windowSp);
            windowBg.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            windowBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            windowBg.rectTransform.offsetMin = Vector2.zero;
            windowBg.rectTransform.offsetMax = Vector2.zero;

            var windowTint = CreateImage(backdropRoot.transform, "WindowTintOverlay", new Color(0.08f, 0.14f, 0.24f, 0.24f), _whiteSprite);
            windowTint.raycastTarget = false;
            windowTint.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            windowTint.rectTransform.anchorMax = new Vector2(1f, 1f);
            windowTint.rectTransform.offsetMin = Vector2.zero;
            windowTint.rectTransform.offsetMax = Vector2.zero;

            var fogOverlay = CreateImage(backdropRoot.transform, "FogOverlay", new Color(0.72f, 0.78f, 0.86f, 0.22f), _whiteSprite);
            fogOverlay.raycastTarget = false;
            fogOverlay.rectTransform.anchorMin = new Vector2(0f, 0.44f);
            fogOverlay.rectTransform.anchorMax = new Vector2(1f, 1f);
            fogOverlay.rectTransform.offsetMin = Vector2.zero;
            fogOverlay.rectTransform.offsetMax = Vector2.zero;
            fogOverlay.gameObject.SetActive(false);

            Sprite counterSp = artSprites.TryGetValue("counter_barista", out Sprite cSp) ? cSp : _whiteSprite;
            var counterBg = CreateImage(backdropRoot.transform, "CounterBackground", cSp != null ? new Color(0.78f, 0.72f, 0.68f, 1f) : ColWoodDark, counterSp);
            counterBg.rectTransform.anchorMin = new Vector2(0f, 0f);
            counterBg.rectTransform.anchorMax = new Vector2(1f, 0.48f);
            counterBg.rectTransform.offsetMin = Vector2.zero;
            counterBg.rectTransform.offsetMax = Vector2.zero;

            // Visible Decor Slots on Window/Shelf
            var decorRoot = new GameObject("DecorSlots", typeof(RectTransform));
            decorRoot.transform.SetParent(backdropRoot.transform, false);
            StretchFull(decorRoot.GetComponent<RectTransform>());

            var fairyVisual = CreateDecorBadge(decorRoot.transform, "FairyLightsVisual", "✦  ✦  ✦  ✦  ✦  ✦  ✦", new Vector2(0.08f, 0.85f), new Vector2(0.92f, 0.90f), new Color(1f, 0.84f, 0.36f, 0.22f), ColAmberSoft);
            var plantsVisual = CreateDecorBadge(decorRoot.transform, "PlantsVisual", "🌿 Растения", new Vector2(0.02f, 0.50f), new Vector2(0.13f, 0.58f), new Color(0.18f, 0.34f, 0.22f, 0.88f), new Color(0.76f, 0.94f, 0.78f));
            var neonVisual = CreateDecorBadge(decorRoot.transform, "NeonSignVisual", "КОФЕ 24/7", new Vector2(0.84f, 0.76f), new Vector2(0.97f, 0.84f), new Color(0.72f, 0.22f, 0.36f, 0.85f), new Color(1f, 0.86f, 0.90f));
            var curtainsVisual = CreateDecorBadge(decorRoot.transform, "CurtainsVisual", "Уютные шторы", new Vector2(0.0f, 0.58f), new Vector2(0.07f, 0.89f), new Color(0.42f, 0.22f, 0.20f, 0.82f), ColCream);
            var vinylVisual = CreateDecorBadge(decorRoot.transform, "VinylPlayerVisual", "♫ Винил", new Vector2(0.85f, 0.50f), new Vector2(0.97f, 0.58f), new Color(0.28f, 0.20f, 0.16f, 0.90f), ColAmberSoft);

            // Interactive Pettable Station Cat (Story Reward)
            var catRoot = new GameObject("StationCatRoot", typeof(RectTransform), typeof(Image), typeof(Button));
            catRoot.transform.SetParent(decorRoot.transform, false);
            var catRt = catRoot.GetComponent<RectTransform>();
            catRt.anchorMin = new Vector2(0.82f, 0.50f);
            catRt.anchorMax = new Vector2(0.96f, 0.70f);
            catRt.offsetMin = Vector2.zero;
            catRt.offsetMax = Vector2.zero;
            var catImg = catRoot.GetComponent<Image>();
            if (artSprites.TryGetValue("cat_windowsill", out Sprite catSp) && catSp != null)
            {
                catImg.sprite = catSp;
                catImg.color = Color.white;
                catImg.preserveAspect = true;
            }
            else
            {
                catImg.sprite = _whiteSprite;
                catImg.color = new Color(0.86f, 0.52f, 0.22f, 0.92f);
                CreateText(catRoot.transform, "CatLabel", "🐱 Рыжик", 22, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            }
            var petCatBtn = catRoot.GetComponent<Button>();

            var catBubble = CreateImage(catRoot.transform, "CatReactionBubble", new Color(0.14f, 0.11f, 0.12f, 0.94f), _whiteSprite);
            catBubble.rectTransform.anchorMin = new Vector2(0.05f, 1.02f);
            catBubble.rectTransform.anchorMax = new Vector2(0.95f, 1.32f);
            catBubble.rectTransform.offsetMin = Vector2.zero;
            catBubble.rectTransform.offsetMax = Vector2.zero;
            var catReactionTxt = CreateText(catBubble.transform, "Text", "Мур-р-р ♥", 22, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            StretchFull(catReactionTxt.rectTransform);
            catBubble.gameObject.SetActive(false);
            catRoot.SetActive(false);

            // NightAtmosphereView wiring
            var atmosGo = new GameObject("NightAtmosphereView", typeof(NightAtmosphereView));
            var atmosView = atmosGo.GetComponent<NightAtmosphereView>();
            var atmosSo = new SerializedObject(atmosView);
            atmosSo.FindProperty("globalNightLight").objectReferenceValue = globalLight;
            atmosSo.FindProperty("counterWarmLamp").objectReferenceValue = counterLamp;
            atmosSo.FindProperty("fairyLightsLight").objectReferenceValue = fairyLight;
            atmosSo.FindProperty("trainHeadlight").objectReferenceValue = trainHeadlight;
            atmosSo.FindProperty("rainParticles").objectReferenceValue = rainPs;
            atmosSo.FindProperty("snowParticles").objectReferenceValue = snowPs;
            atmosSo.FindProperty("fogOverlayVisual").objectReferenceValue = fogOverlay.gameObject;
            atmosSo.FindProperty("windowTintOverlay").objectReferenceValue = windowTint;
            atmosSo.FindProperty("windowBackgroundImage").objectReferenceValue = windowBg;
            atmosSo.FindProperty("counterBackgroundImage").objectReferenceValue = counterBg;
            atmosSo.FindProperty("fairyLightsVisual").objectReferenceValue = fairyVisual;
            atmosSo.FindProperty("plantsVisual").objectReferenceValue = plantsVisual;
            atmosSo.FindProperty("neonSignVisual").objectReferenceValue = neonVisual;
            atmosSo.FindProperty("curtainsVisual").objectReferenceValue = curtainsVisual;
            atmosSo.FindProperty("vinylPlayerVisual").objectReferenceValue = vinylVisual;
            atmosSo.FindProperty("stationCatRoot").objectReferenceValue = catRoot;
            atmosSo.FindProperty("petCatButton").objectReferenceValue = petCatBtn;
            atmosSo.FindProperty("catReactionBubble").objectReferenceValue = catBubble.gameObject;
            atmosSo.FindProperty("catReactionText").objectReferenceValue = catReactionTxt;
            atmosSo.ApplyModifiedPropertiesWithoutUndo();

            // 6B. SafeAreaRoot (all interactive HUD, Counter, Station, and Overlays!)
            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(canvas.transform, false);
            StretchFull(safeGo.GetComponent<RectTransform>());

            HUDView hudView = BuildHudPanel(safeGo.transform);
            CustomerCounterView counterView = BuildCustomerCounterArea(safeGo.transform);
            CraftStationView craftView = BuildCraftStationPanel(safeGo.transform);
            FloatingFeedbackView floatingFeedback = BuildFloatingFeedbackLayer(safeGo.transform);
            FirstNightTutorialOverlay tutorialOverlay = BuildFirstNightTutorialBanner(safeGo.transform);
            ShopOverlayView shopView = BuildShopOverlay(safeGo.transform);
            RecipeBookOverlayView recipeBookView = BuildRecipeBookOverlay(safeGo.transform);
            DawnSummaryView dawnView = BuildDawnSummaryOverlay(safeGo.transform);
            var (pauseRoot, resumeBtn, mainMenuBtn, pauseSimpToggle) = BuildPauseOverlay(safeGo.transform);

            // 7. Wire CafeGameController
            var gameGo = new GameObject("CafeGameController", typeof(CafeGameController));
            var gameCtrl = gameGo.GetComponent<CafeGameController>();
            var gSo = new SerializedObject(gameCtrl);

            AssignObjectList(gSo.FindProperty("allIngredients"), allIngredients);
            AssignObjectList(gSo.FindProperty("allRecipes"), allRecipes);
            AssignObjectList(gSo.FindProperty("storyCustomers"), storyCustomers);
            AssignObjectList(gSo.FindProperty("genericCustomers"), genericCustomers);
            AssignObjectList(gSo.FindProperty("allUpgrades"), allUpgrades);
            AssignObjectList(gSo.FindProperty("curatedNights"), curatedNights);

            gSo.FindProperty("hudView").objectReferenceValue = hudView;
            gSo.FindProperty("customerCounterView").objectReferenceValue = counterView;
            gSo.FindProperty("craftStationView").objectReferenceValue = craftView;
            gSo.FindProperty("shopOverlayView").objectReferenceValue = shopView;
            gSo.FindProperty("recipeBookOverlayView").objectReferenceValue = recipeBookView;
            gSo.FindProperty("dawnSummaryView").objectReferenceValue = dawnView;
            gSo.FindProperty("atmosphereView").objectReferenceValue = atmosView;
            gSo.FindProperty("audioController").objectReferenceValue = audioCtrl;
            gSo.FindProperty("floatingFeedbackView").objectReferenceValue = floatingFeedback;
            gSo.FindProperty("tutorialOverlay").objectReferenceValue = tutorialOverlay;
            gSo.FindProperty("pauseOverlayRoot").objectReferenceValue = pauseRoot;
            gSo.FindProperty("resumeButton").objectReferenceValue = resumeBtn;
            gSo.FindProperty("mainMenuButton").objectReferenceValue = mainMenuBtn;
            gSo.FindProperty("pauseSimplifiedBrewToggle").objectReferenceValue = pauseSimpToggle;
            gSo.FindProperty("mainMenuSceneName").stringValue = "MainMenu";
            gSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static HUDView BuildHudPanel(Transform parent)
        {
            var bar = CreateImage(parent, "TopHUD", new Color(0.08f, 0.08f, 0.11f, 0.88f), _whiteSprite);
            bar.rectTransform.anchorMin = new Vector2(0f, 0.90f);
            bar.rectTransform.anchorMax = new Vector2(1f, 1f);
            bar.rectTransform.offsetMin = Vector2.zero;
            bar.rectTransform.offsetMax = Vector2.zero;

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(22, 22, 10, 10);
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var clockTxt = CreateText(bar.transform, "ClockText", "22:00", 30, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            clockTxt.gameObject.AddComponent<LayoutElement>().minWidth = 105f;

            var nightTxt = CreateText(bar.transform, "NightText", "Ночь 1/12", 24, FontStyle.Bold, ColCream, TextAnchor.MiddleLeft);
            nightTxt.gameObject.AddComponent<LayoutElement>().minWidth = 260f;

            var weatherTxt = CreateText(bar.transform, "WeatherText", "☂ Дождь", 22, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft);
            weatherTxt.gameObject.AddComponent<LayoutElement>().minWidth = 165f;

            var repTxt = CreateText(bar.transform, "ReputationText", "★ 4.0", 24, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            repTxt.gameObject.AddComponent<LayoutElement>().minWidth = 100f;

            var moneyTxt = CreateText(bar.transform, "MoneyText", "₽ 250", 26, FontStyle.Bold, new Color(0.76f, 0.94f, 0.72f), TextAnchor.MiddleCenter);
            moneyTxt.gameObject.AddComponent<LayoutElement>().minWidth = 145f;

            var queueBadge = CreateImage(bar.transform, "QueueBadge", new Color(0.24f, 0.30f, 0.42f, 0.92f), _whiteSprite);
            queueBadge.gameObject.AddComponent<LayoutElement>().minWidth = 165f;
            var queueTxt = CreateText(queueBadge.transform, "QueueText", "У входа: 0", 20, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(queueTxt.rectTransform);

            var eventTxt = CreateText(bar.transform, "EventBanner", "", 19, FontStyle.Italic, ColAmberSoft, TextAnchor.MiddleLeft);
            eventTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            eventTxt.gameObject.SetActive(false);

            var (recipeBtn, _) = CreateCompactButton(bar.transform, "RecipeBookBtn", "Рецепты", ColWoodMid, 160f, 84f, 22);
            var (shopBtn, _) = CreateCompactButton(bar.transform, "ShopBtn", "Магазин", ColTeal, 160f, 84f, 22);
            var (pauseBtn, _) = CreateCompactButton(bar.transform, "PauseBtn", "Пауза", ColWoodDark, 130f, 84f, 22);

            var hud = bar.gameObject.AddComponent<HUDView>();
            var so = new SerializedObject(hud);
            so.FindProperty("clockText").objectReferenceValue = clockTxt;
            so.FindProperty("nightText").objectReferenceValue = nightTxt;
            so.FindProperty("weatherText").objectReferenceValue = weatherTxt;
            so.FindProperty("reputationText").objectReferenceValue = repTxt;
            so.FindProperty("moneyText").objectReferenceValue = moneyTxt;
            so.FindProperty("queueText").objectReferenceValue = queueTxt;
            so.FindProperty("queueBadgeRoot").objectReferenceValue = queueBadge.gameObject;
            so.FindProperty("eventBannerText").objectReferenceValue = eventTxt;
            so.FindProperty("recipeBookButton").objectReferenceValue = recipeBtn;
            so.FindProperty("shopButton").objectReferenceValue = shopBtn;
            so.FindProperty("pauseButton").objectReferenceValue = pauseBtn;
            so.ApplyModifiedPropertiesWithoutUndo();
            return hud;
        }

        private static CustomerCounterView BuildCustomerCounterArea(Transform parent)
        {
            var area = new GameObject("CustomerCounterArea", typeof(RectTransform));
            area.transform.SetParent(parent, false);
            var areaRt = area.GetComponent<RectTransform>();
            areaRt.anchorMin = new Vector2(0.03f, 0.49f);
            areaRt.anchorMax = new Vector2(0.81f, 0.88f);
            areaRt.offsetMin = Vector2.zero;
            areaRt.offsetMax = Vector2.zero;

            // Idle Banner
            var idleBanner = CreateImage(area.transform, "IdleBanner", new Color(0.09f, 0.11f, 0.16f, 0.82f), _whiteSprite);
            idleBanner.rectTransform.anchorMin = new Vector2(0.12f, 0.25f);
            idleBanner.rectTransform.anchorMax = new Vector2(0.88f, 0.65f);
            idleBanner.rectTransform.offsetMin = Vector2.zero;
            idleBanner.rectTransform.offsetMax = Vector2.zero;
            var idleTxt = CreateText(idleBanner.transform, "IdleText", "Ждём ночных пассажиров…", 26, FontStyle.Italic, ColCream, TextAnchor.MiddleCenter);
            StretchFull(idleTxt.rectTransform, 24f);

            // Guest Portrait Card (left) + GuestSlideAnimator
            var guestRoot = new GameObject("GuestRoot", typeof(RectTransform), typeof(CanvasGroup), typeof(GuestSlideAnimator));
            guestRoot.transform.SetParent(area.transform, false);
            var guestRt = guestRoot.GetComponent<RectTransform>();
            var guestCg = guestRoot.GetComponent<CanvasGroup>();
            var guestSlideAnim = guestRoot.GetComponent<GuestSlideAnimator>();
            var slideSo = new SerializedObject(guestSlideAnim);
            slideSo.FindProperty("targetRect").objectReferenceValue = guestRt;
            slideSo.FindProperty("canvasGroup").objectReferenceValue = guestCg;
            slideSo.ApplyModifiedPropertiesWithoutUndo();
            guestRt.anchorMin = new Vector2(0f, 0f);
            guestRt.anchorMax = new Vector2(0.30f, 1f);
            guestRt.offsetMin = Vector2.zero;
            guestRt.offsetMax = Vector2.zero;

            var cardBg = CreateImage(guestRoot.transform, "CardBg", new Color(0.11f, 0.10f, 0.13f, 0.90f), _whiteSprite);
            StretchFull(cardBg.rectTransform);

            var portraitFallback = CreateImage(guestRoot.transform, "PortraitFallback", new Color(0.28f, 0.22f, 0.20f, 1f), _whiteSprite);
            portraitFallback.rectTransform.anchorMin = new Vector2(0.12f, 0.36f);
            portraitFallback.rectTransform.anchorMax = new Vector2(0.88f, 0.94f);
            portraitFallback.rectTransform.offsetMin = Vector2.zero;
            portraitFallback.rectTransform.offsetMax = Vector2.zero;
            var initialsTxt = CreateText(portraitFallback.transform, "Initials", "МТ", 56, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(initialsTxt.rectTransform);

            var portraitImg = CreateImage(guestRoot.transform, "PortraitImage", Color.white, _whiteSprite);
            portraitImg.rectTransform.anchorMin = new Vector2(0.08f, 0.34f);
            portraitImg.rectTransform.anchorMax = new Vector2(0.92f, 0.96f);
            portraitImg.rectTransform.offsetMin = Vector2.zero;
            portraitImg.rectTransform.offsetMax = Vector2.zero;
            portraitImg.preserveAspect = true;
            portraitImg.gameObject.SetActive(false);

            var nameTxt = CreateText(guestRoot.transform, "CustomerName", "Матвей", 26, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            nameTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.22f);
            nameTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.33f);
            nameTxt.rectTransform.offsetMin = Vector2.zero;
            nameTxt.rectTransform.offsetMax = Vector2.zero;

            var subTxt = CreateText(guestRoot.transform, "CustomerSubtitle", "Машинист экспресса", 18, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            subTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.13f);
            subTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.22f);
            subTxt.rectTransform.offsetMin = Vector2.zero;
            subTxt.rectTransform.offsetMax = Vector2.zero;

            var patienceBadge = CreateText(guestRoot.transform, "PatienceBadge", "⏱ Скоро посадка", 17, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            patienceBadge.rectTransform.anchorMin = new Vector2(0.04f, 0.06f);
            patienceBadge.rectTransform.anchorMax = new Vector2(0.96f, 0.13f);
            patienceBadge.rectTransform.offsetMin = Vector2.zero;
            patienceBadge.rectTransform.offsetMax = Vector2.zero;

            var patienceBg = CreateImage(guestRoot.transform, "PatienceBarRoot", new Color(0.20f, 0.18f, 0.20f, 1f), _whiteSprite);
            patienceBg.rectTransform.anchorMin = new Vector2(0.08f, 0.01f);
            patienceBg.rectTransform.anchorMax = new Vector2(0.92f, 0.055f);
            patienceBg.rectTransform.offsetMin = Vector2.zero;
            patienceBg.rectTransform.offsetMax = Vector2.zero;

            var patienceFill = CreateImage(patienceBg.transform, "Fill", ColAmber, _whiteSprite);
            StretchFull(patienceFill.rectTransform);
            patienceFill.type = Image.Type.Filled;
            patienceFill.fillMethod = Image.FillMethod.Horizontal;
            patienceFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            patienceFill.fillAmount = 1f;

            // Speech Bubble (right)
            var bubble = CreateImage(area.transform, "SpeechBubbleRoot", new Color(0.11f, 0.10f, 0.12f, 0.94f), _whiteSprite);
            bubble.rectTransform.anchorMin = new Vector2(0.32f, 0.05f);
            bubble.rectTransform.anchorMax = new Vector2(1f, 0.95f);
            bubble.rectTransform.offsetMin = Vector2.zero;
            bubble.rectTransform.offsetMax = Vector2.zero;
            var advanceBtn = bubble.gameObject.AddComponent<Button>();

            var speechTxt = CreateText(bubble.transform, "SpeechText", "Добрый вечер!", 26, FontStyle.Normal, ColCream, TextAnchor.UpperLeft);
            speechTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.34f);
            speechTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.92f);
            speechTxt.rectTransform.offsetMin = Vector2.zero;
            speechTxt.rectTransform.offsetMax = Vector2.zero;

            var hintTxt = CreateText(bubble.transform, "OrderHintText", "Заказ: Эспрессо", 22, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            hintTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.14f);
            hintTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.32f);
            hintTxt.rectTransform.offsetMin = Vector2.zero;
            hintTxt.rectTransform.offsetMax = Vector2.zero;

            var tapHint = CreateText(bubble.transform, "TapToContinueHint", "Нажмите на диалог, чтобы продолжить ▸", 20, FontStyle.Italic, ColAmber, TextAnchor.MiddleRight);
            tapHint.rectTransform.anchorMin = new Vector2(0.04f, 0.03f);
            tapHint.rectTransform.anchorMax = new Vector2(0.96f, 0.14f);
            tapHint.rectTransform.offsetMin = Vector2.zero;
            tapHint.rectTransform.offsetMax = Vector2.zero;

            guestRoot.SetActive(false);
            bubble.gameObject.SetActive(false);

            var view = area.AddComponent<CustomerCounterView>();
            var so = new SerializedObject(view);
            so.FindProperty("guestRoot").objectReferenceValue = guestRoot;
            so.FindProperty("portraitImage").objectReferenceValue = portraitImg;
            so.FindProperty("portraitFallbackCard").objectReferenceValue = portraitFallback;
            so.FindProperty("portraitInitialsText").objectReferenceValue = initialsTxt;
            so.FindProperty("customerNameText").objectReferenceValue = nameTxt;
            so.FindProperty("customerSubtitleText").objectReferenceValue = subTxt;
            so.FindProperty("patienceBadgeText").objectReferenceValue = patienceBadge;
            so.FindProperty("patienceBarRoot").objectReferenceValue = patienceBg.gameObject;
            so.FindProperty("patienceBarFill").objectReferenceValue = patienceFill;
            so.FindProperty("speechBubbleRoot").objectReferenceValue = bubble.gameObject;
            so.FindProperty("speechText").objectReferenceValue = speechTxt;
            so.FindProperty("orderHintText").objectReferenceValue = hintTxt;
            so.FindProperty("tapToContinueHint").objectReferenceValue = tapHint.gameObject;
            so.FindProperty("dialogueAdvanceButton").objectReferenceValue = advanceBtn;
            so.FindProperty("idleBannerRoot").objectReferenceValue = idleBanner.gameObject;
            so.FindProperty("idleBannerText").objectReferenceValue = idleTxt;
            so.FindProperty("slideAnimator").objectReferenceValue = guestSlideAnim;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static CraftStationView BuildCraftStationPanel(Transform parent)
        {
            var panel = CreateImage(parent, "CraftStationPanel", new Color(0.14f, 0.10f, 0.08f, 0.93f), _whiteSprite);
            panel.rectTransform.anchorMin = new Vector2(0.01f, 0.01f);
            panel.rectTransform.anchorMax = new Vector2(0.99f, 0.47f);
            panel.rectTransform.offsetMin = Vector2.zero;
            panel.rectTransform.offsetMax = Vector2.zero;

            var hlg = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(16, 16, 12, 12);
            hlg.spacing = 16f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // LEFT COLUMN: Bases + Liquids + Ice Toggle
            var leftCol = CreateColumnPanel(panel.transform, "LeftIngredientsCol", 0.36f);
            CreateSectionHeader(leftCol, "ОСНОВА (обязательно)");
            var baseRow = CreateScrollableRow(leftCol, "BasesRow", 128f);

            CreateSectionHeader(leftCol, "ЖИДКОСТЬ И ЛЁД (опционально)");
            var liquidRow = CreateScrollableRow(leftCol, "LiquidsRow", 128f);

            var (iceBtn, iceLbl) = CreateButton(leftCol, "IceToggleButton", "❄ Лёд: ВЫКЛ", ColTeal, 112f, 23);
            var iceBg = iceBtn.GetComponent<Image>();

            // CENTER COLUMN: Cup Visual + Brew Mini-Game + Dump/Serve
            var centerCol = CreateColumnPanel(panel.transform, "CenterCupCol", 0.30f);

            // Cup preview box
            var cupCard = CreateImage(centerCol, "CupPreviewCard", new Color(0.10f, 0.09f, 0.10f, 0.92f), _whiteSprite);
            var cupCardLe = cupCard.gameObject.AddComponent<LayoutElement>();
            cupCardLe.flexibleHeight = 1f;
            cupCardLe.minHeight = 180f;

            // Layered mug visual
            var mugFrame = CreateImage(cupCard.transform, "MugFrame", new Color(0.24f, 0.22f, 0.24f, 1f), _whiteSprite);
            mugFrame.rectTransform.anchorMin = new Vector2(0.32f, 0.34f);
            mugFrame.rectTransform.anchorMax = new Vector2(0.68f, 0.86f);
            mugFrame.rectTransform.offsetMin = Vector2.zero;
            mugFrame.rectTransform.offsetMax = Vector2.zero;

            var cupBaseLayer = CreateImage(mugFrame.transform, "BaseLayer", new Color(0.26f, 0.14f, 0.08f, 1f), _whiteSprite);
            cupBaseLayer.rectTransform.anchorMin = new Vector2(0.06f, 0.05f);
            cupBaseLayer.rectTransform.anchorMax = new Vector2(0.94f, 0.42f);
            cupBaseLayer.rectTransform.offsetMin = Vector2.zero;
            cupBaseLayer.rectTransform.offsetMax = Vector2.zero;

            var cupLiquidLayer = CreateImage(mugFrame.transform, "LiquidLayer", new Color(0.94f, 0.90f, 0.84f, 1f), _whiteSprite);
            cupLiquidLayer.rectTransform.anchorMin = new Vector2(0.06f, 0.42f);
            cupLiquidLayer.rectTransform.anchorMax = new Vector2(0.94f, 0.78f);
            cupLiquidLayer.rectTransform.offsetMin = Vector2.zero;
            cupLiquidLayer.rectTransform.offsetMax = Vector2.zero;

            var cupAddInLayer = CreateImage(mugFrame.transform, "AddInLayer", ColAmber, _whiteSprite);
            cupAddInLayer.rectTransform.anchorMin = new Vector2(0.06f, 0.78f);
            cupAddInLayer.rectTransform.anchorMax = new Vector2(0.94f, 0.94f);
            cupAddInLayer.rectTransform.offsetMin = Vector2.zero;
            cupAddInLayer.rectTransform.offsetMax = Vector2.zero;

            var cupSteam = CreateImage(cupCard.transform, "SteamVisual", new Color(1f, 0.96f, 0.86f, 0.0f), _whiteSprite);
            cupSteam.raycastTarget = false;
            cupSteam.rectTransform.anchorMin = new Vector2(0.36f, 0.86f);
            cupSteam.rectTransform.anchorMax = new Vector2(0.64f, 0.99f);
            cupSteam.rectTransform.offsetMin = Vector2.zero;
            cupSteam.rectTransform.offsetMax = Vector2.zero;

            var wisp1 = CreateImage(cupSteam.transform, "SteamWisp_1", new Color(0.96f, 0.94f, 0.89f, 0.55f), _whiteSprite);
            wisp1.raycastTarget = false;
            wisp1.rectTransform.anchorMin = new Vector2(0.20f, 0.10f);
            wisp1.rectTransform.anchorMax = new Vector2(0.32f, 0.65f);
            wisp1.rectTransform.offsetMin = Vector2.zero;
            wisp1.rectTransform.offsetMax = Vector2.zero;

            var wisp2 = CreateImage(cupSteam.transform, "SteamWisp_2", new Color(0.96f, 0.94f, 0.89f, 0.55f), _whiteSprite);
            wisp2.raycastTarget = false;
            wisp2.rectTransform.anchorMin = new Vector2(0.44f, 0.15f);
            wisp2.rectTransform.anchorMax = new Vector2(0.56f, 0.78f);
            wisp2.rectTransform.offsetMin = Vector2.zero;
            wisp2.rectTransform.offsetMax = Vector2.zero;

            var wisp3 = CreateImage(cupSteam.transform, "SteamWisp_3", new Color(0.96f, 0.94f, 0.89f, 0.55f), _whiteSprite);
            wisp3.raycastTarget = false;
            wisp3.rectTransform.anchorMin = new Vector2(0.68f, 0.10f);
            wisp3.rectTransform.anchorMax = new Vector2(0.80f, 0.65f);
            wisp3.rectTransform.offsetMin = Vector2.zero;
            wisp3.rectTransform.offsetMax = Vector2.zero;

            var steamAnimator = cupSteam.gameObject.AddComponent<CupSteamAnimator>();
            var steamSo = new SerializedObject(steamAnimator);
            AssignObjectList(steamSo.FindProperty("steamWisps"), new List<Graphic> { wisp1, wisp2, wisp3 });
            steamSo.ApplyModifiedPropertiesWithoutUndo();

            var cupIceBadge = CreateImage(cupCard.transform, "IceBadge", new Color(0.32f, 0.68f, 0.88f, 0.95f), _whiteSprite);
            cupIceBadge.rectTransform.anchorMin = new Vector2(0.04f, 0.68f);
            cupIceBadge.rectTransform.anchorMax = new Vector2(0.28f, 0.92f);
            cupIceBadge.rectTransform.offsetMin = Vector2.zero;
            cupIceBadge.rectTransform.offsetMax = Vector2.zero;
            var iceBadgeTxt = CreateText(cupIceBadge.transform, "Txt", "❄ ЛЁД", 18, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(iceBadgeTxt.rectTransform);

            var cupPastry = CreateImage(cupCard.transform, "PastryVisual", new Color(0.84f, 0.62f, 0.28f, 0.95f), _whiteSprite);
            cupPastry.rectTransform.anchorMin = new Vector2(0.72f, 0.44f);
            cupPastry.rectTransform.anchorMax = new Vector2(0.96f, 0.72f);
            cupPastry.rectTransform.offsetMin = Vector2.zero;
            cupPastry.rectTransform.offsetMax = Vector2.zero;
            var pastryBadgeTxt = CreateText(cupPastry.transform, "Txt", "🥐", 26, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(pastryBadgeTxt.rectTransform);

            var cupContentsTxt = CreateText(cupCard.transform, "CupContents", "Кружка пуста", 20, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            cupContentsTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.16f);
            cupContentsTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.32f);
            cupContentsTxt.rectTransform.offsetMin = Vector2.zero;
            cupContentsTxt.rectTransform.offsetMax = Vector2.zero;

            var cupFlavorTxt = CreateText(cupCard.transform, "CupFlavor", "Выберите основу", 17, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            cupFlavorTxt.rectTransform.anchorMin = new Vector2(0.04f, 0.02f);
            cupFlavorTxt.rectTransform.anchorMax = new Vector2(0.96f, 0.16f);
            cupFlavorTxt.rectTransform.offsetMin = Vector2.zero;
            cupFlavorTxt.rectTransform.offsetMax = Vector2.zero;

            // Brew Mini-Game Bar + Hold Button
            var brewBarBg = CreateImage(centerCol, "BrewBarBg", new Color(0.20f, 0.17f, 0.16f, 1f), _whiteSprite);
            SetLayoutHeight(brewBarBg.gameObject, 28f);

            var brewSweetSpot = CreateImage(brewBarBg.transform, "SweetSpot", new Color(0.94f, 0.76f, 0.26f, 0.55f), _whiteSprite);
            brewSweetSpot.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            brewSweetSpot.rectTransform.anchorMax = new Vector2(0.82f, 1f);
            brewSweetSpot.rectTransform.offsetMin = Vector2.zero;
            brewSweetSpot.rectTransform.offsetMax = Vector2.zero;

            var brewFill = CreateImage(brewBarBg.transform, "BrewFill", new Color(0.88f, 0.56f, 0.22f, 0.92f), _whiteSprite);
            StretchFull(brewFill.rectTransform);
            brewFill.type = Image.Type.Filled;
            brewFill.fillMethod = Image.FillMethod.Horizontal;
            brewFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            brewFill.fillAmount = 0f;

            var brewStatusTxt = CreateText(centerCol, "BrewStatus", "Опциональный бонус за пролив", 18, FontStyle.Italic, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(brewStatusTxt.gameObject, 26f);

            var brewHoldGo = new GameObject("BrewHoldButton", typeof(RectTransform), typeof(Image), typeof(HoldPointerTrigger), typeof(LayoutElement));
            brewHoldGo.transform.SetParent(centerCol, false);
            SetLayoutHeight(brewHoldGo, 110f);
            var brewHoldBg = brewHoldGo.GetComponent<Image>();
            brewHoldBg.sprite = _whiteSprite;
            brewHoldBg.color = new Color(0.46f, 0.30f, 0.18f, 1f);
            var brewHoldLbl = CreateText(brewHoldGo.transform, "Label", "☕ Удерживать для пролива", 23, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(brewHoldLbl.rectTransform);
            var brewTrigger = brewHoldGo.GetComponent<HoldPointerTrigger>();

            // Action row: Dump & Serve (>= 110px touch friendly)
            var actionsRow = new GameObject("ActionsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            actionsRow.transform.SetParent(centerCol, false);
            SetLayoutHeight(actionsRow, 112f);
            var actHlg = actionsRow.GetComponent<HorizontalLayoutGroup>();
            actHlg.spacing = 12f;
            actHlg.childControlWidth = true;
            actHlg.childControlHeight = true;
            actHlg.childForceExpandWidth = true;
            actHlg.childForceExpandHeight = true;

            var (dumpBtn, _) = CreateButton(actionsRow.transform, "DumpButton", "Вылить", ColDangerSoft, 112f, 25);
            var (serveBtn, _) = CreateButton(actionsRow.transform, "ServeButton", "Подать ✓", ColSuccessSoft, 112f, 27);

            // RIGHT COLUMN: Add-ins + Pastries
            var rightCol = CreateColumnPanel(panel.transform, "RightAddInsCol", 0.34f);
            CreateSectionHeader(rightCol, "ДОБАВКИ (до 2 в кружку)");
            var addInRow = CreateScrollableRow(rightCol, "AddInsRow", 132f);

            var pastrySection = new GameObject("PastrySection", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            pastrySection.transform.SetParent(rightCol, false);
            var pVlg = pastrySection.GetComponent<VerticalLayoutGroup>();
            pVlg.spacing = 6f;
            pVlg.childControlWidth = true;
            pVlg.childControlHeight = false;
            pVlg.childForceExpandWidth = true;
            SetLayoutHeight(pastrySection, 174f);
            CreateSectionHeader(pastrySection.transform, "ВИТРИНА ВЫПЕЧКИ");
            var pastryRow = CreateScrollableRow(pastrySection.transform, "PastriesRow", 128f);

            var view = panel.gameObject.AddComponent<CraftStationView>();
            var so = new SerializedObject(view);
            so.FindProperty("baseContainer").objectReferenceValue = baseRow;
            so.FindProperty("liquidContainer").objectReferenceValue = liquidRow;
            so.FindProperty("addInContainer").objectReferenceValue = addInRow;
            so.FindProperty("pastryContainer").objectReferenceValue = pastryRow;
            so.FindProperty("pastrySectionRoot").objectReferenceValue = pastrySection;
            so.FindProperty("iceToggleButton").objectReferenceValue = iceBtn;
            so.FindProperty("iceToggleLabel").objectReferenceValue = iceLbl;
            so.FindProperty("iceToggleBackground").objectReferenceValue = iceBg;
            so.FindProperty("brewHoldTrigger").objectReferenceValue = brewTrigger;
            so.FindProperty("brewButtonBackground").objectReferenceValue = brewHoldBg;
            so.FindProperty("brewButtonLabel").objectReferenceValue = brewHoldLbl;
            so.FindProperty("brewProgressFill").objectReferenceValue = brewFill;
            so.FindProperty("brewSweetSpotMarker").objectReferenceValue = brewSweetSpot.rectTransform;
            so.FindProperty("brewStatusText").objectReferenceValue = brewStatusTxt;
            so.FindProperty("cupBaseLayer").objectReferenceValue = cupBaseLayer;
            so.FindProperty("cupLiquidLayer").objectReferenceValue = cupLiquidLayer;
            so.FindProperty("cupAddInLayer").objectReferenceValue = cupAddInLayer;
            so.FindProperty("cupIceBadge").objectReferenceValue = cupIceBadge.gameObject;
            so.FindProperty("cupSteamVisual").objectReferenceValue = cupSteam.gameObject;
            so.FindProperty("cupSteamImage").objectReferenceValue = cupSteam;
            so.FindProperty("steamAnimator").objectReferenceValue = steamAnimator;
            so.FindProperty("cupPastryVisual").objectReferenceValue = cupPastry.gameObject;
            so.FindProperty("cupContentsSummaryText").objectReferenceValue = cupContentsTxt;
            so.FindProperty("cupFlavorPreviewText").objectReferenceValue = cupFlavorTxt;
            so.FindProperty("dumpButton").objectReferenceValue = dumpBtn;
            so.FindProperty("serveButton").objectReferenceValue = serveBtn;
            so.FindProperty("uiWhiteSprite").objectReferenceValue = _whiteSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static ShopOverlayView BuildShopOverlay(Transform parent)
        {
            var root = CreateModalBackdrop(parent, "ShopOverlayRoot");
            var card = CreateModalCard(root.transform, 1380f, 880f);

            var title = CreateText(card.transform, "Title", "Подготовка к смене", 36, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            SetLayoutHeight(title.gameObject, 48f);

            var subtitle = CreateText(card.transform, "Subtitle", "Прогноз погоды и новости станции", 22, FontStyle.Normal, ColCream, TextAnchor.UpperLeft);
            SetLayoutHeight(subtitle.gameObject, 66f);

            var wallet = CreateText(card.transform, "Wallet", "Касса: ₽ 250", 26, FontStyle.Bold, new Color(0.76f, 0.94f, 0.72f), TextAnchor.MiddleLeft);
            SetLayoutHeight(wallet.gameObject, 38f);

            var itemsContent = CreateVerticalScrollList(card.transform, "ShopItemsScroll");

            var simplifiedToggle = CreateToggle(card.transform, "SimplifiedToggle", "Упрощённая варка (идеальный пролив одним тапом)", 62f);

            var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            footer.transform.SetParent(card.transform, false);
            SetLayoutHeight(footer, 112f);
            var fHlg = footer.GetComponent<HorizontalLayoutGroup>();
            fHlg.spacing = 18f;
            fHlg.childControlWidth = true;
            fHlg.childControlHeight = true;
            fHlg.childForceExpandWidth = true;

            var (startBtn, _) = CreateButton(footer.transform, "StartShiftButton", "Открыть смену (22:00) →", ColAmber, 112f, 28);
            var (closeBtn, _) = CreateButton(footer.transform, "CloseShopButton", "Закрыть", ColWoodMid, 112f, 26);

            root.SetActive(false);

            var view = parent.gameObject.AddComponent<ShopOverlayView>();
            var so = new SerializedObject(view);
            so.FindProperty("overlayRoot").objectReferenceValue = root;
            so.FindProperty("titleText").objectReferenceValue = title;
            so.FindProperty("subtitleText").objectReferenceValue = subtitle;
            so.FindProperty("walletText").objectReferenceValue = wallet;
            so.FindProperty("itemsContainer").objectReferenceValue = itemsContent;
            so.FindProperty("startShiftButton").objectReferenceValue = startBtn;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("simplifiedBrewToggle").objectReferenceValue = simplifiedToggle;
            so.FindProperty("uiWhiteSprite").objectReferenceValue = _whiteSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static RecipeBookOverlayView BuildRecipeBookOverlay(Transform parent)
        {
            var root = CreateModalBackdrop(parent, "RecipeBookOverlayRoot");
            var card = CreateModalCard(root.transform, 1340f, 860f);

            var progress = CreateText(card.transform, "ProgressText", "Книга рецептов", 34, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            SetLayoutHeight(progress.gameObject, 48f);

            var listContent = CreateVerticalScrollList(card.transform, "RecipesScroll");
            var (closeBtn, _) = CreateButton(card.transform, "CloseBookButton", "Закрыть книгу", ColWoodMid, 112f, 26);

            root.SetActive(false);

            var view = parent.gameObject.AddComponent<RecipeBookOverlayView>();
            var so = new SerializedObject(view);
            so.FindProperty("overlayRoot").objectReferenceValue = root;
            so.FindProperty("progressText").objectReferenceValue = progress;
            so.FindProperty("entriesContainer").objectReferenceValue = listContent;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("uiWhiteSprite").objectReferenceValue = _whiteSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static DawnSummaryView BuildDawnSummaryOverlay(Transform parent)
        {
            var root = CreateModalBackdrop(parent, "DawnSummaryOverlayRoot");
            var card = CreateModalCard(root.transform, 1140f, 780f);

            var title = CreateText(card.transform, "Title", "Рассвет · Итоги ночи", 38, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(title.gameObject, 54f);

            var stats = CreateText(card.transform, "Stats", "", 25, FontStyle.Normal, ColCream, TextAnchor.UpperLeft);
            SetLayoutHeight(stats.gameObject, 220f);

            var disc = CreateText(card.transform, "Discoveries", "", 22, FontStyle.Normal, new Color(0.82f, 0.94f, 0.78f), TextAnchor.UpperLeft);
            SetLayoutHeight(disc.gameObject, 120f);

            var notes = CreateText(card.transform, "StoryNotes", "", 22, FontStyle.Italic, ColMuted, TextAnchor.UpperLeft);
            notes.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

            var (contBtn, contLbl) = CreateButton(card.transform, "ContinueButton", "К следующей ночи →", ColAmber, 112f, 28);

            root.SetActive(false);

            var view = parent.gameObject.AddComponent<DawnSummaryView>();
            var so = new SerializedObject(view);
            so.FindProperty("overlayRoot").objectReferenceValue = root;
            so.FindProperty("titleText").objectReferenceValue = title;
            so.FindProperty("statsText").objectReferenceValue = stats;
            so.FindProperty("discoveriesText").objectReferenceValue = disc;
            so.FindProperty("storyNotesText").objectReferenceValue = notes;
            so.FindProperty("continueButton").objectReferenceValue = contBtn;
            so.FindProperty("continueButtonLabel").objectReferenceValue = contLbl;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static (GameObject root, Button resumeBtn, Button mainMenuBtn, Toggle simpToggle) BuildPauseOverlay(Transform parent)
        {
            var root = CreateModalBackdrop(parent, "PauseOverlayRoot");
            var card = CreateModalCard(root.transform, 720f, 520f);

            var title = CreateText(card.transform, "Title", "Пауза", 40, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(title.gameObject, 56f);

            var simpToggle = CreateToggle(card.transform, "PauseSimplifiedToggle", "Упрощённая варка (1 тап)", 68f);
            var (resumeBtn, _) = CreateButton(card.transform, "ResumeButton", "Продолжить смену", ColAmber, 112f, 27);
            var (menuBtn, _) = CreateButton(card.transform, "MainMenuButton", "Сохранить и выйти в меню", ColWoodMid, 112f, 25);

            root.SetActive(false);
            return (root, resumeBtn, menuBtn, simpToggle);
        }

        #endregion

        #region UI & Scene Helpers

        private static void CreateEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static Canvas CreateResponsiveCanvas(string name)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        private static Light2D CreateLight2D(Transform parent, string name, Light2D.LightType type, Color color, float intensity, Vector3 pos, float outerRadius)
        {
            var go = new GameObject(name, typeof(Light2D));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var light = go.GetComponent<Light2D>();
            light.lightType = type;
            light.color = color;
            light.intensity = intensity;
            if (type == Light2D.LightType.Point)
            {
                light.pointLightOuterRadius = outerRadius;
                light.pointLightInnerRadius = outerRadius * 0.25f;
                light.falloffIntensity = 0.65f;
            }
            return light;
        }

        private static ParticleSystem CreateWeatherParticles(Transform parent, string name, bool isRain)
        {
            var go = new GameObject(name, typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, 6f, 0f);

            var ps = go.GetComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = isRain ? 1.4f : 4.5f;
            main.startSpeed = isRain ? 11f : 2.2f;
            main.startSize = isRain ? 0.08f : 0.14f;
            main.startColor = isRain ? new Color(0.70f, 0.82f, 0.96f, 0.55f) : new Color(0.95f, 0.97f, 1f, 0.78f);
            main.maxParticles = isRain ? 220 : 140;

            var emission = ps.emission;
            emission.rateOverTime = isRain ? 95f : 32f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(22f, 0.5f, 1f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, isRain ? -10f : -5f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = isRain ? -10f : -1.8f;
            velocity.x = isRain ? -2.0f : -0.6f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            Material defaultMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            if (defaultMat != null)
                renderer.sharedMaterial = defaultMat;

            return ps;
        }

        private static AudioSource CreateAudioSource(Transform parent, string name, bool loop)
        {
            var go = new GameObject(name, typeof(AudioSource));
            go.transform.SetParent(parent, false);
            var src = go.GetComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        private static Image CreateImage(Transform parent, string name, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite != null ? sprite : _whiteSprite;
            img.color = color;
            return img;
        }

        private static Text CreateText(Transform parent, string name, string content, int fontSize, FontStyle style, Color color, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = _uiFont;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.text = content;
            return txt;
        }

        private static (Button button, Text label) CreateButton(Transform parent, string name, string text, Color bgColor, float height, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = bgColor;

            var lbl = CreateText(go.transform, "Label", text, fontSize, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform, 10f);

            var btn = go.GetComponent<Button>();
            return (btn, lbl);
        }

        private static (Button button, Text label) CreateCompactButton(Transform parent, string name, string text, Color bgColor, float width, float height, int fontSize)
        {
            var (btn, lbl) = CreateButton(parent, name, text, bgColor, height, fontSize);
            var le = btn.GetComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            return (btn, lbl);
        }

        private static Toggle CreateToggle(Transform parent, string name, string labelText, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Toggle), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            SetLayoutHeight(go, height);

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            var box = CreateImage(go.transform, "Background", ColWoodMid, _whiteSprite);
            box.rectTransform.sizeDelta = new Vector2(46f, 46f);
            var check = CreateImage(box.transform, "Checkmark", ColAmber, _whiteSprite);
            check.rectTransform.anchorMin = new Vector2(0.18f, 0.18f);
            check.rectTransform.anchorMax = new Vector2(0.82f, 0.82f);
            check.rectTransform.offsetMin = Vector2.zero;
            check.rectTransform.offsetMax = Vector2.zero;

            var lbl = CreateText(go.transform, "Label", labelText, 22, FontStyle.Normal, ColCream, TextAnchor.MiddleLeft);
            lbl.rectTransform.sizeDelta = new Vector2(620f, height);

            var toggle = go.GetComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            toggle.isOn = false;
            return toggle;
        }

        private static Slider CreateSlider(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.8f;

            var bg = CreateImage(go.transform, "Background", ColWoodMid, _whiteSprite);
            bg.rectTransform.anchorMin = new Vector2(0f, 0.35f);
            bg.rectTransform.anchorMax = new Vector2(1f, 0.65f);
            bg.rectTransform.offsetMin = Vector2.zero;
            bg.rectTransform.offsetMax = Vector2.zero;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            fillArea.GetComponent<RectTransform>().anchorMin = new Vector2(0f, 0.35f);
            fillArea.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0.65f);
            fillArea.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            fillArea.GetComponent<RectTransform>().offsetMax = Vector2.zero;

            var fill = CreateImage(fillArea.transform, "Fill", ColAmber, _whiteSprite);
            StretchFull(fill.rectTransform);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            StretchFull(handleArea.GetComponent<RectTransform>());

            var handle = CreateImage(handleArea.transform, "Handle", ColAmberSoft, _whiteSprite);
            handle.rectTransform.sizeDelta = new Vector2(36f, 46f);

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            return slider;
        }

        private static Transform CreateColumnPanel(Transform parent, string name, float flexWidth)
        {
            var col = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            col.transform.SetParent(parent, false);
            var le = col.GetComponent<LayoutElement>();
            le.flexibleWidth = flexWidth;
            le.minWidth = 360f;

            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return col.transform;
        }

        private static void CreateSectionHeader(Transform parent, string label)
        {
            var txt = CreateText(parent, "Header_" + label, label, 18, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            SetLayoutHeight(txt.gameObject, 26f);
        }

        private static Transform CreateScrollableRow(Transform parent, string name, float height)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(parent, false);
            SetLayoutHeight(scrollGo, height);

            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = new Color(0.09f, 0.07f, 0.06f, 0.72f);

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            StretchFull(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Image>().sprite = _whiteSprite;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            var content = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 0f);
            cRt.anchorMax = new Vector2(0f, 1f);
            cRt.pivot = new Vector2(0f, 0.5f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            var hlg = content.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 6, 6);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var csf = content.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;
            sr.horizontal = true;
            sr.vertical = false;
            sr.movementType = ScrollRect.MovementType.Elastic;

            return content.transform;
        }

        private static Transform CreateVerticalScrollList(Transform parent, string name)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(parent, false);
            var le = scrollGo.GetComponent<LayoutElement>();
            le.flexibleHeight = 1f;
            le.minHeight = 260f;

            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = new Color(0.08f, 0.08f, 0.10f, 0.78f);

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            StretchFull(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Image>().sprite = _whiteSprite;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            var vlg = content.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 14, 14);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var csf = content.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 32f;

            return content.transform;
        }

        private static GameObject CreateModalBackdrop(Transform parent, string name)
        {
            var backdrop = CreateImage(parent, name, new Color(0.03f, 0.04f, 0.08f, 0.78f), _whiteSprite);
            StretchFull(backdrop.rectTransform);
            return backdrop.gameObject;
        }

        private static GameObject CreateModalCard(Transform parent, float width, float height)
        {
            var card = CreateImage(parent, "Card", ColPanelDark, _whiteSprite);
            var rt = card.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(36, 36, 30, 28);
            vlg.spacing = 16f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            return card.gameObject;
        }

        private static GameObject CreateDecorBadge(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Color bgCol, Color txtCol)
        {
            var img = CreateImage(parent, name, bgCol, _whiteSprite);
            img.raycastTarget = false;
            img.rectTransform.anchorMin = anchorMin;
            img.rectTransform.anchorMax = anchorMax;
            img.rectTransform.offsetMin = Vector2.zero;
            img.rectTransform.offsetMax = Vector2.zero;

            var txt = CreateText(img.transform, "Label", label, 20, FontStyle.Bold, txtCol, TextAnchor.MiddleCenter);
            txt.raycastTarget = false;
            StretchFull(txt.rectTransform);
            img.gameObject.SetActive(false);
            return img.gameObject;
        }

        private static void StretchFull(RectTransform rt, float padding = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padding, padding);
            rt.offsetMax = new Vector2(-padding, -padding);
        }

        private static void SetLayoutHeight(GameObject go, float height)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
        }

        private static FloatingFeedbackView BuildFloatingFeedbackLayer(Transform parent)
        {
            var layer = new GameObject("FloatingFeedbackLayer", typeof(RectTransform), typeof(FloatingFeedbackView));
            layer.transform.SetParent(parent, false);
            var rt = layer.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.35f, 0.48f);
            rt.anchorMax = new Vector2(0.65f, 0.78f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var view = layer.GetComponent<FloatingFeedbackView>();
            var so = new SerializedObject(view);
            so.FindProperty("badgeContainer").objectReferenceValue = rt;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static FirstNightTutorialOverlay BuildFirstNightTutorialBanner(Transform parent)
        {
            var root = CreateImage(parent, "FirstNightTutorialBanner", new Color(0.10f, 0.14f, 0.22f, 0.92f), _whiteSprite);
            root.rectTransform.anchorMin = new Vector2(0.14f, 0.82f);
            root.rectTransform.anchorMax = new Vector2(0.86f, 0.895f);
            root.rectTransform.offsetMin = Vector2.zero;
            root.rectTransform.offsetMax = Vector2.zero;
            var cg = root.gameObject.AddComponent<CanvasGroup>();

            var hlg = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 14, 8, 8);
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var stepTxt = CreateText(root.transform, "StepCounter", "1/4", 20, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            stepTxt.gameObject.AddComponent<LayoutElement>().minWidth = 56f;

            var hintTxt = CreateText(root.transform, "HintText", "", 20, FontStyle.Normal, ColCream, TextAnchor.MiddleLeft);
            hintTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var (dismissBtn, _) = CreateCompactButton(root.transform, "DismissTutorialBtn", "Понятно ✕", ColWoodMid, 150f, 52f, 19);

            root.gameObject.SetActive(false);

            var overlay = parent.gameObject.AddComponent<FirstNightTutorialOverlay>();
            var so = new SerializedObject(overlay);
            so.FindProperty("bannerRoot").objectReferenceValue = root.gameObject;
            so.FindProperty("hintText").objectReferenceValue = hintTxt;
            so.FindProperty("stepCounterText").objectReferenceValue = stepTxt;
            so.FindProperty("dismissButton").objectReferenceValue = dismissBtn;
            so.FindProperty("canvasGroup").objectReferenceValue = cg;
            so.ApplyModifiedPropertiesWithoutUndo();
            return overlay;
        }

        private static List<T> LoadAssetsOfType<T>(string folder, System.Comparison<T> sorter) where T : Object
        {
            var result = new List<T>();
            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { folder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null)
                    result.Add(asset);
            }
            if (sorter != null)
                result.Sort(sorter);
            return result;
        }

        private static void AssignObjectList<T>(SerializedProperty prop, List<T> items) where T : Object
        {
            prop.ClearArray();
            for (int i = 0; i < items.Count; i++)
            {
                prop.InsertArrayElementAtIndex(i);
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }

        #endregion
    }
}
