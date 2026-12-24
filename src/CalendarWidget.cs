using System.Globalization;
using System.Windows.Controls.Primitives;

namespace DeskZones;

sealed partial class Desktop
{
    const string CalendarId = "calendar-zone", ClockId = "clock-zone";
    const double CalendarHeight = 394, ClockHeight = 164;
    // The creation menu is shared by the toolbar, the tray, and every kind of zone.
    (string,Action)[] ZoneTypes() =>
    [
        (L("图标分区 · 仅分组，不移动文件"), () => NewZone()),
        (L("文件夹分区 · 映射本地目录，可多选"), Map),
        (L("待办与速记"), ShowJournal),
        (L("日历与时间"), () => ShowTimeZone(true)),
        (L("时钟"), () => ShowTimeZone(false))
    ];
    MenuItem AddZoneMenu()
    {
        var add = new MenuItem { Header = L("增加分区"), Padding = Pad(8,6) };
        foreach(var (label,create) in ZoneTypes())
        {
            var option = new MenuItem { Header = label, Padding = Pad(8,6) };
            option.Click += (_,_) => Try(create);
            add.Items.Add(option);
        }
        return add;
    }
    void ZoneCommands(FrameworkElement host, Zone z, params (string Name,Action Action)[] actions) =>
        PopulateMenu(host, menu =>
        {
            var settings = new MenuItem { Header = actions[0].Name, Padding = Pad(8,6) };
            settings.Click += (_,_)=> { if (layout.Zones.Contains(z)) Try(actions[0].Action); };
            menu.Items.Add(settings);
            menu.Items.Add(AddZoneMenu());
        },actions[1..]);

    void ShowTimeZone(bool calendar)
    {
        if (hold || writeBlocked || exiting) return;
        if (!Embedded && !floating && (!IsVisible || WindowState == WindowState.Minimized)) Reveal();
        string id = calendar ? CalendarId : ClockId;
        if (layout.Zones.FirstOrDefault(a=>a.Id==id) is { } existing)
        {
            layout.Hidden = false;
            expanded = existing;
            Draw();
            if (existing.Closed && zones.ContainsKey(id)) Fold(existing);
            SaveNow();
            if (zones.TryGetValue(id,out var plate)) { plate.BringIntoView(); Flash(F("已显示「{0}」",existing.Caption)); }
            return;
        }
        var width = Math.Clamp(W - 40,240,calendar ? 354 : 310);
        var height = calendar ? CalendarHeight : ClockHeight;
        var bounds = new Rect(Math.Max(0,(W-width)/2),Math.Max(0,(H-height)/2),width,height);
        var taken = layout.Zones.Where(a=>zones.ContainsKey(a.Id)).Select(Area).Concat(returned.Values.Select(i=>i.Bounds)).ToList();
        var area = PlacementRules.Place(bounds,W,H,taken,false) ?? bounds;
        if (prefs.SnapEdges) area = PlacementRules.MatchColumn(area,W,taken);
        var z = new Zone { Id=id, Name=calendar ? "日历与时间" : "时钟", X=area.X,Y=area.Y,Width=area.Width,Height=height };
        if (Embedded) panelLayout[id]=Geometry.Of(z);
        AddZone(z);
        SaveNow();
        if (!zones.ContainsKey(id)) Flash(F("空间不足，{0} 个分区可从托盘“显示其他分区”切换。", waitingZones.Count));
    }

    static string ClockText(Zone z,DateTime now,CultureInfo culture) =>
        now.ToString(z.TwelveHour ? "h:mm:ss tt" : "HH:mm:ss",culture);

