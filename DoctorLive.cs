using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

internal sealed class Live {
    internal readonly string Id, Label, Help;
    Live(string id,string zh,string en,string helpZh,string helpEn) {
        Id="live."+id; Label=L.T(zh,en); Help=L.T(helpZh,helpEn);
    }
    internal static Live[] Items() {
        return new[] {
            new Live("computer","Computer Use 电脑操作","Computer Use",
                "打开测试窗口，把测试指令发给迁移后的 Codex。观察它读取、输入随机码并点击验证。",
                "Ask the migrated Codex to read and type a random code in the test window and click Verify."),
            new Live("browser","内置浏览器","In-app browser",
                "在本机启动临时测试页，让 Codex 用内置浏览器完成表单。","Start a temporary page on this PC and ask Codex to complete its form using the in-app browser."),
            new Live("model","模型与会话恢复","Model and chat history",
                "在新会话要求只回复 LTSC-OK。收到回复后退出并重启迁移版，查看会话是否仍可打开。","Ask for just LTSC-OK in a new chat. Quit and reopen the migrated app. Confirm the reply and restored chat."),
            new Live("workspace","文件编辑与差异","File edits and diff",
                "打开空白测试项目，请 Codex 创建 hello.txt 并写入中文，再改动一行。检查文件和差异预览。",
                "Use a new empty project. Ask Codex to create hello.txt with Chinese text and edit a line. Check the file and diff."),
            new Live("shell","终端与沙盒","Terminal and sandbox",
                "在空白项目中让 Codex 用终端计算 17 + 25。核对终端结果为 42，并确认当前权限模式下可执行。不要为通过测试降低安全设置。",
                "In an empty project, ask Codex to calculate 17 + 25 in the terminal. Check for 42 under your usual permissions. Keep security settings intact."),
            new Live("image","图片附件与识别","Image attachments",
                "画一张只有两个彩色图形的测试图。作为附件发送，让 Codex 说出形状和颜色并核对。请勿上传私人图片。",
                "Draw two colored shapes in a new sample image. Attach it and check the shapes and colors reported by Codex. Use synthetic data only."),
            new Live("office","文件生成与下载","Generated files",
                "请 Codex 用示例数字 17 和 25 生成含求和公式的表格和 PDF。打开两份结果，核对合计为 42。",
                "Ask Codex for a spreadsheet with a SUM formula and a PDF using 17 and 25. Open both and verify a total of 42."),
            new Live("plugins","插件与连接器","Plugins and connectors",
                "从已授权插件中选一个，在测试数据上做一次只读查询，核对工具调用和结果。不同插件请分别确认。",
                "Use a connected plugin to read known test data. Check the tool call and result. Repeat for each plugin you need."),
            new Live("notify","桌面通知","Desktop notifications",
                "在已允许通知的情况下，将测试任务切到后台，观察完成时能否收到通知。","With notifications already enabled, put a test task in the background and check for a completion notification.")
        };
    }
}

// Opt-in only. Serve one fixed form on a random loopback port. No file access,
// external resources, logs, redirects, or command processing.
internal sealed class BrowserCheck : IDisposable {
    readonly TcpListener server = new TcpListener(IPAddress.Loopback,0);
    readonly string route = "/" + Guid.NewGuid().ToString("N");
    readonly string code = Guid.NewGuid().ToString("N").Substring(0,6).ToUpperInvariant();
    internal readonly string Url;
    internal volatile bool Complete, Expired;
    volatile bool closed;
    internal BrowserCheck() {
        server.Start(4);
        Url = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port + route;
        System.Threading.Tasks.Task.Run((Action)Serve);
    }
    void Serve() {
        var until = DateTime.UtcNow.AddMinutes(5);
        try {
            while (!closed && !Complete && DateTime.UtcNow < until) {
                if (!server.Pending()) { System.Threading.Thread.Sleep(75); continue; }
                using (var socket = server.AcceptTcpClient()) {
                    socket.ReceiveTimeout = socket.SendTimeout = 1500;
                    try { Handle(socket.GetStream()); }
                    catch (IOException) {}
                    catch (SocketException) {}
                }
            }
        } catch (SocketException) {} catch (ObjectDisposedException) {} catch (InvalidOperationException) {}
        finally { Dispose(); Expired = !Complete; }
    }
    void Handle(NetworkStream stream) {
        var data = new byte[8192];
        int n = 0;
        string request = "";
        var end = DateTime.UtcNow.AddSeconds(3);
        while (n < data.Length && DateTime.UtcNow < end) {
            int read = stream.Read(data,n,data.Length-n);
            if (read == 0) return;
            n += read;
            request = Encoding.ASCII.GetString(data,0,n);
            if (request.Contains("\r\n\r\n")) break;
        }
        string key = "GET " + route;
        bool ok = request.StartsWith(key + "?answer=" + code + " HTTP/",StringComparison.Ordinal);
        bool known = ok || request.StartsWith(key+" HTTP/",StringComparison.Ordinal) ||
            request.StartsWith(key+"?answer=",StringComparison.Ordinal);
        string page = !known ? "404" :
            "<!doctype html><meta charset=utf-8><title>Codex Doctor</title><body style='font:20px system-ui;margin:12%;color:#15313c'>" +
            "<h1>Codex Doctor</h1>" + (ok ? L.T("验证完成，可关闭此页。","Verified. You may close this page.") :
            "<form method=get><label>" + L.T("输入测试码 ","Enter test code ") + "<b>" + code +
            "</b> <input name=answer autocomplete=off maxlength=6 required></label> <button>" +
            L.T("验证","Verify") + "</button></form>");
        byte[] content = Encoding.UTF8.GetBytes(page);
        byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + (known?"200 OK":"404 Not Found") +
            "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n" +
            "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'\r\nContent-Length: " + content.Length + "\r\n\r\n");
        stream.Write(head,0,head.Length);
        stream.Write(content,0,content.Length);
        if (ok) Complete = true;
    }
    public void Dispose() {
        lock (server) {
            if (!closed) { closed = true; server.Stop(); }
        }
    }
}

