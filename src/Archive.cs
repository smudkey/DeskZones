namespace DeskZones;

sealed class Line(string src, string? parent = null)
{
    public string Id = Guid.NewGuid().ToString("N"), Src = src, Dst = "", Note = "", Error = "", Sub = "", Key = "";
    public string? Parent = parent;
    public Stamp? Expected;
    public bool Selected = true, Manual;
    public string? Previous;
    public bool Valid => Error.Length == 0 && Expected != null;
    public string File => Path.GetFileName(Src);
}
sealed class Plan(string root, int revision, List<Line> rows, bool undo = false)
{
    public readonly string Id = Guid.NewGuid().ToString("N");
    public readonly DateTime Until = DateTime.UtcNow.AddMinutes(10);
    public readonly int Revision = revision;
    public readonly List<Line> Rows = rows;
    public List<Operation>? Completed;
    public readonly bool Undo = undo;
    public readonly string Root = root;
}
record Operation(string Id, string Src, string Dst, Stamp Stamp, string State, string Reason, bool Taken);
record Batch(string Id, DateTime When, bool Undo, int Count, int Skips);
record ArchivedFile(Batch Batch, string OpId, string Original, string Target, Stamp Stamp)
{
    public bool Matches(string path)
    {
        try { return Guard.Stat(path) == Stamp; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    public void Verify() => Guard.Check(Matches(Target), "文件已变化或不可访问，请在归档记录中核对位置。");
}
sealed class Archive(Store s, Paths p)
{
    readonly object gate = new();
    public static string Describe(Exception e) => e is SqliteException ? "记录库不可写，请检查磁盘空间与权限" : e.Message;
    public Plan Suggest(IEnumerable<Entry> items, Prefs prefs, Plan? draft = null, Line? reset = null)
    {
        List<Line> lines = []; var now = DateTime.UtcNow;
        foreach (var e in items.DistinctBy(x => x.Key))
        {
            var l = new Line(e.Path); lines.Add(l);
            if (prefs.Fixed.Contains(e.Key)) { l.Note = "已固定"; continue; }
            var matches = prefs.Rules.Where(r => r.Applies(e, now)).OrderByDescending(r => r.Match.Length > 0).ThenByDescending(r => r.Priority).ToList();
            if (matches.Count == 0) { l.Note = "未匹配"; continue; }
            var t = matches[0];
            if (matches.Any(r => (r.Match.Length > 0) == (t.Match.Length > 0) && r.Priority == t.Priority && !Guard.Same(r.Dest, t.Dest))) { l.Note = "规则冲突"; continue; }
            l.Sub = t.Dest;
            l.Note = t.Match.Length > 0 ? "项目：" + t.Match : t.Days > 0 ? $"{t.Days} 天前" : e.Ext;
            if (matches.Count > 1) l.Note += "（优先）";
        }
        if (draft != null)
        {
            var old = draft.Rows.ToDictionary(r => r.Src, StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines)
            {
                if (!old.TryGetValue(l.Src, out var prior)) continue;
                l.Selected = prior.Selected;
                l.Expected = prior.Expected; // A replaced source must not inherit a prior approval.
                if (prior.Manual && prior != reset)
                {
                    l.Manual = true; l.Sub = prior.Sub; l.Note = prior.Note;
                }
                else if (prior.Sub != l.Sub || draft.Root != prefs.Target)
                    l.Previous = prior.Sub;
            }
        }
        var plan = new Plan(prefs.Target, prefs.Revision, lines); CheckRows(plan, prefs); return plan;
    }
    public void CheckRows(Plan plan, Prefs prefs)
    {
        foreach (var l in plan.Rows)
        {
            l.Error = "";
            try
            {
                if (!plan.Undo)
                {
                    Guard.Check(!prefs.Fixed.Contains(Entry.Identity(l.Src)), "已固定");
                    Guard.Check(Guard.Relative(l.Sub), "需选择分类"); l.Dst = Path.Combine(plan.Root, l.Sub.Replace('/', '\\'), l.File);
                }
                var result = Guard.Inspect(p, l.Src, l.Dst, plan.Root, plan.Undo, false, l.Expected);
                l.Expected = result.Item1; l.Key = result.Item2;
            }
            catch (Exception e) { l.Error = Describe(e); }
        }
        foreach (var group in plan.Rows.Where(l => l.Valid).GroupBy(l => l.Dst, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            foreach (var l in group) l.Error = "本批次重名";
    }
    public List<Batch> History()
    {
        using var db = s.Open(); using var q = Store.Query(db, "SELECT id,t,undo,total,skipped FROM batches ORDER BY t DESC"); using var r = q.ExecuteReader();
        List<Batch> a = []; while (r.Read()) a.Add(new(r.GetString(0), new DateTime(r.GetInt64(1), DateTimeKind.Utc).ToLocalTime(), r.GetBoolean(2), r.GetInt32(3), r.GetInt32(4))); return a;
    }
    public List<Operation> Ops(string batch)
    {
        using var db = s.Open(); using var q = Store.Query(db, """
  SELECT id,src,dst,stamp,status,reason,EXISTS(SELECT 1 FROM ops c WHERE c.parent=o.id AND c.status IN ('queued','intent','moved','review')) FROM ops o WHERE batch=@p0 ORDER BY rowid
  """, batch); using var r = q.ExecuteReader(); List<Operation> a = [];
        while (r.Read()) a.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), JsonSerializer.Deserialize<Stamp>(r.GetString(3))!, r.GetString(4), r.GetString(5), r.GetBoolean(6)));
        return a;
    }
    public Plan Reverse(Batch b, Prefs prefs, string? only = null)
    {
        Guard.Check(!b.Undo, "不能撤销恢复记录");
        var ops = Ops(b.Id).Where(o => o.State == "moved" && !o.Taken && (only == null || o.Id == only)).ToArray();
        Guard.Check(ops.Length > 0, "没有可撤销的项目");
        using var db = s.Open(); using var q = Store.Query(db, "SELECT v FROM state WHERE k=@p0", "root:" + b.Id);
        var plan = new Plan((string)q.ExecuteScalar()!, prefs.Revision, ops.Select(o => new Line(o.Dst, o.Id) { Expected = o.Stamp, Dst = o.Src, Note = "移回桌面", Selected = only != null }).ToList(), true);
        CheckRows(plan, prefs); return plan;
    }
    public List<(string Name, string Reason)> Omissions(string id)
    {
        using var db = s.Open();
        using var q = Store.Query(db, "SELECT name,reason FROM omissions WHERE batch=@p0 ORDER BY rowid", id);
        using var r = q.ExecuteReader(); List<(string, string)> rows = [];
        while (r.Read()) rows.Add((r.GetString(0), r.GetString(1)));
        return rows;
    }
    public List<Entry> RecentFiles(CancellationToken token = default)
    {
        using var db = s.Open();
        using var q = Store.Query(db, """
            SELECT b.id,b.t,b.total,b.skipped,o.id,o.src,o.dst,o.stamp
            FROM batches b JOIN ops o ON o.batch=b.id
            WHERE b.undo=0 AND b.t>=@p0 AND o.status='moved'
            AND NOT EXISTS (SELECT 1 FROM ops c WHERE c.parent=o.id AND c.status IN ('queued','intent','moved','review'))
            ORDER BY b.t DESC, o.rowid DESC
            """, DateTime.UtcNow.AddDays(-30).Ticks);
        using var r = q.ExecuteReader(); List<Entry> entries = [];
        while (r.Read())
        {
            token.ThrowIfCancellationRequested();
            var b = new Batch(r.GetString(0), new DateTime(r.GetInt64(1), DateTimeKind.Utc).ToLocalTime(), false, r.GetInt32(2), r.GetInt32(3));
            var item = new ArchivedFile(b, r.GetString(4), r.GetString(5), r.GetString(6), JsonSerializer.Deserialize<Stamp>(r.GetString(7))!);
            entries.Add(new Entry(item.Target, "近期归档", false, DateTime.FromFileTimeUtc(item.Stamp.Modified)) { ArchiveItem = item });
        }
        return entries;
    }
    void Mark(string id, string state, string message = "") => s.Run("UPDATE ops SET status=@p0,reason=@p1 WHERE id=@p2", state, message, id);
    public void Recover()
    {
        lock (gate)
        {
            foreach (var b in History()) foreach (var o in Ops(b.Id).Where(o => o.State is "intent" or "review")) Reconcile(o.Id, o.Src, o.Dst, o.Stamp, "操作中断，未移动");
            s.Run("""
   CREATE TEMP TABLE IF NOT EXISTS oldb(id TEXT PRIMARY KEY);
   DELETE FROM oldb;
   INSERT INTO oldb SELECT id FROM batches WHERE t<@p0 AND id NOT IN(SELECT batch FROM ops WHERE status IN('review','intent','queued'));
   DELETE FROM oldb WHERE id IN (SELECT a.batch FROM ops a JOIN ops b ON b.parent=a.id WHERE b.batch NOT IN (SELECT id FROM oldb));
   DELETE FROM state WHERE k IN (SELECT 'root:'||id FROM oldb);
   DELETE FROM ops WHERE batch IN(SELECT id FROM oldb);
   DELETE FROM batches WHERE id IN(SELECT id FROM oldb);
   """, DateTime.UtcNow.AddDays(-30).Ticks);
        }
    }
    void Reconcile(string id, string src, string dst, Stamp st, string reason)
    {
        string state = "review";
        try
        {
            if (Guard.Exists(src) && !Guard.Exists(dst) && Guard.Stat(src) == st) state = "failed";
            if (!Guard.Exists(src) && Guard.Exists(dst) && Guard.Stat(dst) == st) state = "moved";
        }
        catch { }
        Mark(id, state, state == "moved" ? "已核对" : state == "review" ? "请核对两端路径" : reason);
    }
    public List<Operation> Execute(Plan plan, Prefs prefs, CancellationToken cancel = default, Action<int>? progress = null)
    {
        lock (gate)
        {
            using var db = s.Open();
            using var prior = Store.Query(db, "SELECT id FROM batches WHERE id=@p0", plan.Id);
            if (prior.ExecuteScalar() != null) return Ops(plan.Id);
            Guard.Check(DateTime.UtcNow <= plan.Until && prefs.Revision == plan.Revision, "计划已过期，请重新预览");
            var a = plan.Rows.Where(l => l.Valid && l.Selected).ToArray();
            Guard.Check(a.Length is > 0 and <= 200, "请选择 1 至 200 项");
            using (var tx = db.BeginTransaction())
            {
                void Run(string sql, params object?[] args) { using var q = Store.Query(db, sql, args); q.Transaction = tx; q.ExecuteNonQuery(); }
                Run("INSERT INTO batches VALUES(@p0,@p1,@p2,@p3,@p4)", plan.Id, DateTime.UtcNow.Ticks, plan.Undo, a.Length, plan.Rows.Count - a.Length);
                Run("INSERT INTO state VALUES(@p0,@p1)", "root:" + plan.Id, plan.Root);
                foreach (var l in a) Run("INSERT INTO ops VALUES(@p0,@p1,@p2,@p3,@p4,'queued','',@p5)", l.Id, plan.Id, l.Src, l.Dst, JsonSerializer.Serialize(l.Expected), l.Parent);
                foreach (var l in plan.Rows.Where(l => !l.Valid || !l.Selected))
                    Run("INSERT INTO omissions VALUES(@p0,@p1,@p2)", plan.Id, l.File, l.Valid ? "未勾选" : l.Error);
                tx.Commit();
            }
            int count = 0;
            foreach (var l in a)
            {
                if (cancel.IsCancellationRequested) { Mark(l.Id, "stopped", "已停止"); continue; }
                bool intent = false;
                try
                {
                    if (!plan.Undo) Guard.Check(!prefs.Fixed.Contains(Entry.Identity(l.Src)), "已固定");
                    Guard.Inspect(p, l.Src, l.Dst, plan.Root, plan.Undo, true, l.Expected, l.Key, () => { Mark(l.Id, "intent"); intent = true; });
                    Mark(l.Id, "moved");
                }
                catch (SqliteException) { throw; }
                catch (Exception e)
                {
                    if (intent) Reconcile(l.Id, l.Src, l.Dst, l.Expected!, Describe(e));
                    else Mark(l.Id, "skipped", Describe(e));
                }
                progress?.Invoke(++count);
            }
            return Ops(plan.Id);
        }
    }
}

