namespace DeskZones;

sealed partial class Desktop
{
    readonly IconLease iconLease = new();
    readonly IconRecovery recovery = new();
    readonly DispatcherTimer iconHeartbeat = new(DispatcherPriority.Input) { Interval = TimeSpan.FromSeconds(2) };
    bool keyConflictReported, restoreFailed;
    void CheckIconHealth()
    {
        if (exiting) return;
        if (!recovery.Ready || recovery.Paused)
        {
            originalsPaused = true;
            ReleaseIcons();
            Draw(true);
            Flash(L("已暂停自动收纳。请检查桌面，按需从托盘继续收纳。"));
            return;
        }
        recovery.Pulse();
        if (recovery.Conflict && !keyConflictReported)
        {
            keyConflictReported = true;
            Flash(L("Ctrl+Alt+R 已被占用，请使用 DeskZones-Recover.exe 恢复图标。"));
        }
    }
    bool originalsPaused, startingRecovery, iconFailed, iconsActive;
    int iconRetries;
    const int MaxIconRetries=3;
    string ToggleIconLabel => iconsActive ? L("临时显示原图标") : L("继续自动收纳");
    // Tests may provide only a list owned by their sample window. Neither demos
    // nor verification switches can take ownership of Explorer's icon list.
#if DESKZONES_CHECKS
    IntPtr sampleIconList;
#else
    static IntPtr sampleIconList => IntPtr.Zero;
#endif
    bool EligibleForIcons => !exiting && Embedded && prefs.AutoCollect && !originalsPaused && !layout.Hidden &&
        zones.Count > 0 && (!demo && !shot || sampleIconList != 0) &&
        catalog.ContainsKey(paths.Desktop) && !errors.ContainsKey(paths.Desktop) &&
        (paths.Shared == "" || catalog.ContainsKey(paths.Shared) && !errors.ContainsKey(paths.Shared));
    void ReleaseIcons()
    {
        // Drop the replacement layer before giving Explorer its list back,
        // including startup failures, pause, recovery and desktop reconnects.
        if (HasIconSurface) shell?.SetVisible(false);
        iconHeartbeat.Stop();
        restoreFailed = !iconLease.Release();
        recovery.Arm(false);
        if (restoreFailed && !exiting) Flash(L("原图标恢复失败，请在托盘重试。"));
        iconsActive = false;
        systemEntries.Clear();
    }
    void RefreshIconOwnership()
    {
        if (iconsActive) { NativeDrawingFinished(); return; }
        // A temporary failure to locate or hide Explorer's list used to latch
        // iconFailed forever. Retry only an automatic handoff, never a pause.
        if (!EligibleForIcons || recovery.Paused || !iconFailed || !recovery.Ready ||
            startingRecovery || movingZone || iconRetries>=MaxIconRetries) return;
        iconRetries++;
        iconFailed=false;
        Draw(true);
    }
    void ToggleOriginals()
    {
        originalsPaused = iconsActive;
        if (!originalsPaused) { recovery.Resume(); InvalidateSpots(); iconRetries=0; }
        iconFailed = false;
        if (!Embedded && !originalsPaused) Embed();
        else if (!originalsPaused && layout.Hidden) { layout.Hidden = false; Draw(); Save(); }
        else Draw(true);
    }
    async void PrepareRecovery()
    {
        if (startingRecovery) return;
        startingRecovery = true;
        bool ok = await recovery.Start(shot || demo);
        startingRecovery = false;
        if (exiting || !EligibleForIcons) return;
        if (!ok) { iconFailed = true; Draw(true); Flash(L("无法启动恢复保护，已保留 Windows 图标。")); return; }
        try { NativeDrawingFinished(); }
        catch (Exception ex) { NativeFailure(ex); }
    }
    void SyncIcons()
    {
        if (recovery.Paused || iconsActive && !recovery.Ready)
        {
            if (!originalsPaused) Flash(L("已暂停自动收纳。请检查桌面，按需从托盘继续收纳。"));
            originalsPaused = true;
        }
        if (!EligibleForIcons || iconFailed) { ReleaseIcons(); return; }
        if (missingSpots)
        {
            ReleaseIcons();
            if (!readingSpots)
            {
                originalsPaused = true;
                Flash(L("未能核对桌面位置，已暂停收纳并尝试还原 Windows 原图标。"));
            }
            return;
        }
        if (!recovery.Ready)
        {
            ReleaseIcons();
            PrepareRecovery();
            return;
        }
        try
        {
            recovery.Arm(true);
            var list = demo || shot ? sampleIconList : IconLease.DesktopList();
            if (list==0 || IconLease.VisibleStyle(list)) shell?.SetVisible(false);
            if (list != 0 && (sampleIconList != 0 || ShellLayer.GetParent(list) == shell?.Parent) && PlaceSystemEntries() && iconLease.Hide(list))
            {
                if (recovery.Paused) { originalsPaused = true; ReleaseIcons(); return; }
                restoreFailed = false;
                iconRetries=0;
                iconsActive = true;
                if (!iconHeartbeat.IsEnabled) iconHeartbeat.Start();
                return;
            }
        }
        catch (Exception) { /* Detach our entrances before falling back to Explorer. */ }
        ReleaseIcons();
        iconFailed = true;
        if (iconRetries>=MaxIconRetries)
            Flash(L("暂时无法收纳，已保留原图标。请检查桌面空间或从托盘重试。"));
    }
    void RefreshIconChoices()
    {
        ArrangeAfterEdit();
        Draw(true);
        SaveNow();
    }
    bool HasIconSurface => !demo || sampleIconList != 0;
    string CollectionState => !HasIconSurface ? L("演示模式") : restoreFailed ? L("原图标恢复失败") :
        iconFailed ? L("收纳失败") : !prefs.AutoCollect ? L("自动收纳已关闭") :
        originalsPaused || recovery.Paused ? L("已暂停收纳") :
        !Embedded ? L("未嵌入桌面") : layout.Hidden ? L("分区已隐藏") :
        iconsActive && recovery.Ready ? L("正在收纳") : startingRecovery ? L("准备收纳") : L("暂未收纳");

