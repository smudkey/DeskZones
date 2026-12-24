namespace DeskZones;

sealed partial class Desktop
{
    // Use the same live brush for labels and controls, including dynamically
    // created calendar cells. A wallpaper change updates every label together.
    static void ZoneInk(FrameworkElement element,Brush ink)
    {
        if (element is TextBlock text) text.Foreground=ink;
        else if (element is Button {Content:StackPanel face})
            foreach(var part in face.Children.OfType<TextBlock>()) part.Foreground=ink;
        else if (element is Border line) line.Background=ink;
    }
}
