namespace DeskZones;

sealed partial class Desktop
{
    readonly HashSet<string> dismissedSamples = [];

    bool ConfirmIconDelete(string message, string? path = null)
    {
        var dialog = new Sheet(this, path == null ? L("移除图标") : L("移到回收站"), 660, path == null ? 265 : 340);
        var body = Col(Hint(message));
        if (path != null)
        {
            var location = T(path, 14, Ink);
            location.TextWrapping = TextWrapping.Wrap;
            location.TextTrimming = TextTrimming.None;
            body.Children.Add(Card(location, Palette.Surface, 8, 12));
        }
        dialog.List(body);
        var cancel = Btn(L("取消"), dialog.Close);
        cancel.IsDefault = true;
        cancel.IsCancel = true;
        dialog.Actions.Children.Clear();
        dialog.Actions.Children.Add(cancel);
        dialog.Actions.Children.Add(Btn(path == null ? L("移除图标") : L("移到回收站"),
            () => dialog.DialogResult = true, "\uE74D", "B42318", "FFFFFF"));
        return dialog.ShowDialog() == true;
    }

    bool RecyclableLocation(Entry item, Zone? zone)
    {
        if (item.Shortcut != null || item.ArchiveItem != null || (zone == null ? item.Mapped || Group(item) != OnDesktop : !layout.Zones.Contains(zone))) return false;
        string folder = Path.GetDirectoryName(item.Path) ?? "";
        bool local = Guard.Same(folder, paths.Desktop) || (paths.Shared != "" && Guard.Same(folder, paths.Shared));
        if (item.Mapped ? zone == null || !zone.Portal || !Guard.Same(folder, zone.Folder) || !Guard.Under(folder, zone.CurrentRoot) : !local)
            return false;
        if (demo && !local) return false;
        return CanRemoveOriginal(item);
    }

    bool CanRemoveOriginal(Entry item)
    {
        if (Guard.Under(item.Path, paths.Home) || Guard.Under(paths.Home, item.Path) ||
            Guard.Under(paths.Desktop, item.Path) || Guard.Under(paths.Shared, item.Path) ||
            Guard.Under(Environment.ProcessPath!, item.Path)) return false;
        foreach (var special in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData })
        {
            var path = Environment.GetFolderPath(special);
            if (Guard.Under(item.Path, path) || Guard.Under(path, item.Path)) return false;
        }
        if (item.Folder && Enum.GetValues<Environment.SpecialFolder>().Any(s =>
            Guard.Same(item.Path, Environment.GetFolderPath(s, Environment.SpecialFolderOption.DoNotVerify)))) return false;
        return true;
    }

    // Right-click targets just this icon, even when there is a multi-selection.
    async void DeleteIcon(Entry item, Zone? zone)
    {
        if (hold || writeBlocked || exiting) { Flash(L("文件操作暂不可用，请检查记录库")); return; }
        if (item.IsZoneLink)
        {
            if (zone==null || zone.Portal || layout.Items.GetValueOrDefault(item.Key) is not {Link:not null} place ||
                place.Group!=zone.Id) return;
            layout.Items.Remove(item.Key);
            lastGroup=null;selection.Remove(item.Key);
            ArrangeAfterEdit();Draw();SaveNow();
            if (!writeBlocked) Flash(L("已移除分区入口，原件未改动"));
            return;
        }
        if (demo && !item.Mapped && item.Source == "演示")
        {
            if (ConfirmIconDelete(F("仅从演示中移除「{0}」，不会删除应用。", item.Label)))
            { dismissedSamples.Add(item.Key); Schedule(true); }
            return;
        }
        hold = true;
        try
        {
            Guard.Check(RecyclableLocation(item, zone), "此项目不支持安全回收，请在资源管理器中检查。");
            var expected = Guard.RecycleStamp(item);
            var what = item.Folder ? F("将文件夹「{0}」及其中的所有内容移到回收站？", item.Name) :
                item.App ? F("将快捷方式「{0}」移到回收站？不会删除它指向的程序或文件。", item.Name) :
                F("将文件「{0}」移到回收站？", item.Name);
            if (item.Mapped) what += "\n" + L("这会删除映射目录中的原件。");
            if (Guard.Same(Path.GetDirectoryName(item.Path)!, paths.Shared)) what += "\n" + L("这是公共桌面的项目，会影响其他用户。");
            if (!ConfirmIconDelete(what, item.Path) || exiting) return;
            Guard.Check(RecyclableLocation(item, zone) && Guard.RecycleStamp(item) == expected, "文件已变化，请刷新后重试。");
            var ok = await Recycle.Send(item, expected, new WindowInteropHelper(this).Handle);
            if (exiting) return;
            if (ok) { selection.Remove(item.Key); Flash(L("已移到回收站，可在回收站中还原。")); }
            else Flash(L("未确认移入回收站，请检查原位置。"));
        }
        catch (Exception e)
        {
            if (!exiting) Flash(e is IOException ? L(e.Message) : L("未确认移入回收站，请检查原位置。"));
        }
        finally { hold = false; Schedule(true); }
    }
}
