namespace DeskZones;

sealed record DisplayTarget(string Device, bool Primary, int X, int Y, int Width, int Height, double Scale)
{
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(ShellLayer.XY pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    internal static DisplayTarget[] Screens() => Forms.Screen.AllScreens.Select(screen =>
    {
        var a = screen.WorkingArea;
        var monitor = MonitorFromPoint(new() { x = a.Left + a.Width / 2, y = a.Top + a.Height / 2 }, 2);
        double scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96d : 1;
        return new DisplayTarget(screen.DeviceName, screen.Primary, a.Left, a.Top, a.Width, a.Height, scale);
    }).ToArray();
    public static DisplayTarget Choose(DisplayTarget[] screens, string device) =>
        screens.FirstOrDefault(x => x.Device == device) ?? screens.FirstOrDefault(x => x.Primary) ?? screens.First();
    public string Label => Device.Replace(@"\\.\", "") + (Primary ? L(" · 主屏") : "") + $"    {Width} × {Height}   {Scale:P0}";
    public Rect Pixels(Rect area) => new(X + Math.Round(area.X * Scale), Y + Math.Round(area.Y * Scale),
        Math.Round(area.Width * Scale), Math.Round(area.Height * Scale));
}

sealed partial class Desktop
{
    string MonitorLabel()
    {
        if (prefs.Monitor == "") return L("跟随主屏 · 嵌入桌面时生效");
        var screen = DisplayTarget.Choose(DisplayTarget.Screens(), prefs.Monitor);
        return screen.Device == prefs.Monitor ? screen.Label : L("所选屏幕未连接，暂用主屏");
    }
    void ChooseMonitor()
    {
        var d = new Sheet(this, L("桌面显示器"), 680, 460);
        var list = Col(Hint(L("所有嵌入分区一起移到所选屏幕。断开后暂用主屏，重新连接时自动返回。")));
        void Option(string id, string label)
        {
            var b = Btn((prefs.Monitor == id ? "✓   " : "") + label, () =>
            {
                prefs.Monitor = id; SaveNow(); d.Close();
                if (Embedded) Reconnect(); else Flash(L("下次嵌入桌面时使用：") + label);
            }, "\uE7F4", prefs.Monitor == id ? Palette.Tint : Palette.Surface, Ink);
            b.Margin = new(0, 10, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Stretch;
            list.Children.Add(b);
        }
        Option("", L("跟随 Windows 主屏"));
        foreach (var target in DisplayTarget.Screens()) Option(target.Device, target.Label);
        d.List(list); d.Status.Text = MonitorLabel(); d.ShowDialog();
    }
    readonly DispatcherTimer displayDelay = new() { Interval = TimeSpan.FromMilliseconds(850) };
    void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs args)
    {
        if (args.Mode == Microsoft.Win32.PowerModes.Resume) DisplayChanged(sender, args);
    }
}
