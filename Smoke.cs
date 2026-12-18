// Integration tests use a synthetic application tree. No installed Codex or account needed.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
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
