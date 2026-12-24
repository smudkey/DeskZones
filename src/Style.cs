namespace DeskZones;

// Application chrome and desktop zones choose independently from the same colour families.
sealed record Skin(string Id, string Name, bool Dark, string Base, string Surface, string Chrome, string Raised,
    string Ink, string Muted, string Line, string Accent, string Tint, string Primary, string OnPrimary, string Panel, string Selected)
{
    internal string Hover => "19" + Accent;
    internal string Warn => Dark ? "FFCF94" : "99520B";
}

static class Palette
{
    internal static readonly Skin[] Choices = [
        new("snow", "云白", false, "F3F6FA","FFFFFF","FBFCFE","E7EEF6","182D43","516780","D7E1EC","075DA7","E2F0FF","0968C2","FFFFFF","FCFDFF","CBE4FF"),
        new("jade", "青瓷", false, "EDF6F2","FCFFFD","F7FFFB","DFEFE9","163E38","44685F","CBE1D9","006956","D6F4EA","007560","FFFFFF","F0FBF6","B8E7D7"),
        new("iris", "藤雾", false, "F4F1FB","FFFFFF","FCFAFF","ECE6F7","33284C","65577C","DDD4EB","6541AE","EDE4FF","6940BC","FFFFFF","F8F5FF","D9C6FF"),
        new("sand", "杏茶", false, "F9F4EB","FFFEFB","FFFCF5","F4E9D8","493326","785945","EBDAC7","9A471B","FFE5CA","A84B20","FFFFFF","FFF8EC","FAD1AE"),
        new("sakura", "樱雪", false, "FBF2F5","FFFCFD","FFF9FA","F7E5EC","462337","805267","EACFD9","A02E5A","FCE4EF","B12E61","FFFFFF","FFF5F8","FAC2D7"),
        new("ink", "深海", true, "151E2B","202C3D","192536","2E4056","F4F7FD","B8C8DD","3C4F67","93CFFF","28476A","8AC8FF","0A2947","182536","3B587B"),
        new("grove", "松影", true, "0D2223","163335","112C2E","21474A","EDFFFC","ACD4CE","305C5D","73E6C7","1A534C","6FE2C1","092F29","112F31","26695F"),
        new("orbit", "星幕", true, "17162D","282443","1D1A36","373053","F7F2FF","CCC1E7","494266","C8AEFF","463573","C0A2FF","251644","211D3D","544386"),
        new("onyx", "黑金", true, "191919","292826","21211F","393835","FFF8E9","D2C7B0","514D44","FFD477","53442A","F7CB70","332500","242422","67522F"),
        new("ember", "暮霞", true, "281B22","392630","301F28","4E333C","FFF4EE","E6C5BF","694753","FFBB93","633C36","FFB78D","421F15","33232D","744447")
    ];
    static readonly Dictionary<string,Skin> byId = Choices.ToDictionary(x=>x.Id);
    internal static Skin Resolve(string id, bool dark) => id!=null && byId.TryGetValue(id,out var skin) ? skin : Choices[dark ? Choices.Length/2 : 0];
    // Corresponding light and dark families occupy the same position in each half.
    internal static Skin Variant(Skin skin,bool dark)
    {
        int half = Choices.Length / 2;
        return Choices[Array.IndexOf(Choices,skin) % half + (dark ? half : 0)];
    }
    internal static Skin Current { get; private set; } = Choices[0];
    internal static bool Night => Current.Dark;
    internal static string Base => Current.Base;
    internal static string Surface => Current.Base;
    internal static string Chrome => Current.Base;
    internal static string Raised => Current.Raised;
    internal static string Ink => Current.Ink;
    internal static string Muted => Current.Muted;
    internal static string Line => Current.Line;
    internal static string Accent => Current.Accent;
    internal static string Tint => Current.Tint;
    internal static string WindowsBlue => Current.Primary;
    internal static string OnBlue => Current.OnPrimary;
    internal static string Good => Night ? "89E0C0" : "126B54";
    internal static string Warn => Current.Warn;
    internal static string Panel => Current.Panel;
    internal static string Hover => Current.Hover;
    internal static string Selected => Current.Selected;
    internal static void Apply(Skin theme)
    {
        Current = theme;
#pragma warning disable WPF0001
        Application.Current.ThemeMode = Night ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
    }
}

