using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Win32 Setup / Codex 迁移安装")]
[assembly: AssemblyVersion("1.2.0.0")]

internal sealed class Installer : Window {
    const string ShortcutTag = "Codex LTSC Migration";
    static readonly string Self = Assembly.GetExecutingAssembly().Location;

    readonly Label location, hint, tools;
    readonly TextBox folder;
    readonly Button browse, reset, install;
    string suggested, version;
    bool canceled, failed;

    Installer() : base(393) {
        location = Caption(29,119,535,25,10,true);
        folder = new TextBox { Bounds = new Rectangle(31,152,427,32) };
        Controls.Add(folder);
        browse = Btn(468,148,97,34,false);
        hint = Caption(29,194,542,25,9,false);
        tools = Caption(29,221,542,45,9,false);
        reset = Btn(31,331,160,40,false);
        install = Btn(347,331,218,40,true);
        browse.Click += delegate {
            using (var picker = new FolderBrowserDialog {
                Description = L.T("选择安装文件夹，程序将直接安装在这里。","Choose the exact folder for Codex."),
                SelectedPath = Directory.Exists(folder.Text) ? folder.Text : ""
            }) {
                if (picker.ShowDialog(this) == DialogResult.OK) folder.Text = picker.SelectedPath;
            }
        };
        reset.Click += delegate { folder.Text = suggested; };
        folder.TextChanged += delegate { canceled = failed = false; Translate(); };
        install.Click += delegate { RunInstall(); };
        AcceptButton = install;
        cancel.Visible = false;
        // The preview supplies a suggested path only. Verify the full payload before writing.
        using (var file = File.OpenRead(Self)) {
            var hash = new byte[32];
            file.Position = Package.HashPosition;
            if (file.Read(hash,0,hash.Length) != hash.Length)
                throw new InvalidDataException(L.T("迁移包不完整，请重新复制。","Incomplete package. Copy the file again."));
            using (var z = new ZipArchive(file,ZipArchiveMode.Read)) version = Package.CheckLayout(z);
            suggested = DefaultFolder(version,Package.Hex(hash));
        }
        folder.Text = suggested;
        Translate();
        ResumeLayout(true);
    }
    static string DefaultFolder(string appVersion,string digest) {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (String.IsNullOrEmpty(local)) return "";
        return Path.Combine(local,"CodexWin32",appVersion + "-" + digest.Substring(0,10));
    }
    bool DefaultSelected() {
        return !String.IsNullOrEmpty(suggested) &&
            String.Equals(folder.Text.Trim().Trim('"').TrimEnd('\\'),suggested,StringComparison.OrdinalIgnoreCase);
    }
    protected override void Translate() {
        base.Translate();
        Text = L.T("Codex 迁移安装  ·  非官方","Codex Win32 Setup  ·  Unofficial");
        heading.Text = busy ? L.T("正在安装 Codex","Installing Codex") : L.T("安装 Codex","Install Codex");
        intro.Text = "Codex " + version + "   /   x64\r\n" +
            L.T("为当前用户安装，完成后创建桌面快捷方式并启动。","Setup adds a desktop shortcut for this user and opens Codex.");
        location.Text = L.T("安装目录","Installation folder");
        browse.Text = L.T("浏览…","Browse…");
        hint.Text = L.T("请选择新目录或空目录，程序将直接安装在所选目录中。",
                        "Choose a new or empty folder. Setup installs directly into it.");
        tools.Text = DefaultSelected()
            ? L.T("默认安装会优先将随包工具放在用户缓存中，保留已有缓存。",
                  "The default installation uses the user cache for bundled tools and preserves existing caches.")
            : L.T("自定义安装会将随包工具保存在所选目录下的 runtime 文件夹中。",
                  "Bundled tools stay in the runtime subfolder of your chosen folder.");
        reset.Text = L.T("恢复默认目录","Restore default");
        reset.Enabled = !busy && !String.IsNullOrEmpty(suggested) && !DefaultSelected();
        install.Text = L.T("安装并启动","Install and launch");
        install.Enabled = !busy && !String.IsNullOrWhiteSpace(folder.Text);
        if (!busy) {
            status.ForeColor = failed ? Amber : Muted;
            status.Text = canceled ? L.T("安装已取消，可以重试。","Installation canceled. You can try again.") :
                failed ? L.T("安装未完成，请检查目录后重试。","Check the folder and try again.") :
                L.T("安装前将校验迁移包。","Setup will verify the package before installation.");
        }
    }
    async void RunInstall() {
        if (busy) return;
        bool useDefault = DefaultSelected(), success = false;
        string path = folder.Text.Trim().Trim('"');
        canceled = failed = false;
        Running(true);
        lang.Enabled = true;
        install.Visible = folder.Enabled = browse.Enabled = false;
        Translate();
        status.ForeColor = Muted;
        status.Text = L.T("正在检查迁移包","Checking the package");
        try {
            if (!Path.IsPathRooted(path) || Path.GetPathRoot(path).Length < 3)
                throw new IOException(L.T("请输入完整的安装路径。","Enter a full installation path."));
            string root = await Task.Run(() => Install(path,false,useDefault,Report));
            Shortcut(root);
            DoctorPrompt.Offer(this, root, false);
            Process.Start(new ProcessStartInfo(Path.Combine(root,Package.Launcher)) {
                WorkingDirectory = root, UseShellExecute = false
            });
            success = true;
            Environment.ExitCode = 0;
        } catch (OperationCanceledException) {
            canceled = true;
            Environment.ExitCode = 3;
        } catch (Exception e) {
            failed = true;
            Environment.ExitCode = 1;
            MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        } finally {
            Running(false);
            if (success) Close();
            else {
                install.Visible = folder.Enabled = browse.Enabled = true;
                percent.Text = "";
                bar.Value = 0;
                Translate();
            }
        }
    }
    static void Unpack(ZipArchive zip,string stage,Action<int,string> report) {
        long total = zip.Entries.Sum(e => e.Length);
        int count = 0;
        long written = 0;
        string prefix = Path.GetFullPath(stage) + "\\";
        byte[] buffer = new byte[262144];
        var timer = Stopwatch.StartNew();
        foreach (var entry in zip.Entries) {
            string name = entry.FullName.Replace('/', '\\');
            string target = Path.GetFullPath(Path.Combine(stage,name));
            if (name.Contains(":") || Path.IsPathRooted(name) ||
                !target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("迁移包内的路径无效。","Invalid archive path."));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var input = entry.Open())
            using (var output = new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                int n;
                while ((n = input.Read(buffer,0,buffer.Length)) > 0) {
                    output.Write(buffer,0,n);
                    written += n;
                    if (timer.ElapsedMilliseconds >= 100) {
                        report(100 + (int)(written*550/total + (long)count*340/zip.Entries.Count),
                            name.StartsWith("runtime\\", StringComparison.Ordinal) ?
                            L.T("正在安装工具组件","Installing runtime tools") : L.T("正在释放程序文件","Extracting Codex"));
                        timer.Restart();
                    }
                }
                if (output.Position != entry.Length)
                    throw new IOException(L.T("文件不完整  ","Incomplete file  ") + name);
            }
            count++;
        }
    }

    // Only a default installation can move its tools into the independently updated cache.
    static bool Intact(ZipArchive z,string root,bool useDefault,Action<int,string> report) {
        var hashes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using (var input = new StreamReader(z.GetEntry("inventory/files.sha256").Open(),Package.Utf8)) {
            string row;
            while ((row = input.ReadLine()) != null) {
                if (row.Length <= 66) return false;
                hashes.Add(row.Substring(66),row.Substring(0,64));
            }
        }
        string cache = CacheFolder();
        bool shared = useDefault && cache.Length > 0 && !Directory.Exists(Path.Combine(root,"runtime")) &&
                      File.Exists(Path.Combine(cache,"runtime.json"));
        var files = z.Entries.Where(e => !(shared && e.FullName.StartsWith("runtime/",StringComparison.Ordinal)) &&
                                         e.FullName != "inventory/files.sha256").ToList();
        int done = 0;
        using (var sha = new SHA256Cng()) {
            foreach (var item in files) {
                string path = Path.GetFullPath(Path.Combine(root,item.FullName.Replace('/','\\')));
                string expected;
                if (!path.StartsWith(root + "\\",StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ||
                    !hashes.TryGetValue(item.FullName,out expected)) return false;
                using (var f = File.OpenRead(path)) {
                    if (f.Length != item.Length || Package.Hex(sha.ComputeHash(f)) != expected) return false;
                }
                report(100 + 890 * ++done / files.Count,L.T("正在验证已安装的程序","Checking the existing installation"));
            }
        }
        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateDirectoryW(string path,IntPtr security);

    static IOException Occupied(string path) {
        return new IOException(L.T("所选目录已被占用。请选择新目录或空目录。\r\n",
            "This location is in use. Choose a new or empty folder.\r\n") + path);
    }

    static void MoveItem(string from,string to) {
        if (Directory.Exists(from)) Directory.Move(from,to);
        else File.Move(from,to);
    }

    // Preserve the user's existing empty directory, including its permissions. Move only
    // our staged children, with the completion marker last. No move replaces a file.
    static void CommitToEmpty(string stage,string destination) {
        if (Directory.EnumerateFileSystemEntries(destination).Any(p => !String.Equals(p,stage,StringComparison.OrdinalIgnoreCase)))
            throw Occupied(destination);
        var moved = new Stack<string>();
        try {
            foreach (string item in Directory.GetFileSystemEntries(stage).OrderBy(p => Path.GetFileName(p) == ".payload")) {
                string name = Path.GetFileName(item);
                MoveItem(item,Path.Combine(destination,name));
                moved.Push(name);
            }
        } catch {
            while (moved.Count > 0) {
                string name = moved.Pop();
                MoveItem(Path.Combine(destination,name),Path.Combine(stage,name));
            }
            throw;
        }
        Directory.Delete(stage,false);
    }

    static string Install(string path,bool extractOnly,bool useDefault,Action<int,string> report) {
        if (String.IsNullOrWhiteSpace(path))
            throw new IOException(L.T("请输入安装目录。","Enter an installation folder."));
        string destination = Path.GetFullPath(path).TrimEnd('\\');
        string parent = Path.GetDirectoryName(destination);
        if (String.IsNullOrEmpty(parent) || destination.StartsWith(@"\\?\",StringComparison.Ordinal) ||
            destination.StartsWith(@"\\.\",StringComparison.Ordinal))
            throw new IOException(L.T("请指定有效的子目录。","Choose a valid subfolder."));
        if (!extractOnly && destination.Contains(";"))
            throw new IOException(L.T("安装目录不能包含分号，否则工具无法正常启动。","Choose a folder without semicolons so the tools can start."));
        using (var file = File.OpenRead(Self)) {
            var digest = Package.Verify(file,(n,m) => report(n/10,m));
            using (var z = new ZipArchive(file,ZipArchiveMode.Read,true)) {
                string version = Package.CheckLayout(z);
                useDefault = useDefault && String.Equals(destination,DefaultFolder(version,digest),StringComparison.OrdinalIgnoreCase);
                bool existing = Directory.Exists(destination);
                if (File.Exists(destination) || (existing && extractOnly)) throw Occupied(destination);
                if (existing) {
                    if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException(L.T("请选择实际目录，不能直接使用目录链接。","Select a folder rather than a directory link."));
                    string marker = Path.Combine(destination,".payload");
                    if (File.Exists(marker) && new FileInfo(marker).Length == digest.Length && File.ReadAllText(marker) == digest) {
                        if (Intact(z,destination,useDefault,report)) return destination;
                        throw new IOException(L.T("现有程序文件已损坏或被修改。请退出 Codex，重命名以下文件夹后重试。\r\n",
                            "Installed files have changed. Quit Codex, rename this folder and run setup again.\r\n") + destination);
                    }
                    if (Directory.EnumerateFileSystemEntries(destination).Any()) throw Occupied(destination);
                }
                string stageParent = existing ? destination : parent;
                string stage = Path.Combine(stageParent,".cx-" + Guid.NewGuid().ToString("N").Substring(0,12));
                if (Math.Max(stage.Length,destination.Length) + 1 + z.Entries.Max(e => e.FullName.Length) >= 260)
                    throw new PathTooLongException(L.T("目标路径过长，请选用路径较短的新目录。",
                        "The destination path is too long. Choose a shorter, new folder."));
                Directory.CreateDirectory(parent);
                if (!CreateDirectoryW(stage,IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
                try {
                    Unpack(z,stage,report);
                    File.WriteAllText(Path.Combine(stage,".payload"),digest);
                    report(995,L.T("正在完成安装","Finishing installation"));
                    if (existing) CommitToEmpty(stage,destination);
                    else Directory.Move(stage,destination);
                } catch {
                    try {
                        if (Directory.Exists(stage) && Path.GetDirectoryName(Path.GetFullPath(stage)) == stageParent &&
                            (File.GetAttributes(stage) & FileAttributes.ReparsePoint) == 0) Directory.Delete(stage,true);
                    } catch (IOException) {} catch (UnauthorizedAccessException) {}
                    throw;
                }
                if (useDefault) PlaceTools(destination);
                return destination;
            }
        }
    }

    static string CacheFolder() {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return String.IsNullOrEmpty(user) ? "" : Path.Combine(user,@".cache\codex-runtimes\codex-primary-runtime");
    }
    static void PlaceTools(string root) {
        string target = CacheFolder();
        string from = Path.Combine(root,"runtime");
        if (String.IsNullOrEmpty(target) || !Directory.Exists(from)) return;
        if (Directory.Exists(target) || File.Exists(target)) return;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Directory.Move(from,target);
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
        // Existing cache or different volume: launcher uses the side-by-side tools.
    }
    static void Shortcut(string root) {
        try {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (String.IsNullOrEmpty(desktop)) return;
            string path = Path.Combine(desktop,"Codex Win32.lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link = shell.CreateShortcut(path);
            if (File.Exists(path) && (string)link.Description != ShortcutTag) {
                path = Path.Combine(desktop,"Codex LTSC.lnk");
                link = shell.CreateShortcut(path);
                if (File.Exists(path) && (string)link.Description != ShortcutTag) return;
            }
            link.TargetPath = Path.Combine(root,Package.Launcher);
            link.WorkingDirectory = root;
            link.Description = ShortcutTag;
            link.IconLocation = Path.Combine(root,"app",File.ReadAllText(Path.Combine(root,"desktop.txt")).Trim()) + ",0";
            link.Save();
        } catch (Exception) { /* A managed desktop may disallow shortcuts. */ }
    }
    [STAThread]
    static int Main(string[] args) {
        args = L.Options(args);
        if (args.Length == 0) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try {
                Application.Run(new Installer());
                return Environment.ExitCode;
            } catch (Exception error) {
                MessageBox.Show(error.Message,L.T("无法打开迁移包","Cannot open the package"),
                    MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
        try {
            Package.UseUtf8Streams();
            if (args.Length == 1 && args[0] == "--verify") {
                using (var f = File.OpenRead(Self)) {
                    Package.Verify(f,delegate {});
                    using (var z = new ZipArchive(f,ZipArchiveMode.Read))
                        Console.WriteLine("OK  Codex " + Package.CheckLayout(z));
                }
            } else if (args.Length == 2 && (args[0] == "--extract" || args[0] == "--install-dir")) {
                Console.WriteLine(Install(args[1],args[0] == "--extract",false,delegate {}));
            } else return 2;
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
