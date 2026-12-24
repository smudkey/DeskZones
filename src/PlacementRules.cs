namespace DeskZones;

// All distances are work-area DIPs, including on the native Explorer host.
static class PlacementRules
{
    internal const double Gap = 10, Magnet = 12;
    internal static bool Clear(Rect a, Rect b) =>
        a.Right + Gap <= b.Left + .001 || b.Right + Gap <= a.Left + .001 ||
        a.Bottom + Gap <= b.Top + .001 || b.Bottom + Gap <= a.Top + .001;

    static double Align(double value, double end, IEnumerable<double> targets)
    {
        double nearest = value, distance = Magnet + .001;
        void Consider(double target)
        {
            if (target < 0 || target > end || Math.Abs(target - value) >= distance) return;
            nearest = target; distance = Math.Abs(target - value);
        }
        Consider(0); Consider(end);
        foreach (var t in targets) Consider(t);
        return nearest;
    }

    internal static Rect? Target(Rect wanted, double width, double height, List<Rect> taken, bool snap)
    {
        double w = wanted.Width, h = wanted.Height, maxX = width - w, maxY = height - h;
        if (maxX < 0 || maxY < 0) return null;
        double x = Math.Clamp(wanted.X, 0, maxX), y = Math.Clamp(wanted.Y, 0, maxY);
        if (snap)
        {
            var near = taken.Where(b => b.Left <= x + w + Magnet + Gap && b.Right >= x - Magnet - Gap &&
                b.Top <= y + h + Magnet + Gap && b.Bottom >= y - Magnet - Gap).ToList();
            x = Align(x, maxX, near.SelectMany(b => new[] { b.Left, b.Right - w, b.Right + Gap, b.Left - w - Gap }));
            y = Align(y, maxY, near.SelectMany(b => new[] { b.Top, b.Bottom - h, b.Bottom + Gap, b.Top - h - Gap }));
        }
        return new Rect(x, y, w, h);
    }

    // The nearest free rectangle either keeps the requested coordinate or touches a barrier.
    internal static Rect? Place(Rect wanted, double width, double height, List<Rect> taken, bool snap)
    {
        if (Target(wanted,width,height,taken,snap) is not Rect target) return null;
        if (taken.All(b => Clear(target, b))) return target;

        double x=target.X, y=target.Y, w=target.Width, h=target.Height, maxX=width-w, maxY=height-h;
        Rect? best = null; double score = double.PositiveInfinity;
        var xs = new HashSet<double> { x, 0, maxX };
        var ys = new HashSet<double> { y, 0, maxY };
        foreach (var b in taken)
        {
            xs.Add(b.Right + Gap); xs.Add(b.Left - Gap - w);
            ys.Add(b.Bottom + Gap); ys.Add(b.Top - Gap - h);
        }
        foreach (double left in xs)
        {
            double dx = (left - x) * (left - x);
            if (left < 0 || left > maxX || dx >= score) continue;
            foreach (double top in ys)
            {
                double d = dx + (top - y) * (top - y);
                if (d >= score || top < 0 || top > maxY) continue;
                var area = new Rect(left, top, w, h);
                if (taken.All(b => Clear(area, b))) { best = area; score = d; }
            }
        }
        return best;
    }

    // A vertical stack shares both edges, not just whichever edge was closest.
    // Keep the original rectangle if widening it would encroach on another column.
    internal static Rect MatchColumn(Rect area, double width, List<Rect> taken)
    {
        double distance(Rect b) => Math.Max(b.Top - area.Bottom, area.Top - b.Bottom);
        double offset(Rect b) => Math.Min(Math.Min(Math.Abs(b.Left - area.Left), Math.Abs(b.Right - area.Right)),
            Math.Abs((b.Left + b.Right - area.Left - area.Right) / 2));
        foreach (var b in taken.Where(b => distance(b) >= Gap - .001 && offset(b) <= Magnet &&
            b.Width >= 240 && b.Left >= 0 && b.Right <= width && Math.Min(b.Width, area.Width) >= Math.Max(b.Width, area.Width) * .65)
            .OrderBy(distance).ThenBy(offset))
        {
            if ((area.Left == 0 && b.Left != 0) || (area.Right == width && b.Right != width)) continue;
            var aligned = new Rect(b.Left, area.Top, b.Width, area.Height);
            if (taken.All(other => Clear(aligned, other))) return aligned;
        }
        return area;
    }

