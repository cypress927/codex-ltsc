using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal class Window : Form {
    protected static readonly Color Ink = Color.FromArgb(21,41,52), Muted = Color.FromArgb(76,95,106),
        Teal = Color.FromArgb(0,109,97), Amber = Color.FromArgb(145,80,6);
    protected Label heading, intro, status, percent;
    protected Button cancel, lang;
    protected ProgressBar bar;
    protected volatile bool stopping;
    protected bool busy;
    readonly Stopwatch watch = Stopwatch.StartNew();
    protected Window(int height) {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI",10);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.White;
        ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(595,height);
        heading = Caption(26,20,439,43,19,true);
        intro = Caption(29,68,542,46,10,false);
        lang = Btn(462,25,103,34,false);
        lang.Click += delegate { L.Chinese = !L.Chinese; Translate(); };
        lang.Text = L.T("English","简体中文");
        status = Caption(29,height-119,478,27,9,false);
        percent = Caption(506,height-119,59,27,9,true);
        percent.TextAlign = ContentAlignment.TopRight;
        bar = new ProgressBar { Bounds = new Rectangle(31,height-87,533,8), Maximum = 1000 };
        Controls.Add(bar);
        cancel = Btn(407,height-62,158,40,false);
        cancel.Click += delegate { stopping = true; cancel.Enabled = false; };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (busy && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; stopping = true; }
        };
    }
    protected Label Caption(int x,int y,int w,int h,float size,bool bold) {
        var c = new Label { Bounds = new Rectangle(x,y,w,h), AutoEllipsis = true, UseMnemonic = false,
            Font = new Font(Font.FontFamily,size,bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = bold ? Ink : Muted };
        Controls.Add(c);
        return c;
    }
    protected Button Btn(int x,int y,int w,int h,bool primary) {
        var b = new Button { Bounds = new Rectangle(x,y,w,h), FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand, ForeColor = primary ? Color.White : Teal,
            BackColor = primary ? Teal : Color.White, Font = new Font(Font.FontFamily,9.5f,FontStyle.Bold) };
        b.FlatAppearance.BorderColor = primary ? Teal : Color.FromArgb(185,210,208);
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0,88,81) : Color.FromArgb(232,246,244);
        Controls.Add(b);
        return b;
    }
    protected virtual void Translate() {
        lang.Text = L.T("English","简体中文");
        cancel.Text = L.T("取消","Cancel");
    }
    protected void Running(bool value) {
        busy = value;
        stopping = false;
        cancel.Visible = value;
        lang.Enabled = !value;
        cancel.Enabled = true;
        if (value) { bar.Value = 0; percent.Text = "0%"; }
    }
    protected void Report(int value,string message) {
        if (stopping) throw new OperationCanceledException();
        if (watch.ElapsedMilliseconds < 75 && value > 0 && value < 999) return;
        watch.Restart();
        Invoke((Action)delegate {
            bar.Value = value;
            percent.Text = (value / 10).ToString() + "%";
            status.Text = message;
        });
    }
}

#if EXPORTER
internal sealed class ExportWindow : Window {
    SourceInfo source;
    Label app, tools, notice, saveLabel, footer;
    TextBox folder;
    Button choose, scan, create;
    RadioButton installer, portable;
    string saved;
    bool failed;

