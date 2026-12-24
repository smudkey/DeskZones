namespace DeskZones;

sealed partial class Desktop
{
    readonly Dictionary<string, Window> floats = [];
    bool floating, collecting;
    Rect surface;
    void Detach()
    {
        if (!ready || hold || floating) return;
        Snap(); selection.Clear();
        surface = SystemParameters.WorkArea;
        layout.Hidden = false; floating = true; RefreshWallpaper();
        Hide(); Fit(); Draw(); Save();
    }
    void Collect()
    {
        if (!floating) return;
        collecting = true; floating = false;
        foreach (var host in floats.Values) { host.Content = null; host.Close(); }
        floats.Clear(); collecting = false;
        if (!exiting) { Fit(); Draw(); Save(); }
    }
    void FloatZone(Zone z, Border border)
    {
        if (!floats.TryGetValue(z.Id, out var win))
        {
            win = new Window
            {
                Title = L("DeskZones 分区 / ") + z.Caption,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = false,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                FontFamily = FontFamily,
                FontSize = FontSize,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            win.Closing += (_, e) => { if (!collecting && !exiting) { e.Cancel = true; Dispatcher.InvokeAsync(Reveal); } };
            win.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Reveal(); } };
            floats[z.Id] = win;
        }
        MoveFloat(z, win);
        win.Content = border; win.Title = L("DeskZones 分区 / ") + z.Caption;
        if (!win.IsVisible) win.Show();
    }
    void MoveFloat(Zone z, Window win)
    {
        win.Width = z.Width; win.Height = Area(z).Height;
        win.Left = surface.Left + z.X; win.Top = surface.Top + z.Y;
    }
    void VerifySurface()
    {
        if (Embedded) { Reconnect(); return; }
        if (floating) Reveal();
        if (!IsVisible || WindowState != WindowState.Normal) return;
        var handle = new WindowInteropHelper(this).Handle;
        var monitor = Forms.Screen.FromHandle(handle);
        if (!monitor.Primary && Forms.Screen.AllScreens.Any(s => s.DeviceName == monitor.DeviceName)) return;
        var a = SystemParameters.WorkArea;
        Width = Math.Min(Width, a.Width); Height = Math.Min(Height, a.Height);
        Left = Math.Clamp(Left, a.Left, Math.Max(a.Left, a.Right - Width));
        Top = Math.Clamp(Top, a.Top, Math.Max(a.Top, a.Bottom - Height));
    }
    void DisplayChanged(object? sender, EventArgs args) => Dispatcher.InvokeAsync(() => { if (!exiting) { displayDelay.Stop(); displayDelay.Start(); } });
}
