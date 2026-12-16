using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GPTLaunch;

internal sealed class Stub : IClient
{
    public string Version => "26.1212.2500.0";
    public string? Alias { get; set; } = "mock.exe";
    public bool Active, Timeout, StayAlive, Tray, RefuseClose, IgnoreProxy;
    public int Starts, Focuses, Closes;
    public int Pid = 500;
    public long Created = 100;
    public LaunchProxy Proxy = LaunchProxy.Read("ChatGPT.exe --proxy-server="+ProxyAddress.Default)!;
    public ProcessStartInfo? Last;
    public ClientInstance? Current() => Active ? new ClientInstance(Pid,Created,Tray ? IntPtr.Zero : (IntPtr)1,Proxy) : null;
    public bool IsAlive(ClientInstance expected) => expected.SameProcess(Current());
    public bool RequestClose(ClientInstance expected)
    {
        if (RefuseClose || !expected.SameProcess(Current())) return false;
        Closes++;
        Active = StayAlive;
        return true;
    }
    public void FocusWindow(IntPtr hwnd) => Focuses++;
    public void Start(ProcessStartInfo info)
    {
        Starts++;
        Last = info;
        Pid++;
        Created++;
        Tray=false;
        if (!IgnoreProxy) Proxy = LaunchProxy.Read("ChatGPT.exe "+info.Arguments)!;
        Active = !Timeout;
    }
}

internal static class Tests
{
    static int passed;
    static void Verify(bool pass, string name)
    {
        if (!pass) throw new Exception("FAIL: " + name);
        passed++;
    }

