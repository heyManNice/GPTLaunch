using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GPTLaunch;

internal sealed partial class LauncherForm
{
    const string Ink = "#132342", Muted = "#687992", Blue = "#235DF2", Grey = "#8A99AF";
    static Color ColorOf(string hex) => ColorTranslator.FromHtml(hex);
    static SolidBrush Solid(string hex) => new(ColorOf(hex));
    static void Prepare(Graphics g, float s)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.ScaleTransform(s, s);
    }
    static GraphicsPath Box(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = 2*r;
        p.AddArc(x,y,d,d,180,90);
        p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);
        p.AddArc(x,y+h-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g, Color color, float x, float y, float w, float h, float r)
    {
        using var p = Box(x,y,w,h,r);
        using var b = new SolidBrush(color);
        g.FillPath(b,p);
    }
    static void Stroke(Graphics g, string color, float width, float x, float y, float w, float h, float r)
    {
        using var p = Box(x,y,w,h,r);
        using var pen = new Pen(ColorOf(color),width);
        g.DrawPath(pen,p);
    }
    static void Circle(Graphics g, Color color, float x, float y, float r)
    {
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, x-r,y-r,r*2,r*2);
    }
    static Pen Line(string hex, float w) => new Pen(ColorOf(hex),w)
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    static void Label(Graphics g, string value, float x, float mid, float size, string color, bool bold = false,
        string family = "Microsoft YaHei UI", bool center = false)
    {
        using var f = new Font(family,size,bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        using var b = Solid(color);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center,
            Alignment = center ? StringAlignment.Center : StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(value,f,b,new PointF(x,mid),fmt);
    }
    static void Facet(Graphics g, string a, string b, PointF from, PointF to, params PointF[] points)
    {
        using var brush = new LinearGradientBrush(from,to,ColorOf(a),ColorOf(b)) { WrapMode = WrapMode.TileFlipXY };
        g.FillPolygon(brush,points);
    }

    static void Spark(Graphics g, float x, float y, float r, string color)
    {
        using var p = new GraphicsPath();
        p.AddBezier(x,y-r,x+r*.15f,y-r*.24f,x+r*.18f,y-r*.15f,x+r,y);
        p.AddBezier(x+r,y,x+r*.2f,y+r*.15f,x+r*.15f,y+r*.24f,x,y+r);
        p.AddBezier(x,y+r,x-r*.15f,y+r*.24f,x-r*.22f,y+r*.15f,x-r,y);
        p.AddBezier(x-r,y,x-r*.2f,y-r*.15f,x-r*.15f,y-r*.24f,x,y-r);
        using var b = Solid(color);
        g.FillPath(b,p);
    }

    static void Plane(Graphics g)
    {
        // Flight path, drawn in a single stroke so its dashes meet at the loop.
        using var trail = new GraphicsPath();
        trail.AddBezier(207,154,251,153,296,113,270,107);
        trail.AddBezier(270,107,244,101,258,164,338,111);
        using var trace = Line("#9ABCFB",1.7f);
        trace.DashPattern = new float[] {3.4f,3.8f};
        trace.DashCap = DashCap.Round;
        g.DrawPath(trace, trail);
        Spark(g,295,68,7,"#6EA2FE");
        Spark(g,435,107,6,"#8EB8FD");
        Spark(g,277,81,3,"#AAC8FF");
        Circle(g,ColorOf("#84ACF4"),423,128,2);
        Circle(g,ColorOf("#AEC8FC"),312,46,2.2f);
        Circle(g,ColorOf("#7DA6F7"),243,107,2);
        var state = g.Save();
        g.TranslateTransform(305,41);
        g.RotateTransform(5);
        PointF nose = new(111,0);
        Facet(g,"#517CED","#B4D7FF",new(29,74),new(89,18),new(0,50),nose,new(38,66));
        Facet(g,"#5398FF","#1C48DB",new(79,20),new(39,83),new(36,65),nose,new(47,95));
        Facet(g,"#203AA9","#395DF2",new(50,93),new(72,39),new(47,95),new(51,69),nose);
        Facet(g,"#759DFB","#C2E0FF",new(54,95),new(80,58),new(47,95),new(51,68),new(75,75));
        Facet(g,"#67B6FF","#2341E6",new(96,10),new(87,95),new(50,69),nose,new(87,95));
        using var crease = new Pen(Color.FromArgb(144,255,255,255),1.1f);
        g.DrawLine(crease, new PointF(50,69),nose);
        g.DrawLine(crease, new PointF(0,50),nose);
        g.Restore(state);
    }
    void Hero(Graphics g)
    {
        using var sky = new LinearGradientBrush(new PointF(0,0),new PointF(0,165),
            ColorOf("#F2F7FF"),Color.White);
        g.FillRectangle(sky,0,0,W,165);
        using var halo = new GraphicsPath();
        halo.AddEllipse(158,-120,454,292);
        using var glow = new PathGradientBrush(halo)
            {CenterColor=Color.FromArgb(210,207,229,255),SurroundColors=new[]{Color.FromArgb(0,216,234,255)}};
        g.FillPath(glow,halo);
        Plane(g);
        if (mark != null) g.DrawImage(mark,new Rectangle(24,15,22,22));
        Label(g,"GPTLaunch",54,25,14,Ink,true,"Segoe UI");
        Label(g,"ChatGPT",30,92,39,"#10203D",true,"Segoe UI");
        var dot = ColorOf(match switch {
            ProxyMatch.Match => "#19AE82",
            ProxyMatch.Missing or ProxyMatch.Different => "#ED991F",
            ProxyMatch.Inactive => "#4778F6",
            _ => Grey
        });
        Circle(g,Color.FromArgb(30,dot),39,135,7);
        Circle(g,dot,39,135,3.75f);
        Label(g,running ? "运行中" : client.Version.Length == 0 ? "等待启动" : "已安装",53,134,13,Muted);
        if (running || client.Version.Length != 0)
        {
            Circle(g,ColorOf("#ADBCCD"),105,135,1.5f);
            if (!running) Label(g,"v"+client.Version,116,134,13,Muted,false,"Segoe UI");
            else
            {
                string status = match switch {
                    ProxyMatch.Match => "启动代理匹配",
                    ProxyMatch.Missing => "未指定代理",
                    ProxyMatch.Different => "代理不一致",
                    ProxyMatch.Invalid => "地址无效",
                    _ => "无法确认代理"
                };
                Label(g,status,116,134,13,OfferRestart ? "#AC6200" : match == ProxyMatch.Match ? "#087B5F" : Muted);
            }
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var save = g.Save();
        Prepare(g,scale);
        Hero(g);
        Label(g,"代理地址",32,184,15,Ink,true);
        if (input.Focused) Stroke(g,"#E8F0FF",4,30.5f,205.5f,415,53,13);
        Stroke(g,input.Focused ? "#5384FC" : "#CED8E8",input.Focused ? 1.5f : 1,
            field.X+.5f,field.Y+.5f,field.Width-1,field.Height-1,11);
        using (var pen = Line("#72839F",1.5f))
        {
            g.DrawEllipse(pen,49,223,18,18);
            g.DrawEllipse(pen,54,223,8,18);
            g.DrawLine(pen,49,232,67,232);
        }
        string message = hint.Length > 0 ? hint : connections.Length > 0 && match != ProxyMatch.Different
            ? connections : match switch {
            ProxyMatch.Match => "ChatGPT 的启动参数与上方地址一致",
            ProxyMatch.Missing => "未发现启动代理参数，重启后可应用上方地址",
            ProxyMatch.Different => instance?.Proxy.Endpoint is { } old && old.Url.Length <= 35
                ? "当前启动代理    " + old.Url : "当前启动代理与上方地址不同",
            ProxyMatch.Invalid => "请输入有效的 HTTP 代理地址和端口",
            ProxyMatch.Unknown => "无法读取启动参数，可使用「检查实际连接」核对",
            _ => "支持 HTTP 代理或 Mixed 混合端口"
        };
        string color = tone < 0 ? "#C33B38" : tone > 0 ? "#078365" : Muted;
        if (tone != 0)
        {
            using var pen = Line(color,1.5f);
            g.DrawEllipse(pen,33,267,13,13);
            if (tone > 0) g.DrawLines(pen,[new PointF(36.5f,273.6f),new(38.8f,276),new(42.8f,271.5f)]);
            else {g.DrawLine(pen,39.5f,270,39.5f,274); Circle(g,ColorOf(color),39.5f,276.7f,.85f);}
        }
        Label(g,message,tone != 0 ? 53 : 33,273,12.5f,color);
        using (var edge = new Pen(ColorOf("#D8E1F1"),1/scale))
            g.DrawRectangle(edge,0,0,W-1/scale,H-1/scale);
        g.Restore(save);
        base.OnPaint(e);
    }
    static void Caption(Graphics g, Tap t, bool close)
    {
        if (t.Hot) Fill(g,ColorOf(close ? "#FFE2E5" : "#E0EBFC"),2,3,32,30,7);
        using var pen = Line(t.Hot && close ? "#D83149" : "#4C6283",1.55f);
        if (close) {g.DrawLine(pen,13,13,23,23);g.DrawLine(pen,13,23,23,13);}
        else g.DrawLine(pen,12,18,24,18);
    }
    void DrawTest(Graphics g)
    {
        var color = Busy ? Grey : test.Hot ? "#1746D8" : Blue;
        if (test.Hot && !Busy) Fill(g,ColorOf("#F0F5FF"),5,3,98,30,8);
        using var p = Line(color,1.55f);
        g.DrawArc(p,19,12,12,12,-47,294);
        g.DrawLines(p,[new PointF(26.4f,14.6f),new(30.6f,14.6f),new(30.6f,10.5f)]);
        Label(g,testing ? "检测中…" : "测试连接",41,17.6f,13.5f,color);
    }
    void DrawSwitch(Graphics g)
    {
        Label(g,"下次直接启动",2,16,14.5f,Ink,true);
        Label(g,"按住 Shift 打开启动器可修改设置",2,40,12.5f,Muted);
        Fill(g,ColorOf(prefs.Quick ? quick.Hot ? "#194BE3" : Blue : quick.Hot ? "#B4C1D8" : "#CFD8E7"),372,17,42,24,12);
        float x = prefs.Quick ? 402 : 384;
        Circle(g,Color.FromArgb(43,45,56,94),x,30,9.6f);
        Circle(g,Color.White,x,29,9.4f);
    }
    void DrawLaunch(Graphics g)
    {
        if (OfferRestart)
        {
            Fill(g,ColorOf(launch.Hot && !Busy ? "#DFEAFF" : "#F0F5FF"),4,4,156,52,12);
            Label(g,launching ? "正在返回…" : "返回 ChatGPT",82,29,14.5f, Busy ? Muted : "#2455C6",true,"Microsoft YaHei UI",true);
            return;
        }
        DrawPrimary(g,launch,412);
    }
    void DrawRestart(Graphics g) => DrawPrimary(g,restart,244);
    void DrawPrimary(Graphics g, Tap button, int width)
    {
        bool hot = button.Hot && !Busy;
        for (int n=0;n<4;n++) Fill(g,Color.FromArgb(12,50,92,246),4-n,9-n,width+2*n,50+2*n,12+n);
        using var path = Box(4,4,width,52,12);
        using var fill = new LinearGradientBrush(new PointF(4,0),new PointF(width+4,42),
            ColorOf(Busy ? "#92B0ED" : button.Pressed ? "#1449D8" : hot ? "#2266FF" : "#347AFF"),
            ColorOf(Busy ? "#809EE8" : button.Pressed ? "#233EC7" : hot ? "#1F40E5" : "#284FEE"));
        g.FillPath(fill,path);
        if (button == restart)
        {
            Label(g,restarting ? "正在重启…" : "使用代理重新启动",restarting ? 126 : 139,29,15.5f,"#FFFFFF",true,"Microsoft YaHei UI",true);
            if (!restarting)
            {
                using var line = Line("#FFFFFF",1.9f);
                g.DrawArc(line,51,22,15,15,-48,291);
                g.DrawLines(line,[new PointF(60,25),new(65,25),new(65,20)]);
            }
            return;
        }
        string text = launching ? "正在打开…" : running ? "返回 ChatGPT" : "启动 ChatGPT";
        Label(g,text,launching ? 210 : 196,29,16,"#FFFFFF",true,"Microsoft YaHei UI",true);
        if (!launching)
        {
            using var pen = Line("#FFFFFF",2);
            int x = hot ? 264 : 262;
            g.DrawLine(pen,x,30,x+16,30);
            g.DrawLines(pen,[new PointF(x+10,24),new(x+16,30),new(x+10,36)]);
        }
    }
}
