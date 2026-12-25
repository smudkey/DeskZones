using Microsoft.Win32;
using LoginState = DeskZones.LoginStartup.State;

namespace DeskZones;

sealed partial class Desktop
{
    async Task StartupChecks()
    {
        if (!shot || !demo) throw new IOException("Sandbox only");
        var log=Path.Combine(paths.Home,"..","startup.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        Check(Embedded && tray.Visible && !IsVisible && !ShowActivated && !iconsActive,
            "login opens sample zones without activating the panel or touching Windows icons");
        Reveal();
        await Task.Delay(180);
        Check(IsVisible && !Embedded && board.ActualWidth>0,"tray restores a usable panel");

        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        async Task<Sheet> General()
        {
            _=Dispatcher.BeginInvoke(()=>OpenSettings("general"));
            await Task.Delay(350);
            return currentSettings!.Window;
        }
        CheckBox SwitchOf(Sheet d)=>Descendants<CheckBox>(d).Single(b=>Name(b)==L("开机启动"));
        async Task Toggle(Sheet d)
        {
            var box=SwitchOf(d);
            box.IsChecked=box.IsChecked!=true;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(180);
        }
        var editor=await General();
        Check(!SwitchOf(editor).IsEnabled,"ordinary demo cannot modify startup settings");
        editor.Close();
        await Task.Delay(120);

        // These are temporary values below a unique test key, never Explorer's startup keys.
        var root=@"Software\DeskZones-Check-"+Guid.NewGuid().ToString("N");
        string entries=root+@"\Entries", approval=root+@"\Status";
        string exe=Path.Combine(Directory.CreateDirectory(Path.Combine(paths.Home,"示例 目录")).FullName,"DeskZones.exe");
        File.WriteAllText(exe,"sample only");
        var service=sampleStartup=new LoginStartup(entries,approval,exe);
        try
        {
            var auto=prefs.AutoCollect;
            editor=await General();
            Check(SwitchOf(editor).IsChecked==false && Registry.CurrentUser.OpenSubKey(entries)==null,
                "default is off and reading does not register");
            await Toggle(editor);
            using var key=Registry.CurrentUser.OpenSubKey(entries,true)!;
            Check((string?)key.GetValue(LoginStartup.Name)=="\""+exe+"\" --startup" &&
                new LoginStartup(entries,approval,exe).Read()==LoginState.On,"quoted Unicode path survives reopening");
            Check(SwitchOf(editor).IsChecked==true && prefs.AutoCollect==auto,"independent of auto collect");
            Capture((FrameworkElement)editor.Content,"startup");
            key.SetValue(LoginStartup.Name,"\""+Path.Combine(paths.Home,"DeskZones.exe")+"\" --startup");
            currentSettings!.Refresh();
            await Task.Delay(160);
            var update=Descendants<Button>(editor).Single(b=>Name(b)=="更新路径");
            update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(160);
            Check(service.Read()==LoginState.On && (string?)key.GetValue(LoginStartup.Name)=="\""+exe+"\" --startup",
                "explicit path update replaces stale location");
            using var status=Registry.CurrentUser.CreateSubKey(approval);
            status.SetValue(LoginStartup.Name,new byte[]{3,0,0,0,0,0,0,0,0,0,0,0});
            currentSettings.Refresh();
            await Task.Delay(160);
            Check(service.Read()==LoginState.Disabled && Descendants<Button>(editor).Any(b=>Name(b)=="系统设置") &&
                !service.Change(LoginState.On,true),"Windows disable takes priority");
            status.DeleteValue(LoginStartup.Name);
            key.SetValue("Another app","untouched");
            currentSettings.Refresh();
            await Task.Delay(160);
            await Toggle(editor);
            Check(service.Read()==LoginState.Off && key.GetValue(LoginStartup.Name)==null &&
                (string?)key.GetValue("Another app")=="untouched","turning off removes only DeskZones");
            key.SetValue(LoginStartup.Name,"another program");
            Check(!service.Change(LoginState.Off,true) && !service.Change(LoginState.On,false) &&
                (string?)key.GetValue(LoginStartup.Name)=="another program","unrelated same-name entry protected");
            key.DeleteValue(LoginStartup.Name);
            File.Delete(exe);
            Check(!service.Change(LoginState.Off,true) && service.Read()==LoginState.Off,"missing executable leaves startup off");
            editor.Close();
        }
        finally
        {
            sampleStartup=null;
            Registry.CurrentUser.DeleteSubKeyTree(root,false);
        }
        File.AppendAllText(log,"OK\n");
    }
}
