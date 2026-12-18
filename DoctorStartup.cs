using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal sealed partial class DoctorContext {
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr window);
    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll")]
    static extern int GetPackageFullName(SafeProcessHandle process,ref uint length,IntPtr name);

    // Query the process identity without retrieving or reporting its package name.
    static bool? Unpackaged(Process process) {
        try {
            using (var handle = OpenProcess(0x1000,false,process.Id)) { // PROCESS_QUERY_LIMITED_INFORMATION
                if (handle.IsInvalid) return null;
                uint length = 0;
                int code = GetPackageFullName(handle,ref length,IntPtr.Zero);
                if (code == 15700) return true; // APPMODEL_ERROR_NO_PACKAGE
                if (code == 122 || code == 0) return false;
            }
        } catch (EntryPointNotFoundException) { }
        return null;
    }

    static bool Visible(Process p) {
        IntPtr window = p.MainWindowHandle;
        return window != IntPtr.Zero && IsWindowVisible(window);
    }

    // Same-name Store processes, other exported copies and other sessions do not count.
    // Take ownership of the selected Process wrapper only. Never stop a desktop or backend.
    static Process FindCopy(string exe,int session,bool desktop,HashSet<int> existing = null) {
        Process selected = null;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))) {
            try {
                if (selected != null || p.SessionId != session || p.HasExited) continue;
                var module = p.MainModule;
                if (module == null || !String.Equals(module.FileName,exe,StringComparison.OrdinalIgnoreCase)) continue;
                if (existing != null) existing.Add(p.Id);
                if (!desktop || Visible(p)) selected = p;
            } catch (InvalidOperationException) { } // A short-lived helper can exit during enumeration.
              catch (Win32Exception) { }           // Another user's process may be inaccessible.
            finally { if (p != selected) p.Dispose(); }
        }
        return selected;
    }

    Process OpenCopy() {
        var start = new ProcessStartInfo(Require("Start Codex.exe")) {
            WorkingDirectory = Root, UseShellExecute = false
        };
        // New launchers consume this one-shot marker to avoid offering Doctor recursively.
        // Older launchers still receive their normal, empty argument list.
        start.EnvironmentVariables["CODEX_DOCTOR_START"] = "1";
        CancelIfNeeded();
        return Process.Start(start);
    }

    internal void Startup() {
        bool? desktopWin32 = null, backendWin32 = null;
        bool backendSeen = false;
        bool passed = Check("startup.window",L.T("桌面窗口稳定性","Desktop window stability"),delegate {
            string name = File.ReadAllText(Require("desktop.txt")).Trim();
            if (name != "ChatGPT.exe" && name != "Codex.exe") throw new InvalidDataException();
            string gui = Require(Path.Combine("app",name));
            string backend = Require(@"app\resources\codex.exe");
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            var existing = new HashSet<int>();
            Process desktop = FindCopy(gui,session,true,existing);
            Process launcher = null;
            try {
                var wait = Stopwatch.StartNew();
                if (desktop == null) launcher = OpenCopy();
                while (desktop == null) {
                    CancelIfNeeded();
                    if (launcher == null || (launcher.HasExited && launcher.ExitCode != 0))
                        throw new InvalidOperationException(L.T("启动器未能打开 Codex。","The launcher could not start Codex."));
                    if (wait.Elapsed.TotalSeconds >= 60)
                        throw new InvalidOperationException(L.T("60 秒内未看到本副本的窗口。请检查其他实例或启动错误。",
                            "No window from this copy appeared within 60 seconds. Check for other instances or startup errors."));
                    progress(L.T("正在等待此副本的桌面窗口…","Waiting for this copy's desktop window…"));
                    Thread.Sleep(400);
                    desktop = FindCopy(gui,session,true);
                }

                // Keep observing this exact process. A crash followed by a replacement PID
                // must not pass. Never inspect a window title, pixels, or account data.
                bool reused = existing.Contains(desktop.Id);
                desktopWin32 = Unpackaged(desktop);
                var stable = new Stopwatch();
                wait.Restart();
                while (wait.Elapsed.TotalSeconds < 35) {
                    CancelIfNeeded();
                    desktop.Refresh();
                    if (desktop.HasExited)
                        throw new InvalidOperationException(L.T("观察期间桌面进程已退出。","The desktop process exited during observation."));
                    if (!backendSeen) {
                        using (var server = FindCopy(backend,session,false)) {
                            if (server != null) {
                                backendSeen = true;
                                backendWin32 = Unpackaged(server);
                            }
                        }
                    }
                    if (Visible(desktop) && desktop.Responding && !desktop.HasExited) {
                        if (!stable.IsRunning) stable.Start();
                        if (stable.Elapsed.TotalSeconds >= 12) {
                            CancelIfNeeded();
                            return reused
                                ? L.T("本副本已在运行，原进程的窗口连续 12 秒有响应。",
                                      "Already running. The same process had a responsive window for 12 seconds.")
                                : L.T("已启动本副本，同一进程的窗口连续 12 秒有响应。",
                                      "Launched this copy. The same process had a responsive window for 12 seconds.");
                        }
                    } else stable.Reset();
                    progress(L.T("正在观察桌面窗口响应  ","Checking desktop responsiveness  ") +
                             (int)stable.Elapsed.TotalSeconds + " / 12 s");
                    Thread.Sleep(400);
                }
                throw new InvalidOperationException(L.T("窗口未能连续 12 秒保持可见且有响应。",
                    "The window did not stay visible and responsive for 12 seconds."));
            } finally {
                if (desktop != null) desktop.Dispose();
                if (launcher != null) launcher.Dispose();
            }
        });

        string identity = L.T("桌面进程身份","Desktop process identity");
        if (!desktopWin32.HasValue)
            Skip("startup.desktop",identity,L.T("无法确认桌面进程的软件包身份。","Could not determine the desktop package identity."));
        else if (!desktopWin32.Value)
            Set("startup.desktop",identity,State.Fail,L.T("桌面进程带有软件包身份。","The desktop process has a Windows package identity."));
        else
            Set("startup.desktop",identity,State.Pass,L.T("Windows 确认桌面进程没有软件包身份。","Windows reports no package identity for the desktop process."));

        string service = L.T("本副本的后端进程","Backend from this copy");
        if (!backendSeen)
            Skip("startup.backend",service,passed
                ? L.T("观察期间未检测到后端。它可能在登录后启动。","No backend observed. It may start after sign-in.")
                : L.T("桌面启动检查未完成。","Desktop startup did not complete."));
        else if (backendWin32 == false)
            Set("startup.backend",service,State.Fail,L.T("后端进程带有软件包身份。","The backend has a Windows package identity."));
        else
            Found("startup.backend",service,backendWin32 == true
                ? L.T("已检测到本副本的后端进程，没有软件包身份。","Observed this copy's backend with no Windows package identity.")
                : L.T("已检测到本副本的后端进程，无法确认软件包身份。","Observed this copy's backend. Package identity was unavailable."));
    }
}
