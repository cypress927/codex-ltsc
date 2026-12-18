using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal class DoctorForm : Form {
    protected static readonly Color Ink=Color.FromArgb(21,41,52), Teal=Color.FromArgb(0,109,97),
        Muted=Color.FromArgb(76,95,106), Amber=Color.FromArgb(145,80,6), Red=Color.FromArgb(168,46,42);
    protected DoctorForm(int width,int height) {
        SuspendLayout();
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft YaHei UI",10);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Color.White; ForeColor=Ink;
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        AutoScroll=true;
        ClientSize=new Size(width,height);
    }
    protected Label LabelAt(int x,int y,int w,int h,string text,float size,bool bold) {
        var label=new Label { Bounds=new Rectangle(x,y,w,h), Text=text, UseMnemonic=false, AutoEllipsis=true,
            ForeColor=bold ? Ink : Muted, Font=new Font(Font.FontFamily,size,bold ? FontStyle.Bold : FontStyle.Regular) };
        Controls.Add(label);
        return label;
    }
    protected Button ButtonAt(int x,int y,int w,int h,string text,bool primary) {
        var b=new Button { Bounds=new Rectangle(x,y,w,h), Text=text, Cursor=Cursors.Hand,
            BackColor=primary ? Teal : Color.White, ForeColor=primary ? Color.White : Teal,
            FlatStyle=FlatStyle.Flat, Font=new Font(Font.FontFamily,9.5f,FontStyle.Bold) };
        b.FlatAppearance.BorderColor=primary ? Teal : Color.FromArgb(185,210,208);
        b.FlatAppearance.MouseOverBackColor=primary ? Color.FromArgb(0,88,81) : Color.FromArgb(232,246,244);
        Controls.Add(b);
        return b;
    }
}

