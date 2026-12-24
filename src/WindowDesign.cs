using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace DeskZones;

static class Motion
{
    internal static bool Allowed { get; set; } = true;
    internal static bool SystemEnabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
#if DESKZONES_CHECKS
    internal static bool SimulateAnimations;
    internal static bool Enabled => Allowed && (SystemEnabled || SimulateAnimations);
#else
    internal static bool Enabled => Allowed && SystemEnabled;
#endif

    static DoubleAnimation Ease(double from,double to,int milliseconds) =>
        new(from,to,TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },
            FillBehavior=FillBehavior.Stop
        };

    // Animate only presentation properties. The HWND, hit targets and persisted
    // zone bounds are already in their final positions before the first frame.
    internal static void Enter(FrameworkElement element,double offset=6,int duration=165)
    {
        if (!Enabled) return;
        if (offset!=0 && (element.RenderTransform.IsFrozen && element.RenderTransform.Value.IsIdentity ||
            element.RenderTransform is TranslateTransform { X:0 }))
        {
            var shift=new TranslateTransform();
            element.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.YProperty,Ease(offset,0,duration));
        }
        element.BeginAnimation(UIElement.OpacityProperty,Ease(.35,(double)element.GetAnimationBaseValue(UIElement.OpacityProperty),duration));
    }

    internal static void SlideMarker(Border marker,double from)
    {
        if (!Enabled || from==0) return;
        var shift=new TranslateTransform();
        marker.RenderTransform=shift;
        shift.BeginAnimation(TranslateTransform.YProperty,Ease(from,0,180));
    }

    internal static void Toggle(CheckBox control)
    {
        if (control.Template.FindName("dot",control) is not System.Windows.Shapes.Ellipse dot) return;
        dot.Fill=B(control.IsChecked==true ? Palette.OnBlue : "FFFFFF");
        if (!Enabled) return;
        var shift=new TranslateTransform();
        dot.RenderTransform=shift;
        shift.BeginAnimation(TranslateTransform.XProperty,Ease(control.IsChecked==true ? -20 : 20,0,135));
    }
}

static class WindowDesign
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    internal static bool Cloak(Window window,bool hidden)
    {
        int value=hidden ? 1 : 0;
        return DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,13,ref value,sizeof(int))==0;
    }

    internal static void Finish(Window window)
    {
        if (SystemParameters.HighContrast) return;
        var hwnd=new WindowInteropHelper(window).Handle;
        if (hwnd==0) return;
        int dark=Palette.Night ? 1 : 0, rounded=2;
        DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
        DwmSetWindowAttribute(hwnd,33,ref rounded,sizeof(int));
    }

    // A vector version of the four panes in DeskZones.ico, sharp at any display scale.
    internal static FrameworkElement Mark(double size)
    {
        var mark=new Canvas { Width=32, Height=32 };
        void Pane(int x,int y,int width,int height,string color)
        {
            var block=Card(new Grid(),color,3);
            block.Width=width; block.Height=height;
            Canvas.SetLeft(block,x);Canvas.SetTop(block,y);mark.Children.Add(block);
        }
        Pane(2,2,12,16,"3CA6F5"); Pane(16,2,14,10,"176BCD");
        Pane(2,20,12,10,"2677DC"); Pane(16,14,14,16,"12B8AF");
        return new Viewbox { Width=size,Height=size,Child=mark };
    }

    internal static FrameworkElement Caption(Sheet window)
    {
        window.WindowStyle=WindowStyle.None;
        window.ResizeMode=ResizeMode.CanResize;
        WindowChrome.SetWindowChrome(window,new WindowChrome
        {
            CaptionHeight=42, ResizeBorderThickness=new(6), GlassFrameThickness=new(0),
            UseAeroCaptionButtons=false, CornerRadius=new(10)
        });
        window.SourceInitialized+=(_,_)=>Finish(window);
        var row=Row();
        WindowChrome.SetIsHitTestVisibleInChrome(row,true);
        Button Control(string symbol,string text,Action action,bool close=false)
        {
            var button=Btn("",action,"","00000000",Palette.Ink,0);
            var glyph=G(symbol,12,Palette.Ink);
            button.Content=glyph;
            button.Padding=button.Margin=new(0);
            button.Width=46;button.Height=36;button.MinHeight=0;
            button.ToolTip=L(text);
            System.Windows.Automation.AutomationProperties.SetName(button,L(text));
            button.MouseEnter+=(_,_)=>{ if (close) {glyph.Foreground=B(Palette.Night ? "FFAAA3" : "AE251B");} };
            button.MouseLeave+=(_,_)=>{button.Background=Brushes.Transparent;glyph.Foreground=B(Palette.Ink);};
            row.Children.Add(button);
            return button;
        }
        if (window.Owner==null) Control("\uE921","最小化",()=>SystemCommands.MinimizeWindow(window));
        var maximize=Control("\uE922","最大化 / 还原",()=>
        {
            if (window.WindowState==WindowState.Maximized) SystemCommands.RestoreWindow(window);
            else SystemCommands.MaximizeWindow(window);
        });
        Control("\uE8BB","关闭窗口",window.Close,true);
        row.Margin=new(0,0,6,0);
        window.StateChanged+=(_,_)=>
        {
            bool full=window.WindowState==WindowState.Maximized;
            ((TextBlock)maximize.Content).Text=full ? "\uE923" : "\uE922";
            window.Padding=full ? SystemParameters.WindowResizeBorderThickness : new(0);
        };
        return row;
    }
}
