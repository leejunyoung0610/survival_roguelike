using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LoveSurvival.EditorTools
{
    /// <summary>
    /// Android APKs for the phone test (현황 탭: 다음 작업 1순위).
    ///   Menu:     LoveSurvival ▸ Android 테스트 APK 빌드 (테스터용)   → lovesurvival-test-…apk, release build
    ///             LoveSurvival ▸ Android 개발 APK 빌드 (디버그 버튼)  → lovesurvival-dev-…apk, Development build
    ///   Terminal: tools/build_android.sh [--dev]   (runs this in batch mode, exit code 1 on failure)
    /// The tester build has no 숨김 정보 / 판정 확률 / 저장·불러오기 / 새 게임 in the log tab (DebugPlayUI.DevControls
    /// follows Debug.isDebugBuild): a tester who peeks at the hidden perspective or reloads after a bad answer spoils the test.
    /// What it settles for a sideloaded test build:
    ///   - IL2CPP + ARM64 (Mono cannot build ARM64, which this project targets)
    ///   - portrait (the debug play screen is a phone-shaped column)
    ///   - APK, not App Bundle, signed with the debug key — install with adb or by opening the file on the phone
    ///   - a test application id and app name only while none is set (the release id and name are product decisions)
    /// It refuses to build without the generated placeholder art or the game data, with the command that fixes it.
    /// </summary>
    public static class BuildAndroid
    {
        /// <summary>Used only while the project has no application id of its own. Not a release id.</summary>
        const string TestApplicationId = "dev.lovesurvival.slicetest";
        /// <summary>App name under the icon, used only while the project still carries its folder name.</summary>
        const string TestProductName = "연애 생존기";
        const string OutputFolder = "Builds/Android";

        [MenuItem("LoveSurvival/Android 테스트 APK 빌드 (테스터용)")]
        public static void TestApkFromMenu()
        {
            string path = Build(dev: false);
            if (path != null) EditorUtility.RevealInFinder(path);
        }

        [MenuItem("LoveSurvival/Android 개발 APK 빌드 (디버그 버튼)")]
        public static void DevApkFromMenu()
        {
            string path = Build(dev: true);
            if (path != null) EditorUtility.RevealInFinder(path);
        }

        /// <summary>Batch-mode entry: -executeMethod LoveSurvival.EditorTools.BuildAndroid.TestApk</summary>
        public static void TestApk()
        {
            string path = Build(dev: false);
            if (Application.isBatchMode) EditorApplication.Exit(path != null ? 0 : 1);
        }

        /// <summary>Batch-mode entry: -executeMethod LoveSurvival.EditorTools.BuildAndroid.DevApk</summary>
        public static void DevApk()
        {
            string path = Build(dev: true);
            if (Application.isBatchMode) EditorApplication.Exit(path != null ? 0 : 1);
        }

        static string Build(bool dev)
        {
            string problem = Preflight();
            if (problem != null)
            {
                Debug.LogError("[BuildAndroid] " + problem);
                if (!Application.isBatchMode) EditorUtility.DisplayDialog("Android 빌드 중단", problem, "확인");
                return null;
            }

            var android = NamedBuildTarget.Android;
            string id = PlayerSettings.GetApplicationIdentifier(android);
            if (string.IsNullOrEmpty(id) || id.StartsWith("com.DefaultCompany", StringComparison.Ordinal) || id.StartsWith("com.Company", StringComparison.Ordinal))
            {
                PlayerSettings.SetApplicationIdentifier(android, TestApplicationId);
                Debug.Log("[BuildAndroid] application id was unset → " + TestApplicationId + " (test only)");
            }
            // The project was created as "survival_roguelike_unity", and the first APK (c03115e) used it as the app label.
            // Note: on desktop the product name is part of the save path, so the editor's own save starts fresh once.
            if (PlayerSettings.productName == "survival_roguelike_unity")
            {
                PlayerSettings.productName = TestProductName;
                Debug.Log("[BuildAndroid] product name was the project folder name → " + TestProductName);
            }
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            EditorUserBuildSettings.buildAppBundle = false;

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            string content = ContentVersion();
            string file = "lovesurvival-" + (dev ? "dev" : "test") + "-c" + content + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".apk";
            Directory.CreateDirectory(OutputFolder);
            string output = Path.Combine(OutputFolder, file);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                // Development shows the debug controls (and Unity's "Development Build" mark); the tester build does not.
                options = dev ? BuildOptions.Development : BuildOptions.None,
            };
            Debug.Log("[BuildAndroid] building " + output + " (" + scenes.Length + " scene(s), content v" + content + ")");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[BuildAndroid] " + summary.result + " — " + summary.totalErrors + " error(s). See the log above.");
                return null;
            }
            string full = Path.GetFullPath(output);
            // summary.totalSize counts the uncompressed build output (1,146 MB for a 96.8 MB APK), so report the file itself.
            double apkMb = new FileInfo(full).Length / 1_000_000.0;
            Debug.Log("[BuildAndroid] OK " + full + " · APK " + apkMb.ToString("0.0") + " MB · " + summary.totalTime);
            return full;
        }

        /// <summary>Returns what is missing, or null when the project is ready to build.</summary>
        static string Preflight()
        {
            if (!File.Exists("Assets/StreamingAssets/data/manifest.json"))
                return "게임 데이터가 없습니다 (Assets/StreamingAssets/data/manifest.json). 저장소를 다시 받으세요.";
            if (!File.Exists("Assets/Resources/Art/sprites.json"))
                return "임시 그림이 아직 생성되지 않았습니다 (Assets/Resources/Art). 저장소 루트에서:\n"
                       + "python3 -m pip install -r tools/requirements.txt && python3 tools/art/build_art.py";
            if (!EditorBuildSettings.scenes.Any(s => s.enabled))
                return "Build Settings에 켜진 씬이 없습니다 (Assets/Scenes/SampleScene.unity를 추가하세요).";
            return null;
        }

        static string ContentVersion()
        {
            try
            {
                var m = Regex.Match(File.ReadAllText("Assets/StreamingAssets/data/content.json"), "\"version\"\\s*:\\s*(\\d+)");
                return m.Success ? m.Groups[1].Value : "0";
            }
            catch (IOException)
            {
                return "0";
            }
        }
    }
}
