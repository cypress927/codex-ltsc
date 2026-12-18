using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

internal static class DoctorCore {
    // ConPTY is the Windows terminal API. No shell, live session or desktop is attached.
    [StructLayout(LayoutKind.Sequential)]
    struct Coord {
        public short X, Y;
        public Coord(short x,short y) { X = x; Y = y; }
    }
    [DllImport("kernel32.dll")]
    static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,IntPtr attributes,int size);
    [DllImport("kernel32.dll")]
    static extern int CreatePseudoConsole(Coord size,SafeFileHandle input,SafeFileHandle output,uint flags,out IntPtr console);
    [DllImport("kernel32.dll")]
    static extern int ResizePseudoConsole(IntPtr console,Coord size);
    [DllImport("kernel32.dll")]
    static extern void ClosePseudoConsole(IntPtr console);

    static string Terminal() {
        SafeFileHandle input,writer,reader,output;
        string pipeError = L.T("无法创建终端管道。","Could not create terminal pipes.");
        if (!CreatePipe(out input,out writer,IntPtr.Zero,65536)) throw new InvalidOperationException(pipeError);
        using (input) using (writer) {
            if (!CreatePipe(out reader,out output,IntPtr.Zero,65536)) throw new InvalidOperationException(pipeError);
            using (reader) using (output) {
                try {
                    IntPtr console;
                    if (CreatePseudoConsole(new Coord(80,24),input,output,0,out console) != 0)
                        throw new InvalidOperationException(L.T("无法创建 Windows 伪控制台。","Windows could not create a pseudoconsole."));
                    try {
                        if (ResizePseudoConsole(console,new Coord(100,30)) != 0)
                            throw new InvalidOperationException(L.T("无法调整终端尺寸。","Could not resize the pseudoconsole."));
                    } finally { ClosePseudoConsole(console); }
                } catch (EntryPointNotFoundException) {
                    throw new InvalidOperationException(L.T("此系统缺少 ConPTY 接口。","This Windows version lacks the ConPTY API."));
                }
            }
        }
        return L.T("已创建、调整并关闭 Windows 伪控制台。","Created, resized and closed a Windows pseudoconsole.");
    }

    static string Cli(DoctorContext c,string cli) {
        string text = c.Run(cli,new[] { "--version" },30).Trim();
        var match = Regex.Match(text,@"\Acodex-cli ([0-9]{1,6}(?:\.[0-9]{1,6}){2,3}(?:-(?:alpha|beta|rc)(?:\.[0-9]{1,6}){0,4})?)\z");
        if (!match.Success)
            throw new InvalidOperationException(L.T("未识别到 Codex CLI 版本。","Unrecognized Codex CLI version."));
        return "codex-cli " + match.Groups[1].Value;
    }

    static bool Field(object data,params string[] path) {
        foreach (string name in path) {
            var obj = data as Dictionary<string,object>;
            if (obj == null || !obj.TryGetValue(name,out data)) return false;
        }
        return data != null;
    }

    static string Schema(DoctorContext c,string cli) {
        // Generate static protocol definitions instead of starting a server or initializing an account.
        c.Run(cli,new[] { "app-server","generate-json-schema","--out","core-schema" },45);
        string path = Path.Combine(c.Work,"core-schema","JSONRPCMessage.json");
        if (File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024) {
            var data = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path));
            if (Field(data,"definitions","JSONRPCRequest","properties","method") &&
                Field(data,"definitions","JSONRPCResponse","properties","result") &&
                Field(data,"definitions","JSONRPCError","properties","error"))
                return L.T("已生成并核对 JSON-RPC 请求、响应和错误结构。","Generated and checked JSON-RPC request, response and error schemas.");
        }
        throw new InvalidOperationException(L.T("未生成完整的 JSON-RPC 结构。","The generated JSON-RPC schema is missing or incomplete."));
    }

    static string Search(DoctorContext c,string rg) {
        const string file = "core-search.txt";
        File.WriteAllText(Path.Combine(c.Work,file),"first\ncore.marker\ncoreXmarker\n",Encoding.ASCII);
        string line = c.Run(rg,new[] { "--no-config","--color=never","--no-heading","--line-number",
            "--fixed-strings","core.marker",file },15);
        if (line.Trim() != "2:core.marker")
            throw new InvalidOperationException(L.T("文件搜索结果或行号不正确。","Unexpected search match or line number."));
        return L.T("已在测试文件中找到唯一匹配行。","Found the exact matching line in a test file.");
    }

    static string Git(DoctorContext c,string git) {
        const string repo = "core-repo";
        c.Run(git,new[] { "init","--quiet","--template=","--initial-branch=main",repo },30);
        File.WriteAllText(Path.Combine(c.Work,repo,"sample.txt"),"staged\n",Encoding.ASCII);
        c.Run(git,new[] { "-C",repo,"-c","core.autocrlf=false","add","--","sample.txt" },20);
        File.WriteAllText(Path.Combine(c.Work,repo,"sample.txt"),"changed\n",Encoding.ASCII);
        if (c.Run(git,new[] { "-C",repo,"show",":sample.txt" },20).Trim() != "staged")
            throw new InvalidOperationException(L.T("暂存区内容不符合预期。","The Git index returned unexpected data."));
        return L.T("已创建临时仓库并从暂存区读回原始内容。","Initialized a temporary repository and read the original staged contents.");
    }

    static string Shell(DoctorContext c,string pwsh) {
        string script = "$ErrorActionPreference='Stop'; " +
            "if(((1,2,3 | ForEach-Object { $_ * 2 }) -join ',') -ne '2,4,6'){exit 7}; " +
            "$PSVersionTable.PSVersion.ToString()";
        string version = c.Run(pwsh,new[] { "-NoLogo","-NoProfile","-NonInteractive","-Command",script },35).Trim();
        if (!Regex.IsMatch(version,@"\A[0-9]{1,5}(?:\.[0-9]{1,5}){2,3}(?:-preview\.[0-9]{1,4})?\z"))
            throw new InvalidOperationException(L.T("未收到 PowerShell 管道测试结果。","PowerShell did not confirm the pipeline test."));
        return "PowerShell " + version + L.T(" 管道运算通过。"," pipeline verified.");
    }

    internal static void Basic(DoctorContext c) {
        string resources = Path.Combine(c.Root,"app","resources");
        string cli = Path.Combine(resources,"codex.exe");
        c.Check("core.cli",L.T("Codex 命令行","Codex CLI"),() => Cli(c,cli));
    }
    internal static void Extras(DoctorContext c) {
        string resources = Path.Combine(c.Root,"app","resources");
        string cli = Path.Combine(resources,"codex.exe");
        c.Check("extra.schema",L.T("应用服务协议生成","App server schema generation"),() => Schema(c,cli));
        c.Check("extra.search",L.T("ripgrep 文件搜索","ripgrep file search"),() => Search(c,Path.Combine(resources,"rg.exe")));
        c.Check("extra.terminal",L.T("Windows 终端接口","Windows terminal API"),Terminal);
        string git = L.T("随包 Git 暂存区","Bundled Git index");
        string shell = L.T("随包 PowerShell 管道","Bundled PowerShell pipeline");
        if (String.IsNullOrEmpty(c.Runtime)) {
            string absent = L.T("未找到随包运行环境。","No bundled runtime was found.");
            c.Skip("extra.git",git,absent);
            c.Skip("extra.pwsh",shell,absent);
            return;
        }
        string native = Path.Combine(c.Runtime,"dependencies","native");
        c.Check("extra.git",git,() => Git(c,Path.Combine(native,@"git\cmd\git.exe")));
        c.Check("extra.pwsh",shell,() => Shell(c,Path.Combine(native,@"powershell\pwsh.exe")));
    }
}
