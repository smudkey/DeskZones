namespace DeskZones;

sealed partial class Desktop
{
    // Aligned neighbours still follow the header vertically. A staggered zone may
    // straddle the path of any one of those neighbours without being in the column.
    ColumnFlow ClearCrossingZones(Zone source, Rect lane, double desired, ColumnFlow flow,
        Dictionary<Zone, Rect> moves)
    {
        const double gap = PlacementRules.Gap;
        var crossing = layout.Zones.Where(t => t != source && zones.ContainsKey(t.Id) && !t.Locked &&
            t.Y >= lane.Bottom - .001 && flow.Fixed.Contains(Area(t)) &&
            Math.Min(lane.Right, Area(t).Right) - Math.Max(lane.Left, t.X) < Math.Min(lane.Width, t.Width) * .60)
            .ToList();
        if (crossing.Count == 0) return flow;

        // Compute the swept rectangles of the header and its followers, not just
        // the expanded header. Do not write geometry until the entire plan fits.
        var fixedRects = flow.Fixed.ToList();
        var free = MeasureFlow(lane, flow.Below, fixedRects.Except(crossing.Select(Area)).ToList());
        double growth = Math.Min(desired - lane.Height, free.Growth);
        if (growth <= flow.Growth + .001) return flow;
        double travel = Math.Min(growth, free.Down);
        var path = new List<Rect> { new(lane.X, lane.Y, lane.Width, lane.Height + growth) };
        path.AddRange(flow.Below.Select(Area).Select(r => new Rect(r.X, r.Y, r.Width, r.Height + travel)));
        // Keep room for slightly wider headers above the opening row as well:
        // opening the bottom row first must not force a later row to shrink.
        var column = path.Concat(flow.Fixed.Where(r => r.Bottom <= lane.Top &&
            Math.Abs(r.Left - lane.Left) <= PlacementRules.Magnet &&
            Math.Abs(r.Right - lane.Right) <= PlacementRules.Magnet)).ToList();
        double left = column.Min(r => r.Left), right = column.Max(r => r.Right);
        foreach (var item in crossing)
        {
            var old = Area(item);
            if (path.All(r => PlacementRules.Clear(old, r))) continue;
            fixedRects.Remove(old);
            // Prefer a neighbouring lane at the same height. On narrow screens
            // use any vertical travel still available below the stack.
            var side = new[] { left - gap - old.Width, right + gap }.OrderBy(x => Math.Abs(x - old.X));
            var choices = side.Select(x => new Rect(x, old.Y, old.Width, old.Height))
                .Append(new Rect(old.X, Math.Min(old.Y + growth, H - old.Height), old.Width, old.Height));
            foreach (var next in choices)
            {
                if (next.Left < 0 || next.Right > W + .001 || next.Top < old.Top || next.Bottom > H + .001 ||
                    !fixedRects.All(r => PlacementRules.Clear(next, r))) continue;
                if (next.X != old.X && !path.All(r => PlacementRules.Clear(next, r))) continue;
                if (next != old) moves[item] = next;
                break;
            }
            fixedRects.Add(moves.GetValueOrDefault(item, old));
        }
        var plan = MeasureFlow(lane, flow.Below, fixedRects);
        if (plan.Growth > flow.Growth + .001) return plan;
        moves.Clear();
        return flow;
    }

    void RestoreYieldedZones()
    {
        var visible = layout.Zones.Where(z => zones.ContainsKey(z.Id)).ToList();
        foreach (var item in visible)
        {
            if (item.YieldHome is not { } home || item.Locked) continue;
            var target = new Rect(home.X, home.Y, item.Width, Area(item).Height);
            if (target.Left < 0 || target.Top < 0 || target.Right > W + .001 || target.Bottom > H + .001 ||
                visible.Any(t => t != item && !PlacementRules.Clear(target, Area(t)))) continue;
            item.X = home.X;
            item.Y = home.Y;
            item.YieldHome = null;
        }
    }
}
