using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Doctor / Codex 迁移诊断 (Unofficial)")]
[assembly: AssemblyVersion("1.2.0.0")]

internal enum State { Pass, Fail, Found, Skip, Manual, Confirmed, Observed, Issue }

internal sealed class Result {
    internal string Id, Label, Detail;
    internal State Status;
    internal string StatusText {
        get {
            switch (Status) {
                case State.Pass: return L.T("通过","Passed");
                case State.Fail: return L.T("失败","Failed");
                case State.Found: return L.T("仅检测到","Detected");
                case State.Skip: return L.T("已跳过","Skipped");
                case State.Confirmed: return L.T("用户确认","User verified");
                case State.Observed: return L.T("交互完成","Interaction");
                case State.Issue: return L.T("用户报错","User issue");
                default: return L.T("待实测","Pending");
            }
        }
    }
    internal string Code { get { return Status.ToString().ToUpperInvariant(); } }
}

internal sealed partial class DoctorContext {
    internal readonly string Root;
    internal string Runtime { get; private set; }
    internal string Work { get; private set; }
    internal readonly List<Result> Results = new List<Result>();
    readonly HashSet<string> verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Action<string> progress;
    internal volatile bool Stopping;
    internal bool Ready { get; private set; }
    internal bool Failed { get { return Results.Any(x => x.Status == State.Fail || x.Status == State.Issue); } }
    internal readonly bool Full, Offline;
    internal DoctorContext(string root,Action<string> notify,bool full,bool offline) {
        Root = Path.GetFullPath(root);
        progress = notify;
        Full = full;
        Offline = offline;
    }
    void CancelIfNeeded() { if (Stopping) throw new OperationCanceledException(); }

    internal void Set(string id,string label,State state,string detail) {
        var row = Results.Find(x => x.Id == id);
        if (row == null) { row = new Result { Id = id }; Results.Add(row); }
        row.Label = label;
        row.Status = state;
        row.Detail = detail;
    }
    internal void Skip(string id,string label,string detail) { Set(id,label,State.Skip,detail); }
    internal void Found(string id,string label,string detail) { Set(id,label,State.Found,detail); }

    internal bool Check(string id,string label,Func<string> action) {
        CancelIfNeeded();
        progress(label);
        try {
            Set(id,label,State.Pass,action());
            return true;
        } catch (OperationCanceledException) { throw; }
        catch (Exception ex) {
            // No child output, paths, configuration, or stack traces in diagnostics.
            string reason = ex.GetType() == typeof(InvalidOperationException) ? ex.Message :
                ex is PathTooLongException ? L.T("路径过长，请移至短路径。","Move the copy to a shorter path.") :
                ex is UnauthorizedAccessException ? L.T("访问被拒绝，请检查目录权限。","Access denied. Check folder permissions.") :
                ex is FileNotFoundException || ex is DirectoryNotFoundException ? L.T("缺少文件，请检查迁移目录。","Missing file. Check the migration folder.") :
                ex is Win32Exception ? L.T("Windows 错误 ","Windows error ") + ((Win32Exception)ex).NativeErrorCode :
                L.T("无法完成检测，错误类型为 ","Could not complete check. Error type ") + ex.GetType().Name;
            if (reason.IndexOfAny(new[] { '\\','/', '\n','\r' }) >= 0 || reason.Length > 250)
                reason = L.T("无法完成检测，请检查应用版本和系统兼容性。","Check the app version and OS compatibility.");
            Set(id,label,State.Fail,reason);
            return false;
        }
    }