    static void WatchTime(FrameworkElement owner, Action<DateTime> update)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        void Refresh()
        {
            var now = DateTime.Now;
            update(now);
            timer.Interval=TimeSpan.FromMilliseconds(1025-now.Millisecond);
        }
        timer.Tick += (_,_)=>Refresh();
        owner.Loaded += (_,_)=> { Refresh(); timer.Start(); };
        owner.Unloaded += (_,_)=>timer.Stop();
    }
    FrameworkElement TimeHeader(Zone z)
    {
        var culture=CultureInfo.GetCultureInfo(DeskZones.Language.Current);
        var glyph=G(z.Calendar ? "\uE787" : "\uE823",16,ZoneText);
        var title=TitleText(z.Caption,ZoneText);
        title.TextAlignment=TextAlignment.Center;
        if (z.Closed)
        {
            System.Windows.Documents.Typography.SetNumeralAlignment(title,FontNumeralAlignment.Tabular);
            WatchTime(title,now=>title.Text=ClockText(z,now,culture));
        }
        Button more=null!;
        more=Tool("\uE712",L("分区菜单"),()=>ZoneMenu(z,more));
        var toggle=Tool(z.Closed ? "\uE70D":"\uE70E",z.Closed?L("展开分区"):L("折叠分区"),()=>Fold(z));
        foreach(var b in new[]{more,toggle})
        {
            b.Content=G(b==more?"\uE712":z.Closed?"\uE70D":"\uE70E",14,ZoneText);
            b.Width=26; b.Padding=new(0); b.Margin=new(0);
        }
        var left=Row(glyph);
        if(Locked(z)) { var padlock=G("\uE72E",12,ZoneMuted); padlock.Margin=Pad(8,0); left.Children.Add(padlock); }
        var header=Columns((-52,left),(1,new Viewbox { Child=title,StretchDirection=StretchDirection.DownOnly }),(-52,Row(more,toggle)));
        header.Background=Brushes.Transparent;
        header.Margin=Pad(z.Closed && !Locked(z)?16:11,0); header.Height=40;
        return header;
    }
    void TimeMenu(Zone z,FrameworkElement host)
    {
        ZoneCommands(host,z,(L("分区设置…"),()=>ZoneSettings(z)),
            (z.Closed ? L("展开"):L("折叠"),()=>Fold(z)),
            (Locked(z)?"":L("调整大小…"),()=>SizeDialog(z)),
            (prefs.LockAll?"":z.Locked?L("解锁分区"):L("锁定分区"),()=>ToggleLock(z)),
            (floating?L("收回至面板"):"",Reveal),DeleteZoneCommand(z));
    }

    static DateTime MonthStart(DateTime date) => new(date.Year,date.Month,1);
    static int DaysBefore(DateTime month,CultureInfo culture) =>
        ((int)month.DayOfWeek-(int)culture.DateTimeFormat.FirstDayOfWeek+7)%7;

    static readonly ChineseLunisolarCalendar LunarCalendar = new();
    static readonly string[] LunarMonths = ["正","二","三","四","五","六","七","八","九","十","冬","腊"];
    static (string Label,string Full) LunarDate(DateTime date,CultureInfo culture)
    {
        var cal=LunarCalendar;
        if (date<cal.MinSupportedDateTime || date>cal.MaxSupportedDateTime) return ("","");
        int month=cal.GetMonth(date), day=cal.GetDayOfMonth(date);
        // .NET counts the intercalary month as a separate ordinal, shifting all later months.
        int extra=cal.GetLeapMonth(cal.GetYear(date));
        bool leap=month==extra;
        if (extra!=0 && month>=extra) month--;
        if (culture.TwoLetterISOLanguageName=="en")
        {
            string numeric=$"{(leap?"L":"")}{month}/{day}";
            return (numeric,"Lunar "+numeric);
        }
        bool tw=culture.Name=="zh-TW";
        string prefix=leap ? (tw?"閏":"闰") : "";
        string name=prefix+(tw && month==12?"臘":LunarMonths[month-1])+"月";
        string dayName=day switch
        {
            10=>"初十",20=>"二十",30=>"三十",
            _=>"初十廿"[day/10].ToString()+"〇一二三四五六七八九"[day%10]
        };
        return (day==1?name:dayName,(tw?"農曆":"农历")+name+dayName);
    }

    FrameworkElement TimeBody(Zone z,Brush ink)
    {
        var culture=CultureInfo.GetCultureInfo(DeskZones.Language.Current);
        bool english=culture.TwoLetterISOLanguageName=="en";
        var time=T("",z.Calendar?39:48,ZoneText,true);
        time.FontFamily=new("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(time,FontNumeralAlignment.Tabular);
        var date=T("",14,ZoneMuted);
        ZoneInk(time,ink);ZoneInk(date,ink);
        var dateFormat=english?"ddd, MMM d, yyyy":"yyyy年M月d日  dddd";
        if (!z.Calendar)
        {
            time.HorizontalAlignment=date.HorizontalAlignment=HorizontalAlignment.Center;
            var clock=new Viewbox { Child=Col(time,date),Stretch=Stretch.Uniform, Margin=new(14,2,14,4) };
            WatchTime(clock,now=>{ time.Text=ClockText(z,now,culture);date.Text=now.ToString(dateFormat,culture); });
            return clock;
        }

        var month=MonthStart(DateTime.Today);
        DateTime current=DateTime.Today;
        var weekdays=new UniformGrid {Rows=1,Columns=7,Height=23};
        var days=new UniformGrid {Columns=7};
        var monthName=T("",15,ZoneText,true);
        var lunarToday=T("",12,ZoneMuted);
        var cal=new DockPanel {Margin=new(12,0,12,0), MinHeight=286};
        Button prev=null!, next=null!;
        var today=Btn(L("今天"),()=>{month=MonthStart(DateTime.Today); RenderMonth();},"","00000000",ZoneText,7);
        today.MinHeight=26;today.Padding=Pad(7,3);
        prev=Btn("",()=>{ month=month.AddMonths(-1); RenderMonth(); },"\uE76B","00000000",ZoneText,5);
        next=Btn("",()=>{ month=month.AddMonths(1); RenderMonth(); },"\uE76C","00000000",ZoneText,5);
        System.Windows.Automation.AutomationProperties.SetName(prev,L("上个月"));
        System.Windows.Automation.AutomationProperties.SetName(next,L("下个月"));
        var controls=Sides(monthName,Row(prev,today,next));
        ZoneInk(monthName,ink);ZoneInk(lunarToday,ink);
        ZoneInk(today,ink);ZoneInk(prev,ink);ZoneInk(next,ink);
        controls.Margin=Pad(3,0);
        time.HorizontalAlignment=HorizontalAlignment.Left;
        date.TextAlignment=lunarToday.TextAlignment=TextAlignment.Right;
        var dates=Col(date,lunarToday);
        dates.VerticalAlignment=VerticalAlignment.Center;
        dates.Margin=new(9,0,0,0);
        var clockLine=Sides(new Viewbox {Child=time, Height=51, StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Left},dates);
        clockLine.Margin=new(4,0,4,4);
        date.FontSize=13;
        var rule=new Border {Height=1,Background=B(Glass?"30FFFFFF":ZoneSkin.Line)};
        foreach(var line in new FrameworkElement[]{clockLine,rule,controls,weekdays}) {DockPanel.SetDock(line,Dock.Top);cal.Children.Add(line);}
        var start=(int)culture.DateTimeFormat.FirstDayOfWeek;
        for(int i=0;i<7;i++)
        {
            var day=(DayOfWeek)((start+i)%7);
            string name=english?culture.DateTimeFormat.GetAbbreviatedDayName(day):culture.DateTimeFormat.GetShortestDayName(day);
            var dow=T(name,12,ZoneMuted,true); dow.TextAlignment=TextAlignment.Center;
            ZoneInk(dow,ink);
            weekdays.Children.Add(dow);
        }
        cal.Children.Add(days);
        void RenderMonth()
        {
            days.Children.Clear();
            date.Text=current.ToString(english?"ddd, MMM d":"M月d日  dddd",culture);
            lunarToday.Text=LunarDate(current,culture).Full;
            lunarToday.Visibility=lunarToday.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            monthName.Text=month.ToString(english?"MMM yyyy":"yyyy年M月",culture);
            prev.IsEnabled=month.Year>1 || month.Month>1;
            next.IsEnabled=month.Year<9999 || month.Month<12;
            int offset=DaysBefore(month,culture);
            int length=DateTime.DaysInMonth(month.Year,month.Month);
            days.Rows=(offset+length+6)/7;
            days.MinHeight=days.Rows*36;
            for(int i=0;i<offset+length;i++)
            {
                int n=i-offset+1;
                if(n<1) {days.Children.Add(new Border());continue;}
                var value=month.AddDays(n-1);
                bool on=value==current;
                var text=T(n.ToString(culture),14,on?ZoneSkin.OnPrimary:ZoneText,on);
                text.TextAlignment=TextAlignment.Center;
                var (label,full)=LunarDate(value,culture);
                var pair=Col(text);
                var cell=Card(pair,"00000000",9);
                if (on) { cell.BorderBrush=ink;cell.BorderThickness=new(1); }
                ZoneInk(text,ink);
                pair.VerticalAlignment=VerticalAlignment.Center;
                if(label.Length!=0)
                {
                    var lunar=T(label,11,on?ZoneSkin.OnPrimary:ZoneMuted);
                    ZoneInk(lunar,ink);
                    pair.Children.Add(new Viewbox {Child=lunar,StretchDirection=StretchDirection.DownOnly,
                        HorizontalAlignment=HorizontalAlignment.Center,MaxHeight=15});
                }
                cell.MaxWidth=43;cell.MaxHeight=42;
                string description=value.ToString("D",culture)+(full.Length==0?"":" · "+full);
                cell.ToolTip=description;
                System.Windows.Automation.AutomationProperties.SetName(cell,description);
                days.Children.Add(cell);
            }
        }
        RenderMonth();
        WatchTime(cal,now=>
        {
            time.Text=ClockText(z,now,culture);
            if(now.Date==current) return;
            if(month==MonthStart(current)) month=MonthStart(now);
            current=now.Date; RenderMonth();
        });
        return new ScrollViewer {Content=cal,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
}