internal sealed class DoctorWindow : DoctorForm {
    readonly Label intro, status, detail;
    readonly TextBox folder;
    readonly Button browse, scan, full, language, live, save;
    readonly ListView list;
    readonly ProgressBar bar;
    DoctorContext context;
    bool busy;
    internal DoctorWindow(string root) : base(832,605) {
        Text="Codex Doctor";
        LabelAt(24,16,430,42,"Codex Doctor",19,true);
        language=ButtonAt(681,20,123,34,"",false);
        intro=LabelAt(26,66,782,30,"",9.5f,false);
        folder=new TextBox { Bounds=new Rectangle(29,102,640,32), ReadOnly=true, BackColor=Color.White, Text=Path.GetFullPath(root) };
        Controls.Add(folder);
        browse=ButtonAt(681,98,123,35,"",false);
        status=LabelAt(26,150,780,30,"",10,true);
        bar=new ProgressBar { Bounds=new Rectangle(29,185,774,6), Style=ProgressBarStyle.Continuous };
        Controls.Add(bar);
        list=new ListView { Bounds=new Rectangle(29,204,774,247), View=View.Details, BorderStyle=BorderStyle.FixedSingle,
            MultiSelect=false, FullRowSelect=true, HideSelection=false, HeaderStyle=ColumnHeaderStyle.Nonclickable,
            Font=new Font(Font.FontFamily,9.25f), ShowItemToolTips=true, ForeColor=Ink };
        list.Columns.Add("",195); list.Columns.Add("",108); list.Columns.Add("",435);
        list.HandleCreated += delegate { ResizeColumns(); };
        list.SelectedIndexChanged += delegate {
            if (list.SelectedItems.Count>0) {
                var row=(Result)list.SelectedItems[0].Tag;
                detail.Text=row.Id + "    " + row.Detail;
            }
        };
        list.DoubleClick += delegate {
            if (list.SelectedItems.Count>0) {
                var id=((Result)list.SelectedItems[0].Tag).Id;
                if (id.StartsWith("live.")) OpenLive(id);
            }
        };
        Controls.Add(list);
        detail=LabelAt(26,465,778,58,"",9.5f,false);
        save=ButtonAt(29,539,135,42,"",false);
        live=ButtonAt(177,539,244,42,"",false);
        full=ButtonAt(480,539,150,42,"",false);
        scan=ButtonAt(643,539,161,42,"",true);
        AcceptButton=scan;
        browse.Click += delegate {
            using (var picker=new FolderBrowserDialog { SelectedPath=folder.Text, Description=folder.AccessibleName }) {
                if (picker.ShowDialog(this)!=DialogResult.OK) return;
                folder.Text=picker.SelectedPath;
                ResetView();
            }
        };
        language.Click += delegate { L.Chinese=!L.Chinese; ResetView(); };
        scan.Click += delegate { if (busy) Stop(); else StartScan(false); };
        full.Click += delegate { if (!busy) StartScan(true); };
        live.Click += delegate { OpenLive("live.computer"); };
        save.Click += delegate { Save(); };
        FormClosing += delegate(object sender,FormClosingEventArgs e) {
            if (busy && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; Stop(); }
        };
        Resize += delegate { if (list.IsHandleCreated) ResizeColumns(); };
        Shown += delegate { ResizeColumns(); };
        ResetView();
        ResumeLayout(true);
        ResizeColumns();
    }
    void ResizeColumns() {
        int width=list.ClientSize.Width;
        list.Columns[0].Width=width*27/100;
        list.Columns[1].Width=width*15/100;
        list.Columns[2].Width=width*54/100;
    }
    void ResetView() {
        context=null;
        Text=L.T("Codex Doctor  ·  迁移诊断（非官方）","Codex Doctor  ·  Migration checks (unofficial)");
        intro.Text=L.T("请选择可信的迁移目录。两种检测都会打开或复用 Codex 窗口，应用可能联网。无需在这里输入账号。",
            "Choose a trusted folder. Both checks open or reuse Codex, which may connect online. No credentials needed here.");
        language.Text=L.T("English","简体中文");
        browse.Text=L.T("更改目录","Browse…");
        folder.AccessibleName=L.T("选择含 Start Codex.exe 的迁移目录","Choose the folder containing Start Codex.exe");
        list.Columns[0].Text=L.T("功能","Feature"); list.Columns[1].Text=L.T("结果","Status");
        list.Columns[2].Text=L.T("检查内容","Details");
        save.Text=L.T("保存报告","Save report");
        live.Text=L.T("交互实测  ·  Computer Use 等","Live checks  ·  Computer Use");
        scan.Text=L.T("核心检测","Core check");
        full.Text=L.T("全面检测","Full check");
        bar.Value=0;
        list.Items.Clear();
        status.ForeColor=Ink;
        status.Text=L.T("首次迁移建议先做核心检测","Start with a core check on the destination PC");
        detail.Text=L.T("核心检测观察窗口能否连续响应 12 秒，再请你确认登录页或工作区。全面检测包含核心检测，并增加附加工具和登录后的交互实测。",
            "Core checks window responsiveness for 12 seconds, then asks you to confirm the screen. Full adds bundled tools and interactive checks after sign-in.");
        save.Enabled=live.Enabled=false;
        Preview(L.T("核心","Core"),L.T("启动文件与命令行","Startup files and CLI"),L.T("校验必需文件，运行本副本的 Codex CLI。","Check required files and run the local CLI."));
        Preview(L.T("核心","Core"),L.T("窗口与后端","Window and backend"),L.T("观察启动、进程身份和窗口响应。","Observe startup, process identity and responsiveness."));
        Preview(L.T("核心","Core"),L.T("登录页或工作区","Sign-in or workspace"),L.T("请亲自确认界面显示正常。","Confirm that the expected screen is visible."));
        Preview(L.T("全面","Full"),L.T("终端与开发工具","Development tools"),"ConPTY, Git, PowerShell, ripgrep, Python, Node.js");
        Preview(L.T("全面","Full"),L.T("插件与数据存储","Plugins and storage"),"WebAssembly, SQLite, LevelDB");
        Preview(L.T("全面","Full"),L.T("文档与图像","Documents and images"),"XLSX, DOCX, PPTX, PDF, PNG, SVG");
        Preview(L.T("全面","Full"),"Computer Use",L.T("用专用测试窗口验证读码、输入和点击。","Read, type and click in a dedicated test window."));
        Preview(L.T("全面","Full"),L.T("浏览器与更多功能","Browser and more"),L.T("本机表单、模型、附件、会话恢复和通知。","Local form, model, attachments, chat history and notifications."));
    }
    void Preview(string mode,string label,string hint) {
        list.Items.Add(new ListViewItem(new[] {label,mode,hint}) {
            Tag=new Result { Id=mode, Detail=hint },ForeColor=Muted,ToolTipText=hint });
    }
    void OpenLive(string id) {
        if (busy || context==null || !context.Ready) return;
        using (var form=new LiveWindow(context,id)) form.ShowDialog(this);
        ShowResults();
    }
    void Stop() {
        if (context!=null) context.Stopping=true;
        scan.Enabled=false;
        status.Text=L.T("正在停止并清理临时文件…","Stopping and cleaning up…");
    }
    async void StartScan(bool all) {
        if (!File.Exists(Path.Combine(folder.Text,"Start Codex.exe"))) {
            MessageBox.Show(this,folder.AccessibleName,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            browse.PerformClick();
            return;
        }
        busy=true;
        language.Enabled=browse.Enabled=save.Enabled=live.Enabled=full.Enabled=false;
        list.Items.Clear();
        scan.Text=L.T("取消检测","Cancel scan");
        status.ForeColor=Ink;
        bar.Style=ProgressBarStyle.Marquee;
        detail.Text=L.T("请保持 Codex 窗口打开。检测结束后请确认是否能看到登录页或工作区。全面检测可能需要几分钟。",
            "Keep Codex open. Confirm the sign-in page or workspace when prompted. Full checks may take a few minutes.");
        context=new DoctorContext(folder.Text,s=>Invoke((Action)delegate {
            if (!context.Stopping) status.Text=(all ? full.Text : L.T("核心检测","Core check"))+"    ·    "+s;
        }),all,false);
        await Task.Run((Action)context.Scan);
        busy=false;
        language.Enabled=browse.Enabled=scan.Enabled=save.Enabled=full.Enabled=true;
        live.Enabled=all && context.Ready;
        bar.Style=ProgressBarStyle.Continuous;
        bar.Value=context.Ready ? 100 : 0;
        scan.Text=L.T("核心检测","Core check");
        if (!context.Stopping && context.Results.Any(x=>x.Id=="startup.screen")) {
            Activate();
            context.ConfirmScreen(MessageBox.Show(this,L.T(
                "你是否看到了迁移版 Codex 的登录页或正常工作区？\r\n\r\n白屏、报错或已经退出，请选“否”。不确定可以点“取消”，保留待确认状态。无需输入密码。",
                "Is the migrated Codex sign-in page or workspace visible?\r\n\r\nChoose No for a blank screen, an error or an exit. Cancel leaves it unverified. No password is needed."),Text,
                MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3));
        }
        ShowResults();
    }
    void ShowResults() {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var row in context.Results) {
            Color color=row.Status==State.Pass || row.Status==State.Confirmed ? Teal :
                row.Status==State.Fail || row.Status==State.Issue ? Red :
                row.Status==State.Skip || row.Status==State.Manual ? Amber : Muted;
            var item=new ListViewItem(new[] { row.Label,row.StatusText,row.Detail }) {
                ToolTipText=row.Detail,Tag=row,UseItemStyleForSubItems=false };
            item.SubItems[1].ForeColor=color;
            item.SubItems[2].ForeColor=Muted;
            list.Items.Add(item);
        }
        list.EndUpdate();
        ResizeColumns();
        status.ForeColor=context.Failed ? Red : context.Ready ? Teal : Amber;
        status.Text=context.Summary();
        var error=context.Results.FirstOrDefault(x=>x.Status==State.Fail || x.Status==State.Issue);
        detail.Text=error!=null ? error.Label+"    "+error.Detail :
            !context.Ready ? L.T("自检未完成，请重试。","Scan incomplete. Try again.") :
            context.Full ? L.T("“仅检测到”只说明组件存在。请打开“交互实测”逐项确认登录后功能。点击任意行查看详情。",
                "Detected means present only. Open Live checks to test signed-in features. Select any row for details.") :
            L.T("需要验证 Computer Use、浏览器和插件时，请选择“全面检测”。",
                "Choose Full check to test Computer Use, browser features and plugins.");
    }
    void Save() {
        using (var dialog=new SaveFileDialog { Filter="Text (*.txt)|*.txt", FileName="CodexDoctor-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt" }) {
            if (dialog.ShowDialog(this)!=DialogResult.OK) return;
            try {
                File.WriteAllText(dialog.FileName,context.Report(),new UTF8Encoding(true));
                detail.Text=L.T("报告已保存，分享前请检查内容。","Report saved. Review it before sharing.");
            } catch (Exception) { MessageBox.Show(this,L.T("保存失败，请选择其他位置。","Could not save. Choose another location."),Text); }
        }
    }
}
