using System.Diagnostics;
using System.Management;
using System.Net;

namespace GPTLaunch;

// A snapshot only. No sockets are opened, no network destinations are logged.
// Limit codex.exe counts to descendants of a ChatGPT process in this desktop session.
internal static class Inspection
{
    internal static string Read(ProxyAddress proxy) => Capture(proxy, null).Details;
    internal static (string Details, string Summary) Capture(ProxyAddress proxy, int? root)
    {
        using var current = Process.GetCurrentProcess();
        var desktop = new HashSet<uint>();
        var helpers = new Dictionary<uint,uint>();
        var children = new Dictionary<uint,uint>();
        var backend = new HashSet<uint>();
        bool enhanced = false;
        LaunchProxy? detected = null;
        using var processes = new ManagementObjectSearcher(
            "SELECT Name,ProcessId,ParentProcessId,CommandLine FROM Win32_Process WHERE SessionId=" +
            current.SessionId + " AND (Name='ChatGPT.exe' OR Name='codex.exe' OR Name='ProcessProxyHost.exe' OR Name='ChatGPTProxyLauncher.exe')");
        processes.Options.Timeout = TimeSpan.FromSeconds(3);
        using var rows = processes.Get();
        foreach (ManagementObject row in rows)
        {
            using (row)
            {
                var id = (uint)row["ProcessId"];
                switch (((string)row["Name"]).ToLowerInvariant())
                {
                    case "chatgpt.exe":
                        if (root.HasValue && id != root.Value)
                        {
                            children[id] = (uint)row["ParentProcessId"];
                            break;
                        }
                        desktop.Add(id);
                        var parsed = LaunchProxy.Read(row["CommandLine"] as string);
                        if (parsed != null && (detected == null || parsed.Readable)) detected = parsed;
                        break;
                    case "codex.exe": helpers[id] = (uint)row["ParentProcessId"]; break;
                    default: enhanced = true; break;
                }
            }
        }
        if (desktop.Count == 0) return ("当前没有 ChatGPT 进程。\n请先使用 GPTLaunch 启动客户端，再回来检查。","");
        int before;
        do
        {
            before = desktop.Count;
            foreach (var pair in children)
                if (desktop.Contains(pair.Value)) desktop.Add(pair.Key);
        } while (before != desktop.Count);
        do
        {
            before = backend.Count;
            foreach (var pair in helpers)
                if (desktop.Contains(pair.Value) || backend.Contains(pair.Value)) backend.Add(pair.Key);
        } while (before != backend.Count);

        string text = "目标代理    " + proxy.Url + "\n启动参数    " +
            ((detected ?? LaunchProxy.Unknown).Compare(proxy) switch {
                ProxyMatch.Match => "匹配当前代理",
                ProxyMatch.Different => "与当前代理不同",
                ProxyMatch.Missing => "未指定启动代理",
                _ => "无法读取当前代理参数"
            }) + "\n\n";
        bool localhost = proxy.Host == "localhost";
        if (!localhost && !IPAddress.TryParse(proxy.Host, out _))
            return (text + "使用主机名时仅核对参数。连接统计支持 IP 或 localhost。","");
        int front = 0, back = 0;
        using var pipes = new ManagementObjectSearcher(@"root\StandardCimv2",
            "SELECT OwningProcess,RemoteAddress FROM MSFT_NetTCPConnection WHERE State=5 AND RemotePort="+proxy.Port);
        pipes.Options.Timeout = TimeSpan.FromSeconds(3);
        using var connections = pipes.Get();
        foreach (ManagementObject row in connections)
        {
            using (row)
            {
                uint id = (uint)row["OwningProcess"];
                if (!IPAddress.TryParse(row["RemoteAddress"] as string,out var ip)) continue;
                if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
                if (localhost ? !IPAddress.IsLoopback(ip) : ip.ToString() != proxy.Host) continue;
                if (desktop.Contains(id)) front++;
                if (backend.Contains(id)) back++;
            }
        }
        text += "当前已建立到该代理的 TCP 连接\n" +
            $"ChatGPT 界面进程组     {front} 条\n" +
            $"Codex 后台子进程         {back} 条\n\n";
        if (enhanced) text += "检测到其他代理启动器或转发进程，本次结果可能受影响。\n";
        string summary = front+back > 0 ? $"已连接此代理    ChatGPT {front} 条  ·  Codex {back} 条" : "";
        return (text + "连接数是瞬时值。请在消息生成时重试，零连接也可能是空闲。\n" +
            "此检查无法证明所有请求都经过代理。", summary);
    }

    internal static void Display()
    {
        string result;
        do
        {
            try { result = Read(ProxyAddress.Parse(Preferences.Load(Preferences.PathName).Address)!); }
            catch (Exception) { result = "无法从 Windows 读取连接信息。可在代理软件中查看连接记录。"; }
        }
        while (MessageBox.Show(result,"GPTLaunch · 连接检查", MessageBoxButtons.RetryCancel,
            MessageBoxIcon.Information) == DialogResult.Retry);
    }
}
