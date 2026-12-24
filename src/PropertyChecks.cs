namespace DeskZones;

sealed partial class Desktop
{
    static class TestSheet
    {
        delegate bool Visit(IntPtr hwnd,IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,Visit visit,IntPtr state);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr hwnd,IntPtr after,string type,string? name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);

        // Only inspect property sheets in this isolated test process.
        internal static async Task<string> Observe()
        {
            for(int i=0;i<80;i++)
            {
                await Task.Delay(75).ConfigureAwait(false);
                string title="";
                using var process=Process.GetCurrentProcess();
                foreach (ProcessThread thread in process.Threads)
                {
                    EnumThreadWindows((uint)thread.Id,(hwnd,_)=>{
                        if (!IsWindowVisible(hwnd) || FindWindowEx(hwnd,0,"SysTabControl32",null)==0) return true;
                        var text=new StringBuilder(512);
                        GetWindowText(hwnd,text,text.Capacity);
                        title=text.ToString();
                        PostMessageW(hwnd,0x10,0,0);
                        return false;
                    },0);
                    if (title!="") return title;
                }
            }
            return "";
        }
    }

    static void SampleShortcut(string link,string file)
    {
        dynamic maker=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        dynamic shortcut=maker.CreateShortcut(link);
        shortcut.TargetPath=file;
        shortcut.Save();
        Marshal.ReleaseComObject(shortcut);
        Marshal.ReleaseComObject(maker);
    }

    async Task PropertyChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"properties.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        string file=Path.Combine(root,"样例 文本.txt"),folder=Path.Combine(root,"样例 目录");
        string link=Path.Combine(root,"样例 快捷方式.lnk");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file,"Sample");
        SampleShortcut(link,file);
        var inbox=layout.Zones.First(z=>z.Id=="inbox");
        async Task SheetFor(Entry entry,string expected,bool capture=false)
        {
            var host=zones[inbox.Id];
            AppFileMenu(host,entry,inbox);
            await Task.Delay(180);
            if (FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("No menu");
            var command=menu.Items.OfType<MenuItem>().Last();
            Check(System.Windows.Automation.AutomationProperties.GetName(command)=="属性","Properties at bottom of file menu");
            if (capture) Capture(menu,"properties-menu");
            menu.IsOpen=false;
            var observed=TestSheet.Observe();
            command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var title=await observed;
            Check(title!="" && title.Contains(expected),"native sheet: "+title);
            await Task.Delay(200);
        }
        var text=new Entry(file,"分区入口",false,DateTime.UtcNow);
        await SheetFor(text,"样例 文本",true);
        await SheetFor(new Entry(folder,"映射",true,DateTime.UtcNow,true),"样例 目录");
        Embed();await Task.Delay(200);
        Check(Embedded,"desktop attached");
        await SheetFor(new Entry(link,"映射",false,DateTime.UtcNow,true),"样例 快捷方式");
        var selected=Inbox().Take(2).ToArray();
        Check(selected.Length==2,"two desktop files");
        selection.UnionWith(selected.Select(f=>f.Key));
        await SheetFor(selected[0],"");
        Check(Embedded && File.ReadAllText(file)=="Sample" && File.Exists(link) && Directory.Exists(folder),"originals intact");
        bool rejected=false;
        try { FileProperties.Show(0,[new Entry(file+".missing","分区入口",false,DateTime.UtcNow)]); }
        catch(IOException) { rejected=true; }
        Check(rejected,"missing original rejected");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
