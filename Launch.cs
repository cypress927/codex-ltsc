using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Migration Launcher (Unofficial) / Codex 迁移版启动器（非官方）")]
[assembly: AssemblyVersion("1.2.0.0")]

internal static class Launch
{
    private static string RequireFile(string folder, string name)
    {
        string file = Path.Combine(folder, name);
        if (!File.Exists(file) || new FileInfo(file).Length == 0)
            throw new FileNotFoundException(L.T("以下文件缺失或为空，请重新解压迁移包。",
                "A file is missing or empty. Extract the migration package again.") + "\r\n" + file);
        return file;
    }

    private static string Desktop(string root, string app, string resources)
    {
        string name = File.ReadAllText(RequireFile(root, "desktop.txt"), Encoding.UTF8).Trim();
        bool owl = String.Equals(name, "ChatGPT.exe", StringComparison.OrdinalIgnoreCase);
        if (!owl && !String.Equals(name, "Codex.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("迁移包的桌面程序名称无效，请重新导出。",
                "The desktop executable name is invalid. Export a new migration package."));

        string gui = RequireFile(app, owl ? "ChatGPT.exe" : "Codex.exe");
        // On the dual-executable builds Codex.exe is only a package activation stub.
        if (!owl && (File.Exists(Path.Combine(app, "ChatGPT.exe")) || new FileInfo(gui).Length < 65536))
            throw new InvalidDataException(L.T("检测到应用商店启动别名，无法直接运行。请重新导出迁移包。",
                "The Microsoft Store alias cannot launch this copy. Export a new migration package."));
        RequireFile(resources, "app.asar");
        if (owl) RequireFile(resources, "webview.asar");
        return gui;
    }

