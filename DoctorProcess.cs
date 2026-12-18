using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed partial class DoctorContext {
    // Keep the probe process tree separate from the user's own tools.
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32.dll")]
    static extern bool TerminateJobObject(SafeFileHandle job, uint status);
    [DllImport("kernel32.dll")]
    internal static extern uint SetErrorMode(uint mode);

    internal static string Quote(string arg) {
        var text = new StringBuilder("\"");
        int slashes = 0;
        foreach (char ch in arg) {
            if (ch == '\\') { slashes++; continue; }
            text.Append('\\',ch == '"' ? 2 * slashes + 1 : slashes).Append(ch);
            slashes = 0;
        }
        return text.Append('\\',slashes * 2).Append('"').ToString();
    }

    ProcessStartInfo StartInfo(string exe,string[] args) {
        var s = new ProcessStartInfo(exe,String.Join(" ",Array.ConvertAll(args,Quote))) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Work,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        var env = s.EnvironmentVariables;
        env.Clear();
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string sys = Environment.SystemDirectory;
        env["WINDIR"] = env["SystemRoot"] = win;
        env["SystemDrive"] = Path.GetPathRoot(win).TrimEnd('\\');
        env["ComSpec"] = Path.Combine(sys,"cmd.exe");
        env["PATHEXT"] = ".COM;.EXE;.BAT;.CMD";
        env["PROCESSOR_ARCHITECTURE"] = "AMD64";
        env["NUMBER_OF_PROCESSORS"] = Environment.ProcessorCount.ToString();
        env["PATH"] = (exe.Contains(";") ? "" : Path.GetDirectoryName(exe) + ";") + sys + ";" + win;
        env["HOME"] = env["USERPROFILE"] = Folder("home");
        env["APPDATA"] = Folder(@"home\AppData\Roaming");
        env["LOCALAPPDATA"] = Folder(@"home\AppData\Local");
        env["CODEX_HOME"] = Folder("codex-home");
        env["TEMP"] = env["TMP"] = Folder("temp");
        env["GIT_CONFIG_NOSYSTEM"] = "1";
        env["GIT_CONFIG_GLOBAL"] = "NUL";
        env["GIT_TERMINAL_PROMPT"] = "0";
        env["POWERSHELL_TELEMETRY_OPTOUT"] = env["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        env["POWERSHELL_UPDATECHECK"] = "Off";
        env["PSModuleAnalysisCachePath"] = Path.Combine(Work,"modulecache");
        env["PYTHONDONTWRITEBYTECODE"] = env["PYTHONNOUSERSITE"] = env["PYTHONUTF8"] = "1";
        env["MPLCONFIGDIR"] = Folder("matplotlib");
        return s;
    }

    string Folder(string name) { return Directory.CreateDirectory(Path.Combine(Work,name)).FullName; }

    internal string Run(string exe,string[] args,int timeoutSeconds) {
        CancelIfNeeded();
        exe = Path.GetFullPath(exe);
        if (!verified.Contains(exe) || !exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("缺少经过校验的可执行文件。","Required executable missing from verified files."));
        using (var job = CreateJobObject(IntPtr.Zero,null))
        using (var p = new Process { StartInfo = StartInfo(exe,args) }) {
            if (job.IsInvalid || !p.Start()) throw new IOException();
            try {
                if (!AssignProcessToJobObject(job,p.Handle) && !p.HasExited) {
                    p.Kill();
                    throw new InvalidOperationException(L.T("系统限制子进程管理。","Process management restricted by Windows."));
                }
                p.StandardInput.Close();
                var output = p.StandardOutput.ReadToEndAsync();
                var err = p.StandardError.BaseStream.CopyToAsync(Stream.Null);
                var watch = Stopwatch.StartNew();
                while (!p.WaitForExit(150)) {
                    CancelIfNeeded();
                    if (watch.Elapsed.TotalSeconds >= timeoutSeconds)
                        throw new InvalidOperationException(L.T("运行超时，秒数为 ","Timed out after ") + timeoutSeconds + L.T("。"," s."));
                }
                if (p.ExitCode != 0)
                    throw new InvalidOperationException(L.T("进程退出代码 ","Process exit code ") + "0x" + p.ExitCode.ToString("X8"));
                if (!Task.WaitAll(new Task[] { output,err },3000)) throw new TimeoutException();
                return output.Result;
            } finally { TerminateJobObject(job,1); }
        }
    }
}