    // Resizing never moves the top-left corner. Each axis is limited by the nearest blocker.
    internal static Rect Resize(Rect current, Size requested, double width, double height, List<Rect> taken, bool snap)
    {
        double x = current.Left, y = current.Top;
        double right = width, bottom = height;
        foreach (var b in taken)
            if (b.Left >= x && y < b.Bottom + Gap && current.Bottom + Gap > b.Top + .001)
                right = Math.Min(right, b.Left - Gap);
        double w = Math.Clamp(requested.Width, 240, Math.Max(240, right - x));
        if (snap && right - x - w <= Magnet) w = Math.Max(240, right - x);
        foreach (var b in taken)
            if (b.Top >= y && x < b.Right + Gap && x + w + Gap > b.Left + .001)
                bottom = Math.Min(bottom, b.Top - Gap);
        double h = Math.Clamp(requested.Height, 112, Math.Max(112, bottom - y));
        if (snap && bottom - y - h <= Magnet) h = Math.Max(112, bottom - y);
        var area = new Rect(x, y, w, h);
        return taken.All(b => Clear(area, b)) ? area : current;
    }
}

sealed partial class Desktop
{
    bool alignLoadedEdges;
    Zone? expanded;
    readonly List<Zone> waitingZones = [];
    // Preserve positions that already fit. Honour locked zones before moving any other zone.
    List<Zone> ResolveLayout(List<Zone> visible)
    {
        if (W < 240 || H < 112 || layout.Hidden) return [];
        var priority = expanded; expanded = null;
        var previouslyWaiting = waitingZones.ToHashSet();
        waitingZones.Clear();
        var placed = returned.Values.Select(i=>i.Bounds).Where(b=>b.IntersectsWith(new Rect(0,0,W,H))).ToList();
        if (placed.Count != 0 && visible.Any(z => Locked(z) && placed.Any(b => !PlacementRules.Clear(b,Area(z)))))
        {
            // Do not move a locked zone to accommodate a returned icon.
            missingSpots = true;
            placed.Clear();
        }
        var order = visible.OrderByDescending(z => z == priority && previouslyWaiting.Contains(z)).ThenByDescending(z => z.Locked).ThenByDescending(z => z == priority)
            .ThenByDescending(z => prefs.LockAll && zones.ContainsKey(z.Id)).ThenBy(z => previouslyWaiting.Contains(z)).ToList();
        bool changed = false;
        foreach (var z in order)
        {
            var old = Geometry.Of(z); Clamp(z);
            Rect wanted = Area(z);
            var position = PlacementRules.Place(wanted, W, H, placed, false);
            if (position == null && !z.Locked)
            {
                // A smaller, scrollable content area beats hiding a title bar.
                foreach (var size in new[] { new Size(z.Width, 138), new Size(240, 138), new Size(240, 112) })
                {
                    var small = new Rect(z.X, z.Y, Math.Min(size.Width, wanted.Width), Math.Min(size.Height, wanted.Height));
                    position = PlacementRules.Place(small, W, H, placed, false);
                    if (position != null) break;
                }
            }
            if (position == null)
            {
                // Keep all items accessible even on a very small screen.
                waitingZones.Add(z); continue;
            }
            var p = position.Value;
            z.X = p.X; z.Y = p.Y; z.Width = p.Width;
            if (!z.Closed) z.Height = p.Height;
            if (old != Geometry.Of(z)) changed = true;
            placed.Add(p);
        }
        if (alignLoadedEdges && placed.Count > 0)
        {
            alignLoadedEdges = false;
            if (prefs.SnapEdges && !prefs.LockAll)
            {
                var anchors = new List<Rect>();
                foreach (var z in order.Where(z => !waitingZones.Contains(z)).OrderByDescending(z => z.Locked).ThenBy(z => z.Y))
                {
                    var r = Area(z);
                    if (!z.Locked && z.ClosedSpan == null && z.YieldHome == null)
                    {
                        var match = anchors.FirstOrDefault(b => Math.Abs(b.Left - r.Left) <= PlacementRules.Magnet &&
                            Math.Abs(b.Right - r.Right) <= PlacementRules.Magnet);
                        if (match.Width >= 240 && (match.X != r.X || match.Width != r.Width))
                        {
                            var candidate = new Rect(match.X, r.Y, match.Width, r.Height);
                            if (placed.All(b => b == r || PlacementRules.Clear(candidate, b)))
                            {
                                placed[placed.IndexOf(r)] = candidate;
                                z.X = candidate.X; z.Width = candidate.Width; changed = true;
                            }
                        }
                    }
                    anchors.Add(Area(z));
                }
            }
        }
        if (changed) Save();
        if (waitingZones.Any(z => !previouslyWaiting.Contains(z)))
            Flash(F("空间不足，{0} 个分区可从托盘“显示其他分区”切换。", waitingZones.Count));
        return waitingZones.Count == 0 ? visible : visible.Except(waitingZones).ToList();
    }