internal sealed class LiveWindow : DoctorForm {
    readonly DoctorContext context;
    readonly Live[] items = Live.Items();
    readonly ComboBox picker;
    readonly Label help, code, status;
    readonly TextBox prompt, input;
    readonly Button action, copy, confirm;
    readonly Timer timer = new Timer { Interval=300 };
    BrowserCheck web;
    string expected;
    Live Current { get { return items[picker.SelectedIndex]; } }

    internal LiveWindow(DoctorContext c,string id) : base(670,524) {
        context = c;
        Text = "Codex Doctor  ·  " + L.T("交互测试","Interactive checks");
        LabelAt(24,20,265,42,L.T("登录后实测","Live checks"),17,true);
        picker = new ComboBox { Bounds=new Rectangle(301,25,340,35),DropDownStyle=ComboBoxStyle.DropDownList };
        Controls.Add(picker);
        foreach (var item in items) picker.Items.Add(item.Label);
        help = LabelAt(26,78,620,65,"",10,false);
        code = LabelAt(26,153,246,44,"",16,true);
        code.ForeColor=Teal;
        input = new TextBox { Bounds=new Rectangle(275,154,180,38),Font=new Font(Font.FontFamily,14),
            MaxLength=6,AccessibleName=L.T("输入测试码","Enter test code"),CharacterCasing=CharacterCasing.Upper };
        Controls.Add(input);
        action=ButtonAt(469,152,172,39,L.T("验证","Verify"),true);
        prompt = new TextBox { ReadOnly=true, Multiline=true, AutoSize=false, Bounds=new Rectangle(29,207,612,100),
            BackColor=Color.FromArgb(239,246,245), ScrollBars=ScrollBars.Vertical, AccessibleName=L.T("测试指令","Test instruction") };
        Controls.Add(prompt);
        copy=ButtonAt(469,320,172,36,L.T("复制测试指令","Copy instruction"),false);
        LabelAt(26,324,435,62,L.T("请在目标机的 Codex 中发送指令，可能消耗模型额度。请只使用测试数据。","Send the instruction in the migrated Codex. Model usage may apply. Use only test data."),9,false);
        status=LabelAt(26,389,618,57,"",10,true);
        confirm=ButtonAt(29,456,184,40,L.T("我已确认成功","I verified it"),true);
        var issue=ButtonAt(223,456,140,40,L.T("记录异常","Mark issue"),false);
        var clear=ButtonAt(373,456,120,40,L.T("重置","Reset"),false);
        ButtonAt(503,456,138,40,L.T("返回报告","Back"),false).Click += delegate { Close(); };
        picker.SelectedIndexChanged += delegate { SelectTest(); };
        action.Click += delegate { Verify(); };
        copy.Click += delegate {
            try { Clipboard.SetText(prompt.Text); copy.Text=L.T("已复制","Copied"); }
            catch (Exception) { copy.Text=L.T("请手动复制","Copy manually"); }
        };
        confirm.Click += delegate { Record(State.Confirmed,L.T("用户已在目标机核实。","Verified by the user on the target PC.")); };
        issue.Click += delegate { Record(State.Issue,L.T("用户报告此功能未通过。","Reported as failing by the user.")); };
        clear.Click += delegate { Record(State.Manual,Current.Help); SelectTest(); };
        timer.Tick += delegate {
            if (web == null) return;
            if (web.Complete) Interaction();
            else if (web.Expired) {
                SelectTest();
                status.Text=L.T("页面已超时，请重新启动。","Page expired. Start it again.");
            }
        };
        picker.SelectedIndex = Math.Max(0,Array.FindIndex(items,x=>x.Id==id));
        ResumeLayout(true);
        // WinForms may rescale multiline TextBox height a second time at high DPI.
        FitPrompt();
        Shown += delegate { FitPrompt(); };
    }
    void FitPrompt() {
        int gap=Math.Max(6,ClientSize.Height/55);
        prompt.SetBounds(confirm.Left,action.Bottom+gap,action.Right-confirm.Left,copy.Top-action.Bottom-2*gap);
    }
    protected override void Dispose(bool disposing) {
        if (disposing) { timer.Dispose(); if (web != null) web.Dispose(); }
        base.Dispose(disposing);
    }
    void SelectTest() {
        timer.Stop();
        if (web != null) { web.Dispose(); web=null; }
        bool pc=Current.Id=="live.computer", browser=Current.Id=="live.browser";
        help.Text=Current.Help;
        code.Visible=input.Visible=pc;
        input.Text="";
        expected=Guid.NewGuid().ToString("N").Substring(0,6).ToUpperInvariant();
        code.Text=L.T("测试码   ","Test code   ") + expected;
        input.Enabled=action.Enabled=true;
        action.Visible=pc || browser;
        action.Text=pc ? L.T("验证","Verify") : L.T("启动本机测试页","Start local page");
        prompt.Visible=copy.Visible=pc || browser;
        prompt.Text=pc ? L.T(
            "请只用 Computer Use 操作“Codex Doctor · 交互测试”窗口。读取其中的六位测试码，输入空白测试框，点击“验证”，看到结果就停止。请勿操作其他窗口或按钮，不用脚本或命令。",
            "Use only Computer Use in the Codex Doctor interactive checks window. Read its six-character test code, type it into the blank test field, click Verify and stop when the result appears. Leave other windows and buttons alone. No scripts or commands.") :
            L.T("仅监听本机 127.0.0.1，有效期 5 分钟。启动后可复制测试指令。","Uses only 127.0.0.1 on this PC for five minutes. Start the page to get an instruction.");
        copy.Text=L.T("复制测试指令","Copy instruction");
        copy.Enabled=pc;
        var row=context.Results.Find(x=>x.Id==Current.Id);
        status.Text=row.StatusText + "    " + (row.Status==State.Manual ?
            L.T("请观察实际操作后再记录结果。","Observe the actual action before recording the result.") : row.Detail);
        confirm.Enabled=!pc && !browser || row.Status==State.Observed || row.Status==State.Confirmed;
    }
    void Verify() {
        if (Current.Id=="live.computer") {
            if (input.Text==expected) Interaction();
            else { status.Text=L.T("输入不匹配，请重试。","Incorrect code. Try again."); input.SelectAll(); input.Focus(); }
        } else {
            try {
                web=new BrowserCheck();
                prompt.Text=L.T("请只用内置浏览器打开 ","Use only the in-app browser to open ") + web.Url +
                    L.T(" 。读取页面上的六位测试码，输入表单并点击验证，然后停止。请勿使用脚本、命令或访问其他网址。",
                        " . Read the six-character test code, fill in the form and click Verify. Stop there. No scripts, commands or other pages.");
                timer.Start();
                action.Enabled=false; copy.Enabled=true;
                status.Text=L.T("正在等待本机浏览器提交测试码。","Waiting for the local browser to submit the code.");
            } catch (SocketException) { status.Text=L.T("无法启动本机测试页。","Cannot start the local page."); }
        }
    }
    void Interaction() {
        Record(State.Observed,L.T("已收到正确测试码。请确认是迁移后的 Codex 完成了操作。",
            "Correct code received. Confirm the migrated Codex performed the action."));
        confirm.Enabled=true;
    }
    void Record(State result,string detail) {
        timer.Stop();
        if (web!=null) { web.Dispose(); web=null; }
        input.Enabled=action.Enabled=copy.Enabled=false;
        context.Set(Current.Id,Current.Label,result,detail);
        status.Text=context.Results.Find(x=>x.Id==Current.Id).StatusText + "    " + detail;
        confirm.Enabled=false;
    }
}