    private static string PortableFolder(string root, string name)
    {
        string folder = Path.Combine(root, "Data", name);
        try {
            Directory.CreateDirectory(folder);
            // Directory.CreateDirectory also succeeds for an existing read-only directory.
            string probe = Path.Combine(folder, ".write-" + Guid.NewGuid().ToString("N"));
            using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write,
                                             FileShare.None, 4096, FileOptions.DeleteOnClose))
                file.WriteByte(0);
        } catch (Exception error) {
            if (!(error is IOException || error is UnauthorizedAccessException ||
                  error is System.Security.SecurityException)) throw;
            throw new IOException(L.T(
                "无法写入便携版数据目录。请确认磁盘空间充足，并将整个便携文件夹移到可写位置后重试。",
                "Cannot write portable data. Check free space and move the entire portable folder to a writable location.") +
                "\r\n" + folder + "\r\n" + error.Message, error);
        }
        return folder;
    }

    private static void AddTools(ProcessStartInfo start, string root, string resources, string home, bool portable)
    {
        var env = start.EnvironmentVariables;
        var paths = new List<string>();
        if (!resources.Contains(";")) paths.Add(resources);
        string deps = Path.Combine(root, @"runtime\dependencies");
        if (!portable && !Directory.Exists(deps) && !String.IsNullOrEmpty(home))
            deps = Path.Combine(home, @".cache\codex-runtimes\codex-primary-runtime\dependencies");
        if (Directory.Exists(deps)) {
            string pwsh = Path.Combine(deps, @"native\powershell\pwsh.exe");
            if (File.Exists(pwsh)) env["CODEX_POWERSHELL_PATH"] = pwsh;
            string[] dirs = {
                @"native\git\cmd", @"native\powershell", @"node\bin", "python", @"python\Scripts",
                @"bin\fallback", @"native\poppler\Library\bin", @"native\tectonic",
                @"native\libheif\libheif\bin", @"native\jxrlib\jxrlib\bin"
            };
            // A semicolon in the install path would add unintended PATH entries.
            if (!deps.Contains(";")) {
                foreach (string sub in dirs) {
                    string dir = Path.Combine(deps, sub);
                    if (Directory.Exists(dir)) paths.Add(dir);
                }
            }
        }
        if (!String.IsNullOrEmpty(env["PATH"])) {
            if (!portable) paths.Add(env["PATH"]);
            else {
                // Another installation may have added its own runtime to this process's PATH.
                foreach (string item in env["PATH"].Split(';')) {
                    string path = item.Trim().Trim('"').Replace('/', '\\');
                    if (path.IndexOf(@"\.cache\codex-runtimes\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf(@"\WindowsApps\OpenAI.Codex", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf(@"\CodexWin32\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (path.Length > 0) paths.Add(item);
                }
            }
        }
        env["PATH"] = String.Join(";", paths);
    }

    internal static ProcessStartInfo Prepare(string root, bool cli)
    {
        root = Path.GetFullPath(root);
        bool portable = File.Exists(Path.Combine(root, "portable.flag"));
        string app = Path.Combine(root, "app");
        string resources = Path.Combine(app, "resources");
        string backend = RequireFile(resources, "codex.exe");
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var start = new ProcessStartInfo(cli ? backend : Desktop(root, app, resources));
        start.UseShellExecute = false;
        start.WorkingDirectory = cli ? home : app;
        var env = start.EnvironmentVariables;
        // This signal belongs to the launcher only, never to Codex or its subprocesses.
        env.Remove("CODEX_DOCTOR_START");
        if (portable) {
            // Recompute on every launch so the folder can move between drives.
            env["CODEX_HOME"] = PortableFolder(root, "CodexHome");
            env.Remove("CODEX_SQLITE_HOME");
            env.Remove("CODEX_CLI_PATH");
            env.Remove("CODEX_APP_SERVER_USE_LOCAL_DAEMON");
            env.Remove("CODEX_APP_RUNTIME_GIT_PATH");
            env.Remove("CODEX_POWERSHELL_PATH");
            env.Remove("CODEX_ELECTRON_USER_DATA_PATH");
            if (!cli) env["CODEX_ELECTRON_USER_DATA_PATH"] = PortableFolder(root, "Desktop");
        }
        AddTools(start, root, resources, home, portable);
        if (!cli) {
            // Let the desktop resolve its own backend even when started from another installation.
            env.Remove("CODEX_CLI_PATH");
            env.Remove("ELECTRON_RUN_AS_NODE");
            string data = env["CODEX_ELECTRON_USER_DATA_PATH"];
            if (String.IsNullOrWhiteSpace(data)) {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (String.IsNullOrEmpty(local))
                    throw new DirectoryNotFoundException(L.T("无法找到当前用户的本地应用数据目录。",
                        "Could not locate the current user's local app data folder."));
                data = Path.Combine(local, @"CodexWin32\DesktopData");
            }
            data = Path.GetFullPath(data);
            Directory.CreateDirectory(data);
            env["CODEX_ELECTRON_USER_DATA_PATH"] = data;
            start.Arguments = "--user-data-dir=\"" + data.TrimEnd('\\') + "\"";
        }
        return start;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try {
            bool cli = args.Length == 1 && args[0] == "--cli";
            if (!cli && args.Length != 0)
                throw new ArgumentException(L.T("直接打开启动器可运行桌面版，添加 --cli 可运行命令行版。",
                    "Run the launcher without arguments for the desktop app, or use --cli for the command line."));
            string root = AppDomain.CurrentDomain.BaseDirectory;
            var start = Prepare(root, cli);
            if (!cli && File.Exists(Path.Combine(root, "portable.flag"))) {
                bool fromDoctor = Environment.GetEnvironmentVariable("CODEX_DOCTOR_START") == "1";
                DoctorPrompt.Offer(null, root, true, fromDoctor);
            }
            using (Process child = Process.Start(start)) {
                if (child == null) throw new InvalidOperationException(L.T("无法启动 Codex。", "Could not start Codex."));
                if (child.WaitForExit(5000) && child.ExitCode != 0)
                    throw new InvalidOperationException(String.Format(
                        L.T("{0} 启动后退出，错误码 0x{1:X8}。\r\n请检查迁移包是否完整，以及系统是否支持此版本。",
                            "{0} exited during startup with code 0x{1:X8}.\r\nCheck that the package is complete and that your Windows version supports this build."),
                        Path.GetFileName(start.FileName), child.ExitCode));
            }
            return 0;
        } catch (Exception error) {
            MessageBox.Show(error.Message, L.T("Codex 启动失败", "Codex failed to start"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
