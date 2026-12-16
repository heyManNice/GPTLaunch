using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GPTLaunch;

internal sealed class Tap : Control
{
    public bool Hot { get; private set; }
    public bool Pressed => Hot && Capture && MouseButtons == MouseButtons.Left;
    public Action<Graphics>? Draw;
    public Tap(string name, bool tab = true)
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.StandardClick | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        AccessibleName = name;
        AccessibleRole = AccessibleRole.PushButton;
        BackColor = Color.Transparent;
        TabStop = tab;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e) { Draw?.Invoke(e.Graphics); }
    protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (TabStop) Focus(); base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
        base.OnKeyDown(e);
    }
    public void InvokeClick() { if (Enabled) OnClick(EventArgs.Empty); }
    public bool Highlight => Focused && ShowFocusCues && TabStop;
}

internal sealed partial class LauncherForm : Form
{
    const int W = 476, H = 450;
    readonly IClient client;
    readonly Preferences prefs;
    readonly string prefsFile;
    readonly EventWaitHandle? wake;
    readonly CancellationTokenSource lifetime = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 450 };
    readonly TextBox input = new()
    {
        AccessibleName = "HTTP 代理地址和端口", TabIndex = 0, BorderStyle = BorderStyle.None,
        MaxLength = 300, BackColor = Color.White, ForeColor = Color.FromArgb(27, 39, 63),
        ShortcutsEnabled = true, AutoSize = true
    };
    readonly Tap test = new("测试连接") { TabIndex = 1 };
    readonly Tap quick = new("下次直接启动") { TabIndex = 2, AccessibleRole = AccessibleRole.CheckButton };
    readonly Tap launch = new("启动 ChatGPT") { TabIndex = 3 };
    readonly Tap restart = new("使用代理重新启动") { TabIndex = 4, Visible = false };
    readonly Func<string,bool> confirmRestart;
    readonly Tap minimize = new("最小化", false), dismiss = new("关闭", false);
    readonly RectangleF field = new(32, 207, 412, 50);
    readonly ToolTip tips = new() { InitialDelay = 550 };
    Font? textFont;
    readonly Bitmap? mark;
    float scale;
    bool launching, restarting, testing, closing, fast, dragging;
    ClientInstance? instance;
    bool running => instance != null;
    ProxyMatch match;
    bool OfferRestart => match is ProxyMatch.Missing or ProxyMatch.Different;
    internal bool QuickLaunch => fast;
    string hint = "";
    string connections = "";
    bool inspecting;
    int nextInspection;
    int tone;
    Point dragFrom;

    internal LauncherForm(IClient client, Preferences prefs, string prefsFile, EventWaitHandle? wake, bool fast,
        Func<string,bool>? confirm = null)
    {
        this.client = client;
        this.prefs = prefs;
        this.prefsFile = prefsFile;
        this.wake = wake;
        this.fast = fast;
        confirmRestart = confirm ?? (prompt => MessageBox.Show(this,prompt,"使用代理重新启动 ChatGPT",
            MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) == DialogResult.Yes);
        Text = "GPTLaunch";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = Color.White;
        Icon = Icon.ExtractAssociatedIcon(typeof(LauncherForm).Assembly.Location);
        mark = Icon?.ToBitmap();
        input.Text = prefs.Address;
        Controls.AddRange(new Control[] { input, test, quick, launch, restart, minimize, dismiss });
        tips.SetToolTip(restart,"确认后检查代理，正常退出 ChatGPT 并重新启动");
        tips.SetToolTip(test, "请代理建立到 chatgpt.com:443 的连接，不发送登录信息");
        tips.SetToolTip(quick, "按住 Shift 打开 GPTLaunch 可重新设置代理");
        tips.SetToolTip(minimize, "最小化");
        tips.SetToolTip(dismiss, "关闭");
        input.TextChanged += (_, _) => { ShowHint(""); connections = ""; nextInspection = 2; RefreshMatch(); };
        input.GotFocus += (_, _) => Invalidate();
        input.LostFocus += (_, _) => Invalidate();
        test.Click += async (_, _) => await CheckAsync();
        quick.Click += (_, _) =>
        {
            if (Busy) return;
            prefs.Quick = !prefs.Quick;
            quick.AccessibleDescription = prefs.Quick ? "已开启" : "已关闭";
            quick.Invalidate();
            Save();
        };
        launch.Click += async (_, _) => await OpenAsync();
        restart.Click += async (_, _) => await RestartAsync();
        minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        dismiss.Click += (_, _) => Close();
        ResizeContent(DeviceDpi / 96f);
        DpiChanged += (_, e) => { e.Cancel = true; ResizeContent(e.DeviceDpiNew / 96f); };
        timer.Tick += async (_, _) =>
        {
            if (wake?.WaitOne(0) == true) Restore();
            if (Busy || closing) return;
            UpdateRunning();
            if (!fast && !inspecting && instance != null && WindowState != FormWindowState.Minimized &&
                client is ChatClient && nextInspection-- <= 0 && ProxyAddress.Parse(input.Text) is { } address)
                await InspectAsync(instance,address);
        };
        UpdateRunning();
        if (fast) { Opacity = 0; ShowInTaskbar = false; }
        Shown += async (_, _) =>
        {
            timer.Start();
            ActiveControl = launch;
            if (this.fast) await OpenAsync();
        };
    }
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
    }
    protected override bool ShowWithoutActivation => wake == null || fast;
    internal void ResizeContent(float s)
    {
        scale = s;
        int U(float n) => (int)Math.Round(n * scale);
        SuspendLayout();
        ClientSize = new Size(U(W), U(H));
        // WinForms can ignore an assignment of an equal Font and retain the
        // original instance. Never dispose the Font that the text box still uses.
        if (textFont == null || Math.Abs(textFont.Size - 17 * scale) > .001f)
        {
            var old = textFont;
            textFont = new Font("Segoe UI",17 * scale,FontStyle.Regular,GraphicsUnit.Pixel);
            input.Font = textFont;
            old?.Dispose();
        }
        input.SetBounds(U(80), U(232) - input.PreferredHeight/2, U(344), input.PreferredHeight);
        Place(minimize, 390, 6, 36, 36, g => Caption(g, minimize, false));
        Place(dismiss, 429, 6, 36, 36, g => Caption(g, dismiss, true));
        Place(test, 346, 166, 104, 36, DrawTest);
        Place(quick, 30, 296, 416, 60, DrawSwitch);
        LayoutActions();
        ResumeLayout(false);
        Invalidate(true);
    }
    void Place(Tap button, int x, int y, int w, int h, Action<Graphics> draw)
    {
        int U(float n) => (int)Math.Round(n * scale);
        button.SetBounds(U(x), U(y), U(w), U(h));
        button.Draw = g =>
        {
            Prepare(g, scale);
            draw(g);
            if (button.Highlight) Stroke(g, "#799DF4", 1, 2, 2, w-4, h-4, 6);
        };
    }
    void LayoutActions()
    {
        Place(launch, 28, 362, OfferRestart ? 164 : 420, 64, DrawLaunch);
        Place(restart, 196, 362, 252, 64, DrawRestart);
        restart.Visible = OfferRestart;
    }
    void Restore()
    {
        fast = false;
        if (wake == null) return; // Headless preview / form test.
        Opacity = 1;
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }
    bool Busy => testing || launching || restarting;
    async Task InspectAsync(ClientInstance current, ProxyAddress address)
    {
        inspecting = true;
        nextInspection = 14;
        string summary;
        try { summary = await Task.Run(() => Inspection.Capture(address,current.Pid).Summary); }
        catch (Exception) { summary = ""; }
        finally { inspecting = false; }
        if (closing || !current.SameProcess(instance) || ProxyAddress.Parse(input.Text)?.Url != address.Url) return;
        if (connections != summary) { connections = summary; Invalidate(); }
    }
    void UpdateRunning()
    {
        var next = client.Current();
        if (instance == null && next == null) return;
        bool changed = instance?.SameProcess(next) != true;
        instance = next;
        if (changed)
        {
            connections = "";
            nextInspection = 0;
            launch.AccessibleName = running ? "返回 ChatGPT" : "启动 ChatGPT";
            tips.SetToolTip(launch, running ? "切换到现有窗口，不改变它的代理" : "使用此地址启动 ChatGPT");
            ShowHint("");
        }
        RefreshMatch();
    }

    void RefreshMatch()
    {
        var previous = match;
        bool split = OfferRestart;
        match = instance?.Proxy.Compare(ProxyAddress.Parse(input.Text)) ?? ProxyMatch.Inactive;
        if (previous == match) return;
        if (split != OfferRestart)
        {
            if (!OfferRestart && restart.Focused) launch.Focus();
            LayoutActions();
        }
        Invalidate(true);
    }

    void ShowHint(string text, int kind = 0)
    {
        hint = text;
        tone = kind;
        Invalidate();
    }

    void BusyChanged()
    {
        input.ReadOnly = Busy;
        input.BackColor = Color.White;
        test.Enabled = launch.Enabled = restart.Enabled = quick.Enabled = !Busy;
        Invalidate(true);
    }

    bool Save()
    {
        var address = ProxyAddress.Parse(input.Text);
        if (address == null) { ShowHint("请输入主机和端口，例如 127.0.0.1:10808", -1); return false; }
        prefs.Address = address.Url;
        try { prefs.Save(prefsFile); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowHint("无法保存配置，请检查本地应用数据目录权限", -1);
            return false;
        }
    }

    internal async Task CheckAsync()
    {
        if (Busy) return;
        var address = ProxyAddress.Parse(input.Text);
        if (address == null) { ShowHint("请输入 HTTP 或 Mixed 地址，例如 127.0.0.1:10808", -1); return; }
        testing = true;
        BusyChanged();
        ShowHint("正在通过代理连接 chatgpt.com…");
        try
        {
            var time = Stopwatch.StartNew();
            var error = await address.Check(true, lifetime.Token);
            if (!closing) ShowHint(error ?? $"代理已建立到 chatgpt.com 的隧道   ·   {time.ElapsedMilliseconds} ms", error == null ? 1 : -1);
        }
        catch (Exception) { if (!closing) ShowHint("检测失败，请检查代理服务器", -1); }
        finally { testing = false; if (!closing) { BusyChanged(); UpdateRunning(); } }
    }

    internal async Task OpenAsync()
    {
        if (Busy || closing) return;
        UpdateRunning();
        if (fast && running && match != ProxyMatch.Match) { Restore(); return; }
        if (!running && !Save()) { if (fast) Restore(); return; }
        launching = true;
        BusyChanged();
        ShowHint(running ? "正在切换到 ChatGPT…" : "正在检查代理端口并打开 ChatGPT…");
        string? error;
        try { error = await new Launcher(client).Open(ProxyAddress.Parse(input.Text), lifetime.Token); }
        catch (OperationCanceledException) { return; }
        catch (Win32Exception ex) { error = $"Windows 启动失败（{ex.NativeErrorCode}），请检查应用执行别名"; }
        catch (Exception) { error = "启动失败，请检查 ChatGPT 安装状态"; }
        finally { launching = false; if (!closing) BusyChanged(); }
        if (closing) return;
        if (error == null) { Close(); return; }
        if (fast) Restore();
        ShowHint(error, -1);
    }

    internal async Task RestartAsync()
    {
        if (Busy || closing || !OfferRestart) return;
        var expected = instance;
        var address = ProxyAddress.Parse(input.Text);
        if (expected == null || address == null) return;
        restarting = true;
        BusyChanged();
        string? error;
        try
        {
            string prompt = $"当前启动代理    {expected.Proxy.Description}\n目标代理           {address.Url}\n\n" +
                "重启会中断当前聊天和 Codex 任务，未保存的内容可能丢失。请先保存工作。\n\n" +
                "确认后将验证目标代理，验证通过后再请求退出并重新打开 ChatGPT。是否继续？";
            error = await new Launcher(client).Restart(expected,address,() => confirmRestart(prompt),
                Save, text => ShowHint(text), lifetime.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Win32Exception ex) { error = $"无法完成重启（Windows 错误 {ex.NativeErrorCode}），请检查客户端"; }
        catch (Exception) { error = "未完成重启，请检查 ChatGPT 是否已退出"; }
        finally
        {
            restarting = false;
            if (!closing) { BusyChanged(); UpdateRunning(); }
        }
        if (closing) return;
        if (error == null) { Close(); return; }
        ShowHint(error,error.Length == 0 ? 0 : -1);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Escape) { Close(); return true; }
        if (key == Keys.Enter)
        {
            if (ActiveControl is Tap t && t.TabStop) t.InvokeClick();
            else launch.InvokeClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (field.Contains(e.X / scale, e.Y / scale)) { input.Focus(); return; }
        if (e.Y / scale < 162) { dragging = true; dragFrom = e.Location; Capture = true; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging && Capture && e.Button == MouseButtons.Left)
            Location = new Point(Cursor.Position.X - dragFrom.X, Cursor.Position.Y - dragFrom.Y);
    }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; base.OnMouseUp(e); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        timer.Stop();
        lifetime.Cancel();
        if (input.Text != prefs.Address || !File.Exists(prefsFile)) Save();
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            closing = true;
            lifetime.Cancel();
            lifetime.Dispose();
            tips.Dispose();
            timer.Dispose();
            mark?.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) { textFont?.Dispose(); textFont = null; }
    }
}
