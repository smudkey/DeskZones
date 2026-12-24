namespace DeskZones;

sealed partial class Desktop
{
    async Task FoldedInkChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!shot || !demo || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"folded-ink.txt");
        bool passed=true;
        void Check(bool ok,string label)
        {
            passed &= ok;
            File.AppendAllText(log,(ok?"PASS ":"FAIL ")+label+Environment.NewLine);
        }
        Zone RowZone(int index,string name)=>new() { Name=name,X=16,Y=14+52*index,Width=392,Height=210,Closed=true };
        var time=RowZone(2,"日历与时间");time.Id=CalendarId;
        var tabs=RowZone(3,"1.2");tabs.Root=paths.Desktop;
        tabs.Tabs.Add(new("1.3",root));tabs.Tabs.Add(new("1.4",root));
        layout.Zones=[RowZone(0,"收件区"),RowZone(1,"程序与脚本"),time,tabs];
        layout.ManualPosition=true;
        prefs.GlassZones=true;prefs.Frosted=true;prefs.TransparentZones=false;
        prefs.SpanZoneImage=prefs.FollowDesktopWallpaper=false;
        int height=226;
        RenderTargetBitmap Render()
        {
            var visual=new DrawingVisual();
            using (var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(B("91B6D1"),null,new Rect(0,0,424,height));
                foreach (var z in layout.Zones)
                    dc.DrawRectangle(new VisualBrush(zones[z.Id]),null,Area(z));
            }
            var image=new RenderTargetBitmap(424,height,96,96,PixelFormats.Pbgra32);
            image.Render(visual);
            return image;
        }
        void Snapshot(string name)
        {
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(Render()));
            using var file=File.Create(Path.Combine(root,name+".png"));
            enc.Save(file);
        }
        static double Light(byte r,byte g,byte b)
        {
            static double Linear(double v)=>v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
            return .2126*Linear(r/255d)+.7152*Linear(g/255d)+.0722*Linear(b/255d);
        }
        async Task Sample(string name,string picture,int strength)
        {
            prefs.GlassStrength=strength;SetBackground(Wallpaper(picture,1152));
            Draw();await Task.Delay(320);
            Snapshot(name);
            var targets=layout.Zones.SelectMany(z=>Descendants<TextBlock>(zones[z.Id]).Where(t=>
                t.Text==z.Name || t.Text is "1.3" or "1.4" || z.Closed && t.Text.Count(c=>c==':')==2).Select(t=>(z,t))).ToList();
            Check(targets.Count==6 && layout.Zones.All(z=>zones[z.Id].ActualHeight==Area(z).Height),name+" labels and geometry");
            Check(targets.Select(p=>((SolidColorBrush)p.t.Foreground).Color).Distinct().Count()==1,name+" one title color across all zones");
            var resting=targets.Select(pair=>pair.t.Foreground).ToArray();
            foreach(var z in layout.Zones) ApplyOpacity(zones[z.Id],true);
            Check(resting.SequenceEqual(targets.Select(pair=>pair.t.Foreground)),name+" stable ink on hover");
            foreach(var z in layout.Zones) ApplyOpacity(zones[z.Id],false);
            foreach(var (_,t) in targets) t.Opacity=0;
            await Task.Delay(280);
            var pixels=new byte[424*height*4];
            Render().CopyPixels(pixels,424*4,0);
            foreach(var (z,t) in targets)
            {
                var c=((SolidColorBrush)t.Foreground).Color;
                var fg=Light(c.R,c.G,c.B);
                var center=t.TranslatePoint(new Point(t.ActualWidth/2,t.ActualHeight/2),zones[z.Id]);
                int cx=(int)(z.X+center.X),cy=(int)(z.Y+center.Y);
                int half=(int)Math.Min(t.ActualWidth/2,t.FontSize*t.Text.Length/2);
                double ratio=21;
                for(int y=cy-7;y<=cy+7;y++)
                    for(int x=cx-half;x<=cx+half;x++)
                    {
                        int p=4*(y*424+x);
                        double bg=Light(pixels[p+2],pixels[p+1],pixels[p]);
                        ratio=Math.Min(ratio,(Math.Max(bg,fg)+.05)/(Math.Min(bg,fg)+.05));
                    }
                t.Opacity=1;
                Check(ratio>=4.5,$"{name} {t.Text} {c} min contrast {ratio:F2}:1");
            }
        }
        await Sample("folded-dune","dune",16);
        await Sample("folded-lake","lake",0);
        await Sample("folded-night","night",68);
        prefs.TransparentZones=true;
        prefs.TitleSize=20;
        Draw();await Task.Delay(220);
        Button[] Buttons()=>Descendants<Button>(zones[tabs.Id]).Where(b=>b.Tag is TabHit).ToArray();
        void ClearTabs(string state)
        {
            var buttons=Buttons();
            Check(buttons.Length==3 && buttons.All(b=>b.Background is SolidColorBrush brush && brush.Color.A==0),
                state+" all tab backgrounds transparent");
            Check(buttons.All(b=>Descendants<Border>(b).Any(x=>x.Height==2 && x.Width==24)==
                (b.Tag is TabHit hit && hit.Index==tabs.Page)),state+" only active tab underlined");
        }
        ClearTabs("folded");
        Check(layout.Zones.All(z=>Descendants<TextBlock>(zones[z.Id]).Any(t=>
            (t.Text==z.Name || t.Text.Count(c=>c==':')==2) && t.FontSize==20 && t.ActualHeight<=40)),
            "largest title size reaches normal, calendar and folder headers");
        Snapshot("transparent-tabs");
        prefs.HoverHeaders=true;Draw();await Task.Delay(200);
        foreach (var over in new[]{false,true})
        {
            foreach(var z in layout.Zones)
                zones[z.Id].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
                    {RoutedEvent=over ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent});
            Check(layout.Zones.All(z=>((DockPanel)zones[z.Id].Child).Children[0].Opacity==(over?1:0) &&
                zones[z.Id].ActualHeight==42),"collapsed and transparent header visibility "+over);
        }
        prefs.HoverHeaders=false;
        Buttons()[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(210);
        Check(tabs.Page==1 && tabs.Closed,"switch transparent tab while folded");
        ClearTabs("switched");
        height=406;
        Fold(tabs);await Task.Delay(250);
        Check(!tabs.Closed,"expand selected transparent tab");
        ClearTabs("expanded");
        prefs.TransparentZones=false;
        prefs.TitleSize=16;
        var first=layout.Zones[0];var second=layout.Zones[1];
        first.Id="inbox";first.Height=225;first.Closed=false;
        second.Y=250;time.Closed=false;time.Height=394;time.Y=302;
        tabs.Y=706;tabs.Closed=true;tabs.TabIndex=0;
        height=762;
        await Sample("mixed-titles","dune",16);
        if (!passed) throw new IOException("Folded header contrast");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
