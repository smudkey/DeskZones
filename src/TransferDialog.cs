namespace DeskZones;

sealed partial class Desktop
{
    sealed class TransferDialog : Window { }

    bool? ChooseTransfer(TransferRequest job,Entry[] files,bool canMove)
    {
        var zone=job.Target ?? job.Source;
        var skin=TransferSkin(zone);
        bool desktopTarget=Guard.Same(job.Destination,paths.Desktop);
        string title=desktopTarget ? L("放到桌面") : L("放入文件夹");
        var dialog=new TransferDialog
        {
            Title=title, Width=Math.Min(470,SystemParameters.WorkArea.Width-12),
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,
            ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,
            FontFamily=new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI"),FontSize=14,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,UseLayoutRounding=true
        };
        if (IsVisible) {dialog.Owner=this;dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;}

        var emblem=G(desktopTarget ? "\uE7F4" : "\uE8B7",18,skin.Accent);
        emblem.Margin=new(0,0,10,0);
        var cancel=Btn(L("取消"),dialog.Close,"","00000000",skin.Muted,8);
        cancel.IsCancel=true;cancel.ToolTip="Esc";
        var header=Sides(Row(emblem,T(title,17,skin.Ink,true)),cancel);
        header.Background=Brushes.Transparent;
        header.MouseLeftButtonDown+=(_,e)=>{ if(e.LeftButton==MouseButtonState.Pressed) dialog.DragMove(); };
        header.Margin=new(0,0,-8,12);
        var file=files[0];
        var fileName=T(files.Length==1 ? file.Name : file.Name+F(" 等 {0} 项",files.Length),15,skin.Ink,true);
        fileName.ToolTip=string.Join(Environment.NewLine,files.Take(12).Select(f=>f.Path));
        fileName.TextWrapping=TextWrapping.Wrap;fileName.MaxHeight=44;

        var directories=files.Select(e=>Path.GetDirectoryName(e.Path)!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string Location(string dir)=>Guard.Same(dir,paths.Desktop) ? L("桌面") :
            Guard.Same(dir,paths.Shared) ? L("公共桌面") : FolderName(dir);
        var source=T(directories.Length==1 ? Location(directories[0]) : F("{0} 个位置",directories.Length),13,skin.Muted);
        source.ToolTip=string.Join(Environment.NewLine,directories.Take(10));
        var destination=T(Location(job.Destination),13,skin.Accent,true);
        destination.ToolTip=job.Destination;
        var arrow=G("\uE72A",12,skin.Muted);arrow.HorizontalAlignment=HorizontalAlignment.Center;
        source.MaxWidth=160;source.HorizontalAlignment=HorizontalAlignment.Left;
        var route=new DockPanel { Margin=new(0,6,0,0) };
        arrow.Margin=new(9,0,9,0);
        route.Children.Add(source);route.Children.Add(arrow);route.Children.Add(destination);
        // Two similarly named folders need the full destination to distinguish them.
        if (directories.Any(dir=>Guard.Same(Location(dir),destination.Text)))
        {
            destination.Text=job.Destination;destination.TextWrapping=TextWrapping.Wrap;
        }
        var details=Col(fileName,route);
        details.Margin=new(14,0,0,0);
        details.VerticalAlignment=VerticalAlignment.Center;
        var fileRow=Columns((-52,FileArt(file,52)),(1,details));
        fileRow.Margin=new(0,0,0,18);
        var line=new Border { Background=B(Glass?"30FFFFFF":skin.Line),Height=1,Margin=new(0,0,0,16) };
        bool move=false;
        Button Option(bool moving,string label,string help,string icon)
        {
            string ink=moving ? skin.Ink : skin.Accent;
            var button=Btn(label,()=>{move=moving;dialog.DialogResult=true;},"",
                "00000000",ink,0);
            button.BorderBrush=B(ink);button.BorderThickness=new(1);
            button.Height=66;button.Padding=button.Margin=new(0);
            button.HorizontalAlignment=HorizontalAlignment.Stretch;
            var glyph=G(icon,19,ink);glyph.Margin=new(0,0,11,0);
            var hint=T(help,12,ink);hint.Opacity=.84;hint.Margin=new(0,3,0,0);
            button.Content=Row(glyph,Col(T(label,14,ink,true),hint));
            button.ToolTip=job.Destination;
            return button;
        }
        var copy=Option(false,desktopTarget ? L("复制到桌面") : L("复制到文件夹"),L("保留原件"),"\uE8C8");
        copy.IsDefault=true;
        var actions=new System.Windows.Controls.Primitives.UniformGrid { Rows=1 };
        actions.Children.Add(copy);
        if (canMove)
        {
            copy.Margin=new(0,0,5,0);
            var relocate=Option(true,desktopTarget ? L("移动到桌面") : L("移动到文件夹"),L("从原文件夹移走"),"\uE8DE");
            relocate.Margin=new(5,0,0,0);
            actions.Children.Add(relocate);
        }
        var note=T(L("同名项目会自动重命名，不覆盖已有文件。"),12,skin.Muted);
        note.TextWrapping=TextWrapping.Wrap;
        var info=G("\uE946",13,skin.Muted);info.Margin=new(0,0,7,0);
        var footer=new DockPanel { Margin=new(0,13,0,0) };
        footer.Children.Add(info);footer.Children.Add(note);
        var face=new FrostPlate
        {
            Child=Col(header,fileRow,line,actions,footer), CornerRadius=new(16),
            Padding=new(20,12,20,17), BorderThickness=new(1),
            BorderBrush=B(Glass ? "48FFFFFF":skin.Line),
            Background=B(Glass ? Finish(ZoneSkin,86,zone?.Finish ?? "") : skin.Surface),
            Margin=new(2)
        };
        if (Glass)
        {
            var image=prefs.FollowDesktopWallpaper && (Embedded || floating) ? desktopFrost : panelFrost;
            face.Backdrop=r=>image?.Slice(r,r,.98,Frosted);
        }
        var root=new Grid();root.Children.Add(face);dialog.Content=root;
        dialog.Loaded+=(_,_)=>{
            if (!shot && ShellLayer.GetCursorPos(out var p))
            {
                var area=Forms.Screen.FromPoint(new System.Drawing.Point(p.x,p.y)).WorkingArea;
                var dpi=VisualTreeHelper.GetDpi(dialog);
                var width=(int)Math.Ceiling(dialog.ActualWidth*dpi.DpiScaleX);
                var height=(int)Math.Ceiling(dialog.ActualHeight*dpi.DpiScaleY);
                int x=Math.Clamp(p.x-width/2,area.Left,Math.Max(area.Left,area.Right-width));
                int y=Math.Clamp(p.y-36,area.Top,Math.Max(area.Top,area.Bottom-height));
                RecoveryCore.SetWindowPos(new WindowInteropHelper(dialog).Handle,0,x,y,0,0,0x1|0x4|0x10);
            }
            Motion.Enter(face,4,125);
        };
        return dialog.ShowDialog()==true ? move : null;
    }
}
