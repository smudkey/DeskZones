namespace DeskZones;

sealed partial class Desktop
{
    // Build the chain from the visible rectangles before changing the source height.
    // The overlap test tolerates different widths and small horizontal offsets.
    sealed record ColumnFlow(List<Zone> Below, List<Rect> Fixed, double Down, double Up, double Headroom, double Growth)
    {
        public void Shift(Zone source, double dy)
        {
            // Once the last row reaches a boundary, growth can still consume the
            // gap above the first follower. Undo that part without moving the rows.
            if (dy > 0)
            {
                double travel = Math.Min(dy, Down);
                source.InPlaceGrowth += dy - travel;
                dy = travel;
            }
            else
            {
                double released = Math.Min(source.InPlaceGrowth, -dy);
                source.InPlaceGrowth -= released;
                dy = Math.Max(-Up, dy + released);
            }
            foreach (var item in Below) item.Y += dy;
        }
    }

    ColumnFlow FlowBelow(Zone source, double referenceWidth, Rect? proposed = null)
    {
        var here = proposed ?? Area(source);
        var visible = layout.Zones.Where(z => z != source && zones.ContainsKey(z.Id)).ToList();
        var below = new List<Zone>();
        foreach (var item in visible.Where(t => t.Y >= here.Bottom - .001).OrderBy(t => t.Y))
        {
            double overlap = Math.Min(here.X + referenceWidth, item.X + item.Width) - Math.Max(here.X, item.X);
            if (overlap < Math.Min(referenceWidth, item.Width) * .60) continue;
            // A per-zone pin is an anchor. Global lock prevents manual dragging, not folding.
            if (item.Locked) break;
            below.Add(item);
        }
        var stationary = visible.Except(below).Select(Area).ToList();
        return MeasureFlow(here, below, stationary);
    }

    ColumnFlow MeasureFlow(Rect here, List<Zone> below, List<Rect> stationary)
    {
        const double gap = PlacementRules.Gap;
        double down = H - here.Bottom, up = double.PositiveInfinity, headroom = here.Top;
        void Limits(Rect rect, bool head)
        {
            down = Math.Min(down, H - rect.Bottom);
            double clearance = rect.Top;
            foreach (var other in stationary)
            {
                if (rect.Right + gap <= other.Left + .001 || other.Right + gap <= rect.Left + .001) continue;
                if (other.Top >= rect.Bottom) down = Math.Min(down, other.Top - gap - rect.Bottom);
                if (other.Bottom <= rect.Top) clearance = Math.Min(clearance, rect.Top - gap - other.Bottom);
            }
            if (head) headroom = clearance;
            else up = Math.Min(up, clearance);
        }
        Limits(here, true);
        double headLimit = Math.Max(0, down);
        foreach (var item in below) Limits(Area(item), false);
        double travel = Math.Max(0, down);
        double slack = below.Count == 0 ? 0 : Math.Max(0, below[0].Y - gap - here.Bottom);
        return new(below, stationary, travel, Math.Max(0, up), Math.Max(0, headroom),
            Math.Min(headLimit, travel + slack));
    }

    // A neighbouring column can be a few DIPs wider below its first row. Keep
    // the same column and the required gap, preferring a small shift to a resize.
    Rect OpeningLane(Rect title, double desired, List<Rect> obstacles)
    {
        const double gap = PlacementRules.Gap, tolerance = PlacementRules.Magnet;
        double left = 0, right = W;
        foreach (var b in obstacles)
        {
            if (b.Bottom + gap <= title.Top + .001 || b.Top >= title.Top + desired + gap - .001) continue;
            if (b.Right <= title.Left + tolerance) left = Math.Max(left, b.Right + gap);
            if (b.Left >= title.Right - tolerance) right = Math.Min(right, b.Left - gap);
        }
        double width = Math.Min(title.Width, right - left);
        if (width < 240) return title;
        double x = Math.Clamp(title.X, left, Math.Max(left, right - width));
        var candidate = new Rect(x, title.Top, width, title.Height);
        return obstacles.All(b => PlacementRules.Clear(candidate, b)) ? candidate : title;
    }