    static void Plain(string path) {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException(L.T("发现目录链接，已停止校验。","Link in migration tree. Verification stopped."));
    }
    static readonly string[] meta = { "Start Codex.exe", "desktop.txt", "version.txt", "portable.flag",
                                        "Codex CLI.cmd", "README.txt", "CodexDoctor.exe" };
    static bool Essential(string name) {
        if (name.StartsWith("runtime/",StringComparison.Ordinal)) return false;
        if (name.StartsWith("app/resources/",StringComparison.Ordinal)) {
            string relative=name.Substring(14);
            return !relative.Contains("/") && relative!="rg.exe" && !relative.StartsWith("codex-");
        }
        return name.StartsWith("app/",StringComparison.Ordinal) || name=="Start Codex.exe" ||
            name=="desktop.txt" || name=="version.txt" || name=="portable.flag";
    }
    string Inventory(bool essentials) {
        string dir = Path.Combine(Root,"inventory");
        string file = Path.Combine(dir,"files.sha256");
        Plain(dir);
        Plain(file);
        if (new FileInfo(file).Length > 32*1024*1024) throw new InvalidDataException();
        string[] rows = File.ReadAllLines(file,new UTF8Encoding(false,true));
        string runtime = Path.Combine(Root,"runtime");
        bool portable = File.Exists(Path.Combine(Root,"portable.flag"));
        bool shared = !portable && !Directory.Exists(runtime) && File.Exists(Path.Combine(Root,".payload"));
        if (shared) runtime = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @".cache\codex-runtimes\codex-primary-runtime");
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool tools = false;
        var checks=new List<KeyValuePair<string,string>>();
        {
            foreach (string row in rows) {
                CancelIfNeeded();
                if (row.Length <= 66 || row.Substring(64,2) != "  ") throw new InvalidDataException();
                string name = row.Substring(66);
                if (Essential(name)!=essentials) continue;
                bool dep = name.StartsWith("runtime/",StringComparison.Ordinal);
                if (!dep && !name.StartsWith("app/",StringComparison.Ordinal) && !meta.Contains(name))
                    throw new InvalidDataException();
                string[] parts = (dep ? name.Substring(8) : name).Split('/');
                string path = dep ? runtime : Root;
                foreach (var part in parts) {
                    if (String.IsNullOrEmpty(part) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                        part.EndsWith(".") || part.EndsWith(" ")) throw new InvalidDataException();
                    if (directories.Add(path)) Plain(path);
                    path = Path.Combine(path,part);
                }
                if (!verified.Add(path)) throw new InvalidDataException();
                checks.Add(new KeyValuePair<string,string>(path,row.Substring(0,64)));
                tools |= dep;
            }
        }
        int count=0;
        try {
            Parallel.ForEach(checks,new ParallelOptions { MaxDegreeOfParallelism=4 },
                () => new SHA256Cng(), (entry,loop,sha) => {
                    CancelIfNeeded();
                    Plain(entry.Key);
                    using (var f = File.OpenRead(entry.Key)) {
                        if (BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant() != entry.Value)
                            throw new InvalidOperationException(shared && entry.Key.StartsWith(runtime+"\\",StringComparison.OrdinalIgnoreCase)
                                ? L.T("共享工具缓存与导出版本不同。请尝试自定义目录安装。","Shared runtime differs from export. Try a custom installation.")
                                : L.T("文件校验失败，请重新复制或导出。","File checksum mismatch. Copy or export again."));
                    }
                    int done=System.Threading.Interlocked.Increment(ref count);
                    if (done==1 || done%256==0) progress(L.T("正在核对文件  ","Checking files  ") + done + " / " + checks.Count);
                    return sha;
                }, sha=>sha.Dispose());
        } catch (AggregateException errors) {
            CancelIfNeeded();
            throw errors.Flatten().InnerExceptions[0];
        }
        foreach (var name in new[] { "Start Codex.exe","desktop.txt","version.txt",@"app\resources\codex.exe",@"app\resources\app.asar" })
            Require(name);
        if (portable != verified.Contains(Path.Combine(Root,"portable.flag"))) throw new InvalidDataException();
        if (!essentials) Runtime = tools ? runtime : null;
        return count + L.T(" 个文件与导出清单一致。"," files match the export inventory.");
    }

    string Require(string name) {
        string path = Path.Combine(Root,name);
        if (!verified.Contains(path) || new FileInfo(path).Length == 0) throw new FileNotFoundException();
        return path;
    }
    string Layout() {
        string gui = File.ReadAllText(Require("desktop.txt")).Trim();
        Version v;
        if ((gui != "ChatGPT.exe" && gui != "Codex.exe") || !Version.TryParse(File.ReadAllText(Require("version.txt")).Trim(),out v))
            throw new InvalidDataException();
        if (gui == "ChatGPT.exe") Require(@"app\resources\webview.asar");
        Require(@"app\resources.pak");
        Require(@"app\icudtl.dat");
        using (var reader = new BinaryReader(File.OpenRead(Require(@"app\" + gui)))) {
            if (reader.ReadUInt16() != 0x5a4d) throw new InvalidDataException();
            reader.BaseStream.Position = 0x3c;
            reader.BaseStream.Position = reader.ReadInt32();
            if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664) throw new InvalidDataException();
        }
        return "Codex " + v + "  x64  ·  " + gui + L.T("，桌面资源齐全。"," and desktop resources present.");
    }
    static void Clean(DirectoryInfo dir) {
        Plain(dir.FullName);
        foreach (var entry in dir.EnumerateFileSystemInfos()) {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) entry.Delete();
            else if (entry is DirectoryInfo) Clean((DirectoryInfo)entry);
            else {
                if ((entry.Attributes & FileAttributes.ReadOnly) != 0) entry.Attributes &= ~FileAttributes.ReadOnly;
                entry.Delete();
            }
        }
        dir.Delete(false);
    }
    internal void Execute() {
        Found("host.windows","Windows x64","Windows " + Environment.OSVersion.Version + "  ·  " +
            (File.Exists(Path.Combine(Root,"portable.flag")) ? L.T("便携版","Portable") : L.T("安装目录","Installation")));
        if (!Check("bundle.sha256",L.T("启动文件校验","Startup file checksums"),()=>Inventory(true)) ||
            !Check("bundle.layout",L.T("桌面程序与资源","Desktop layout"),Layout)) {
            Skip("checks.stopped",L.T("组件运行测试","Execution tests"),
                L.T("未执行任何组件，请检查目录或重新导出。","No components run. Check the folder or export again."));
            return;
        }
        string temp = Path.Combine(Path.GetTempPath(),"CodexDoctor-" + Guid.NewGuid().ToString("N"));
        try {
            if (Directory.Exists(temp)) throw new IOException();
            Work = Directory.CreateDirectory(temp).FullName;
            DoctorCore.Basic(this);
            if (!Offline) Startup();
            else Skip("startup.window",L.T("桌面启动","Desktop startup"),L.T("离线模式不启动桌面。","Offline mode omits desktop launch."));
            if (Results.Any(x=>x.Id=="startup.window" && x.Status==State.Pass))
                Set("startup.screen",L.T("登录页或工作区","Sign-in or workspace"),State.Manual,
                    L.T("请确认窗口正常显示登录页或工作区。","Confirm that the sign-in page or workspace is displayed."));
            if (!Full) { Ready=true; return; }
            if (!Check("extra.sha256",L.T("附加文件校验","Additional checksums"),()=>Inventory(false))) {
                Skip("extra.stopped",L.T("附加组件","Add-ons"),L.T("文件未通过校验，已跳过附加测试。","Skipped add-ons after checksum failure."));
                return;
            }
            if (Runtime == null) Skip("extra.runtime",L.T("配套工具","Runtime"),L.T("导出时未包含工具包。","Optional runtime not exported."));
            else Found("extra.runtime",L.T("配套工具","Runtime"),Directory.Exists(Path.Combine(Root,"runtime")) ?
                L.T("使用迁移目录中的工具。","Using the exported runtime.") : L.T("已匹配共享工具缓存。","Shared cache matches the export."));
            Check("extra.io",L.T("临时工作区读写","Scratch workspace"),delegate {
                string path = Path.Combine(Work,"示例 text.txt");
                File.WriteAllText(path,"Codex 自检",Encoding.UTF8);
                if (File.ReadAllText(path) != "Codex 自检") throw new IOException();
                File.Delete(path);
                return L.T("中文路径和 UTF-8 文本读写成功。","Unicode path and UTF-8 text round trip.");
            });
            DoctorCore.Extras(this);
            DoctorExtensions.Run(this);
            DoctorTools.Run(this);
            Ready = true;
        } finally {
            if (Work != null) {
                try { Clean(new DirectoryInfo(Work)); }
                catch (Exception) {
                    Set("host.cleanup",L.T("清理临时文件","Temporary files"),State.Fail,
                        L.T("部分自检文件仍在系统临时目录中。","Some probe files remain in the Windows temp folder."));
                }
            }
        }
    }
    internal void Scan() {
        try { Execute(); }
        catch (OperationCanceledException) { Skip("checks.cancel",L.T("自检中断","Interrupted"),L.T("结果不完整。","Results incomplete.")); }
        catch (Exception ex) { Set("checks.error",L.T("自检中断","Interrupted"),State.Fail,ex.GetType().Name); }
        if (Full && Ready) foreach (var item in Live.Items()) Set(item.Id,item.Label,State.Manual,item.Help);
    }
    internal void ConfirmScreen(DialogResult answer) {
        var row=Results.Find(x=>x.Id=="startup.screen");
        if (row==null || answer==DialogResult.Cancel) return;
        bool yes=answer==DialogResult.Yes;
        Set(row.Id,row.Label,yes ? State.Confirmed : State.Issue,yes ?
            L.T("用户确认已显示登录页或工作区。","User saw the sign-in page or workspace.") :
            L.T("用户未看到正常的登录页或工作区。","User did not see the sign-in page or workspace."));
    }
    string CoreStatus() {
        if (Results.Any(x=>(x.Id.StartsWith("bundle.") || x.Id.StartsWith("core.") || x.Id.StartsWith("startup.")) &&
            (x.Status==State.Fail || x.Status==State.Issue))) return L.T("核心异常","Core failed");
        if (!Results.Any(x=>x.Id=="startup.window" && x.Status==State.Pass))
            return L.T("启动未验证","Startup unverified");
        return Results.Any(x=>x.Id=="startup.screen" && x.Status==State.Confirmed) ?
            L.T("核心通过","Core verified") : L.T("窗口响应，画面待确认","Window responsive, screen pending");
    }
    internal string Summary() {
        return CoreStatus() + "    |    " + String.Format(L.T("自动通过 {0} 项   ·   失败 {1} 项   ·   跳过 {2} 项   ·   待实测 {3} 项",
            "{0} passed   ·   {1} failed   ·   {2} skipped   ·   {3} pending"),
            Results.Count(r=>r.Status==State.Pass), Results.Count(r=>r.Status==State.Fail || r.Status==State.Issue),
            Results.Count(r=>r.Status==State.Skip),Results.Count(r=>r.Status==State.Manual));
    }
    internal string Report() {
        var text = new StringBuilder("Codex Doctor 1.2.0  ·  " + DateTime.UtcNow.ToString("u") + "\r\n");
        text.AppendLine((Full ? L.T("全面检测","Full check") : L.T("核心检测","Core check")) + (Offline ? "  ·  offline" : ""));
        text.AppendLine(Summary());
        text.AppendLine(L.T("“仅检测到”表示组件存在。交互完成只说明已收到正确输入，操作来源需用户核实。",
            "Detected means present only. An interaction records a correct response. Check who performed it."));
        foreach (var row in Results) text.AppendLine("[" + row.Code + "] " + row.Id + "  " + row.Label + "  ·  " + row.Detail);
        return text.ToString();
    }
}

