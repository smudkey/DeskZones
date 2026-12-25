namespace DeskZones;

static class LicenseCenter
{
    const string Prefix = "DeskZones.Legal.";
    const string Agreement = "EULA.md";
    const string Notices = "THIRD-PARTY-NOTICES.md";
    static string Read(string name)
    {
        using var stream = typeof(LicenseCenter).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    // Renew on changes to the agreed terms, not on application updates.
    internal static bool Accept(string directory)
    {
        var file = Path.Combine(directory, "license-accepted.txt");
        string digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            Encoding.UTF8.GetBytes(Read(Agreement)+"\0"+Read("Windows-SDK.txt"))));
        try { if (File.Exists(file) && File.ReadAllText(file) == digest) return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var previous = Language.Current;
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        Language.Set(culture.TwoLetterISOLanguageName != "zh" ? "en" :
            culture.Name is "zh-TW" or "zh-HK" or "zh-MO" or "zh-Hant" ? "zh-TW" : "zh-CN");
        try
        {
            if (!Show(null)) return false;
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(file,digest);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(L("无法保存许可状态，下次启动时将再次询问。"),"DeskZones");
            }
            return true;
        }
        finally { Language.Set(previous); }
    }

    internal static bool Show(Window? owner)
    {
        bool first = owner == null;
        var d = new Sheet(owner, L("许可与声明"), 830, 660);
        var chooser = new ComboBox { MinHeight=34, VerticalContentAlignment=VerticalAlignment.Center };
        var languages = new ComboBox {
            ItemsSource=Language.Choices.Select(x=>x.Label), SelectedItem=Language.Label,
            MinHeight=34, Width=144, VerticalContentAlignment=VerticalAlignment.Center, Margin=new(12,0,0,0)
        };
        System.Windows.Automation.AutomationProperties.SetName(languages,"Language");
        var summary = Hint(L("个人非商业使用免费，商业用途需另行授权。"));
        summary.Margin = new(0,0,0,12);
        d.Top(summary);
        d.Top(Sides(chooser,languages));
        var text = new TextBox {
            IsReadOnly=true, FontSize=15, TextWrapping=TextWrapping.Wrap, AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            Margin=new(0,14,0,0), Padding=new(16,12,16,12), Background=B(Palette.Chrome),
            BorderBrush=B(Palette.Line), Foreground=B(Palette.Ink)
        };
        d.Body.Children.Add(text);
        d.Status.Text = "© 2026 Dong Kuifeng";
        var files = new[] { Agreement, Notices, "LICENSE" }.Concat(typeof(LicenseCenter).Assembly
            .GetManifestResourceNames().Where(n=>n.StartsWith(Prefix,StringComparison.Ordinal) && n.EndsWith(".txt"))
            .Select(n=>n[Prefix.Length..]).Order(StringComparer.Ordinal)).ToArray();
        Button? agree = null, back = null;
        void Render()
        {
            int index=chooser.SelectedIndex;
            if (index<0) return;
            var raw=Read(files[index]);
            if (index==0)
            {
                var parts=raw.Split("\n# ",StringSplitOptions.None);
                raw=parts[languages.SelectedIndex];
                raw=raw[(raw.IndexOf('\n')+1)..].Trim();
            }
            text.Text=raw;
            text.ScrollToHome();
            System.Windows.Automation.AutomationProperties.SetName(text,chooser.SelectedItem.ToString()!);
            if (agree!=null && back!=null)
            {
                agree.Visibility=index==0 ? Visibility.Visible : Visibility.Collapsed;
                back.Visibility=index==0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }
        void Localize()
        {
            int index=Math.Max(0,chooser.SelectedIndex);
            var prior=Language.Current;
            try
            {
                Language.Set(Language.Choices[languages.SelectedIndex].Code);
                d.Heading.Text=L("许可与声明");
                d.Title="DeskZones   /   "+d.Heading.Text;
                summary.Text=L("个人非商业使用免费，商业用途需另行授权。");
                System.Windows.Automation.AutomationProperties.SetName(chooser,L("选择许可文件"));
                d.Actions.Children.Clear();
                d.Actions.Children.Add(Btn(first ? L("不同意并退出") : L("关闭"),d.Close));
                if (first)
                {
                    agree=MainBtn(L("同意并继续"),()=>d.DialogResult=true);
                    d.Actions.Children.Add(agree);
                    back=MainBtn(L("返回用户协议"),()=>chooser.SelectedIndex=0);
                    d.Actions.Children.Add(back);
                }
                chooser.ItemsSource=files.Select(f=>f switch {
                    Agreement=>L("用户许可协议"), Notices=>L("第三方组件与许可"), "LICENSE"=>L("源码许可"), _=>f
                }).ToList();
                chooser.SelectedIndex=index;
            }
            finally { Language.Set(prior); }
        }
        chooser.SelectionChanged+=(_,_)=>Render();
        languages.SelectionChanged+=(_,_)=>Localize();
        Localize();
        return d.ShowDialog()==true;
    }
}
