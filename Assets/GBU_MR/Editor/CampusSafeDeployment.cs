using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using Debug = UnityEngine.Debug;

// Unity's Android deployment fallback can uninstall an incompatible signed APK.
// PrepareForBuild propagates failures directly, unlike ordinary build callbacks.
// Check the selected signing key before building, then check the resulting APK too.
public sealed class CampusSafeDeployment : BuildPlayerProcessor, IPostprocessBuildWithReport
{
    public override int callbackOrder => int.MaxValue;

    public override void PrepareForBuild(BuildPlayerContext context)
    {
        var options = context.BuildPlayerOptions;
        if (options.target == BuildTarget.Android && (options.options & BuildOptions.AutoRunPlayer) != 0)
            VerifyUpdateSafety(null);
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.Android ||
            (report.summary.options & BuildOptions.AutoRunPlayer) == 0) return;
        VerifyUpdateSafety(report.summary.outputPath);
    }

    [MenuItem("GBU MR/Check APK Update Safety")]
    public static void CheckFromMenu()
    {
        string apk = EditorUtility.OpenFilePanel("选择要检查的 APK（只读检查，不安装）", Directory.GetCurrentDirectory(), "apk");
        if (!string.IsNullOrEmpty(apk)) VerifyUpdateSafety(apk);
    }

    public static void VerifyUpdateSafety(string apk)
    {
        try
        {
            if (apk != null && (!File.Exists(apk) || !apk.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)))
                throw new BuildFailedException("GBU MR: 安全自动部署仅支持 APK。请先使用 Build 导出 APK，再执行覆盖安装。");
            string package = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            if (!Regex.IsMatch(package, @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$"))
                throw new BuildFailedException("GBU MR: 无法确认 Android 包名，已停止自动部署。");

            string android = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer");
            string sdk = AndroidExternalToolsSettings.sdkRootPath;
            if (string.IsNullOrEmpty(sdk)) sdk = Path.Combine(android, "SDK");
            string jdk = AndroidExternalToolsSettings.jdkRootPath;
            if (string.IsNullOrEmpty(jdk)) jdk = Path.Combine(android, "OpenJDK");
            bool windows = ApplicationIsWindows();
            string adb = Path.Combine(sdk, "platform-tools", windows ? "adb.exe" : "adb");
            string java = Path.Combine(jdk, "bin", windows ? "java.exe" : "java");
            string tools = Path.Combine(sdk, "build-tools");
            string signer = Directory.Exists(tools) ? Directory.GetDirectories(tools)
                .OrderByDescending(path => ParseVersion(Path.GetFileName(path)))
                .Select(path => Path.Combine(path, "lib", "apksigner.jar")).FirstOrDefault(File.Exists) : null;
            if (!File.Exists(adb) || !File.Exists(java) || signer == null)
                throw new BuildFailedException("GBU MR: 找不到 adb、Java 或 apksigner，无法检查签名。已停止自动部署；请检查 Unity Android 外部工具配置。");

            var devices = Regex.Matches(Run(adb, "devices"), @"^([^\s]+)\s+device\s*$", RegexOptions.Multiline)
                .Cast<Match>().Select(match => match.Groups[1].Value).ToArray();
            if (devices.Length != 1)
                throw new BuildFailedException("GBU MR: 安全自动部署要求只连接一台已授权的设备。请检查 USB 调试授权，或使用 Build 后手动执行 adb install -r。");
            string device = devices[0];
            string packages = Run(adb, "-s", device, "shell", "pm", "list", "packages", package);
            if (!packages.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(line => line.Trim() == "package:" + package))
            {
                Debug.Log("GBU MR: 设备上未安装此包，允许首次安装。");
                return;
            }
            string paths = Run(adb, "-s", device, "shell", "pm", "path", package);
            string installedPath = paths.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.StartsWith("package:", StringComparison.Ordinal))
                .Select(line => line.Substring("package:".Length).Trim())
                .OrderByDescending(path => path.EndsWith("/base.apk", StringComparison.Ordinal)).FirstOrDefault();
            if (string.IsNullOrEmpty(installedPath))
                throw new BuildFailedException("GBU MR: 已检测到应用，但无法读取已安装 APK，已停止自动部署。");

            string[] incoming = apk == null ? ReadConfiguredSigner(jdk) : ReadSigners(java, signer, Path.GetFullPath(apk));
            string cache = Path.Combine(Directory.GetCurrentDirectory(), "Library", "GBU_MR", "DeploymentCheck");
            Directory.CreateDirectory(cache);
            string previousApk = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".apk");
            try
            {
                // Read our own installed package; never uninstall, clear, or replace it here.
                Run(adb, "-s", device, "pull", installedPath, previousApk);
                string[] installed = ReadSigners(java, signer, previousApk);
                RequireSameSigners(incoming, installed);
            }
            finally
            {
                if (File.Exists(previousApk)) File.Delete(previousApk);
            }
            Debug.Log("GBU MR: 新旧 APK 签名相同，允许继续覆盖部署；未执行卸载或清除数据。");
        }
        catch (BuildFailedException) { throw; }
        catch (Exception e)
        {
            throw new BuildFailedException("GBU MR: 无法确认更新可保留数据，已停止自动部署。请使用 Build 导出 APK，检查后执行 adb install -r。原因：" + e.Message);
        }
    }

    private static string[] ReadConfiguredSigner(string jdk)
    {
        bool custom = PlayerSettings.Android.useCustomKeystore;
        string store = PlayerSettings.Android.keystoreName;
        string alias = PlayerSettings.Android.keyaliasName;
        string password = PlayerSettings.Android.keystorePass;
        if (!custom)
        {
            // Fail closed for nonstandard Gradle homes rather than guess a key.
            if (new[] { "ANDROID_USER_HOME", "ANDROID_SDK_HOME", "ANDROID_PREFS_ROOT" }
                .Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))))
                throw new BuildFailedException("GBU MR: 检测到自定义 Android 用户目录，无法预先确认 debug 签名。请先 Build，再检查 APK 后使用 adb install -r 覆盖安装。");
            store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".android", "debug.keystore");
            alias = "androiddebugkey";
            password = "android";
        }
        if (string.IsNullOrEmpty(store) || !File.Exists(store) || string.IsNullOrEmpty(alias))
            throw new BuildFailedException("GBU MR: 找不到当前签名文件或别名，已停止自动部署。请先 Build 生成 APK，再检查签名并覆盖安装。");

        string keytool = Path.Combine(jdk, "bin", ApplicationIsWindows() ? "keytool.exe" : "keytool");
        string certificate = RunWithSecret(keytool, password, "-exportcert", "-rfc", "-keystore", Path.GetFullPath(store),
            "-alias", alias, "-storepass:env", "GBU_MR_DEPLOY_STORE_PASSWORD");
        string pem = Regex.Match(certificate, @"-----BEGIN CERTIFICATE-----(.*?)-----END CERTIFICATE-----", RegexOptions.Singleline).Groups[1].Value;
        using (var cert = new X509Certificate2(Convert.FromBase64String(pem)))
        using (var sha = SHA256.Create())
            return new[] { BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-", "").ToLowerInvariant() };
    }

    private static void RequireSameSigners(string[] incoming, string[] installed)
    {
        if (incoming.Length == 0 || installed.Length == 0 ||
            !new HashSet<string>(incoming, StringComparer.OrdinalIgnoreCase).SetEquals(installed))
            throw new BuildFailedException("GBU MR: 已阻止 Build And Run：新旧 APK 签名不一致或无法验证。Unity 继续部署可能自动卸载旧应用并丢失沙盘存档。请使用与设备现有应用相同的签名；不要通过卸载绕过此检查。");
    }

    private static string[] ReadSigners(string java, string signer, string apk)
    {
        string result = Run(java, "-jar", signer, "verify", "--print-certs", apk);
        return Regex.Matches(result, @"Signer #\d+ certificate SHA-256 digest:\s*([a-fA-F0-9]{64})")
            .Cast<Match>().Select(match => match.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Version ParseVersion(string value)
    { Version result; return Version.TryParse(value, out result) ? result : new Version(0, 0); }

    private static bool ApplicationIsWindows()
    { return UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor; }

    private static string Run(string executable, params string[] arguments)
    { return RunWithSecret(executable, null, arguments); }

    private static string RunWithSecret(string executable, string secret, params string[] arguments)
    {
        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo {
                FileName = executable, Arguments = string.Join(" ", arguments.Select(Quote)),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            // Pass the password only through this child process's environment.
            if (secret != null) process.StartInfo.EnvironmentVariables["GBU_MR_DEPLOY_STORE_PASSWORD"] = secret;
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60000))
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                throw new TimeoutException(Path.GetFileName(executable) + " 检查超时");
            }
            if (process.ExitCode != 0)
                throw new InvalidOperationException(Path.GetFileName(executable) + " 检查失败：" + error.GetAwaiter().GetResult().Trim());
            return output.GetAwaiter().GetResult();
        }
    }

    private static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char character in value)
        {
            if (character == '\\') { slashes++; continue; }
            result.Append('\\', character == '"' ? slashes * 2 + 1 : slashes);
            result.Append(character);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }
}
