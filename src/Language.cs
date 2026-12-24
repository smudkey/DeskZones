namespace DeskZones;

internal static class Language
{
    internal static readonly (string Code,string Label)[] Choices = [("zh-CN","简体中文"),("zh-TW","繁體中文"),("en","English")];
    static readonly Dictionary<string,string> English = Read("en");
    static Dictionary<string,string> Read(string code)
    {
        using var stream = typeof(Language).Assembly.GetManifestResourceStream($"DeskZones.{code}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
    }
    static readonly Dictionary<string,string> Traditional = Read("zh-TW");
    public static string Current { get; private set; } = "zh-CN";
    internal static string Label => Choices.First(c => c.Code == Current).Label;
    public static void Set(string code) => Current = Choices.Any(c => c.Code == code) ? code : "zh-CN";
    public static string Text(string key) => Current switch
    {
        "en" => English.GetValueOrDefault(key,key),
        "zh-TW" => Traditional.GetValueOrDefault(key,key),
        _ => key
    };
    public static string Source(string label)
    {
        if (Current == "zh-CN") return label;
        return English.Keys.FirstOrDefault(k => Text(k) == label) ?? label;
    }
}

sealed partial class Desktop
{
    void SetLanguage(string code)
    {
        DeskZones.Language.Set(code); prefs.Language = DeskZones.Language.Current;
        Title = L("DeskZones") + (demo ? L("   •   演示空间") : "");
        tray.Text = L("DeskZones");
        undoLink.Content = T(L("撤销分组"),14,"FFFFFF");
        System.Windows.Automation.AutomationProperties.SetName(undoLink,L("撤销分组"));
        note.Visibility = Visibility.Hidden;
        frame.Children.RemoveAt(0); TitleBar(frame); Draw(); SaveNow();
    }
}