    RadioButton Mode(int x) {
        var option = new RadioButton { Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat,
            Bounds = new Rectangle(x,229,262,42), TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand, Font = new Font(Font.FontFamily,10,FontStyle.Bold),
            BackColor = Color.White, ForeColor = Muted };
        option.FlatAppearance.BorderColor = Color.FromArgb(185,210,208);
        option.FlatAppearance.CheckedBackColor = Color.FromArgb(218,242,236);
        option.FlatAppearance.MouseOverBackColor = Color.FromArgb(230,245,242);
        option.CheckedChanged += delegate {
            option.FlatAppearance.BorderColor = option.Checked ? Teal : Color.FromArgb(185,210,208);
            option.ForeColor = option.Checked ? Teal : Muted;
            if (option.Checked) ResetResult();
        };
        Controls.Add(option);
        return option;
    }
    void ResetResult() {
        saved = null; bar.Value = 0; percent.Text = "";
        Translate();
    }
    internal ExportWindow() : base(520) {
        var pane = new Panel { Bounds = new Rectangle(30,104,535,108), BackColor = Color.FromArgb(239,246,245) };
        Controls.Add(pane);
        app = Caption(15,13,505,26,11,true);
        tools = Caption(15,47,505,25,9.5f,false);
        notice = Caption(15,77,505,26,9,false);
        pane.Controls.AddRange(new Control[] { app,tools,notice });
        installer = Mode(31);
        portable = Mode(302);
        saveLabel = Caption(29,292,537,25,10,true);
        folder = new TextBox { Bounds = new Rectangle(31,324,427,32),
            Text = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
        Controls.Add(folder);
        choose = Btn(468,320,97,34,false);
        footer = Caption(29,360,540,39,9,false);
        scan = Btn(31,458,124,40,false);
        create = Btn(348,458,217,40,true);
        choose.Click += delegate {
            using (var picker = new FolderBrowserDialog {
                Description = saveLabel.Text,
                SelectedPath = folder.Text }) {
                if (picker.ShowDialog(this) == DialogResult.OK) folder.Text = picker.SelectedPath;
            }
        };
        folder.TextChanged += delegate {
            if (saved != null) ResetResult();
        };
        scan.Click += delegate { Detect(); };
        create.Click += delegate { RunExport(); };
        Shown += delegate { Detect(); };
        installer.Checked = true;
        Running(false);
        Translate();
        ResumeLayout(true);
    }
    protected override void Translate() {
        base.Translate();
        Text = L.T("Codex 迁移工具  ·  非官方","Codex LTSC Migration  ·  Unofficial");
        heading.Text = L.T("迁移 Codex","Transfer Codex");
        bool folderMode = portable.Checked;
        installer.Text = L.T("安装包  ·  EXE","Installer  ·  EXE");
        portable.Text = L.T("便携文件夹  ·  免安装","Portable folder");
        intro.Text = folderMode
            ? L.T("复制整个文件夹到旧电脑，双击 Start Codex.exe 即可运行。",
                  "Copy the entire folder to the older PC and run Start Codex.exe.")
            : L.T("将安装包复制到旧电脑，打开后可选择安装目录。",
                  "Copy the installer to the older PC and choose where to install Codex.");
        app.Text = source != null ? "Codex   " + source.AppVersion + "    /    x64" :
            (failed ? L.T("未检测到可用的 Codex","No supported Codex installation") : L.T("正在检查本机安装…","Checking installed packages…"));
        tools.Text = source == null ? L.T("请使用安装了 Codex 的 Windows 账户。","Use the Windows account that installed Codex.") :
            source.RuntimeVersion == null ? L.T("没有配套工具包，将仅迁移桌面端与 CLI。","No optional runtime found. Only the app and CLI will transfer.") :
            L.T("随包工具组件   ","Bundled tools   ") + source.RuntimeVersion;
        bool warning = source != null && source.MinimumBuild > 17763;
        notice.ForeColor = warning ? Amber : Teal;
        notice.Text = warning ? String.Format(L.T("源包要求 {0}，高于 LTSC 2019 的 17763。运行效果需实测。",
            "MSIX minimum {0} exceeds LTSC 2019 (17763). Test on the target."),source.MinimumBuild) :
            L.T("目标系统   Windows 10 LTSC 2019 x64","Target   Windows 10 LTSC 2019 x64");
        saveLabel.Text = folderMode ? L.T("在此位置新建便携文件夹","Create a portable folder in") :
                                      L.T("安装包保存位置","Save the installer in");
        choose.Text = L.T("浏览…","Browse…");
        footer.ForeColor = saved == null ? Muted : Teal;
        footer.Text = saved != null ? Export.DoctorHint() : folderMode
            ? L.T("不导入原账号。首次启动会创建 Data，登录后请勿分享此文件夹。",
                  "Starts with a new Data folder. Keep it private after signing in.")
            : L.T("只导出程序和组件，不含账号、聊天记录、项目或个人设置。",
                  "Accounts, chats, projects and personal settings stay on this PC.");
        scan.Text = L.T("重新检测","Rescan");
        create.Text = saved == null
            ? (folderMode ? L.T("生成便携版","Create portable folder") : L.T("生成安装包","Create installer"))
            : (folderMode ? L.T("打开便携文件夹","Open portable folder") : L.T("打开所在文件夹","Show in folder"));
        create.Enabled = source != null;
        status.ForeColor = saved != null ? Teal : Muted;
        status.Text = saved != null ? L.T("已生成  ","Saved  ") + Path.GetFileName(saved) :
            (source == null ? "" : L.T("生成与校验需要几分钟。","Allow a few minutes for export and verification."));
    }
    void LockUI(bool value) {
        Running(value);
        create.Visible = !value;
        scan.Enabled = choose.Enabled = folder.Enabled = installer.Enabled = portable.Enabled = !value;
        cancel.Visible = value && source != null;
        Translate();
    }
    async void Detect() {
        if (busy) return;
        saved = null; source = null; failed = false;
        LockUI(true);
        try { source = await Task.Run(() => Discovery.Find()); }
        catch (Exception ex) { failed = true; MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        finally { LockUI(false); percent.Text = ""; }
    }
    async void RunExport() {
        if (busy || source == null) return;
        bool folderMode = portable.Checked;
        if (saved != null && (folderMode ? Directory.Exists(saved) : File.Exists(saved))) {
            try { Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                                (folderMode ? "\"" : "/select,\"") + saved + "\""); }
            catch (Exception) { MessageBox.Show(this,saved,Text); }
            return;
        }
        saved = null;
        string dir = folder.Text.Trim().Trim('"');
        LockUI(true);
        try {
            saved = await Task.Run(() => Export.Make(source,dir,Report,folderMode));
        } catch (OperationCanceledException) {}
        catch (Exception ex) { MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error); }
        finally {
            LockUI(false);
            bar.Value = saved == null ? 0 : 1000;
            percent.Text = saved == null ? "" : "100%";
        }
    }
}
#endif