    bool ToggleColumn(Zone z, ColumnFlow flow)
    {
        var before = Area(z);
        if (z.Closed)
        {
            // At the bottom use a scrollable panel. Only lift the header if even
            // the minimum open height would not fit; remember that lift for closing.
            double desired = Math.Max(112, z.Height);
            var lane = before;
            if (before.Height + flow.Growth < desired && !Locked(z))
            {
                var fit = OpeningLane(before, desired, flow.Fixed);
                if (fit != before)
                {
                    var alternate = FlowBelow(z, fit.Width, fit);
                    if (alternate.Growth > flow.Growth) { lane = fit; flow = alternate; }
                }
            }
            var moves = new Dictionary<Zone, Rect>();
            if (flow.Growth < desired - before.Height)
                flow = ClearCrossingZones(z, lane, desired, flow, moves);
            double available = before.Height + flow.Growth;
            double lift = available < 112 ? Math.Min(desired - available, z.Locked ? 0 : flow.Headroom) : 0;
            double height = Math.Min(desired, available + lift);
            if (height < 112)
            {
                Flash(L("下方空间不足，请先收起同列其他分区或解锁相邻分区。"));
                return false;
            }
            foreach (var (item, destination) in moves)
            {
                item.YieldHome ??= new(item.X, item.Y);
                item.X = destination.X;
                item.Y = destination.Y;
            }
            z.ClosedSpan = lane == before ? null : new(before.X, before.Width);
            z.X = lane.X; z.Width = lane.Width;
            z.InPlaceGrowth = 0;
            z.FoldLift = lift;
            z.FullHeight = height < desired ? desired : 0;
            z.Y -= lift; z.Height = height; z.Closed = false;
        }
        else
        {
            z.Closed = true;
            if (!z.Locked) z.Y += Math.Min(z.FoldLift, before.Height - Area(z).Height);
            if (z.FullHeight > 0) z.Height = z.FullHeight;
            z.FullHeight = z.FoldLift = 0;
        }
        flow.Shift(z, Area(z).Bottom - before.Bottom);
        if (z.Closed)
        {
            if (z.ClosedSpan is { } span && !Locked(z))
            {
                var restored = new Rect(span.X, z.Y, span.Width, Area(z).Height);
                if (restored.Left >= 0 && restored.Right <= W + .001 &&
                    layout.Zones.Where(t => t != z && zones.ContainsKey(t.Id)).All(t => PlacementRules.Clear(restored, Area(t))))
                { z.X = span.X; z.Width = span.Width; }
            }
            z.ClosedSpan = null;
            z.InPlaceGrowth = 0;
            RestoreYieldedZones();
        }
        return true;
    }

    void ResizeColumn(Zone z, Rect origin, Vector delta, bool snap)
    {
        var current = Area(z);
        var flow = FlowBelow(z, origin.Width);
        var size = new Size(Math.Max(0, origin.Width + delta.X), Math.Max(0, origin.Height + delta.Y));
        if (snap) size.Width = Math.Max(240, ColumnEdge(z, origin.Left + size.Width, false) - origin.Left);
        var next = PlacementRules.Resize(current, size, W, current.Bottom + flow.Growth, flow.Fixed, snap);
        if (next == current) return;
        if (next.Width != current.Width) z.ClosedSpan = null;
        z.Width = next.Width; z.Height = next.Height;
        if (next.Height == current.Height) return;
        z.FullHeight = 0; z.FoldLift = 0;
        flow.Shift(z, next.Height - current.Height);
        // Keep the captured grip alive. Move just the affected hosts until mouse-up.
        foreach (var item in flow.Below)
        {
            Canvas.SetTop(zones[item.Id], item.Y);
            if (Embedded) shell!.Move(item.Id, Area(item));
            else if (floating) MoveFloat(item, floats[item.Id]);
        }
    }
}
