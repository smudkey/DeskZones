namespace DeskZones;

sealed partial class Desktop
{
    async Task IconQualityChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"icon-quality.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        var z=new Zone {Name="常用文件",X=20,Y=20,Width=420,Height=260,Display="grid"};
        var photo=Path.Combine(root,"湖光.jpg");
        WritePhoto(Wallpaper("lake",740),photo);
        var folder=Directory.CreateDirectory(Path.Combine(root,"项目资料")).FullName;
        var picture=Entry.FromDisk(new FileInfo(photo),"素材",false)!;
        var directory=Entry.FromDisk(new FileInfo(folder),"素材",false)!;
        var app=desktop.First(e=>e.Source=="演示");
        Entry SystemIcon(string id)
        {
            var sys=SystemEntry.All.Single(s=>s.Id==id);
            return new Entry("shell:"+sys.ShellName,"Shell",false,DateTime.MinValue) {Shortcut=sys,Name=sys.Title};
        }
        var files=new List<Entry>{SystemIcon("computer"),SystemIcon("bin"),SystemIcon("documents"),directory,
            app,picture,Inbox().First(e=>e.Name.EndsWith(".xlsx")),Inbox().First(e=>e.Name.EndsWith(".pdf"))};
        prefs.IconSize=48;
        layout.Zones=[z];layout.ManualPosition=true;
        Embed();await Task.Delay(170);
        prefs.ManualDock=true;z.X=z.Y=20;z.Width=420;z.Height=260;z.Closed=false;
        DrawZone(z,StateOf(z,files));await Task.Delay(300);
        var host=zones[z.Id];
        Image[] Images()=>Descendants<Image>(host).ToArray();
        for(int i=0;i<100 && (Images().Length<files.Count || Images().Any(t=>t.Source==null));i++) await Task.Delay(60);
        Check(Embedded && shell!.At(z.Id,Area(z)),"actual embedded zone");
        var images=Images();
        Check(images.Length==files.Count && images.All(t=>t.Source is BitmapSource),"all eight native images loaded");
        static int Target(Image img)=>(int)Math.Round((img.PointToScreen(new Point(img.Width,0))-img.PointToScreen(new Point())).Length);
        Check(images.All(img=>((BitmapSource)img.Source).PixelWidth>=Target(img)),"no 32px enlargement at desktop size");
        var thumbnail=images.Select(t=>(BitmapSource)t.Source).SingleOrDefault(b=>b.PixelWidth>b.PixelHeight);
        Check(thumbnail!=null && Math.Abs(thumbnail.PixelHeight-thumbnail.PixelWidth*Wallpaper("lake",740).Height/740)<2,
            "photo thumbnail preserves landscape aspect ratio");
        var captions=Descendants<TextBlock>(host).Where(t=>t.Text==SystemEntry.All[0].Title).ToArray();
        Check(captions.Length==1 && captions[0].Effect==null && captions[0].SnapsToDevicePixels,
            "one crisp foreground caption");
        var names=Descendants<TextBlock>(host).Where(t=>t.DataContext is Entry && !string.IsNullOrEmpty(t.Text) &&
            t.FontFamily.Equals(SystemFonts.IconFontFamily)).ToArray();
        Check(names.Length>=files.Count && names.Any(t=>t.Text=="项目资料") &&
            names.Select(t=>(((SolidColorBrush)t.Foreground).Color,t.FontSize,t.FontWeight)).Distinct().Count()==1,
            "system icons, folders and files share the same name format");
        Check(Descendants<FrameworkElement>(host).All(e=>e.Effect==null && e.OpacityMask==null) &&
            names.All(t=>t.Background==null || t.Background==Brushes.Transparent),"no shadow layer or text backing");
        Capture(host,"icon-grid");
        foreach(var img in Images())
            if(img.Source is BitmapSource bmp) File.AppendAllText(log,$"source {bmp.PixelWidth}x{bmp.PixelHeight}, target {img.Width} DIP\n");
        var one=Icons.Get(directory,24);var two=Icons.Get(directory,80);
        var scaled=new[]{1.25,1.5,2.0}.Select(scale=>{
            var image=Icons.Get(directory,48);
            image.LayoutTransform=new ScaleTransform(scale,scale);
            return image;
        }).ToArray();
        var strip=Row(one,two);
        foreach(var image in scaled) strip.Children.Add(image);
        content.Children.Add(strip);
        for(int i=0;i<100 && (one.Source==null || two.Source==null || scaled.Any(t=>t.Source==null));i++) await Task.Delay(50);
        Check(one.Source is BitmapSource small && two.Source is BitmapSource large && large.PixelWidth>small.PixelWidth &&
            large.PixelWidth>=80,"same folder at different sizes retains native detail");
        foreach(var image in scaled)
            Check(image.Source is BitmapSource bitmap && bitmap.PixelWidth==Target(image),
                $"simulated {((ScaleTransform)image.LayoutTransform).ScaleX:P0} scale, {Target(image)}px physical width");
        content.Children.Remove(strip);
        Entry Example(string name,bool isFolder=false)
        {
            string path=Path.Combine(root,name);
            if(isFolder) Directory.CreateDirectory(path);else File.WriteAllText(path,"demo");
            return new Entry(path,"素材",isFolder,DateTime.Now,true);
        }
        var examples=new List<Entry> {
            Example("年度销售数据汇总及预算调整说明.XLSX"),
            Example("设计素材与原始文件.归档",true),
            Example("会议资料.最终修改稿.docx"),
            Example("报价单.pdf"),
            Example("项目人员名单与联系方式"),
            Example("部门工作计划与进度报告.PpTx"),
            Example("资料库",true),
            Example("草图.v2.png")
        };
        async Task Captions(string display,int size,double width,string shotName)
        {
            prefs.LabelSize=size;z.Display=display;z.Width=width;z.Height=display=="list"?425:310;
            var state=StateOf(z,examples);
            drawn[z.Id]=state;
            DrawZone(z,state);host=zones[z.Id];await Task.Delay(260);
            var items=Descendants<FileCaption>(host).ToList();
            var shown=items.ToDictionary(item=>((Entry)item.DataContext).Name,item=>(TextBlock)item.Child);
            Capture(host,shotName);
            Check(shown.Count==examples.Count && items.All(item=>item.ActualHeight<2*((TextBlock)item.Child).FontSize &&
                item.ActualWidth>0 && item.IsVisible),shotName+" exactly one visible line per file and folder");
            foreach(var e in examples.Take(6).Where(e=>e.Name.Length>10))
            {
                var t=shown[e.Name];
                var suffix=e.Folder ? "" : Path.GetExtension(e.Name);
                Check(t.Text.EndsWith("…"+suffix,StringComparison.Ordinal) && t.Text.Length<e.Name.Length,
                    shotName+" keeps case and suffix: "+t.Text);
            }
            Check(shown["报价单.pdf"].Text=="报价单.pdf" && shown["资料库"].Text=="资料库",shotName+" short names unchanged");
            Check(Descendants<Border>(host).Where(b=>b.Focusable && b.DataContext is Entry)
                .All(b=>b.ToolTip?.ToString()?.Contains(((Entry)b.DataContext).Name)==true),
                shotName+" full names available on hover");
        }
        await Captions("grid",13,420,"caption-grid");
        await Captions("grid",16,356,"caption-large");
        await Captions("list",16,245,"caption-list");
        var resize=new FileCaption("资料备份.verylongextension",".verylongextension",16,B("FFFFFF"),false);
        var label=(TextBlock)resize.Child;
        resize.Measure(new Size(72,40));
        Check(label.Text=="….verylongextension" && label.DesiredSize.Width<=72,"long suffix fits narrow cell");
        resize.Measure(new Size(360,40));
        Check(label.Text=="资料备份.verylongextension" && label.LayoutTransform.Value.IsIdentity,"widening restores unabridged text");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
