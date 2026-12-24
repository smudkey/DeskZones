namespace DeskZones;

sealed partial class Desktop
{
    async Task MotionChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        var log=Path.Combine(root,"motion.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        static void Click(Sheet d,string label)
        {
            var button=Descendants<Button>(d).First(b=>b.IsVisible && b.IsEnabled && Name(b)==label);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task<Sheet> Open(Action action)
        {
            _=Dispatcher.BeginInvoke(action);
            for(int i=0;i<80;i++)
            {
                if (Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w=>w.IsVisible) is Sheet d)
                { await Task.Delay(280);return d; }
                await Task.Delay(45);
            }
            throw new IOException("Missing sample dialog");
        }
        Check(demo && shot && !Guard.Same(paths.Desktop,Paths.Local().Desktop),"only sandbox settings");
        Check(Motion.Enabled==Motion.SystemEnabled,"default respects Windows animation preference");
        Motion.SimulateAnimations=true;
        var window=await Open(DesktopIconSettings);
        var hub=currentSettings!;
        var view=(FrameworkElement)window.Content;
        var frames=new List<(BitmapSource Frame,int Ms)>();
        void Sample(int ms)
        {
            var image=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            image.Render(view);image.Freeze();
            frames.Add((image,ms));
        }
        File.AppendAllText(log,$"sample animation={Motion.Enabled} system animation={Motion.SystemEnabled} highContrast={SystemParameters.HighContrast} remote={SystemParameters.IsRemoteSession}\n");
        if (Motion.Enabled) Sample(950);
        foreach (var (label,id) in new[]{("分区与标签","zones"),("主题与背景","theme"),("通用","general")})
        {
            Click(window,label);
            Check(hub.Body.Parent is DockPanel incoming && incoming.HasAnimatedProperties,"page transition started: "+id);
            if(Motion.Enabled)
            {
                var elapsed=Stopwatch.StartNew();
                for(int i=0;i<9 && elapsed.ElapsedMilliseconds<180;i++)
                {
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);
                    Sample(35);
                    await Task.Delay(18);
                }
            }
            await Task.Delay(240);
            Check(hub.Page==id && hub.Body.IsVisible && hub.Body.Parent is DockPanel pane && Math.Abs(pane.Opacity-1)<.001 &&
                Math.Abs(pane.RenderTransform.Value.OffsetY)<.01,"navigation settles: "+id);
            if (Motion.Enabled) Sample(1150);
        }
        if (frames.Count>0)
        {
            int seq=0;
            foreach(var (frame,ms) in frames)
            {
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(frame));
                using var output=File.Create(Path.Combine(root,$"motion-{seq++:00}-{ms}.png"));
                enc.Save(output);
            }
            frames.Clear();
        }
        void Animate(bool on)
        {
            var toggle=Descendants<CheckBox>(window).Single(c=>Name(c)=="界面动画");
            toggle.IsChecked=on;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Animate(false);
        Click(window,"当前布局");await Task.Delay(45);
        Check(!Motion.Enabled && !store.Load<Prefs>("prefs")!.Animations && hub.Page=="layout" &&
            hub.Body.Parent is DockPanel still && !still.HasAnimatedProperties,"disable effects persists; map opens layout immediately");
        Click(window,"通用"); await Task.Delay(70); Animate(true);
        Check(Motion.Allowed && store.Load<Prefs>("prefs")!.Animations,"motion preference restored");
        foreach (var page in new[]{"分区与标签","归档与恢复","桌面图标","通用"})
        {
            Click(window,page); await Task.Delay(45);
        }
        await Task.Delay(270);
        Check(hub.Page=="general" && hub.Body.IsVisible,"rapid navigation lands on requested page");
        if (!SystemParameters.HighContrast)
        {
            Click(window,"最大化 / 还原");await Task.Delay(320);
            Check(window.WindowState==WindowState.Maximized,"maximize custom caption");
            Click(window,"最大化 / 还原");await Task.Delay(360);
            Check(window.WindowState==WindowState.Normal && Math.Abs(window.Width-1000)<2,"restore original window dimensions");
            Click(window,"关闭窗口");
        }
        else window.Close();
        await Task.Delay(190);
        Check(!window.IsVisible && currentSettings==null,"close releases settings owner");
        var z=layout.Zones.Single(z=>z.Id=="inbox");
        var area=Area(z);
        Fold(z);await Task.Delay(60);Fold(z);
        var host=(DockPanel)zones[z.Id].Child;
        Check(host.Children[host.Children.Count-1].HasAnimatedProperties,"zone content animates independently of native bounds");
        await Task.Delay(280);
        Check(!z.Closed && Area(z)==area && zones[z.Id].Opacity==1,"quick fold reversal preserves geometry and opacity");
        var search=await Open(Search);
        search.Width=675;search.Height=535;
        await Task.Delay(400);
        Check(Descendants<Button>(search.Actions).Where(b=>b.IsVisible).All(b=>
            b.TranslatePoint(new Point(b.ActualWidth,b.ActualHeight),search) is Point p &&
            p.X<=search.ActualWidth && p.Y<=search.ActualHeight),"narrow search actions stay in window");
        Capture((FrameworkElement)search.Content,"search-narrow");
        search.Close();
        Motion.SimulateAnimations=false;
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