internal static class Doctor {
    [STAThread] static int Main(string[] args) {
        args = L.Options(args);
        string root = AppDomain.CurrentDomain.BaseDirectory, report = null;
        bool cli = false, full=false, core=false, offline=false;
        for (int i = 0; i < args.Length; ++i) {
            if (args[i] == "--root" && i+1 < args.Length) root = args[++i];
            else if (args[i] == "--check") cli = true;
            else if (args[i] == "--full") full=true;
            else if (args[i] == "--core") core=true;
            else if (args[i] == "--offline") offline=true;
            else if (args[i] == "--report" && i+1 < args.Length) report = args[++i];
            else return 2;
        }
        DoctorContext.SetErrorMode(0x8003);
        if (core && full || !cli && (report!=null || full || core || offline)) return 2;
        if (!cli) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new DoctorWindow(root));
            return 0;
        }
        try {
            var check = new DoctorContext(root,delegate {},full,offline);
            check.Scan();
            var result = check.Report();
            if (report != null) {
                using (var file = new FileStream(report,FileMode.CreateNew,FileAccess.Write))
                using (var writer = new StreamWriter(file,new UTF8Encoding(true))) writer.Write(result);
            }
            using (var output = new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))) output.Write(result);
            return check.Failed || !check.Ready ? 1 : 0;
        } catch (Exception) { return 2; }
    }
}
