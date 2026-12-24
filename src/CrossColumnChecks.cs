namespace DeskZones;

sealed partial class Desktop
{
    async Task CheckCrossColumn(Action<bool, string> check)
    {
        var old = layout;
        bool manual = prefs.ManualDock;
        prefs.ManualDock = true;
        layout = CopyLayout(old);
        layout.Zones.RemoveAll(z => z.Id == "public");
        Zone Get(string id) => layout.Zones.Single(z => z.Id == id);
        var fav = Get("fav");
        AppendFolders(fav, [paths.Desktop]);
        var folders = Get("dirs");
        var tools = Get("tools");
        var apps = Get("apps");
        var target = new[] { folders, tools, apps };
        double x = W - 388;
        new Geometry(x - 401, 0, 388, 217, false).Apply(fav);
        new Geometry(x, 0, 388, 286, false, FullHeight: 328).Apply(Get("inbox"));
        new Geometry(x, 296, 388, 194, true).Apply(folders);
        new Geometry(x - 3, 348, 391, 146, true).Apply(tools);
        new Geometry(x, 400, 388, 410, true, true).Apply(apps);
        var notes = new Zone { Id="journal-zone", Name="待办与速记", X=x-225, Y=452, Width=388, Height=332, FullHeight=356 };
        layout.Zones.Add(notes);
        var app = new Entry(Path.Combine(paths.Desktop,"示例工具.exe"),"个人桌面",false,DateTime.UtcNow);
        desktop.Add(app); Draw(); await Task.Delay(150);
        var prefix = Embedded ? "desktop " : "panel ";
        var initial = layout.Zones.ToDictionary(z => z.Id, Area);
        bool Restored() => layout.Zones.All(z => Area(z) == initial[z.Id]);
        bool Clear() => layout.Zones.All(z => zones.ContainsKey(z.Id) && z.X >= 0 && z.Y >= 0 &&
            Area(z).Right <= W+.001 && Area(z).Bottom <= H+.001 &&
            layout.Zones.All(other => other == z || PlacementRules.Clear(Area(z),Area(other))) &&
            (!Embedded || shell!.At(z.Id,Area(z))));
        void Arrow(Zone z)
        {
            string label = z.Closed ? L("展开分区") : L("折叠分区");
            Descendants<Button>(zones[z.Id]).Single(b => System.Windows.Automation.AutomationProperties.GetName(b)==label)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        check(Clear(),prefix+"offset journal and right stack start clear");
        if (Embedded) CaptureNative("cross-before");
        foreach (var z in target)
        {
            Arrow(z);
            check(!z.Closed && z.Height >= 112 && Clear(),prefix+z.Id+" opens above a partially overlapping journal");
            Arrow(z);
            check(Restored(),prefix+z.Id+" restores all positions");
        }
        if (H >= 1066)
        {
            foreach (var z in target) Arrow(z);
            await Task.Delay(200);
            check(Clear() && target.All(z=>!z.Closed) && notes.X < initial[notes.Id].X,
                prefix+"all three open together, journal remains visible");
            if (Embedded) CaptureNative("cross-expanded");
            SaveNow();
            if (Embedded) { Reconnect(); await Task.Delay(180); }
            Arrow(tools); Arrow(folders);
            check(Clear() && !apps.Closed, prefix+"out of order close keeps last row open");
            Arrow(apps);
            check(Restored(),prefix+"last close returns journal to saved position after reconnect");
            await Task.Delay(180);
            if (Embedded) CaptureNative("cross-return");
            foreach (var first in target)
            foreach (var second in target.Where(z => z != first))
            {
                var third = target.Single(z => z != first && z != second);
                Arrow(first); Arrow(second); Arrow(third);
                bool opened = target.All(z => !z.Closed) && Clear();
                Arrow(tools); Arrow(apps); Arrow(folders);
                check(opened && Restored(), prefix+"open "+first.Id+"/"+second.Id+"/"+third.Id+" restores every rectangle");
            }
            Arrow(folders);
            DragZone(notes, Area(notes), new Vector(-52,0), false, false);
            var manualBounds = Area(notes);
            Arrow(folders);
            check(Area(notes) == manualBounds && notes.YieldHome == null, prefix+"manual journal drag overrides automatic return");
        }
        desktop.Remove(app);
        layout = old; prefs.ManualDock = manual; Draw(); SaveNow();
    }
}
