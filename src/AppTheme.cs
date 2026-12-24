namespace DeskZones;

sealed partial class Desktop
{
    sealed record ZoneDraft(Prefs Values,Dictionary<string,BitmapSource?> Images,bool Windows);

    static FrameworkElement AppearanceTabs(SettingsHost hub)
    {
        Button Tab(bool software,string name,string glyph)
        {
            bool active=hub.AppThemePage==software;
            var tab=Btn(L(name),()=>hub.SwitchAppearance(software),glyph);
            var pending=!active && hub.OtherDraft;
            var dot=new Border {Width=6,Height=6,CornerRadius=new(3),Background=B(Palette.Accent),
                Margin=new(7,0,0,0),Visibility=pending ? Visibility.Visible : Visibility.Hidden};
            ((StackPanel)tab.Content).Children.Add(dot);
            if (pending) tab.ToolTip=L("有未应用的更改");
            tab.Loaded+=(_,_)=>{
                if (active && hub.FocusAppearanceTab)
                {
                    hub.FocusAppearanceTab=false;
                    tab.Focus();
                }
            };
            return tab;
        }
        var tabs=new AppearanceSegments(false,Tab(false,"分区外观","\uECA5"),Tab(true,"软件主题","\uE790"));
        tabs.Width=DeskZones.Language.Current=="en" ? 350 : 284;
        tabs.Select(hub.AppThemePage ? 1 : 0);
        return tabs;
    }

    void AppearancePage(SettingsHost hub)
    {
        if (hub.AppThemePage) SoftwareTheme(hub);
        else ZoneAppearance(hub);
    }

    void SoftwareTheme(SettingsHost hub)
    {
        var chosen=hub.PendingApp ?? Palette.Current;
        hub.PendingApp=null;
        hub.Dirty=()=>chosen!=Palette.Current;
        hub.Stash=()=>hub.PendingApp=chosen;
        hub.Apply=()=>{
            if (!writeBlocked) ApplyAppearance(chosen);
            if (writeBlocked) hub.Saved();
            return Task.FromResult(!writeBlocked);
        };
        var apply=MainBtn(L("应用软件主题"),hub.ExecuteApply);
        var undo=Btn(L("撤销更改"),()=>hub.Refresh());
        var preview=new Border();
        var name=T("",14,Accent,true);
        var choices=new List<(Skin Skin,Border Rim,TextBlock Check)>();
        var reset=Btn(L("恢复默认"),()=>Select(Palette.Choices[0]));
        hub.Actions.Children.Add(reset);
        hub.Actions.Children.Add(undo);
        hub.Actions.Children.Add(apply);
        var light=new System.Windows.Controls.Primitives.UniformGrid { Columns=5,Margin=new(0,4,0,10) };
        var dark=new System.Windows.Controls.Primitives.UniformGrid { Columns=5,Margin=new(0,4,0,17) };
        foreach (var skin in Palette.Choices)
        {
            var check=G("\uE73E",13,skin.Accent);
            var tones=Row();
            foreach(var color in new[]{skin.Primary,skin.Selected,skin.Muted})
                tones.Children.Add(new Border {Background=B(color),Width=17,Height=17,CornerRadius=new(9),Margin=new(0,0,6,0)});
            var caption=Sides(T(L(skin.Name),14,skin.Ink,true),check);
            caption.Margin=new(0,11,0,0);
            var rim=Card(Col(tones,caption),skin.Surface,10,12);
            rim.BorderThickness=new(2);
            choices.Add((skin,rim,check));
            var b=Btn(L(skin.Name),()=>Select(skin),bg:"00000000");
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.Padding=new(0); b.Margin=new(3);
            b.Content=rim;
            b.SizeChanged+=(_,_)=>rim.Width=Math.Max(1,b.ActualWidth-2);
            (skin.Dark ? dark : light).Children.Add(b);
        }
        void Select(Skin skin)
        {
            chosen=skin;
            foreach(var item in choices)
            {
                item.Rim.BorderBrush=B(item.Skin==chosen ? Accent : Palette.Line);
                item.Check.Visibility=item.Skin==chosen ? Visibility.Visible : Visibility.Hidden;
            }
            preview.Child=SoftwareSample(chosen);
            name.Text=L(chosen.Name);
            undo.Visibility=chosen!=Palette.Current ? Visibility.Visible : Visibility.Collapsed;
            apply.IsEnabled=chosen!=Palette.Current;
            hub.Status.Text=L(apply.IsEnabled ? "有未应用的更改" : "当前外观");
            hub.Status.Foreground=B(apply.IsEnabled ? Accent : Secondary);
        }
        var detail=Hint(L("仅更改主窗口、设置和菜单的配色。桌面分区保持原样。"));
        detail.Margin=new(3,0,0,14);
        var title=Sides(T(L("软件预览"),16,Ink,true),name);
        title.Margin=new(3,0,3,10);
        TextBlock GroupTitle(string key)
        {
            var text=T(L(key),15,Ink,true);text.Margin=new(3,0,0,0);
            return text;
        }
        hub.List(Col(detail,GroupTitle("浅色主题"),light,GroupTitle("深色主题"),dark,title,preview));
        Select(chosen);
    }

    // A non-interactive sample, built only from the candidate colours.
    Border SoftwareSample(Skin skin)
    {
        var title=Row(WindowDesign.Mark(22),T("   "+L("DeskZones")+"  ·  "+L("设置"),14,skin.Ink,true));
        var bar=Card(Sides(title,G("\uE8BB",13,skin.Muted)),skin.Base,0,14);
        bar.CornerRadius=new(11,11,0,0);
        var nav=Col();
        foreach(var page in Pages.Take(4))
        {
            bool on=page.Id=="icons";
            string ink=on ? skin.Accent : skin.Muted;
            var row=Card(Row(G(page.Glyph,15,ink),T("   "+page.Title,13,ink,on)),"00000000",6,10);
            row.Margin=new(0,2,0,2);nav.Children.Add(row);
        }
        var rail=Card(nav,skin.Base,0,10);rail.CornerRadius=new(0,0,0,11);
        FrameworkElement ExampleRow(string key,bool on)
        {
            var dot=new Border {Width=14,Height=14,CornerRadius=new(7),Background=B(on ? skin.OnPrimary : "FFFFFF"),
                HorizontalAlignment=on ? HorizontalAlignment.Right : HorizontalAlignment.Left,Margin=new(4)};
            var track=Card(dot,on ? skin.Primary : skin.Muted,11);
            track.Width=42;
            var text=T(L(key),14,skin.Ink,true);
            text.TextWrapping=TextWrapping.Wrap;
            var row=Sides(text,track);row.Margin=Pad(14,12);
            return row;
        }
        var label=T(L("桌面图标"),18,skin.Ink,true);label.Margin=new(0,0,0,12);
        var rule=new Border {Height=1,Margin=Pad(14,0),Background=B(skin.Line)};
        var settings=Card(Col(ExampleRow("启动时自动收纳",prefs.AutoCollect),rule,
            ExampleRow("自动分类新文件",prefs.AutoClassifyNew)),skin.Base,10);
        settings.BorderThickness=new(1);settings.BorderBrush=B(skin.Line);
        var body=Col(label,settings);body.Margin=new(20);
        var sample=Card(Col(bar,Columns((-183,rail),(1,body))),skin.Base,12);
        sample.BorderBrush=B(skin.Line);sample.BorderThickness=new(1);
        sample.IsHitTestVisible=false;
        return sample;
    }
}
