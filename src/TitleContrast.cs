namespace DeskZones;

// Only sample cached wallpaper pixels, never the desktop or the rendered text itself.
static class TitleContrast
{
    const int Size=320;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,byte[]> maps=new();
    static byte[] Map(BitmapSource image)
    {
        var visual=new DrawingVisual();
        using (var dc=visual.RenderOpen()) dc.DrawImage(image,new Rect(0,0,Size,Size));
        var bitmap=new RenderTargetBitmap(Size,Size,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels=new byte[Size*Size*4];
        bitmap.CopyPixels(pixels,Size*4,0);
        return pixels;
    }

    internal static Color Mix(Color baseColor,Color top,double opacity)
    {
        double a=opacity*top.A/255;
        byte Channel(byte low,byte high)=>(byte)Math.Round(low+(high-low)*a);
        return Color.FromRgb(Channel(baseColor.R,top.R),Channel(baseColor.G,top.G),Channel(baseColor.B,top.B));
    }

    // Use the entire cached image so different crops produce the same foreground.
    internal static Func<double,double,Color> Sampler(ImageBrush? image)
    {
        var map=image?.ImageSource is BitmapSource src ? maps.GetValue(src,Map) : null;
        var fallback=SystemColors.DesktopColor;
        return (x,y)=>{
            if (map==null) return fallback;
            int u=(int)Math.Floor(x*Size);
            int v=(int)Math.Floor(y*Size);
            if (u<0 || v<0 || u>=Size || v>=Size) return fallback;
            int p=(v*Size+u)*4;
            return Color.FromRgb(map[p+2],map[p+1],map[p]);
        };
    }

    static readonly double[] linear=Enumerable.Range(0,256).Select(i=>{
        double v=i/255d;
        return v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
    }).ToArray();
    internal static double Luminance(Color color) =>
        .2126*linear[color.R]+.7152*linear[color.G]+.0722*linear[color.B];

    internal const string Ink="F0F4F8";
    internal static string Normalize(string? value)
    {
        var hex=(value ?? "").Trim();
        if (hex.StartsWith('#')) hex=hex[1..];
        return hex.Length==6 && hex.All(char.IsAsciiHexDigit) ? hex.ToUpperInvariant() : "";
    }

    internal static Color? Custom(string? value)
    {
        var hex=Normalize(value);
        if (hex=="" || SystemParameters.HighContrast) return null;
        return Color.FromRgb(Convert.ToByte(hex[..2],16),Convert.ToByte(hex[2..4],16),Convert.ToByte(hex[4..],16));
    }
    internal static readonly object FixedTabColor=new();

    internal static void Bind(FrostPlate plate,FrameworkElement header,bool clear,Func<ImageBrush?> behind,Color? custom=null)
    {
        var ink=plate.CaptionInk??=new SolidColorBrush(((SolidColorBrush)B(Ink)).Color);
        if (custom.HasValue) ink.Color=custom.Value;
        header.Loaded+=(_,_)=>{
            foreach (var t in Descendants<TextBlock>(header))
                if (t.Tag!=FixedTabColor) t.Foreground=ink;
        };
        if (plate.Classic || plate.Background is not SolidColorBrush tint) return;
        var idle=tint.Opacity;
        void Refresh()
        {
            if (!plate.IsLoaded || SystemParameters.HighContrast || plate.ActualWidth<=0 || plate.ActualHeight<=0) return;
            var paper=plate.Backdrop?.Invoke(new Rect(plate.RenderSize));
            plate.UpdateInk(paper ?? behind(),clear ? Colors.Transparent : tint.Color,idle,clear,custom);
        }
        plate.RefreshContrast+=Refresh;
        plate.Loaded+=(_,_)=>Refresh();
        plate.SizeChanged+=(_,_)=>Refresh();
    }
}
