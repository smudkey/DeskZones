#if RECOVERY_TOOL
using System;
using System.Windows.Forms;
using System.Globalization;
using System.Runtime.InteropServices;
[assembly:System.Reflection.AssemblyTitle("DeskZones Icon Recovery")]
[assembly:System.Reflection.AssemblyProduct("DeskZones")]
[assembly:System.Reflection.AssemblyCompany("Dong Kuifeng")]
[assembly:System.Reflection.AssemblyCopyright("Copyright © 2026 Dong Kuifeng")]
[assembly:System.Reflection.AssemblyVersion("1.4.39.0")]
namespace DeskZones
{
    internal static class RecoveryTool
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetPropW(IntPtr wnd,string key,IntPtr value);
        // Only exercise a fresh, private list. No Explorer handles in this path.
        static int SelfTest()
        {
            int pid=System.Diagnostics.Process.GetCurrentProcess().Id;
            using(var control=new ListView())
            using(var pause=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,RecoveryCore.PauseName(pid)))
            {
                var h=control.Handle;
                Func<IntPtr> sample=delegate { return h; };
                if(!RecoveryCore.SetWindowPos(h,IntPtr.Zero,0,0,0,0,RecoveryCore.Preserve|0x80)) return 10;
                if(RecoveryCore.Rescue(sample)!=RecoveryCore.Result.Nothing || RecoveryCore.Visible(h)) return 11;
                if(!SetPropW(h,RecoveryCore.Marker,new IntPtr(pid))) return 12;
                if(RecoveryCore.Rescue(sample)!=RecoveryCore.Result.Restored || !RecoveryCore.Visible(h)) return 13;
                if(!pause.WaitOne(0) || RecoveryCore.Owner(h)!=0) return 14;
                using(var oldPause=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,RecoveryCore.LegacyPauseName(pid)))
                {
                    if(!SetPropW(h,RecoveryCore.LegacyMarker,new IntPtr(pid))) return 15;
                    if(!RecoveryCore.SetWindowPos(h,IntPtr.Zero,0,0,0,0,RecoveryCore.Preserve|0x80)) return 16;
                    if(RecoveryCore.Rescue(sample)!=RecoveryCore.Result.Restored || !RecoveryCore.Visible(h) ||
                        !oldPause.WaitOne(0) || RecoveryCore.Owner(h)!=0) return 17;
                }
                return 0;
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            if(Array.IndexOf(args,"--self-test")>=0) return SelfTest();
            bool zh=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
            RecoveryCore.Result result;
            try { result=RecoveryCore.Rescue(RecoveryCore.DesktopList); }
            catch { result=RecoveryCore.Result.Failed; }
            string text;
            switch(result)
            {
                case RecoveryCore.Result.Restored:
                    text=zh?"已还原 DeskZones 隐藏的桌面图标。":"Desktop icons hidden by DeskZones have been restored."; break;
                case RecoveryCore.Result.Nothing:
                    text=zh?"没有发现 DeskZones 隐藏的图标。已保留 Windows 当前显示设置。":"No icons hidden by DeskZones were found. Windows settings are unchanged."; break;
                case RecoveryCore.Result.Unavailable:
                    text=zh?"未找到 Windows 桌面。请等待资源管理器就绪后重试。":"Desktop unavailable. Retry when Explorer is ready."; break;
                default:
                    text=zh?"未能确认已恢复。请重试，或在桌面右键 → 查看 → 显示桌面图标。":"Could not verify restoration. Retry or use Desktop > View > Show desktop icons."; break;
            }
            bool ok=result==RecoveryCore.Result.Restored || result==RecoveryCore.Result.Nothing;
            if(Array.IndexOf(args,"--quiet")<0)
                MessageBox.Show(text,zh?"DeskZones · 桌面图标恢复":"DeskZones Icon Recovery",MessageBoxButtons.OK,ok?MessageBoxIcon.Information:MessageBoxIcon.Warning);
            return (int)result;
        }
    }
}
#endif
