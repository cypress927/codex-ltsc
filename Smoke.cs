// Integration tests use a synthetic application tree. No installed Codex or account needed.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Reflection;
using System.Xml.Linq;

internal static class Smoke {
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine("OK  " + name);
    }
    static int Run(string program,string args) {
        var info = new ProcessStartInfo(program,args) {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true
        };
        using (var p = Process.Start(info)) {
            if (!p.WaitForExit(60000)) throw new TimeoutException(args);
            return p.ExitCode;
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
