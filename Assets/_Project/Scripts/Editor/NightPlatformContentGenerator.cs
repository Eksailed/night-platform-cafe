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
        private const string Portraits100Dir = ProjectRoot + "/Art/Portraits100";
        private const string PropsArtDir = ProjectRoot + "/Art/Props";
        private const string ExteriorArtDir = ProjectRoot + "/Art/Exterior";
        private const string UiArtDir = ProjectRoot + "/Art/UI";
        private const string BrassUiDir = UiArtDir + "/Brass";
        private const string IconsUiDir = UiArtDir + "/Icons";
        private const string DrinksUiDir = UiArtDir + "/Drinks";
        private const string WhiteSpritePath = UiArtDir + "/ui_white.png";

        // Cozy Vintage Railway Brass & Warm Wood Palette
        private static readonly Color ColNightBg = new Color(0.05f, 0.08f, 0.14f, 1f);
        private static readonly Color ColPanelDark = new Color(0.12f, 0.09f, 0.08f, 0.96f);
        private static readonly Color ColWoodDark = new Color(0.18f, 0.12f, 0.08f, 0.96f);
        private static readonly Color ColWoodMid = new Color(0.28f, 0.18f, 0.12f, 0.96f);
        private static readonly Color ColAmber = new Color(0.84f, 0.56f, 0.22f, 1f);
        private static readonly Color ColAmberSoft = new Color(0.96f, 0.84f, 0.54f, 1f);
        private static readonly Color ColCream = new Color(0.98f, 0.94f, 0.85f, 1f);
        private static readonly Color ColInkSepia = new Color(0.18f, 0.12f, 0.07f, 1f);
        private static readonly Color ColInkWarm = new Color(0.36f, 0.24f, 0.14f, 1f);
        private static readonly Color ColMuted = new Color(0.78f, 0.71f, 0.60f, 1f);
        private static readonly Color ColTeal = new Color(0.18f, 0.36f, 0.29f, 1f);
        private static readonly Color ColDangerSoft = new Color(0.54f, 0.22f, 0.20f, 1f);
        private static readonly Color ColSuccessSoft = new Color(0.22f, 0.48f, 0.36f, 1f);

        private static Font _uiFont;
        private static Sprite _whiteSprite;
        private static Dictionary<string, Sprite> _brassSprites = new Dictionary<string, Sprite>();
        private static Dictionary<string, Sprite> _iconSprites = new Dictionary<string, Sprite>();
        private static Dictionary<string, Sprite> _drinkSprites = new Dictionary<string, Sprite>();
        private static Dictionary<string, Sprite> _propSprites = new Dictionary<string, Sprite>();
        private static Dictionary<string, Sprite> _exteriorSprites = new Dictionary<string, Sprite>();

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
            _uiFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Resources/Fonts/NightPlatformUI.ttf");
            if (_uiFont == null)
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _whiteSprite = EnsureWhiteSprite();
            _brassSprites = ImportAndLoadBrassUiSprites();
            _iconSprites = ImportAndLoadIconSprites();
            _drinkSprites = ImportAndLoadDrinkSprites();
            _propSprites = ImportSpriteFolder(PropsArtDir);
            _exteriorSprites = ImportSpriteFolder(ExteriorArtDir);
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
            LoadSpritesIntoDict(GeneratedArtDir, dict);
            LoadSpritesIntoDict(Portraits100Dir, dict);
            return dict;
        }

        private static Dictionary<string, Sprite> ImportSpriteFolder(string folder)
        {
            var dict = new Dictionary<string, Sprite>();
            LoadSpritesIntoDict(folder, dict);
            return dict;
        }

        private static void LoadSpritesIntoDict(string folder, Dictionary<string, Sprite> dict)
        {
            if (!Directory.Exists(folder))
                return;

            string[] files = Directory.GetFiles(folder, "*.png", SearchOption.TopDirectoryOnly);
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
        }

        private static Dictionary<string, Sprite> ImportAndLoadBrassUiSprites()
        {
            var borders = new Dictionary<string, Vector4>
            {
                { "ui_wood_header", new Vector4(24, 24, 24, 24) },
                { "ui_splitflap_slot", new Vector4(18, 18, 18, 18) },
                { "ui_brass_pill", new Vector4(24, 24, 24, 24) },
                { "ui_ticket_card", new Vector4(48, 36, 48, 36) },
                { "ui_enamel_btn_green", new Vector4(28, 24, 28, 24) },
                { "ui_enamel_btn_amber", new Vector4(28, 24, 28, 24) },
                { "ui_enamel_btn_crimson", new Vector4(28, 24, 28, 24) },
                { "ui_brass_modal_panel", new Vector4(44, 44, 44, 44) },
                { "ui_parchment_row", new Vector4(24, 20, 24, 20) },
                { "ui_wood_tile_btn", new Vector4(20, 20, 20, 20) },
                { "ui_journal_cover", new Vector4(40, 40, 40, 40) },
                { "ui_oak_clipboard", new Vector4(48, 48, 48, 96) },
                { "ui_door_sign_pause", new Vector4(44, 44, 44, 72) },
                { "ui_oak_shelf_ledge", new Vector4(16, 12, 16, 12) },
                { "ui_brass_nameplate", new Vector4(18, 12, 18, 12) },
                { "ui_ribbon_tab", new Vector4(16, 12, 16, 12) },
            };

            var dict = new Dictionary<string, Sprite>();
            if (!Directory.Exists(BrassUiDir))
                return dict;

            string[] files = Directory.GetFiles(BrassUiDir, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                string key = Path.GetFileNameWithoutExtension(assetPath);
                Vector4 border = borders.TryGetValue(key, out Vector4 b) ? b : Vector4.zero;
                ConfigureSpriteImporter(assetPath, border);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    dict[key] = sprite;
            }
            return dict;
        }

        private static Dictionary<string, Sprite> ImportAndLoadIconSprites()
        {
            var dict = new Dictionary<string, Sprite>();
            if (!Directory.Exists(IconsUiDir))
                return dict;

            string[] files = Directory.GetFiles(IconsUiDir, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                ConfigureSpriteImporter(assetPath, Vector4.zero);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    dict[Path.GetFileNameWithoutExtension(assetPath)] = sprite;
            }
            return dict;
        }

        private static Dictionary<string, Sprite> ImportAndLoadDrinkSprites()
        {
            var dict = new Dictionary<string, Sprite>();
            if (!Directory.Exists(DrinksUiDir))
                return dict;

            string[] files = Directory.GetFiles(DrinksUiDir, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                ConfigureSpriteImporter(assetPath, Vector4.zero);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    dict[Path.GetFileNameWithoutExtension(assetPath)] = sprite;
            }
            return dict;
        }

        private static Sprite GetBrass(string key)
        {
            return _brassSprites != null && _brassSprites.TryGetValue(key, out Sprite s) && s != null ? s : _whiteSprite;
        }

        private static Sprite GetIcon(string key)
        {
            return _iconSprites != null && _iconSprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        private static Sprite GetDrink(string key)
        {
            return _drinkSprites != null && _drinkSprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        private static Sprite GetProp(string key)
        {
            return _propSprites != null && _propSprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        private static Sprite GetExterior(string key)
        {
            return _exteriorSprites != null && _exteriorSprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        private static void ConfigureSpriteImporter(string assetPath, Vector4 border = default)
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
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }
            if (importer.spriteBorder != border)
            {
                importer.spriteBorder = border;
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
                asset.icon = ResolveIngredientIcon(id, cat);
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

        private static Sprite ResolveIngredientIcon(string id, IngredientCategory cat)
        {
            switch (id)
            {
                case "base_espresso": return GetIcon("ico_espresso");
                case "base_filter": return GetIcon("ico_filter");
                case "base_black_tea": return GetIcon("ico_black_tea");
                case "base_green_tea": return GetIcon("ico_green_tea");
                case "base_cocoa": return GetIcon("ico_cocoa");
                case "liq_water": return GetIcon("ico_water");
                case "liq_milk": return GetIcon("ico_milk");
                case "liq_foam": return GetIcon("ico_foam");
                case "liq_oat_milk": return GetIcon("ico_oat_milk");
                case "liq_cream": return GetIcon("ico_cream");
                case "addin_cinnamon": return GetIcon("ico_cinnamon");
                case "addin_vanilla": return GetIcon("ico_vanilla");
                case "addin_honey": return GetIcon("ico_honey");
                case "addin_caramel": return GetIcon("ico_caramel");
                case "addin_cardamom": return GetIcon("ico_cardamom");
                case "addin_ginger": return GetIcon("ico_ginger");
                case "addin_mint": return GetIcon("ico_mint");
                case "addin_citrus": return GetIcon("ico_citrus");
                case "pastry_croissant": return GetIcon("ico_pastry");
                case "pastry_cinnamon_bun": return GetIcon("ico_cinnamon_bun") ?? GetIcon("ico_pastry");
                case "pastry_lemon_cake": return GetIcon("ico_lemon_cake") ?? GetIcon("ico_pastry");
                default: return cat == IngredientCategory.Pastry ? GetIcon("ico_pastry") : GetIcon("ico_espresso");
            }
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
                r.cupSprite = ResolveRecipeDrinkSprite(id, baseId, liqId, ice);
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

        private static Sprite ResolveRecipeDrinkSprite(string recipeId, string baseId, string liqId, bool requiresIce)
        {
            if (baseId == "base_cocoa")
                return GetDrink("drink_cocoa");

            if (baseId == "base_black_tea" || baseId == "base_green_tea")
            {
                if (requiresIce) return GetDrink("drink_iced_tea");
                return baseId == "base_green_tea" ? GetDrink("drink_green_tea") : GetDrink("drink_black_tea");
            }

            if (requiresIce)
                return GetDrink("drink_iced_coffee");

            if (recipeId.Contains("raf") || liqId == "liq_cream")
                return GetDrink("drink_raf");

            if (recipeId.Contains("cappuccino") || liqId == "liq_foam")
                return GetDrink("drink_cappuccino");

            if (recipeId.Contains("latte") || liqId == "liq_milk" || liqId == "liq_oat_milk")
                return GetDrink("drink_latte");

            if (recipeId == "rec_espresso")
                return GetDrink("drink_espresso");

            return GetDrink("drink_americano");
        }

        #endregion

        #region Customers (6 Story + 12 Generic)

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

            // 12 Diverse Illustrated Generic Passengers
            generic.Add(BuildCustomer("gen_photographer", "Лена", "Ночной фотограф", false, PatienceType.Relaxed, new Color(0.72f, 0.60f, 0.44f), "char_gen_photographer", null));
            generic.Add(BuildCustomer("gen_conductor", "Аркадий", "Проводник скорого", false, PatienceType.Rushed, new Color(0.76f, 0.44f, 0.46f), "char_gen_conductor", null));
            generic.Add(BuildCustomer("gen_courier", "Тимур", "Экспресс-курьер", false, PatienceType.Rushed, new Color(0.86f, 0.58f, 0.28f), "char_gen_courier", null));
            generic.Add(BuildCustomer("gen_grandma", "Нина Ивановна", "Пассажирка с чемоданом", false, PatienceType.Relaxed, new Color(0.66f, 0.54f, 0.62f), "char_gen_grandma", null));
            generic.Add(BuildCustomer("gen_student", "Кирилл", "Студент с рюкзаком", false, PatienceType.Standard, new Color(0.46f, 0.68f, 0.54f), "char_gen_student", null));
            generic.Add(BuildCustomer("gen_traveler", "Оксана", "Командировочная", false, PatienceType.Standard, new Color(0.48f, 0.58f, 0.68f), "char_gen_traveler", null));
            generic.Add(BuildCustomer("gen_violinist", "Софья", "Скрипачка оркестра", false, PatienceType.Relaxed, new Color(0.74f, 0.48f, 0.64f), "char_gen_violinist", null));
            generic.Add(BuildCustomer("gen_doctor", "Игорь", "Врач ночной смены", false, PatienceType.Rushed, new Color(0.38f, 0.66f, 0.68f), "char_gen_doctor", null));
            generic.Add(BuildCustomer("gen_painter", "Виктор", "Художник с этюдником", false, PatienceType.Relaxed, new Color(0.80f, 0.62f, 0.36f), "char_gen_painter", null));
            generic.Add(BuildCustomer("gen_sailor", "Денис", "Речной штурман", false, PatienceType.Standard, new Color(0.36f, 0.54f, 0.78f), "char_gen_sailor", null));
            generic.Add(BuildCustomer("gen_librarian", "Тамара", "Библиотекарь с книгами", false, PatienceType.Relaxed, new Color(0.60f, 0.52f, 0.74f), "char_gen_librarian", null));
            generic.Add(BuildCustomer("gen_stewardess", "Марина", "Бортпроводница на пересадке", false, PatienceType.Rushed, new Color(0.42f, 0.56f, 0.80f), "char_gen_stewardess", null));

            // 14 Expanded Story Regulars -> Total 20 Story Characters
            var expandedStory = NightPlatformGuestCatalog.GetExpandedStoryCustomers();
            for (int i = 0; i < expandedStory.Count; i++)
            {
                var spec = expandedStory[i];
                story.Add(BuildCustomer(
                    spec.id,
                    spec.displayName,
                    spec.roleSubtitle,
                    true,
                    spec.defaultPatienceType,
                    spec.accentColor,
                    spec.artKey,
                    spec.BuildDialogueStages(recMap)));
            }

            // 68 Expanded Generic Passengers -> Total 80 Unique Generic Passengers (100 Guests Total!)
            var expandedGenerics = NightPlatformGuestCatalog.GetExpandedGenericCustomers();
            for (int i = 0; i < expandedGenerics.Count; i++)
            {
                var spec = expandedGenerics[i];
                generic.Add(BuildCustomer(
                    spec.id,
                    spec.displayName,
                    spec.roleSubtitle,
                    false,
                    spec.defaultPatienceType,
                    spec.accentColor,
                    spec.artKey,
                    null));
            }

            return (story, generic);
        }

        #endregion

        #region Upgrades (Rebalanced 10-14 Night Economy + Story-Only Rewards)

        private static List<UpgradeSO> GenerateUpgrades()
        {
            var list = new List<UpgradeSO>();

            void Add(
                string id,
                string name,
                string desc,
                UpgradeType type,
                int cost,
                string targetId,
                float tipBonus = 0f,
                float sweetBonus = 0f,
                bool storyOnly = false,
                float patienceBonus = 0f,
                float brewSpeed = 0f)
            {
                string path = $"{UpgradesDir}/Upg_{id}.asset";
                var u = CreateOrLoadAsset<UpgradeSO>(path);
                u.id = id;
                u.displayName = name;
                u.description = desc;
                u.type = type;
                u.cost = cost;
                u.targetId = targetId;
                u.icon = ResolveUpgradeIcon(id, targetId);
                u.tipBonusPercent = tipBonus;
                u.brewSweetSpotBonus = sweetBonus;
                u.patienceBonusPercent = patienceBonus;
                u.brewSpeedBonus = brewSpeed;
                u.isStoryOnly = storyOnly;
                EditorUtility.SetDirty(u);
                list.Add(u);
            }

            // Tier 1: Ingredient unlocks (320 - 580 ₽, meaningful across Nights 1-6)
            Add("upg_ing_green_tea", "Листовой зелёный чай", "Открывает базу «Зелёный чай».", UpgradeType.Ingredient, 320, "base_green_tea");
            Add("upg_ing_filter", "Воронка для фильтр-кофе", "Открывает базу «Фильтр-кофе».", UpgradeType.Ingredient, 350, "base_filter");
            Add("upg_ing_ice", "Лёд и холодные стаканы", "Открывает переключатель льда для айс-латте, айс-рафа и холодного чая.", UpgradeType.Ingredient, 380, "ice");
            Add("upg_ing_mint", "Свежая мята", "Открывает освежающую добавку «Мята».", UpgradeType.Ingredient, 420, "addin_mint");
            Add("upg_ing_caramel", "Карамельный сироп", "Открывает добавку «Карамель».", UpgradeType.Ingredient, 440, "addin_caramel");
            Add("upg_ing_oat_milk", "Овсяное молоко", "Открывает нежное растительное молоко.", UpgradeType.Ingredient, 460, "liq_oat_milk");
            Add("upg_ing_citrus", "Апельсиновая цедра", "Открывает ароматную добавку «Апельсиновая цедра».", UpgradeType.Ingredient, 490, "addin_citrus");
            Add("upg_ing_cardamom", "Молотый кардамон", "Открывает пряную добавку «Кардамон».", UpgradeType.Ingredient, 520, "addin_cardamom");
            Add("upg_ing_ginger", "Корень имбиря", "Открывает согревающую добавку «Имбирь».", UpgradeType.Ingredient, 540, "addin_ginger");
            Add("upg_ing_cream", "Сливки для рафа", "Открывает сливки — основу фирменных рафов.", UpgradeType.Ingredient, 580, "liq_cream");

            // Tier 2 & 3: Equipment (780 - 2,200 ₽, visible 2D props on counter!)
            Add("equip_steamer_mk2", "Паровик Mk2", "Медный паровик делает пенку ровнее и расширяет золотую зону.", UpgradeType.Equipment, 780, "steamer_mk2", 0.04f, 0.08f);
            Add("equip_grinder_mk2", "Кофемолка Mk2", "Латунная кофемолка расширяет золотую зону пролива эспрессо.", UpgradeType.Equipment, 850, "grinder_mk2", 0f, 0.14f);
            Add("equip_vinyl_player", "Виниловый проигрыватель", "Появляется на стойке, крутит пластинки и успокаивает очередь.", UpgradeType.Equipment, 1100, "vinyl_player", 0.05f, 0f, false, 0.08f);
            Add("equip_pastry_case", "Витрина с выпечкой", "Стеклянный колпак с круассанами, булочками и кексами (+бонус к чеку).", UpgradeType.Equipment, 1250, "pastry_case", 0.05f, 0f);
            Add("equip_double_portafilter", "Двойной холдер эспрессо", "Профессиональный рожок заметно ускоряет пролив и расширяет зону.", UpgradeType.Equipment, 2200, "double_portafilter", 0.04f, 0.10f, false, 0f, 0.25f);

            // Tier 2 & 3: Cozy Seating & Café Decor (580 - 1,650 ₽, every item has an illustrated 2D prop in the hall!)
            Add("decor_fairy_lights", "Тёплая гирлянда", "Тёплые лампы Эдисона вдоль панорамных арок.", UpgradeType.Decor, 580, "decor_fairy_lights", 0.05f);
            Add("decor_plants", "Растения на подоконнике", "Живая зелень в керамических горшках у окна.", UpgradeType.Decor, 640, "decor_plants", 0.05f, 0f, false, 0.05f);
            Add("decor_bookshelf", "Полка с книгами и газетами", "Гости листают журналы и спокойнее ждут заказ.", UpgradeType.Decor, 720, "decor_bookshelf", 0.04f, 0f, false, 0.15f);
            Add("decor_curtains", "Бархатные шторы", "Тяжёлые бордовые портьеры по краям окна защищают от сквозняка.", UpgradeType.Decor, 760, "decor_curtains", 0.05f, 0f, false, 0.06f);
            Add("decor_chalkboard_menu", "Меловая доска «Меню ночи»", "Красивая вывеска с хитами вечера повышает чаевые.", UpgradeType.Decor, 820, "decor_chalkboard_menu", 0.08f);
            Add("decor_bar_stools", "Барные стулья у стойки", "Удобные кожаные стулья — гости охотнее и дольше ждут напиток.", UpgradeType.Decor, 950, "decor_bar_stools", 0.04f, 0f, false, 0.18f);
            Add("decor_heater_lamp", "Тёплый латунный обогреватель", "Согревает зал в непогоду и продлевает терпение пассажиров.", UpgradeType.Decor, 1150, "decor_heater_lamp", 0.06f, 0f, false, 0.14f);
            Add("decor_neon_sign", "Неоновая вывеска «КОФЕ 24/7»", "Тёплое неоновое свечение, заметное прямо с перрона.", UpgradeType.Decor, 1350, "decor_neon_sign", 0.07f);
            Add("decor_cafe_tables", "Уютные столики у окна", "Дубовые столики со свечами — пассажиры устраиваются с комфортом и почти не спешат.", UpgradeType.Decor, 1650, "decor_cafe_tables", 0.06f, 0f, false, 0.25f);

            // Vinyl Music Collection (520 - 840 ₽)
            Add("music_midnight_jazz", "Пластинка «Полночный джаз»", "Спокойный ночной джаз для тёплой атмосферы.", UpgradeType.Music, 520, "music_midnight_jazz", 0.03f, 0f, false, 0.05f);
            Add("music_rainy_lofi", "Пластинка «Дождливый лоу-фай»", "Мягкий винил с тёплым родесом под шум дождя.", UpgradeType.Music, 680, "music_rainy_lofi", 0.04f, 0f, false, 0.08f);
            Add("music_station_waltz", "Пластинка «Ночной вальс вокзала»", "Ностальгический камерный вальс для долгих бесед у стойки.", UpgradeType.Music, 840, "music_station_waltz", 0.05f, 0f, false, 0.10f);

            // Story-Only Rewards (NEVER sold in shop!)
            Add("reward_station_cat", "Станционный кот Рыжик", "Подарок Веры Павловны в 5-ю ночь. Живёт на подоконнике и мурчит, если погладить.", UpgradeType.Decor, 0, "reward_station_cat", 0.05f, 0f, true, 0.08f);
            Add("reward_vinyl_ilya", "Авторская пластинка Ильи", "Подарок уличного музыканта на 3-й встрече.", UpgradeType.Music, 0, "reward_vinyl_ilya", 0.04f, 0f, true, 0.06f);

            return list;
        }

        private static Sprite ResolveUpgradeIcon(string id, string targetId)
        {
            // Ingredient unlocks share the exact same realistic icons as the counter spice shelf
            switch (targetId)
            {
                case "ice": return GetIcon("ico_ice");
                case "base_filter": return GetIcon("ico_filter");
                case "base_green_tea": return GetIcon("ico_green_tea");
                case "liq_oat_milk": return GetIcon("ico_oat_milk");
                case "liq_cream": return GetIcon("ico_cream");
                case "addin_caramel": return GetIcon("ico_caramel");
                case "addin_cardamom": return GetIcon("ico_cardamom");
                case "addin_ginger": return GetIcon("ico_ginger");
                case "addin_mint": return GetIcon("ico_mint");
                case "addin_citrus": return GetIcon("ico_citrus");
            }

            switch (id)
            {
                case "equip_grinder_mk2": return GetIcon("ico_upg_grinder");
                case "equip_steamer_mk2": return GetIcon("ico_upg_steamer");
                case "equip_pastry_case": return GetIcon("ico_upg_pastry_case") ?? GetIcon("ico_pastry");
                case "equip_vinyl_player": return GetIcon("ico_upg_vinyl");
                case "equip_double_portafilter": return GetIcon("ico_upg_double_portafilter") ?? GetIcon("ico_upg_grinder");
                case "music_midnight_jazz": return GetIcon("ico_upg_vinyl");
                case "music_rainy_lofi": return GetIcon("ico_upg_vinyl_lofi") ?? GetIcon("ico_upg_vinyl");
                case "music_station_waltz": return GetIcon("ico_upg_vinyl_waltz") ?? GetIcon("ico_upg_vinyl");
                case "reward_vinyl_ilya": return GetIcon("ico_upg_vinyl");
                case "decor_fairy_lights": return GetIcon("ico_upg_lights");
                case "decor_plants": return GetIcon("ico_upg_plants");
                case "decor_neon_sign": return GetIcon("ico_upg_neon");
                case "decor_curtains": return GetIcon("ico_upg_curtains");
                case "decor_bar_stools": return GetIcon("ico_upg_stools");
                case "decor_cafe_tables": return GetIcon("ico_upg_tables");
                case "decor_bookshelf": return GetIcon("ico_upg_bookshelf");
                case "decor_heater_lamp": return GetIcon("ico_upg_heater");
                case "decor_chalkboard_menu": return GetIcon("ico_upg_chalkboard");
                case "reward_station_cat": return GetIcon("ico_star");
                default: return GetIcon("ico_shop");
            }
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
            // All 20 story regulars visit across Nights 1..12 alongside lively 2-3 guest train waves.
            // Vera reaches stage 2 on Night 5 -> grants Station Cat!
            // Ilya reaches stage 2 on Night 7 -> grants Ilya's Vinyl!
            Add(1, "Первая смена", WeatherType.Rain, NightEventType.None,
                "Мелкий дождь за окном. Знакомство со стойкой, первыми завсегдатаями и потоком пассажиров.",
                new[] { 22.4f, 23.8f, 25.4f, 27.1f }, 4, 34f, "cust_matvey", "cust_vera", "cust_story_07");

            Add(2, "Звёздный перегон", WeatherType.Clear, NightEventType.None,
                "Ясное холодное небо. Ждём ночную студентку, программиста и оперную певицу.",
                new[] { 22.5f, 23.9f, 25.5f, 27.2f }, 5, 35f, "cust_alina", "cust_daniil", "cust_story_08", "cust_story_09");

            Add(3, "Ночной ливень", WeatherType.Rain, NightEventType.DelayedExpress,
                "Скорый №14 задерживается — в зале будет много неспешных гостей.",
                new[] { 22.4f, 23.8f, 25.3f, 27.0f }, 5, 36f, "cust_ilya", "cust_stranger", "cust_story_10", "cust_story_11");

            Add(4, "Туман над путями", WeatherType.Fog, NightEventType.None,
                "Густой туман укрыл перрон. Огни кофейни служат ориентиром для поездов и ночного трамвая.",
                new[] { 22.5f, 24.0f, 25.6f, 27.3f }, 5, 36f, "cust_matvey", "cust_vera", "cust_story_12", "cust_story_13");

            Add(5, "Тёплый подоконник", WeatherType.Rain, NightEventType.None,
                "Промозглый дождь. Вера Павловна обещала привести необычного пушистого гостя!",
                new[] { 22.5f, 23.9f, 25.5f, 27.1f }, 5, 36f, "cust_vera", "cust_alina", "cust_story_14", "cust_story_15");

            Add(6, "Час пик электричек", WeatherType.Clear, NightEventType.RushHour,
                "Много пересадок и торопливых пассажиров — быстрая подача принесёт щедрые чаевые.",
                new[] { 22.3f, 23.6f, 25.0f, 26.5f, 27.6f }, 6, 36f, "cust_daniil", "cust_ilya", "cust_story_16", "cust_story_17");

            Add(7, "Первый снегопад", WeatherType.Snowstorm, NightEventType.QuietSnowfall,
                "За окном кружит снег. Идеальный вечер для тёплой музыки и пряных напитков.",
                new[] { 22.5f, 24.0f, 25.7f, 27.2f }, 6, 36f, "cust_ilya", "cust_stranger", "cust_story_18", "cust_story_19");

            Add(8, "Поздний экспресс", WeatherType.Fog, NightEventType.DelayedExpress,
                "Туман задержал составы — у гостей есть время поговорить по душам.",
                new[] { 22.4f, 23.9f, 25.5f, 27.1f }, 6, 36f, "cust_matvey", "cust_daniil", "cust_story_20", "cust_story_07");

            Add(9, "Морозная ясность", WeatherType.Clear, NightEventType.RushHour,
                "Оживлённая ночь перед выходными. Алина готовится к защите диплома.",
                new[] { 22.3f, 23.7f, 25.1f, 26.7f }, 6, 36f, "cust_alina", "cust_vera", "cust_story_08", "cust_story_12");

            Add(10, "Осенняя оттепель", WeatherType.Rain, NightEventType.DelayedExpress,
                "Дождь стучит по стеклу. Старые воспоминания вокзала оживают за стойкой.",
                new[] { 22.5f, 24.0f, 25.6f, 27.2f }, 6, 36f, "cust_stranger", "cust_ilya", "cust_story_14", "cust_story_18");

            Add(11, "Прощальный рейс", WeatherType.Fog, NightEventType.None,
                "Тихая туманная ночь. Матвей и Даниил заходят уже совсем без спешки.",
                new[] { 22.6f, 24.2f, 25.8f, 27.3f }, 6, 36f, "cust_matvey", "cust_daniil", "cust_story_16", "cust_story_20");

            Add(12, "Огни двенадцатой ночи", WeatherType.Snowstorm, NightEventType.QuietSnowfall,
                "Финальная ночь истории. Снег за окном и тёплый финал всех судеб перрона.",
                new[] { 22.4f, 23.9f, 25.6f, 27.2f }, 7, 38f, "cust_alina", "cust_stranger", "cust_story_09", "cust_story_15");

            return nights;
        }

        #endregion

        #region Scene 1: MainMenu.unity

        private static void BuildMainMenuScene(string scenePath, Dictionary<string, Sprite> artSprites)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            artSprites = ImportAndLoadGeneratedArt();
            _brassSprites = ImportAndLoadBrassUiSprites();
            _iconSprites = ImportAndLoadIconSprites();
            _drinkSprites = ImportAndLoadDrinkSprites();
            _propSprites = ImportSpriteFolder(PropsArtDir);
            _exteriorSprites = ImportSpriteFolder(ExteriorArtDir);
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

            // Cozy subtle rain particles visible over the night window
            var rainPs = CreateWeatherParticles(null, "MenuRainParticles", true);
            var rainMain = rainPs.main;
            rainMain.playOnAwake = true;

            // EventSystem (New Input System)
            CreateEventSystem();

            // Global UI Hover & Click Tick Sound Feedback (Main Menu)
            CreateUiSoundFeedbackManager();

            // Canvas
            var canvas = CreateResponsiveCanvas("MainMenuCanvas");

            // Animated Night Railway Window Backdrop behind the transparent arched window frame!
            var menuSky = CreateImage(canvas.transform, "MenuNightSky", new Color(0.05f, 0.09f, 0.20f, 1f), _whiteSprite);
            menuSky.raycastTarget = false;
            StretchFull(menuSky.rectTransform);

            Sprite menuPlatSp = GetExterior("ext_platform_layer");
            if (menuPlatSp != null)
            {
                var menuPlat = CreateImage(canvas.transform, "MenuPlatformLayer", Color.white, menuPlatSp);
                menuPlat.raycastTarget = false;
                menuPlat.preserveAspect = false;
                menuPlat.rectTransform.anchorMin = new Vector2(0f, 0.56f);
                menuPlat.rectTransform.anchorMax = new Vector2(1f, 0.96f);
                menuPlat.rectTransform.offsetMin = Vector2.zero;
                menuPlat.rectTransform.offsetMax = Vector2.zero;
            }

            // Gliding vintage night express train visible through the arched windows on the Main Menu!
            var menuTrain = CreateImage(canvas.transform, "MenuExpressTrain", Color.white, GetExterior("ext_train_express") ?? _whiteSprite);
            menuTrain.raycastTarget = false;
            menuTrain.preserveAspect = true;
            menuTrain.rectTransform.anchorMin = new Vector2(0.5f, 0.72f);
            menuTrain.rectTransform.anchorMax = new Vector2(0.5f, 0.72f);
            menuTrain.rectTransform.sizeDelta = new Vector2(1520f, 185f);
            menuTrain.rectTransform.anchoredPosition = new Vector2(-1450f, 0f);

            // Soft diagonal UI rain streaks sliding behind the glass
            var menuRainStreaks = new List<RectTransform>();
            var menuRainRng = new System.Random(1912);
            for (int i = 0; i < 22; i++)
            {
                var drop = CreateImage(canvas.transform, $"MenuRainStreak_{i}", new Color(0.76f, 0.86f, 0.98f, 0.34f), _whiteSprite);
                drop.raycastTarget = false;
                drop.rectTransform.anchorMin = new Vector2(0.5f, 0.76f);
                drop.rectTransform.anchorMax = new Vector2(0.5f, 0.76f);
                drop.rectTransform.sizeDelta = new Vector2(2.4f, (float)(menuRainRng.NextDouble() * 34 + 26));
                drop.rectTransform.anchoredPosition = new Vector2((float)(menuRainRng.NextDouble() * 1900 - 950), (float)(menuRainRng.NextDouble() * 440 - 220));
                drop.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
                menuRainStreaks.Add(drop.rectTransform);
            }

            // Full-bleed panoramic vintage arched railway window frame (transparent glass panes reveal the live night station!)
            Sprite bgSp = GetExterior("bg_cafe_interior_frame")
                ?? (artSprites.TryGetValue("bg_vintage_railway_window", out Sprite vintageBg) && vintageBg != null
                    ? vintageBg
                    : (artSprites.TryGetValue("bg_night_station", out Sprite stationBg) ? stationBg : _whiteSprite));
            var bgImg = CreateImage(canvas.transform, "Background", bgSp != null ? Color.white : ColNightBg, bgSp);
            StretchFull(bgImg.rectTransform);
            bgImg.preserveAspect = false;
            bgImg.raycastTarget = false;

            // Subtle warm lantern breathing glow overlay
            var lampGlow = CreateImage(canvas.transform, "MenuLampGlowOverlay", new Color(1.0f, 0.78f, 0.42f, 0.12f), GetExterior("ext_sunbeam") ?? _whiteSprite);
            lampGlow.raycastTarget = false;
            lampGlow.rectTransform.anchorMin = new Vector2(0.05f, 0.48f);
            lampGlow.rectTransform.anchorMax = new Vector2(0.95f, 0.96f);
            lampGlow.rectTransform.offsetMin = Vector2.zero;
            lampGlow.rectTransform.offsetMax = Vector2.zero;

            // Warm subtle lower counter vignette (keeps upper 50% window wide open!)
            var lowerDim = CreateImage(canvas.transform, "LowerCounterVignette", new Color(0.06f, 0.04f, 0.03f, 0.52f), _whiteSprite);
            lowerDim.raycastTarget = false;
            lowerDim.rectTransform.anchorMin = new Vector2(0f, 0f);
            lowerDim.rectTransform.anchorMax = new Vector2(1f, 0.56f);
            lowerDim.rectTransform.offsetMin = Vector2.zero;
            lowerDim.rectTransform.offsetMax = Vector2.zero;

            // SafeArea container
            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(canvas.transform, false);
            StretchFull(safeGo.GetComponent<RectTransform>());

            // ====== OPEN LEATHER BARISTA JOURNAL (Variant 1: Wax Seal & Coffee Ring) ======
            var cover = CreateImage(safeGo.transform, "JournalCover", Color.white, GetBrass("ui_journal_cover"));
            cover.type = Image.Type.Sliced;
            var coverRt = cover.rectTransform;
            coverRt.anchorMin = new Vector2(0.5f, 0.05f);
            coverRt.anchorMax = new Vector2(0.5f, 0.05f);
            coverRt.pivot = new Vector2(0.5f, 0f);
            coverRt.sizeDelta = new Vector2(1240f, 570f);
            coverRt.anchoredPosition = Vector2.zero;

            // Left Parchment Page (with realistic coffee-cup stain ring!)
            var leftPage = CreateImage(cover.transform, "LeftPage", Color.white, GetBrass("ui_journal_page_left"));
            leftPage.rectTransform.anchorMin = new Vector2(0.025f, 0.055f);
            leftPage.rectTransform.anchorMax = new Vector2(0.498f, 0.945f);
            leftPage.rectTransform.offsetMin = Vector2.zero;
            leftPage.rectTransform.offsetMax = Vector2.zero;

            var leftPad = new GameObject("LeftContent", typeof(RectTransform));
            leftPad.transform.SetParent(leftPage.transform, false);
            StretchFull(leftPad.GetComponent<RectTransform>(), 38f);

            var tagLbl = CreateText(leftPad.transform, "JournalHeader", "СТАНЦИОННЫЙ ЖУРНАЛ", 18, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.UpperLeft);
            tagLbl.rectTransform.anchorMin = new Vector2(0f, 0.88f);
            tagLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            tagLbl.rectTransform.offsetMin = Vector2.zero;
            tagLbl.rectTransform.offsetMax = Vector2.zero;

            var titleLbl = CreateText(leftPad.transform, "Title", "Ночной\nПеррон", 60, FontStyle.Bold, ColInkSepia, TextAnchor.UpperLeft);
            titleLbl.rectTransform.anchorMin = new Vector2(0f, 0.50f);
            titleLbl.rectTransform.anchorMax = new Vector2(1f, 0.88f);
            titleLbl.rectTransform.offsetMin = Vector2.zero;
            titleLbl.rectTransform.offsetMax = Vector2.zero;

            var rule = CreateImage(leftPad.transform, "BrassRule", new Color(0.62f, 0.44f, 0.22f, 0.85f), _whiteSprite);
            rule.rectTransform.anchorMin = new Vector2(0f, 0.47f);
            rule.rectTransform.anchorMax = new Vector2(0.32f, 0.482f);
            rule.rectTransform.offsetMin = Vector2.zero;
            rule.rectTransform.offsetMax = Vector2.zero;

            var quoteLbl = CreateText(leftPad.transform, "Epigraph", "«Тёплый кофе и тихие истории\nмежду ночными поездами.»", 22, FontStyle.Italic, ColInkWarm, TextAnchor.UpperLeft);
            quoteLbl.rectTransform.anchorMin = new Vector2(0f, 0.24f);
            quoteLbl.rectTransform.anchorMax = new Vector2(0.95f, 0.45f);
            quoteLbl.rectTransform.offsetMin = Vector2.zero;
            quoteLbl.rectTransform.offsetMax = Vector2.zero;

            // Red Wax Seal ("22:00") + Save Stamp bottom-left
            var waxSeal = CreateImage(leftPad.transform, "WaxSeal", Color.white, GetBrass("ui_wax_seal"));
            waxSeal.preserveAspect = true;
            waxSeal.rectTransform.anchorMin = new Vector2(0f, 0.01f);
            waxSeal.rectTransform.anchorMax = new Vector2(0.22f, 0.24f);
            waxSeal.rectTransform.offsetMin = Vector2.zero;
            waxSeal.rectTransform.offsetMax = Vector2.zero;
            var sealTxt = CreateText(waxSeal.transform, "SealTime", "22:00", 20, FontStyle.Bold, new Color(0.99f, 0.90f, 0.80f, 1f), TextAnchor.MiddleCenter);
            StretchFull(sealTxt.rectTransform);

            var nightStamp = CreateText(leftPad.transform, "NightStamp", "Первая смена · 22:00", 23, FontStyle.Bold, ColInkSepia, TextAnchor.LowerLeft);
            nightStamp.rectTransform.anchorMin = new Vector2(0.25f, 0.12f);
            nightStamp.rectTransform.anchorMax = new Vector2(0.98f, 0.23f);
            nightStamp.rectTransform.offsetMin = Vector2.zero;
            nightStamp.rectTransform.offsetMax = Vector2.zero;

            var statusText = CreateText(leftPad.transform, "StatusNote", "Добро пожаловать за стойку!", 20, FontStyle.Normal, ColInkWarm, TextAnchor.UpperLeft);
            statusText.rectTransform.anchorMin = new Vector2(0.25f, 0.01f);
            statusText.rectTransform.anchorMax = new Vector2(0.98f, 0.12f);
            statusText.rectTransform.offsetMin = Vector2.zero;
            statusText.rectTransform.offsetMax = Vector2.zero;

            // Right Parchment Page (Flips between Table of Contents & In-Book Settings!)
            var rightPage = CreateImage(cover.transform, "RightPage", Color.white, GetBrass("ui_journal_page_right"));
            rightPage.rectTransform.anchorMin = new Vector2(0.502f, 0.055f);
            rightPage.rectTransform.anchorMax = new Vector2(0.975f, 0.945f);
            rightPage.rectTransform.offsetMin = Vector2.zero;
            rightPage.rectTransform.offsetMax = Vector2.zero;

            // Crimson satin ribbon bookmark draped down center spine
            var ribbon = CreateImage(cover.transform, "RibbonBookmark", Color.white, GetBrass("ui_ribbon_bookmark"));
            ribbon.raycastTarget = false;
            ribbon.preserveAspect = true;
            ribbon.rectTransform.anchorMin = new Vector2(0.478f, 0.72f);
            ribbon.rectTransform.anchorMax = new Vector2(0.522f, 0.99f);
            ribbon.rectTransform.offsetMin = Vector2.zero;
            ribbon.rectTransform.offsetMax = Vector2.zero;

            // --- Right Page A: Menu Table of Contents ---
            var menuPageRoot = new GameObject("MenuPageRoot", typeof(RectTransform), typeof(VerticalLayoutGroup));
            menuPageRoot.transform.SetParent(rightPage.transform, false);
            StretchFull(menuPageRoot.GetComponent<RectTransform>(), 32f);
            var mVlg = menuPageRoot.GetComponent<VerticalLayoutGroup>();
            mVlg.spacing = 10f;
            mVlg.childAlignment = TextAnchor.UpperLeft;
            mVlg.childControlWidth = true;
            mVlg.childControlHeight = true;
            mVlg.childForceExpandWidth = true;
            mVlg.childForceExpandHeight = false;

            var tocHeader = CreateText(menuPageRoot.transform, "TocHeader", "ОГЛАВЛЕНИЕ СМЕНЫ", 18, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(tocHeader.gameObject, 30f);

            var (continueBtn, continueLbl) = CreateJournalEntryButton(menuPageRoot.transform, "ContinueButton", "I.  Продолжить смену  →", 74f, 25, new Color(0.56f, 0.30f, 0.08f, 1f));
            var (newGameBtn, _) = CreateJournalEntryButton(menuPageRoot.transform, "NewGameButton", "II.  Новая история  →", 74f, 24, ColInkSepia);
            var (openSettingsBtn, _) = CreateJournalEntryButton(menuPageRoot.transform, "SettingsButton", "III.  Настройки и звук  ⚙", 70f, 23, ColInkWarm);
            var (quitBtn, _) = CreateJournalEntryButton(menuPageRoot.transform, "QuitButton", "IV.  Закрыть журнал (Выход)  ✕", 66f, 21, new Color(0.46f, 0.24f, 0.20f, 1f));

            // --- Right Page B: In-Book Settings Page ---
            var settingsPageRoot = new GameObject("SettingsPageRoot", typeof(RectTransform), typeof(VerticalLayoutGroup));
            settingsPageRoot.transform.SetParent(rightPage.transform, false);
            StretchFull(settingsPageRoot.GetComponent<RectTransform>(), 32f);
            var sVlg = settingsPageRoot.GetComponent<VerticalLayoutGroup>();
            sVlg.spacing = 18f;
            sVlg.childAlignment = TextAnchor.UpperLeft;
            sVlg.childControlWidth = true;
            sVlg.childControlHeight = true;
            sVlg.childForceExpandWidth = true;
            sVlg.childForceExpandHeight = false;

            var setTopRow = new GameObject("SettingsHeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            setTopRow.transform.SetParent(settingsPageRoot.transform, false);
            SetLayoutHeight(setTopRow, 56f);
            var stHlg = setTopRow.GetComponent<HorizontalLayoutGroup>();
            stHlg.childControlWidth = true;
            stHlg.childControlHeight = true;
            stHlg.childForceExpandWidth = false;

            var setTitle = CreateText(setTopRow.transform, "SetTitle", "НАСТРОЙКИ", 22, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            setTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var (backBtn, _) = CreateJournalEntryButton(setTopRow.transform, "BackFromSettingsBtn", "← Назад", 52f, 21, new Color(0.56f, 0.30f, 0.08f, 1f));
            backBtn.GetComponent<LayoutElement>().minWidth = 140f;

            var simplifiedToggle = CreateToggle(settingsPageRoot.transform, "SimplifiedBrewToggle", "Упрощённая варка (1 тап)", 60f, ColInkSepia);

            var volTitleRow = new GameObject("VolTitleRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            volTitleRow.transform.SetParent(settingsPageRoot.transform, false);
            SetLayoutHeight(volTitleRow, 34f);
            var vtHlg = volTitleRow.GetComponent<HorizontalLayoutGroup>();
            vtHlg.childControlWidth = true;
            vtHlg.childControlHeight = true;
            var volLbl = CreateText(volTitleRow.transform, "Label", "Громкость звука", 22, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
            volLbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var volPctTxt = CreateText(volTitleRow.transform, "VolPct", "85%", 22, FontStyle.Bold, ColInkWarm, TextAnchor.MiddleRight);
            volPctTxt.gameObject.AddComponent<LayoutElement>().minWidth = 76f;

            var volSlider = CreateSlider(settingsPageRoot.transform, "VolumeSlider");
            SetLayoutHeight(volSlider.gameObject, 44f);

            var setNote = CreateText(settingsPageRoot.transform, "SettingsNote", "Все изменения сохраняются в журнал автоматически.", 18, FontStyle.Italic, ColInkWarm, TextAnchor.UpperLeft);
            SetLayoutHeight(setNote.gameObject, 56f);

            settingsPageRoot.SetActive(false);

            // Attach & wire MainMenuJournalAnimator (cozy journal entrance, wax seal stamp, ribbon sway, page flip, rain & train!)
            var coverCg = cover.gameObject.AddComponent<CanvasGroup>();
            var journalAnim = cover.gameObject.AddComponent<MainMenuJournalAnimator>();
            var jSo = new SerializedObject(journalAnim);
            jSo.FindProperty("journalCoverRect").objectReferenceValue = coverRt;
            jSo.FindProperty("journalCanvasGroup").objectReferenceValue = coverCg;
            jSo.FindProperty("waxSealRect").objectReferenceValue = waxSeal.rectTransform;
            jSo.FindProperty("ribbonBookmarkRect").objectReferenceValue = ribbon.rectTransform;
            jSo.FindProperty("rightPageRect").objectReferenceValue = rightPage.rectTransform;
            jSo.FindProperty("lampGlowOverlay").objectReferenceValue = lampGlow;
            AssignObjectList(jSo.FindProperty("menuRainStreaks"), menuRainStreaks);
            jSo.FindProperty("menuTrainRect").objectReferenceValue = menuTrain.rectTransform;
            jSo.ApplyModifiedPropertiesWithoutUndo();

            // Wire MainMenuController
            var ctrlGo = new GameObject("MainMenuController", typeof(MainMenuController));
            var ctrl = ctrlGo.GetComponent<MainMenuController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("continueButton").objectReferenceValue = continueBtn;
            so.FindProperty("continueButtonLabel").objectReferenceValue = continueLbl;
            so.FindProperty("newGameButton").objectReferenceValue = newGameBtn;
            so.FindProperty("quitButton").objectReferenceValue = quitBtn;
            so.FindProperty("menuPageRoot").objectReferenceValue = menuPageRoot;
            so.FindProperty("settingsPageRoot").objectReferenceValue = settingsPageRoot;
            so.FindProperty("openSettingsButton").objectReferenceValue = openSettingsBtn;
            so.FindProperty("backFromSettingsButton").objectReferenceValue = backBtn;
            so.FindProperty("nightStampText").objectReferenceValue = nightStamp;
            so.FindProperty("volumePercentText").objectReferenceValue = volPctTxt;
            so.FindProperty("simplifiedBrewToggle").objectReferenceValue = simplifiedToggle;
            so.FindProperty("masterVolumeSlider").objectReferenceValue = volSlider;
            so.FindProperty("statusNoteText").objectReferenceValue = statusText;
            so.FindProperty("cafeSceneName").stringValue = "Cafe";
            so.FindProperty("journalAnimator").objectReferenceValue = journalAnim;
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
            _brassSprites = ImportAndLoadBrassUiSprites();
            _iconSprites = ImportAndLoadIconSprites();
            _drinkSprites = ImportAndLoadDrinkSprites();
            _propSprites = ImportSpriteFolder(PropsArtDir);
            _exteriorSprites = ImportSpriteFolder(ExteriorArtDir);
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

            // 4. Audio Controller (wired with all 40 WAV assets via AudioClipBindings)
            var audioGo = new GameObject("AudioAtmosphereController", typeof(AudioAtmosphereController));
            var musicSrc = CreateAudioSource(audioGo.transform, "MusicSource", true);
            var ambientSrc = CreateAudioSource(audioGo.transform, "WeatherAmbientSource", true);
            var sfxSrc = CreateAudioSource(audioGo.transform, "SfxSource", false);
            var audioCtrl = audioGo.GetComponent<AudioAtmosphereController>();
            var audioSo = new SerializedObject(audioCtrl);
            audioSo.FindProperty("musicSource").objectReferenceValue = musicSrc;
            audioSo.FindProperty("weatherAmbientSource").objectReferenceValue = ambientSrc;
            audioSo.FindProperty("sfxSource").objectReferenceValue = sfxSrc;
            foreach (var binding in AudioAtmosphereController.AudioClipBindings)
            {
                var prop = audioSo.FindProperty(binding.FieldName);
                if (prop != null)
                {
                    prop.objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/" + binding.RelativePath);
                }
            }
            audioSo.ApplyModifiedPropertiesWithoutUndo();

            // 5. EventSystem
            CreateEventSystem();

            // 5B. Global UI Hover & Click Tick Sound Feedback (Cafe Scene — all menus, tabs, shelves, modals!)
            CreateUiSoundFeedbackManager();

            // 6. Responsive Canvas (1920x1080 Expand)
            var canvas = CreateResponsiveCanvas("CafeCanvas");

            // 6A. Full-Bleed Atmospheric Backdrop (Animated Exterior Street & Platform BEHIND Cutout Arched Window!)
            var backdropRoot = new GameObject("FullBleedBackdrop", typeof(RectTransform));
            backdropRoot.transform.SetParent(canvas.transform, false);
            StretchFull(backdropRoot.GetComponent<RectTransform>());

            // Layer 1 (BEHIND GLASS): Animated Living Exterior Station Street (Sky/Dawn, Stars, Clouds, Platform, Express Train, Pedestrians, Rain/Snow/Mist, Sunbeams)
            var animatedWindowView = BuildAnimatedExteriorWindow(backdropRoot.transform);

            // Exterior-only sky tint & station fog strictly BEHIND the cutout café windows (NEVER inside the building!)
            var windowTint = CreateImage(backdropRoot.transform, "WindowTintOverlay", new Color(0.08f, 0.14f, 0.24f, 0.10f), _whiteSprite);
            windowTint.raycastTarget = false;
            windowTint.rectTransform.anchorMin = new Vector2(0f, 0.62f);
            windowTint.rectTransform.anchorMax = new Vector2(1f, 0.94f);
            windowTint.rectTransform.offsetMin = Vector2.zero;
            windowTint.rectTransform.offsetMax = Vector2.zero;

            var fogOverlay = CreateImage(backdropRoot.transform, "FogOverlay", new Color(0.76f, 0.82f, 0.88f, 0.26f), _whiteSprite);
            fogOverlay.raycastTarget = false;
            fogOverlay.rectTransform.anchorMin = new Vector2(0f, 0.62f);
            fogOverlay.rectTransform.anchorMax = new Vector2(1f, 0.94f);
            fogOverlay.rectTransform.offsetMin = Vector2.zero;
            fogOverlay.rectTransform.offsetMax = Vector2.zero;
            fogOverlay.gameObject.SetActive(false);

            // Layer 2 (INTERIOR FRAME): Seamless Café Interior with Cutout Transparent Glass Panes!
            Sprite cafeRoomSp = GetExterior("bg_cafe_interior_frame")
                ?? (artSprites.TryGetValue("bg_cafe_unified", out Sprite unifiedBg) && unifiedBg != null
                    ? unifiedBg
                    : (artSprites.TryGetValue("bg_vintage_railway_window", out Sprite vintageWin) && vintageWin != null
                        ? vintageWin
                        : (artSprites.TryGetValue("bg_night_station", out Sprite wSp) ? wSp : _whiteSprite)));
            var windowBg = CreateImage(backdropRoot.transform, "CafeRoomBackground", cafeRoomSp != _whiteSprite ? Color.white : new Color(0.08f, 0.13f, 0.24f, 1f), cafeRoomSp);
            StretchFull(windowBg.rectTransform);
            windowBg.preserveAspect = false;
            windowBg.raycastTarget = false;

            // Connect subtle train micro-rumble to interior room frame
            var awShakeSo = new SerializedObject(animatedWindowView);
            awShakeSo.FindProperty("cafeFrameShakeTarget").objectReferenceValue = windowBg.rectTransform;
            awShakeSo.ApplyModifiedPropertiesWithoutUndo();

            // Transparent dummy CounterBackground so NightAtmosphereView serialized refs stay 100% valid
            var counterBg = CreateImage(backdropRoot.transform, "CounterBackground", Color.clear, _whiteSprite);
            counterBg.raycastTarget = false;
            StretchFull(counterBg.rectTransform);
            counterBg.gameObject.SetActive(false);

            // Layer 3: Real Illustrated 2D Café Decor & Equipment Props (Option 2 High Diorama — Herringbone Hall!)
            var decorRoot = new GameObject("DecorSlots", typeof(RectTransform));
            decorRoot.transform.SetParent(backdropRoot.transform, false);
            StretchFull(decorRoot.GetComponent<RectTransform>());

            // Window & Wall-Mounted Props (raised mahogany arches & pillars)
            var curtainsLeftImg = CreateDecorPropVisual(decorRoot.transform, "CurtainsLeftVisual", GetProp("prop_curtains_left"), new Vector2(0.00f, 0.59f), new Vector2(0.085f, 0.90f));
            var curtainsRightImg = CreateDecorPropVisual(decorRoot.transform, "CurtainsRightVisual", GetProp("prop_curtains_right"), new Vector2(0.915f, 0.59f), new Vector2(1.00f, 0.90f));
            var fairyImg = CreateDecorPropVisual(decorRoot.transform, "FairyLightsVisual", GetProp("prop_fairy_lights"), new Vector2(0.04f, 0.835f), new Vector2(0.96f, 0.905f), preserveAspect: false);
            var chalkboardImg = CreateDecorPropVisual(decorRoot.transform, "ChalkboardMenuVisual", GetProp("prop_chalkboard_menu"), new Vector2(0.295f, 0.675f), new Vector2(0.375f, 0.835f));
            var bookshelfImg = CreateDecorPropVisual(decorRoot.transform, "BookshelfVisual", GetProp("prop_bookshelf"), new Vector2(0.625f, 0.675f), new Vector2(0.705f, 0.835f));
            var neonImg = CreateDecorPropVisual(decorRoot.transform, "NeonSignVisual", GetProp("prop_neon_sign"), new Vector2(0.765f, 0.785f), new Vector2(0.90f, 0.865f));

            // Floor-Grounded Hall Furniture (standing solidly on the 33% deep herringbone parquet floor & dual rugs!)
            var plantsImg = CreateDecorPropVisual(decorRoot.transform, "PlantsVisual", GetProp("prop_plants"), new Vector2(0.015f, 0.50f), new Vector2(0.135f, 0.665f));

            // Dual Dining Table Zones (Left + Right cozy oval rugs!) toggled together by CafeTablesVisual
            var cafeTablesRoot = new GameObject("CafeTablesVisual", typeof(RectTransform));
            cafeTablesRoot.transform.SetParent(decorRoot.transform, false);
            StretchFull(cafeTablesRoot.GetComponent<RectTransform>());
            var tablesLeftImg = CreateDecorPropVisual(cafeTablesRoot.transform, "TablesLeftZone", GetProp("prop_cafe_tables"), new Vector2(0.11f, 0.44f), new Vector2(0.42f, 0.665f));
            tablesLeftImg.gameObject.SetActive(true);
            var tablesRightImg = CreateDecorPropVisual(cafeTablesRoot.transform, "TablesRightZone", GetProp("prop_cafe_tables"), new Vector2(0.54f, 0.44f), new Vector2(0.85f, 0.665f));
            tablesRightImg.gameObject.SetActive(true);
            cafeTablesRoot.SetActive(false);

            // 4 Leather & Brass Bar Stools across front of the bar counter toggled together by BarStoolsVisual
            var barStoolsRoot = new GameObject("BarStoolsVisual", typeof(RectTransform));
            barStoolsRoot.transform.SetParent(decorRoot.transform, false);
            StretchFull(barStoolsRoot.GetComponent<RectTransform>());
            var stoolsLeftImg = CreateDecorPropVisual(barStoolsRoot.transform, "BarStoolsLeft", GetProp("prop_bar_stools"), new Vector2(0.18f, 0.265f), new Vector2(0.47f, 0.445f));
            stoolsLeftImg.gameObject.SetActive(true);
            var stoolsRightImg = CreateDecorPropVisual(barStoolsRoot.transform, "BarStoolsRight", GetProp("prop_bar_stools"), new Vector2(0.45f, 0.265f), new Vector2(0.74f, 0.445f));
            stoolsRightImg.gameObject.SetActive(true);
            barStoolsRoot.SetActive(false);

            var heaterImg = CreateDecorPropVisual(decorRoot.transform, "HeaterLampVisual", GetProp("prop_heater_lamp"), new Vector2(0.895f, 0.30f), new Vector2(0.99f, 0.545f));

            // Credenza-Grounded Vinyl Turntable + Separate Continuously Spinning Vinyl Record Disc!
            var vinylImg = CreateDecorPropVisual(decorRoot.transform, "VinylPlayerVisual", GetProp("prop_vinyl_player"), new Vector2(0.825f, 0.595f), new Vector2(0.925f, 0.70f));
            var vinylDiscImg = CreateImage(vinylImg.transform, "VinylSpinningDisc", Color.white, GetProp("prop_vinyl_disc"));
            vinylDiscImg.raycastTarget = false;
            vinylDiscImg.preserveAspect = true;
            vinylDiscImg.rectTransform.anchorMin = new Vector2(0.18f, 0.36f);
            vinylDiscImg.rectTransform.anchorMax = new Vector2(0.66f, 0.88f);
            vinylDiscImg.rectTransform.offsetMin = Vector2.zero;
            vinylDiscImg.rectTransform.offsetMax = Vector2.zero;

            // Countertop-Grounded Equipment Upgrade Props (V5 Variant A: Classic Barista Line — ZERO overlaps!)
            var steamerImg = CreateDecorPropVisual(decorRoot.transform, "SteamerMk2Visual", GetProp("prop_steamer_mk2"), new Vector2(0.006f, 0.060f), new Vector2(0.088f, 0.275f));
            var grinderImg = CreateDecorPropVisual(decorRoot.transform, "GrinderMk2Visual", GetProp("prop_grinder_mk2"), new Vector2(0.206f, 0.085f), new Vector2(0.278f, 0.305f));
            var pastryCaseImg = CreateDecorPropVisual(decorRoot.transform, "PastryCaseVisual", GetProp("prop_pastry_case"), new Vector2(0.548f, 0.292f), new Vector2(0.642f, 0.435f));

            var fairyVisual = fairyImg.gameObject;
            var plantsVisual = plantsImg.gameObject;
            var neonVisual = neonImg.gameObject;
            var curtainsVisual = curtainsLeftImg.gameObject;
            var vinylVisual = vinylImg.gameObject;

            // Interactive Pettable Station Cat (Story Reward — curled up cleanly on the right side of the oak credenza!)
            var catRoot = new GameObject("StationCatRoot", typeof(RectTransform), typeof(Image), typeof(Button));
            catRoot.transform.SetParent(decorRoot.transform, false);
            var catRt = catRoot.GetComponent<RectTransform>();
            catRt.anchorMin = new Vector2(0.910f, 0.60f);
            catRt.anchorMax = new Vector2(0.978f, 0.705f);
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
            atmosSo.FindProperty("animatedWindow").objectReferenceValue = animatedWindowView;
            atmosSo.FindProperty("curtainsRightVisual").objectReferenceValue = curtainsRightImg.gameObject;
            atmosSo.FindProperty("vinylDiscTransform").objectReferenceValue = vinylDiscImg.rectTransform;
            atmosSo.FindProperty("grinderMk2Visual").objectReferenceValue = grinderImg.gameObject;
            atmosSo.FindProperty("steamerMk2Visual").objectReferenceValue = steamerImg.gameObject;
            atmosSo.FindProperty("pastryCaseVisual").objectReferenceValue = pastryCaseImg.gameObject;
            atmosSo.FindProperty("barStoolsVisual").objectReferenceValue = barStoolsRoot;
            atmosSo.FindProperty("cafeTablesVisual").objectReferenceValue = cafeTablesRoot;
            atmosSo.FindProperty("bookshelfVisual").objectReferenceValue = bookshelfImg.gameObject;
            atmosSo.FindProperty("heaterLampVisual").objectReferenceValue = heaterImg.gameObject;
            atmosSo.FindProperty("chalkboardMenuVisual").objectReferenceValue = chalkboardImg.gameObject;
            atmosSo.FindProperty("neonSignGraphic").objectReferenceValue = neonImg;
            atmosSo.FindProperty("fairyLightsGraphic").objectReferenceValue = fairyImg;
            atmosSo.FindProperty("heaterGlowGraphic").objectReferenceValue = heaterImg;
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
            CraftStationView craftView = BuildCraftStationPanel(safeGo.transform, artSprites);
            FloatingFeedbackView floatingFeedback = BuildFloatingFeedbackLayer(safeGo.transform);
            FirstNightTutorialOverlay tutorialOverlay = BuildFirstNightTutorialBanner(safeGo.transform);
            ShopOverlayView shopView = BuildShopOverlay(safeGo.transform);
            RecipeBookOverlayView recipeBookView = BuildRecipeBookOverlay(safeGo.transform);
            LatteArtOverlayView latteArtView = BuildLatteArtOverlay(safeGo.transform);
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
            gSo.FindProperty("latteArtOverlayView").objectReferenceValue = latteArtView;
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
            // Vintage mahogany & brushed-brass top header bar
            var bar = CreateImage(parent, "TopHUD", Color.white, GetBrass("ui_wood_header"));
            bar.type = Image.Type.Sliced;
            bar.rectTransform.anchorMin = new Vector2(0f, 0.895f);
            bar.rectTransform.anchorMax = new Vector2(1f, 1f);
            bar.rectTransform.offsetMin = Vector2.zero;
            bar.rectTransform.offsetMax = Vector2.zero;

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(24, 24, 12, 16);
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // 1. Split-Flap Mechanical Railway Clock (23:40)
            var clockRoot = new GameObject("SplitFlapClockRoot", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement), typeof(SplitFlapClockView));
            clockRoot.transform.SetParent(bar.transform, false);
            var clockLe = clockRoot.GetComponent<LayoutElement>();
            clockLe.minWidth = 228f;
            clockLe.preferredWidth = 228f;
            var clockHlg = clockRoot.GetComponent<HorizontalLayoutGroup>();
            clockHlg.spacing = 4f;
            clockHlg.childAlignment = TextAnchor.MiddleCenter;
            clockHlg.childControlWidth = true;
            clockHlg.childControlHeight = true;

            var digitTexts = new List<Text>();
            var flapTiles = new List<RectTransform>();
            string[] initialDigits = { "2", "2", "0", "0" };
            Text colonTxt = null;
            for (int i = 0; i < 4; i++)
            {
                if (i == 2)
                {
                    colonTxt = CreateText(clockRoot.transform, "Colon", ":", 34, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
                    var colLe = colonTxt.gameObject.AddComponent<LayoutElement>();
                    colLe.minWidth = 14f;
                    colLe.preferredWidth = 14f;
                }
                var tile = CreateImage(clockRoot.transform, $"FlapDigit_{i}", Color.white, GetBrass("ui_splitflap_slot"));
                tile.type = Image.Type.Sliced;
                var tileLe = tile.gameObject.AddComponent<LayoutElement>();
                tileLe.minWidth = 48f;
                tileLe.preferredWidth = 48f;
                var dTxt = CreateText(tile.transform, "Digit", initialDigits[i], 36, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
                StretchFull(dTxt.rectTransform, 2f);
                digitTexts.Add(dTxt);
                flapTiles.Add(tile.rectTransform);
            }
            var splitFlapView = clockRoot.GetComponent<SplitFlapClockView>();
            var sfSo = new SerializedObject(splitFlapView);
            AssignObjectList(sfSo.FindProperty("digitTexts"), digitTexts);
            sfSo.FindProperty("colonText").objectReferenceValue = colonTxt;
            AssignObjectList(sfSo.FindProperty("flapTiles"), flapTiles);
            sfSo.ApplyModifiedPropertiesWithoutUndo();

            // Hidden fallback clockText (so HUDView & integrity checks stay 100% satisfied)
            var hiddenClockTxt = CreateText(clockRoot.transform, "ClockTextFallback", "22:00", 18, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            hiddenClockTxt.gameObject.SetActive(false);

            // 2. Weather Medallion Pill (Icon + Label)
            var weatherPill = CreateBrassPill(bar.transform, "WeatherPill", 172f);
            var weatherIcon = CreateIconInRow(weatherPill.transform, "WeatherIcon", GetIcon("ico_rain"), 40f);
            var weatherTxt = CreateText(weatherPill.transform, "WeatherText", "Дождь", 20, FontStyle.Bold, ColCream, TextAnchor.MiddleLeft);
            weatherTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 3. Night Pill
            var nightPill = CreateBrassPill(bar.transform, "NightPill", 240f);
            var nightTxt = CreateText(nightPill.transform, "NightText", "Ночь 1/12", 21, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            nightTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 4. Star Rating Pill
            var repPill = CreateBrassPill(bar.transform, "ReputationPill", 128f);
            CreateIconInRow(repPill.transform, "StarIcon", GetIcon("ico_star"), 36f);
            var repTxt = CreateText(repPill.transform, "ReputationText", "4.0", 24, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            repTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 5. Coins Pill
            var moneyPill = CreateBrassPill(bar.transform, "MoneyPill", 156f);
            CreateIconInRow(moneyPill.transform, "CoinIcon", GetIcon("ico_coin"), 36f);
            var moneyTxt = CreateText(moneyPill.transform, "MoneyText", "₽ 250", 24, FontStyle.Bold, new Color(0.95f, 0.88f, 0.56f), TextAnchor.MiddleLeft);
            moneyTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 6. Queue Badge Pill
            var queueBadge = CreateBrassPill(bar.transform, "QueueBadge", 155f);
            var queueTxt = CreateText(queueBadge.transform, "QueueText", "У входа: 0", 19, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            queueTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 7. Flexible Event Banner spacer
            var eventTxt = CreateText(bar.transform, "EventBanner", "", 19, FontStyle.Italic, ColAmberSoft, TextAnchor.MiddleLeft);
            eventTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            eventTxt.gameObject.SetActive(false);

            // 8. Ornate Round Brushed-Brass Icon Medallions (Recipe Book, Shop, Pause)
            var recipeBtn = CreateBrassRoundIconButton(bar.transform, "RecipeBookBtn", GetIcon("ico_book"), 84f);
            var shopBtn = CreateBrassRoundIconButton(bar.transform, "ShopBtn", GetIcon("ico_shop"), 84f);
            var pauseBtn = CreateBrassRoundIconButton(bar.transform, "PauseBtn", GetIcon("ico_pause"), 84f);

            var hud = bar.gameObject.AddComponent<HUDView>();
            var so = new SerializedObject(hud);
            so.FindProperty("clockText").objectReferenceValue = hiddenClockTxt;
            so.FindProperty("splitFlapClock").objectReferenceValue = splitFlapView;
            so.FindProperty("nightText").objectReferenceValue = nightTxt;
            so.FindProperty("weatherText").objectReferenceValue = weatherTxt;
            so.FindProperty("weatherIconImage").objectReferenceValue = weatherIcon;
            so.FindProperty("clearIcon").objectReferenceValue = GetIcon("ico_moon");
            so.FindProperty("rainIcon").objectReferenceValue = GetIcon("ico_rain");
            so.FindProperty("fogIcon").objectReferenceValue = GetIcon("ico_fog");
            so.FindProperty("snowIcon").objectReferenceValue = GetIcon("ico_snow");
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
            // Variant 2A: Raised cleanly above the oak workbench so guests' nameplates rest along the bar edge
            // and the Order Ticket floats cleanly ABOVE the right Oak Spice Rack and Pastry Dome with zero collisions!
            areaRt.anchorMin = new Vector2(0.01f, 0.335f);
            areaRt.anchorMax = new Vector2(0.99f, 0.775f);
            areaRt.offsetMin = Vector2.zero;
            areaRt.offsetMax = Vector2.zero;

            // Cozy Idle Banner (floats unobtrusively over lower café hall so raised station windows stay wide open!)
            var idleBanner = CreateImage(area.transform, "IdleBanner", new Color(1f, 1f, 1f, 0.92f), GetBrass("ui_brass_pill"));
            idleBanner.type = Image.Type.Sliced;
            idleBanner.rectTransform.anchorMin = new Vector2(0.26f, 0.16f);
            idleBanner.rectTransform.anchorMax = new Vector2(0.74f, 0.36f);
            idleBanner.rectTransform.offsetMin = Vector2.zero;
            idleBanner.rectTransform.offsetMax = Vector2.zero;
            var idleTxt = CreateText(idleBanner.transform, "IdleText", "Ждём ночных пассажиров…", 24, FontStyle.Italic, ColCream, TextAnchor.MiddleCenter);
            StretchFull(idleTxt.rectTransform, 24f);

            // ====== LEFT (0.00..0.55): 3 SIMULTANEOUS CLICKABLE GUEST SLOTS BEHIND COUNTER ======
            var slotsRow = new GameObject("MultiGuestSlotsRow", typeof(RectTransform));
            slotsRow.transform.SetParent(area.transform, false);
            var slotsRowRt = slotsRow.GetComponent<RectTransform>();
            slotsRowRt.anchorMin = new Vector2(0.00f, 0.00f);
            slotsRowRt.anchorMax = new Vector2(0.55f, 1.00f);
            slotsRowRt.offsetMin = Vector2.zero;
            slotsRowRt.offsetMax = Vector2.zero;

            var slotHandles = new (GameObject root, Button btn, Image highlight, Image portrait, Image fallback, Text initials, Text name, Image miniRing, GameObject miniRelaxed)[3];
            for (int s = 0; s < 3; s++)
            {
                float xMin = s * 0.333f + 0.005f;
                float xMax = (s + 1) * 0.333f - 0.005f;

                var slotGo = new GameObject($"GuestSlot_{s}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(TactileFeelAnimator));
                slotGo.transform.SetParent(slotsRow.transform, false);
                var sRt = slotGo.GetComponent<RectTransform>();
                sRt.anchorMin = new Vector2(xMin, 0.00f);
                sRt.anchorMax = new Vector2(xMax, 1.00f);
                sRt.offsetMin = Vector2.zero;
                sRt.offsetMax = Vector2.zero;

                // Transparent click hitbox
                var hitImg = slotGo.GetComponent<Image>();
                hitImg.sprite = _whiteSprite;
                hitImg.color = new Color(1f, 1f, 1f, 0.001f);
                var slotBtn = slotGo.GetComponent<Button>();
                slotBtn.targetGraphic = hitImg;

                // Frameless guest slot: SelectionHighlight kept inactive/clear so NO brown box ever draws around guests
                var selHighlight = CreateImage(slotGo.transform, "SelectionHighlight", Color.clear, GetBrass("ui_brass_pill"));
                selHighlight.type = Image.Type.Sliced;
                selHighlight.raycastTarget = false;
                selHighlight.rectTransform.anchorMin = new Vector2(0.03f, 0.00f);
                selHighlight.rectTransform.anchorMax = new Vector2(0.97f, 0.96f);
                selHighlight.rectTransform.offsetMin = Vector2.zero;
                selHighlight.rectTransform.offsetMax = Vector2.zero;
                selHighlight.gameObject.SetActive(false);

                // Fallback medallion (hidden when cutout portrait is assigned)
                var fbImg = CreateImage(slotGo.transform, "FallbackBadge", new Color(0.26f, 0.20f, 0.16f, 0.95f), GetBrass("ui_brass_round_btn"));
                fbImg.preserveAspect = true;
                fbImg.raycastTarget = false;
                fbImg.rectTransform.anchorMin = new Vector2(0.14f, 0.24f);
                fbImg.rectTransform.anchorMax = new Vector2(0.86f, 0.86f);
                fbImg.rectTransform.offsetMin = Vector2.zero;
                fbImg.rectTransform.offsetMax = Vector2.zero;
                var fbTxt = CreateText(fbImg.transform, "Initials", "ГС", 38, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
                fbTxt.raycastTarget = false;
                StretchFull(fbTxt.rectTransform);

                // Cutout Character Portrait standing naturally behind the bar
                var slotPortrait = CreateImage(slotGo.transform, "PortraitImage", Color.white, _whiteSprite);
                slotPortrait.preserveAspect = true;
                slotPortrait.raycastTarget = false;
                slotPortrait.rectTransform.anchorMin = new Vector2(0.02f, 0.10f);
                slotPortrait.rectTransform.anchorMax = new Vector2(0.98f, 0.96f);
                slotPortrait.rectTransform.offsetMin = Vector2.zero;
                slotPortrait.rectTransform.offsetMax = Vector2.zero;

                // Compact Brass Nameplate at counter edge
                var plate = CreateImage(slotGo.transform, "Nameplate", Color.white, GetBrass("ui_brass_pill"));
                plate.type = Image.Type.Sliced;
                plate.raycastTarget = false;
                plate.rectTransform.anchorMin = new Vector2(0.04f, 0.01f);
                plate.rectTransform.anchorMax = new Vector2(0.96f, 0.17f);
                plate.rectTransform.offsetMin = Vector2.zero;
                plate.rectTransform.offsetMax = Vector2.zero;

                var sNameTxt = CreateText(plate.transform, "Name", "Гость", 18, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
                sNameTxt.raycastTarget = false;
                sNameTxt.resizeTextForBestFit = true;
                sNameTxt.resizeTextMinSize = 12;
                sNameTxt.resizeTextMaxSize = 19;
                StretchFull(sNameTxt.rectTransform, 6f);

                // Mini Patience Radial Ring in upper-right corner of guest
                var miniRingBg = CreateImage(slotGo.transform, "MiniPatienceBg", new Color(0.14f, 0.10f, 0.08f, 0.86f), GetBrass("ui_ring_bg"));
                miniRingBg.preserveAspect = true;
                miniRingBg.raycastTarget = false;
                miniRingBg.rectTransform.anchorMin = new Vector2(0.70f, 0.76f);
                miniRingBg.rectTransform.anchorMax = new Vector2(0.96f, 0.96f);
                miniRingBg.rectTransform.offsetMin = Vector2.zero;
                miniRingBg.rectTransform.offsetMax = Vector2.zero;

                var miniFill = CreateImage(miniRingBg.transform, "MiniPatienceFill", new Color(0.92f, 0.68f, 0.24f, 1f), GetBrass("ui_ring_circle"));
                miniFill.preserveAspect = true;
                miniFill.raycastTarget = false;
                StretchFull(miniFill.rectTransform);
                miniFill.type = Image.Type.Filled;
                miniFill.fillMethod = Image.FillMethod.Radial360;
                miniFill.fillOrigin = (int)Image.Origin360.Top;
                miniFill.fillClockwise = true;
                miniFill.fillAmount = 1f;

                var miniRel = CreateImage(slotGo.transform, "MiniRelaxedBadge", ColAmberSoft, GetIcon("ico_relaxed"));
                miniRel.preserveAspect = true;
                miniRel.raycastTarget = false;
                miniRel.rectTransform.anchorMin = new Vector2(0.72f, 0.77f);
                miniRel.rectTransform.anchorMax = new Vector2(0.95f, 0.95f);
                miniRel.rectTransform.offsetMin = Vector2.zero;
                miniRel.rectTransform.offsetMax = Vector2.zero;
                miniRel.gameObject.SetActive(false);

                slotGo.SetActive(false);
                slotHandles[s] = (slotGo, slotBtn, selHighlight, slotPortrait, fbImg, fbTxt, sNameTxt, miniFill, miniRel.gameObject);
            }

            // ====== LEFT: SEAMLESS CUTOUT CHARACTER STANDING BEHIND COUNTER (ZERO GRAY BOX!) ======
            var guestRoot = new GameObject("GuestRoot", typeof(RectTransform), typeof(CanvasGroup), typeof(GuestSlideAnimator));
            guestRoot.transform.SetParent(area.transform, false);
            var guestRt = guestRoot.GetComponent<RectTransform>();
            var guestCg = guestRoot.GetComponent<CanvasGroup>();
            var guestSlideAnim = guestRoot.GetComponent<GuestSlideAnimator>();
            var slideSo = new SerializedObject(guestSlideAnim);
            slideSo.FindProperty("targetRect").objectReferenceValue = guestRt;
            slideSo.FindProperty("canvasGroup").objectReferenceValue = guestCg;
            slideSo.ApplyModifiedPropertiesWithoutUndo();
            guestRt.anchorMin = new Vector2(0.02f, 0f);
            guestRt.anchorMax = new Vector2(0.39f, 1f);
            guestRt.offsetMin = Vector2.zero;
            guestRt.offsetMax = Vector2.zero;

            // Stylized fallback medallion (only visible for generic guests without portrait sprite)
            var portraitFallback = CreateImage(guestRoot.transform, "PortraitFallback", new Color(0.26f, 0.20f, 0.16f, 0.95f), GetBrass("ui_brass_round_btn"));
            portraitFallback.preserveAspect = true;
            portraitFallback.rectTransform.anchorMin = new Vector2(0.18f, 0.24f);
            portraitFallback.rectTransform.anchorMax = new Vector2(0.82f, 0.88f);
            portraitFallback.rectTransform.offsetMin = Vector2.zero;
            portraitFallback.rectTransform.offsetMax = Vector2.zero;
            var initialsTxt = CreateText(portraitFallback.transform, "Initials", "МТ", 56, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            StretchFull(initialsTxt.rectTransform);

            // Cutout Character Portrait rising naturally straight out of the wooden bar top!
            var portraitImg = CreateImage(guestRoot.transform, "PortraitImage", Color.white, _whiteSprite);
            portraitImg.rectTransform.anchorMin = new Vector2(0.02f, 0.04f);
            portraitImg.rectTransform.anchorMax = new Vector2(0.98f, 0.98f);
            portraitImg.rectTransform.offsetMin = Vector2.zero;
            portraitImg.rectTransform.offsetMax = Vector2.zero;
            portraitImg.preserveAspect = true;
            portraitImg.gameObject.SetActive(false);

            // Understated Brass Nameplate resting neatly at counter edge
            var namePlate = CreateImage(guestRoot.transform, "BrassNameplate", Color.white, GetBrass("ui_brass_pill"));
            namePlate.type = Image.Type.Sliced;
            namePlate.rectTransform.anchorMin = new Vector2(0.06f, 0.01f);
            namePlate.rectTransform.anchorMax = new Vector2(0.94f, 0.19f);
            namePlate.rectTransform.offsetMin = Vector2.zero;
            namePlate.rectTransform.offsetMax = Vector2.zero;

            var nameTxt = CreateText(namePlate.transform, "CustomerName", "Матвей", 24, FontStyle.Bold, ColAmberSoft, TextAnchor.LowerCenter);
            nameTxt.rectTransform.anchorMin = new Vector2(0.06f, 0.46f);
            nameTxt.rectTransform.anchorMax = new Vector2(0.94f, 0.94f);
            nameTxt.rectTransform.offsetMin = Vector2.zero;
            nameTxt.rectTransform.offsetMax = Vector2.zero;

            var subTxt = CreateText(namePlate.transform, "CustomerSubtitle", "Машинист экспресса", 16, FontStyle.Normal, ColMuted, TextAnchor.UpperCenter);
            subTxt.rectTransform.anchorMin = new Vector2(0.06f, 0.06f);
            subTxt.rectTransform.anchorMax = new Vector2(0.94f, 0.48f);
            subTxt.rectTransform.offsetMin = Vector2.zero;
            subTxt.rectTransform.offsetMax = Vector2.zero;

            // ====== RIGHT (0.56..0.995): COMPACT RAILWAY TICKET CLEANLY ABOVE SPICE RACK & PASTRY DOME ======
            var bubble = CreateImage(area.transform, "SpeechBubbleRoot", Color.white, GetBrass("ui_ticket_card"));
            bubble.type = Image.Type.Sliced;
            bubble.rectTransform.anchorMin = new Vector2(0.56f, 0.23f);
            bubble.rectTransform.anchorMax = new Vector2(0.995f, 0.88f);
            bubble.rectTransform.offsetMin = Vector2.zero;
            bubble.rectTransform.offsetMax = Vector2.zero;
            var advanceBtn = bubble.gameObject.AddComponent<Button>();
            advanceBtn.targetGraphic = bubble;
            var ticketColors = advanceBtn.colors;
            ticketColors.normalColor = Color.white;
            ticketColors.highlightedColor = new Color(1f, 0.99f, 0.96f, 1f);
            ticketColors.pressedColor = new Color(0.95f, 0.92f, 0.86f, 1f);
            ticketColors.selectedColor = Color.white;
            ticketColors.disabledColor = Color.white;
            ticketColors.colorMultiplier = 1f;
            advanceBtn.colors = ticketColors;

            // Left 30% Stub of Ticket: Circular Amber Radial 360 Patience Ring + Pocket Watch Icon!
            var stubRoot = new GameObject("TicketLeftStub", typeof(RectTransform));
            stubRoot.transform.SetParent(bubble.transform, false);
            var stubRt = stubRoot.GetComponent<RectTransform>();
            stubRt.anchorMin = new Vector2(0.04f, 0.08f);
            stubRt.anchorMax = new Vector2(0.30f, 0.92f);
            stubRt.offsetMin = Vector2.zero;
            stubRt.offsetMax = Vector2.zero;

            // Active Patience Radial Ring (hidden when Relaxed)
            var patienceBg = CreateImage(stubRoot.transform, "PatienceBarRoot", Color.white, GetBrass("ui_ring_bg"));
            patienceBg.preserveAspect = true;
            patienceBg.rectTransform.anchorMin = new Vector2(0.10f, 0.24f);
            patienceBg.rectTransform.anchorMax = new Vector2(0.90f, 0.92f);
            patienceBg.rectTransform.offsetMin = Vector2.zero;
            patienceBg.rectTransform.offsetMax = Vector2.zero;

            var patienceFill = CreateImage(patienceBg.transform, "Fill", new Color(0.92f, 0.68f, 0.24f, 1f), GetBrass("ui_ring_circle"));
            StretchFull(patienceFill.rectTransform);
            patienceFill.preserveAspect = true;
            patienceFill.type = Image.Type.Filled;
            patienceFill.fillMethod = Image.FillMethod.Radial360;
            patienceFill.fillOrigin = (int)Image.Origin360.Top;
            patienceFill.fillClockwise = true;
            patienceFill.fillAmount = 1f;

            var clockIco = CreateImage(patienceBg.transform, "PatienceClockIcon", ColInkSepia, GetIcon("ico_clock"));
            clockIco.preserveAspect = true;
            clockIco.rectTransform.anchorMin = new Vector2(0.28f, 0.28f);
            clockIco.rectTransform.anchorMax = new Vector2(0.72f, 0.72f);
            clockIco.rectTransform.offsetMin = Vector2.zero;
            clockIco.rectTransform.offsetMax = Vector2.zero;

            // Relaxed Emblem (shown inside left stub when guest is Relaxed — zero timer!)
            var relaxedRoot = new GameObject("RelaxedEmblemRoot", typeof(RectTransform));
            relaxedRoot.transform.SetParent(stubRoot.transform, false);
            var relRt = relaxedRoot.GetComponent<RectTransform>();
            relRt.anchorMin = new Vector2(0.10f, 0.24f);
            relRt.anchorMax = new Vector2(0.90f, 0.92f);
            relRt.offsetMin = Vector2.zero;
            relRt.offsetMax = Vector2.zero;
            var relIco = CreateImage(relaxedRoot.transform, "RelaxedIcon", ColInkWarm, GetIcon("ico_relaxed"));
            relIco.preserveAspect = true;
            relIco.rectTransform.anchorMin = new Vector2(0.16f, 0.16f);
            relIco.rectTransform.anchorMax = new Vector2(0.84f, 0.84f);
            relIco.rectTransform.offsetMin = Vector2.zero;
            relIco.rectTransform.offsetMax = Vector2.zero;
            relaxedRoot.SetActive(false);

            var patienceBadge = CreateText(stubRoot.transform, "PatienceBadge", "Скоро посадка", 16, FontStyle.Bold, ColInkWarm, TextAnchor.MiddleCenter);
            patienceBadge.rectTransform.anchorMin = new Vector2(0f, 0.02f);
            patienceBadge.rectTransform.anchorMax = new Vector2(1f, 0.22f);
            patienceBadge.rectTransform.offsetMin = Vector2.zero;
            patienceBadge.rectTransform.offsetMax = Vector2.zero;

            // Right 66% Body of Ticket: Optional Company Combo Strip + Dark Sepia Ink Dialogue + Order Tag
            var groupStrip = new GameObject("GroupOrderStripRoot", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            groupStrip.transform.SetParent(bubble.transform, false);
            var gsRt = groupStrip.GetComponent<RectTransform>();
            gsRt.anchorMin = new Vector2(0.34f, 0.80f);
            gsRt.anchorMax = new Vector2(0.94f, 0.94f);
            gsRt.offsetMin = Vector2.zero;
            gsRt.offsetMax = Vector2.zero;
            var gsHlg = groupStrip.GetComponent<HorizontalLayoutGroup>();
            gsHlg.spacing = 8f;
            gsHlg.childAlignment = TextAnchor.MiddleLeft;
            gsHlg.childControlWidth = true;
            gsHlg.childControlHeight = true;
            gsHlg.childForceExpandWidth = false;

            var comboBadgeImg = CreateImage(groupStrip.transform, "ComboBadgePill", Color.white, GetBrass("ui_brass_pill"));
            comboBadgeImg.type = Image.Type.Sliced;
            var cbLe = comboBadgeImg.gameObject.AddComponent<LayoutElement>();
            cbLe.minWidth = 112f;
            cbLe.preferredWidth = 122f;
            var comboBadgeTxt = CreateText(comboBadgeImg.transform, "BadgeText", "КОМБО ×2", 14, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            comboBadgeTxt.raycastTarget = false;
            StretchFull(comboBadgeTxt.rectTransform, 4f);

            var groupProgressTxt = CreateText(groupStrip.transform, "GroupProgressText", "▸ 1. Латте  ○ 2. Какао", 15, FontStyle.Bold, new Color(0.42f, 0.22f, 0.08f, 1f), TextAnchor.MiddleLeft);
            groupProgressTxt.raycastTarget = false;
            groupProgressTxt.resizeTextForBestFit = true;
            groupProgressTxt.resizeTextMinSize = 11;
            groupProgressTxt.resizeTextMaxSize = 16;
            groupProgressTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            groupStrip.SetActive(false);

            var speechTxt = CreateText(bubble.transform, "SpeechText", "Добрый вечер!", 23, FontStyle.Normal, ColInkSepia, TextAnchor.UpperLeft);
            speechTxt.rectTransform.anchorMin = new Vector2(0.34f, 0.34f);
            speechTxt.rectTransform.anchorMax = new Vector2(0.94f, 0.80f);
            speechTxt.rectTransform.offsetMin = Vector2.zero;
            speechTxt.rectTransform.offsetMax = Vector2.zero;

            var hintTxt = CreateText(bubble.transform, "OrderHintText", "Заказ: Эспрессо", 20, FontStyle.Bold, new Color(0.56f, 0.28f, 0.08f, 1f), TextAnchor.MiddleLeft);
            hintTxt.resizeTextForBestFit = true;
            hintTxt.resizeTextMinSize = 14;
            hintTxt.resizeTextMaxSize = 20;
            hintTxt.rectTransform.anchorMin = new Vector2(0.34f, 0.15f);
            hintTxt.rectTransform.anchorMax = new Vector2(0.94f, 0.34f);
            hintTxt.rectTransform.offsetMin = Vector2.zero;
            hintTxt.rectTransform.offsetMax = Vector2.zero;

            var tapHint = CreateText(bubble.transform, "TapToContinueHint", "Нажмите на билет, чтобы продолжить ▸", 18, FontStyle.Italic, new Color(0.46f, 0.30f, 0.14f, 1f), TextAnchor.MiddleRight);
            tapHint.rectTransform.anchorMin = new Vector2(0.34f, 0.04f);
            tapHint.rectTransform.anchorMax = new Vector2(0.94f, 0.16f);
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
            so.FindProperty("relaxedEmblemRoot").objectReferenceValue = relaxedRoot;
            so.FindProperty("patienceClockIcon").objectReferenceValue = clockIco;
            so.FindProperty("speechBubbleRoot").objectReferenceValue = bubble.gameObject;
            so.FindProperty("speechText").objectReferenceValue = speechTxt;
            so.FindProperty("orderHintText").objectReferenceValue = hintTxt;
            so.FindProperty("tapToContinueHint").objectReferenceValue = tapHint.gameObject;
            so.FindProperty("dialogueAdvanceButton").objectReferenceValue = advanceBtn;
            so.FindProperty("idleBannerRoot").objectReferenceValue = idleBanner.gameObject;
            so.FindProperty("idleBannerText").objectReferenceValue = idleTxt;
            so.FindProperty("slideAnimator").objectReferenceValue = guestSlideAnim;
            so.FindProperty("groupOrderStripRoot").objectReferenceValue = groupStrip;
            so.FindProperty("groupOrderBadgeText").objectReferenceValue = comboBadgeTxt;
            so.FindProperty("groupOrderProgressText").objectReferenceValue = groupProgressTxt;

            var slotsProp = so.FindProperty("guestSlots");
            slotsProp.ClearArray();
            for (int s = 0; s < slotHandles.Length; s++)
            {
                slotsProp.InsertArrayElementAtIndex(s);
                var elem = slotsProp.GetArrayElementAtIndex(s);
                elem.FindPropertyRelative("slotRoot").objectReferenceValue = slotHandles[s].root;
                elem.FindPropertyRelative("selectButton").objectReferenceValue = slotHandles[s].btn;
                elem.FindPropertyRelative("selectionHighlight").objectReferenceValue = slotHandles[s].highlight;
                elem.FindPropertyRelative("portraitImage").objectReferenceValue = slotHandles[s].portrait;
                elem.FindPropertyRelative("fallbackBadge").objectReferenceValue = slotHandles[s].fallback;
                elem.FindPropertyRelative("initialsText").objectReferenceValue = slotHandles[s].initials;
                elem.FindPropertyRelative("nameText").objectReferenceValue = slotHandles[s].name;
                elem.FindPropertyRelative("miniPatienceRingFill").objectReferenceValue = slotHandles[s].miniRing;
                elem.FindPropertyRelative("miniRelaxedBadge").objectReferenceValue = slotHandles[s].miniRelaxed;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static CraftStationView BuildCraftStationPanel(Transform parent, Dictionary<string, Sprite> artSprites)
        {
            // Transparent workbench sitting cleanly right over the warm oak countertop!
            var panel = new GameObject("CraftStationPanel", typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.01f, 0.01f);
            panelRt.anchorMax = new Vector2(0.99f, 0.375f);
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            // ====== LEFT (0.072..0.366): V5 VARIANT A CLASSIC BARISTA LINE (STEAMER -> ESPRESSO -> GRINDER -> GAUGE) ======
            var machineZone = new GameObject("EspressoMachineZone", typeof(RectTransform));
            machineZone.transform.SetParent(panel.transform, false);
            var mRt = machineZone.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.072f, 0.02f);
            mRt.anchorMax = new Vector2(0.366f, 1.00f);
            mRt.offsetMin = Vector2.zero;
            mRt.offsetMax = Vector2.zero;

            Sprite espressoSp = artSprites.TryGetValue("prop_brass_espresso", out Sprite eSp) && eSp != null ? eSp : null;
            RectTransform espressoRect = null;
            if (espressoSp != null)
            {
                var espressoImg = CreateImage(machineZone.transform, "BrassEspressoMachine", Color.white, espressoSp);
                espressoImg.raycastTarget = false;
                espressoImg.preserveAspect = true;
                espressoImg.rectTransform.anchorMin = new Vector2(0.00f, 0.09f);
                espressoImg.rectTransform.anchorMax = new Vector2(0.455f, 0.94f);
                espressoImg.rectTransform.offsetMin = Vector2.zero;
                espressoImg.rectTransform.offsetMax = Vector2.zero;
                espressoRect = espressoImg.rectTransform;
            }

            // Live Analog Brass Pressure Gauge mounted cleanly to the right of GrinderMk2 (zero overlap!)
            var gaugeGo = new GameObject("AnalogBrewGauge", typeof(RectTransform), typeof(AnalogBrewGaugeView));
            gaugeGo.transform.SetParent(machineZone.transform, false);
            var gaugeRt = gaugeGo.GetComponent<RectTransform>();
            gaugeRt.anchorMin = new Vector2(0.705f, 0.24f);
            gaugeRt.anchorMax = new Vector2(0.995f, 0.78f);
            gaugeRt.offsetMin = Vector2.zero;
            gaugeRt.offsetMax = Vector2.zero;

            var dialBg = CreateImage(gaugeGo.transform, "DialFace", Color.white, GetBrass("ui_gauge_dial"));
            StretchFull(dialBg.rectTransform);
            dialBg.preserveAspect = true;

            var dialGlow = CreateImage(gaugeGo.transform, "DialGlow", new Color(1f, 0.82f, 0.30f, 0f), GetBrass("ui_ring_circle"));
            dialGlow.raycastTarget = false;
            dialGlow.preserveAspect = true;
            StretchFull(dialGlow.rectTransform, 6f);

            var sweetArc = CreateImage(gaugeGo.transform, "SweetSpotArc", new Color(0.98f, 0.78f, 0.26f, 0.65f), GetBrass("ui_ring_circle"));
            sweetArc.raycastTarget = false;
            sweetArc.preserveAspect = true;
            StretchFull(sweetArc.rectTransform, 14f);
            sweetArc.type = Image.Type.Filled;
            sweetArc.fillMethod = Image.FillMethod.Radial360;
            sweetArc.fillOrigin = (int)Image.Origin360.Top;
            sweetArc.fillClockwise = true;
            sweetArc.fillAmount = 0.22f;

            var needleImg = CreateImage(gaugeGo.transform, "Needle", Color.white, GetBrass("ui_gauge_needle"));
            needleImg.raycastTarget = false;
            needleImg.preserveAspect = true;
            StretchFull(needleImg.rectTransform);

            var analogGauge = gaugeGo.GetComponent<AnalogBrewGaugeView>();
            var agSo = new SerializedObject(analogGauge);
            agSo.FindProperty("needleTransform").objectReferenceValue = needleImg.rectTransform;
            agSo.FindProperty("sweetSpotArcFill").objectReferenceValue = sweetArc;
            agSo.FindProperty("dialGlowImage").objectReferenceValue = dialGlow;
            agSo.ApplyModifiedPropertiesWithoutUndo();

            var brewStatusTxt = CreateText(machineZone.transform, "BrewStatus", "Пролив: удерживайте «Пролив»", 16, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleLeft);
            brewStatusTxt.resizeTextForBestFit = true;
            brewStatusTxt.resizeTextMinSize = 11;
            brewStatusTxt.resizeTextMaxSize = 16;
            brewStatusTxt.rectTransform.anchorMin = new Vector2(0.00f, 0.00f);
            brewStatusTxt.rectTransform.anchorMax = new Vector2(0.46f, 0.11f);
            brewStatusTxt.rectTransform.offsetMin = Vector2.zero;
            brewStatusTxt.rectTransform.offsetMax = Vector2.zero;

            // V6: 3-Position Brass Grind Coarseness Selector cleanly seated below Grinder/Gauge (zero overlap!)
            var grindRow = new GameObject("GrindDialRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            grindRow.transform.SetParent(machineZone.transform, false);
            var grRt = grindRow.GetComponent<RectTransform>();
            grRt.anchorMin = new Vector2(0.46f, 0.11f);
            grRt.anchorMax = new Vector2(1.00f, 0.22f);
            grRt.offsetMin = Vector2.zero;
            grRt.offsetMax = Vector2.zero;
            var grHlg = grindRow.GetComponent<HorizontalLayoutGroup>();
            grHlg.spacing = 4f;
            grHlg.childControlWidth = true;
            grHlg.childControlHeight = true;
            grHlg.childForceExpandWidth = true;
            grHlg.childForceExpandHeight = true;

            (Button btn, Text lbl) CreateGrindBtn(string btnName, string text)
            {
                var go = new GameObject(btnName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(TactileFeelAnimator));
                go.transform.SetParent(grindRow.transform, false);
                var img = go.GetComponent<Image>();
                img.sprite = GetBrass("ui_ribbon_tab");
                img.type = Image.Type.Sliced;
                img.color = Color.white;
                var lbl = CreateText(go.transform, "Label", text, 14, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 10;
                lbl.resizeTextMaxSize = 14;
                StretchFull(lbl.rectTransform, 3f);
                return (go.GetComponent<Button>(), lbl);
            }

            var (grindCoarseBtn, _) = CreateGrindBtn("GrindCoarseBtn", "Круп.");
            var (grindMediumBtn, _) = CreateGrindBtn("GrindMediumBtn", "Сред.");
            var (grindFineBtn, _) = CreateGrindBtn("GrindFineBtn", "Мелк.");

            var grindEffectTxt = CreateText(machineZone.transform, "GrindEffectText", "Помол: Средний (баланс)", 14, FontStyle.Italic, ColCream, TextAnchor.MiddleCenter);
            grindEffectTxt.resizeTextForBestFit = true;
            grindEffectTxt.resizeTextMinSize = 10;
            grindEffectTxt.resizeTextMaxSize = 14;
            grindEffectTxt.rectTransform.anchorMin = new Vector2(0.46f, 0.00f);
            grindEffectTxt.rectTransform.anchorMax = new Vector2(1.00f, 0.11f);
            grindEffectTxt.rectTransform.offsetMin = Vector2.zero;
            grindEffectTxt.rectTransform.offsetMax = Vector2.zero;

            // Compact backup linear bar (deactivated so only the brass analog dial is shown; kept wired for compatibility)
            var brewBarBg = CreateImage(machineZone.transform, "BrewBarBg", new Color(0.16f, 0.11f, 0.08f, 0.85f), _whiteSprite);
            brewBarBg.rectTransform.anchorMin = new Vector2(0.67f, 0.14f);
            brewBarBg.rectTransform.anchorMax = new Vector2(0.99f, 0.20f);
            brewBarBg.rectTransform.offsetMin = Vector2.zero;
            brewBarBg.rectTransform.offsetMax = Vector2.zero;
            var brewSweetSpot = CreateImage(brewBarBg.transform, "SweetSpot", new Color(0.94f, 0.76f, 0.26f, 0.65f), _whiteSprite);
            brewSweetSpot.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            brewSweetSpot.rectTransform.anchorMax = new Vector2(0.82f, 1f);
            brewSweetSpot.rectTransform.offsetMin = Vector2.zero;
            brewSweetSpot.rectTransform.offsetMax = Vector2.zero;
            var brewFill = CreateImage(brewBarBg.transform, "BrewFill", ColAmber, _whiteSprite);
            StretchFull(brewFill.rectTransform);
            brewFill.type = Image.Type.Filled;
            brewFill.fillMethod = Image.FillMethod.Horizontal;
            brewFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            brewFill.fillAmount = 0f;
            brewBarBg.gameObject.SetActive(false);

            // ====== CENTER (0.372..0.639): EMERALD "BREW" + PODSTAKANNIK MUG + EMERALD "SERVE" ======
            var centerZone = new GameObject("CenterCupZone", typeof(RectTransform));
            centerZone.transform.SetParent(panel.transform, false);
            var cRt = centerZone.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0.372f, 0.02f);
            cRt.anchorMax = new Vector2(0.639f, 1.00f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            // Left of Mug: Emerald-Green Enamel Brass "Пролив" Hold Button + Dump below
            var brewHoldGo = new GameObject("BrewHoldButton", typeof(RectTransform), typeof(Image), typeof(HoldPointerTrigger), typeof(TactileFeelAnimator));
            brewHoldGo.transform.SetParent(centerZone.transform, false);
            var bhRt = brewHoldGo.GetComponent<RectTransform>();
            bhRt.anchorMin = new Vector2(0.00f, 0.43f);
            bhRt.anchorMax = new Vector2(0.315f, 0.74f);
            bhRt.offsetMin = Vector2.zero;
            bhRt.offsetMax = Vector2.zero;
            var brewHoldBg = brewHoldGo.GetComponent<Image>();
            brewHoldBg.sprite = GetBrass("ui_enamel_btn_green");
            brewHoldBg.type = Image.Type.Sliced;
            brewHoldBg.color = Color.white;
            var brewHoldLbl = CreateText(brewHoldGo.transform, "Label", "Пролив", 23, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            brewHoldLbl.resizeTextForBestFit = true;
            brewHoldLbl.resizeTextMinSize = 15;
            brewHoldLbl.resizeTextMaxSize = 23;
            StretchFull(brewHoldLbl.rectTransform, 8f);
            var brewTrigger = brewHoldGo.GetComponent<HoldPointerTrigger>();

            var (dumpBtn, _) = CreateEnamelButtonAnchored(centerZone.transform, "DumpButton", "Вылить", "ui_enamel_btn_crimson", new Vector2(0.00f, 0.14f), new Vector2(0.315f, 0.39f), 19);
            dumpBtn.gameObject.AddComponent<TactileFeelAnimator>();

            // Right of Mug: Emerald-Green Enamel Brass "Подать" Button (cleanly below PastryCaseVisual!) + Copper Kettle & Ice below
            var (serveBtn, _) = CreateEnamelButtonAnchored(centerZone.transform, "ServeButton", "Подать", "ui_enamel_btn_green", new Vector2(0.680f, 0.43f), new Vector2(1.00f, 0.74f), 24);
            serveBtn.gameObject.AddComponent<TactileFeelAnimator>();

            // Dedicated Physical Copper Gooseneck Kettle Tap Button (replaces Hot Water inside Milk tab!)
            var kettleGo = new GameObject("HotWaterKettleButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(TactileFeelAnimator));
            kettleGo.transform.SetParent(centerZone.transform, false);
            var kRt = kettleGo.GetComponent<RectTransform>();
            kRt.anchorMin = new Vector2(0.680f, 0.14f);
            kRt.anchorMax = new Vector2(0.835f, 0.39f);
            kRt.offsetMin = Vector2.zero;
            kRt.offsetMax = Vector2.zero;
            var kettleBg = kettleGo.GetComponent<Image>();
            kettleBg.sprite = GetBrass("ui_brass_pill");
            kettleBg.type = Image.Type.Sliced;
            kettleBg.color = new Color(0.88f, 0.56f, 0.34f, 1f);
            var kettleBtn = kettleGo.GetComponent<Button>();

            Sprite kettleIconSp = GetIcon("ico_kettle_hotwater") ?? GetIcon("ico_water");
            if (kettleIconSp != null)
            {
                var kIcon = CreateImage(kettleGo.transform, "KettleIcon", Color.white, kettleIconSp);
                kIcon.raycastTarget = false;
                kIcon.preserveAspect = true;
                kIcon.rectTransform.anchorMin = new Vector2(0.14f, 0.34f);
                kIcon.rectTransform.anchorMax = new Vector2(0.86f, 0.94f);
                kIcon.rectTransform.offsetMin = Vector2.zero;
                kIcon.rectTransform.offsetMax = Vector2.zero;
            }
            var kettleLbl = CreateText(kettleGo.transform, "Label", "♨ Кипяток", 15, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            kettleLbl.raycastTarget = false;
            kettleLbl.resizeTextForBestFit = true;
            kettleLbl.resizeTextMinSize = 10;
            kettleLbl.resizeTextMaxSize = 15;
            kettleLbl.rectTransform.anchorMin = new Vector2(0.04f, 0.03f);
            kettleLbl.rectTransform.anchorMax = new Vector2(0.96f, 0.36f);
            kettleLbl.rectTransform.offsetMin = Vector2.zero;
            kettleLbl.rectTransform.offsetMax = Vector2.zero;

            var (iceBtn, iceLbl) = CreateEnamelButtonAnchored(centerZone.transform, "IceToggleButton", "❄ Лёд", "ui_brass_pill", new Vector2(0.845f, 0.14f), new Vector2(1.00f, 0.39f), 15);
            iceLbl.resizeTextForBestFit = true;
            iceLbl.resizeTextMinSize = 10;
            iceLbl.resizeTextMaxSize = 16;
            iceBtn.gameObject.AddComponent<TactileFeelAnimator>();
            var iceBg = iceBtn.GetComponent<Image>();

            // Center Illustrated Ornate Brass Podstakannik Glass Mug (Variant 3A) with Masked Liquid Layers + Rising Curling Steam!
            var mugRoot = new GameObject("MugVisualRoot", typeof(RectTransform));
            mugRoot.transform.SetParent(centerZone.transform, false);
            var mugRt = mugRoot.GetComponent<RectTransform>();
            mugRt.anchorMin = new Vector2(0.325f, 0.20f);
            mugRt.anchorMax = new Vector2(0.665f, 0.88f);
            mugRt.offsetMin = Vector2.zero;
            mugRt.offsetMax = Vector2.zero;

            // Masked inner liquid cavity
            var maskImg = CreateImage(mugRoot.transform, "MugLiquidMask", Color.white, GetBrass("ui_mug_layer_mask"));
            StretchFull(maskImg.rectTransform);
            maskImg.preserveAspect = true;
            var mugMask = maskImg.gameObject.AddComponent<Mask>();
            mugMask.showMaskGraphic = false;

            var cupBaseLayer = CreateImage(maskImg.transform, "BaseLayer", new Color(0.26f, 0.14f, 0.08f, 1f), _whiteSprite);
            cupBaseLayer.rectTransform.anchorMin = new Vector2(0.05f, 0.18f);
            cupBaseLayer.rectTransform.anchorMax = new Vector2(0.95f, 0.48f);
            cupBaseLayer.rectTransform.offsetMin = Vector2.zero;
            cupBaseLayer.rectTransform.offsetMax = Vector2.zero;

            var cupLiquidLayer = CreateImage(maskImg.transform, "LiquidLayer", new Color(0.94f, 0.90f, 0.84f, 1f), _whiteSprite);
            cupLiquidLayer.rectTransform.anchorMin = new Vector2(0.05f, 0.46f);
            cupLiquidLayer.rectTransform.anchorMax = new Vector2(0.95f, 0.76f);
            cupLiquidLayer.rectTransform.offsetMin = Vector2.zero;
            cupLiquidLayer.rectTransform.offsetMax = Vector2.zero;

            var cupAddInLayer = CreateImage(maskImg.transform, "AddInLayer", ColAmber, _whiteSprite);
            cupAddInLayer.rectTransform.anchorMin = new Vector2(0.05f, 0.74f);
            cupAddInLayer.rectTransform.anchorMax = new Vector2(0.95f, 0.86f);
            cupAddInLayer.rectTransform.offsetMin = Vector2.zero;
            cupAddInLayer.rectTransform.offsetMax = Vector2.zero;

            // Specular Crystal Glass Walls + Ornate Brass Podstakannik Holder + Walnut Coaster Overlay
            var mugOverlay = CreateImage(mugRoot.transform, "MugGlassOverlay", Color.white, GetBrass("ui_mug_glass_overlay"));
            mugOverlay.raycastTarget = false;
            mugOverlay.preserveAspect = true;
            StretchFull(mugOverlay.rectTransform);

            // Animated Curling Painterly Steam Wisps emerging directly from the crystal glass rim (zero floating gap!)
            Sprite steamWispSp = GetBrass("ui_steam_wisp");
            var cupSteam = CreateImage(mugRoot.transform, "SteamVisual", Color.clear, _whiteSprite);
            cupSteam.raycastTarget = false;
            cupSteam.enabled = false;
            cupSteam.rectTransform.anchorMin = new Vector2(0.18f, 0.66f);
            cupSteam.rectTransform.anchorMax = new Vector2(0.68f, 0.96f);
            cupSteam.rectTransform.offsetMin = Vector2.zero;
            cupSteam.rectTransform.offsetMax = Vector2.zero;

            var wisp1 = CreateImage(cupSteam.transform, "SteamWisp_1", new Color(0.96f, 0.94f, 0.89f, 0.55f), steamWispSp);
            wisp1.raycastTarget = false;
            wisp1.preserveAspect = true;
            wisp1.rectTransform.anchorMin = new Vector2(0.06f, 0.00f);
            wisp1.rectTransform.anchorMax = new Vector2(0.42f, 0.56f);
            wisp1.rectTransform.offsetMin = Vector2.zero;
            wisp1.rectTransform.offsetMax = Vector2.zero;

            var wisp2 = CreateImage(cupSteam.transform, "SteamWisp_2", new Color(0.96f, 0.94f, 0.89f, 0.55f), steamWispSp);
            wisp2.raycastTarget = false;
            wisp2.preserveAspect = true;
            wisp2.rectTransform.anchorMin = new Vector2(0.32f, 0.02f);
            wisp2.rectTransform.anchorMax = new Vector2(0.68f, 0.62f);
            wisp2.rectTransform.offsetMin = Vector2.zero;
            wisp2.rectTransform.offsetMax = Vector2.zero;

            var wisp3 = CreateImage(cupSteam.transform, "SteamWisp_3", new Color(0.96f, 0.94f, 0.89f, 0.55f), steamWispSp);
            wisp3.raycastTarget = false;
            wisp3.preserveAspect = true;
            wisp3.rectTransform.anchorMin = new Vector2(0.58f, 0.00f);
            wisp3.rectTransform.anchorMax = new Vector2(0.94f, 0.56f);
            wisp3.rectTransform.offsetMin = Vector2.zero;
            wisp3.rectTransform.offsetMax = Vector2.zero;

            var steamAnimator = cupSteam.gameObject.AddComponent<CupSteamAnimator>();
            var steamSo = new SerializedObject(steamAnimator);
            AssignObjectList(steamSo.FindProperty("steamWisps"), new List<Graphic> { wisp1, wisp2, wisp3 });
            steamSo.FindProperty("steamWispSprite").objectReferenceValue = steamWispSp;
            steamSo.ApplyModifiedPropertiesWithoutUndo();

            var cupIceBadge = CreateImage(mugRoot.transform, "IceBadge", Color.white, GetIcon("ico_ice"));
            cupIceBadge.preserveAspect = true;
            cupIceBadge.rectTransform.anchorMin = new Vector2(0.00f, 0.68f);
            cupIceBadge.rectTransform.anchorMax = new Vector2(0.32f, 0.98f);
            cupIceBadge.rectTransform.offsetMin = Vector2.zero;
            cupIceBadge.rectTransform.offsetMax = Vector2.zero;

            var cupPastry = CreateImage(mugRoot.transform, "PastryVisual", Color.white, GetIcon("ico_pastry"));
            cupPastry.preserveAspect = true;
            cupPastry.rectTransform.anchorMin = new Vector2(0.68f, 0.04f);
            cupPastry.rectTransform.anchorMax = new Vector2(1.02f, 0.42f);
            cupPastry.rectTransform.offsetMin = Vector2.zero;
            cupPastry.rectTransform.offsetMax = Vector2.zero;

            // V6: Tactile Latte Art Button tucked cleanly right under the Podstakannik coaster (shown only for hot coffee+milk!)
            var (latteArtBtn, latteArtLbl) = CreateEnamelButtonAnchored(
                centerZone.transform,
                "LatteArtButton",
                "♥ Латте-арт",
                "ui_enamel_btn_amber",
                new Vector2(0.325f, 0.145f),
                new Vector2(0.665f, 0.245f),
                16);
            latteArtLbl.resizeTextForBestFit = true;
            latteArtLbl.resizeTextMinSize = 11;
            latteArtLbl.resizeTextMaxSize = 17;
            latteArtBtn.gameObject.AddComponent<TactileFeelAnimator>();
            latteArtBtn.gameObject.SetActive(false);

            var cupContentsTxt = CreateText(centerZone.transform, "CupContents", "Кружка пуста", 19, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            cupContentsTxt.rectTransform.anchorMin = new Vector2(0.02f, 0.06f);
            cupContentsTxt.rectTransform.anchorMax = new Vector2(0.98f, 0.14f);
            cupContentsTxt.rectTransform.offsetMin = Vector2.zero;
            cupContentsTxt.rectTransform.offsetMax = Vector2.zero;

            var cupFlavorTxt = CreateText(centerZone.transform, "CupFlavor", "Выберите основу справа на полке", 16, FontStyle.Italic, ColAmberSoft, TextAnchor.MiddleCenter);
            cupFlavorTxt.rectTransform.anchorMin = new Vector2(0.02f, 0.00f);
            cupFlavorTxt.rectTransform.anchorMax = new Vector2(0.98f, 0.07f);
            cupFlavorTxt.rectTransform.offsetMin = Vector2.zero;
            cupFlavorTxt.rectTransform.offsetMax = Vector2.zero;

            // ====== RIGHT (0.645..1.00): VARIANT A PHYSICAL 2-TIER OAK SPICE RACK ======
            var shelfFrame = CreateImage(panel.transform, "OakIngredientShelf", Color.white, GetBrass("ui_brass_modal_panel"));
            shelfFrame.type = Image.Type.Sliced;
            shelfFrame.rectTransform.anchorMin = new Vector2(0.645f, 0.02f);
            shelfFrame.rectTransform.anchorMax = new Vector2(1.00f, 0.98f);
            shelfFrame.rectTransform.offsetMin = Vector2.zero;
            shelfFrame.rectTransform.offsetMax = Vector2.zero;

            var shelfVlg = shelfFrame.gameObject.AddComponent<VerticalLayoutGroup>();
            shelfVlg.padding = new RectOffset(20, 20, 16, 16);
            shelfVlg.spacing = 8f;
            shelfVlg.childControlWidth = true;
            shelfVlg.childControlHeight = true;
            shelfVlg.childForceExpandWidth = true;
            shelfVlg.childForceExpandHeight = false;

            // 4 Slim Ribbon Category Tabs
            var tabsRow = new GameObject("CategoryTabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            tabsRow.transform.SetParent(shelfFrame.transform, false);
            var tabsLe = tabsRow.GetComponent<LayoutElement>();
            tabsLe.minHeight = 46f;
            tabsLe.preferredHeight = 46f;
            tabsLe.flexibleHeight = 0f;
            var tHlg = tabsRow.GetComponent<HorizontalLayoutGroup>();
            tHlg.spacing = 6f;
            tHlg.childControlWidth = true;
            tHlg.childControlHeight = true;
            tHlg.childForceExpandWidth = true;
            tHlg.childForceExpandHeight = true;

            var (tabBasesBtn, _) = CreateShelfTabButton(tabsRow.transform, "TabBases", "Основы");
            var (tabLiquidsBtn, _) = CreateShelfTabButton(tabsRow.transform, "TabLiquids", "Молоко");
            var (tabAddInsBtn, _) = CreateShelfTabButton(tabsRow.transform, "TabAddIns", "Специи");
            var (tabPastryBtn, _) = CreateShelfTabButton(tabsRow.transform, "TabPastry", "Выпечка");

            // Grid container slot holding two physical oak shelf ledges + the 4 switchable jar grids
            var shelfBody = new GameObject("ShelfCategoryBody", typeof(RectTransform), typeof(LayoutElement));
            shelfBody.transform.SetParent(shelfFrame.transform, false);
            var shelfBodyLe = shelfBody.GetComponent<LayoutElement>();
            shelfBodyLe.minHeight = 220f;
            shelfBodyLe.preferredHeight = 290f;
            shelfBodyLe.flexibleHeight = 1f;

            // Physical horizontal oak shelf planks sitting beneath Row 1 and Row 2 of realistic jars
            Sprite ledgeSprite = GetBrass("ui_oak_shelf_ledge");
            var upperLedge = CreateImage(shelfBody.transform, "OakShelfLedge_Upper", Color.white, ledgeSprite);
            upperLedge.type = ledgeSprite != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            upperLedge.raycastTarget = false;
            upperLedge.rectTransform.anchorMin = new Vector2(0.01f, 0.45f);
            upperLedge.rectTransform.anchorMax = new Vector2(0.99f, 0.54f);
            upperLedge.rectTransform.offsetMin = Vector2.zero;
            upperLedge.rectTransform.offsetMax = Vector2.zero;

            var lowerLedge = CreateImage(shelfBody.transform, "OakShelfLedge_Lower", Color.white, ledgeSprite);
            lowerLedge.type = ledgeSprite != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            lowerLedge.raycastTarget = false;
            lowerLedge.rectTransform.anchorMin = new Vector2(0.01f, 0.00f);
            lowerLedge.rectTransform.anchorMax = new Vector2(0.99f, 0.09f);
            lowerLedge.rectTransform.offsetMin = Vector2.zero;
            lowerLedge.rectTransform.offsetMax = Vector2.zero;

            var (basesRoot, baseGrid) = CreateShelfGridPanel(shelfBody.transform, "BasesShelfGrid");
            var (liquidsRoot, liquidGrid) = CreateShelfGridPanel(shelfBody.transform, "LiquidsShelfGrid");
            var (addInsRoot, addInGrid) = CreateShelfGridPanel(shelfBody.transform, "AddInsShelfGrid");
            var (pastryRoot, pastryGrid) = CreateShelfGridPanel(shelfBody.transform, "PastriesShelfGrid");
            liquidsRoot.SetActive(false);
            addInsRoot.SetActive(false);
            pastryRoot.SetActive(false);

            var view = panel.AddComponent<CraftStationView>();
            var so = new SerializedObject(view);
            so.FindProperty("baseContainer").objectReferenceValue = baseGrid;
            so.FindProperty("liquidContainer").objectReferenceValue = liquidGrid;
            so.FindProperty("addInContainer").objectReferenceValue = addInGrid;
            so.FindProperty("pastryContainer").objectReferenceValue = pastryGrid;
            so.FindProperty("pastrySectionRoot").objectReferenceValue = pastryRoot;
            so.FindProperty("tabBasesButton").objectReferenceValue = tabBasesBtn;
            so.FindProperty("tabLiquidsButton").objectReferenceValue = tabLiquidsBtn;
            so.FindProperty("tabAddInsButton").objectReferenceValue = tabAddInsBtn;
            so.FindProperty("tabPastryButton").objectReferenceValue = tabPastryBtn;
            so.FindProperty("basesPanelRoot").objectReferenceValue = basesRoot;
            so.FindProperty("liquidsPanelRoot").objectReferenceValue = liquidsRoot;
            so.FindProperty("addInsPanelRoot").objectReferenceValue = addInsRoot;
            so.FindProperty("iceToggleButton").objectReferenceValue = iceBtn;
            so.FindProperty("iceToggleLabel").objectReferenceValue = iceLbl;
            so.FindProperty("iceToggleBackground").objectReferenceValue = iceBg;
            so.FindProperty("hotWaterKettleButton").objectReferenceValue = kettleBtn;
            so.FindProperty("hotWaterKettleBackground").objectReferenceValue = kettleBg;
            so.FindProperty("hotWaterKettleLabel").objectReferenceValue = kettleLbl;
            so.FindProperty("brewHoldTrigger").objectReferenceValue = brewTrigger;
            so.FindProperty("brewButtonBackground").objectReferenceValue = brewHoldBg;
            so.FindProperty("brewButtonLabel").objectReferenceValue = brewHoldLbl;
            so.FindProperty("brewProgressFill").objectReferenceValue = brewFill;
            so.FindProperty("brewSweetSpotMarker").objectReferenceValue = brewSweetSpot.rectTransform;
            so.FindProperty("brewStatusText").objectReferenceValue = brewStatusTxt;
            so.FindProperty("analogBrewGauge").objectReferenceValue = analogGauge;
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
            so.FindProperty("grindCoarseButton").objectReferenceValue = grindCoarseBtn;
            so.FindProperty("grindMediumButton").objectReferenceValue = grindMediumBtn;
            so.FindProperty("grindFineButton").objectReferenceValue = grindFineBtn;
            so.FindProperty("grindEffectText").objectReferenceValue = grindEffectTxt;
            so.FindProperty("latteArtButton").objectReferenceValue = latteArtBtn;
            so.FindProperty("latteArtButtonLabel").objectReferenceValue = latteArtLbl;
            var craftAnim = panel.AddComponent<CupCraftAnimator>();
            var caSo = new SerializedObject(craftAnim);
            caSo.FindProperty("mugVisualRoot").objectReferenceValue = mugRt;
            caSo.FindProperty("espressoMachineRect").objectReferenceValue = espressoRect != null ? espressoRect : mRt;
            caSo.FindProperty("hotWaterKettleRect").objectReferenceValue = kRt;
            caSo.FindProperty("cupBaseLayer").objectReferenceValue = cupBaseLayer;
            caSo.FindProperty("cupLiquidLayer").objectReferenceValue = cupLiquidLayer;
            caSo.FindProperty("cupAddInLayer").objectReferenceValue = cupAddInLayer;
            caSo.FindProperty("particleSprite").objectReferenceValue = GetBrass("ui_ring_circle");
            caSo.ApplyModifiedPropertiesWithoutUndo();

            so.FindProperty("uiWhiteSprite").objectReferenceValue = _whiteSprite;
            so.FindProperty("ingredientTileSprite").objectReferenceValue = GetBrass("ui_wood_tile_btn");
            so.FindProperty("brassNameplateSprite").objectReferenceValue = GetBrass("ui_brass_nameplate");
            so.FindProperty("usePhysicalJarTiles").boolValue = true;
            so.FindProperty("craftAnimator").objectReferenceValue = craftAnim;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static ShopOverlayView BuildShopOverlay(Transform parent)
        {
            // Variant A (Oak Clipboard + Cream Parchment Invoice) + Variant B (4 Category Filter Tabs)
            var root = CreateModalBackdrop(parent, "ShopOverlayRoot");

            Sprite clipboardSp = GetBrass("ui_oak_clipboard");
            var cardImg = CreateImage(root.transform, "OakClipboardCard", Color.white, clipboardSp);
            cardImg.type = clipboardSp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            var cardRt = cardImg.rectTransform;
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(1420f, 940f);

            var vlg = cardImg.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(56, 56, 114, 42);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header Row: Sepia Ink Title (left) + Forest-Green Wallet Stamp (right)
            var headerRow = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            headerRow.transform.SetParent(cardImg.transform, false);
            SetLayoutHeight(headerRow, 42f);
            var hHlg = headerRow.GetComponent<HorizontalLayoutGroup>();
            hHlg.spacing = 14f;
            hHlg.childAlignment = TextAnchor.MiddleLeft;
            hHlg.childControlWidth = true;
            hHlg.childControlHeight = true;
            hHlg.childForceExpandWidth = false;

            var title = CreateText(headerRow.transform, "Title", "Подготовка к смене", 31, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var wallet = CreateText(headerRow.transform, "Wallet", "Касса: ₽ 250", 26, FontStyle.Bold, new Color(0.11f, 0.42f, 0.22f, 1f), TextAnchor.MiddleRight);
            var walletLe = wallet.gameObject.AddComponent<LayoutElement>();
            walletLe.minWidth = 260f;
            walletLe.preferredWidth = 300f;

            var subtitle = CreateText(cardImg.transform, "Subtitle", "Прогноз погоды и новости станции", 19, FontStyle.Italic, ColInkWarm, TextAnchor.UpperLeft);
            SetLayoutHeight(subtitle.gameObject, 42f);

            // 5 Category Filter Tabs (Все / Ингредиенты / Оборудование / Декор / Закупка)
            var tabsRow = new GameObject("ShopCategoryTabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            tabsRow.transform.SetParent(cardImg.transform, false);
            SetLayoutHeight(tabsRow, 48f);
            var tabsHlg = tabsRow.GetComponent<HorizontalLayoutGroup>();
            tabsHlg.spacing = 8f;
            tabsHlg.childControlWidth = true;
            tabsHlg.childControlHeight = true;
            tabsHlg.childForceExpandWidth = true;
            tabsHlg.childForceExpandHeight = true;

            var (tabAllBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabAll", "Все товары", 17);
            var (tabIngBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabIngredients", "Ингредиенты", 17);
            var (tabEquipBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabEquipment", "Оборудование", 17);
            var (tabDecorBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabDecor", "Декор и музыка", 17);
            var (tabSuppliesBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabSupplies", "Закупка", 17);

            // 2-Column Supply Card Grid ScrollRect
            var itemsContent = CreateTwoColumnGridScrollList(
                cardImg.transform,
                "ShopItemsScroll",
                new Vector2(620f, 168f),
                new Vector2(16f, 12f),
                new Color(0.76f, 0.68f, 0.56f, 0.28f));

            var simplifiedToggle = CreateToggle(cardImg.transform, "SimplifiedToggle", "Упрощённая варка (идеальный пролив одним тапом)", 48f, ColInkSepia);

            var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            footer.transform.SetParent(cardImg.transform, false);
            SetLayoutHeight(footer, 78f);
            var fHlg = footer.GetComponent<HorizontalLayoutGroup>();
            fHlg.spacing = 18f;
            fHlg.childControlWidth = true;
            fHlg.childControlHeight = true;
            fHlg.childForceExpandWidth = true;
            fHlg.childForceExpandHeight = true;

            var (restockAllBtn, restockAllLbl) = CreateButton(footer.transform, "RestockAllButton", "Пополнить всё", ColSuccessSoft, 78f, 22, "ui_enamel_btn_green");
            restockAllLbl.resizeTextForBestFit = true;
            restockAllLbl.resizeTextMinSize = 15;
            restockAllLbl.resizeTextMaxSize = 22;
            restockAllBtn.gameObject.SetActive(false);

            var (startBtn, _) = CreateButton(footer.transform, "StartShiftButton", "Открыть смену (22:00) →", ColAmber, 78f, 26, "ui_enamel_btn_amber");
            var waxDecor = CreateImage(startBtn.transform, "WaxSealAccent", Color.white, GetBrass("ui_wax_seal"));
            waxDecor.raycastTarget = false;
            waxDecor.preserveAspect = true;
            waxDecor.rectTransform.anchorMin = new Vector2(0.02f, 0.08f);
            waxDecor.rectTransform.anchorMax = new Vector2(0.09f, 0.92f);
            waxDecor.rectTransform.offsetMin = Vector2.zero;
            waxDecor.rectTransform.offsetMax = Vector2.zero;

            var (closeBtn, _) = CreateButton(footer.transform, "CloseShopButton", "Закрыть", ColWoodMid, 78f, 24, "ui_enamel_btn_crimson");

            var shopModalAnim = AttachModalAnimator(root, cardRt, ModalAnimStyle.SlideUpClipboard);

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
            so.FindProperty("rowCardSprite").objectReferenceValue = GetBrass("ui_parchment_row");
            so.FindProperty("actionButtonSprite").objectReferenceValue = GetBrass("ui_enamel_btn_green");
            so.FindProperty("rowTextColor").colorValue = ColInkSepia;
            so.FindProperty("tabAllButton").objectReferenceValue = tabAllBtn;
            so.FindProperty("tabIngredientsButton").objectReferenceValue = tabIngBtn;
            so.FindProperty("tabEquipmentButton").objectReferenceValue = tabEquipBtn;
            so.FindProperty("tabDecorButton").objectReferenceValue = tabDecorBtn;
            so.FindProperty("tabSuppliesButton").objectReferenceValue = tabSuppliesBtn;
            so.FindProperty("restockAllButton").objectReferenceValue = restockAllBtn;
            so.FindProperty("restockAllButtonLabel").objectReferenceValue = restockAllLbl;
            so.FindProperty("useTwoColumnCardGrid").boolValue = true;
            so.FindProperty("ownedBadgeSprite").objectReferenceValue = GetBrass("ui_wax_seal");
            so.FindProperty("modalAnimator").objectReferenceValue = shopModalAnim;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static LatteArtOverlayView BuildLatteArtOverlay(Transform parent)
        {
            // Cozy Top-Down Latte Art Drawing Modal (mouse & touch foam painting!)
            var root = CreateModalBackdrop(parent, "LatteArtOverlayRoot");

            var card = CreateImage(root.transform, "LatteArtModalCard", Color.white, GetBrass("ui_brass_modal_panel"));
            card.type = Image.Type.Sliced;
            var cardRt = card.rectTransform;
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(840f, 860f);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(44, 44, 34, 32);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = CreateText(card.transform, "Title", "ЛАТТЕ-АРТ · УЗОР НА ПЕНКЕ", 29, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(title.gameObject, 38f);

            var subtitle = CreateText(card.transform, "Subtitle", "Проведите мышью или пальцем по пунктиру", 18, FontStyle.Italic, ColCream, TextAnchor.MiddleCenter);
            SetLayoutHeight(subtitle.gameObject, 28f);

            // 3 Pattern Selector Buttons (Сердечко / Лист / Тюльпан)
            var patRow = new GameObject("PatternButtonsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            patRow.transform.SetParent(card.transform, false);
            SetLayoutHeight(patRow, 48f);
            var patHlg = patRow.GetComponent<HorizontalLayoutGroup>();
            patHlg.spacing = 12f;
            patHlg.childControlWidth = true;
            patHlg.childControlHeight = true;
            patHlg.childForceExpandWidth = true;
            patHlg.childForceExpandHeight = true;

            var (heartBtn, _) = CreateRibbonFilterTabButton(patRow.transform, "PatternHeartBtn", "♥ Сердечко", 19);
            var (leafBtn, _) = CreateRibbonFilterTabButton(patRow.transform, "PatternLeafBtn", "❦ Лист", 19);
            var (tulipBtn, _) = CreateRibbonFilterTabButton(patRow.transform, "PatternTulipBtn", "❀ Тюльпан", 19);

            // Center Interactive Top-Down Cup Foam Surface + Ornate Brass/Porcelain Cup Rim Frame
            var cupStage = new GameObject("LatteCupStage", typeof(RectTransform), typeof(LayoutElement));
            cupStage.transform.SetParent(card.transform, false);
            var stageLe = cupStage.GetComponent<LayoutElement>();
            stageLe.minHeight = 460f;
            stageLe.preferredHeight = 470f;
            stageLe.flexibleHeight = 1f;

            // Live Procedural 256x256 Foam Canvas (centered strictly inside the transparent cup inner circle r=0.365*512!)
            var foamGo = new GameObject("CupFoamCanvas", typeof(RectTransform), typeof(RawImage), typeof(LatteArtCanvasSurface));
            foamGo.transform.SetParent(cupStage.transform, false);
            var foamRt = foamGo.GetComponent<RectTransform>();
            foamRt.anchorMin = new Vector2(0.5f, 0.5f);
            foamRt.anchorMax = new Vector2(0.5f, 0.5f);
            foamRt.pivot = new Vector2(0.5f, 0.5f);
            foamRt.sizeDelta = new Vector2(344f, 344f);
            var foamRaw = foamGo.GetComponent<RawImage>();
            foamRaw.color = Color.white;
            foamRaw.raycastTarget = true;

            // Ornate Top-Down Porcelain & Brass Cup Rim Overlay (raycastTarget = false so drag passes right through!)
            var cupRimImg = CreateImage(cupStage.transform, "TopDownCupRimOverlay", Color.white, GetBrass("ui_latte_cup_topdown"));
            cupRimImg.raycastTarget = false;
            cupRimImg.preserveAspect = true;
            var rimRt = cupRimImg.rectTransform;
            rimRt.anchorMin = new Vector2(0.5f, 0.5f);
            rimRt.anchorMax = new Vector2(0.5f, 0.5f);
            rimRt.pivot = new Vector2(0.5f, 0.5f);
            rimRt.sizeDelta = new Vector2(460f, 460f);

            var accTxt = CreateText(card.transform, "AccuracyText", "Обведите узор пенкой для бонуса к чаевым!", 21, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(accTxt.gameObject, 34f);

            // Bottom Action Bar (Стереть / Авто-узор / Готово / Пропустить)
            var actRow = new GameObject("ActionsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            actRow.transform.SetParent(card.transform, false);
            SetLayoutHeight(actRow, 70f);
            var actHlg = actRow.GetComponent<HorizontalLayoutGroup>();
            actHlg.spacing = 12f;
            actHlg.childControlWidth = true;
            actHlg.childControlHeight = true;
            actHlg.childForceExpandWidth = true;
            actHlg.childForceExpandHeight = true;

            var (clearBtn, _) = CreateButton(actRow.transform, "ClearFoamBtn", "Стереть", ColWoodMid, 68f, 20, "ui_brass_pill");
            var (autoBtn, _) = CreateButton(actRow.transform, "AutoPourBtn", "Авто-узор", ColAmber, 68f, 20, "ui_enamel_btn_amber");
            var (confirmBtn, _) = CreateButton(actRow.transform, "ConfirmArtBtn", "Готово ✓", ColSuccessSoft, 68f, 22, "ui_enamel_btn_green");
            var (skipBtn, _) = CreateButton(actRow.transform, "SkipArtBtn", "Пропустить", ColDangerSoft, 68f, 19, "ui_enamel_btn_crimson");

            var modalAnim = AttachModalAnimator(root, cardRt, ModalAnimStyle.FadeScaleCard);
            root.SetActive(false);

            var view = parent.gameObject.AddComponent<LatteArtOverlayView>();
            var so = new SerializedObject(view);
            so.FindProperty("overlayRoot").objectReferenceValue = root;
            so.FindProperty("titleText").objectReferenceValue = title;
            so.FindProperty("subtitleText").objectReferenceValue = subtitle;
            so.FindProperty("cupCanvasRawImage").objectReferenceValue = foamRaw;
            so.FindProperty("accuracyText").objectReferenceValue = accTxt;
            so.FindProperty("heartPatternButton").objectReferenceValue = heartBtn;
            so.FindProperty("leafPatternButton").objectReferenceValue = leafBtn;
            so.FindProperty("tulipPatternButton").objectReferenceValue = tulipBtn;
            so.FindProperty("clearButton").objectReferenceValue = clearBtn;
            so.FindProperty("autoPourButton").objectReferenceValue = autoBtn;
            so.FindProperty("confirmButton").objectReferenceValue = confirmBtn;
            so.FindProperty("skipButton").objectReferenceValue = skipBtn;
            so.FindProperty("modalAnimator").objectReferenceValue = modalAnim;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static RecipeBookOverlayView BuildRecipeBookOverlay(Transform parent)
        {
            // Variant A: Open Two-Page Barista Recipe Book
            var root = CreateModalBackdrop(parent, "RecipeBookOverlayRoot");

            Sprite coverSp = GetBrass("ui_journal_cover");
            var cover = CreateImage(root.transform, "RecipeBookCover", Color.white, coverSp);
            cover.type = coverSp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            var coverRt = cover.rectTransform;
            coverRt.anchorMin = new Vector2(0.5f, 0.5f);
            coverRt.anchorMax = new Vector2(0.5f, 0.5f);
            coverRt.pivot = new Vector2(0.5f, 0.5f);
            coverRt.sizeDelta = new Vector2(1480f, 890f);

            // ====== LEFT PARCHMENT PAGE: Progress + 5 Ribbon Category Tabs + Sepia Index + Close ======
            var leftPage = CreateImage(cover.transform, "LeftRecipePage", Color.white, GetBrass("ui_journal_page_left"));
            leftPage.rectTransform.anchorMin = new Vector2(0.025f, 0.045f);
            leftPage.rectTransform.anchorMax = new Vector2(0.498f, 0.955f);
            leftPage.rectTransform.offsetMin = Vector2.zero;
            leftPage.rectTransform.offsetMax = Vector2.zero;

            var leftVlg = leftPage.gameObject.AddComponent<VerticalLayoutGroup>();
            leftVlg.padding = new RectOffset(36, 28, 28, 24);
            leftVlg.spacing = 10f;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = true;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false;

            var progress = CreateText(leftPage.transform, "ProgressText", "Книга рецептов · Открыто 0 из 26", 25, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
            SetLayoutHeight(progress.gameObject, 38f);

            // 5 Ribbon Category Filter Tabs
            var tabsRow = new GameObject("RecipeTabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            tabsRow.transform.SetParent(leftPage.transform, false);
            SetLayoutHeight(tabsRow, 42f);
            var tHlg = tabsRow.GetComponent<HorizontalLayoutGroup>();
            tHlg.spacing = 6f;
            tHlg.childControlWidth = true;
            tHlg.childControlHeight = true;
            tHlg.childForceExpandWidth = true;
            tHlg.childForceExpandHeight = true;

            var (tabAllBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabRecAll", "Все", 16);
            var (tabCoffeeBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabRecCoffee", "Кофе", 16);
            var (tabTeaBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabRecTea", "Чай", 16);
            var (tabIcedBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabRecIced", "Айс", 16);
            var (tabSigBtn, _) = CreateRibbonFilterTabButton(tabsRow.transform, "TabRecSignature", "Фирм.", 16);

            var listContent = CreateVerticalScrollList(leftPage.transform, "RecipesScroll", new Color(0.76f, 0.68f, 0.56f, 0.24f));
            var (closeBtn, _) = CreateButton(leftPage.transform, "CloseBookButton", "Закрыть книгу", Color.white, 64f, 23, "ui_enamel_btn_crimson");

            // ====== RIGHT PARCHMENT PAGE: Illustrated Drink Preview + Ingredients + 5 Flavor Bars ======
            var rightPage = CreateImage(cover.transform, "RightRecipePage", Color.white, GetBrass("ui_journal_page_right"));
            rightPage.rectTransform.anchorMin = new Vector2(0.502f, 0.045f);
            rightPage.rectTransform.anchorMax = new Vector2(0.975f, 0.955f);
            rightPage.rectTransform.offsetMin = Vector2.zero;
            rightPage.rectTransform.offsetMax = Vector2.zero;

            var rightVlg = rightPage.gameObject.AddComponent<VerticalLayoutGroup>();
            rightVlg.padding = new RectOffset(32, 36, 26, 24);
            rightVlg.spacing = 10f;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = true;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            // Framed Illustration Box
            var artFrame = CreateImage(rightPage.transform, "DrinkIllustrationFrame", new Color(0.88f, 0.80f, 0.67f, 0.55f), GetBrass("ui_parchment_row"));
            artFrame.type = Image.Type.Sliced;
            SetLayoutHeight(artFrame.gameObject, 250f);

            var detailCupImg = CreateImage(artFrame.transform, "DetailCupImage", Color.white, GetDrink("drink_espresso"));
            detailCupImg.preserveAspect = true;
            detailCupImg.rectTransform.anchorMin = new Vector2(0.14f, 0.06f);
            detailCupImg.rectTransform.anchorMax = new Vector2(0.86f, 0.94f);
            detailCupImg.rectTransform.offsetMin = Vector2.zero;
            detailCupImg.rectTransform.offsetMax = Vector2.zero;

            var unknownBadge = CreateText(artFrame.transform, "DetailUnknownBadge", "?", 74, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            StretchFull(unknownBadge.rectTransform);
            unknownBadge.gameObject.SetActive(false);

            // Title & Price Row
            var titleRow = new GameObject("DetailTitleRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            titleRow.transform.SetParent(rightPage.transform, false);
            SetLayoutHeight(titleRow, 40f);
            var dtHlg = titleRow.GetComponent<HorizontalLayoutGroup>();
            dtHlg.spacing = 10f;
            dtHlg.childControlWidth = true;
            dtHlg.childControlHeight = true;
            dtHlg.childForceExpandWidth = false;

            var detailTitle = CreateText(titleRow.transform, "DetailTitle", "Эспрессо", 27, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
            detailTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var detailPrice = CreateText(titleRow.transform, "DetailPrice", "₽ 100", 25, FontStyle.Bold, new Color(0.58f, 0.30f, 0.08f, 1f), TextAnchor.MiddleRight);
            var dpLe = detailPrice.gameObject.AddComponent<LayoutElement>();
            dpLe.minWidth = 110f;
            dpLe.preferredWidth = 130f;

            var detailDesc = CreateText(rightPage.transform, "DetailDescription", "Выберите рецепт слева, чтобы изучить заметки бариста.", 18, FontStyle.Italic, ColInkWarm, TextAnchor.UpperLeft);
            SetLayoutHeight(detailDesc.gameObject, 52f);

            var ingHeader = CreateText(rightPage.transform, "IngredientsHeader", "СОСТАВ НАПИТКА", 15, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(ingHeader.gameObject, 22f);

            var ingGridGo = new GameObject("DetailIngredientsContainer", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            ingGridGo.transform.SetParent(rightPage.transform, false);
            SetLayoutHeight(ingGridGo, 102f);
            var ingGrid = ingGridGo.GetComponent<GridLayoutGroup>();
            ingGrid.cellSize = new Vector2(284f, 44f);
            ingGrid.spacing = new Vector2(10f, 8f);
            ingGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            ingGrid.constraintCount = 2;

            var flavHeader = CreateText(rightPage.transform, "FlavorHeader", "ПРОФИЛЬ ВКУСА", 15, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(flavHeader.gameObject, 22f);

            string[] flavorNames = { "Тепло", "Бодрость", "Сладость", "Пряность", "Мягкость" };
            Color[] flavorColors =
            {
                new Color(0.84f, 0.38f, 0.18f, 1f),
                new Color(0.52f, 0.32f, 0.16f, 1f),
                new Color(0.88f, 0.62f, 0.20f, 1f),
                new Color(0.74f, 0.34f, 0.22f, 1f),
                new Color(0.62f, 0.50f, 0.32f, 1f),
            };
            var flavorFills = new List<Image>();
            var flavorVals = new List<Text>();

            for (int i = 0; i < flavorNames.Length; i++)
            {
                var fRow = new GameObject($"FlavorRow_{i}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                fRow.transform.SetParent(rightPage.transform, false);
                SetLayoutHeight(fRow, 28f);
                var fHlg = fRow.GetComponent<HorizontalLayoutGroup>();
                fHlg.spacing = 10f;
                fHlg.childAlignment = TextAnchor.MiddleLeft;
                fHlg.childControlWidth = true;
                fHlg.childControlHeight = true;
                fHlg.childForceExpandWidth = false;

                var fLbl = CreateText(fRow.transform, "Label", flavorNames[i], 17, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
                var fLblLe = fLbl.gameObject.AddComponent<LayoutElement>();
                fLblLe.minWidth = 108f;
                fLblLe.preferredWidth = 108f;

                var track = CreateImage(fRow.transform, "Track", new Color(0.74f, 0.66f, 0.54f, 0.65f), _whiteSprite);
                var trackLe = track.gameObject.AddComponent<LayoutElement>();
                trackLe.flexibleWidth = 1f;
                trackLe.minHeight = 16f;
                trackLe.preferredHeight = 16f;

                var fill = CreateImage(track.transform, "Fill", flavorColors[i], _whiteSprite);
                StretchFull(fill.rectTransform);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.fillAmount = 0f;

                var valTxt = CreateText(fRow.transform, "Value", "0/5", 16, FontStyle.Bold, ColInkWarm, TextAnchor.MiddleRight);
                var valLe = valTxt.gameObject.AddComponent<LayoutElement>();
                valLe.minWidth = 44f;
                valLe.preferredWidth = 44f;

                flavorFills.Add(fill);
                flavorVals.Add(valTxt);
            }

            // Crimson satin ribbon bookmark draped down center spine
            var ribbon = CreateImage(cover.transform, "RibbonBookmark", Color.white, GetBrass("ui_ribbon_bookmark"));
            ribbon.raycastTarget = false;
            ribbon.preserveAspect = true;
            ribbon.rectTransform.anchorMin = new Vector2(0.478f, 0.72f);
            ribbon.rectTransform.anchorMax = new Vector2(0.522f, 0.99f);
            ribbon.rectTransform.offsetMin = Vector2.zero;
            ribbon.rectTransform.offsetMax = Vector2.zero;

            var bookModalAnim = AttachModalAnimator(root, coverRt, ModalAnimStyle.OpenBookCover);

            root.SetActive(false);

            var view = parent.gameObject.AddComponent<RecipeBookOverlayView>();
            var so = new SerializedObject(view);
            so.FindProperty("overlayRoot").objectReferenceValue = root;
            so.FindProperty("progressText").objectReferenceValue = progress;
            so.FindProperty("entriesContainer").objectReferenceValue = listContent;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("uiWhiteSprite").objectReferenceValue = _whiteSprite;
            so.FindProperty("rowCardSprite").objectReferenceValue = GetBrass("ui_parchment_row");
            so.FindProperty("actionButtonSprite").objectReferenceValue = GetBrass("ui_enamel_btn_crimson");
            so.FindProperty("rowTextColor").colorValue = ColInkSepia;
            so.FindProperty("tabAllButton").objectReferenceValue = tabAllBtn;
            so.FindProperty("tabCoffeeButton").objectReferenceValue = tabCoffeeBtn;
            so.FindProperty("tabTeaButton").objectReferenceValue = tabTeaBtn;
            so.FindProperty("tabIcedButton").objectReferenceValue = tabIcedBtn;
            so.FindProperty("tabSignatureButton").objectReferenceValue = tabSigBtn;
            so.FindProperty("detailPageRoot").objectReferenceValue = rightPage.gameObject;
            so.FindProperty("detailCupImage").objectReferenceValue = detailCupImg;
            so.FindProperty("detailUnknownBadgeText").objectReferenceValue = unknownBadge;
            so.FindProperty("detailTitleText").objectReferenceValue = detailTitle;
            so.FindProperty("detailPriceText").objectReferenceValue = detailPrice;
            so.FindProperty("detailDescriptionText").objectReferenceValue = detailDesc;
            so.FindProperty("detailIngredientsContainer").objectReferenceValue = ingGridGo.transform;
            AssignObjectList(so.FindProperty("flavorBarFills"), flavorFills);
            AssignObjectList(so.FindProperty("flavorValueTexts"), flavorVals);
            so.FindProperty("modalAnimator").objectReferenceValue = bookModalAnim;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static DawnSummaryView BuildDawnSummaryOverlay(Transform parent)
        {
            // Variant 5A: Open Two-Page Barista Journal Dawn Report (matching Main Menu & Recipe Book!)
            var root = CreateModalBackdrop(parent, "DawnSummaryOverlayRoot");

            Sprite coverSp = GetBrass("ui_journal_cover");
            var cover = CreateImage(root.transform, "DawnJournalCover", Color.white, coverSp);
            cover.type = coverSp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            var coverRt = cover.rectTransform;
            coverRt.anchorMin = new Vector2(0.5f, 0.5f);
            coverRt.anchorMax = new Vector2(0.5f, 0.5f);
            coverRt.pivot = new Vector2(0.5f, 0.5f);
            coverRt.sizeDelta = new Vector2(1440f, 840f);

            // ====== LEFT PARCHMENT PAGE: Title, Star Rating, Rolling Coin Ledger & Wax Seal ======
            var leftPage = CreateImage(cover.transform, "DawnLeftPage", Color.white, GetBrass("ui_journal_page_left"));
            leftPage.rectTransform.anchorMin = new Vector2(0.025f, 0.045f);
            leftPage.rectTransform.anchorMax = new Vector2(0.498f, 0.955f);
            leftPage.rectTransform.offsetMin = Vector2.zero;
            leftPage.rectTransform.offsetMax = Vector2.zero;

            var leftVlg = leftPage.gameObject.AddComponent<VerticalLayoutGroup>();
            leftVlg.padding = new RectOffset(42, 32, 34, 28);
            leftVlg.spacing = 10f;
            leftVlg.childControlWidth = true;
            leftVlg.childControlHeight = true;
            leftVlg.childForceExpandWidth = true;
            leftVlg.childForceExpandHeight = false;

            var tagLbl = CreateText(leftPage.transform, "JournalDawnTag", "СТАНЦИОННЫЙ ЖУРНАЛ · 05:00", 16, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(tagLbl.gameObject, 24f);

            var title = CreateText(leftPage.transform, "Title", "Рассвет · Итоги ночи", 30, FontStyle.Bold, ColInkSepia, TextAnchor.MiddleLeft);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 22;
            title.resizeTextMaxSize = 30;
            SetLayoutHeight(title.gameObject, 46f);

            var starsBadge = CreateText(leftPage.transform, "StarsBadge", "★★★★★  5,0", 28, FontStyle.Bold, new Color(0.72f, 0.48f, 0.10f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(starsBadge.gameObject, 40f);

            var topRule = CreateImage(leftPage.transform, "TopBrassRule", new Color(0.62f, 0.44f, 0.22f, 0.65f), _whiteSprite);
            SetLayoutHeight(topRule.gameObject, 3f);

            // Clean 5-row Barista Ledger Table
            Text CreateLedgerRow(string rowName, string label, string defaultVal, bool isTotal)
            {
                var rowBg = CreateImage(
                    leftPage.transform,
                    rowName,
                    isTotal ? new Color(0.78f, 0.66f, 0.44f, 0.34f) : new Color(0.84f, 0.76f, 0.62f, 0.24f),
                    GetBrass("ui_parchment_row"));
                rowBg.type = Image.Type.Sliced;
                SetLayoutHeight(rowBg.gameObject, isTotal ? 64f : 52f);

                var hlg = rowBg.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(18, 18, 6, 6);
                hlg.spacing = 10f;
                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;

                var lblTxt = CreateText(
                    rowBg.transform,
                    "Label",
                    label,
                    isTotal ? 22 : 20,
                    isTotal ? FontStyle.Bold : FontStyle.Normal,
                    ColInkSepia,
                    TextAnchor.MiddleLeft);
                lblTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                var valTxt = CreateText(
                    rowBg.transform,
                    "Value",
                    defaultVal,
                    isTotal ? 28 : 22,
                    FontStyle.Bold,
                    isTotal ? new Color(0.11f, 0.42f, 0.22f, 1f) : ColInkWarm,
                    TextAnchor.MiddleRight);
                var vLe = valTxt.gameObject.AddComponent<LayoutElement>();
                vLe.minWidth = 170f;
                vLe.preferredWidth = 220f;
                return valTxt;
            }

            var guestsVal = CreateLedgerRow("RowGuests", "Гостей обслужено", "0", false);
            var revenueVal = CreateLedgerRow("RowRevenue", "Выручка за напитки", "₽ 0", false);
            var tipsVal = CreateLedgerRow("RowTips", "Чаевые благодарных гостей", "₽ 0", false);
            var discVal = CreateLedgerRow("RowDiscovery", "Бонус за новые рецепты", "₽ 0", false);

            var ledgerRule = CreateImage(leftPage.transform, "LedgerDivider", new Color(0.56f, 0.38f, 0.18f, 0.72f), _whiteSprite);
            SetLayoutHeight(ledgerRule.gameObject, 3f);

            var totalVal = CreateLedgerRow("RowTotal", "ИТОГО ЗА СМЕНУ", "₽ 0", true);

            // Flexible spacer + Bottom Wax Seal Stamp ("05:00")
            var leftSpacer = new GameObject("LeftSpacer", typeof(RectTransform), typeof(LayoutElement));
            leftSpacer.transform.SetParent(leftPage.transform, false);
            leftSpacer.GetComponent<LayoutElement>().flexibleHeight = 1f;

            var sealRow = new GameObject("WaxSealFooter", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            sealRow.transform.SetParent(leftPage.transform, false);
            SetLayoutHeight(sealRow, 92f);
            var sealHlg = sealRow.GetComponent<HorizontalLayoutGroup>();
            sealHlg.spacing = 16f;
            sealHlg.childAlignment = TextAnchor.MiddleLeft;
            sealHlg.childControlWidth = true;
            sealHlg.childControlHeight = true;
            sealHlg.childForceExpandWidth = false;

            var dawnWax = CreateImage(sealRow.transform, "DawnWaxSeal", Color.white, GetBrass("ui_wax_seal"));
            dawnWax.preserveAspect = true;
            var waxLe = dawnWax.gameObject.AddComponent<LayoutElement>();
            waxLe.minWidth = 88f;
            waxLe.preferredWidth = 88f;
            waxLe.minHeight = 88f;
            waxLe.preferredHeight = 88f;
            var waxTimeTxt = CreateText(dawnWax.transform, "SealTime", "05:00", 19, FontStyle.Bold, new Color(0.99f, 0.90f, 0.80f, 1f), TextAnchor.MiddleCenter);
            StretchFull(waxTimeTxt.rectTransform);

            var stampNote = CreateText(sealRow.transform, "StampNote", "Смена закрыта и записана\nв станционный журнал бариста.", 18, FontStyle.Italic, ColInkWarm, TextAnchor.MiddleLeft);
            stampNote.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // Hidden legacy statsText kept wired so existing checks stay 100% satisfied
            var stats = CreateText(leftPage.transform, "Stats", "", 18, FontStyle.Normal, ColInkSepia, TextAnchor.UpperLeft);
            stats.gameObject.SetActive(false);

            // ====== RIGHT PARCHMENT PAGE: Discovered Recipes, Story Notes & Emerald Next-Night Button ======
            var rightPage = CreateImage(cover.transform, "DawnRightPage", Color.white, GetBrass("ui_journal_page_right"));
            rightPage.rectTransform.anchorMin = new Vector2(0.502f, 0.045f);
            rightPage.rectTransform.anchorMax = new Vector2(0.975f, 0.955f);
            rightPage.rectTransform.offsetMin = Vector2.zero;
            rightPage.rectTransform.offsetMax = Vector2.zero;

            var rightVlg = rightPage.gameObject.AddComponent<VerticalLayoutGroup>();
            rightVlg.padding = new RectOffset(36, 42, 34, 28);
            rightVlg.spacing = 12f;
            rightVlg.childControlWidth = true;
            rightVlg.childControlHeight = true;
            rightVlg.childForceExpandWidth = true;
            rightVlg.childForceExpandHeight = false;

            var discHeader = CreateText(rightPage.transform, "DiscoveriesHeader", "ОТКРЫТЫЕ РЕЦЕПТЫ", 17, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(discHeader.gameObject, 26f);

            var discCard = CreateImage(rightPage.transform, "DiscoveriesCard", new Color(0.90f, 0.83f, 0.70f, 0.45f), GetBrass("ui_parchment_row"));
            discCard.type = Image.Type.Sliced;
            SetLayoutHeight(discCard.gameObject, 175f);
            var disc = CreateText(discCard.transform, "Discoveries", "", 20, FontStyle.Normal, new Color(0.14f, 0.36f, 0.20f, 1f), TextAnchor.UpperLeft);
            StretchFull(disc.rectTransform, 18f);

            var notesHeader = CreateText(rightPage.transform, "StoryNotesHeader", "ЗАМЕТКИ НОЧНОГО ПЕРРОНА", 17, FontStyle.Bold, new Color(0.48f, 0.32f, 0.14f, 1f), TextAnchor.MiddleLeft);
            SetLayoutHeight(notesHeader.gameObject, 26f);

            var notesCard = CreateImage(rightPage.transform, "StoryNotesCard", new Color(0.90f, 0.83f, 0.70f, 0.45f), GetBrass("ui_parchment_row"));
            notesCard.type = Image.Type.Sliced;
            var notesCardLe = notesCard.gameObject.AddComponent<LayoutElement>();
            notesCardLe.minHeight = 200f;
            notesCardLe.preferredHeight = 310f;
            notesCardLe.flexibleHeight = 1f;
            var notes = CreateText(notesCard.transform, "StoryNotes", "", 20, FontStyle.Italic, ColInkWarm, TextAnchor.UpperLeft);
            StretchFull(notes.rectTransform, 18f);

            var (contBtn, contLbl) = CreateButton(rightPage.transform, "ContinueButton", "К следующей ночи →", ColSuccessSoft, 84f, 26, "ui_enamel_btn_green");

            // Crimson satin ribbon bookmark draped down center spine
            var ribbon = CreateImage(cover.transform, "DawnRibbonBookmark", Color.white, GetBrass("ui_ribbon_bookmark"));
            ribbon.raycastTarget = false;
            ribbon.preserveAspect = true;
            ribbon.rectTransform.anchorMin = new Vector2(0.478f, 0.72f);
            ribbon.rectTransform.anchorMax = new Vector2(0.522f, 0.99f);
            ribbon.rectTransform.offsetMin = Vector2.zero;
            ribbon.rectTransform.offsetMax = Vector2.zero;

            var dawnModalAnim = AttachModalAnimator(root, coverRt, ModalAnimStyle.OpenBookCover);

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
            so.FindProperty("modalAnimator").objectReferenceValue = dawnModalAnim;
            so.FindProperty("starsBadgeText").objectReferenceValue = starsBadge;
            so.FindProperty("guestsValueText").objectReferenceValue = guestsVal;
            so.FindProperty("revenueValueText").objectReferenceValue = revenueVal;
            so.FindProperty("tipsValueText").objectReferenceValue = tipsVal;
            so.FindProperty("discoveryValueText").objectReferenceValue = discVal;
            so.FindProperty("totalValueText").objectReferenceValue = totalVal;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static (GameObject root, Button resumeBtn, Button mainMenuBtn, Toggle simpToggle) BuildPauseOverlay(Transform parent)
        {
            // Variant A: Hanging Brass-Chain Café Door Sign «ПЕРЕРЫВ»
            var backdrop = CreateImage(parent, "PauseOverlayRoot", new Color(0.03f, 0.04f, 0.08f, 0.62f), _whiteSprite);
            StretchFull(backdrop.rectTransform);
            var root = backdrop.gameObject;

            Sprite signSp = GetBrass("ui_door_sign_pause");
            var signImg = CreateImage(root.transform, "PauseDoorSign", Color.white, signSp);
            signImg.type = signSp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            var signRt = signImg.rectTransform;
            signRt.anchorMin = new Vector2(0.5f, 0.94f);
            signRt.anchorMax = new Vector2(0.5f, 0.94f);
            signRt.pivot = new Vector2(0.5f, 1.0f);
            signRt.sizeDelta = new Vector2(580f, 620f);
            signRt.anchoredPosition = Vector2.zero;

            var hangingAnim = signImg.gameObject.AddComponent<HangingSignAnimator>();
            var animSo = new SerializedObject(hangingAnim);
            animSo.FindProperty("signRect").objectReferenceValue = signRt;
            animSo.ApplyModifiedPropertiesWithoutUndo();

            var vlg = signImg.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(48, 48, 96, 44);
            vlg.spacing = 16f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = CreateText(signImg.transform, "Title", "ПЕРЕРЫВ", 42, FontStyle.Bold, ColAmberSoft, TextAnchor.MiddleCenter);
            SetLayoutHeight(title.gameObject, 52f);

            var sub = CreateText(signImg.transform, "Subtitle", "«Вернусь через 5 минут»", 19, FontStyle.Italic, ColMuted, TextAnchor.MiddleCenter);
            SetLayoutHeight(sub.gameObject, 32f);

            var simpToggle = CreateToggle(signImg.transform, "PauseSimplifiedToggle", "Упрощённая варка (1 тап)", 58f, ColCream);
            var (resumeBtn, _) = CreateButton(signImg.transform, "ResumeButton", "Продолжить смену", ColSuccessSoft, 88f, 26, "ui_enamel_btn_green");
            var (menuBtn, _) = CreateButton(signImg.transform, "MainMenuButton", "Сохранить и выйти в меню", ColDangerSoft, 84f, 23, "ui_enamel_btn_crimson");

            root.SetActive(false);
            return (root, resumeBtn, menuBtn, simpToggle);
        }

        #endregion

        #region UI & Scene Helpers

        private static void CreateEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static UiSoundFeedbackManager CreateUiSoundFeedbackManager()
        {
            var go = new GameObject("UiSoundFeedbackManager", typeof(AudioSource), typeof(UiSoundFeedbackManager));
            var src = go.GetComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;

            var mgr = go.GetComponent<UiSoundFeedbackManager>();
            var so = new SerializedObject(mgr);
            so.FindProperty("sfxSource").objectReferenceValue = src;
            so.FindProperty("hoverTickClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_ui_hover.wav");
            so.FindProperty("clickTickClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_ui_click.wav");
            so.FindProperty("pageFlipClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ProjectRoot + "/Audio/SFX/sfx_page_flip.wav");
            so.ApplyModifiedPropertiesWithoutUndo();
            return mgr;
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

        private static (Button button, Text label) CreateButton(Transform parent, string name, string text, Color bgColor, float height, int fontSize, string brassSpriteKey = "ui_enamel_btn_amber")
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            Sprite sp = GetBrass(brassSpriteKey);
            img.sprite = sp;
            img.type = sp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            img.color = sp != _whiteSprite ? Color.white : bgColor;

            var lbl = CreateText(go.transform, "Label", text, fontSize, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform, 10f);

            var btn = go.GetComponent<Button>();
            return (btn, lbl);
        }

        private static (Button button, Text label) CreateCompactButton(Transform parent, string name, string text, Color bgColor, float width, float height, int fontSize)
        {
            var (btn, lbl) = CreateButton(parent, name, text, bgColor, height, fontSize, "ui_enamel_btn_green");
            var le = btn.GetComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            return (btn, lbl);
        }

        private static (Button button, Text label) CreateEnamelButtonAnchored(Transform parent, string name, string text, string spriteKey, Vector2 anchorMin, Vector2 anchorMax, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.GetComponent<Image>();
            Sprite sp = GetBrass(spriteKey);
            img.sprite = sp;
            img.type = sp != _whiteSprite ? Image.Type.Sliced : Image.Type.Simple;
            img.color = Color.white;

            var lbl = CreateText(go.transform, "Label", text, fontSize, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform, 8f);
            return (go.GetComponent<Button>(), lbl);
        }

        private static (Button button, Text label) CreateJournalEntryButton(Transform parent, string name, string text, float height, int fontSize, Color textColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            SetLayoutHeight(go, height);

            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = new Color(0.72f, 0.50f, 0.24f, 0.08f);

            var divider = CreateImage(go.transform, "Divider", new Color(0.56f, 0.39f, 0.20f, 0.38f), _whiteSprite);
            divider.raycastTarget = false;
            divider.rectTransform.anchorMin = new Vector2(0f, 0f);
            divider.rectTransform.anchorMax = new Vector2(1f, 0.025f);
            divider.rectTransform.offsetMin = Vector2.zero;
            divider.rectTransform.offsetMax = Vector2.zero;

            var lbl = CreateText(go.transform, "Label", text, fontSize, FontStyle.Bold, textColor, TextAnchor.MiddleLeft);
            StretchFull(lbl.rectTransform, 14f);

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.0f, 0.94f, 0.80f, 1f);
            colors.pressedColor = new Color(0.90f, 0.80f, 0.62f, 1f);
            btn.colors = colors;
            return (btn, lbl);
        }

        private static Image CreateBrassPill(Transform parent, string name, float width)
        {
            var img = CreateImage(parent, name, Color.white, GetBrass("ui_brass_pill"));
            img.type = Image.Type.Sliced;
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;

            var hlg = img.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 6, 6);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            return img;
        }

        private static Image CreateIconInRow(Transform parent, string name, Sprite icon, float size)
        {
            var img = CreateImage(parent, name, icon != null ? Color.white : ColAmberSoft, icon != null ? icon : _whiteSprite);
            img.preserveAspect = true;
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minWidth = size;
            le.preferredWidth = size;
            le.minHeight = size;
            le.preferredHeight = size;
            return img;
        }

        private static Button CreateBrassRoundIconButton(Transform parent, string name, Sprite icon, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(TactileFeelAnimator));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = size;
            le.preferredWidth = size;
            le.minHeight = size;
            le.preferredHeight = size;

            var bg = go.GetComponent<Image>();
            bg.sprite = GetBrass("ui_brass_round_btn");
            bg.preserveAspect = true;
            bg.color = Color.white;

            if (icon != null)
            {
                var ic = CreateImage(go.transform, "Icon", Color.white, icon);
                ic.raycastTarget = false;
                ic.preserveAspect = true;
                ic.rectTransform.anchorMin = new Vector2(0.22f, 0.22f);
                ic.rectTransform.anchorMax = new Vector2(0.78f, 0.78f);
                ic.rectTransform.offsetMin = Vector2.zero;
                ic.rectTransform.offsetMax = Vector2.zero;
            }
            return go.GetComponent<Button>();
        }

        private static (Button button, Text label) CreateShelfTabButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 46f;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            Sprite tabSp = GetBrass("ui_ribbon_tab");
            img.sprite = tabSp != _whiteSprite ? tabSp : GetBrass("ui_brass_pill");
            img.type = Image.Type.Sliced;
            img.color = Color.white;

            var lbl = CreateText(go.transform, "Label", label, 18, FontStyle.Bold, new Color(1.00f, 0.949f, 0.824f, 1f), TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform, 4f);
            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.02f, 0.94f, 1f);
            colors.pressedColor = new Color(0.92f, 0.88f, 0.80f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.75f, 0.72f, 0.68f, 0.95f);
            btn.colors = colors;
            return (btn, lbl);
        }

        private static (Button button, Text label) CreateRibbonFilterTabButton(Transform parent, string name, string label, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 40f;
            le.preferredHeight = 46f;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            Sprite tabSp = GetBrass("ui_ribbon_tab");
            img.sprite = tabSp != _whiteSprite ? tabSp : GetBrass("ui_brass_pill");
            img.type = Image.Type.Sliced;
            img.color = Color.white;

            var lbl = CreateText(go.transform, "Label", label, fontSize, FontStyle.Bold, ColCream, TextAnchor.MiddleCenter);
            StretchFull(lbl.rectTransform, 4f);
            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.03f, 0.96f, 1f);
            colors.pressedColor = new Color(0.90f, 0.85f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            btn.colors = colors;
            return (btn, lbl);
        }

        private static (GameObject root, Transform gridContent) CreateShelfGridPanel(Transform parent, string name)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(parent, false);
            StretchFull(scrollGo.GetComponent<RectTransform>());
            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = new Color(0.06f, 0.03f, 0.02f, 0.16f);

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            StretchFull(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Image>().sprite = _whiteSprite;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            var content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            var grid = content.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(8, 8, 6, 8);
            grid.cellSize = new Vector2(148f, 122f);
            grid.spacing = new Vector2(10f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.Flexible;

            var csf = content.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 28f;

            return (scrollGo, content.transform);
        }

        private static Toggle CreateToggle(Transform parent, string name, string labelText, float height, Color? textColor = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Toggle), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            SetLayoutHeight(go, height);

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var box = CreateImage(go.transform, "Background", Color.white, GetBrass("ui_wood_tile_btn"));
            box.type = Image.Type.Sliced;
            var boxLe = box.gameObject.AddComponent<LayoutElement>();
            boxLe.minWidth = 44f;
            boxLe.preferredWidth = 44f;
            boxLe.flexibleWidth = 0f;
            boxLe.minHeight = 44f;
            boxLe.preferredHeight = 44f;
            boxLe.flexibleHeight = 0f;
            var check = CreateImage(box.transform, "Checkmark", ColAmber, _whiteSprite);
            check.rectTransform.anchorMin = new Vector2(0.22f, 0.22f);
            check.rectTransform.anchorMax = new Vector2(0.78f, 0.78f);
            check.rectTransform.offsetMin = Vector2.zero;
            check.rectTransform.offsetMax = Vector2.zero;

            var lbl = CreateText(go.transform, "Label", labelText, 21, FontStyle.Bold, textColor ?? ColCream, TextAnchor.MiddleLeft);
            var lblLe = lbl.gameObject.AddComponent<LayoutElement>();
            lblLe.flexibleWidth = 1f;
            lblLe.minHeight = height;
            lblLe.preferredHeight = height;
            lblLe.flexibleHeight = 0f;

            var toggle = go.GetComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            toggle.isOn = false;
            return toggle;
        }

        private static Slider CreateSlider(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.85f;

            var bg = CreateImage(go.transform, "Background", new Color(0.54f, 0.42f, 0.26f, 0.85f), GetBrass("ui_brass_pill"));
            bg.type = Image.Type.Sliced;
            bg.rectTransform.anchorMin = new Vector2(0f, 0.36f);
            bg.rectTransform.anchorMax = new Vector2(1f, 0.64f);
            bg.rectTransform.offsetMin = Vector2.zero;
            bg.rectTransform.offsetMax = Vector2.zero;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            fillArea.GetComponent<RectTransform>().anchorMin = new Vector2(0f, 0.36f);
            fillArea.GetComponent<RectTransform>().anchorMax = new Vector2(1f, 0.64f);
            fillArea.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            fillArea.GetComponent<RectTransform>().offsetMax = Vector2.zero;

            var fill = CreateImage(fillArea.transform, "Fill", ColAmber, _whiteSprite);
            StretchFull(fill.rectTransform);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            var hRt = handleArea.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.offsetMin = new Vector2(18f, 0f);
            hRt.offsetMax = new Vector2(-18f, 0f);

            var handle = CreateImage(handleArea.transform, "Handle", Color.white, GetBrass("ui_brass_round_btn"));
            handle.preserveAspect = true;
            handle.rectTransform.sizeDelta = new Vector2(34f, 34f);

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

        private static Transform CreateVerticalScrollList(Transform parent, string name, Color? backdropColor = null)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(parent, false);
            var le = scrollGo.GetComponent<LayoutElement>();
            le.minHeight = 320f;
            le.preferredHeight = 460f;
            le.flexibleHeight = 1f;

            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = backdropColor ?? new Color(0.08f, 0.08f, 0.10f, 0.78f);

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
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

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

        private static Transform CreateTwoColumnGridScrollList(Transform parent, string name, Vector2 cellSize, Vector2 spacing, Color backdropColor)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(parent, false);
            var le = scrollGo.GetComponent<LayoutElement>();
            le.minHeight = 360f;
            le.preferredHeight = 490f;
            le.flexibleHeight = 1f;

            var bg = scrollGo.GetComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = backdropColor;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            StretchFull(viewport.GetComponent<RectTransform>());
            viewport.GetComponent<Image>().sprite = _whiteSprite;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            var content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            var grid = content.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(14, 14, 12, 12);
            grid.cellSize = cellSize;
            grid.spacing = spacing;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;

            var csf = content.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 36f;

            return content.transform;
        }

        private static ModalTransitionAnimator AttachModalAnimator(GameObject overlayRoot, RectTransform cardRect, ModalAnimStyle style)
        {
            var backdropCg = overlayRoot.GetComponent<CanvasGroup>() ?? overlayRoot.AddComponent<CanvasGroup>();
            var cardCg = cardRect != null ? (cardRect.GetComponent<CanvasGroup>() ?? cardRect.gameObject.AddComponent<CanvasGroup>()) : null;
            var anim = overlayRoot.AddComponent<ModalTransitionAnimator>();
            var aSo = new SerializedObject(anim);
            aSo.FindProperty("animStyle").enumValueIndex = (int)style;
            aSo.FindProperty("animatedCard").objectReferenceValue = cardRect;
            aSo.FindProperty("backdropCanvasGroup").objectReferenceValue = backdropCg;
            aSo.FindProperty("cardCanvasGroup").objectReferenceValue = cardCg;
            aSo.ApplyModifiedPropertiesWithoutUndo();
            return anim;
        }

        private static GameObject CreateModalBackdrop(Transform parent, string name)
        {
            var backdrop = CreateImage(parent, name, new Color(0.03f, 0.04f, 0.08f, 0.78f), _whiteSprite);
            StretchFull(backdrop.rectTransform);
            return backdrop.gameObject;
        }

        private static GameObject CreateModalCard(Transform parent, float width, float height)
        {
            var card = CreateImage(parent, "Card", Color.white, GetBrass("ui_brass_modal_panel"));
            card.type = Image.Type.Sliced;
            var rt = card.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(44, 44, 34, 32);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return card.gameObject;
        }

        private static Image CreateDecorPropVisual(Transform parent, string name, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax, bool preserveAspect = true)
        {
            var img = CreateImage(parent, name, Color.white, sprite ?? _whiteSprite);
            img.raycastTarget = false;
            img.preserveAspect = preserveAspect;
            img.rectTransform.anchorMin = anchorMin;
            img.rectTransform.anchorMax = anchorMax;
            img.rectTransform.offsetMin = Vector2.zero;
            img.rectTransform.offsetMax = Vector2.zero;
            img.gameObject.SetActive(false);
            return img;
        }

        private static AnimatedStationWindowView BuildAnimatedExteriorWindow(Transform backdropParent)
        {
            var extRoot = new GameObject("AnimatedExteriorWindowRoot", typeof(RectTransform), typeof(AnimatedStationWindowView));
            extRoot.transform.SetParent(backdropParent, false);
            var extRt = extRoot.GetComponent<RectTransform>();
            extRt.anchorMin = new Vector2(0f, 0.62f);
            extRt.anchorMax = new Vector2(1f, 0.915f);
            extRt.offsetMin = Vector2.zero;
            extRt.offsetMax = Vector2.zero;

            // 1. Dynamic Sky Gradient Backdrop (Indigo Night -> Lavender Twilight -> Apricot Sunrise!)
            var skyImg = CreateImage(extRoot.transform, "SkyGradient", new Color(0.047f, 0.086f, 0.188f, 1f), _whiteSprite);
            skyImg.raycastTarget = false;
            StretchFull(skyImg.rectTransform);

            // 2. Twinkling Stars (18 dots in upper sky)
            var starDots = new List<RectTransform>();
            var starRng = new System.Random(2205);
            for (int i = 0; i < 18; i++)
            {
                var star = CreateImage(extRoot.transform, $"Star_{i}", new Color(1f, 0.96f, 0.82f, 0.85f), GetBrass("ui_ring_circle"));
                star.raycastTarget = false;
                float sx = (float)(starRng.NextDouble() * 0.92 + 0.04);
                float sy = (float)(starRng.NextDouble() * 0.36 + 0.56);
                float sz = (float)(starRng.NextDouble() * 4.5 + 3.0);
                star.rectTransform.anchorMin = new Vector2(sx, sy);
                star.rectTransform.anchorMax = new Vector2(sx, sy);
                star.rectTransform.sizeDelta = new Vector2(sz, sz);
                starDots.Add(star.rectTransform);
            }

            // 3. Arcing Moon / Sunrise Sun Disc
            var moonSunImg = CreateImage(extRoot.transform, "MoonOrSun", new Color(0.92f, 0.95f, 1f, 0.94f), GetIcon("ico_moon") ?? GetBrass("ui_ring_circle"));
            moonSunImg.raycastTarget = false;
            moonSunImg.preserveAspect = true;
            moonSunImg.rectTransform.anchorMin = new Vector2(0.5f, 0.66f);
            moonSunImg.rectTransform.anchorMax = new Vector2(0.5f, 0.66f);
            moonSunImg.rectTransform.sizeDelta = new Vector2(88f, 88f);

            // 4. Slow Drifting Clouds (3 parallax layers)
            var clouds = new List<RectTransform>();
            Sprite cloudSp = GetExterior("ext_cloud");
            float[] cloudX = { -460f, 120f, 640f };
            float[] cloudY = { 170f, 120f, 195f };
            Vector2[] cloudSz = { new Vector2(460f, 185f), new Vector2(540f, 210f), new Vector2(410f, 165f) };
            for (int i = 0; i < 3; i++)
            {
                var cl = CreateImage(extRoot.transform, $"Cloud_{i}", new Color(0.34f, 0.40f, 0.56f, 0.38f), cloudSp ?? _whiteSprite);
                cl.raycastTarget = false;
                cl.preserveAspect = true;
                cl.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                cl.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                cl.rectTransform.sizeDelta = cloudSz[i];
                cl.rectTransform.anchoredPosition = new Vector2(cloudX[i], cloudY[i]);
                clouds.Add(cl.rectTransform);
            }

            // 5. Distant Lit Railway Station Platform & Streetlamps
            Sprite platSp = GetExterior("ext_platform_layer");
            if (platSp != null)
            {
                var platImg = CreateImage(extRoot.transform, "ExteriorPlatformLayer", Color.white, platSp);
                platImg.raycastTarget = false;
                platImg.preserveAspect = false;
                platImg.rectTransform.anchorMin = new Vector2(0f, 0.00f);
                platImg.rectTransform.anchorMax = new Vector2(1f, 0.86f);
                platImg.rectTransform.offsetMin = Vector2.zero;
                platImg.rectTransform.offsetMax = Vector2.zero;
            }

            // 6. Animated Gliding Night Express Train + Warm Headlight Cone!
            Sprite trainSp = GetExterior("ext_train_express");
            var trainImg = CreateImage(extRoot.transform, "ExpressTrain", Color.white, trainSp ?? _whiteSprite);
            trainImg.raycastTarget = false;
            trainImg.preserveAspect = true;
            trainImg.rectTransform.anchorMin = new Vector2(0.5f, 0.34f);
            trainImg.rectTransform.anchorMax = new Vector2(0.5f, 0.34f);
            trainImg.rectTransform.sizeDelta = new Vector2(1500f, 182f);
            trainImg.rectTransform.anchoredPosition = new Vector2(-1400f, 0f);

            var headlight = CreateImage(trainImg.transform, "TrainHeadlightBeam", new Color(1f, 0.90f, 0.62f, 0.45f), GetExterior("ext_sunbeam") ?? _whiteSprite);
            headlight.raycastTarget = false;
            headlight.rectTransform.anchorMin = new Vector2(0.95f, 0.12f);
            headlight.rectTransform.anchorMax = new Vector2(1.22f, 0.72f);
            headlight.rectTransform.offsetMin = Vector2.zero;
            headlight.rectTransform.offsetMax = Vector2.zero;

            // 7. Walking Platform Pedestrians (5 stroll past the café window; swap to umbrellas in rain!)
            var normalPedSprites = new List<Sprite>();
            if (GetExterior("ext_pedestrian_1") != null) normalPedSprites.Add(GetExterior("ext_pedestrian_1"));
            if (GetExterior("ext_pedestrian_2") != null) normalPedSprites.Add(GetExterior("ext_pedestrian_2"));
            if (GetExterior("ext_pedestrian_3") != null) normalPedSprites.Add(GetExterior("ext_pedestrian_3"));

            var umbrellaPedSprites = new List<Sprite>();
            if (GetExterior("ext_pedestrian_umbrella") != null) umbrellaPedSprites.Add(GetExterior("ext_pedestrian_umbrella"));

            var pedestrians = new List<RectTransform>();
            float[] pedX = { -780f, -320f, 180f, 640f, 940f };
            for (int i = 0; i < 5; i++)
            {
                Sprite sp = normalPedSprites.Count > 0 ? normalPedSprites[i % normalPedSprites.Count] : _whiteSprite;
                var ped = CreateImage(extRoot.transform, $"Pedestrian_{i}", Color.white, sp);
                ped.raycastTarget = false;
                ped.preserveAspect = true;
                ped.rectTransform.anchorMin = new Vector2(0.5f, 0.24f);
                ped.rectTransform.anchorMax = new Vector2(0.5f, 0.24f);
                ped.rectTransform.sizeDelta = new Vector2(82f, 138f);
                ped.rectTransform.anchoredPosition = new Vector2(pedX[i], (i % 2 == 0) ? -4f : 6f);
                pedestrians.Add(ped.rectTransform);
            }

            // 8. UI-Space Weather Behind Glass: Diagonal Rain Streaks, Drifting Snowflakes, Translucent Mist, Golden Dawn Sunbeams!
            var rainStreaks = new List<RectTransform>();
            var fxRng = new System.Random(7701);
            for (int i = 0; i < 24; i++)
            {
                var r = CreateImage(extRoot.transform, $"RainStreak_{i}", new Color(0.76f, 0.86f, 0.98f, 0.38f), _whiteSprite);
                r.raycastTarget = false;
                r.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                r.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                r.rectTransform.sizeDelta = new Vector2(2.5f, (float)(fxRng.NextDouble() * 34 + 28));
                r.rectTransform.anchoredPosition = new Vector2((float)(fxRng.NextDouble() * 1900 - 950), (float)(fxRng.NextDouble() * 600 - 300));
                r.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
                r.gameObject.SetActive(false);
                rainStreaks.Add(r.rectTransform);
            }

            var snowFlakes = new List<RectTransform>();
            for (int i = 0; i < 24; i++)
            {
                var sn = CreateImage(extRoot.transform, $"SnowFlake_{i}", new Color(0.96f, 0.98f, 1f, 0.72f), GetBrass("ui_ring_circle"));
                sn.raycastTarget = false;
                float sSz = (float)(fxRng.NextDouble() * 8 + 5);
                sn.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                sn.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                sn.rectTransform.sizeDelta = new Vector2(sSz, sSz);
                sn.rectTransform.anchoredPosition = new Vector2((float)(fxRng.NextDouble() * 1900 - 950), (float)(fxRng.NextDouble() * 600 - 300));
                sn.gameObject.SetActive(false);
                snowFlakes.Add(sn.rectTransform);
            }

            var mistImg = CreateImage(extRoot.transform, "MistLayer", new Color(0.76f, 0.82f, 0.90f, 0.28f), cloudSp ?? _whiteSprite);
            mistImg.raycastTarget = false;
            mistImg.rectTransform.anchorMin = new Vector2(0f, 0.05f);
            mistImg.rectTransform.anchorMax = new Vector2(1f, 0.65f);
            mistImg.rectTransform.offsetMin = Vector2.zero;
            mistImg.rectTransform.offsetMax = Vector2.zero;
            mistImg.gameObject.SetActive(false);

            var sunbeamImg = CreateImage(extRoot.transform, "DawnSunbeamOverlay", new Color(1f, 0.88f, 0.62f, 0f), GetExterior("ext_sunbeam") ?? _whiteSprite);
            sunbeamImg.raycastTarget = false;
            sunbeamImg.preserveAspect = false;
            sunbeamImg.rectTransform.anchorMin = new Vector2(0.05f, 0.00f);
            sunbeamImg.rectTransform.anchorMax = new Vector2(0.95f, 1.00f);
            sunbeamImg.rectTransform.offsetMin = Vector2.zero;
            sunbeamImg.rectTransform.offsetMax = Vector2.zero;

            var awView = extRoot.GetComponent<AnimatedStationWindowView>();
            var awSo = new SerializedObject(awView);
            awSo.FindProperty("skyGradientImage").objectReferenceValue = skyImg;
            awSo.FindProperty("moonOrSunRect").objectReferenceValue = moonSunImg.rectTransform;
            awSo.FindProperty("moonOrSunImage").objectReferenceValue = moonSunImg;
            awSo.FindProperty("moonSprite").objectReferenceValue = GetIcon("ico_moon");
            awSo.FindProperty("sunSprite").objectReferenceValue = GetBrass("ui_ring_circle");
            awSo.FindProperty("sunbeamOverlay").objectReferenceValue = sunbeamImg;
            AssignObjectList(awSo.FindProperty("starDots"), starDots);
            AssignObjectList(awSo.FindProperty("cloudLayers"), clouds);
            awSo.FindProperty("trainRect").objectReferenceValue = trainImg.rectTransform;
            awSo.FindProperty("trainHeadlightBeam").objectReferenceValue = headlight;
            AssignObjectList(awSo.FindProperty("pedestrianWalkers"), pedestrians);
            AssignObjectList(awSo.FindProperty("normalPedestrianSprites"), normalPedSprites);
            AssignObjectList(awSo.FindProperty("umbrellaPedestrianSprites"), umbrellaPedSprites);
            AssignObjectList(awSo.FindProperty("rainStreakElements"), rainStreaks);
            AssignObjectList(awSo.FindProperty("snowFlakeElements"), snowFlakes);
            awSo.FindProperty("mistLayerImage").objectReferenceValue = mistImg;
            awSo.ApplyModifiedPropertiesWithoutUndo();

            return awView;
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
            le.flexibleHeight = 0f;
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
