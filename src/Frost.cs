namespace DeskZones;

// The desktop layer is a child HWND, so top-level Mica cannot supply its backdrop.
// Only the wallpaper is sampled. Never capture other windows or rasterize the icons.
sealed class FrostPlate : Border
{
    internal Func<Rect, ImageBrush?>? Backdrop;
    internal Action? RefreshContrast;
    internal Action<bool>? DragHover;
    internal bool Classic;
    internal bool SoftWhite;
    internal SolidColorBrush? CaptionInk;
    SolidColorBrush? readingLayer;
    static readonly Color Veil=Color.FromRgb(16,18,26), Mist=Color.FromRgb(248,250,253);
    static readonly Color DarkInk=Color.FromRgb(7,19,33),LightInk=((SolidColorBrush)B(TitleContrast.Ink)).Color;

    // One foreground and one uniform material for the entire source. Neither
    // individual rows nor the crop beneath the header gets its own tint.
    internal void UpdateInk(ImageBrush? image,Color tint,double idle,bool clear,Color? custom)
    {
        if (CaptionInk==null) return;
        if (custom.HasValue && clear)
        {
            CaptionInk.Color=custom.Value;
            return;
        }
        var sample=TitleContrast.Sampler(image);
        // For a fixed foreground use the better contrasting side of the
        // luminance scale. Keep one bounded correction for the entire image.
        double luminance=custom.HasValue ? TitleContrast.Luminance(custom.Value) : 0;
        bool fixedDark=custom.HasValue && luminance<.179;
        double minLight=custom.HasValue ? (luminance+.05)*4.5-.05 : .25;
        double maxDark=custom.HasValue ? (luminance+.05)/4.5-.05 : SoftWhite ? .12 : .135;
        int bright=0,lighten=0,dim=0;
        for(int j=0;j<40;j++)
        for(int k=0;k<64;k++)
        {
            var c=sample((k+.5)/64,(j+.5)/40);
            if (!custom.HasValue && TitleContrast.Luminance(TitleContrast.Mix(c,tint,(1+idle)/2))>.20) bright++;
            if (clear) continue;
            var darkest=TitleContrast.Mix(c,tint,1);
            var brightest=TitleContrast.Mix(c,tint,idle);
            if (!custom.HasValue || fixedDark)
                while (lighten<192 && TitleContrast.Luminance(TitleContrast.Mix(darkest,Mist,lighten/255d))<minLight) lighten+=8;
            if (!fixedDark)
                while (dim<192 && TitleContrast.Luminance(TitleContrast.Mix(brightest,Veil,dim/255d))>maxDark) dim+=8;
        }
        bool dark=custom.HasValue ? fixedDark : !SoftWhite && bright>1280;
        // A manual colour is exact, including after a wallpaper refresh.
        CaptionInk.Color=custom ?? (dark ? DarkInk : LightInk);
        var color=dark ? Mist : Veil;
        color.A=(byte)(dark ? lighten : dim);
        if (readingLayer?.Color==color || readingLayer==null && color.A==0) return;
        readingLayer=color.A==0 ? null : new SolidColorBrush(color);
        readingLayer?.Freeze();
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        double radius = CornerRadius.TopLeft;
        var paper = rect.Width > 0 && rect.Height > 0 && !SystemParameters.HighContrast ? Backdrop?.Invoke(rect) : null;
        if (paper!=null && !Classic) dc.DrawRoundedRectangle(paper,null,rect,radius,radius);
        base.OnRender(dc);
        if (paper!=null && Classic) dc.DrawRoundedRectangle(paper,null,rect,radius,radius);
        if (readingLayer!=null && !SystemParameters.HighContrast)
            dc.DrawRoundedRectangle(readingLayer,null,rect,radius,radius);
    }
}

sealed class FrostImage
{
    internal readonly BitmapSource Source;
    readonly BitmapSource bitmap;
    readonly double aspect;
    readonly Stretch stretch;
    internal FrostImage(BitmapSource source, Stretch stretch = Stretch.UniformToFill)
    {
        this.stretch = stretch;
        Source = source;
        aspect = (double)source.PixelWidth / source.PixelHeight;
        double scale = Math.Min(1, 780d / Math.Max(source.PixelWidth, source.PixelHeight));
        int w = Math.Max(1, (int)Math.Round(source.PixelWidth * scale));
        int h = Math.Max(1, (int)Math.Round(source.PixelHeight * scale));
        var drawing = new DrawingVisual();
        drawing.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 14, KernelType = System.Windows.Media.Effects.KernelType.Gaussian };
        using (var dc = drawing.RenderOpen())
        {
            var brush = new ImageBrush(source) { ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0,0,w,h), TileMode = TileMode.FlipXY, Stretch = Stretch.Fill };
            dc.DrawRectangle(brush,null,new Rect(-18,-18,w+36,h+36));
        }
        var result = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        result.Render(drawing); result.Freeze(); bitmap = result;
    }
    // Fit to the zone itself, independent of the monitor, panel position and DPI.
    internal ImageBrush? FillZone(Rect bounds,bool glass,bool frosted) =>
        Slice(bounds,bounds,glass ? .97 : .26,glass && frosted);

    internal ImageBrush? Slice(Rect scene, Rect area, double opacity = .97, bool blurred = true)
    {
        if (scene.Width <= 0 || scene.Height <= 0 || area.Width <= 0 || area.Height <= 0) return null;
        double w = scene.Width, h = scene.Height;
        if (stretch != Stretch.Fill)
        {
            bool wider = w / h > aspect;
            if (wider == (stretch == Stretch.UniformToFill)) h = w / aspect; else w = h * aspect;
        }
        var image = new Rect(scene.X + (scene.Width - w)/2, scene.Y + (scene.Height - h)/2, w, h);
        var brush = new ImageBrush(blurred ? bitmap : Source)
        {
            Viewbox = new Rect((area.X - image.X) / w, (area.Y - image.Y) / h, area.Width/w, area.Height/h),
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill, Opacity = opacity
        };
        brush.Freeze(); return brush;
    }
}

