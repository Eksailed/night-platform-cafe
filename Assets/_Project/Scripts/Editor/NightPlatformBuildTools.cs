using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NightPlatform.Core;
using NightPlatform.Data;
using NightPlatform.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NightPlatform.Editor
{
    public static class NightPlatformBuildTools
    {
        private const string DataRoot = "Assets/_Project/Data";
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string CafeScenePath = "Assets/_Project/Scenes/Cafe.unity";
        private const string WindowsBuildDirectory = "Builds/Windows";
        private const string WindowsBuildOutputPath = WindowsBuildDirectory + "/NightPlatformCafe.exe";
        private const string WebGLBuildDirectory = "Builds/WebGL";
        private const string BundledFontAssetPath = "Assets/_Project/Resources/Fonts/NightPlatformUI.ttf";
        private const long CloudflareMaxAssetBytes = 25L * 1024L * 1024L;

        private const string ProductName = "Ночной перрон";
        private const string CompanyName = "NightPlatform";
        private const string BundleVersion = "1.0.0";
        private const string ApplicationIdentifier = "com.nightplatform.cafe";

        private const int CuratedNightCount = 12;
        private const int MinRainyOrSnowyNights = 4;
        private const float MinTrainArrivalHour = 22f;
        private const float MaxTrainArrivalHour = 29f;

        private static readonly string[] RequiredStoryRewardIds =
        {
            "reward_station_cat",
            "reward_vinyl_ilya"
        };

        private static readonly string[] MainMenuCoreObjectFields =
        {
            "continueButton",
            "continueButtonLabel",
            "newGameButton",
            "quitButton",
            "simplifiedBrewToggle",
            "masterVolumeSlider",
            "statusNoteText"
        };

        private static readonly string[] CafeControllerCoreObjectFields =
        {
            "hudView",
            "customerCounterView",
            "craftStationView",
            "shopOverlayView",
            "recipeBookOverlayView",
            "dawnSummaryView",
            "atmosphereView",
            "audioController",
            "pauseOverlayRoot",
            "resumeButton",
            "mainMenuButton",
            "pauseSimplifiedBrewToggle"
        };

        private static readonly string[] CafeControllerCoreListFields =
        {
            "allIngredients",
            "allRecipes",
            "storyCustomers",
            "genericCustomers",
            "allUpgrades",
            "curatedNights"
        };

        [MenuItem("NightPlatform/Build/Configure Cross-Platform Player Settings")]
        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.bundleVersion = BundleVersion;

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationIdentifier);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, ApplicationIdentifier);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, ApplicationIdentifier);

            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;

            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[NightPlatform][Build] Cross-platform PlayerSettings configured: " +
                $"product='{ProductName}', company='{CompanyName}', version='{BundleVersion}', " +
                $"appId='{ApplicationIdentifier}', orientation=LandscapeOnly, " +
                $"standalone={PlayerSettings.defaultScreenWidth}x{PlayerSettings.defaultScreenHeight} " +
                $"({PlayerSettings.fullScreenMode}, resizable={PlayerSettings.resizableWindow}).");
        }

        [MenuItem("NightPlatform/Build/Build Windows (x64)")]
        public static void BuildWindowsFromBatchMode()
        {
            ConfigurePlayerSettings();

            var missingScenes = new List<string>();
            if (!SceneExists(MainMenuScenePath)) missingScenes.Add(MainMenuScenePath);
            if (!SceneExists(CafeScenePath)) missingScenes.Add(CafeScenePath);

            if (missingScenes.Count > 0)
            {
                Debug.LogError(
                    $"[NightPlatform][Build] Cannot build Windows (x64). Missing required scene(s): {string.Join(", ", missingScenes)}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                return;
            }

            if (!Directory.Exists(WindowsBuildDirectory))
                Directory.CreateDirectory(WindowsBuildDirectory);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainMenuScenePath, CafeScenePath },
                locationPathName = WindowsBuildOutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            double sizeMb = summary.totalSize / (1024d * 1024d);
            string summaryMessage =
                $"[NightPlatform][Build] Windows (x64) build finished: " +
                $"result={summary.result}, output='{summary.outputPath}', " +
                $"totalSize={sizeMb:F2} MB ({summary.totalSize} bytes), " +
                $"totalTime={summary.totalTime.TotalSeconds:F1}s, " +
                $"errors={summary.totalErrors}, warnings={summary.totalWarnings}.";

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(summaryMessage);
            }
            else
            {
                Debug.LogError(summaryMessage);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        [MenuItem("NightPlatform/Build/Build WebGL (Cloudflare)")]
        public static void BuildWebGLFromBatchMode()
        {
            ConfigurePlayerSettings();

            var missingScenes = new List<string>();
            if (!SceneExists(MainMenuScenePath)) missingScenes.Add(MainMenuScenePath);
            if (!SceneExists(CafeScenePath)) missingScenes.Add(CafeScenePath);

            if (missingScenes.Count > 0)
            {
                Debug.LogError(
                    $"[NightPlatform][Build] Cannot build WebGL. Missing required scene(s): {string.Join(", ", missingScenes)}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                return;
            }

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                Debug.LogError(
                    "[NightPlatform][Build] WebGL Build Support module is not installed for this Unity Editor! " +
                    "Install UnitySetup-WebGL-Support-for-Editor-6000.0.58f2.exe first.");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                return;
            }

            ApplyBundledFontToScenes();
            EnsureJournalSpritesImported();
            OptimizeAssetsForWebGL();

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
            PlayerSettings.WebGL.template = "PROJECT:NightPlatform";
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);

            if (Directory.Exists(WebGLBuildDirectory))
                Directory.Delete(WebGLBuildDirectory, true);
            Directory.CreateDirectory(WebGLBuildDirectory);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainMenuScenePath, CafeScenePath },
                locationPathName = WebGLBuildDirectory,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            double sizeMb = summary.totalSize / (1024d * 1024d);
            string summaryMessage =
                $"[NightPlatform][Build] WebGL (Cloudflare) build finished: " +
                $"result={summary.result}, output='{summary.outputPath}', " +
                $"totalSize={sizeMb:F2} MB ({summary.totalSize} bytes), " +
                $"totalTime={summary.totalTime.TotalSeconds:F1}s, " +
                $"errors={summary.totalErrors}, warnings={summary.totalWarnings}.";

            if (summary.result == BuildResult.Succeeded)
            {
                WriteCloudflareHeadersFile(WebGLBuildDirectory);
                AuditCloudflareAssetLimits(WebGLBuildDirectory);
                Debug.Log(summaryMessage);
            }
            else
            {
                Debug.LogError(summaryMessage);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        [MenuItem("NightPlatform/Apply Bundled Cyrillic Font To Scenes")]
        public static void ApplyBundledFontToScenes()
        {
            var fontImporter = AssetImporter.GetAtPath(BundledFontAssetPath) as TrueTypeFontImporter;
            if (fontImporter != null && !fontImporter.includeFontData)
            {
                fontImporter.includeFontData = true;
                fontImporter.SaveAndReimport();
            }

            Font bundledFont = AssetDatabase.LoadAssetAtPath<Font>(BundledFontAssetPath);
            if (bundledFont == null)
            {
                Debug.LogError($"[NightPlatform][Font] Bundled Cyrillic font not found at '{BundledFontAssetPath}'.");
                return;
            }

            int totalUpdated = 0;
            string[] scenePaths = { MainMenuScenePath, CafeScenePath };
            for (int s = 0; s < scenePaths.Length; s++)
            {
                string scenePath = scenePaths[s];
                if (!SceneExists(scenePath))
                    continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                int sceneUpdated = 0;
                var roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    var texts = roots[r].GetComponentsInChildren<Text>(true);
                    for (int t = 0; t < texts.Length; t++)
                    {
                        if (texts[t] != null && texts[t].font != bundledFont)
                        {
                            texts[t].font = bundledFont;
                            EditorUtility.SetDirty(texts[t]);
                            sceneUpdated++;
                        }
                    }
                }

                if (sceneUpdated > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    totalUpdated += sceneUpdated;
                }
            }

            Debug.Log($"[NightPlatform][Font] Applied bundled Cyrillic font '{bundledFont.name}' to {totalUpdated} scene Text component(s).");
        }

        private static void EnsureJournalSpritesImported()
        {
            const string folder = "Assets/_Project/Resources/UI/Journal";
            if (!AssetDatabase.IsValidFolder(folder))
                return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            int updated = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                int maxSize = path.Contains("cork_board") ? 1024 : 512;
                var webSettings = importer.GetPlatformTextureSettings("WebGL");
                bool alreadyGood =
                    importer.textureType == TextureImporterType.Sprite &&
                    importer.spriteImportMode == SpriteImportMode.Single &&
                    importer.alphaIsTransparency &&
                    webSettings.overridden &&
                    webSettings.maxTextureSize == maxSize;

                if (alreadyGood) continue;

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                webSettings.name = "WebGL";
                webSettings.overridden = true;
                webSettings.maxTextureSize = maxSize;
                webSettings.textureCompression = TextureImporterCompression.Compressed;
                webSettings.crunchedCompression = true;
                webSettings.compressionQuality = 75;
                importer.SetPlatformTextureSettings(webSettings);
                importer.SaveAndReimport();
                updated++;
            }

            if (updated > 0)
                Debug.Log($"[NightPlatform][Build] Imported {updated} Option 3 Journal UI sprite(s) as Sprite (2D and UI).");
        }

        private static void OptimizeAssetsForWebGL()
        {
            // Apply WebGL-only compression overrides (keeps Windows Standalone 100% lossless!)
            string[] audioGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Project/Audio" });
            int audioUpdated = 0;
            for (int i = 0; i < audioGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(audioGuids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isLoop = path.Contains("/Music/") || path.Contains("/Ambient/");
                AudioClipLoadType targetLoad = isLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                float targetQuality = isLoop ? 0.55f : 0.65f;
                if (importer.ContainsSampleSettingsOverride("WebGL"))
                {
                    var cur = importer.GetOverrideSampleSettings("WebGL");
                    if (cur.loadType == targetLoad &&
                        cur.compressionFormat == AudioCompressionFormat.Vorbis &&
                        Mathf.Abs(cur.quality - targetQuality) < 0.01f &&
                        cur.sampleRateSetting == AudioSampleRateSetting.OverrideSampleRate &&
                        cur.sampleRateOverride == 22050)
                    {
                        continue;
                    }
                }

                var settings = new AudioImporterSampleSettings
                {
                    loadType = targetLoad,
                    compressionFormat = AudioCompressionFormat.Vorbis,
                    quality = targetQuality,
                    sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate,
                    sampleRateOverride = 22050
                };
                if (importer.SetOverrideSampleSettings("WebGL", settings))
                {
                    importer.SaveAndReimport();
                    audioUpdated++;
                }
            }

            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project/Art" });
            int texUpdated = 0;
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                int maxSize = 512;
                if (path.Contains("/Exterior/") || path.Contains("bg_"))
                    maxSize = 1024;
                else if (path.Contains("/Icons/") || path.Contains("/Drinks/"))
                    maxSize = 256;

                var webSettings = importer.GetPlatformTextureSettings("WebGL");
                if (webSettings.overridden &&
                    webSettings.maxTextureSize == maxSize &&
                    webSettings.textureCompression == TextureImporterCompression.Compressed &&
                    webSettings.crunchedCompression &&
                    webSettings.compressionQuality == 65)
                {
                    continue;
                }

                webSettings.name = "WebGL";
                webSettings.overridden = true;
                webSettings.maxTextureSize = maxSize;
                webSettings.textureCompression = TextureImporterCompression.Compressed;
                webSettings.crunchedCompression = true;
                webSettings.compressionQuality = 65;
                importer.SetPlatformTextureSettings(webSettings);
                importer.SaveAndReimport();
                texUpdated++;
            }

            Debug.Log($"[NightPlatform][Build] Applied WebGL-only asset compression overrides: audio={audioUpdated}, textures={texUpdated}.");
        }

        private static void WriteCloudflareHeadersFile(string webGlDir)
        {
            string headersPath = Path.Combine(webGlDir, "_headers");
            string content =
                "/Build/*.wasm.br\n" +
                "  Content-Encoding: br\n" +
                "  Content-Type: application/wasm\n" +
                "  Cache-Control: public, max-age=31536000, immutable\n\n" +
                "/Build/*.data.br\n" +
                "  Content-Encoding: br\n" +
                "  Content-Type: application/octet-stream\n" +
                "  Cache-Control: public, max-age=31536000, immutable\n\n" +
                "/Build/*.framework.js.br\n" +
                "  Content-Encoding: br\n" +
                "  Content-Type: application/javascript; charset=utf-8\n" +
                "  Cache-Control: public, max-age=31536000, immutable\n\n" +
                "/Build/*.js.br\n" +
                "  Content-Encoding: br\n" +
                "  Content-Type: application/javascript; charset=utf-8\n" +
                "  Cache-Control: public, max-age=31536000, immutable\n";
            File.WriteAllText(headersPath, content, new UTF8Encoding(false));
        }

        private static void AuditCloudflareAssetLimits(string webGlDir)
        {
            string[] files = Directory.GetFiles(webGlDir, "*", SearchOption.AllDirectories);
            bool anyOver = false;
            for (int i = 0; i < files.Length; i++)
            {
                var fi = new FileInfo(files[i]);
                double mb = fi.Length / (1024d * 1024d);
                if (fi.Length > CloudflareMaxAssetBytes)
                {
                    anyOver = true;
                    Debug.LogWarning($"[NightPlatform][Cloudflare] File exceeds 25 MiB Static Asset limit: {fi.Name} ({mb:F2} MiB)");
                }
                else if (mb >= 1.0)
                {
                    Debug.Log($"[NightPlatform][Cloudflare] Asset OK (< 25 MiB): {fi.Name} ({mb:F2} MiB)");
                }
            }
            if (!anyOver)
                Debug.Log("[NightPlatform][Cloudflare] All WebGL build files are under Cloudflare's 25 MiB Static Asset limit!");
        }

        [MenuItem("NightPlatform/Verify Project Integrity")]
        public static void VerifyProjectFromBatchMode()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.LogWarning("[NightPlatform][Verify] Verification cancelled by user.");
                return;
            }

            var passedChecks = new List<string>();
            var failures = new List<string>();

            // 1. Load & audit ScriptableObject catalogs under Assets/_Project/Data/
            List<IngredientSO> ingredients = LoadAllAssets<IngredientSO>(DataRoot);
            List<RecipeSO> recipes = LoadAllAssets<RecipeSO>(DataRoot);
            List<CustomerSO> customers = LoadAllAssets<CustomerSO>(DataRoot);
            List<UpgradeSO> upgrades = LoadAllAssets<UpgradeSO>(DataRoot);
            List<NightConfigSO> nights = LoadAllAssets<NightConfigSO>(DataRoot);

            AuditUniqueStringIds("IngredientSO", ingredients, x => x.id, passedChecks, failures);
            AuditUniqueStringIds("RecipeSO", recipes, x => x.id, passedChecks, failures);
            AuditUniqueStringIds("CustomerSO", customers, x => x.id, passedChecks, failures);
            AuditUniqueStringIds("UpgradeSO", upgrades, x => x.id, passedChecks, failures);
            AuditUniqueNightNumbers(nights, passedChecks, failures);

            AuditRecipes(recipes, passedChecks, failures);
            AuditNights(nights, passedChecks, failures);
            AuditStoryRewards(upgrades, passedChecks, failures);

            // 2. Open and audit MainMenu.unity and Cafe.unity
            AuditMainMenuScene(passedChecks, failures);
            AuditCafeScene(passedChecks, failures);

            // 3. Emit structured summary report
            var sb = new StringBuilder();
            bool passed = failures.Count == 0;
            sb.AppendLine(passed
                ? $"[NightPlatform][Verify] PASS — All {passedChecks.Count} integrity checks passed."
                : $"[NightPlatform][Verify] FAIL — {failures.Count} check(s) failed ({passedChecks.Count} passed).");

            for (int i = 0; i < passedChecks.Count; i++)
                sb.AppendLine($"  [PASS] {passedChecks[i]}");

            for (int i = 0; i < failures.Count; i++)
                sb.AppendLine($"  [FAIL] {failures[i]}");

            if (passed)
            {
                Debug.Log(sb.ToString().TrimEnd());
            }
            else
            {
                Debug.LogError(sb.ToString().TrimEnd());
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        private static bool SceneExists(string assetPath)
        {
            return File.Exists(assetPath) && AssetDatabase.LoadAssetAtPath<SceneAsset>(assetPath) != null;
        }

        private static List<T> LoadAllAssets<T>(string searchFolder) where T : UnityEngine.Object
        {
            var results = new List<T>();
            if (!AssetDatabase.IsValidFolder(searchFolder))
                return results;

            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}", new[] { searchFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null)
                    results.Add(asset);
            }
            return results;
        }

        private static void AuditUniqueStringIds<T>(
            string typeLabel,
            List<T> assets,
            Func<T, string> idSelector,
            List<string> passedChecks,
            List<string> failures) where T : UnityEngine.Object
        {
            if (assets.Count == 0)
            {
                failures.Add($"{typeLabel}: No assets found under '{DataRoot}'.");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var issues = new List<string>();

            for (int i = 0; i < assets.Count; i++)
            {
                T asset = assets[i];
                string id = idSelector(asset);
                if (string.IsNullOrWhiteSpace(id))
                {
                    issues.Add($"empty id on '{AssetDatabase.GetAssetPath(asset)}'");
                    continue;
                }

                if (!seen.Add(id))
                    issues.Add($"duplicate id '{id}' on '{AssetDatabase.GetAssetPath(asset)}'");
            }

            if (issues.Count == 0)
                passedChecks.Add($"{typeLabel}: {assets.Count} asset(s), 0 duplicate/empty IDs.");
            else
                failures.Add($"{typeLabel}: {string.Join("; ", issues)}");
        }

        private static void AuditUniqueNightNumbers(
            List<NightConfigSO> nights,
            List<string> passedChecks,
            List<string> failures)
        {
            if (nights.Count == 0)
            {
                failures.Add($"NightConfigSO: No assets found under '{DataRoot}'.");
                return;
            }

            var seen = new HashSet<int>();
            var duplicates = new List<string>();
            for (int i = 0; i < nights.Count; i++)
            {
                NightConfigSO n = nights[i];
                if (!seen.Add(n.nightNumber))
                    duplicates.Add($"duplicate nightNumber={n.nightNumber} on '{AssetDatabase.GetAssetPath(n)}'");
            }

            if (duplicates.Count == 0)
                passedChecks.Add($"NightConfigSO IDs: {nights.Count} asset(s), 0 duplicate nightNumbers.");
            else
                failures.Add($"NightConfigSO IDs: {string.Join("; ", duplicates)}");
        }

        private static void AuditRecipes(
            List<RecipeSO> recipes,
            List<string> passedChecks,
            List<string> failures)
        {
            if (recipes.Count == 0)
            {
                failures.Add("Recipes validation: No RecipeSO assets to validate.");
                return;
            }

            var issues = new List<string>();
            for (int i = 0; i < recipes.Count; i++)
            {
                RecipeSO recipe = recipes[i];
                string label = string.IsNullOrWhiteSpace(recipe.id) ? recipe.name : recipe.id;

                if (recipe.requiredBase == null)
                    issues.Add($"'{label}' has null requiredBase");

                if (recipe.basePrice <= 0)
                    issues.Add($"'{label}' has invalid basePrice={recipe.basePrice}");
            }

            if (issues.Count == 0)
                passedChecks.Add($"Recipes validation: All {recipes.Count} recipes have non-null requiredBase and basePrice > 0.");
            else
                failures.Add($"Recipes validation: {string.Join("; ", issues)}");
        }

        private static void AuditNights(
            List<NightConfigSO> nights,
            List<string> passedChecks,
            List<string> failures)
        {
            var byNumber = new Dictionary<int, NightConfigSO>();
            for (int i = 0; i < nights.Count; i++)
            {
                if (!byNumber.ContainsKey(nights[i].nightNumber))
                    byNumber.Add(nights[i].nightNumber, nights[i]);
            }

            var issues = new List<string>();
            int rainyOrSnowyCount = 0;

            for (int nightNum = 1; nightNum <= CuratedNightCount; nightNum++)
            {
                if (!byNumber.TryGetValue(nightNum, out NightConfigSO night))
                {
                    issues.Add($"Missing NightConfigSO for night {nightNum}");
                    continue;
                }

                if (night.trainArrivalHours == null || night.trainArrivalHours.Length == 0)
                {
                    issues.Add($"Night {nightNum} has null/empty trainArrivalHours");
                }
                else
                {
                    for (int t = 0; t < night.trainArrivalHours.Length; t++)
                    {
                        float hour = night.trainArrivalHours[t];
                        if (hour < MinTrainArrivalHour || hour > MaxTrainArrivalHour)
                            issues.Add($"Night {nightNum} trainArrivalHours[{t}]={hour:F2} outside [{MinTrainArrivalHour}..{MaxTrainArrivalHour}]");
                    }
                }

                if (night.scheduledStoryCustomers == null)
                {
                    issues.Add($"Night {nightNum} has null scheduledStoryCustomers");
                }
                else
                {
                    for (int c = 0; c < night.scheduledStoryCustomers.Count; c++)
                    {
                        if (night.scheduledStoryCustomers[c] == null)
                            issues.Add($"Night {nightNum} has null entry in scheduledStoryCustomers[{c}]");
                    }
                }

                if (night.weather == WeatherType.Rain || night.weather == WeatherType.Snowstorm)
                    rainyOrSnowyCount++;
            }

            if (rainyOrSnowyCount < MinRainyOrSnowyNights)
            {
                issues.Add($"Expected at least {MinRainyOrSnowyNights} rainy/snowy nights in 1..{CuratedNightCount}, found {rainyOrSnowyCount}");
            }

            if (issues.Count == 0)
            {
                passedChecks.Add(
                    $"Nights 1..{CuratedNightCount} validation: All {CuratedNightCount} nights present, " +
                    $"trainArrivalHours in {MinTrainArrivalHour}..{MaxTrainArrivalHour}, " +
                    $"scheduledStoryCustomers valid, rainy/snowy nights={rainyOrSnowyCount} (>= {MinRainyOrSnowyNights}).");
            }
            else
            {
                failures.Add($"Nights validation: {string.Join("; ", issues)}");
            }
        }

        private static void AuditStoryRewards(
            List<UpgradeSO> upgrades,
            List<string> passedChecks,
            List<string> failures)
        {
            var byId = new Dictionary<string, UpgradeSO>(StringComparer.Ordinal);
            for (int i = 0; i < upgrades.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(upgrades[i].id) && !byId.ContainsKey(upgrades[i].id))
                    byId.Add(upgrades[i].id, upgrades[i]);
            }

            var issues = new List<string>();
            for (int i = 0; i < RequiredStoryRewardIds.Length; i++)
            {
                string rewardId = RequiredStoryRewardIds[i];
                if (!byId.TryGetValue(rewardId, out UpgradeSO upgrade))
                {
                    issues.Add($"missing UpgradeSO '{rewardId}'");
                }
                else if (!upgrade.isStoryOnly)
                {
                    issues.Add($"UpgradeSO '{rewardId}' has isStoryOnly=false");
                }
            }

            if (issues.Count == 0)
            {
                passedChecks.Add(
                    $"Story-only rewards: Verified {string.Join(", ", RequiredStoryRewardIds)} exist with isStoryOnly=true.");
            }
            else
            {
                failures.Add($"Story-only rewards: {string.Join("; ", issues)}");
            }
        }

        private static void AuditMainMenuScene(List<string> passedChecks, List<string> failures)
        {
            if (!SceneExists(MainMenuScenePath))
            {
                failures.Add($"MainMenu scene: Missing '{MainMenuScenePath}'.");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            AuditMissingScriptsInScene(scene, "MainMenu.unity", passedChecks, failures);

            var controller = FindComponentInScene<MainMenuController>(scene);
            if (controller == null)
            {
                failures.Add("MainMenu.unity: MainMenuController component not found.");
                return;
            }

            var so = new SerializedObject(controller);
            var missingRefs = new List<string>();

            CheckSerializedObjectFields(so, MainMenuCoreObjectFields, missingRefs);
            CheckNonEmptyStringField(so, "cafeSceneName", missingRefs);

            if (missingRefs.Count == 0)
                passedChecks.Add($"MainMenu.unity: MainMenuController wired ({MainMenuCoreObjectFields.Length} references + cafeSceneName).");
            else
                failures.Add($"MainMenu.unity: MainMenuController missing serialized reference(s): {string.Join(", ", missingRefs)}");
        }

        private static void AuditCafeScene(List<string> passedChecks, List<string> failures)
        {
            if (!SceneExists(CafeScenePath))
            {
                failures.Add($"Cafe scene: Missing '{CafeScenePath}'.");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(CafeScenePath, OpenSceneMode.Single);
            AuditMissingScriptsInScene(scene, "Cafe.unity", passedChecks, failures);

            var controller = FindComponentInScene<CafeGameController>(scene);
            if (controller == null)
            {
                failures.Add("Cafe.unity: CafeGameController component not found.");
                return;
            }

            var so = new SerializedObject(controller);
            var missingRefs = new List<string>();

            CheckSerializedObjectFields(so, CafeControllerCoreObjectFields, missingRefs);
            CheckSerializedListFields(so, CafeControllerCoreListFields, missingRefs);
            CheckNonEmptyStringField(so, "mainMenuSceneName", missingRefs);

            SerializedProperty nightsProp = so.FindProperty("curatedNights");
            if (nightsProp != null && nightsProp.isArray && nightsProp.arraySize < CuratedNightCount)
                missingRefs.Add($"curatedNights.Count={nightsProp.arraySize} (< {CuratedNightCount})");

            if (missingRefs.Count == 0)
            {
                passedChecks.Add(
                    $"Cafe.unity: CafeGameController wired ({CafeControllerCoreObjectFields.Length} view/overlay refs, " +
                    $"{CafeControllerCoreListFields.Length} content catalogs, mainMenuSceneName).");
            }
            else
            {
                failures.Add($"Cafe.unity: CafeGameController missing/invalid serialized reference(s): {string.Join(", ", missingRefs)}");
            }
        }

        private static void AuditMissingScriptsInScene(
            Scene scene,
            string sceneLabel,
            List<string> passedChecks,
            List<string> failures)
        {
            int scannedObjects = 0;
            int totalMissingScripts = 0;
            var offenders = new List<string>();

            var roots = scene.GetRootGameObjects();
            var stack = new Stack<Transform>(roots.Length * 4);
            for (int i = 0; i < roots.Length; i++)
                stack.Push(roots[i].transform);

            while (stack.Count > 0)
            {
                Transform current = stack.Pop();
                scannedObjects++;

                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(current.gameObject);
                if (missing > 0)
                {
                    totalMissingScripts += missing;
                    offenders.Add($"{GetHierarchyPath(current)} ({missing})");
                }

                for (int c = 0; c < current.childCount; c++)
                    stack.Push(current.GetChild(c));
            }

            if (totalMissingScripts == 0)
                passedChecks.Add($"{sceneLabel}: Scanned {scannedObjects} GameObject(s), 0 missing scripts.");
            else
                failures.Add($"{sceneLabel}: Found {totalMissingScripts} missing script(s) on: {string.Join(", ", offenders)}");
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                T component = roots[i].GetComponentInChildren<T>(true);
                if (component != null)
                    return component;
            }
            return null;
        }

        private static void CheckSerializedObjectFields(SerializedObject so, string[] fieldNames, List<string> missingRefs)
        {
            for (int i = 0; i < fieldNames.Length; i++)
            {
                string field = fieldNames[i];
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null)
                    missingRefs.Add($"{field} (property not found)");
                else if (prop.objectReferenceValue == null)
                    missingRefs.Add(field);
            }
        }

        private static void CheckSerializedListFields(SerializedObject so, string[] listFieldNames, List<string> missingRefs)
        {
            for (int i = 0; i < listFieldNames.Length; i++)
            {
                string field = listFieldNames[i];
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null || !prop.isArray)
                {
                    missingRefs.Add($"{field} (list property not found)");
                    continue;
                }

                if (prop.arraySize == 0)
                {
                    missingRefs.Add($"{field} (empty)");
                    continue;
                }

                int nullElements = 0;
                for (int e = 0; e < prop.arraySize; e++)
                {
                    SerializedProperty elem = prop.GetArrayElementAtIndex(e);
                    if (elem.objectReferenceValue == null)
                        nullElements++;
                }

                if (nullElements > 0)
                    missingRefs.Add($"{field} ({nullElements} null element(s))");
            }
        }

        private static void CheckNonEmptyStringField(SerializedObject so, string fieldName, List<string> missingRefs)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop == null || string.IsNullOrWhiteSpace(prop.stringValue))
                missingRefs.Add($"{fieldName} (empty)");
        }

        private static string GetHierarchyPath(Transform transform)
        {
            var segments = new Stack<string>();
            Transform current = transform;
            while (current != null)
            {
                segments.Push(current.name);
                current = current.parent;
            }
            return string.Join("/", segments);
        }
    }
}
