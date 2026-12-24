namespace DeskZones;

sealed partial class Desktop
{
    // Render only sample WPF visuals on bundled artwork. Do not capture the screen.
    async Task GalleryChecks()
    {
        var root = Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || Embedded || !Path.GetFileName(root).StartsWith("Sandbox-"))
            throw new IOException("Sandbox only");
        prefs.IdleOpacity = 100;
        prefs.SpanZoneImage = true;
        prefs.GlassStrength = 68;
        prefs.ZoneTextColor = "F6F8FF";
        prefs.ZoneTheme = "ink";
        var now = DateTime.UtcNow;
        journal.Write(new Memo("a","整理设计素材",false,now,Due:DateTime.Today));
        journal.Write(new Memo("b","确认下周演示时间",false,now,Due:DateTime.Today.AddDays(1)));
        journal.Write(new Memo("c","更新项目清单",false,now));
        journal.Write(new Memo("d","归档会议记录",false,now,Done:true));
        journal.Write(new Memo("e","周会要点\n周五一起看新版首页和图标方案。",true,now,Pinned:true));
        journal.Write(new Memo("f","拍摄清单\n相机、三脚架、备用电池。",true,now));
        await Task.Delay(350);
        layout.ManualPosition = true;
        var x = W-390;
        var t = (H-702)/2;
        layout.Zones = [
            new Zone { Id="fav",Name="常用应用",X=28,Y=t,Width=394,Height=231,Display="grid" },
            new Zone { Id="inbox",Name="收件区",X=28,Y=t+245,Width=394,Height=231,Display="grid" },
            new Zone { Id="dirs",Name="文件夹",X=28,Y=t+490,Width=394,Height=212,Display="grid",
                Tabs=[new("素材",Path.Combine(paths.Desktop,"设计素材")),new("交付",Path.Combine(paths.Desktop,"交付文件"))] },
            new Zone { Id=CalendarId,Name="日历与时间",X=x,Y=t,Width=362,Height=394 },
            new Zone { Id="journal-zone",Name="待办与速记",X=x,Y=t+408,Width=362,Height=294 }
        ];
        var apps=desktop.Where(e=>e.Source=="演示").Take(8).ToList();
        for(int i=0;i<apps.Count;i++) layout.Items[apps[i].Key]=new("fav",i);
        desktop.RemoveAll(e=>e.Source=="演示" && !apps.Contains(e));
        foreach (var (name,paper,transparent) in new[] {
            ("transparent","night",true), ("glass","lake",false), ("panel","forest",false) })
        {
            prefs.TransparentZones=transparent;
            prefs.Wallpaper=paper;
            LoadBackground();
            Draw();
            note.Visibility=Visibility.Hidden;
            await Task.Delay(750);
            Guard.Check(zones.Count==5 && !Embedded, "Missing sample zones");
            if (name=="panel") Capture(content,name);
            else CaptureNative(name);
        }
        async Task SheetImage(Action open,string name)
        {
            var task=Dispatcher.InvokeAsync(open);
            await Task.Delay(520);
            var sheet=Application.Current.Windows.OfType<Sheet>().Single(w=>w.IsVisible);
            try
            {
                if (name=="search")
                {
                    var box=Descendants<TextBox>(sheet).First();
                    box.Text="hp";
                    await Task.Delay(350);
                    var list=Descendants<ListBox>(sheet).First();
                    list.SelectedItem=list.Items.OfType<ListBoxItem>().First(i=>(i.Tag as Entry)?.Name=="湖畔.jpg");
                    await Task.Delay(470);
                }
                Capture((FrameworkElement)sheet.Content,name);
            }
            finally { sheet.Close(); }
            await task;
        }
        prefs.TransparentZones=true;
        prefs.Wallpaper="night";
        LoadBackground();
        await SheetImage(Appearance,"theme");
        await SheetImage(DesktopIconSettings,"icons");
        await SheetImage(()=>MemoLibrary(),"journal");
        await SheetImage(()=>OpenSettings("layout"),"layout");
        await SheetImage(Search,"search");
        var files=Inbox();
        await SheetImage(()=>ShowPlan(archive.Suggest(files,prefs),files,null),"archive");
        File.WriteAllText(Path.Combine(root,"gallery.txt"),"OK");
    }
}
