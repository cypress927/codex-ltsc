using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Win32 Setup / Codex 迁移安装")]
[assembly: AssemblyVersion("1.0.0.0")]

internal sealed class Installer : Window {
    const string ShortcutTag = "Codex LTSC Migration";
    static readonly string Self = Assembly.GetExecutingAssembly().Location;

    Installer() : base(252) {
        Translate();
        Shown += async delegate {
            Running(true);
            lang.Enabled = true;
            try {
                string root = await Task.Run(() => Install(null,Report));
                Shortcut(root);
                Process.Start(new ProcessStartInfo(Path.Combine(root,Package.Launcher)) {
                    WorkingDirectory = root, UseShellExecute = false
                });
            } catch (OperationCanceledException) { Environment.ExitCode = 3; }
            catch (Exception e) {
                Environment.ExitCode = 1;
                MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
            } finally { Running(false); Close(); }
        };
        ResumeLayout(true);
    }
    protected override void Translate() {
        base.Translate();
        Text = L.T("Codex 迁移安装  ·  非官方","Codex Win32 Setup  ·  Unofficial");
        heading.Text = L.T("正在安装 Codex","Installing Codex");
        intro.Text = L.T("仅为当前用户安装。完成后将自动启动，请使用自己的账号登录。",
            "Installing for your Windows account. Codex will open automatically when ready.");
        if (!busy) status.Text = L.T("正在检查迁移包","Checking your package");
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

    // The optional runtime can move to the shared user cache and update independently.
    // Check all immutable files against the inventory inside the verified installer.
    static bool Intact(ZipArchive z, string root, Action<int,string> report) {
        var hashes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using (var input = new StreamReader(z.GetEntry("inventory/files.sha256").Open(),Package.Utf8)) {
            string row;
            while ((row = input.ReadLine()) != null) {
                if (row.Length <= 66) return false;
                hashes.Add(row.Substring(66),row.Substring(0,64));
            }
        }
        var files = z.Entries.Where(e => !e.FullName.StartsWith("runtime/",StringComparison.Ordinal) &&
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

    static string Install(string destination,Action<int,string> report) {
        bool normal = destination == null;
        using (var file = File.OpenRead(Self)) {
            var digest = Package.Verify(file,(n,m) => report(n/10,m));
            using (var z = new ZipArchive(file,ZipArchiveMode.Read,true)) {
                string version = Package.CheckLayout(z);
                if (normal) {
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (String.IsNullOrEmpty(local))
                        throw new IOException(L.T("无法定位用户目录。","Local app data is unavailable."));
                    destination = Path.Combine(local,"CodexWin32",version + "-" + digest.Substring(0,10));
                    string marker = Path.Combine(destination,".payload");
                    if (File.Exists(marker) && File.ReadAllText(marker) == digest) {
                        if (Intact(z,destination,report)) return destination;
                        throw new IOException(L.T("现有程序文件已损坏或被修改。请退出 Codex，重命名以下文件夹后重试。\r\n",
                            "Installed files have changed. Quit Codex, rename this folder and run setup again.\r\n") + destination);
                    }
                }
                var parent = Path.GetDirectoryName(destination);
                if (String.IsNullOrEmpty(parent) || File.Exists(destination) || Directory.Exists(destination))
                    throw new IOException(L.T("目标已存在，请选择新目录或先重命名旧目录。\r\n",
                        "Destination already exists. Choose a new folder or rename the old one first.\r\n") + destination);
                Directory.CreateDirectory(parent);
                string stage = Path.Combine(parent,".cx-" + Guid.NewGuid().ToString("N").Substring(0,16));
                if (Math.Max(stage.Length,destination.Length) + 1 + z.Entries.Max(e => e.FullName.Length) >= 260)
                    throw new PathTooLongException(L.T("目标路径过长。请用 --extract 解压到路径较短的新目录。",
                        "The destination path is too long. Use --extract with a shorter, new folder."));
                if (Directory.Exists(stage)) throw new IOException(L.T("临时目录冲突，请重试。","Temporary folder conflict. Try again."));
                Directory.CreateDirectory(stage);
                try {
                    Unpack(z,stage,report);
                    File.WriteAllText(Path.Combine(stage,".payload"),digest);
                    report(995,L.T("正在完成安装","Finishing installation"));
                    Directory.Move(stage,destination);
                } catch {
                    try {
                        if (Directory.Exists(stage) && Path.GetDirectoryName(Path.GetFullPath(stage)) == parent &&
                            (File.GetAttributes(stage) & FileAttributes.ReparsePoint) == 0) Directory.Delete(stage,true);
                    } catch (IOException) {} catch (UnauthorizedAccessException) {}
                    throw;
                }
                if (normal) PlaceTools(destination);
                return destination;
            }
        }
    }

    static void PlaceTools(string root) {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string from = Path.Combine(root,"runtime");
        if (String.IsNullOrEmpty(user) || !Directory.Exists(from)) return;
        string target = Path.Combine(user,@".cache\codex-runtimes\codex-primary-runtime");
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
            Application.Run(new Installer());
            return Environment.ExitCode;
        }
        try {
            Package.UseUtf8Streams();
            if (args.Length == 1 && args[0] == "--verify") {
                using (var f = File.OpenRead(Self)) {
                    Package.Verify(f,delegate {});
                    using (var z = new ZipArchive(f,ZipArchiveMode.Read))
                        Console.WriteLine("OK  Codex " + Package.CheckLayout(z));
                }
            } else if (args.Length == 2 && args[0] == "--extract") {
                Console.WriteLine(Install(Path.GetFullPath(args[1]).TrimEnd('\\'),delegate {}));
            } else return 2;
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
