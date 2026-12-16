using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace GPTLaunch;

internal sealed class ProxyAddress
{
    internal const string Default = "http://127.0.0.1:10808";
    public string Host { get; }
    public int Port { get; }
    public string Url { get; }
    private ProxyAddress(string host, int port)
    {
        Host = host;
        Port = port;
        Url = "http://" + (host.Contains(":") ? "[" + host + "]" : host) + ":" + port.ToString(CultureInfo.InvariantCulture);
    }

    public static ProxyAddress? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value!.Length > 300) return null;
        var m = Regex.Match(value.Trim(), @"\A(?:http://)?(\[[a-f0-9:.]+\]|[a-z0-9.-]+):([0-9]{1,5})/?\z",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (!m.Success || !int.TryParse(m.Groups[2].Value, out var port) || port < 1 || port > 65535) return null;
        string host = m.Groups[1].Value.ToLowerInvariant();
        if (host[0] == '[')
        {
            if (!IPAddress.TryParse(host, out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6) return null;
            host = ip.ToString();
        }
        else if (IPAddress.TryParse(host, out var ipv4))
        {
            if (ipv4.ToString() != host) return null;
        }
        else if (host.Length > 253 || Regex.IsMatch(host, @"^[0-9.]+$") ||
            host.Split('.').Any(x => x.Length == 0 || x.Length > 63 || x.StartsWith("-") || x.EndsWith("-"))) return null;
        return new ProxyAddress(host, port);
    }

    public ProcessStartInfo StartInfo(string alias)
    {
        var info = new ProcessStartInfo(alias)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Arguments = "--proxy-server=" + Url + " --proxy-bypass-list=localhost;127.0.0.1;[::1]"
        };
        foreach (var key in new[] {"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY","WS_PROXY","WSS_PROXY"})
            info.EnvironmentVariables[key] = Url;
        info.EnvironmentVariables["NO_PROXY"] = "localhost,127.0.0.1,::1";
        info.EnvironmentVariables["NODE_USE_ENV_PROXY"] = "1";
        return info;
    }

    // Startup only opens the configured port. A manual test requests an HTTP tunnel
    // and closes it immediately, before TLS or any ChatGPT credentials are sent.
    public async Task<string?> Check(bool tunnel, CancellationToken token, int timeoutMs = 5000)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeoutMs);
        using var client = new TcpClient(Host.Contains(":") ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
        using var close = deadline.Token.Register(client.Close);
        try
        {
            var timer = Task.Delay(Timeout.Infinite, deadline.Token);
            var open = client.ConnectAsync(Host, Port);
            if (await Task.WhenAny(open, timer) != open)
            {
                _ = open.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                return "连接超时，请检查代理地址和端口";
            }
            await open;
            if (!tunnel) return null;
            using var stream = client.GetStream();
            byte[] request = Encoding.ASCII.GetBytes("CONNECT chatgpt.com:443 HTTP/1.1\r\nHost: chatgpt.com:443\r\n\r\n");
            await stream.WriteAsync(request, 0, request.Length, deadline.Token);
            byte[] bytes = new byte[2048];
            int used = 0;
            while (used < bytes.Length)
            {
                int count = await stream.ReadAsync(bytes, used, bytes.Length - used, deadline.Token);
                if (count == 0) break;
                used += count;
                int newline = Array.IndexOf(bytes, (byte)10, 0, used);
                if (newline < 0) continue;
                var m = Regex.Match(Encoding.ASCII.GetString(bytes, 0, newline).TrimEnd('\r'),
                    @"\AHTTP/1\.[01] ([0-9]{3})(?: |$)");
                if (!m.Success) break;
                string status = m.Groups[1].Value;
                if (status[0] == '2') return null;
                return status == "407" ? "此代理要求认证，请使用免认证的本地端口" : "代理未建立隧道（HTTP " + status + "）";
            }
            return "请使用支持 HTTP CONNECT 的 HTTP 或 Mixed 端口";
        }
        catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            return deadline.IsCancellationRequested ? "连接超时，请检查代理地址和端口" : "代理连接失败，请检查地址或代理软件";
        }
    }
}
