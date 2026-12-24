namespace DeskZones;

sealed partial class Desktop
{
    async Task JournalContrastChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"journal-contrast.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        var now=DateTime.UtcNow;
        journal.Write(new Memo("a","核对项目预算表",false,now,Due:DateTime.Today));
        journal.Write(new Memo("b","确认交付时间",false,now,Due:DateTime.Today.AddDays(-1)));
        journal.Write(new Memo("c","整理本周会议记录",false,now,Done:true));
        journal.Write(new Memo("d","kk",false,now,Done:true));
        journal.Write(new Memo("e","ff",false,now,Done:true));
        journal.Write(new Memo("f","评审要点\n确认封面和附件",true,now,Pinned:true));
        var z=new Zone { Id="journal-zone",Name="待办与速记",X=18,Y=24,Width=340,Height=356 };
        layout.Zones=[z];layout.ManualPosition=true;
        prefs.TransparentZones=true;prefs.HoverHeaders=false;
        static BitmapSource Swatch(string key)
        {
            var v=new DrawingVisual();
            using (var dc=v.RenderOpen()) dc.DrawRectangle(B(key),null,new Rect(0,0,320,180));
            var bitmap=new RenderTargetBitmap(320,180,96,96,PixelFormats.Pbgra32);
            bitmap.Render(v);bitmap.Freeze();return bitmap;
        }
        TextBlock Text(string value)=>Descendants<TextBlock>(zones[z.Id]).First(t=>t.Text==value);
        async Task Sample(string name,string background)
        {
            SetBackground(Swatch(background));Draw();await Task.Delay(250);
            var host=(FrostPlate)zones[z.Id];
            Check(host.Backdrop==null && ((SolidColorBrush)host.Background).Color.A<=1,name+" keeps the zone transparent");
            var view=new Border {Width=z.Width,Height=z.Height,Background=B(background)};
            view.Child=new Border {Background=new VisualBrush(host)};
            view.Measure(new Size(z.Width,z.Height));view.Arrange(new Rect(0,0,z.Width,z.Height));
            Capture(view,name);
            var labels=z.NotesPage ? new[]{"评审要点","确认封面和附件","快速记事","记录库"} :
                new[]{"已完成 3/5","核对项目预算表","确认交付时间","今天","整理本周会议记录","kk","ff","记录库","新建待办","\uE73E","\uE712"};
            double bg=TitleContrast.Luminance(((SolidColorBrush)B(background)).Color);
            var body=(Grid)((DockPanel)host.Child).Children[^1];
            foreach(var value in labels)
            {
                var t=Descendants<TextBlock>(body).First(b=>b.Text==value);
                double ink=TitleContrast.Luminance(((SolidColorBrush)t.Foreground).Color);
                double ratio=(Math.Max(bg,ink)+.05)/(Math.Min(bg,ink)+.05);
                Check(t.Opacity==1 && t.ActualHeight>0 && ratio>=4.5,$"{name} {value} {ratio:F2}:1");
            }
            if (!z.NotesPage) Check(Text("ff").TextDecorations.Count==0,name+" short completed labels not struck through");
        }
        await Sample("tasks-light","9ABBD5");
        await Sample("tasks-dark","162842");
        z.NotesPage=true;await Sample("notes-light","9ABBD5");
        z.NotesPage=false;
        var split=new DrawingVisual();
        using (var dc=split.RenderOpen())
        {
            dc.DrawRectangle(B("9ABBD5"),null,new Rect(0,0,160,180));
            dc.DrawRectangle(B("162842"),null,new Rect(160,0,160,180));
        }
        var paper=new RenderTargetBitmap(320,180,96,96,PixelFormats.Pbgra32);
        paper.Render(split);paper.Freeze();SetBackground(paper);Draw();await Task.Delay(220);
        var plate=(FrostPlate)zones[z.Id];
        var before=((SolidColorBrush)Text("kk").Foreground).Color;
        z.X=W-z.Width-20;Canvas.SetLeft(plate,z.X);plate.RefreshContrast?.Invoke();
        Check(((SolidColorBrush)Text("kk").Foreground).Color==before && Text("kk").Foreground==Text("待办").Foreground,
            "moving a transparent zone keeps task and heading ink together");
        Embed();await Task.Delay(250);
        Check(Embedded && shell!.At(z.Id,Area(z)),"transparent journal embedded on native desktop");
        // Supply deterministic cached wallpapers to the native host, without changing Windows.
        ++wallpaperVersion;
        wallpaperScene=new Rect(0,0,W,H);
        var native=(FrostPlate)zones[z.Id];
        foreach (var color in new[]{"9ABBD5","162842"})
        {
            desktopFrost=new FrostImage(Swatch(color),Stretch.Fill);
            native.RefreshContrast?.Invoke();
            Check((((SolidColorBrush)Text("ff").Foreground).Color.G<100)==(color=="9ABBD5") && native.Backdrop==null,
                "native wallpaper refresh keeps transparent text readable "+color);
        }
        for(int i=0;i<16;i++) journal.Write(new Memo("scroll"+i,"补充待办"+i,false,now.AddSeconds(i)));
        var rows=new DrawingVisual();
        using (var dc=rows.RenderOpen())
        {
            dc.DrawRectangle(B("9ABBD5"),null,new Rect(0,0,320,90));
            dc.DrawRectangle(B("162842"),null,new Rect(0,90,320,90));
        }
        var striped=new RenderTargetBitmap(320,180,96,96,PixelFormats.Pbgra32);
        striped.Render(rows);striped.Freeze();
        desktopFrost=new FrostImage(striped,Stretch.Fill);wallpaperScene=Area(z);
        Draw();await Task.Delay(240);
        var viewer=Descendants<ScrollViewer>(zones[z.Id]).Single();
        var moving=Descendants<TextBlock>(viewer).First(t=>t.Text.StartsWith("补充待办") &&
            t.TranslatePoint(new Point(),zones[z.Id]).Y>z.Height*.6);
        var ink=((SolidColorBrush)moving.Foreground).Color;
        viewer.ScrollToVerticalOffset(moving.TranslatePoint(new Point(),viewer).Y-12);
        await Task.Delay(180);
        Check(viewer.VerticalOffset>0 && ((SolidColorBrush)moving.Foreground).Color==ink && moving.Foreground==Text("待办").Foreground,
            "scrolling across contrasting parts of the wallpaper preserves heading and task ink");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