    [STAThread]
    static int Main(string[] args)
    {
        // Test failures belong in build output, never in desktop error dialogs.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try { return RunTests(args); }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static int RunTests(string[] args)
    {
        if (args.Length > 0 && args[0].StartsWith("--proxy-server="))
        {
            // A harmless child process used in place of the real packaged application.
            Console.WriteLine(string.Join("|",args));
            foreach (var name in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY","WS_PROXY","WSS_PROXY","NODE_USE_ENV_PROXY","NO_PROXY"})
                Console.WriteLine(Environment.GetEnvironmentVariable(name));
            return 0;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string scratch = Path.Combine(Path.GetTempPath(), "GPTLaunch.Tests."+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        string file = Path.Combine(scratch,"test.ini");
        try
        {
            var local = new ChatClient();
            var current=local.Current();
            Console.WriteLine($"Read only: package {local.Version}, alias present={local.Alias != null}, client={current!=null}, proxy={current?.Proxy.Compare(ProxyAddress.Parse(ProxyAddress.Default))}");
            if (args.Contains("--inspect"))
            {
                var snapshot=Inspection.Capture(ProxyAddress.Parse(ProxyAddress.Default)!,current?.Pid);
                Console.WriteLine(snapshot.Summary);
                Console.WriteLine(snapshot.Details);
                return 0;
            }
            if (args.Length == 1) Preview(args[0], file);
            TestForm(file);
            SynchronizationContext.SetSynchronizationContext(null);
            CheckAll(file).GetAwaiter().GetResult();
            Console.WriteLine($"{passed} tests passed. No ChatGPT activation.");
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
            Directory.Delete(scratch);
        }
        return 0;
    }
    static void Preview(string folder, string file)
    {
        Directory.CreateDirectory(folder);
        foreach (var item in new[]{ ("Ready",false,false,1f),("Open",true,true,1.5f),("HiDPI",false,true,2f),("Small",true,false,1.25f),
                ("Different",true,true,1.25f),("Missing",true,false,1f),("Unknown",true,true,1f),("RestartHiDPI",true,false,2f) })
        {
            var demo = new Stub{Active=item.Item2};
            if (item.Item1 is "Different" or "RestartHiDPI") demo.Proxy=LaunchProxy.Read("app --proxy-server=http://127.0.0.1:7890")!;
            if (item.Item1=="Missing") demo.Proxy=LaunchProxy.None;
            if (item.Item1=="Unknown") demo.Proxy=LaunchProxy.Unknown;
            using var view = new LauncherForm(demo,new Preferences{Quick=item.Item3},file,null,false);
            view.ShowInTaskbar=false;
            view.Opacity=0;
            view.Show();
            view.ResizeContent(item.Item4);
            Application.DoEvents();
            using var image = new Bitmap(view.Width,view.Height);
            view.DrawToBitmap(image,new Rectangle(Point.Empty,view.Size));
            image.Save(Path.Combine(folder,item.Item1+".png"),System.Drawing.Imaging.ImageFormat.Png);
            view.Close();
        }
    }

    static void TestForm(string file)
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try
        {
            var config=new Preferences {Address="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port};
            var stub=new Stub { Active = true, Proxy=LaunchProxy.Read("app --proxy-server="+config.Address)! };
            int prompts=0;
            using var ui=new LauncherForm(stub,config,file,null,false,prompt=>{prompts++;return false;}){ShowInTaskbar=false,Opacity=0};
            ui.Show();
            void Wait(Func<bool> done)
            {
                var timer=Stopwatch.StartNew();
                while (!done() && timer.ElapsedMilliseconds < 4000) {Application.DoEvents(); Thread.Sleep(15);}
                Verify(done(),"form transition");
            }
            var button=ui.Controls.OfType<Tap>().Single(c=>c.AccessibleName=="返回 ChatGPT");
            var restart=ui.Controls.OfType<Tap>().Single(c=>c.AccessibleName=="使用代理重新启动");
            var address=ui.Controls.OfType<TextBox>().Single();
            foreach(float scale in new[]{1f,1f,1.5f,1.5f,1f})
            {
                ui.ResizeContent(scale);
                Verify(address.Font.GetHeight()>0 && Math.Abs(address.Font.Size-17*scale)<.01f,"input font survives relayout");
            }
            Verify(!restart.Visible,"matches by normalized address");
            address.Text = "localhost:7";
            Verify(restart.Visible && button.Visible,"two actions on mismatch");
            restart.InvokeClick();
            Verify(prompts==1 && stub.Closes==0 && stub.Starts==0 && !ui.IsDisposed,"no closes on No");
            address.Text = "";
            Verify(!restart.Visible,"no restart for invalid input");
            address.Text=config.Address;
            Verify(!restart.Visible,"match restored immediately");
            stub.Active=false;
            Wait(()=>button.AccessibleName=="启动 ChatGPT");
            ui.Controls.OfType<Tap>().Single(c=>c.AccessibleName=="下次直接启动").InvokeClick();
            Verify(Preferences.Load(file).Quick,"quick switch saves");
            button.InvokeClick();
            Wait(()=>ui.IsDisposed);
            Verify(stub.Starts==1 && stub.Active,"form reopens after existing window closes");
            stub.Active=false;
            using var direct=new LauncherForm(stub,Preferences.Load(file),file,null,true);
            direct.Show();
            Wait(()=>direct.IsDisposed);
            Verify(stub.Starts==2 && stub.Active,"quick launch");
            foreach (var proxy in new[]{LaunchProxy.None,LaunchProxy.Unknown,LaunchProxy.Read("app --proxy-server=other.test:1234")!})
            {
                stub.Proxy=proxy;
                using var fast=new LauncherForm(stub,Preferences.Load(file),file,null,true,_=>{prompts++;return false;});
                fast.Show();
                Application.DoEvents();
                Verify(!fast.IsDisposed && fast.Visible && !fast.QuickLaunch && prompts==1 && stub.Starts==2 && stub.Closes==0,
                    "quick mode prompts only after click");
                Verify(fast.Controls.OfType<Tap>().Single(c=>c.AccessibleName=="使用代理重新启动").Visible==proxy.Readable,"quick mismatch UI");
                fast.Close();
            }
            File.Delete(file);
        }
        finally { listener.Stop(); }
    }

    static async Task TestRestart()
    {
        var target=ProxyAddress.Parse(ProxyAddress.Default)!;
        ProxyMatch Match(string? cmd) => LaunchProxy.Read(cmd)!.Compare(target);
        Verify(Match(null)==ProxyMatch.Unknown && Match(" ")==ProxyMatch.Unknown,"unknown argument access");
        Verify(Match("app.exe")==ProxyMatch.Missing,"no flag");
        Verify(Match("app.exe \"--proxy-server=http://127.0.0.1:10808/\"")==ProxyMatch.Match,"quoted argument");
        Verify(Match("app.exe --proxy-server=127.0.0.1:10808")==ProxyMatch.Match,"bare address");
        Verify(Match("app.exe --proxy-server \"127.0.0.1:10808\"")==ProxyMatch.Match,"separate value");
        Verify(Match("app.exe --proxy-server=http://127.0.0.1:10809")==ProxyMatch.Different,"different port");
        Verify(Match("app.exe --proxy-server=socks5://127.0.0.1:10808")==ProxyMatch.Different,"different scheme");
        Verify(Match("app.exe --proxy-server=127.0.0.1:10808 --no-proxy-server")==ProxyMatch.Missing,"forced direct");
        Verify(Match("app.exe --proxy-server=direct://")==ProxyMatch.Missing,"direct rule");
        Verify(Match("app.exe --some-flag=--proxy-server=127.0.0.1:10808")==ProxyMatch.Missing,"embedded string");
        Verify(Match("app.exe -- --proxy-server=127.0.0.1:10808")==ProxyMatch.Missing,"terminator");
        Verify(LaunchProxy.Read("app.exe --type=renderer --proxy-server=127.0.0.1:10808")==null,"ignore Chromium helper");
        Verify(!LaunchProxy.Read("app.exe --proxy-server=http://name:secret@localhost:1234")!.Description.Contains("secret"),"do not show credentials");

        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var address=ProxyAddress.Parse("127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port)!;
        var token=CancellationToken.None;
        int prompts=0;
        Stub New() => new Stub{Active=true,Proxy=LaunchProxy.None};
        async Task<string?> Run(Stub client, int status=200, Action? duringProbe=null,
            bool save=true, Action<string>? stage=null, CancellationToken? cancel=null)
        {
            var task=new Launcher(client).Restart(client.Current()!,address,()=>{prompts++;return true;},()=>save,
                stage ?? (_=>{}),cancel??token,exitMs:350,startMs:1500);
            var accept=server.AcceptTcpClientAsync();
            if(await Task.WhenAny(accept,task,Task.Delay(3500))!=accept) throw new Exception("probe not received");
            using var peer=await accept;
            using var stream=peer.GetStream();
            using var reader=new StreamReader(stream);
            Verify((await reader.ReadLineAsync())=="CONNECT chatgpt.com:443 HTTP/1.1" && client.Closes==0,
                "connect before close");
            await reader.ReadLineAsync(); await reader.ReadLineAsync();
            duringProbe?.Invoke();
            var response=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" simulated\r\n\r\n");
            await stream.WriteAsync(response,0,response.Length);
            return await task;
        }
        try
        {
            var stub=New();
            var launcher=new Launcher(stub);
            string? declined=await launcher.Restart(stub.Current()!,address,()=>{prompts++;return false;},
                ()=>throw new Exception("saved after decline"),_=>{},token);
            Verify(declined=="" && stub.Closes==0 && stub.Starts==0 && prompts==1,"cancel side-effect free");
            foreach (var current in new[]{LaunchProxy.Read("app --proxy-server="+address.Url)!,LaunchProxy.Unknown})
            {
                stub.Proxy=current;
                Verify(await launcher.Restart(stub.Current()!,address,()=>{prompts++;return true;},()=>true,_=>{},token)!=null
                    && prompts==1 && stub.Closes==0,"matched/unknown never asks");
            }
            stub=New(); stub.Alias=null;
            Verify(await new Launcher(stub).Restart(stub.Current()!,address,()=>true,()=>true,_=>{},token)!=null
                && stub.Closes==0,"missing alias keeps original");
            stub=New();
            Verify(await Run(stub,407)!=null && stub.Closes==0 && stub.Starts==0,"bad proxy preserves client");
            Verify(await Run(stub,save:false)!=null && stub.Closes==0,"save error preserves client");
            Verify(await Run(stub,duringProbe:()=>stub.Created++)!=null && stub.Closes==0,"PID reused, do not close");
            stub=New(); stub.RefuseClose=true;
            Verify(await Run(stub)!=null && stub.Starts==0,"no start after close refused");
            stub=New(); stub.StayAlive=true; stub.Tray=true;
            Verify(await Run(stub)!=null && stub.Closes==1 && stub.Starts==0 && stub.Active,"tray timeout never force kills");
            stub=New();
            Verify(await Run(stub)==null && stub.Closes==1 && stub.Starts==1 && stub.Proxy.Compare(address)==ProxyMatch.Match,
                "unproxied to requested proxy");
            stub=New(); stub.Proxy=LaunchProxy.Read("app --proxy-server=localhost:70")!;
            Verify(await Run(stub)==null && stub.Closes==1 && stub.Starts==1 && stub.Last!.EnvironmentVariables["HTTP_PROXY"]==address.Url,
                "different proxy to requested proxy");
            stub=New(); stub.IgnoreProxy=true;
            Verify(await Run(stub)!=null && stub.Starts==1,"no claim of success if new proxy didn't take");
            stub=New(); stub.StayAlive=true;
            Verify(await Run(stub,stage:_=>{if(stub.Closes==1)stub.Pid++;})!=null && stub.Starts==0 && stub.Closes==1,"new process during exit not touched");
            stub=New(); stub.StayAlive=true;
            using var cancel=new CancellationTokenSource();
            try
            {
                await Run(stub,stage:_=>{if(stub.Closes==1)cancel.Cancel();},cancel:cancel.Token);
                throw new Exception("cancellation ignored");
            }
            catch(OperationCanceledException){ Verify(stub.Starts==0 && stub.Active,"cancellation prevents restart"); }
        }
        finally {server.Stop();}
    }

    static async Task CheckAll(string file)
    {
        await TestRestart();
        foreach (var input in new[] { "", " ", "127.0.0.1", "127.0.0.1:65536", "x:0", "http://host:80/extra", "http://u:p@h:7890",
            "127.0.0.1:1 --no-proxy-server","x:20\t--help","socks5://localhost:1080","https://localhost:7890",
            "http://:23","300.399.500.1:233","127.1:123","0x7f000001:8080","[host]:1222","-bad:9000","a..b:8080","127.0.0.1:80#other","localhost:80?x=y" })
            Verify(ProxyAddress.Parse(input)==null, "reject " + input);
        foreach (var pair in new[] { (" 127.0.0.1:10808 ",ProxyAddress.Default),("http://[::1]:7890/","http://[::1]:7890"),
                     ("HTTP://LocalHost:8080","http://localhost:8080"),("lan-proxy.example:65535","http://lan-proxy.example:65535") })
            Verify(ProxyAddress.Parse(pair.Item1)?.Url == pair.Item2, "normalize " + pair.Item1);
        var p = Preferences.Load(file);
        Verify(!p.Quick && p.Address==ProxyAddress.Default,"initial");
        p.Address="127.0.0.1:4567"; p.Quick=true;
        p.Save(file); p.Save(file);
        var restored = Preferences.Load(file);
        Verify(restored.Address=="http://127.0.0.1:4567" && restored.Quick,"preferences");
        File.WriteAllLines(file,new[]{"proxy=invalid","quick=1"});
        Verify(!Preferences.Load(file).Quick,"bad preferences");
        string? parent = Environment.GetEnvironmentVariable("HTTPS_PROXY");
        string? user = Environment.GetEnvironmentVariable("HTTP_PROXY", EnvironmentVariableTarget.User);
        var addr = ProxyAddress.Parse(ProxyAddress.Default)!;
        var psi = addr.StartInfo(typeof(Tests).Assembly.Location);
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        using (var child = Process.Start(psi)!)
        {
            string output=await child.StandardOutput.ReadToEndAsync();
            Verify(child.WaitForExit(3000) && child.ExitCode==0,"test child started");
            var lines=output.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            Verify(lines.Length==8 && lines[0]=="--proxy-server="+addr.Url+"|--proxy-bypass-list=localhost;127.0.0.1;[::1]","arguments");
            Verify(lines.Skip(1).Take(5).All(x=>x==addr.Url) && lines[6]=="1" && lines[7]=="localhost,127.0.0.1,::1","child proxy environment");
        }
        Verify(Environment.GetEnvironmentVariable("HTTPS_PROXY")==parent &&
            Environment.GetEnvironmentVariable("HTTP_PROXY",EnvironmentVariableTarget.User)==user,"parent and user untouched");
        var token=CancellationToken.None;
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var proxy=ProxyAddress.Parse("127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port)!;
        try
        {
            async Task<string?> Exchange(string response, int timeout=2000)
            {
                var request=proxy.Check(true,token,timeout);
                using var peer=await server.AcceptTcpClientAsync();
                using var stream=peer.GetStream();
                using var text=new StreamReader(stream,Encoding.ASCII);
                Verify(await text.ReadLineAsync()=="CONNECT chatgpt.com:443 HTTP/1.1","CONNECT");
                Verify(await text.ReadLineAsync()=="Host: chatgpt.com:443" && await text.ReadLineAsync()=="","no authentication or body");
                if (response.Length>0)
                {
                    foreach (string part in new[] {response.Substring(0,5),response.Substring(5)+"\r\n\r\n"})
                    {
                        var bytes=Encoding.ASCII.GetBytes(part);
                        await stream.WriteAsync(bytes,0,bytes.Length);
                        await Task.Delay(12);
                    }
                }
                return await request;
            }
            Verify(await Exchange("HTTP/1.1 200 Connection established")==null,"tunnel");
            Verify((await Exchange("HTTP/1.0 407 Proxy authentication required"))!.Contains("认证"),"407");
            Verify((await Exchange("HTTP/1.1 503 Unavailable"))!.Contains("503"),"503");
            Verify((await Exchange("NOT HTTP"))!.Contains("Mixed"),"misconfigured");
            Verify((await Exchange("",200))!.Contains("超时"),"timeout");
            var stub=new Stub();
            var launcher=new Launcher(stub);
            Verify(await launcher.Open(proxy,token)==null && stub.Starts==1,"first start");
            Verify(stub.Last!.EnvironmentVariables["HTTP_PROXY"]==proxy.Url,"configured endpoint");
            Verify(await launcher.Open(null,token)==null && stub.Focuses==1 && stub.Starts==1,"existing window");
            stub.Active=false;
            Verify(await launcher.Open(proxy,token)==null && stub.Starts==2,"restart with proxy still up");
            stub.Active=false;
            stub.Timeout=true;
            Verify((await launcher.Open(proxy,token,100))!.Contains("窗口") && stub.Starts==3,"no window");
            stub.Alias=null;
            Verify((await launcher.Open(proxy,token))!.Contains("别名") && stub.Starts==3,"missing alias");
        }
        finally { server.Stop(); }
        var absent=new Stub();
        Verify(await new Launcher(absent).Open(proxy,token)!=null && absent.Starts==0,"proxy down");
    }
}
