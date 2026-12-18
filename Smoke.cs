// Integration tests use a synthetic application tree. No installed Codex or account needed.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

internal static class Smoke {
    const string Canary = "private-doctor-fixture-72914";
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine("OK  " + name);
    }
    static int Run(string program,string args) {
        string output;
        return Run(program,args,out output);
    }
    static int Run(string program,string args,out string output) {
        var info = new ProcessStartInfo(program,args) {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
        };
        bool doctor = Path.GetFileName(program)==Package.Doctor;
        if (doctor) {
            info.EnvironmentVariables["OPENAI_API_KEY"] = Canary;
            info.EnvironmentVariables["CODEX_HOME"] = Path.Combine(Path.GetDirectoryName(program),Canary);
        }
        using (var p = Process.Start(info)) {
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(60000)) {
                p.Kill();
                throw new TimeoutException("Test process timed out");
            }
            if (!Task.WaitAll(new Task[] { stdout, stderr },5000))
                throw new TimeoutException("Test process streams did not close");
            output = stdout.Result;
            if (doctor) {
                string text = (output+stderr.Result).Replace('/','\\');
                string parent = Path.GetDirectoryName(Path.GetDirectoryName(program));
                if (text.Contains(Canary) || text.IndexOf(parent,StringComparison.OrdinalIgnoreCase)>=0)
                    throw new InvalidDataException("Diagnostics disclosed private test data");
            }
            return p.ExitCode;
        }
    }
    static string Offline(string folder,string args) {
        string output;
        int exit = Run(Path.Combine(folder,Package.Doctor),args,out output);
        // The fake desktop EXE is deliberately invalid. No probe should run past layout.
        Check(exit==1 && output.Contains("[SKIP] checks.stopped") &&
              !output.Contains("[MANUAL]") && !output.Contains(" core.") &&
              !output.Contains(" startup.") && !output.Contains(" extra.") &&
              !output.Contains(" ext.") && !output.Contains(" tools.") &&
              !output.Contains(" live.") && !Directory.Exists(Path.Combine(folder,"Data")) &&
              !Directory.Exists(Path.Combine(folder,Canary)), "offline doctor stops before execution or profile creation");
        return output;
    }
    static void DoctorBundle(string folder,string root,bool portable) {
        string exe = Path.Combine(folder,Package.Doctor);
        var rows = File.ReadAllLines(Path.Combine(folder,@"inventory\files.sha256"));
        using (var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("Doctor"))
        using (var sha = SHA256.Create()) {
            string digest = Package.Hex(sha.ComputeHash(embedded));
            Check(Package.Hex(sha.ComputeHash(File.ReadAllBytes(exe)))==digest &&
                  rows.Count(row => row==digest+"  "+Package.Doctor)==1,
                  (portable?"portable":"installer")+" ships the inventoried doctor executable");
        }
        string report = Path.Combine(root,portable?"便携 报告.txt":"安装 报告.txt");
        string mode = portable?"--zh --check --full --offline":"--en --check --core --offline";
        string save = " --report \""+report+"\"";
        string result = Offline(folder,mode+save);
        Check(result.Contains("[PASS] bundle.sha256") && result.Contains("[FAIL] bundle.layout") &&
              result.Contains("offline") && result==File.ReadAllText(report,Encoding.UTF8),
              "doctor verifies clean startup files, rejects synthetic PE and saves the same safe report");
        Check(portable
            ? result.Contains("全面检测") && result.Contains("核心异常") && result.Contains("自动通过 1 项")
            : result.Contains("Core check") && result.Contains("Core failed") && result.Contains("1 passed"),
            portable?"Chinese full offline summary":"English core offline summary");
        if (portable) return;
        byte[] before = File.ReadAllBytes(report);
        Check(Run(exe,"--zh --check --full --offline"+save)==2 && before.SequenceEqual(File.ReadAllBytes(report)),
              "doctor refuses to overwrite an existing report");
        Check(Run(exe,"--check --core --full --offline")==2,"doctor rejects conflicting check modes");

        string core = Path.Combine(folder,@"app\resources\app.asar");
        byte[] original = File.ReadAllBytes(core);
        File.WriteAllText(core,Canary);
        try {
            string damaged = Offline(folder,mode);
            Check(damaged.Contains("[FAIL] bundle.sha256") && !damaged.Contains("bundle.layout"),
                  "doctor detects damaged startup files before checking PE layout");
        } finally { File.WriteAllBytes(core,original); }

        // A matching digest for an existing sibling ensures a missing file cannot mask traversal.
        string inventory = Path.Combine(folder,@"inventory\files.sha256");
        byte[] clean = File.ReadAllBytes(inventory);
        string sibling = Path.Combine(root,Canary);
        File.WriteAllText(sibling,Canary);
        using (var sha = SHA256.Create()) {
            string digest = Package.Hex(sha.ComputeHash(File.ReadAllBytes(sibling)));
            File.AppendAllText(inventory,digest+"  app/../../"+Canary+"\n",Package.Utf8);
        }
        try {
            string invalid = Offline(folder,mode);
            Check(invalid.Contains("[FAIL] bundle.sha256") && !invalid.Contains("bundle.layout") &&
                  File.ReadAllText(sibling)==Canary,"doctor rejects an inventory path escaping the bundle");
        } finally { File.WriteAllBytes(inventory,clean); }
    }
    // Exercise the opt-in form with synthetic loopback requests. No installed browser,
    // account, proxy or external server participates in this test.
    static string LocalGet(string url) {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Proxy = null;
        request.Timeout = request.ReadWriteTimeout = 5000;
        request.AllowAutoRedirect = false;
        using (var response = request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(),Encoding.UTF8)) return reader.ReadToEnd();
    }
    static void BrowserForm() {
        var doctor=Assembly.Load(File.ReadAllBytes(Path.GetFullPath(@"out\CodexDoctor.exe")));
        var type=doctor.GetType("BrowserCheck",true);
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        using(var form=(IDisposable)Activator.CreateInstance(type,true)) {
            string url=(string)type.GetField("Url",flags).GetValue(form);
            Check(url.StartsWith("http://127.0.0.1:",StringComparison.Ordinal),"test form only uses loopback");
            var match=Regex.Match(LocalGet(url),@"<b>([0-9A-F]{6})</b>");
            Check(match.Success,"browser challenge uses a six-character code");
            var done=type.GetField("Complete",flags);
            string wrong=LocalGet(url+"?answer=wrong");
            Check(!(bool)done.GetValue(form) && wrong.Contains("<form"),"incorrect browser code is rejected");
            string success=LocalGet(url+"?answer="+match.Groups[1].Value);
            Check(!success.Contains("<form") && System.Threading.SpinWait.SpinUntil(
                ()=>(bool)done.GetValue(form),2000),"correct browser code completes challenge");
        }
    }
    static void FakeApp(string root) {
        XNamespace ns = "http://schemas.microsoft.com/appx/2010/blockmap";
        var map = new XElement(ns+"BlockMap",new XAttribute("HashMethod","http://www.w3.org/2001/04/xmlenc#sha256"));
        foreach (string name in new[] { "Codex.exe", "resources/app.asar", "resources/codex.exe",
            "resources/rg.exe", "icudtl.dat", "resources.pak" }) {
            string file = Path.Combine(root,"app",name);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            byte[] data = new byte[65537];
            data[65536] = 42;
            File.WriteAllBytes(file,data);
            using (var sha = SHA256.Create()) {
                map.Add(new XElement(ns+"File",new XAttribute("Name","app/"+name),new XAttribute("Size",data.Length),
                    new XElement(ns+"Block",new XAttribute("Hash",Convert.ToBase64String(sha.ComputeHash(data,0,65536)))),
                    new XElement(ns+"Block",new XAttribute("Hash",Convert.ToBase64String(sha.ComputeHash(data,65536,1))))));
            }
        }
        map.Save(Path.Combine(root,"AppxBlockMap.xml"));
        File.WriteAllText(Path.Combine(root,"unlisted.txt"),"must stay here");
    }
    static void Portable(SourceInfo source, string root) {
        string parent = Path.Combine(root,"便携 导出");
        string folder = Export.Make(source,parent,delegate {},true);
        Check(Path.GetDirectoryName(folder)==parent && File.Exists(Path.Combine(folder,"portable.flag")) &&
              !Directory.Exists(Path.Combine(folder,"Data")) && !File.Exists(Path.Combine(folder,"unlisted.txt")),
              "new portable folder without any existing account data");
        var rows = File.ReadAllLines(Path.Combine(folder,@"inventory\files.sha256"));
        foreach (var row in rows) {
            using (var stream = File.OpenRead(Path.Combine(folder,row.Substring(66))))
            using (var hash = SHA256.Create())
                if (Package.Hex(hash.ComputeHash(stream))!=row.Substring(0,64)) throw new InvalidDataException(row);
        }
        Check(rows.Any(row => row.EndsWith("  portable.flag")),"portable file checksums");
        DoctorBundle(folder,root,true);
        string second = Export.Make(source,parent,delegate {},true);
        Check(second != folder && Directory.Exists(folder) && Directory.Exists(second),"portable collision");
        // Prepare() builds launch settings without running a fake executable.
        var launcher = Assembly.Load(File.ReadAllBytes(Path.Combine(folder,Package.Launcher)));
        var prepare = launcher.GetType("Launch").GetMethod("Prepare",BindingFlags.NonPublic|BindingFlags.Static);
        string moved = Path.Combine(parent,"moved location");
        foreach (var dir in new[] {folder,moved}) {
            if (dir == moved) Directory.Move(folder,moved);
            foreach (bool cli in new[] {false,true}) {
                var start = (ProcessStartInfo)prepare.Invoke(null,new object[] {dir,cli});
                Check(start.FileName.StartsWith(dir+"\\",StringComparison.OrdinalIgnoreCase) &&
                    start.EnvironmentVariables["CODEX_HOME"]==Path.Combine(dir,@"Data\CodexHome") &&
                    (cli || start.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"]==Path.Combine(dir,@"Data\Desktop")),
                    (cli?"CLI":"Desktop")+" uses portable paths "+(dir==moved?"after move":"before move"));
            }
        }
        try {
            Export.Make(source,parent,delegate(int n,string message) {
                if (n>=990) throw new OperationCanceledException();
            },true);
            throw new Exception("Portable cancellation was ignored");
        } catch (OperationCanceledException) {}
        Check(Directory.GetFileSystemEntries(parent).Length==2,"portable cancellation cleanup");
    }
    static void CustomInstall(string exe,string root) {
        string path = Path.Combine(root,"自定义 安装");
        string option = "--install-dir \""+path+"\"";
        Directory.CreateDirectory(path);
        Check(Run(exe,option)==0 && File.Exists(Path.Combine(path,Package.Launcher)) &&
              !File.Exists(Path.Combine(path,"portable.flag")),"install into an existing empty directory");
        Check(Run(exe,option)==0,"reuse the same verified custom installation");
        File.WriteAllText(Path.Combine(path,"desktop.txt"),"changed");
        Check(Run(exe,option)!=0 && File.ReadAllText(Path.Combine(path,"desktop.txt"))=="changed",
              "reject changes to installed files");
        string other = Path.Combine(root,"new","Codex");
        Check(Run(exe,"--install-dir \""+other+"\"")==0 && File.Exists(Path.Combine(other,Package.Launcher)),
              "custom nested path");
        string occupied = Path.Combine(root,"occupied");
        Directory.CreateDirectory(occupied);
        string keep = Path.Combine(occupied,"existing");
        File.WriteAllText(keep,"keep");
        Check(Run(exe,"--install-dir \""+occupied+"\"")!=0 && File.ReadAllText(keep)=="keep" &&
              Directory.GetFileSystemEntries(occupied).Length==1,"no overwrite in an occupied folder");
    }
    static void Test(string root) {
        BrowserForm();
        FakeApp(root);
        var source = new SourceInfo { AppRoot=root, AppVersion="1.2.3.4", GuiExe="Codex.exe", MinimumBuild=17763 };
        L.Chinese = false;
        string first = Export.Make(source,root,delegate {});
        L.Chinese = true;
        string second = Export.Make(source,root,delegate {});
        Check(first != second && File.Exists(first),"same-name collision");
        Check(File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)),"repeatable export across languages");
        Check(Run(first,"--verify")==0,"installer checksum");
        Portable(source,root);
        CustomInstall(first,root);
        string target = Path.Combine(root,"中文 path");
        string extract = "--extract \"" + target + "\"";
        Check(Run(first,extract)==0 && File.Exists(Path.Combine(target,Package.Launcher)),"Unicode extraction");
        Check(!File.Exists(Path.Combine(target,"unlisted.txt")) && !Directory.Exists(Path.Combine(target,"runtime")),
              "no extra files or runtime");
        Check(Run(first,extract)!=0,"reject occupied destination");
        DoctorBundle(target,root,false);
        using (var stream = new FileStream(second,FileMode.Open,FileAccess.ReadWrite)) {
            stream.Position = Package.Offset + 200;
            int b = stream.ReadByte();
            stream.Position--;
            stream.WriteByte((byte)(b ^ 1));
        }
        Check(Run(second,"--en --verify")!=0,"detect changed archive");
        try {
            Export.Make(source,root,delegate { throw new OperationCanceledException(); });
            throw new Exception("Cancellation was ignored");
        } catch (OperationCanceledException) {}
        File.WriteAllText(Path.Combine(root,@"app\icudtl.dat"),"damaged");
        try {
            Export.Make(source,root,delegate {});
            throw new Exception("Damaged source accepted");
        } catch (InvalidDataException) {}
        try {
            Export.Make(source,root,delegate {},true);
            throw new Exception("Damaged portable source accepted");
        } catch (InvalidDataException) {}
        Check(!Directory.GetDirectories(root,".cx-*").Any(),"damaged portable source cleanup");
        Check(!Directory.GetFiles(root,"*.partial").Any(),"cancelled and damaged exports leave no partial package");
    }
    static int Main() {
        string parent = Path.GetFullPath("out");
        string root = Path.Combine(parent,"test-"+Guid.NewGuid().ToString("N").Substring(0,10));
        if (Directory.Exists(root)) return 2;
        Directory.CreateDirectory(root);
        try { Test(root); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == parent &&
                (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0) Directory.Delete(root,true);
        }
    }
}
