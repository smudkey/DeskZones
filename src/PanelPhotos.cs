namespace DeskZones;

sealed partial class Desktop
{
    const string Custom = "custom";
    static readonly string[] PhotoKeys = [Custom,"custom2","custom3"];
    static string PhotoLabel(string key) => F("图片 {0}",Array.IndexOf(PhotoKeys,key)+1);
    // Keep the original file and setting for users upgrading from the single-photo picker.
    string PhotoPath(string key) => Path.Combine(paths.Home,key switch
    {
        Custom => "panel-photo.jpg", "custom2" => "panel-photo-2.jpg", "custom3" => "panel-photo-3.jpg",
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    });

#if DESKZONES_CHECKS
    Func<string[]?>? samplePhotoPicker;
#endif
    string[]? PickPanelPhotos(Sheet owner,bool multiple)
    {
#if DESKZONES_CHECKS
        if (samplePhotoPicker!=null) return samplePhotoPicker();
#endif
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Filter=L("背景图片|*.jpg;*.jpeg;*.png;*.bmp"), Title=L("选择本地图片"), Multiselect=multiple
        };
        return picker.ShowDialog(owner)==true ? picker.FileNames : null;
    }

    // Pending edits are in memory. Back up only our own three cache files until
    // the whole appearance change (including saving preferences) succeeds.
    sealed class PhotoEdits : IDisposable
    {
        readonly List<(string Path,string? Backup)> written = [];
        public bool Saved;
        public void Apply(string path,BitmapSource? image)
        {
            string? backup = null;
            if (File.Exists(path))
            {
                backup=path+"."+Guid.NewGuid().ToString("N")+".bak";
                File.Move(path,backup);
            }
            written.Add((path,backup));
            if (image!=null) WritePhoto(image,path);
        }
        public void Dispose()
        {
            foreach (var (path,backup) in written)
            {
                if (!Saved)
                {
                    if (backup==null) File.Delete(path);
                    else File.Move(backup,path,true);
                }
                else if (backup!=null)
                {
                    try { File.Delete(backup); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