    void IconPage(SettingsHost hub)
    {
        var list = Col();
        hub.List(list);
        var enable = Switch(L("自动收纳"), prefs.AutoCollect);
        var state = T(CollectionState, 14, Accent, true);
        var defaults=new SettingGroup();
        defaults.Add("\uE7F4",L("启动时自动收纳"),enable,L("收纳时只显示分区和保留的图标。暂停或关闭后只显示 Windows 原图标。"));
        var classify = Switch(L("自动分类新文件"), prefs.AutoClassifyNew);
        defaults.Add("\uE8FD",L("自动分类新文件"),classify,L("关闭时，新文件留在桌面，可手动拖入分区。仅影响之后新增的项目。"));
        list.Children.Add(defaults);
        var home = layout.Zones.FirstOrDefault(z => z.Id == "fav")?.TabCaption(0) ?? L("常用应用");
        bool hasHome = HasFavorites;
        string[] places = [home,L("桌面"),L("不显示")];
        int Original(SystemEntry item) => item.InGroup(prefs) ? (hasHome ? 0 : 1) : prefs.KeepIcons.Contains(item.Id) ? 1 : 2;
        var rows = new List<(SystemEntry Item, ComboBox Box, TextBlock Detail, Border Face)>();
        var main = Col(); var extras = Col();
        var more = new Expander { Content = extras, Padding = Pad(6, 3), Foreground = B(Accent), Background = B(Palette.Surface) };
        var body = Col();
        Button batch = null!;
        void SetAll(int index)
        {
            foreach (var r in rows) r.Box.SelectedIndex = index < 0 ?
                (SystemEntry.DefaultGroup.Contains(r.Item.Id) ? (hasHome ? 0 : 1) : 2) : index;
        }
        batch = Btn(L("批量设置"), () => Menu(batch, (hasHome ? L("全部收纳") : "",()=>SetAll(0)), (L("全部放桌面"),()=>SetAll(1)),
            (L("全部隐藏"),()=>SetAll(2)), (L("恢复默认"),()=>SetAll(-1))),"\uE70D",Palette.Base,Accent,9);
        var heading = Sides(T(L("系统图标位置"),16,Ink,true),batch);
        heading.Margin = new(0,12,0,5);
        body.Children.Add(heading);
        foreach (var item in SystemEntry.All)
        {
            var name = T(L(item.Title),14,Ink,true);
            name.Margin = new(12,0,6,0);
            var position = new ComboBox
            {
                Tag = item.Id, Width = 150, Height = 34, VerticalContentAlignment = VerticalAlignment.Center,
                ItemsSource = places, SelectedIndex = Original(item)
            };
            if (!hasHome)
            {
                position.ClearValue(ItemsControl.ItemsSourceProperty);
                position.Items.Add(new ComboBoxItem { Content = home, IsEnabled = false });
                position.Items.Add(places[1]); position.Items.Add(places[2]);
                position.SelectedIndex = Original(item);
            }
            System.Windows.Automation.AutomationProperties.SetName(position,L(item.Title));
            var detail = T("",13,Secondary);
            detail.Margin = new(4,0,9,0);
            var row = Columns((-165, Row(item.Picture(27,Accent), name)), (1,detail), (-150,position));
            var face = Card(row,Palette.Surface,6,10);
            face.Margin = new(0,0,0,2);
            (SystemEntry.DefaultGroup.Contains(item.Id) ? main : extras).Children.Add(face);
            rows.Add((item,position,detail,face));
        }
        main.Children.Add(more);
        body.Children.Add(main); list.Children.Add(body);
        var pause = Btn("", () => { ToggleOriginals(); hub.UpdateState?.Invoke(); }, "", Palette.Base,Accent,8);
        var status = Sides(state,pause); status.Margin = new(0,12,0,0);
        list.Children.Add(status);
        var recoveryHint = Hint("");
        list.Children.Add(recoveryHint);
        if (!Embedded && HasIconSurface)
            list.Children.Add(Hint(L("位置更改将在下次嵌入桌面时生效。")));
        string previous = "";
        hub.UpdateState = () =>
        {
            state.Text = CollectionState;
            state.Foreground = B(iconFailed || restoreFailed ? Palette.Warn : iconsActive ? Palette.Good : Accent);
            var label = ToggleIconLabel;
            if (previous != label)
            {
                pause.Content = T(label,14,Accent,true);
                System.Windows.Automation.AutomationProperties.SetName(pause,label);
                previous = label;
            }
            pause.Visibility = HasIconSurface && Embedded && prefs.AutoCollect ? Visibility.Visible : Visibility.Collapsed;
            pause.IsEnabled = !startingRecovery;
            recoveryHint.Text = restoreFailed || recovery.Conflict ? (restoreFailed ?
                L("原图标恢复失败，请在托盘重试。") : L("Ctrl+Alt+R 已被占用，请使用 DeskZones-Recover.exe 恢复图标。")) :
                !HasIconSurface ? L("演示环境不会隐藏 Windows 图标。") : iconsActive ?
                L("紧急恢复：Ctrl+Alt+R。界面连续 15 秒无响应时，守护进程会尝试恢复图标并暂停收纳。") :
                L("需要恢复图标时，可运行 DeskZones-Recover.exe。");
            recoveryHint.Foreground = B(restoreFailed || recovery.Conflict ? Palette.Warn : Secondary);
        };
        hub.UpdateState();
        int Changes() => (enable.IsChecked != prefs.AutoCollect ? 1 : 0) + (classify.IsChecked != prefs.AutoClassifyNew ? 1 : 0)
            + rows.Count(r => r.Box.SelectedIndex != Original(r.Item));
        hub.Dirty = () => Changes() > 0;
        var reset = Btn(L("撤销更改"), () => hub.Refresh());
        var apply = MainBtn(Embedded && HasIconSurface ? L("应用到桌面") : L("应用设置"),hub.ExecuteApply);
        hub.Actions.Children.Add(reset); hub.Actions.Children.Add(apply);
        void Update()
        {
            int changes = Changes();
            body.IsEnabled = enable.IsChecked == true;
            body.Opacity = body.IsEnabled ? 1 : .6;
            foreach (var row in rows)
            {
                int old = Original(row.Item), next = row.Box.SelectedIndex;
                if (next < 0) continue;
                bool pending = old != next;
                row.Face.Background = Brushes.Transparent;
                row.Detail.Foreground = B(pending ? Accent : Secondary);
                row.Detail.Text = pending ? F("{0} → {1} · 待应用",places[old],places[next]) :
                    old == 0 ? F("{0} · 图标页",home) : old == 1 ? L("分区外单独显示") : L("已隐藏");
                row.Detail.ToolTip = row.Detail.Text;
                if (pending && !SystemEntry.DefaultGroup.Contains(row.Item.Id)) more.IsExpanded = true;
            }
            more.Header = F("其他 4 个系统图标 · 显示 {0} 个",rows.Skip(3).Count(r=>r.Box.SelectedIndex!=2));
            reset.IsEnabled = apply.IsEnabled = changes > 0;
            hub.Status.Foreground = B(changes > 0 ? Accent : Secondary);
            hub.Status.Text = changes > 0 ? F("{0} 项更改尚未应用",changes) : F("分区 {0} 个 · 桌面 {1} 个",
                rows.Count(r=>r.Box.SelectedIndex==0),rows.Count(r=>r.Box.SelectedIndex==1));
        }
        enable.Checked += (_,_)=>Update(); enable.Unchecked += (_,_)=>Update();
        classify.Checked += (_,_)=>Update(); classify.Unchecked += (_,_)=>Update();
        foreach (var r in rows) r.Box.SelectionChanged += (_,_)=>Update();
        hub.Apply = () =>
        {
            if (writeBlocked) { hub.Saved(); return Task.FromResult(false); }
            bool enabling=!prefs.AutoCollect && enable.IsChecked==true;
            prefs.AutoCollect = enable.IsChecked == true;
            prefs.AutoClassifyNew = classify.IsChecked == true;
            prefs.GroupIcons = rows.Where(r=>r.Box.SelectedIndex==0).Select(r=>r.Item.Id).ToHashSet();
            prefs.KeepIcons = rows.Where(r=>r.Box.SelectedIndex==1).Select(r=>r.Item.Id).ToHashSet();
            iconFailed = false;
            iconRetries=0;
            if (enabling) { originalsPaused=false; InvalidateSpots(); }
            if (enabling || !prefs.AutoCollect) recovery.Resume();
            RefreshIconChoices();
            if (writeBlocked) hub.Saved();
            return Task.FromResult(!writeBlocked);
        };
        Update();
    }
}
