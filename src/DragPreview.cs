namespace DeskZones;

sealed partial class Desktop
{
    // Drop feedback follows the material of the source/target zone, including
    // dark glass on top of a light settings theme.
    Skin TransferSkin(Zone? zone)
    {
        var skin = Glass && !string.IsNullOrEmpty(zone?.Finish) ?
            Palette.Resolve(zone.Finish,ZoneSkin.Dark) : ZoneSkin;
        return Glass ? Palette.Variant(skin,true) : skin;
    }

    static Border FileArt(Entry item,int size)
    {
        var art=Card(Icons.Get(item,size-6),"00000000",8);
        art.Width=art.Height=size;
        if (!item.Folder && item.Ext is ".jpg" or ".jpeg" or ".png")
        {
            art.Loaded+=async (_,_)=>{
                try
                {
                    if (await Task.Run(()=>Decode(item,160)) is BitmapSource image && art.IsLoaded)
                    {
                        art.Child=null;
                        art.Background=new ImageBrush(image) { Stretch=Stretch.UniformToFill };
                    }
                }
                catch { /* The shell icon remains usable if the thumbnail is unavailable. */ }
            };
        }
        return art;
    }

    sealed class DragPreview : IDisposable
    {
        // A WPF adorner would disappear at the edge of the source HWND. This
        // layered popup neither takes focus nor participates in drop hit tests.
        const int Transparent=0x20, ToolWindow=0x80, NoActivate=0x08000000;
        const int Width=246, Height=78;
        HwndSource? host;
        readonly TextBlock detail;
        readonly string idle;
        readonly int total;
        readonly Grid root;
        System.Drawing.Rectangle work;
        ShellLayer.XY? previous;
        internal IntPtr Handle=>host?.Handle ?? 0;
        internal FrameworkElement Face=>root;

        internal DragPreview(Desktop app,Entry entry,int count,Zone? zone)
        {
            var skin=app.TransferSkin(zone);
            total=count;
            idle=count>1 ? F("已选 {0} 项",count) : entry.Folder ? L("文件夹") : L("拖动中");
            detail=T(idle,12,skin.Accent,true);
            detail.Margin=new(0,3,0,0);
            var split=System.Globalization.StringInfo.ParseCombiningCharacters(entry.Name);
            // Preserve a distinguishing suffix such as "_03.jpg" even on a narrow drag card.
            int cut=split.Length>10 ? split[^7] : entry.Name.Length;
            var name=new DockPanel();
            if (cut<entry.Name.Length)
            {
                var tail=T(entry.Name[cut..],13,skin.Ink,true);
                DockPanel.SetDock(tail,Dock.Right);
                name.Children.Add(tail);
            }
            name.Children.Add(T(entry.Name[..cut],13,skin.Ink,true));
            name.HorizontalAlignment=HorizontalAlignment.Left;
            var caption=Col(name,detail);
            caption.Margin=new(10,0,0,0); caption.VerticalAlignment=VerticalAlignment.Center;
            var content=Columns((-38,FileArt(entry,38)),(1,caption));
            var card=Card(content,app.Glass ? Finish(app.ZoneSkin,94,zone?.Finish ?? "") : skin.Surface,12,10);
            card.BorderBrush=B(app.Glass ? "45FFFFFF" : skin.Line);card.BorderThickness=new(1);
            card.Margin=new(8);
            root=new Grid { Width=Width,Height=Height,IsHitTestVisible=false,UseLayoutRounding=true,
                SnapsToDevicePixels=true };
            System.Windows.Documents.TextElement.SetFontFamily(root,new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI"));
            root.Children.Add(card);
            try
            {
                bool havePointer=ShellLayer.GetCursorPos(out var p);
                host=new HwndSource(new HwndSourceParameters("DeskZones.DragPreview")
                {
                    WindowStyle=unchecked((int)0x80000000), ExtendedWindowStyle=Transparent|ToolWindow|NoActivate,
                    UsesPerPixelTransparency=true, Width=1,Height=1,PositionX=p.x,PositionY=p.y
                });
                host.SizeToContent=SizeToContent.Manual;
                host.CompositionTarget.BackgroundColor=Colors.Transparent;
                host.RootVisual=root;
                if (havePointer) Move(p);
            }
            catch { Dispose(); } // Dragging still works when layering is unavailable.
        }

        internal void Follow()
        {
            if (ShellLayer.GetCursorPos(out var p)) Move(p);
        }
        internal void Follow(string? target)
        {
            var label=target==null ? idle : total>1 ? F("{0} 项",total)+"  ·  "+target : target;
            if (label!=detail.Text) detail.Text=label;
            Follow();
        }
        internal void Move(ShellLayer.XY p)
        {
            if (host==null || host.IsDisposed || previous is { } last && last.x==p.x && last.y==p.y) return;
            previous=p;
            if (!work.Contains(p.x,p.y)) work=Forms.Screen.FromPoint(new System.Drawing.Point(p.x,p.y)).WorkingArea;
            double scale=host.CompositionTarget.TransformToDevice.M11;
            int w=(int)Math.Ceiling(Width*scale), h=(int)Math.Ceiling(Height*scale), gap=(int)Math.Ceiling(12*scale);
            int x=p.x+gap+w<=work.Right ? p.x+gap : p.x-w-gap;
            int y=p.y+gap+h<=work.Bottom ? p.y+gap : p.y-h-gap;
            RecoveryCore.SetWindowPos(host.Handle,new IntPtr(-1),x,y,w,h,0x10|0x40|0x200);
        }
        public void Dispose()
        {
            if (host is { IsDisposed:false }) {host.RootVisual=null;host.Dispose();}
            host=null;
        }
    }
}
