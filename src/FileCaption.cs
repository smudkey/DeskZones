using System.Globalization;

namespace DeskZones;

sealed partial class Desktop
{
    // Measure the actual system font at the current DPI. A single text run keeps
    // the suffix attached to the name in both the centered grid and the list.
    sealed class FileCaption : Decorator
    {
        readonly TextBlock label;
        readonly string full,extension;
        readonly Entry? file;
        readonly ViewState? view;
        double lastWidth=-1,lastScale;

        internal FileCaption(Entry entry,int size,Brush ink,bool centered,ViewState? view=null)
            : this(entry.Label,entry.Folder || entry.App || entry.Shortcut!=null ? "" : Path.GetExtension(entry.Label),size,ink,centered)
        {
            file=entry;
            this.view=view;
        }

        internal FileCaption(string name,string suffix,int size,Brush ink,bool centered)
        {
            full=name;
            // A leading dot alone does not make a filename an extension.
            extension=suffix.Length<name.Length ? suffix : "";
            label=IconCaption(T(name,size),ink);
            label.TextWrapping=TextWrapping.NoWrap;
            label.TextTrimming=TextTrimming.None;
            label.TextAlignment=centered ? TextAlignment.Center : TextAlignment.Left;
            VerticalAlignment=VerticalAlignment.Center;
            UseLayoutRounding=true;
            Child=label;
            System.Windows.Automation.AutomationProperties.SetName(label,name);
        }

        protected override Size MeasureOverride(Size available)
        {
            var scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (lastWidth!=available.Width || lastScale!=scale)
            {
                lastWidth=available.Width;
                lastScale=scale;
                Fit(available.Width);
            }
            return base.MeasureOverride(available);
        }

        void Fit(double width)
        {
            label.LayoutTransform=Transform.Identity;
            bool Fits(string text)
            {
                label.Text=text;
                label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                return label.DesiredSize.Width<=width;
            }
            if (Fits(full)) return;
            const string dots="…";
            var stem=full[..^extension.Length];
            if (!Fits(dots+extension))
            {
                // Only an unusually wide suffix can exhaust the entire cell.
                // Never let the text renderer clip or replace its final characters.
                if (width>0)
                    label.LayoutTransform=new ScaleTransform(width/label.DesiredSize.Width,1);
                return;
            }
            string Shorten(string text)
            {
                var starts=StringInfo.ParseCombiningCharacters(text);
                int lo=0,hi=starts.Length;
                while (lo+1<hi)
                {
                    int mid=(lo+hi)/2;
                    if (Fits(text[..starts[mid]]+dots+extension)) lo=mid;
                    else hi=mid;
                }
                return lo==0 ? "" : text[..starts[lo]].TrimEnd();
            }
            var prefix=Shorten(stem);
            // Preserve the differentiating part of otherwise identical labels.
            if (file is {Folder:false} && view!=null && stem.Length>=7 &&
                (view.Differences ??= Differences(view.Entries)).TryGetValue(file.Key,out int common) &&
                common>=prefix.Length && common<stem.Length)
            {
                var start=StringInfo.ParseCombiningCharacters(stem).Last(i=>i<=common);
                var tail=stem[start..];
                if (Fits(dots+tail+extension)) return;
                var distinct=Shorten(tail);
                if (distinct.Length>0) prefix=distinct;
            }
            label.Text=prefix+dots+extension;
        }
    }
}