    void PickWaitingZone()
    {
        if (waitingZones.Count == 0) { Flash(L("所有分区均已显示")); return; }
        var d = new Sheet(this, L("显示其他分区"), 660, 480);
        d.Top(Hint(L("当前可用空间不足。选择要优先显示的分区，或缩小已显示的分区。")));
        var rows = Col(); d.List(rows);
        foreach (var z in waitingZones.ToArray())
        {
            var btn = Btn(z.Caption, () => { d.Close(); expanded = z; Draw(); Save(); });
            btn.Margin = new(0, 3, 0, 3); rows.Children.Add(btn);
        }
        d.ShowDialog();
    }

    double ColumnEdge(Zone z, double edge, bool left)
    {
        return layout.Zones.Where(t => t != z && zones.ContainsKey(t.Id) &&
                (Area(t).Bottom <= z.Y || Area(z).Bottom <= t.Y) &&
                Math.Abs(left ? Area(t).Right - Area(z).Right : t.X - z.X) < .01)
            .Select(t => left ? t.X : t.X + t.Width)
            .Where(x => Math.Abs(x - edge) <= PlacementRules.Magnet)
            .OrderBy(x => Math.Abs(x - edge)).FirstOrDefault(edge);
    }
    void DragZone(Zone z, Rect origin, Vector delta, bool sizing, bool snap, bool left = false, ZoneDrag? drag = null)
    {
        if (Locked(z)) return;
        if (sizing && z.Closed) { ResizeTitle(z, origin, delta.X, left, snap); return; }
        if (sizing) { ResizeColumn(z, origin, delta, snap); return; }
        (drag ?? new ZoneDrag(this,z,origin)).Move(delta,snap);
    }

    void ApplyOpacity(Border border, bool active)
    {
        double idle = SystemParameters.HighContrast ? 1 : Math.Clamp(prefs.IdleOpacity, 70, 100) / 100d;
        double target = active ? 1 : idle;
        if (border.Background.IsFrozen) border.Background = border.Background.Clone();
        var paper = border.Background;
        double from = paper.Opacity;
        paper.Opacity = target;
        if (!Motion.Enabled || idle == 1 || Math.Abs(target - from) < .001)
        {
            paper.BeginAnimation(Brush.OpacityProperty, null);
            return;
        }
        var fade = new System.Windows.Media.Animation.DoubleAnimation(from, target,
            TimeSpan.FromMilliseconds(active ? 90 : 230)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
        paper.BeginAnimation(Brush.OpacityProperty, fade);
    }

    void HoverStyle(Border border)
    {
        border.Background = border.Background.Clone();
        border.Background.Opacity = SystemParameters.HighContrast ? 1 : Math.Clamp(prefs.IdleOpacity, 70, 100) / 100d;
        void Set(bool active) => ApplyOpacity(border, active);
        void Update() => Set(border.IsMouseOver || border.IsMouseCaptureWithin || border.IsKeyboardFocusWithin);
        border.Loaded += (_, _) => Update();
        border.MouseEnter += (_, _) => Set(true);
        border.MouseLeave += (_, _) => Set(border.IsMouseCaptureWithin || border.IsKeyboardFocusWithin);
        border.IsKeyboardFocusWithinChanged += (_, _) => Update();
        border.IsMouseCaptureWithinChanged += (_, _) => Update();
    }
}
