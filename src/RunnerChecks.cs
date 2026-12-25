namespace DeskZones;

sealed partial class Desktop
{
    internal static readonly Dictionary<string, Func<Desktop, Task>> Checks = new()
    {
        ["--check-properties"] = d => d.PropertyChecks(),
        ["--check-shell-menu"] = d => d.ShellMenuChecks(),
        ["--check-menu-host"] = d => d.MenuHostChecks(),
        ["--check-system-menu"] = d => d.SystemMenuChecks(),
        ["--check-menu-speed"] = d => d.MenuSpeedChecks(),
        ["--check-zone-contrast"] = d => d.ZoneContrastChecks(),
        ["--check-calendar"] = d => d.CalendarChecks(),
        ["--check-folded-ink"] = d => d.FoldedInkChecks(),
        ["--check-appearance"] = d => d.AppearanceChecks(),
        ["--check-motion"] = d => d.MotionChecks(),
        ["--check-loose"] = d => d.LooseChecks(),
        ["--check-mapped-drop"] = d => d.MappedDropChecks(),
        ["--check-folder-drop"] = d => d.FolderDropChecks(),
        ["--check-destinations"] = d => d.DestinationChecks(),
        ["--check-zone-links"] = d => d.ZoneLinkChecks(),
        ["--check-zone-delete"] = d => d.ZoneDeleteChecks(),
        ["--check-settings"] = d => d.SettingsChecks(),
        ["--check-startup"] = d => d.StartupChecks(),
        ["--check-licenses"] = d => d.LicenseChecks(),
        ["--check-recovery"] = d => d.RecoveryChecks(),
        ["--check-recycle"] = d => d.RecycleChecks(),
        ["--check-icons"] = d => d.IconChecks(),
        ["--check-icon-quality"] = d => d.IconQualityChecks(),
        ["--check-journal"] = d => d.JournalChecks(),
        ["--check-note-save"] = d => d.NoteSaveChecks(),
        ["--check-journal-contrast"] = d => d.JournalContrastChecks(),
        ["--check-material"] = d => d.MaterialChecks(),
        ["--check-release"] = d => d.ReleaseChecks(),
        ["--check-stack"] = d => d.StackTest(),
        ["--check-yield"] = d => d.YieldChecks(),
        ["--check-flow"] = d => d.CheckFlow(),
        ["--desktop-check"] = d => d.NativeTest(),
        ["--check-views"] = d => d.ReviewViews(),
        ["--check-gallery"] = d => d.GalleryChecks(),
        ["--capture"] = d => d.Smoke()
    };
    Task RunCheck() => Checks[Environment.GetCommandLineArgs()[1]](this);
}
