namespace DeskZones;

sealed partial class Desktop
{
    async Task CalendarChecks()
    {
        string log=Path.Combine(paths.Home,"..","calendar.txt");
        void Check(bool ok,string label)
        {
            File.AppendAllText(log,(ok?"PASS ":"FAIL ")+label+Environment.NewLine);
            if(!ok) throw new IOException(label);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        async Task<ContextMenu> Open(Zone z)
        {
            ZoneMenu(z,zones[z.Id]); await Task.Delay(180);
            if(FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu))throw new IOException("Missing zone menu");
            return menu;
        }
        async Task Add(Zone source,string name)
        {
            var menu=await Open(source);
            var add=menu.Items.OfType<MenuItem>().Single(b=>Name(b)=="增加分区");
            add.IsSubmenuOpen=true; await Task.Delay(240);
            Check(add.Items.Count==5 && add.IsSubmenuOpen,"five types offered in add submenu");
            var popup=(System.Windows.Controls.Primitives.Popup)add.Template.FindName("PART_Popup",add);
            if(name=="日历与时间")
                Capture((FrameworkElement)PresentationSource.FromVisual(popup.Child)!.RootVisual,"zone-types");
            var option=add.Items.OfType<MenuItem>().Single(b=>Name(b)==name);
            add.IsSubmenuOpen=false;menu.IsOpen=false;
            option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(320);
        }
        Check(!layout.Zones.Any(z=>z.Calendar || z.Clock),"calendar and clock are opt-in");
        var cn=System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        var tw=System.Globalization.CultureInfo.GetCultureInfo("zh-TW");
        var us=System.Globalization.CultureInfo.GetCultureInfo("en-US");
        Check(LunarDate(new DateTime(2024,2,9),cn)==("三十","农历腊月三十") &&
            LunarDate(new DateTime(2024,2,10),cn)==("正月","农历正月初一"),"lunar year rollover");
        Check(LunarDate(new DateTime(2025,7,25),cn)==("闰六月","农历闰六月初一") &&
            LunarDate(new DateTime(2025,8,23),cn)==("七月","农历七月初一"),"leap month and following month");
        Check(LunarDate(new DateTime(2026,9,25),cn)==("十五","农历八月十五") &&
            LunarDate(new DateTime(2026,2,17),cn)==("正月","农历正月初一"),"mid-autumn and spring festival");
        Check(LunarDate(new DateTime(2025,7,25),tw).Label=="閏六月" &&
            LunarDate(new DateTime(2024,2,9),tw).Full=="農曆臘月三十" &&
            LunarDate(new DateTime(2025,7,25),us).Full=="Lunar L6/1","localized lunar dates");
        Check(LunarDate(DateTime.MinValue,cn)==("","") && LunarDate(DateTime.MaxValue,cn)==("","") &&
            LunarDate(LunarCalendar.MinSupportedDateTime,cn).Label=="正月" &&
            LunarDate(LunarCalendar.MaxSupportedDateTime,cn).Label!="","lunar calendar boundaries");
        Embed(); await Task.Delay(300);
        await Add(layout.Zones.Single(z=>z.Id=="inbox"),"日历与时间");
        var cal=layout.Zones.Single(z=>z.Calendar);
        Check(Embedded && shell!.At(cal.Id,Area(cal)) && !cal.Closed,"calendar attached to native desktop");
        bool Has(string text)=>Descendants<TextBlock>(zones[cal.Id]).Any(t=>t.Text==text);
        void Click(string name)=>Descendants<Button>(zones[cal.Id]).Single(b=>Name(b)==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string Month(DateTime d)=>d.ToString("yyyy年M月",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
        var today=DateTime.Today;
        bool MonthLabels(DateTime month)
        {
            zones[cal.Id].UpdateLayout();
            var cells=Descendants<Border>(zones[cal.Id]).Where(b=>Name(b).Contains(" · 农历")).ToList();
            return cells.Count==DateTime.DaysInMonth(month.Year,month.Month) &&
                cells.Select((cell,i)=>{
                    var value=MonthStart(month).AddDays(i);
                    var lunar=LunarDate(value,cn);
                    return Name(cell)==value.ToString("D",cn)+" · "+lunar.Full &&
                        Descendants<TextBlock>(cell).Any(t=>t.Text==lunar.Label && t.ActualHeight>0) &&
                        cell.ActualHeight>=35;
                }).All(ok=>ok);
        }
        Check(Has(Month(today)) && Has(today.Day.ToString()),"current month and day");
        Check(Has(LunarDate(today,cn).Full) && MonthLabels(today),"today summary and visible lunar labels on each day");
        Click("下个月");
        Check(Has(Month(today.AddMonths(1))),"next month");
        Check(MonthLabels(today.AddMonths(1)) && Has(LunarDate(today,cn).Full),"paging changes lunar grid but keeps today summary");
        Click("上个月"); Click("上个月");
        Check(Has(Month(today.AddMonths(-1))),"previous month");
        Click("今天");Check(Has(Month(today)),"return to today");
        Check(DaysBefore(new DateTime(2024,2,1),System.Globalization.CultureInfo.GetCultureInfo("en-US"))==4 &&
            MonthStart(new DateTime(2024,2,29)).AddMonths(1)==new DateTime(2024,3,1),"calendar handles leap month and Sunday start");
        await Add(cal,"时钟");
        var clock=layout.Zones.Single(z=>z.Clock);
        Check(shell!.At(clock.Id,Area(clock)) && PlacementRules.Clear(Area(cal),Area(clock)),"clock and calendar occupy separate cells");
        var legacy=JsonSerializer.Deserialize<Zone>("""{"Id":"calendar-zone","ClockSecondsEnabled":false,"TwelveHour":true}""")!;
        Check(ClockText(legacy,new DateTime(2026,1,1,13,5,6),System.Globalization.CultureInfo.InvariantCulture)=="1:05:06 PM","old opt-out ignored, hour format retained");
        foreach(var widget in new[]{cal,clock})
        {
            var menu=await Open(widget);
            Check(!menu.Items.OfType<MenuItem>().Any(b=>Name(b) is "显示秒数" or "隐藏秒数"),widget.Id+" has no seconds command");
            menu.IsOpen=false;
        }
        string TimeLabel(Zone z)=>Descendants<TextBlock>(zones[z.Id]).First(t=>t.Text.Count(c=>c==':')==2).Text;
        var time=TimeLabel(clock);
        var calendarTime=TimeLabel(cal);
        await Task.Delay(1250);
        Check(TimeLabel(clock)!=time && TimeLabel(cal)!=calendarTime,"both widgets advance seconds by default");
        Check(ReadDrop(clock,new DataObject(DataFormats.FileDrop,new[]{Inbox().First().Path}),DragDropEffects.Link)==null &&
            Members(cal).Count==0,"time widgets cannot accept files");
        CaptureNative("calendar-desktop");
        var cells=Descendants<Border>(zones[cal.Id]).Where(b=>Name(b).Contains(" · 农历")).ToArray();
        Check(cells.Length==DateTime.DaysInMonth(today.Year,today.Month) &&
            cells.All(c=>c.Effect==null && c.Background is SolidColorBrush {Color.A:0}) &&
            cells.Single(c=>c.BorderThickness.Left>0).ToolTip.ToString()!.Contains(today.Day+"日"),
            "only today is outlined and every date background is clear");
        var openMenu=await Open(cal);
        Check(!openMenu.HasDropShadow && Descendants<MenuShell>(openMenu).Single().Effect==null,"no zone menu shadow");
        Capture(openMenu,"calendar-menu");openMenu.IsOpen=false;
        Capture(zones[cal.Id],"calendar");
        Capture(zones[clock.Id],"clock");
        Fold(clock);await Task.Delay(200);
        Check(clock.Closed && TimeLabel(clock).Length==8,"collapsed title still tells time");
        ShowTimeZone(false); await Task.Delay(180);
        Check(!clock.Closed && layout.Zones.Count(z=>z.Clock)==1,"repeat add opens existing clock");
        _=Dispatcher.BeginInvoke(()=>ZoneSettings(clock));
        for(int i=0;i<50 && (currentSettings==null || !currentSettings.Window.IsVisible);i++) await Task.Delay(50);
        await Task.Delay(180);
        var settings=currentSettings!.Window;
        Check(!Descendants<CheckBox>(settings).Any(c=>Name(c)=="显示秒数"),"no seconds switch in zone settings");
        var mode=Descendants<CheckBox>(settings).Single(c=>Name(c)=="12 小时制");
        mode.IsChecked=true; mode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(clock.TwelveHour && !Descendants<ComboBox>(settings).Any(b=>Name(b)=="排序方式"),"clock settings without file controls");
        settings.Close();
        await Task.Delay(170);
        Check(ClockText(clock,new DateTime(2026,1,1,13,5,6),us).StartsWith("1:05:06"),"12-hour format");
        SaveNow(); Reconnect(); await Task.Delay(230);
        var snapshot=store.Load<Layout>("layout")!;
        Check(snapshot.Zones.Single(z=>z.Clock).TwelveHour &&
            shell!.At(cal.Id,Area(cal)) && shell.At(clock.Id,Area(clock)),"saved settings and native reconnect");
        Reveal();await Task.Delay(200);
        Check(!Embedded && zones.ContainsKey(cal.Id) && zones.ContainsKey(clock.Id),"return to panel");
        cal.Width=240;
        Draw();await Task.Delay(180);
        var six=MonthStart(today);
        while (DaysBefore(six,cn)+DateTime.DaysInMonth(six.Year,six.Month)<=35)
        {
            Click("下个月");six=six.AddMonths(1);
        }
        var narrow=zones[cal.Id];
        // RenderTargetBitmap includes the visual's offset relative to its canvas.
        Canvas.SetLeft(narrow,0);Canvas.SetTop(narrow,0);
        await Task.Delay(150);
        Check(narrow.ActualWidth==240 && MonthLabels(six) &&
            Descendants<ScrollViewer>(narrow).Single().ScrollableHeight==0,
            "narrow six-week calendar fits all lunar labels without scrolling");
        Capture(narrow,"calendar-narrow");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
