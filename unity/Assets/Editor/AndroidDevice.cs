using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LoveSurvival.EditorTools
{
    /// <summary>
    /// Phone over USB, from the editor menu (no terminal needed — the Mac's Terminal can't be typed into remotely):
    ///   LoveSurvival ▸ 연결된 폰에 설치: 최신 테스터용 APK / 최신 개발용 APK   → adb install -r, then launch
    ///   LoveSurvival ▸ 폰 로그 저장 (Unity·크래시)                         → Builds/Android/phone-log-&lt;time&gt;.txt (this app's lines only)
    ///   LoveSurvival ▸ 폰에서 테스트 기록 가져오기                           → Builds/Android/test_records/ (end-of-run records)
    ///   LoveSurvival ▸ 폰 화면 캡처                                       → Builds/Android/screens/
    /// Uses the adb that comes with Unity's Android module (or the SDK set in Preferences ▸ External Tools).
    ///
    /// Phone side, once: Settings ▸ About phone ▸ Software information ▸ tap Build number 7 times; Developer options ▸
    /// USB debugging on; on Galaxy phones turn Auto Blocker off (Security and privacy ▸ Auto Blocker) — it blocks commands
    /// over the USB cable; then accept "Allow USB debugging?" on the phone.
    ///
    /// Every run also writes Builds/Android/last_device_run.txt, so the result can be read without opening the Console.
    /// A cable install skips the messenger/download path that Galaxy phones block for sideloaded APKs.
    /// </summary>
    public static class AndroidDevice
    {
        const string Package = "dev.lovesurvival.slicetest";   // BuildAndroid.TestApplicationId

        static string BuildDir
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Android")); }
        }

        [MenuItem("LoveSurvival/연결된 폰에 설치: 최신 테스터용 APK", priority = 2000)]
        static void InstallTest() { Install("lovesurvival-test-"); }

        [MenuItem("LoveSurvival/연결된 폰에 설치: 최신 개발용 APK", priority = 2001)]
        static void InstallDev() { Install("lovesurvival-dev-"); }

        [MenuItem("LoveSurvival/폰 로그 저장 (Unity·크래시)", priority = 2002)]
        static void SaveLog()
        {
            var report = new StringBuilder();
            string serial = Device(report);
            if (serial != null)
            {
                // -d: dump and exit. Unity's own log, Java crashes, native crashes.
                var r = Run(Adb(), "-s " + serial + " logcat -d -v time -s Unity:V AndroidRuntime:E DEBUG:V libc:F CRASH:E", 60000);
                var all = r.Output.Split('\n');
                var mine = OwnLines(all);
                Directory.CreateDirectory(BuildDir);
                string path = Path.Combine(BuildDir, "phone-log-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(path, string.Join("\n", mine) + "\n");
                report.AppendLine("OK 로그 " + mine.Count + "줄 (폰 로그 " + all.Length + "줄 중 이 앱) → " + path);
                if (mine.Count == 0) report.AppendLine("이 앱의 로그가 없음 — 앱을 한 번 실행한 뒤 다시 저장");
            }
            Finish(report);
        }

        [MenuItem("LoveSurvival/폰에서 테스트 기록 가져오기", priority = 2003)]
        static void PullRecords()
        {
            var report = new StringBuilder();
            string serial = Device(report);
            if (serial != null)
            {
                // Application.persistentDataPath on Android; adb's shell user can still read Android/data.
                string remote = "/sdcard/Android/data/" + Package + "/files/test_records";
                Directory.CreateDirectory(BuildDir);
                var r = Run(Adb(), "-s " + serial + " pull \"" + remote + "\" \"" + BuildDir + "\"", 120000);
                string local = Path.Combine(BuildDir, "test_records");
                if (r.Code != 0)
                {
                    report.AppendLine(r.Output.Contains("does not exist") || r.Output.Contains("No such file")
                        ? "FAIL 폰에 기록이 아직 없음 — 한 판을 끝까지 하면 끝 화면에서 저장됨"
                        : "FAIL 가져오기 (exit " + r.Code + ")");
                    report.AppendLine(r.Output.Trim());
                }
                else
                {
                    var files = Directory.GetFiles(local).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).ToList();
                    report.AppendLine("OK 기록 " + files.Count + "개 → " + local);
                    foreach (var f in files.Take(5)) report.AppendLine("  " + Path.GetFileName(f));
                }
            }
            Finish(report);
        }

        [MenuItem("LoveSurvival/폰 화면 캡처", priority = 2004)]
        static void Screenshot()
        {
            var report = new StringBuilder();
            string serial = Device(report);
            if (serial != null)
            {
                // Through the phone's scratch dir (shell-writable, not the user's photos) and removed right after.
                const string tmp = "/data/local/tmp/lovesurvival_screen.png";
                string dir = Path.Combine(BuildDir, "screens");
                Directory.CreateDirectory(dir);
                string local = Path.Combine(dir, "screen-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
                var cap = Run(Adb(), "-s " + serial + " shell screencap -p " + tmp, 30000);
                var pull = Run(Adb(), "-s " + serial + " pull " + tmp + " \"" + local + "\"", 60000);
                Run(Adb(), "-s " + serial + " shell rm -f " + tmp, 30000);
                if (cap.Code == 0 && pull.Code == 0 && File.Exists(local))
                    report.AppendLine("OK 캡처 → " + local);
                else
                    report.AppendLine("FAIL 캡처 (exit " + cap.Code + "/" + pull.Code + ")\n" + cap.Output.Trim() + "\n" + pull.Output.Trim());
            }
            Finish(report);
        }

        static readonly System.Text.RegularExpressions.Regex LogPid =
            new System.Text.RegularExpressions.Regex(@"^\S+ \S+ [VDIWEF]/[^(]*\(\s*(\d+)\)");

        /// <summary>
        /// Only this app's lines: other apps on the phone (other Unity games, other crashes) are not ours to keep.
        /// A process is ours if any of its lines names the package: Unity's "ApplicationInfo '…'" line at start-up,
        /// AndroidRuntime's "Process: …", or the native crash dumper's "&gt;&gt;&gt; … &lt;&lt;&lt;" (logged under its own pid).
        /// </summary>
        static List<string> OwnLines(string[] lines)
        {
            var pids = new HashSet<string>();
            foreach (var line in lines)
            {
                if (!line.Contains(Package)) continue;
                var m = LogPid.Match(line);
                if (m.Success) pids.Add(m.Groups[1].Value);
            }
            var own = new List<string>();
            foreach (var line in lines)
            {
                var m = LogPid.Match(line);
                if (m.Success && pids.Contains(m.Groups[1].Value)) own.Add(line.TrimEnd('\r'));
            }
            return own;
        }

        static void Install(string prefix)
        {
            var report = new StringBuilder();
            string apk = Directory.Exists(BuildDir)
                ? Directory.GetFiles(BuildDir, prefix + "*.apk").OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault()
                : null;
            if (apk == null)
            {
                report.AppendLine("FAIL " + prefix + "*.apk 없음 — 먼저 LoveSurvival ▸ Android … APK 빌드");
                Finish(report);
                return;
            }
            string serial = Device(report);
            if (serial != null)
            {
                report.AppendLine("APK " + Path.GetFileName(apk) + " (" + (new FileInfo(apk).Length / 1_000_000.0).ToString("0.0") + " MB)");
                EditorUtility.DisplayProgressBar("LoveSurvival", "폰에 설치 중 … " + Path.GetFileName(apk), 0.5f);
                try
                {
                    // -r: replace the installed app and keep its data (the save carries over between builds).
                    var r = Run(Adb(), "-s " + serial + " install -r \"" + apk + "\"", 300000);
                    bool ok = r.Code == 0 && r.Output.Contains("Success");
                    report.AppendLine((ok ? "OK 설치" : "FAIL 설치") + " (exit " + r.Code + ")");
                    report.AppendLine(r.Output.Trim());
                    if (!ok && r.Output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE"))
                        report.AppendLine("→ 폰의 앱이 다른 키로 서명돼 있음: 폰에서 '연애 생존기'를 지우고 다시 설치 (세이브도 지워짐)");
                    if (ok)
                    {
                        var launch = Run(Adb(), "-s " + serial + " shell monkey -p " + Package + " -c android.intent.category.LAUNCHER 1", 30000);
                        report.AppendLine(launch.Code == 0 ? "OK 실행" : "실행 실패: " + launch.Output.Trim());
                    }
                }
                finally
                {
                    EditorUtility.ClearProgressBar();
                }
            }
            Finish(report);
        }

        /// <summary>The one connected phone's serial, or null with the reason in the report.</summary>
        static string Device(StringBuilder report)
        {
            string adb = Adb();
            if (adb == null)
            {
                report.AppendLine("FAIL adb 없음 — Unity Hub ▸ Installs ▸ 6000.3.x ▸ Android SDK & NDK Tools");
                return null;
            }
            report.AppendLine("adb " + adb);
            var r = Run(adb, "devices", 30000);
            var rows = r.Output.Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("List of devices") && !l.StartsWith("*"))
                .Select(l => l.Split('\t'))
                .Where(c => c.Length >= 2)
                .ToList();
            var ready = rows.Where(c => c[1] == "device").Select(c => c[0]).ToList();
            if (ready.Count > 0)
            {
                if (ready.Count > 1) report.AppendLine("폰 " + ready.Count + "대 연결됨 — 첫 번째 사용: " + string.Join(", ", ready));
                report.AppendLine("폰 " + ready[0]);
                return ready[0];
            }
            if (rows.Any(c => c[1] == "unauthorized"))
                report.AppendLine("FAIL 폰이 USB 디버깅을 아직 허용하지 않음 — 폰 화면의 'USB 디버깅을 허용하시겠습니까?'에서 허용");
            else if (rows.Any(c => c[1] == "offline"))
                report.AppendLine("FAIL 폰이 offline — 케이블을 뽑았다 다시 꽂기");
            else
                report.AppendLine("FAIL 연결된 폰 없음 — 케이블(충전 전용 말고 데이터 케이블), 개발자 옵션 ▸ USB 디버깅, "
                                  + "갤럭시는 보안 및 개인정보 보호 ▸ 자동 차단 끄기 (USB 명령을 막음)");
            return null;
        }

        static string _adb;

        static string Adb()
        {
            if (_adb != null && File.Exists(_adb)) return _adb;
            string exe = Application.platform == RuntimePlatform.WindowsEditor ? "adb.exe" : "adb";
            var roots = new List<string>();
            // Preferences ▸ External Tools. Read by reflection so this file compiles without the Android module.
            var settings = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("UnityEditor.Android.AndroidExternalToolsSettings", false))
                .FirstOrDefault(t => t != null);
            var sdkProp = settings != null ? settings.GetProperty("sdkRootPath", BindingFlags.Public | BindingFlags.Static) : null;
            if (sdkProp != null) roots.Add(sdkProp.GetValue(null) as string);
            // The SDK installed with the module: next to Unity.app on macOS, under Editor/Data on Windows.
            string editorDir = Path.GetDirectoryName(EditorApplication.applicationPath) ?? "";
            roots.Add(Path.Combine(editorDir, "PlaybackEngines", "AndroidPlayer", "SDK"));
            roots.Add(Path.Combine(editorDir, "Data", "PlaybackEngines", "AndroidPlayer", "SDK"));
            roots.Add(Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"));
            roots.Add(Environment.GetEnvironmentVariable("ANDROID_HOME"));
            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                string path = Path.Combine(root, "platform-tools", exe);
                if (File.Exists(path)) return _adb = path;
            }
            return null;
        }

        struct Result
        {
            public int Code;
            public string Output;
        }

        static Result Run(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using (var p = Process.Start(psi))
            {
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    return new Result { Code = -1, Output = "timeout after " + timeoutMs / 1000 + " s: " + exe + " " + args };
                }
                // A freshly started adb server can hold the pipes for a moment; don't let that hang the editor.
                System.Threading.Tasks.Task.WaitAll(new System.Threading.Tasks.Task[] { stdout, stderr }, 5000);
                string o = (stdout.IsCompleted ? stdout.Result : "") + (stderr.IsCompleted ? stderr.Result : "");
                return new Result { Code = p.ExitCode, Output = o };
            }
        }

        static void Finish(StringBuilder report)
        {
            string text = "[AndroidDevice] " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + report;
            Directory.CreateDirectory(BuildDir);
            File.WriteAllText(Path.Combine(BuildDir, "last_device_run.txt"), text);
            if (text.Contains("FAIL")) Debug.LogWarning(text);
            else Debug.Log(text);
        }
    }
}