sealed partial class Desktop
{
    readonly DockPanel frame = new();
    Skin ZoneSkin => Palette.Resolve(prefs.ZoneTheme,prefs.DarkZones);
    void ApplyAppearance(bool dark) => ApplyAppearance(Palette.Variant(Palette.Current,dark));
    void ApplyAppearance(Skin theme)
    {
        prefs.Theme = theme.Id;
        Palette.Apply(theme);
        WindowDesign.Finish(this);
        frame.Children.RemoveAt(0);
        TitleBar(frame);
        if (selectionBar!=null) UpdateActions();
        SaveNow();
    }
    void FlipTheme() => ApplyAppearance(!Palette.Night);
    bool Locked(Zone z) => prefs.LockAll || z.Locked;
    string LockText => prefs.LockAll ? L("解除全局锁定") : L("锁定全部分区");
    void ToggleLocks()
    {
        if (movingZone) return;
        prefs.LockAll = !prefs.LockAll;
        frame.Children.RemoveAt(0); TitleBar(frame);
        Draw(); SaveNow();
        Flash(prefs.LockAll ? L("全部分区已锁定，仍可展开和打开文件") : L("已解除全局锁定，保留单独锁定的分区"));
    }
    void ToggleLock(Zone z)
    {
        if (prefs.LockAll) return;
        z.Locked = !z.Locked; Save(); Draw();
    }
    int IconSize => prefs.IconSize == 0 ? (prefs.Compact ? 30 : 40) : Math.Clamp(prefs.IconSize, 28, 52);
    int LabelSize => Math.Clamp(prefs.LabelSize, 12, 16);
    double GridSlot => IconSize + LabelSize + 6 + (prefs.Compact ? 10 : 16);
    double MiniSlot => Math.Min(IconSize,40) + (prefs.Compact ? 10 : 16);
    bool Lists(Zone z) => z.Display=="icons" ? false : z.Height < GridSlot + 54 || z.Display switch { "list" => true, "grid" => false, _ => !Glass && (z.Id == "inbox" || z.Portal) };
    bool Pairs(Zone z) => !Lists(z) && !Glass && z.Id == "dirs" && z.Display == "auto";
    double Slot(Zone z) => z.Display=="icons" ? MiniSlot : Lists(z) || Pairs(z) ? (prefs.Compact ? 36 : 43) : GridSlot;
    int PerRow(Zone z) => Lists(z) ? 1 : Math.Max(1, (int)((z.Width - 28) / (z.Display=="icons" ? MiniSlot : Pairs(z) ? 141 : Math.Max(IconSize + 18, LabelSize * 6 + (prefs.Compact ? 0 : 10)))));
    void ArrangeAfterEdit()
    {
        if (Embedded ? !prefs.ManualDock : !layout.ManualPosition) ArrangeColumns(Embedded);
    }
    void SetView(Zone z, string mode)
    {
        z.Display = mode;
        if (z.Closed) { Save(); return; }
        if (!Locked(z) && z.Height < 140) z.Height = 210;
        Clamp(z); ArrangeAfterEdit(); Draw(); Save();
    }
    void OrderZone(Zone z, string mode)
    {
        z.Sort = mode; Draw(); Save();
    }
    IEnumerable<Entry> Sorted(Zone z, IEnumerable<Entry> source) => z.Sort switch
    {
        "name" => source.OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase),
        "time" => source.OrderByDescending(x => x.Time).ThenBy(x => x.Name),
        _ => source.OrderBy(e => layout.Items.GetValueOrDefault(e.Key)?.Order ?? long.MaxValue).ThenByDescending(e => e.Time).ThenBy(e => e.Name)
    };
}
