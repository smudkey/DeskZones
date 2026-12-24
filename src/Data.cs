global using System;
global using System.Collections.Generic;
global using System.Linq;
global using System.IO;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Text;
global using System.Text.Json;
global using System.Runtime.InteropServices;
global using System.Diagnostics;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Input;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Threading;
global using System.Windows.Interop;
global using Microsoft.Data.Sqlite;
global using Forms = System.Windows.Forms;
global using static DeskZones.UI;

namespace DeskZones;

sealed record FolderTab(string Name, string Root, string Sub = "")
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Color { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Folder => Sub.Length == 0 ? Root : Sub;
}

sealed record YieldPoint(double X, double Y);
sealed record FoldSpan(double X, double Width);

sealed class Zone
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Root { get; set; } = "";
    public string Sub { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 380;
    public double Height { get; set; } = 250;
    public bool Closed { get; set; }
    public YieldPoint? YieldHome { get; set; }
    public FoldSpan? ClosedSpan { get; set; }
    public double InPlaceGrowth { get; set; }
    public double FoldLift { get; set; }
    public double FullHeight { get; set; }
    public bool? UserFold { get; set; }
    public string Finish { get; set; } = "";
    public bool Locked { get; set; }
    public string Display { get; set; } = "auto";
    public string Sort { get; set; } = "auto";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Caption => Calendar ? L("日历与时间") : Clock ? L("时钟") : Journal ? L("待办与速记") : (Id,Name) is ("fav","常用应用") or ("apps","更多应用") or ("inbox","收件区") or ("dirs","桌面文件夹") or ("tools","程序与脚本") or ("public","公共文件") ? L(Name) : Name;
    public string TabCaption(int i) => i == 0 && HasHome && FirstTabName == "" ? Caption : At(i).Name;
    [System.Text.Json.Serialization.JsonIgnore] public bool Journal => Id == "journal-zone";
    [System.Text.Json.Serialization.JsonIgnore] public bool Calendar => Id == "calendar-zone";
    [System.Text.Json.Serialization.JsonIgnore] public bool Clock => Id == "clock-zone";
    [System.Text.Json.Serialization.JsonIgnore] public bool Widget => Journal || Calendar || Clock;
    public bool TwelveHour { get; set; }
    public bool NotesPage { get; set; }
    public bool Builtin => Id.Length < 10;
    // Page zero stays compatible with old layouts: a desktop group or the original folder mapping.
    public List<FolderTab> Tabs { get; set; } = [];
    public int TabIndex { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public int FirstVisibleTab { get; set; }
    public string FirstId { get; set; } = Guid.NewGuid().ToString("N");
    public string FirstColor { get; set; } = "";
    public string FirstTabName { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public bool HasHome => Root.Length == 0;
    [System.Text.Json.Serialization.JsonIgnore] public int Page => TabIndex >= 0 && TabIndex <= Tabs.Count ? TabIndex : 0;
    [System.Text.Json.Serialization.JsonIgnore] public bool HasTabs => Tabs.Count != 0 || !HasHome;
    public FolderTab At(int index) => index == 0 ? new(FirstTabName.Length == 0 ? Name : FirstTabName, Root, Sub) { Id = FirstId, Color = FirstColor } : Tabs[index - 1];
    public void Replace(int index, FolderTab tab)
    {
        if (index == 0) { Root = tab.Root; Sub = tab.Sub; FirstTabName = tab.Name; FirstId = tab.Id; FirstColor = tab.Color; }
        else Tabs[index - 1] = tab;
    }
    [System.Text.Json.Serialization.JsonIgnore] public bool Portal => !HasHome || Page != 0;
    [System.Text.Json.Serialization.JsonIgnore] public string Folder => Page == 0 ? (Sub.Length > 0 ? Sub : Root) : Tabs[Page - 1].Folder;
    [System.Text.Json.Serialization.JsonIgnore] public string CurrentRoot => Page == 0 ? Root : Tabs[Page - 1].Root;
    [System.Text.Json.Serialization.JsonIgnore]
    public string CurrentSub
    {
        get => Page == 0 ? Sub : Tabs[Page - 1].Sub;
        set { if (Page == 0) Sub = value; else Tabs[Page - 1] = Tabs[Page - 1] with { Sub = value }; }
    }
}
// References live in the layout, not in the Windows desktop catalog. Keeping the
// reference with its placement also makes snapshots and undo self-contained.
sealed record ZoneLink(string Path,bool Folder,DateTime Modified)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal Entry File { get; } = new(Path,"分区入口",Folder,Modified);
}
record Placement(string Group, long Order, YieldPoint? DropAt = null, bool NewItem = false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ZoneLink? Link=null);
sealed class Layout
{
    public List<Zone> Zones { get; set; } = [];
    public Dictionary<string, Placement> Items { get; set; } = [];
    public HashSet<string>? KnownDesktop { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public bool Hidden { get; set; }
    public string PanelColumns { get; set; } = "split";
    public string DesktopColumns { get; set; } = "right";
    public bool ManualPosition { get; set; } = true; // Legacy layouts pre-date automatic placement.
    public static Layout Create(double w, double h)
    {
        var l = new Layout { W = w, H = h, ManualPosition = false };
        double left = Math.Clamp(w * .34, 314, 412), right = Math.Clamp(w * .28, 268, 366), top = Math.Clamp((h - 106) * .44, 140, 222);
        if (w < 1040) left = Math.Min(345, w * .47);
        void Add(string id, string name, double x, double y, double width, double height, bool fold = false) =>
         l.Zones.Add(new() { Id = id, Name = name, X = x, Y = y, Width = width, Height = height, Closed = fold });
        Add("fav", "常用应用", 18, 12, left, top);
        Add("apps", "更多应用", 18, top + 24, left, top, true);
        Add("inbox", "收件区", 18, top + 78, left, Math.Clamp(h - top - 98, 125, 315));
        var rx = w - right - 18;
        Add("dirs", "桌面文件夹", rx, 12, right, top);
        Add("tools", "程序与脚本", rx, top + 24, right, top, true);
        Add("public", "公共文件", rx, top + 78, right, top, true);
        return l;
    }
}
sealed record Rule(string Match, string Extensions, int Days, string Dest, int Priority, bool Enabled = true)
{
    public bool Applies(Entry e, DateTime now) =>
     Enabled && (Match.Length == 0 || e.Name.Contains(Match, StringComparison.OrdinalIgnoreCase)) &&
     (Extensions.Length == 0 || Extensions.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(e.Ext.TrimStart('.'), StringComparer.OrdinalIgnoreCase)) &&
     (Days == 0 || (now - e.Time).TotalDays >= Days);
}
sealed class Prefs
{
    public string SettingsPage { get; set; } = "icons";
    public string SettingsZone { get; set; } = "";
    public string SettingsTab { get; set; } = "";
    public bool HideUnused { get; set; } = true;
    public bool SnapEdges { get; set; } = true;
    public bool AutoYield { get; set; } = true;
    public int IdleOpacity { get; set; } = 88;
    public string Monitor { get; set; } = "";
    public int IconSize { get; set; }
    public int LabelSize { get; set; } = 13;
    public int TitleSize { get; set; } = 16;
    public string TitleFont { get; set; } = "";
    public bool HoverHeaders { get; set; }
    public bool Compact { get; set; }
    public bool Animations { get; set; } = true;
    public bool QuickKeys { get; set; }
    public bool Frosted { get; set; } = true;
    public string Language { get; set; } = "zh-CN";
    public bool GlassZones { get; set; } = true;
    public int GlassStrength { get; set; } = 68;
    public bool LockAll { get; set; }
    public string Theme { get; set; } = "";
    public string ZoneTheme { get; set; } = "";
    // Older versions shared one colour. Resolve it once, before either editor can change it.
    public void InitializeThemes()
    {
        Theme=Palette.Resolve(Theme,DarkZones).Id;
        if (string.IsNullOrEmpty(ZoneTheme)) ZoneTheme=Theme;
        var zone=Palette.Resolve(ZoneTheme,DarkZones);
        ZoneTheme=zone.Id;
        DarkZones=zone.Dark;
    }
    public string Wallpaper { get; set; } = "lake";
    public bool FollowDesktopWallpaper { get; set; }
    public bool SpanZoneImage { get; set; }
    public bool TransparentZones { get; set; }
    public bool SoftWhiteText { get; set; }
    public string ZoneTextColor { get; set; } = "";
    public bool DarkZones { get; set; }
    public bool AutoCollect { get; set; } = true;
    public bool AutoClassifyNew { get; set; }
    public HashSet<string> GroupIcons { get; set; } = [.. SystemEntry.DefaultGroup];
    public HashSet<string> KeepIcons { get; set; } = [];
    public bool StartOnDesktop { get; set; }
    public bool ManualDock { get; set; }
    public Dictionary<string, Geometry> Dock { get; set; } = [];
    public double DockWidth { get; set; }
    public double DockHeight { get; set; }
    public HashSet<string> Fixed { get; set; } = [];
    public Dictionary<string, string> Aliases { get; set; } = [];
    public Dictionary<string, long> Recent { get; set; } = [];
    public bool Started { get; set; }
    public string Target { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "桌面归档");
    public List<Rule> Rules { get; set; } = [new("", "txt docx pptx xlsx pdf", 0, "文档", 0), new("", "jpg png jpeg", 0, "图片", 0), new("", "zip rar 7z", 0, "压缩包", 0)];
    public int Revision { get; set; }
}
record Paths(string Home, string Desktop, string Shared)
{
    internal const string DatabaseName="deskzones.db";
    // Keep an existing profile in place, including the SQLite WAL, snapshots,
    // local images and any paths embedded in the user's archive history.
    internal const string LegacyHome="YugeDesktop", LegacyDatabase="yuge.db";
    internal static string ProfileHome(string root)
    {
        var current=Path.Combine(root,"DeskZones");
        var legacy=Path.Combine(root,LegacyHome);
        return !File.Exists(Path.Combine(current,DatabaseName)) && File.Exists(Path.Combine(legacy,LegacyDatabase))
            ? legacy : current;
    }
    internal static string DatabasePath(string home)=>Path.Combine(home,
        Guard.Same(Path.GetFileName(home),LegacyHome) ? LegacyDatabase : DatabaseName);
    public static Paths Local() => new(ProfileHome(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
}
sealed class Store
{
    readonly string cs;
    public Store(string home)
    {
        Directory.CreateDirectory(home);
        cs = new SqliteConnectionStringBuilder { DataSource = Paths.DatabasePath(home), DefaultTimeout = 5 }.ToString();
        using var db = Open();
        Query(db, """
  PRAGMA journal_mode=WAL;
  CREATE TABLE IF NOT EXISTS state(k TEXT PRIMARY KEY, v TEXT NOT NULL);
  CREATE TABLE IF NOT EXISTS journal(id TEXT PRIMARY KEY, entry TEXT NOT NULL);
  CREATE TABLE IF NOT EXISTS snapshots(id INTEGER PRIMARY KEY, t INTEGER NOT NULL, v TEXT NOT NULL);
  CREATE TABLE IF NOT EXISTS batches(id TEXT PRIMARY KEY, t INTEGER NOT NULL, undo INTEGER NOT NULL, total INTEGER NOT NULL, skipped INTEGER NOT NULL);
  CREATE TABLE IF NOT EXISTS ops(id TEXT PRIMARY KEY, batch TEXT REFERENCES batches(id), src TEXT, dst TEXT, stamp TEXT, status TEXT, reason TEXT, parent TEXT);
  CREATE TABLE IF NOT EXISTS omissions(batch TEXT REFERENCES batches(id) ON DELETE CASCADE, name TEXT NOT NULL, reason TEXT NOT NULL);
  CREATE INDEX IF NOT EXISTS omissionbatch ON omissions(batch);
  CREATE INDEX IF NOT EXISTS opbatch ON ops(batch);
  CREATE UNIQUE INDEX IF NOT EXISTS undoonce ON ops(parent) WHERE parent IS NOT NULL AND status IN ('queued','intent','moved','review');
  UPDATE ops SET status='stopped',reason='上次任务中断' WHERE status='queued';
  """).ExecuteNonQuery();
    }
    public SqliteConnection Open()
    {
        var db = new SqliteConnection(cs); db.Open();
        using var q = Query(db, "PRAGMA synchronous=FULL;PRAGMA foreign_keys=ON;"); q.ExecuteNonQuery(); return db;
    }
    public static SqliteCommand Query(SqliteConnection db, string sql, params object?[] values)
    {
        var cmd = db.CreateCommand(); cmd.CommandText = sql;
        for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return cmd;
    }
    public void Run(string sql, params object?[] values)
    {
        using var db = Open(); using var q = Query(db, sql, values); q.ExecuteNonQuery();
    }
    public T? Load<T>(string key)
    {
        using var db = Open(); using var q = Query(db, "SELECT v FROM state WHERE k=@p0", key);
        return q.ExecuteScalar() is string json ? JsonSerializer.Deserialize<T>(json) : default;
    }
    public void Save(string key, object obj) => Run("INSERT OR REPLACE INTO state VALUES(@p0,@p1)", key, JsonSerializer.Serialize(obj));
    public void Snapshot(Layout l) => Run("INSERT INTO snapshots(t,v) VALUES(@p0,@p1); DELETE FROM snapshots WHERE id NOT IN (SELECT id FROM snapshots ORDER BY id DESC LIMIT 10)", DateTime.UtcNow.Ticks, JsonSerializer.Serialize(l));
    public List<(string, Layout)> Snapshots()
    {
        using var db = Open(); using var q = Query(db, "SELECT t,v FROM snapshots ORDER BY id DESC"); using var r = q.ExecuteReader();
        List<(string, Layout)> list = []; while (r.Read()) list.Add((new DateTime(r.GetInt64(0), DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm:ss"), JsonSerializer.Deserialize<Layout>(r.GetString(1))!)); return list;
    }
}