sealed partial class Desktop
{
    FrostImage? panelFrost, desktopFrost;
    int wallpaperVersion;
    bool Frosted => Glass && !TransparentZones && prefs.Frosted && transparency;
    bool transparency = TransparencyEnabled();
    internal static bool TransparencyEnabled()
    {
        if (SystemParameters.HighContrast) return false;
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) is not 0; }
        catch { return true; }
    }
    FrostPlate ZonePlate(Zone z, DockPanel panel)
    {
        var plate = new FrostPlate { Child = panel, Background = B(ZonePaper(z)), CornerRadius = new(Glass ? 11 : 13),
            Classic = !Glass,UseLayoutRounding=true,SnapsToDevicePixels=true };
        if (SystemParameters.HighContrast || TransparentZones) return plate;
        plate.SoftWhite=Glass && prefs.SoftWhiteText;
        plate.Backdrop = bounds =>
        {
            if (!prefs.FollowDesktopWallpaper && !prefs.SpanZoneImage)
                return panelFrost?.FillZone(bounds,Glass,Frosted);
            if (Embedded || floating)
            {
                if (prefs.FollowDesktopWallpaper)
                    return Frosted ? desktopFrost?.Slice(wallpaperScene,Area(z)) : null;
                return panelFrost?.Slice(new Rect(0,0,W,H),Area(z),Glass ? .97 : .12,Frosted || !Glass);
            }
            if (!board.IsDescendantOf(content)) return null;
            var at = board.TranslatePoint(new Point(z.X,z.Y), content);
            if (Glass && !Frosted) return null; // Unblurred image is already behind the panel.
            return panelFrost?.Slice(new Rect(content.RenderSize),new Rect(at,Area(z).Size),Glass ? .97 : .12);
        };
        return plate;
    }
    Rect wallpaperScene;
    ImageBrush? BehindZone(Zone z)
    {
        if (Embedded || floating) return desktopFrost?.Slice(wallpaperScene,Area(z),1,false);
        if (!board.IsDescendantOf(content)) return null;
        var at=board.TranslatePoint(new Point(z.X,z.Y),content);
        return panelFrost?.Slice(new Rect(content.RenderSize),new Rect(at,Area(z).Size),1,false);
    }
    internal ImageBrush? MenuPaper(FrameworkElement element)
    {
        if (!element.IsLoaded || PresentationSource.FromVisual(element) == null) return null;
        var pt = element.PointToScreen(new Point());
        var end = element.PointToScreen(new Point(element.ActualWidth,element.ActualHeight));
        if (Embedded || floating)
        {
            var screen = DisplayTarget.Choose(DisplayTarget.Screens(), Embedded ? prefs.Monitor : "");
            var area = new Rect((pt.X-screen.X)/screen.Scale,(pt.Y-screen.Y)/screen.Scale,
                (end.X-pt.X)/screen.Scale,(end.Y-pt.Y)/screen.Scale);
            return prefs.FollowDesktopWallpaper ? desktopFrost?.Slice(wallpaperScene,area) : panelFrost?.Slice(new Rect(0,0,W,H),area);
        }
        if (!IsVisible || !content.IsLoaded)
        {
            var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)pt.X,(int)pt.Y)).Bounds;
            return panelFrost?.Slice(new Rect(screen.X,screen.Y,screen.Width,screen.Height),new Rect(pt,end));
        }
        return panelFrost?.Slice(new Rect(content.RenderSize),new Rect(content.PointFromScreen(pt),content.PointFromScreen(end)));
    }
    void WallpaperChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs args)
    {
        if (args.Category is Microsoft.Win32.UserPreferenceCategory.Desktop or Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Accessibility)
            Dispatcher.InvokeAsync(() => { if (!exiting && ready) { transparency = TransparencyEnabled(); RefreshWallpaper(); Draw(); } });
    }
    async void RefreshWallpaper()
    {
        int version = ++wallpaperVersion;
        desktopFrost = null;
        if (!(prefs.FollowDesktopWallpaper || TransparentZones) || !(Embedded || floating) || !Glass) return;
        try
        {
            var screen = DisplayTarget.Choose(DisplayTarget.Screens(), Embedded ? prefs.Monitor : "");
            var bounds = Forms.Screen.AllScreens.First(s => s.DeviceName == screen.Device).Bounds;
            var image = await Task.Run(() => WallpaperProvider.Load(bounds));
            if (version != wallpaperVersion || exiting || image == null || !(Embedded || floating)) return;
            var (source, stretch) = image.Value;
            wallpaperScene = new Rect((bounds.Left-screen.X)/screen.Scale,(bounds.Top-screen.Y)/screen.Scale,
                bounds.Width/screen.Scale,bounds.Height/screen.Scale);
            desktopFrost = new FrostImage(source,stretch);
            foreach (var b in zones.Values)
            {
                b.InvalidateVisual();
                if (b is FrostPlate plate) plate.RefreshContrast?.Invoke();
            }
        }
        catch (Exception) { /* Solid colour, unavailable files and unsupported modes retain the translucent base. */ }
    }
}
