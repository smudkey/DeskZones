using Microsoft.Win32;
using LoginState = DeskZones.LoginStartup.State;

namespace DeskZones;

// Only change the named per-user Run value on an explicit settings action.
// Explorer's approval belongs to Windows; never change it to bypass a disabled item.
internal sealed class LoginStartup(string runKey, string approvalKey, string executable)
{
    internal const string Name = "DeskZones";
    internal const string Argument = "--startup";
    const string Suffix = "\" " + Argument;
    internal static LoginStartup CurrentUser() => new(
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
        Environment.ProcessPath ?? "");

    internal enum State { Off, On, Moved, Disabled, Conflict, Unavailable, Unsupported }
    string Command => "\"" + executable + Suffix;
    static bool IsApp(string path) => Path.IsPathFullyQualified(path) &&
        !path.Contains('"') && Path.GetFileName(path).Equals("DeskZones.exe", StringComparison.OrdinalIgnoreCase);
    static bool Inaccessible(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    State Inspect(RegistryKey? key)
    {
        var entry=key?.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool supported=IsApp(executable) && Command.Length<=260;
        if (entry==null) return supported ? State.Off : State.Unsupported;
        if (entry is not string command || key!.GetValueKind(Name)!=RegistryValueKind.String ||
            !command.StartsWith('"') || !command.EndsWith(Suffix,StringComparison.Ordinal) ||
            command.Length<=Suffix.Length+1 || !IsApp(command[1..^Suffix.Length]))
            return State.Conflict;
        if (!command.Equals(Command,StringComparison.OrdinalIgnoreCase)) return State.Moved;
        using var approval=Registry.CurrentUser.OpenSubKey(approvalKey);
        // Best-effort indication for the disabled states reported by Windows 11.
        return approval?.GetValue(Name) is byte[] { Length: >= 4 } data && BitConverter.ToUInt32(data) is 3 or 7
            ? State.Disabled : State.On;
    }

    internal State Read()
    {
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(runKey);
            return Inspect(key);
        }
        catch (Exception ex) when (Inaccessible(ex)) { return State.Unavailable; }
    }

    internal bool Change(State expected, bool enable)
    {
        if (enable ? expected is not (State.Off or State.Moved) :
            expected is not (State.On or State.Moved or State.Disabled)) return false;
        if (enable && (!IsApp(executable) || Command.Length>260 || !File.Exists(executable))) return false;
        try
        {
            using var key=enable ? Registry.CurrentUser.CreateSubKey(runKey) : Registry.CurrentUser.OpenSubKey(runKey,true);
            if (key==null || Inspect(key)!=expected) return false;
            if (enable) key.SetValue(Name,Command,RegistryValueKind.String);
            else key.DeleteValue(Name,false);
            var result=Inspect(key);
            return enable ? result is State.On or State.Disabled : result is State.Off or State.Unsupported;
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
    }
}

sealed partial class Desktop
{
#if DESKZONES_CHECKS
    LoginStartup? sampleStartup;
#endif
    void StartupOption(SettingsHost hub, Action<string,string,string,FrameworkElement> item)
    {
        var title=L("开机启动");
        LoginStartup? service=demo || shot || previewOnly ? null : LoginStartup.CurrentUser();
#if DESKZONES_CHECKS
        if (shot) service=sampleStartup;
#endif
        var state=service?.Read() ?? LoginState.Off;
        var toggle=Switch(title,state is LoginState.On or LoginState.Moved);
        toggle.IsEnabled=service!=null && state is LoginState.On or LoginState.Off or LoginState.Moved;
        string description=service==null ? L("演示模式不会更改 Windows 启动项。") : state switch {
            LoginState.Moved => L("启动项仍指向其他位置。更新路径后将启动当前版本。"),
            LoginState.Disabled => L("Windows 已禁用此启动项，请在系统设置中启用。"),
            LoginState.Conflict => L("已有其他同名启动项，请先在 Windows 中检查。"),
            LoginState.Unavailable => L("无法读取 Windows 启动项，请检查当前账户权限。"),
            LoginState.Unsupported => L("请将 DeskZones.exe 放在较短的固定路径后再设置。"),
            _ => L("登录 Windows 后自动运行 DeskZones，仅对当前用户生效。")
        };
        void Change(bool enable)
        {
            if (service==null) return;
            bool ok=service.Change(state,enable);
            hub.Refresh(title);
            hub.Status.Text=ok ? L("启动项已更新") : L("启动项未更改，请检查权限或程序位置。");
            hub.Status.Foreground=B(ok ? Palette.Good : Palette.Warn);
        }
        toggle.Click+=(_,_)=>Change(toggle.IsChecked==true);
        FrameworkElement action=state switch {
            LoginState.Moved=>Row(Btn(L("更新路径"),()=>Change(true)),toggle),
            LoginState.Disabled=>Row(Btn(L("移除启动项"),()=>Change(false)),
                Btn(L("系统设置"),()=>Process.Start(new ProcessStartInfo("ms-settings:startupapps"){UseShellExecute=true}))),
            _=>toggle
        };
        item("\uE7E8",title,description,action);
        if (service!=null) hub.UpdateState=()=>{
            if (hub.Window.IsActive && service.Read()!=state) hub.Refresh();
        };
    }
}
