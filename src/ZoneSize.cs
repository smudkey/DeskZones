namespace DeskZones;

sealed partial class Desktop
{
    FrameworkElement SideGrip(bool left)
    {
        var handle = new Border
        {
            Width = 12, Height = 32, Cursor = Cursors.SizeWE, Background = Brushes.Transparent,
            HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = L("左右拖动调整宽度；双击设置宽度和展开高度"),
            Child = new Border { Width = 3, Height = 14, CornerRadius = new(2), Background = B(ZoneMuted),
                Opacity = .52, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
        };
        System.Windows.Automation.AutomationProperties.SetName(handle, left ? L("调整左边缘") : L("调整右边缘"));
        return handle;
    }

    (double Left, double Right) FreeSpan(Zone z)
    {
        var a = Area(z);
        double left = 0, right = W;
        foreach (var other in layout.Zones.Where(t => t != z && zones.ContainsKey(t.Id)))
        {
            var b = Area(other);
            if (a.Bottom + PlacementRules.Gap <= b.Top + .001 || b.Bottom + PlacementRules.Gap <= a.Top + .001) continue;
            if (b.Right <= a.Left) left = Math.Max(left, b.Right + PlacementRules.Gap);
            if (b.Left >= a.Right) right = Math.Min(right, b.Left - PlacementRules.Gap);
        }
        return (left, right);
    }

    void ResizeTitle(Zone z, Rect origin, double dx, bool left, bool snap)
    {
        var span = FreeSpan(z);
        if (left)
        {
            z.X = Math.Clamp(origin.Left + dx, span.Left, Math.Max(span.Left, origin.Right - 240));
            if (snap && z.X - span.Left <= PlacementRules.Magnet) z.X = span.Left;
            else if (snap) z.X = Math.Clamp(ColumnEdge(z, z.X, true), span.Left, Math.Max(span.Left, origin.Right - 240));
            z.Width = origin.Right - z.X;
        }
        else
        {
            var edge = Math.Clamp(origin.Right + dx, origin.Left + 240, Math.Max(origin.Left + 240, span.Right));
            if (snap && span.Right - edge <= PlacementRules.Magnet) edge = span.Right;
            else if (snap) edge = Math.Clamp(ColumnEdge(z, edge, false), origin.Left + 240, Math.Max(origin.Left + 240, span.Right));
            z.Width = edge - origin.Left;
        }
    }

    void SizeDialog(Zone z)
    {
        if (Locked(z)) { Flash(L("请先解锁分区")); return; }
        var d = new Sheet(this, L("调整分区大小"), 570, 368);
        var width = Box(Math.Round(z.Width).ToString());
        var height = Box(Math.Round(z.Height).ToString());
        System.Windows.Automation.AutomationProperties.SetName(width, L("分区宽度"));
        System.Windows.Automation.AutomationProperties.SetName(height, L("展开高度"));
        var title = T(z.Caption, 18, Ink, true); title.ToolTip = z.Caption;
        var fields = Columns((1, Col(Hint(L("分区宽度")), width)), (-16, new Border()), (1, Col(Hint(L("展开高度")), height)));
        var info = Hint(z.Closed ? L("保持折叠。宽度立即生效，高度在下次展开时使用。") : L("尺寸使用逻辑像素。同列下方分区将跟随高度变化。"));
        d.List(Col(title, info, fields, Hint(L("最小宽度 240，最小展开高度 112。可用空间不足时，展开内容可滚动。"))));
        var apply = MainBtn(L("应用尺寸"), () =>
        {
            if (Locked(z) || !layout.Zones.Contains(z) || !zones.ContainsKey(z.Id)) { d.Status.Text = L("当前分区不可调整"); return; }
            var span = FreeSpan(z);
            int maxWidth = (int)Math.Floor(span.Right - (z.Closed ? span.Left : z.X) + .001);
            if (!int.TryParse(width.Text, out int w) || w < 240 || w > maxWidth)
            { d.Status.Text = F("宽度可设为 240 至 {0}", maxWidth); width.Focus(); width.SelectAll(); return; }
            if (!int.TryParse(height.Text, out int h) || h < 112 || h > Math.Ceiling(H))
            { d.Status.Text = F("高度可设为 112 至 {0}", Math.Ceiling(H)); height.Focus(); height.SelectAll(); return; }
            // Opening the size dialog must not switch an automatic layout to manual.
            if (w == Math.Round(z.Width) && h == Math.Round(z.Height)) { d.Close(); return; }
            if (z.Closed)
            {
                z.Width = w; z.X = Math.Min(z.X, span.Right - w);
                z.Height = Math.Min(h, H); z.FullHeight = z.FoldLift = z.InPlaceGrowth = 0;
            }
            else
            {
                ResizeColumn(z, Area(z), new Vector(w - z.Width, h - z.Height), false);
                z.FullHeight = h > z.Height + .01 ? h : 0;
            }
            if (Embedded) prefs.ManualDock = true; else layout.ManualPosition = true;
            d.Close(); Draw(); SaveNow();
        });
        apply.IsDefault = true;
        d.Actions.Children.Add(apply); d.Loaded += (_, _) => { width.Focus(); width.SelectAll(); }; d.ShowDialog();
    }
}
