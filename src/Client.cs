using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

namespace GPTLaunch;

internal interface IClient
{
    string Version { get; }
    string? Alias { get; }
    ClientInstance? Current();
    bool RequestClose(ClientInstance expected);
    bool IsAlive(ClientInstance expected);
    void FocusWindow(IntPtr hwnd);
    void Start(ProcessStartInfo start);
}

internal sealed class ChatClient : IClient
{
    const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    internal static string? FindAlias(string windowsApps)
    {
        foreach (string root in new[] { Path.Combine(windowsApps, Family), windowsApps })
        {
            string path = Path.Combine(root, "chatgpt-desktop.exe");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return path;
        }
        return null;
    }
    public string? Alias => FindAlias(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps"));

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetPackagesByPackageFamily(string packageFamilyName, ref uint count,
        IntPtr[]? packageFullNames, ref uint bufferLength, IntPtr buffer);
    static string QueryVersion()
    {
        uint count = 0, chars = 0;
        GetPackagesByPackageFamily(Family, ref count, null, ref chars, IntPtr.Zero);
        if (count == 0 || count > 256 || chars == 0 || chars > 65536) return "";
        var names = new IntPtr[count];
        IntPtr buffer = Marshal.AllocHGlobal((int)chars * 2);
        try
        {
            if (GetPackagesByPackageFamily(Family, ref count, names, ref chars, buffer) != 0) return "";
            var best = new System.Version();
            foreach (var ptr in names)
            {
                string[] parts = (Marshal.PtrToStringUni(ptr) ?? "").Split('_');
                if (parts.Length > 1 && System.Version.TryParse(parts[1], out var v) && v > best) best = v;
            }
            return best.Major > 0 ? best.ToString() : "";
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public string Version { get; } = QueryVersion();

    readonly int session = Process.GetCurrentProcess().SessionId;
    ClientInstance? cached;

    bool IsDesktop(Process process)
    {
        if (process.SessionId != session || !string.Equals(process.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase)) return false;
        var path = process.MainModule?.FileName;
        return path != null && path.EndsWith(@"__2p2nqsd0c76g0\app\ChatGPT.exe", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0;
    }
    static bool Same(Process process, ClientInstance expected) =>
        process.Id == expected.Pid && process.StartTime.ToUniversalTime().Ticks == expected.Started && !process.HasExited;

    public bool IsAlive(ClientInstance expected)
    {
        try
        {
            using var process = Process.GetProcessById(expected.Pid);
            return Same(process, expected);
        }
        catch (ArgumentException) { return false; }
    }

    public bool RequestClose(ClientInstance expected)
    {
        using var process = Process.GetProcessById(expected.Pid);
        if (!Same(process, expected) || !IsDesktop(process)) return false;
        // A tray-only client has no closeable main window. The launcher keeps
        // waiting for the user to exit it normally rather than terminating it.
        return process.MainWindowHandle == IntPtr.Zero || process.CloseMainWindow();
    }

    // A command line is immutable for a given launch. Cache only its parsed proxy,
    // but refresh the HWND every poll so tray transitions keep the right identity.
    public ClientInstance? Current()
    {
        if (cached != null)
        {
            try
            {
                using var p = Process.GetProcessById(cached.Pid);
                if (Same(p,cached)) return new ClientInstance(cached.Pid,cached.Started,p.MainWindowHandle,cached.Proxy);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            cached = null;
        }
        var clients = Process.GetProcessesByName("ChatGPT");
        if (clients.Length == 0) return null;
        var flags = new Dictionary<int,LaunchProxy?>();
        try
        {
            using var search = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='ChatGPT.exe' AND SessionId="+session);
            search.Options.Timeout = TimeSpan.FromSeconds(2);
            using var rows = search.Get();
            foreach (ManagementObject row in rows)
                using (row) flags[(int)(uint)row["ProcessId"]] = LaunchProxy.Read(row["CommandLine"] as string);
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or TimeoutException) { flags.Clear(); }
        ClientInstance? result = null;
        foreach (var proc in clients)
        {
            using (proc) try
            {
                if (!flags.TryGetValue(proc.Id,out var proxy)) proxy = LaunchProxy.Unknown;
                if (proxy == null || (!proxy.Readable && proc.MainWindowHandle == IntPtr.Zero) || !IsDesktop(proc) || proc.HasExited) continue;
                var item = new ClientInstance(proc.Id,proc.StartTime.ToUniversalTime().Ticks,proc.MainWindowHandle,proxy);
                if (result == null || result.Window == IntPtr.Zero && item.Window != IntPtr.Zero) result = item;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }
        if (result?.Proxy.Readable == true) cached = result;
        return result;
    }

    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    public void FocusWindow(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
        SetForegroundWindow(hwnd);
    }
    public void Start(ProcessStartInfo start)
    {
        using var launched = Process.Start(start) ?? throw new InvalidOperationException("Windows 未能启动 ChatGPT");
    }
}

internal sealed class Launcher(IClient client)
{
    // Return null on success. Returning to an existing window never requests exit.
    public async Task<string?> Open(ProxyAddress? address, CancellationToken token, int waitMs = 15000)
    {
        token.ThrowIfCancellationRequested();
        IntPtr active = client.Current()?.Window ?? IntPtr.Zero;
        if (active != IntPtr.Zero) { client.FocusWindow(active); return null; }
        if (address == null) return "请输入 HTTP 代理地址和端口";
        string? alias = client.Alias;
        if (alias == null) return "未找到 chatgpt-desktop.exe，请检查应用执行别名";
        var error = await address.Check(false, token, 2200);
        token.ThrowIfCancellationRequested();
        if (error != null) return error;
        active = client.Current()?.Window ?? IntPtr.Zero;
        if (active != IntPtr.Zero) { client.FocusWindow(active); return null; }
        return await StartAndWait(address,alias,token,waitMs,false);
    }

    // Empty string = declined, null = restarted, otherwise a visible error.
    public async Task<string?> Restart(ClientInstance expected, ProxyAddress address,
        Func<bool> confirm, Func<bool> save, Action<string> report, CancellationToken token,
        int exitMs = 60000, int startMs = 15000)
    {
        const string changed = "ChatGPT 进程已变化，已取消重启，请重新确认";
        token.ThrowIfCancellationRequested();
        if (!expected.CanRestart(address) || !expected.SameProcess(client.Current())) return changed;
        if (!confirm()) return "";
        token.ThrowIfCancellationRequested();
        string? alias = client.Alias;
        if (alias == null) return "未找到启动别名，已保留当前 ChatGPT";
        report("正在验证新代理，验证通过后才会关闭 ChatGPT…");
        string? error = await address.Check(true,token);
        token.ThrowIfCancellationRequested();
        if (error != null) return error;
        var current = client.Current();
        if (!expected.SameProcess(current) || !current!.CanRestart(address)) return changed;
        if (!save()) return "保存设置失败，已保留当前 ChatGPT";
        token.ThrowIfCancellationRequested();
        if (!client.RequestClose(expected)) return "无法请求正常退出，请从托盘退出 ChatGPT 后再启动";
        report("正在等待 ChatGPT 退出。若已缩到托盘，请从托盘退出。");
        var timer = Stopwatch.StartNew();
        while (client.IsAlive(expected))
        {
            if (timer.ElapsedMilliseconds >= exitMs) return "原进程尚未退出，已停止等待，未强制结束";
            await Task.Delay(250,token);
        }
        token.ThrowIfCancellationRequested();
        if (client.Current() != null) return changed;
        report("正在使用新代理启动 ChatGPT…");
        if (client.Alias != alias) return "应用执行别名已变更，请重新启动";
        return await StartAndWait(address,alias,token,startMs,true);
    }

    async Task<string?> StartAndWait(ProxyAddress address, string alias, CancellationToken token, int waitMs, bool verify)
    {
        token.ThrowIfCancellationRequested();
        client.Start(address.StartInfo(alias));
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < waitMs)
        {
            await Task.Delay(220, token);
            var started = client.Current();
            if (started == null || started.Window == IntPtr.Zero) continue;
            if (verify && started.Proxy.Compare(address) != ProxyMatch.Match)
                return "新窗口已打开，但未确认启动代理匹配，请检查实际连接";
            return null;
        }
        return "已请求启动，暂未检测到窗口，请检查 ChatGPT 托盘";
    }
}
