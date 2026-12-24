namespace DeskZones;

sealed partial class Desktop
{
    // Replan from mouse-down, never from the previous preview. Passing over
    // a stack must not permanently scatter its members along the drag path.
    sealed class ZoneDrag
    {
        readonly Desktop desk;
        readonly Zone source;
        readonly Rect origin;
        readonly Dictionary<Zone,Geometry> initial;
        readonly Dictionary<Zone,Rect> movable = [];
        readonly List<Rect> barriers = [], neighbours = [];
        readonly HashSet<Zone> touched = [];

        internal ZoneDrag(Desktop desk, Zone source, Rect origin)
        {
            this.desk=desk; this.source=source; this.origin=origin;
            initial=new() { [source]=Geometry.Of(source) };
            foreach (var item in desk.layout.Zones)
            {
                if (item==source || !desk.zones.ContainsKey(item.Id)) continue;
                if (desk.Locked(item) || !desk.prefs.AutoYield) barriers.Add(Area(item));
                else
                {
                    initial[item]=Geometry.Of(item);
                    movable[item]=Area(item);
                }
            }
            barriers.AddRange(desk.returned.Values.Select(icon=>icon.Bounds));
            neighbours.AddRange(barriers);
            neighbours.AddRange(movable.Values);
        }

        internal void Move(Vector delta, bool snap)
        {
            var requested=new Rect(origin.Location+delta,origin.Size);
            if (PlacementRules.Target(requested,desk.W,desk.H,neighbours,snap) is not Rect target) return;
            Dictionary<Zone,Rect>? plan=null;
            if (delta.LengthSquared==0) target=origin;
            else if (neighbours.Any(r=>!PlacementRules.Clear(target,r)))
            {
                if (barriers.All(r=>PlacementRules.Clear(target,r))) plan=MakeRoom(target);
                if (plan==null)
                    target=PlacementRules.Place(target,desk.W,desk.H,neighbours,false) ?? origin;
            }
            if (snap && target!=origin)
            {
                var placed=plan==null ? neighbours :
                    barriers.Concat(movable.Select(p=>plan.GetValueOrDefault(p.Key,p.Value))).ToList();
                target=PlacementRules.MatchColumn(target,desk.W,placed);
            }
            foreach (var (item,home) in movable)
                Position(item,plan?.GetValueOrDefault(item,home) ?? home,home);
            Position(source,target,origin);
        }

