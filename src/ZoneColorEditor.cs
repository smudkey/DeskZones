namespace DeskZones;

sealed partial class Desktop
{
    sealed class ZoneColorEditor : StackPanel
    {
        sealed class DialogOwner(Window window) : Forms.IWin32Window
        {
            public IntPtr Handle=>new WindowInteropHelper(window).Handle;
        }
        readonly TextBox field=Box("");
        readonly Border sample=new() { Width=22,Height=22,CornerRadius=new(11),BorderBrush=B(Palette.Muted),
            BorderThickness=new(1),Margin=new(0,0,9,0) };
        readonly List<(string Hex,Border Ring,TextBlock Mark)> choices=[];
        readonly TextBlock help=Hint("");
        readonly Button restore;
        readonly string scope=L("统一设置所有分区的标题、文件名、待办、速记和日历文字。");
        bool syncing;
        string last=TitleContrast.Ink;
        internal string Value { get; private set; }="";
        internal bool Invalid { get; private set; }
        internal Action? Changed;

        internal ZoneColorEditor(Sheet owner,string initial)
        {
            restore=Btn(L("恢复自动"),()=>Set(""),bg:"00000000",fg:Palette.Accent,pad:5);
            Children.Add(Sides(T(L("文字颜色"),15,Palette.Ink,true),restore));
            var colors=new System.Windows.Controls.Primitives.UniformGrid {Rows=1,Margin=new(0,3,0,7)};
            foreach(var hex in new[]{"FFFFFF","F0F4F8","B3DDFF","98F6DE","FFE2A4","FFB9CD","CAB8FF","16263B","000000"})
            {
                var fill=(SolidColorBrush)B(hex);
                var mark=G("\uE73E",13,TitleContrast.Luminance(fill.Color)>.25 ? "102135" : "FFFFFF");
                mark.HorizontalAlignment=HorizontalAlignment.Center;
                var disk=Card(mark,hex,12);
                disk.Width=disk.Height=23;disk.BorderBrush=B("80919CAF");disk.BorderThickness=new(1);
                var ring=Card(disk,"00000000",16,1);
                ring.BorderThickness=new(2);
                var button=Btn("#"+hex,()=>Set(hex),bg:"00000000");
                button.ToolTip="#"+hex;button.Content=ring;button.Padding=button.Margin=new(0);
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
                choices.Add((hex,ring,mark));
                colors.Children.Add(button);
            }
            Children.Add(colors);
            var more=Btn(L("更多颜色…"),()=>{
                if (TitleContrast.Custom(last) is not Color c) return;
                using var dialog=new Forms.ColorDialog { FullOpen=true,AnyColor=true,
                    Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B) };
                if (dialog.ShowDialog(new DialogOwner(owner))==Forms.DialogResult.OK)
                    Set($"{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}");
            },"\uE790",Palette.Tint,Palette.Accent,9);
            var row=new DockPanel();
            row.Children.Add(sample);
            DockPanel.SetDock(more,Dock.Right);row.Children.Add(more);
            field.FontFamily=new("Consolas");field.FontSize=14;field.Margin=new(0,0,9,0);
            field.ToolTip=L("输入 6 位十六进制颜色，例如 #A8D8FF");
            System.Windows.Automation.AutomationProperties.SetName(field,L("文字色值"));
            field.GotKeyboardFocus+=(_,_)=>field.SelectAll();
            field.TextChanged+=(_,_)=>{
                if (syncing) return;
                var hex=TitleContrast.Normalize(field.Text);
                if (hex!="") Set(hex,false);
                else
                {
                    Invalid=true;
                    field.BorderBrush=B(Palette.Warn);
                    help.Text=(string)field.ToolTip;help.Foreground=B(Palette.Warn);
                    Changed?.Invoke();
                }
            };
            field.LostKeyboardFocus+=(_,_)=>Set(Value);
            field.KeyDown+=(_,e)=>{
                if (e.Key==Key.Enter) { e.Handled=true;if (!Invalid) Set(Value); }
            };
            row.Children.Add(field);Children.Add(row);
            help.Margin=new(0,7,0,0);Children.Add(help);
            IsEnabled=!SystemParameters.HighContrast;
            Set(TitleContrast.Normalize(initial));
        }

        internal void Activate()=>Set(last);
        internal void Set(string value,bool sync=true)
        {
            bool notify=value!=Value || Invalid;
            Invalid=false;
            Value=value;
            if (value!="") last=value;
            if (sync)
            {
                syncing=true;
                field.Text="#"+last;
                syncing=false;
            }
            field.BorderBrush=B(Palette.Line);
            sample.Background=new SolidColorBrush(TitleContrast.Custom(last) ?? SystemColors.WindowTextColor);
            restore.IsEnabled=value!="";
            foreach(var (hex,ring,mark) in choices)
            {
                ring.BorderBrush=hex==value ? B(Palette.Accent) : Brushes.Transparent;
                mark.Visibility=hex==value ? Visibility.Visible : Visibility.Hidden;
            }
            help.Foreground=B(Palette.Muted);help.Text=scope;
            if (notify) Changed?.Invoke();
        }
    }
}
