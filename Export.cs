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
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Export {
    static byte[] Resource(string name) {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var data = new MemoryStream()) {
            if (input == null) throw new InvalidDataException(L.T("工具缺少内置资源 ","Missing internal resource  ") + name);
            input.CopyTo(data);
            return data.ToArray();
        }
    }
    static void Add(ZipArchive z, string name, byte[] bytes, StringBuilder inventory) {
        ZipArchiveEntry entry = z.CreateEntry(name,CompressionLevel.Optimal);
        entry.LastWriteTime = Package.Stamp;
        using (var output = entry.Open()) output.Write(bytes,0,bytes.Length);
        if (inventory != null) {
            using (var sha = SHA256.Create())
                inventory.Append(Package.Hex(sha.ComputeHash(bytes))).Append("  ").Append(name).Append('\n');
        }
    }
    static string About(SourceInfo s) {
        return "Codex 迁移版 " + s.AppVersion + "  ·  Windows x64\r\n\r\n" +
            "双击 Start Codex.exe 打开桌面端，Codex CLI.cmd 可打开命令行。\r\n" +
            "原始桌面程序为 app\\" + s.GuiExe + "，后端为 app\\resources\\codex.exe。\r\n" +
            "工具组件版本为 " + (s.RuntimeVersion ?? "未随包提供") + "。\r\n" +
            "本工具未迁移原电脑的账户、凭据、聊天记录或项目。首次使用需要联网登录。\r\n\r\n" +
            "这是非官方的个人迁移副本，保留原程序版本。Windows 10 LTSC 2019 x64 的系统版本号为 17763。\r\n" +
            "源包声明的最低系统构建号为 " + s.MinimumBuild + "，该数字不能保证在特定设备上正常运行。\r\n" +
            "安装和启动器使用 .NET Framework 4.7.2 或更高版本。安装不需要商店、winget 或管理员权限。\r\n" +
            "商店更新、资源管理器集成和协议关联可能不可用。沙盒配置可能需要管理员协助。\r\n\r\n" +
            "程序按版本放在 %LOCALAPPDATA%\\CodexWin32 下。旧版本会保留，更新请在新电脑上重新生成迁移包。\r\n" +
            "工具组件优先放入 %USERPROFILE%\\.cache\\codex-runtimes\\codex-primary-runtime。\r\n" +
            "已有缓存会保留，此时随包的工具组件放在程序旁的 runtime 文件夹。清单中的 runtime 路径对应这些组件。\r\n" +
            "移除时请先退出程序，删除对应版本目录和快捷方式。不要删除其他程序可能共用的缓存或用户数据。\r\n\r\n" +
            "Codex " + s.AppVersion + "  ·  Windows x64  ·  Unofficial migration copy\r\n\r\n" +
            "Double-click Start Codex.exe for the desktop app or Codex CLI.cmd for the CLI.\r\n" +
            "The desktop program is app\\" + s.GuiExe + " and the backend is app\\resources\\codex.exe.\r\n" +
            "Optional runtime package  " + (s.RuntimeVersion ?? "not included") + "\r\n" +
            "No accounts, credentials, conversations or projects are included. Sign in online on this PC.\r\n" +
            "The source package declares minimum Windows build " + s.MinimumBuild + ". LTSC 2019 is build 17763.\r\n" +
            "Compatibility depends on the original Codex build. No version conversion is performed.\r\n" +
            "The installer and launcher need .NET Framework 4.7.2 or later. Installation does not require the Store,\r\n" +
            "winget or administrator rights. Store updates, Explorer integration and protocol handling may be unavailable.\r\n" +
            "Sandbox provisioning may require administrator approval.\r\n\r\n" +
            "Versions are kept under %LOCALAPPDATA%\\CodexWin32. Export again on the source PC for updates.\r\n" +
            "The optional runtime goes into %USERPROFILE%\\.cache\\codex-runtimes\\codex-primary-runtime.\r\n" +
            "Existing caches are preserved. In that case, the tools stay under runtime next to the app folder.\r\n" +
            "To remove a copy, quit Codex and remove its version folder and shortcut. Keep shared caches and user data.\r\n";
    }

    internal static string Make(SourceInfo s, string folder, Action<int,string> report) {
        if (String.IsNullOrWhiteSpace(folder)) throw new IOException(L.T("请选择保存目录。","Choose an output folder."));
        string dir = Path.GetFullPath(folder);
        Directory.CreateDirectory(dir);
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
                    var inv = new StringBuilder();
                    Collector.Write(s,z,inv,(n,message) => report(n * 93 / 100,message));
                    Add(z,Package.Launcher,Resource("Launch"),inv);
                    Add(z,"desktop.txt",Package.Utf8.GetBytes(s.GuiExe),inv);
                    Add(z,"version.txt",Package.Utf8.GetBytes(s.AppVersion),inv);
                    Add(z,"Codex CLI.cmd",Encoding.ASCII.GetBytes("@echo off\r\n\"%~dp0Start Codex.exe\" --cli\r\n"),inv);
                    Add(z,"README.txt",Package.Utf8.GetBytes("\uFEFF" + About(s)),inv);
                    Add(z,"inventory/files.sha256",Package.Utf8.GetBytes(inv.ToString()),null);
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
            string stem = "Codex-Transfer-" + s.AppVersion + "-x64";
            for (int i = 0; ; i++) {
                string output = Path.Combine(dir,stem + (i == 0 ? "" : " (" + i + ")") + ".exe");
                if (File.Exists(output) || Directory.Exists(output)) continue;
                File.Move(temp,output);
                created = false;
                return output;
            }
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
            if (!probe && !(args.Length == 2 && args[0] == "--export")) {
                Console.Error.WriteLine("CodexMigration.exe [--zh|--en] --probe | --export <folder>");
                return 2;
            }
            var source = Discovery.Find();
            Console.WriteLine("Codex {0}  x64  {1}  Windows build {2}  Runtime {3}",
                source.AppVersion,source.GuiExe,source.MinimumBuild,source.RuntimeVersion ?? "none");
            if (probe) return 0;
            int last = -1;
            string path = Make(source,args[1],(n,m) => {
                if (n/50 > last) { last = n/50; Console.WriteLine("{0}% {1}",n/10,m); }
            });
            Console.WriteLine(path);
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
