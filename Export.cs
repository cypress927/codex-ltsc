using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex LTSC Migration / Codex 迁移工具")]
[assembly: AssemblyDescription("Unofficial migration utility for Windows x64 / 非官方迁移工具")]
[assembly: AssemblyVersion("1.2.0.0")]

internal static class Export {
    internal static string DoctorHint() {
        return L.T("在目标电脑打开 CodexDoctor.exe，选择核心检测验证桌面端启动。\r\n登录 Codex 后，全面检测还包括电脑操作（Computer Use）实测。",
                   "On the target PC, use Core in CodexDoctor.exe to test startup.\r\nAfter sign-in, Full also includes live Computer Use checks.");
    }
    static byte[] Resource(string name) {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var data = new MemoryStream()) {
            if (input == null) throw new InvalidDataException(L.T("工具缺少内置资源 ","Missing internal resource  ") + name);
            input.CopyTo(data);
            return data.ToArray();
        }
    }
    static void Add(Func<string,Stream> create, string name, byte[] bytes, StringBuilder inventory) {
        using (var output = create(name)) output.Write(bytes,0,bytes.Length);
        if (inventory != null) {
            using (var sha = SHA256.Create())
                inventory.Append(Package.Hex(sha.ComputeHash(bytes))).Append("  ").Append(name).Append('\n');
        }
    }
    static string About(SourceInfo s, bool portable) {
        string zh = portable ?
            "请完整复制此文件夹，在可写的位置运行。不要单独移动启动器或删除 portable.flag。\r\n" +
            "启动器将 Codex 配置放在 Data\\CodexHome，桌面资料放在 Data\\Desktop。\r\n" +
            "登录后 Data 可能包含敏感信息，请勿分享。部分系统缓存和登录状态可能留在电脑上。\r\n" +
            "随包工具保存在 runtime 文件夹中。移动前请先完全退出 Codex。\r\n" :
            "运行安装包时可修改安装目录。默认目录在 %LOCALAPPDATA%\\CodexWin32 下。\r\n" +
            "自定义安装时工具保存在 runtime 中。默认安装可使用用户工具缓存，已有缓存会保留。\r\n" +
            "移除时请先退出程序，删除对应版本目录和快捷方式。不要删除共用缓存或用户数据。\r\n";
        string en = portable ?
            "Copy this whole folder to a writable location. Keep portable.flag and the launcher together.\r\n" +
            "The launcher stores Codex settings in Data\\CodexHome and desktop data in Data\\Desktop.\r\n" +
            "After sign-in, Data may contain sensitive material. Do not share it. Some caches and sign-in state\r\n" +
            "may remain on the PC. Tools, if bundled, stay in runtime. Quit Codex before moving the folder.\r\n" :
            "Choose the installation folder during setup. The default is under %LOCALAPPDATA%\\CodexWin32.\r\n" +
            "Custom installs keep tools under runtime. Default installs may use the user cache, preserving existing caches.\r\n" +
            "To remove a copy, quit Codex and remove its version folder and shortcut. Keep shared caches and user data.\r\n";
        return "Codex " + (portable ? "便携版 " : "迁移版 ") + s.AppVersion + "  ·  Windows x64\r\n\r\n" +
            zh + "\r\n" +
            "双击 Start Codex.exe 打开桌面端，Codex CLI.cmd 可打开命令行。\r\n" +
            "在目标电脑打开同目录的 CodexDoctor.exe，选择核心检测以启动 Codex 桌面端并验证启动情况。\r\n" +
            "登录 Codex 后，全面检测还包括电脑操作（Computer Use）实测。检查需手动开始。\r\n\r\n" +
            "原始桌面程序为 app\\" + s.GuiExe + "，后端为 app\\resources\\codex.exe。\r\n" +
            "工具组件版本为 " + (s.RuntimeVersion ?? "未随包提供") + "。\r\n" +
            "本工具未迁移原电脑的账户、凭据、聊天记录或项目。首次使用需要联网登录。\r\n\r\n" +
            "这是非官方的个人迁移副本，保留原程序版本。Windows 10 LTSC 2019 x64 的系统版本号为 17763。\r\n" +
            "源包声明的最低系统构建号为 " + s.MinimumBuild + "，该数字不能保证在特定设备上正常运行。\r\n" +
            "安装和启动器使用 .NET Framework 4.7.2 或更高版本。安装不需要商店、winget 或管理员权限。\r\n" +
            "商店更新、资源管理器集成和协议关联可能不可用。沙盒配置可能需要管理员协助。\r\n\r\n" +
            "Codex " + s.AppVersion + "  ·  Windows x64  ·  Unofficial migration copy\r\n\r\n" +
            en + "\r\n" +
            "Double-click Start Codex.exe for the desktop app or Codex CLI.cmd for the CLI.\r\n" +
            "On the target PC, open CodexDoctor.exe in this folder. Choose Core to launch the Codex desktop app\r\n" +
            "and verify startup. After you sign in to Codex, Full also includes live Computer Use checks.\r\n" +
            "Checks start only when selected.\r\n\r\n" +
            "The desktop program is app\\" + s.GuiExe + " and the backend is app\\resources\\codex.exe.\r\n" +
            "Optional runtime package  " + (s.RuntimeVersion ?? "not included") + "\r\n" +
            "No accounts, credentials, conversations or projects are included. Sign in online on this PC.\r\n" +
            "The source package declares minimum Windows build " + s.MinimumBuild + ". LTSC 2019 is build 17763.\r\n" +
            "Compatibility depends on the original Codex build. No version conversion is performed.\r\n" +
            "The installer and launcher need .NET Framework 4.7.2 or later. Installation does not require the Store,\r\n" +
            "winget or administrator rights. Store updates, Explorer integration and protocol handling may be unavailable.\r\n" +
            "Sandbox provisioning may require administrator approval.\r\n";
    }

    static void WritePayload(SourceInfo s, Func<string,Stream> create, bool portable, Action<int,string> report) {
        var inv = new StringBuilder();
        Collector.Write(s,create,inv,report);
        Add(create,Package.Launcher,Resource("Launch"),inv);
        Add(create,Package.Doctor,Resource("Doctor"),inv);
        Add(create,"desktop.txt",Package.Utf8.GetBytes(s.GuiExe),inv);
        Add(create,"version.txt",Package.Utf8.GetBytes(s.AppVersion),inv);
        if (portable) Add(create,"portable.flag",Package.Utf8.GetBytes("Codex Portable\r\n"),inv);
        Add(create,"Codex CLI.cmd",Encoding.ASCII.GetBytes("@echo off\r\n\"%~dp0Start Codex.exe\" --cli\r\n"),inv);
        Add(create,"README.txt",Package.Utf8.GetBytes("\uFEFF" + About(s,portable)),inv);
        Add(create,"inventory/files.sha256",Package.Utf8.GetBytes(inv.ToString()),null);
    }

    static string Destination(string dir, SourceInfo s, bool portable) {
        string stem = (portable ? "Codex-Portable-" : "Codex-Transfer-") + s.AppVersion + "-x64";
        for (int i = 0; ; i++) {
            string path = Path.Combine(dir,stem + (i == 0 ? "" : " (" + i + ")") + (portable ? "" : ".exe"));
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
        }
    }

    static string MakePortable(SourceInfo s,string dir, Action<int,string> report) {
        string target = Destination(dir,s,true);
        string stage = Path.Combine(dir,".cx-" + Guid.NewGuid().ToString("N").Substring(0,20));
        string prefix = stage + Path.DirectorySeparatorChar;
        if (Directory.Exists(stage)) throw new IOException(L.T("临时目录冲突，请重试。","Temporary folder conflict. Try again."));
        Directory.CreateDirectory(stage);
        try {
            WritePayload(s, name => {
                string relative = name.Replace('/','\\');
                int length = Math.Max(target.Length,stage.Length) + 1;
                if (length + relative.Length >= 260 || length + relative.LastIndexOf('\\') >= 248)
                    throw new PathTooLongException(L.T("路径过长，请选择更短的便携版保存位置。",
                        "The portable path is too long. Choose a shorter destination."));
                string file = Path.GetFullPath(Path.Combine(stage,relative));
                if (!file.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || relative.Contains(":"))
                    throw new InvalidDataException(L.T("无效的文件路径。","Invalid file path."));
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                return new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);
            },true,(n,m) => report(n * 99 / 100,m));
            report(999,L.T("正在保存便携文件夹","Saving the portable folder"));
            Directory.Move(stage,target);
            return target;
        } finally {
            if (Directory.Exists(stage) && Path.GetDirectoryName(stage) == Path.GetDirectoryName(target) &&
                (File.GetAttributes(stage) & FileAttributes.ReparsePoint) == 0) Directory.Delete(stage,true);
        }
    }

    internal static string Make(SourceInfo s, string folder, Action<int,string> report, bool portable = false) {
        if (String.IsNullOrWhiteSpace(folder)) throw new IOException(L.T("请选择保存目录。","Choose an output folder."));
        string dir = Path.GetFullPath(folder);
        Directory.CreateDirectory(dir);
        if (portable) return MakePortable(s,dir,report);
        var stub = Resource("Setup");
        if (stub.Length >= Package.HashPosition) throw new InvalidDataException(L.T("安装器超出预留空间。","Installer header is too large."));
        string temp = Path.Combine(dir,".codex-" + Guid.NewGuid().ToString("N") + ".partial");
        bool created = false;
        try {
            using (var file = new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,262144)) {
                created = true;
                file.Write(stub,0,stub.Length);
                file.SetLength(Package.Offset);
                file.Position = Package.Offset;
                using (var z = new ZipArchive(file,ZipArchiveMode.Create,true,Encoding.UTF8)) {
                    WritePayload(s, name => {
                        var entry = z.CreateEntry(name,CompressionLevel.Fastest);
                        entry.LastWriteTime = Package.Stamp;
                        return entry.Open();
                    },false,(n,m) => report(n * 93 / 100,m));
                }
                byte[] hash = Package.Digest(file,(n,m) => report(930 + n*35/1000,m));
                file.Position = Package.HashPosition;
                file.Write(hash,0,hash.Length);
                file.Flush(true);
            }
            using (var file = File.OpenRead(temp)) {
                Package.Verify(file,(n,m) => report(965 + n*34/1000,L.T("正在复核导出的迁移包","Verifying the exported package")));
                using (var z = new ZipArchive(file,ZipArchiveMode.Read))
                    if (Package.CheckLayout(z) != s.AppVersion) throw new InvalidDataException(L.T("版本校验失败。","Version check failed."));
            }
            report(999,L.T("正在保存迁移包","Saving package"));
            string output = Destination(dir,s,false);
            File.Move(temp,output);
            created = false;
            return output;
        } finally {
            if (created) File.Delete(temp);
        }
    }

    [STAThread]
    static int Main(string[] args) {
        args = L.Options(args);
        if (args.Length == 0) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ExportWindow());
            return 0;
        }
        try {
            Package.UseUtf8Streams();
            bool probe = args.Length == 1 && args[0] == "--probe";
            bool portable = args.Length == 2 && args[0] == "--portable";
            if (!probe && !portable && !(args.Length == 2 && args[0] == "--export")) {
                Console.Error.WriteLine("CodexMigration.exe [--zh|--en] --probe | --export <folder> | --portable <folder>");
                return 2;
            }
            var source = Discovery.Find();
            Console.WriteLine("Codex {0}  x64  {1}  Windows build {2}  Runtime {3}",
                source.AppVersion,source.GuiExe,source.MinimumBuild,source.RuntimeVersion ?? "none");
            if (probe) return 0;
            int last = -1;
            string path = Make(source,args[1],(n,m) => {
                if (n/50 > last) { last = n/50; Console.WriteLine("{0}% {1}",n/10,m); }
            },portable);
            Console.WriteLine(DoctorHint().Replace("\r\n"," "));
            Console.WriteLine(path);
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
