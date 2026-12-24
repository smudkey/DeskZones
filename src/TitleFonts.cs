namespace DeskZones;

sealed partial class Desktop
{
    const int DefaultTitleSize=16, MinTitleSize=12, MaxTitleSize=20;
    int TitleSize=>Math.Clamp(prefs.TitleSize,MinTitleSize,MaxTitleSize);
    static readonly FontFamily DefaultTitleFont=new("Segoe UI, Microsoft YaHei UI");
    // Persist the family name rather than the translated label or a font file.
    // Users who keep the default don't enumerate fonts at application startup.
    sealed record TitleFace(string Key,string LocalName,FontFamily Family);
    static readonly Lazy<TitleFace[]> TitleFaces=new(()=>Fonts.SystemFontFamilies
        .Where(f=>!string.IsNullOrWhiteSpace(f.Source) && !f.Source.StartsWith('@'))
        .DistinctBy(f=>f.Source,StringComparer.OrdinalIgnoreCase)
        .Select(f=>new TitleFace(f.Source,
            f.FamilyNames.FirstOrDefault(p=>p.Key.IetfLanguageTag.StartsWith("zh",StringComparison.OrdinalIgnoreCase)).Value ?? f.Source,
            new FontFamily(f.Source+", Segoe UI, Microsoft YaHei UI")))
        .ToArray());
    static FontFamily ResolveTitleFont(string key) => string.IsNullOrWhiteSpace(key) ? DefaultTitleFont :
        TitleFaces.Value.FirstOrDefault(f=>string.Equals(f.Key,key,StringComparison.OrdinalIgnoreCase))?.Family ?? DefaultTitleFont;
    TextBlock TitleText(string label,string color,bool bold=true)
    {
        var title=T(label,TitleSize,color,bold);
        title.FontFamily=ResolveTitleFont(prefs.TitleFont);
        return title;
    }
}
