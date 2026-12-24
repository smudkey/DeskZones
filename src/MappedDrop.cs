namespace DeskZones;

sealed partial class Desktop
{
    bool CurrentMapping(Zone zone, Entry entry) =>
        !exiting && !writeBlocked && !movingZone && layout.Zones.Contains(zone) &&
        entry.Mapped && entry.Shortcut==null && entry.ArchiveItem==null && zone.Portal &&
        Guard.Same(Path.GetDirectoryName(entry.Path) ?? "",zone.Folder) &&
        Guard.Under(zone.Folder,zone.CurrentRoot) && !Guard.Under(paths.Desktop,entry.Path) &&
        !Guard.Under(entry.Path,paths.Home) && !Guard.Under(paths.Home,entry.Path) &&
        (!demo || Guard.Under(entry.Path,Path.GetDirectoryName(paths.Desktop)!));

    // Capture the exact destination at release; a tab other than the displayed
    // one and a folder tile are independent of the current zone's background.
    sealed record FolderLanding(string Path,string? TabId=null,Entry? Tile=null);
    sealed record TransferRequest(string[] Paths,string Destination,Zone? Target,Zone? Source,
        Entry[]? Originals,bool AllowMove,Point? At=null,FolderLanding? Landing=null);

    static FolderLanding? FolderTarget(Zone zone,FrameworkElement? hit)
    {
        if (hit is Button {Tag:TabHit tab})
        {
            if (tab.Index<0 || tab.Index>zone.Tabs.Count) return null;
            var page=zone.At(tab.Index);
            return page.Root.Length==0 ? null : new(page.Folder,page.Id);
        }
        if (hit is Border {DataContext:Entry {Folder:true,Shortcut:null} directory})
            return new(directory.Path,Tile:directory);
        return zone.Portal ? new(zone.Folder) : null;
    }

    bool StillTargets(Zone z,FolderLanding landing)
    {
        if (!layout.Zones.Contains(z) || z.Widget) return false;
        if (landing.TabId is string id)
            return Enumerable.Range(0,z.Tabs.Count+1).Select(z.At).Any(t=>
                t.Id==id && t.Root.Length!=0 && Guard.Same(t.Folder,landing.Path) && Guard.Under(t.Folder,t.Root));
        if (landing.Tile is Entry tile)
        {
            if (!tile.Folder || tile.Mapped!=z.Portal || !Guard.Same(tile.Path,landing.Path)) return false;
            if (z.Portal)
                return Guard.Same(Path.GetDirectoryName(tile.Path) ?? "",z.Folder) &&
                    Guard.Under(tile.Path,z.CurrentRoot) && catalog.GetValueOrDefault(z.Folder,[]).Any(e=>e.Key==tile.Key && e.Folder);
            return GroupItems().Any(e=>e.Key==tile.Key && e.Folder && Group(e)==z.Id);
        }
        return z.Portal && Guard.Same(z.Folder,landing.Path) && Guard.Under(z.Folder,z.CurrentRoot);
    }

    static string FolderName(string path)
    {
        var name=Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return name.Length==0 ? path : name;
    }
    bool ValidRoute(TransferRequest job)
    {
        if (exiting || writeBlocked || movingZone || job.Paths.Length==0) return false;
        if (job.Target is Zone z && (job.Landing==null || !Guard.Same(job.Destination,job.Landing.Path) ||
            !StillTargets(z,job.Landing))) return false;
        if (job.Source!=null && !CurrentMapping(job.Source,job.Originals![0])) return false;
        var sandbox=Path.GetDirectoryName(paths.Desktop)!;
        bool Local(string path)=>Path.IsPathFullyQualified(path) && !path.StartsWith('\\') &&
            !Guard.Under(path,paths.Home) && (!demo || Guard.Under(path,sandbox));
        return Local(job.Destination) && job.Paths.All(p=>Local(p) && !Guard.Under(paths.Home,p) &&
            !Guard.Under(paths.Desktop,p) && !Guard.Under(job.Destination,p) &&
            !Guard.Same(Path.GetDirectoryName(p) ?? "",job.Destination));
    }

    DropPlan? FolderPlan(Zone zone,FolderLanding landing,string[] files,DragDropEffects effect,bool allowMove,Entry[]? entries=null,Zone? source=null)
    {
        var job=new TransferRequest(files,landing.Path,zone,source,entries,allowMove,Landing:landing);
        return ValidRoute(job) ? new(effect,files.Select(Entry.Identity).ToArray(),null,job) : null;
    }

    Task DropMapped(Zone zone, Entry entry, Point? point)
    {
        if (hold || !CurrentMapping(zone,entry)) return Task.CompletedTask;
        if (Guard.Same(zone.Folder,paths.Desktop) || Guard.Same(zone.Folder,paths.Shared))
        {
            if (iconsActive && point is Point at) PlaceOnDesktop([entry.Key],at);
            else Flash(L("此项目已在桌面。"));
            return Task.CompletedTask;
        }
        return RunTransfer(new([entry.Path],paths.Desktop,null,zone,[entry],true,point));
    }

    async Task RunTransfer(TransferRequest job)
    {
        if (hold || exiting) return;
        hold=true;
        int completed=0;
        try
        {
            const string changed="文件已变化，请刷新后重试。";
            Guard.Check(ValidRoute(job),"目标已变化");
            var entries=job.Originals!=null && !job.Originals.Any(e=>e.IsZoneLink) ? job.Originals : job.Paths.Select(p=>Entry.FromDisk(new FileInfo(p),"",false) ??
                throw new IOException(changed)).ToArray();
            var folderId=Guard.FolderIdentity(job.Destination);
            var expected=await Task.Run(()=>entries.Select(e=>Guard.ItemStamp(e,changed)).ToArray());
            Guard.Check(ValidRoute(job),"目标已变化");
            bool canMove=job.AllowMove && entries.All(CanRemoveOriginal);
            if (ChooseTransfer(job,entries,canMove) is not bool move || exiting) return;
            Guard.Check(ValidRoute(job) && (!move || canMove),"目标已变化");
            var owner=new WindowInteropHelper(this).Handle;
            bool toDesktop=Guard.Same(job.Destination,paths.Desktop);
            for (int i=0;i<entries.Length;i++)
            {
                if (exiting) return;
                Guard.Check(ValidRoute(job),"目标已变化");
                var result=await Recycle.Transfer(entries[i],expected[i],job.Destination,folderId,move,owner,!demo);
                if (exiting) return;
                if (result==null) break;
                completed++;
                if (toDesktop)
                {
                    var key=Entry.Identity(result);
                    layout.Items[key]=job.At is Point p ? new(OnDesktop,0,new(p.X,p.Y)) : new(OnDesktop,0,NewItem:true);
                    layout.KnownDesktop?.Add(key);
                }
                if (move)
                {
                    selection.Remove(entries[i].Key);
                    layout.Items.Remove(entries[i].Key);
                    lastGroup=null;
                }
            }
            if (completed==entries.Length)
                Flash(F(move ? "已移动 {0} 项到「{1}」" : "已复制 {0} 项到「{1}」",completed,
                    toDesktop ? L("桌面") : FolderName(job.Destination)));
            else Flash(F("已完成 {0}/{1} 项，请检查目标文件夹。",completed,entries.Length));
        }
        catch (Exception ex)
        {
            if (!exiting) Flash(F("已完成 {0}/{1} 项，请检查目标文件夹。",completed,job.Paths.Length)+" "+L(Archive.Describe(ex)));
        }
        finally
        {
            if (completed!=0 && !exiting) SaveNow();
            hold=false;
            Schedule(true);
        }
    }
}