        Dictionary<Zone,Rect>? MakeRoom(Rect target)
        {
            const double gap=PlacementRules.Gap;
            var hits=movable.Where(p=>!PlacementRules.Clear(p.Value,target)).ToArray();
            if (hits.Length==0) return null;
            // Brush past an edge without sending a whole row across the screen.
            double coverage=hits.Max(p=>{
                var r=p.Value;
                var overlap=Rect.Intersect(target,r);
                return overlap.IsEmpty ? 0 : overlap.Width/Math.Min(target.Width,r.Width) *
                    overlap.Height/Math.Min(target.Height,r.Height);
            });
            if (coverage<=0) return null;
            bool column=Math.Abs(origin.X-target.X)<=PlacementRules.Magnet;
            bool row=Math.Abs(origin.Y-target.Y)<=PlacementRules.Magnet;
            // Straddling two slots: let the previous row settle behind the
            // pointer instead of pushing it through the next row again.
            if (hits.Length>1 && (column || row))
            {
                var split=new Dictionary<Zone,Rect>();
                foreach (var (item,home) in hits)
                {
                    var next=home;
                    if (column)
                        next.Y=home.Top+home.Bottom<target.Top+target.Bottom ? target.Top-gap-home.Height : target.Bottom+gap;
                    else
                        next.X=home.Left+home.Right<target.Left+target.Right ? target.Left-gap-home.Width : target.Right+gap;
                    if (next.Left<0 || next.Top<0 || next.Right>desk.W || next.Bottom>desk.H ||
                        barriers.Any(r=>!PlacementRules.Clear(next,r)) ||
                        split.Values.Any(r=>!PlacementRules.Clear(next,r)) ||
                        movable.Values.Any(r=>PlacementRules.Clear(r,target) && !PlacementRules.Clear(next,r))) break;
                    split[item]=next;
                }
                if (split.Count==hits.Length) return split;
            }
            Dictionary<Zone,Rect>? best=null;
            double score=double.PositiveInfinity;
            // Sweep a single axis in order. A displaced neighbour can push
            // another, consuming existing gaps before it moves the next one.
            foreach (var (horizontal,sign) in new[]{(false,-1),(false,1),(true,-1),(true,1)})
            {
                double Start(Rect r)=>horizontal ? r.Left : r.Top;
                double End(Rect r)=>horizontal ? r.Right : r.Bottom;
                double Leading(Rect r)=>sign>0 ? Start(r) : -End(r);
                double Trailing(Rect r)=>sign>0 ? End(r) : -Start(r);
                var moves=new Dictionary<Zone,Rect>();
                double total=0, furthest=0;
                bool fits=true;
                foreach (var (item,home) in movable.OrderBy(p=>Leading(p.Value)))
                {
                    double shift=PlacementRules.Clear(home,target) ? 0 : Trailing(target)+gap-Leading(home);
                    foreach (var other in moves.Values)
                    {
                        bool sameLane=horizontal
                            ? home.Top<other.Bottom+gap-.001 && other.Top<home.Bottom+gap-.001
                            : home.Left<other.Right+gap-.001 && other.Left<home.Right+gap-.001;
                        if (sameLane) shift=Math.Max(shift,Trailing(other)+gap-Leading(home));
                    }
                    if (shift<=0) continue;
                    var next=home;
                    next.Offset(horizontal ? sign*shift : 0,horizontal ? 0 : sign*shift);
                    if (next.Left<0 || next.Top<0 || next.Right>desk.W || next.Bottom>desk.H ||
                        barriers.Any(r=>!PlacementRules.Clear(next,r))) { fits=false; break; }
                    moves[item]=next;
                    total+=shift;
                    furthest=Math.Max(furthest,shift);
                }
                if (!fits) continue;
                // In a row/column, insert towards the vacancy left by the
                // source once it covers the destination, like home-screen icons.
                bool inLane=horizontal ? row : column;
                bool towardHome=sign*(Start(origin)-Start(target))>0;
                if (coverage>=.55 && inLane && towardHome) return moves;
                double cost=furthest+.12*total;
                if (coverage<.25 && furthest>Math.Max(36,coverage*Math.Max(target.Width,target.Height)*2)) continue;
                if (cost<score) { score=cost; best=moves; }
            }
            if (best!=null || coverage<.25) return best;

            // At a corner or between pins, try separate free spaces, including
            // the source's old footprint. Only publish a complete solution.
            var free=new List<Rect>(barriers) {target};
            free.AddRange(movable.Values.Where(r=>PlacementRules.Clear(r,target)));
            var placements=new Dictionary<Zone,Rect>();
            foreach (var (item,home) in hits.OrderByDescending(p=>p.Value.Width*p.Value.Height))
            {
                if (PlacementRules.Place(home,desk.W,desk.H,free,false) is not Rect next) return null;
                placements[item]=next;
                free.Add(next);
            }
            return placements;
        }

        void Position(Zone item, Rect next, Rect home)
        {
            if (Area(item)==next) return;
            if (next==home) initial[item].Apply(item);
            else
            {
                item.X=next.X; item.Y=next.Y; item.Width=next.Width;
                item.YieldHome=null; item.ClosedSpan=null; item.FoldLift=item.InPlaceGrowth=0;
            }
            touched.Add(item);
            var host=desk.zones[item.Id];
            host.Width=item.Width;
            Canvas.SetLeft(host,item.X); Canvas.SetTop(host,item.Y);
            host.InvalidateVisual();
            if (desk.Embedded) desk.shell!.Move(item.Id,next);
            else if (desk.floating) desk.MoveFloat(item,desk.floats[item.Id]);
        }

        internal void Finish()
        {
            foreach (var item in touched)
                if (desk.zones.GetValueOrDefault(item.Id) is FrostPlate plate)
                    plate.RefreshContrast?.Invoke();
        }
    }
}
