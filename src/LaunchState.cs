using System.Runtime.InteropServices;

namespace GPTLaunch;

internal enum ProxyMatch { Inactive, Unknown, Missing, Different, Match, Invalid }

internal sealed class LaunchProxy
{
    private LaunchProxy(bool readable, bool specified, ProxyAddress? endpoint)
    {
        Readable = readable;
        Specified = specified;
        Endpoint = endpoint;
    }
    internal bool Readable { get; }
    internal bool Specified { get; }
    internal ProxyAddress? Endpoint { get; }
    internal string Description => !Readable ? "无法读取启动参数" : !Specified ? "未指定启动代理" :
        Endpoint?.Url ?? "其他代理配置";
    public static readonly LaunchProxy Unknown = new(false, false, null);
    public static readonly LaunchProxy None = new(true, false, null);

    public ProxyMatch Compare(ProxyAddress? target)
    {
        if (!Readable) return ProxyMatch.Unknown;
        if (target == null) return ProxyMatch.Invalid;
        if (!Specified) return ProxyMatch.Missing;
        return Endpoint?.Url == target.Url ? ProxyMatch.Match : ProxyMatch.Different;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr CommandLineToArgvW(string command, out int argc);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr ptr);

    // Null identifies a Chromium helper. Unreadable is distinct from a known
    // absence of an explicit flag. Keep neither the original command nor credentials.
    public static LaunchProxy? Read(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return Unknown;
        IntPtr argv = CommandLineToArgvW(command!, out int argc);
        if (argv == IntPtr.Zero) return Unknown;
        try
        {
            string Arg(int i) => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? "";
            const string flag = "--proxy-server";
            bool disabled = false;
            LaunchProxy picked = None;
            for (int i = 1; i < argc; i++)
            {
                var arg = Arg(i);
                if (arg == "--") break;
                if (arg.StartsWith("--type=",StringComparison.OrdinalIgnoreCase) || arg == "--type") return null;
                if (arg.Equals("--no-proxy-server",StringComparison.OrdinalIgnoreCase)) disabled = true;
                string? value = null;
                if (arg.StartsWith(flag + "=",StringComparison.OrdinalIgnoreCase)) value = arg.Substring(flag.Length+1);
                else if (arg.Equals(flag,StringComparison.OrdinalIgnoreCase)) value = i+1 < argc ? Arg(i+1) : "";
                if (value != null)
                    picked = value.Equals("direct://",StringComparison.OrdinalIgnoreCase) || value.Length == 0
                        ? None : new LaunchProxy(true,true,ProxyAddress.Parse(value));
            }
            return disabled ? None : picked;
        }
        finally { LocalFree(argv); }
    }
}

internal sealed class ClientInstance(int pid, long started, IntPtr window, LaunchProxy proxy)
{
    public int Pid { get; } = pid;
    public long Started { get; } = started;
    public IntPtr Window { get; } = window;
    public LaunchProxy Proxy { get; } = proxy;
    public bool SameProcess(ClientInstance? other) => other != null && Pid == other.Pid && Started == other.Started;
    public bool CanRestart(ProxyAddress? target) => Proxy.Compare(target) is ProxyMatch.Different or ProxyMatch.Missing;
}
