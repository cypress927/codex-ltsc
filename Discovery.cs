using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Linq;

internal sealed class SourceInfo
{
    // 软件包根目录含 AppxBlockMap.xml。版本取自软件包，区别于应用内版本和 bundleVersion。
    // 可选工具未安装或不兼容时，RuntimeRoot 和 RuntimeVersion 都为 null。
    public string AppRoot, AppVersion, RuntimeRoot, RuntimeVersion, GuiExe;
    // 已选择软件包声明的最低 Windows 10/11 内部版本号，不代表已通过目标系统实测。
    public int MinimumBuild;
}

internal static class Discovery
{
    private const string AppName = "OpenAI.Codex";
    private const string RuntimePrefix = "OpenAI.CodexPrimaryRuntime.v";

    private sealed class Candidate
    {
        public string Root;
        public Version Version;
        public bool Runtime;
    }

    // 直接使用 .NET Framework 的 WinRT 投影，不依赖 PowerShell、Windows SDK 或商店客户端。
    private static object Property(object obj, string name)
    {
        return obj.GetType().GetProperty(name).GetValue(obj);
    }

    private static List<Candidate> Registered()
    {
        var type = Type.GetType("Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType=WindowsRuntime", true);
        object manager = Activator.CreateInstance(type);
        MethodInfo find = type.GetMethod("FindPackagesForUser", new[] { typeof(string) });
        var result = new List<Candidate>();
        // 空 SID 只枚举当前用户。不要扫描 WindowsApps，也不要从个人缓存拼装源文件。
        foreach (object package in (IEnumerable)find.Invoke(manager, new object[] { "" })) {
            object id = Property(package, "Id");
            string name = (string)Property(id, "Name");
            bool runtime = name.StartsWith(RuntimePrefix, StringComparison.Ordinal);
            if (!runtime && name != AppName) continue;
            string publisher = runtime ? "3k8sg7r9htsxt" : "2p2nqsd0c76g0";
            string[] parts = ((string)Property(id, "FullName")).Split('_');
            Version version;
            if (parts.Length != 5 || parts[0] != name || parts[2] != "x64" ||
                parts[3] != "" || parts[4] != publisher || !Version.TryParse(parts[1], out version) ||
                (bool)Property(package, "IsDevelopmentMode") || (bool)Property(package, "IsFramework") != runtime)
                continue;
            string root = (string)Property(Property(package, "InstalledLocation"), "Path");
            result.Add(new Candidate { Root = root, Version = version, Runtime = runtime });
        }
        return result.OrderByDescending(p => p.Version).ToList();
    }

    public static SourceInfo Find()
    {
        List<Candidate> packages;
        try {
            packages = Registered();
        } catch (Exception ex) {
            throw new InvalidOperationException(L.T(
                "无法读取当前用户的 Windows 应用注册信息。请在已安装 Codex 的电脑上，用安装时的账户运行此工具。",
                "Could not read the current user's registered Windows apps. Run this tool on the source PC using the account that installed Codex.")
                + "\r\n" + ex.GetBaseException().Message, ex);
        }
        Candidate app = packages.FirstOrDefault(p => !p.Runtime);
        if (app == null)
            throw new InvalidOperationException(L.T(
                "当前用户没有已注册的官方 x64 版 OpenAI.Codex。请在安装了此应用的电脑上运行导出工具。",
                "The official x64 OpenAI.Codex package is not registered for this user. Run the export tool on the PC where it is installed."));
        SourceInfo source = InspectApp(app.Root, app.Version);
        foreach (Candidate runtime in packages.Where(p => p.Runtime)) {
            try {
                AttachRuntime(source, runtime.Root, runtime.Version);
                break;
            } catch (InvalidDataException) { }
              catch (IOException) { }
              catch (UnauthorizedAccessException) { }
              catch (XmlException) { }
            // 某个独立工具包不兼容或正在更新时，尝试较早的完整版本。
        }
        return source;
    }

    private static string Require(string root, string relative)
    {
        string path = Path.Combine(root, relative);
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
            throw new InvalidDataException(L.T(
                "安装文件缺失或不可读取。若正在更新，请等待更新完成后重试。",
                "An installation file is missing or unreadable. If an update is in progress, wait for it to finish and try again.") + "\r\n" + path);
        return path;
    }

    private static Dictionary<string, object> Json(string path)
    {
        string text = File.ReadAllText(path);
        try {
            var data = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (data != null) return data;
        } catch (ArgumentException) { }
          catch (InvalidOperationException) { }
        throw new InvalidDataException(L.T("无法识别配置文件。", "Unrecognized configuration file.") + "\r\n" + path);
    }

