namespace DeskZones;

sealed partial class Desktop
{
    internal static void CheckConsent(Paths paths)
    {
        var file = Path.Combine(paths.Home,"license-accepted.txt");
        void Attempt(bool accept)
        {
            string? before = File.Exists(file) ? File.ReadAllText(file) : null;
            bool opened = false;
            var dispatch = Application.Current.Dispatcher.InvokeAsync(() => {
                var d = Application.Current.Windows.OfType<Sheet>().Single();
                opened = true;
                try
                {
                    var docs=Descendants<ComboBox>(d).Single(c=>c.Items.Count>3);
                    var buttons=d.Actions.Children.OfType<Button>().ToArray();
                    docs.SelectedIndex=1;
                    if (buttons[1].IsVisible || !buttons[2].IsVisible) throw new IOException("Agreement navigation");
                    buttons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (docs.SelectedIndex!=0 || !buttons[1].IsVisible) throw new IOException("Return to agreement");
                    buttons[accept ? 1 : 0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                finally { if (d.IsVisible) d.Close(); }
            },DispatcherPriority.ApplicationIdle);
            bool result=LicenseCenter.Accept(paths.Home);
            string? after = File.Exists(file) ? File.ReadAllText(file) : null;
            if (!opened || result!=accept || (accept ? after==null : after!=before) || File.Exists(Paths.DatabasePath(paths.Home)))
                throw new IOException("Unexpected first-run consent or profile change");
            dispatch.Task.GetAwaiter().GetResult();
        }
        Attempt(false);
        Attempt(true);
        var fallback=Application.Current.Dispatcher.InvokeAsync(
            ()=>Application.Current.Windows.OfType<Sheet>().Single().Close(),DispatcherPriority.ApplicationIdle);
        if (!LicenseCenter.Accept(paths.Home) || !fallback.Abort()) throw new IOException("Repeated consent prompt");
        File.WriteAllText(file,"previous version");
        Attempt(false);
        File.WriteAllText(Path.Combine(paths.Home,"..","licenses.txt"),"PASS decline, accept, persist, re-prompt before profile startup\n");
    }

    async Task LicenseChecks()
    {
        var log=Path.Combine(paths.Home,"..","licenses.txt");
        void Check(bool success,string label)
        {
            if (!success) throw new IOException(label);
            File.AppendAllText(log,"PASS "+label+"\n");
        }
        _=Dispatcher.BeginInvoke(()=>OpenSettings("general"));
        await Task.Delay(500);
        var settings=currentSettings!.Window;
        var open=Descendants<Button>(settings).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==L("许可与声明"));
        open.BringIntoView();
        await Task.Delay(180);
        Capture((FrameworkElement)settings.Content,"about");
        _=Dispatcher.BeginInvoke(()=>open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        await Task.Delay(350);
        var d=Application.Current.Windows.OfType<Sheet>().Single(w=>w.IsVisible && w!=settings);
        var picks=Descendants<ComboBox>(d).ToArray();
        var body=Descendants<TextBox>(d).Single(t=>t.IsReadOnly);
        var docs=picks.Single(c=>c.Items.Count>3);
        var langs=picks.Single(c=>c.Items.Count==3);
        Check(d.Actions.Children.Count==1 && docs.Items.Count==3+Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"licenses"),"*.txt").Length,"read-only about and complete document list");
        Capture((FrameworkElement)d.Content,"license");
        foreach(var (index,label) in new[]{"个人使用","個人使用","Personal use"}.Index())
        {
            langs.SelectedIndex=index;
            Check(body.Text.Contains(label) && body.Text.Contains("Windows SDK") && body.Text.Contains("© 2026 Dong Kuifeng"),label);
        }
        langs.SelectedIndex=0;
        for(int i=1;i<docs.Items.Count;i++)
        {
            docs.SelectedIndex=i;
            var file=i switch { 1=>"THIRD-PARTY-NOTICES.md",2=>"LICENSE",_=>Path.Combine("licenses",(string)docs.SelectedItem) };
            Check(body.Text.ReplaceLineEndings()==File.ReadAllText(Path.Combine(AppContext.BaseDirectory,file)).ReplaceLineEndings(),file);
        }
        docs.SelectedIndex=1;
        await Task.Delay(220);
        Capture((FrameworkElement)d.Content,"notices");
        d.Close();
        settings.Close();
        File.AppendAllText(log,"OK\n");
    }
}
