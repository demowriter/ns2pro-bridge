using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NS2Pro;

// Draw the physical state, independently of any remapping used by the game.
sealed class PadArt : FrameworkElement
{
    static readonly Typeface face=new(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    static Color ColorOf(string hex)=>(Color)ColorConverter.ConvertFromString("#"+hex);
    static readonly Dictionary<string,SolidColorBrush> palette=new();
    static SolidColorBrush Paint(string c)
    {
        if(!palette.TryGetValue(c,out var brush))
        {brush=new SolidColorBrush(ColorOf(c));brush.Freeze();palette[c]=brush;}
        return brush;
    }
    static Brush Fade(string a,string b) => new LinearGradientBrush(ColorOf(a),ColorOf(b),90);
    static readonly Dictionary<string,Geometry> shapes=new();
    static Geometry Shape(string p)
    {
        if(!shapes.TryGetValue(p,out var g)){g=Geometry.Parse(p); g.Freeze();shapes[p]=g;}
        return g;
    }
    static readonly DashStyle deadDash=new([2.5,2.5],0);
    static PadArt(){deadDash.Freeze();}

    public Frame Current=Frame.Neutral;
    public bool Connected;
    public int LeftDeadzone=5;
    public int RightDeadzone=5;
    public bool LightTheme;
    public event Action<bool>? BackKeyClicked;

    int hoverPaddle; // 0 none, 1 GL, 2 GR
    double lastScale=1,lastOx,lastOy;
    static readonly Rect GlRect=new(146,200,46,24);
    static readonly Rect GrRect=new(208,200,46,24);

    public void Set(Frame f,bool on)
    {
        if(Current.Raw==f.Raw && (Current.Left-f.Left).Length()<.018 && (Current.Right-f.Right).Length()<.018 && on==Connected)return;
        Current=f;Connected=on;InvalidateVisual();
    }
    public void SetDeadzone(int leftPercent,int rightPercent)
    {
        leftPercent=Math.Clamp(leftPercent,0,30);
        rightPercent=Math.Clamp(rightPercent,0,30);
        if(LeftDeadzone==leftPercent && RightDeadzone==rightPercent)return;
        LeftDeadzone=leftPercent;RightDeadzone=rightPercent;InvalidateVisual();
    }
    public void SetTheme(bool light)
    {
        if(LightTheme==light)return;
        LightTheme=light;InvalidateVisual();
    }

    int HitPaddle(Point p)
    {
        if(lastScale<=0)return 0;
        var pt=new Point((p.X-lastOx)/lastScale,(p.Y-lastOy)/lastScale);
        if(GlRect.Contains(pt))return 1;
        if(GrRect.Contains(pt))return 2;
        return 0;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit=HitPaddle(e.GetPosition(this));
        if(hit!=hoverPaddle)
        {
            hoverPaddle=hit;
            Cursor=hit!=0?Cursors.Hand:Cursors.Arrow;
            InvalidateVisual();
        }
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if(hoverPaddle!=0){hoverPaddle=0;Cursor=Cursors.Arrow;InvalidateVisual();}
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        int hit=HitPaddle(e.GetPosition(this));
        if(hit!=0)BackKeyClicked?.Invoke(hit==1);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double z=Math.Min(ActualWidth/400,ActualHeight/255);
        double ox=(ActualWidth-400*z)/2, oy=(ActualHeight-255*z)/2;
        lastScale=z;lastOx=ox;lastOy=oy;
        dc.PushTransform(new TranslateTransform(ox,oy));
        dc.PushTransform(new ScaleTransform(z,z));
        if(!Connected)dc.PushOpacity(0.76);

        const string blue="56D8FF", red="FF725C", white="F3F8FF", off="0E1522", shine="637388";
        string accentBlue=LightTheme?"0EA5E9":blue;
        string accentRed=LightTheme?"F43F5E":red;
        bool Down(Key k)=>Current.Down(k);
        Pen pen(string c,double n=1)=>new(Paint(c),n);
        void path(string p,Brush fill,string? line=null,double w=1)=>dc.DrawGeometry(fill,line==null?null:pen(line,w),Shape(p));
        void circle(double x,double y,double r,Brush fill,string? c=null,double w=1)=>
            dc.DrawEllipse(fill,c==null?null:pen(c,w),new Point(x,y),r,r);
        void glow(double x,double y,double r,string hex)
        {
            var c=ColorOf(hex);
            byte a=LightTheme?(byte)85:(byte)115;
            var brush=new RadialGradientBrush(Color.FromArgb(a,c.R,c.G,c.B),Color.FromArgb(0,c.R,c.G,c.B));
            dc.DrawEllipse(brush,null,new Point(x,y),r,r);
        }
        void text(string s,double x,double y,double size,string col)
        {
            var fmt=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,size,Paint(col),1.25);
            dc.DrawText(fmt,new Point(x-fmt.Width/2,y-fmt.Height/2));
        }
        void pill(Key key,string s,double x,double y,double w,double h,string accent,bool hover=false)
        {
            bool lit=Down(key);
            if(lit)glow(x,y,w*0.68,accent);
            var fill=lit?Paint(accent):Paint(LightTheme?(hover?"3F3F46":"27272A"):(hover?"2B2B33":"1E1E24"));
            var stroke=lit?accent:hover?accent:(LightTheme?"52525B":"464652");
            dc.DrawRoundedRectangle(fill,pen(stroke,lit||hover?1.5:1.15),new Rect(x-w/2,y-h/2,w,h),h/2,h/2);
            text(s,x,y-.25,11,lit?(LightTheme?white:off):hover?white:"D4D4D8");
        }
        void faceKey(Key k,string label,double x,double y)
        {
            bool lit=Down(k);
            if(lit)glow(x,y,21,accentRed);
            circle(x,y+1.2,13.6,Paint("090D16"));
            circle(x,y,12.3,lit?Paint(accentRed):Fade("3F424D","202229"),lit?white:shine,lit?1.3:1);
            text(label,x,y-.6,14,lit?(LightTheme?white:off):white);
        }
        void control(Key k,string label,double x,double y,double r)
        {
            bool lit=Down(k);
            if(lit)glow(x,y,r+8,accentBlue);
            circle(x,y,r+1.7,Paint("0B0F1A"));
            circle(x,y,r,lit?Paint(accentBlue):Fade("424550","22242B"),lit?white:shine);
            text(label,x,y-.5,12,lit?(LightTheme?white:off):white);
        }
        void stick(Key k,double x,double y,Vector2 v,string accent,int deadzone)
        {
            bool lit=Down(k);
            bool active=v.Length()>0.001f;
            circle(x,y,33.2,Fade("111217","3E404A"),"1C1D24",2);
            circle(x,y,29.8,Paint("0C0D12"),active||lit?accent:"3F424E",active||lit?1.8:1.3);
            double cx=x+v.X*9.5, cy=y-v.Y*9.5;
            if(lit)glow(cx,cy,32,accent);
            circle(cx,cy+2.2,24.4,Paint("06070B"));
            circle(cx,cy,24.0,lit?Paint(accent):Fade("4C4F59","23252C"),lit?white:"686B78",1.1);
            circle(cx,cy,20.5,lit?Paint(accent):Fade("202229","343740"),lit?white:"181920",1.3);
            circle(cx,cy,17.8,Paint("00000000"),"494D5A",.65);
            if(deadzone>0)
            {
                double dr=Math.Clamp(3.5+17.5*(deadzone/30.0),4.5,21.0);
                var ac=ColorOf(accent);
                var dBrush=new SolidColorBrush(Color.FromArgb(24,ac.R,ac.G,ac.B));
                var dPen=new Pen(new SolidColorBrush(Color.FromArgb(165,ac.R,ac.G,ac.B)),1.15){DashStyle=deadDash};
                dc.DrawEllipse(dBrush,dPen,new Point(x,y),dr,dr);
            }
            if(active)
            {
                var ac=ColorOf(accent);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(185,ac.R,ac.G,ac.B)),1.3),new Point(x,y),new Point(cx,cy));
                circle(cx,cy,2.7,Paint(accent));
            }
        }

        // Subtle stage glow / ambient shadow behind controller
        if(LightTheme)
        {
            var shadow=new RadialGradientBrush(Color.FromArgb(52,24,24,27),Color.FromArgb(0,24,24,27));
            dc.DrawEllipse(shadow,null,new Point(200,148),178,95);
        }
        else if(Connected)
        {
            var stage=new RadialGradientBrush(Color.FromArgb(36,250,250,250),Color.FromArgb(0,15,15,18));
            dc.DrawEllipse(stage,null,new Point(200,126),184,104);
        }

        pill(Key.ZL,"ZL",93,14,51,20,accentBlue);pill(Key.ZR,"ZR",307,14,51,20,accentRed);
        path("M50,63 C54,32 78,27 116,29 L128,47 Z",Down(Key.L)?Paint(accentBlue):Fade("8A8D99","5A5D69"));
        path("M350,63 C346,32 322,27 284,29 L272,47 Z",Down(Key.R)?Paint(accentRed):Fade("8A8D99","5A5D69"));
        const string body="M68,47 C79,40 94,36 109,36 Q127,36 141,42 L259,42 Q273,36 291,36 C315,36 337,45 346,62 C362,88 379,141 386,196 C394,252 347,258 326,229 L286,183 Q280,176 268,176 L132,176 Q120,176 114,183 L74,229 C53,258 6,252 14,196 C21,141 38,88 54,62 Q59,53 68,47 Z";
        dc.PushTransform(new TranslateTransform(0,6));path(body,Paint(LightTheme?"4518181B":"AA050608"));dc.Pop();
        path(body,Fade("4C4F59","1F2128"),"787C8A",1.35);
        path("M61,72 Q77,53 112,44 L139,46 L261,46 L288,44 Q323,53 339,72 L310,166 Q307,179 284,174 L116,174 Q93,179 90,166 Z",Fade("3D404A","262830"),"1E2028");
        text("L",88,39,10,Down(Key.L)?(LightTheme?white:off):white);
        text("R",312,39,10,Down(Key.R)?(LightTheme?white:off):white);
        stick(Key.LS,95,91,Current.Left,accentBlue,LeftDeadzone);
        stick(Key.RS,247,136,Current.Right,accentRed,RightDeadzone);
        faceKey(Key.X,"X",305,64);faceKey(Key.A,"A",332,91);
        faceKey(Key.B,"B",305,118);faceKey(Key.Y,"Y",278,91);
        dc.PushTransform(new TranslateTransform(151,136));
        path("M-9,-26 L9,-26 L9,-9 L26,-9 L26,9 L9,9 L9,26 L-9,26 L-9,9 L-26,9 L-26,-9 L-9,-9 Z",Fade("333640","1B1D24"),"101117",2.8);
        foreach(var (rot,k) in new[]{(0,Key.Up),(90,Key.Right),(180,Key.Down),(270,Key.Left)})
        {
            dc.PushTransform(new RotateTransform(rot));
            if(Down(k))
            {
                glow(0,-16,15,accentBlue);
                dc.DrawRoundedRectangle(Paint(accentBlue),null,new Rect(-7,-24,14,15),2.5,2.5);
            }
            path("M0,-20 L5,-13 L-5,-13 Z",Paint(Down(k)?(LightTheme?white:off):"757885"));
            dc.Pop();
        }
        dc.Pop();
        control(Key.Minus,"−",148,66,8);control(Key.Plus,"+",252,66,8);
        control(Key.Shot,"▪",173,89,7.7);
        circle(227,89,11,Paint(Down(Key.Home)?accentBlue:"A1A5B2"));
        control(Key.Home,"⌂",227,89,8.5);
        control(Key.Chat,"C",200,116,9.5);
        for(int i=0;i<4;i++)
        {
            bool led=i==0&&Connected;
            string ledHex=LightTheme?"22C55E":"34D399";
            if(led)glow(188+i*8,155,7,ledHex);
            circle(188+i*8,155,2.3,Paint(led?ledHex:"13151B"));
        }
        pill(Key.GL,"GL",169,212,46,24,accentBlue,hoverPaddle==1);
        pill(Key.GR,"GR",231,212,46,24,accentRed,hoverPaddle==2);

        if(!Connected)dc.Pop();
        dc.Pop();dc.Pop();
    }
    public static void IconFile(string file)
    {
        var v=new DrawingVisual();
        using(var d=v.RenderOpen())
        {
            d.DrawRoundedRectangle(Paint("15263B"),null,new Rect(0,0,64,64),15,15);
            d.DrawGeometry(Paint("F0F8FF"),null,Shape("M23,17 L41,17 Q52,17 55,30 L59,44 C61,53 52,55 47,49 L40,41 L24,41 L17,49 C12,55 3,53 5,44 L9,30 Q12,17 23,17"));
            d.DrawRoundedRectangle(Paint("1381CD"),null,new Rect(14,27,14,4),1.5,1.5);
            d.DrawRoundedRectangle(Paint("1381CD"),null,new Rect(19,22,4,14),1.5,1.5);
            d.DrawEllipse(Paint("FD664E"),null,new(40,32),3.4,3.4);d.DrawEllipse(Paint("FD664E"),null,new(47,25),3.4,3.4);
        }
        var bitmap=new RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
        bitmap.Render(v);
        using var png=new MemoryStream();
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(png);
        byte[] data=png.ToArray();
        using var ico=new BinaryWriter(File.Create(file));
        ico.Write((short)0);ico.Write((short)1);ico.Write((short)1);
        ico.Write((byte)64);ico.Write((byte)64);ico.Write((byte)0);ico.Write((byte)0);
        ico.Write((short)1);ico.Write((short)32);ico.Write(data.Length);ico.Write(22);ico.Write(data);
    }
}
