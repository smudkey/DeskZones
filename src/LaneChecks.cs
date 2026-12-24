namespace DeskZones;

sealed partial class Desktop
{
    // Match the staggered columns with isolated data, including the offset journal.
    async Task CheckLane(Action<bool,string> check)
    {
        var old = layout;
        var manual = prefs.ManualDock;
        prefs.ManualDock = true;
        layout = CopyLayout(old);
        double x = W - 786;
        Zone Get(string id) => layout.Zones.Single(z => z.Id == id);
        var fav = Get("fav");
        AppendFolders(fav,[paths.Desktop]);
        fav.Replace(1,fav.At(1) with { Name="项目资料" });
        new Geometry(x,0,388,217,true).Apply(fav);
        new Geometry(x+398,0,388,328,true).Apply(Get("inbox"));
        new Geometry(x+398,52,388,194,true).Apply(Get("dirs"));
        new Geometry(x+395,104,391,146,true).Apply(Get("tools"));
        new Geometry(x+398,156,388,410,true,true).Apply(Get("apps"));
        new Geometry(x+374,641,388,202,true).Apply(Get("public"));
        var notes = new Zone { Id="journal-zone", Name="待办与速记", NotesPage=true,
            X=x-32,Y=371,Width=388,Height=332 };
        layout.Zones.Add(notes);
        var app = new Entry(Path.Combine(paths.Desktop,"示例工具.exe"),"个人桌面",false,DateTime.UtcNow);
        desktop.Add(app); Draw(); await Task.Delay(180);
        var prefix = Embedded ? "desktop" : "panel";
        var initial = layout.Zones.ToDictionary(z => z.Id, Area);
        void Shot(string suffix)
        {
            if (Embedded) CaptureNative("lane-"+suffix);
            else Capture(content,"panel-lane-"+suffix);
        }
        void DoubleClick()
        {
            var button = Descendants<Button>(zones[fav.Id]).Single(b => b.Tag is TabHit t && t.Index==0);
            CompleteTabClick(fav,button,1); CompleteTabClick(fav,button,2);
        }
        void Arrow()
        {
            string label=fav.Closed ? L("展开分区") : L("折叠分区");
            Descendants<Button>(zones[fav.Id]).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        bool Clear()
        {
            var shown=layout.Zones.Where(z=>zones.ContainsKey(z.Id)).ToList();
            return shown.All(a => Area(a).Left>=0 && Area(a).Right<=W+.001 && Area(a).Bottom<=H+.001 &&
                shown.All(b => a==b || PlacementRules.Clear(Area(a),Area(b))));
        }
        Shot("before");
        DoubleClick(); await Task.Delay(180);
        check(!fav.Closed && fav.Height==217 && Clear() && (!Embedded || shell!.At(fav.Id,Area(fav))),
            prefix+" tab double-click opens favorites beside a 7 DIP column gap");
        check(layout.Zones.Where(z=>z!=fav && z!=notes).All(z=>Area(z)==initial[z.Id]),prefix+" right column stays fixed");
        Shot("expanded");
        SaveNow();
        if (Embedded) { Reconnect(); await Task.Delay(150); }
        Arrow(); await Task.Delay(100);
        check(layout.Zones.All(z=>Area(z)==initial[z.Id]),prefix+" collapse restores original title and journal bounds");
        for (int i=0;i<3;i++) { Arrow(); DoubleClick(); }
        check(fav.Closed && layout.Zones.All(z=>Area(z)==initial[z.Id]),prefix+" arrow and tab cycles do not drift");
        desktop.Remove(app); layout=old; prefs.ManualDock=manual; Draw(); SaveNow();
    }
}
