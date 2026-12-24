namespace DeskZones;

sealed partial class Desktop
{
    readonly bool previewOnly;
    enum PreviewChoice { Discard, Edit, Apply }

    // A render-only desktop has its own layout, preferences, surfaces and caches.
    // It never starts the tray, icon recovery, file watchers or persistence timers.
    Desktop(Desktop live,Prefs draft)
    {
        previewOnly=true;
        paths=live.paths;store=live.store;archive=live.archive;journal=live.journal;
        prefs=draft;demo=live.demo;shot=live.shot;
        layout=CopyLayout(live.layout);layout.Hidden=false;
        desktop=live.desktop;
        foreach (var pair in live.catalog) catalog[pair.Key]=pair.Value;
        foreach (var pair in live.errors) errors[pair.Key]=pair.Value;
        originalsPaused=live.originalsPaused;iconFailed=live.iconFailed;
        note=new Border();undoLink=new Button();
    }

    void RenderPreview(Desktop live,BitmapSource image)
    {
        shell=new ShellLayer(prefs.Monitor);
        SetBackground(image);
        RefreshWallpaper();
        if (!live.Embedded) ArrangeNative();
        else if (live.prefs.Compact!=prefs.Compact || live.prefs.GlassZones!=prefs.GlassZones ||
            live.prefs.TransparentZones!=prefs.TransparentZones || live.IconSize!=IconSize || live.LabelSize!=LabelSize)
            ArrangeAfterEdit();
        foreach(var z in ResolveLayout(layout.Zones.Where(ActiveZone).ToList()))
        {
            var state=StateOf(z,DisplayItems(z));
            drawn[z.Id]=state;
            DrawZone(z,state);
        }
        Guard.Check(shell.Count>0 && shell.Valid,L("未找到可用的桌面分区。"));
    }

    sealed class PreviewBar : Window
    {
        internal PreviewChoice Choice;
        internal readonly Desktop Sample;
        internal PreviewBar(Desktop sample,bool wallpaper,bool canApply)
        {
            Sample=sample;
            Title=L("桌面预览");
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            Topmost=true; ShowInTaskbar=true;SizeToContent=SizeToContent.WidthAndHeight;
            WindowStartupLocation=WindowStartupLocation.Manual;
            FontFamily=DefaultTitleFont;UseLayoutRounding=true;
            var screen=DisplayTarget.Choose(DisplayTarget.Screens(),sample.prefs.Monitor);
            Left=screen.X/screen.Scale+24;Top=screen.Y/screen.Scale+24;
            var heading=T(Title,15,Palette.Ink,true);
            var subtitle=T(!canApply ? L("当前外观") : wallpaper ? L("应用后才会更换 Windows 壁纸") : L("未保存 · 按 Esc 撤销"),12,Palette.Muted);
            var text=Col(heading,subtitle);text.Margin=new(10,0,20,0);
            void Finish(PreviewChoice choice) { Choice=choice;Close(); }
            var edit=Btn(L("继续调整"),()=>Finish(PreviewChoice.Edit));
            var discard=Btn(L("撤销更改"),()=>Finish(PreviewChoice.Discard));
            discard.Visibility=canApply ? Visibility.Visible : Visibility.Collapsed;
            var apply=MainBtn(L("应用分区外观"),()=>Finish(PreviewChoice.Apply));
            apply.IsEnabled=canApply;
            var strip=Row(WindowDesign.Mark(25),text,edit,discard,apply);
            var face=Card(strip,Palette.Chrome,0,12);
            Content=face;
            SourceInitialized+=(_,_)=>WindowDesign.Finish(this);
            MouseLeftButtonDown+=(_,e)=>{ if(e.LeftButton==MouseButtonState.Pressed) DragMove(); };
            PreviewKeyDown+=(_,e)=>{ if(e.Key==Key.Escape) { e.Handled=true; Close(); } };
            Loaded+=(_,_)=>{
                var candidates=new[] {new Point(20,20),new Point(20,sample.H-ActualHeight-20),
                    new Point(sample.W-ActualWidth-20,20),new Point(sample.W-ActualWidth-20,sample.H-ActualHeight-20)};
                var at=candidates.MinBy(p=>sample.layout.Zones.Count(z=>sample.zones.ContainsKey(z.Id) &&
                    new Rect(p,RenderSize).IntersectsWith(Area(z))));
                Left=screen.X/screen.Scale+Math.Max(0,at.X);
                Top=screen.Y/screen.Scale+Math.Max(0,at.Y);
            };
        }
    }

    PreviewChoice PreviewDesktop(Sheet editor,Prefs draft,BitmapSource image,bool wallpaper,bool canApply)
    {
        Guard.Check(!hold && !movingZone && !exiting,L("请在文件操作结束后重试"));
        var sample=new Desktop(this,draft);
        var originals=zones.Values.Select(b=>(b,b.Opacity)).ToArray();
        var hidden=new List<(Window Window,WindowState State,bool Cloaked)>();
        hold=true;
        try
        {
            sample.RenderPreview(this,image);
            var strip=new PreviewBar(sample,wallpaper,canApply);
            foreach(var (b,_) in originals) b.Opacity=0;
            foreach(var w in new Window[]{editor,this})
            {
                if (!w.IsVisible || w.WindowState==WindowState.Minimized) continue;
                bool cloaked=WindowDesign.Cloak(w,true);
                hidden.Add((w,w.WindowState,cloaked));
                if (!cloaked) w.WindowState=WindowState.Minimized;
            }
            var check=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            check.Tick+=(_,_)=>{
                if (exiting || !editor.IsVisible || sample.shell?.Valid!=true) strip.Close();
            };
            check.Start();
            try { strip.ShowDialog(); }
            finally { check.Stop(); }
            return strip.Choice;
        }
        finally
        {
            hold=false;
            foreach(var (b,opacity) in originals) b.Opacity=opacity;
            foreach(var (w,state,cloaked) in hidden.AsEnumerable().Reverse())
                if (cloaked) WindowDesign.Cloak(w,false); else w.WindowState=state;
            sample.exiting=true;
            sample.shell?.Dispose();sample.shell=null;
            sample.tray.Dispose();sample.Close();
            if (!exiting && editor.IsVisible) editor.Activate();
            if (dirty && !exiting) Schedule(true);
        }
    }
}