    private static XElement Manifest(string root, Version version, bool runtime, out int build)
    {
        Require(root, "AppxBlockMap.xml");
        XElement xml;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using (var reader = XmlReader.Create(Require(root, "AppxManifest.xml"), settings))
            xml = XElement.Load(reader);
        XNamespace ns = xml.Name.Namespace;
        XElement id = xml.Element(ns + "Identity");
        string name = runtime ? RuntimePrefix + version.ToString().Replace('.', '-') : AppName;
        if (id == null || (string)id.Attribute("Name") != name ||
            (string)id.Attribute("Version") != version.ToString() || (string)id.Attribute("ProcessorArchitecture") != "x64")
            throw new InvalidDataException(L.T(
                "应用清单与注册信息不一致。若正在更新，请等待更新完成后重试。",
                "The manifest differs from the registered package. If an update is in progress, wait for it to finish and try again.") + "\r\n" + root);
        XElement dependencies = xml.Element(ns + "Dependencies");
        if (dependencies == null || dependencies.Elements().Any(e => e.Name != ns + "TargetDeviceFamily"))
            throw new InvalidDataException(L.T(
                "此版本的应用清单缺少系统要求或含有额外的软件包依赖，无法生成独立迁移包。",
                "Standalone export is unavailable because the manifest omits system requirements or lists additional package dependencies."));
        XElement family = dependencies.Elements().FirstOrDefault(e => (string)e.Attribute("Name") == "Windows.Desktop")
                       ?? dependencies.Elements().FirstOrDefault(e => (string)e.Attribute("Name") == "Windows.Universal");
        Version minimum;
        if (family == null || !Version.TryParse((string)family.Attribute("MinVersion"), out minimum) ||
            minimum.Major != 10 || minimum.Minor != 0 || minimum.Build <= 0)
            throw new InvalidDataException(L.T(
                "此版本未声明可识别的 Windows 桌面系统要求。",
                "Could not determine the minimum Windows desktop version from the manifest."));
        build = minimum.Build;
        return xml;
    }

    internal static SourceInfo InspectApp(string root, Version version)
    {
        int build;
        XElement xml = Manifest(root, version, false, out build);
        XNamespace ns = xml.Name.Namespace;
        string gui = xml.Elements(ns + "Applications").Elements(ns + "Application")
            .Where(e => (string)e.Attribute("EntryPoint") == "Windows.FullTrustApplication")
            .Select(e => ((string)e.Attribute("Executable") ?? "").Replace('\\', '/'))
            .Where(p => p.Equals("app/ChatGPT.exe", StringComparison.OrdinalIgnoreCase) ||
                        p.Equals("app/Codex.exe", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetFileName(p)).FirstOrDefault();
        if (gui == null)
            throw new InvalidDataException(L.T(
                "清单中没有可识别的 Win32 桌面启动程序。",
                "The manifest does not list a recognized Win32 desktop executable."));
        string app = Path.Combine(root, "app");
        string exe = Require(app, gui);
        Require(app, @"resources\codex.exe");
        Require(app, @"resources\app.asar");
        if (gui.Equals("ChatGPT.exe", StringComparison.OrdinalIgnoreCase)) {
            Require(app, @"resources\webview.asar");
        } else if (File.Exists(Path.Combine(app, "ChatGPT.exe")) || new FileInfo(exe).Length < 65536) {
            throw new InvalidDataException(L.T(
                "清单中的 Codex.exe 可能仅用于激活商店应用，无法作为独立启动程序。",
                "The listed Codex.exe appears to be a Store activation stub and cannot be used as a standalone launcher."));
        }
        string shell = Path.Combine(app, "owl-shell-runtime.json");
        if (File.Exists(shell)) {
            object dependencies;
            if (!Json(shell).TryGetValue("msixPackageDependencies", out dependencies) ||
                !(dependencies is object[]) || ((object[])dependencies).Length != 0)
                throw new InvalidDataException(L.T(
                    "桌面程序声明了额外的 MSIX 依赖或使用了未知的运行时配置，无法独立迁移。",
                    "Standalone export is unavailable because the desktop app requires additional MSIX packages or uses an unknown runtime configuration."));
        }
        return new SourceInfo { AppRoot = root, AppVersion = version.ToString(), GuiExe = gui, MinimumBuild = build };
    }

    internal static void AttachRuntime(SourceInfo source, string root, Version version)
    {
        int build;
        Manifest(root, version, true, out build);
        var data = Json(Require(root, "runtime.json"));
        object value;
        if (!data.TryGetValue("bundleFormatVersion", out value) || !Equals(value, 2) ||
            !data.TryGetValue("targetPlatform", out value) || !Equals(value, "win32") ||
            !data.TryGetValue("targetArch", out value) || !Equals(value, "x64") ||
            !data.TryGetValue("bundleVersion", out value) || String.IsNullOrWhiteSpace(value as string) ||
            !Directory.Exists(Path.Combine(root, @"dependencies\node\node_modules")) ||
            !Directory.Exists(Path.Combine(root, @"plugins\openai-primary-runtime")))
            throw new InvalidDataException(L.T(
                "可选运行时格式不兼容或内容不完整。",
                "The optional runtime is incomplete or uses an unsupported format."));
        foreach (string file in new[] { @"node\bin\node.exe", @"python\python.exe", @"native\git\cmd\git.exe", @"native\powershell\pwsh.exe" })
            Require(Path.Combine(root, "dependencies"), file);
        source.RuntimeRoot = root;
        source.RuntimeVersion = version.ToString();
        source.MinimumBuild = Math.Max(source.MinimumBuild, build);
    }
}
