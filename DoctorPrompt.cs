using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class DoctorPrompt
{
    internal static void Offer(IWin32Window owner, string root, bool portable, bool fromDoctor = false)
    {
        try {
            string doctor = Path.Combine(root, "CodexDoctor.exe");
            if (!fromDoctor && (!Environment.UserInteractive || !File.Exists(doctor))) return;
            if (portable) {
                // Only the first desktop launch can create this empty marker, even if
                // two shortcuts are opened together. It stores no answer or user data.
                string marker = Path.Combine(root, "Data", ".doctor-offered");
                if (File.Exists(marker)) return;
                using (File.Open(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {}
            }
            // A startup check counts as the first portable launch. Doctor is already open.
            if (fromDoctor) return;
            var answer = MessageBox.Show(owner,
                L.T("是否同时打开 CodexDoctor.exe？无论你如何选择，Codex 都会启动。\r\n\r\n" +
                    "检查需手动开始。选择核心检测可验证桌面端启动。登录 Codex 后，全面检测还包括电脑操作（Computer Use）实测。",
                    "Open CodexDoctor.exe too? Codex will start either way.\r\n\r\n" +
                    "Choose Core to check desktop startup. After you sign in to Codex, " +
                    "Full also includes live Computer Use checks. You choose when to start."),
                L.T("Codex 迁移检查", "Codex migration checks"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            // Language only. The doctor opens idle and runs separately from Codex.
            using (Process.Start(new ProcessStartInfo(doctor, L.Chinese ? "--zh" : "--en") {
                UseShellExecute = false, WorkingDirectory = root
            })) {}
        } catch (Exception) {
            // An unavailable diagnostic tool or marker must never block Codex startup.
        }
    }
}
