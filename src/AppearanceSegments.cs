namespace DeskZones;

// Keep target widths and keyboard focus fixed while the selection moves.
sealed class AppearanceSegments : Border
{
    readonly Button[] buttons;
    readonly Border highlight;
    readonly TranslateTransform offset=new();
    readonly bool primary;
    int current=-2;

    internal AppearanceSegments(bool primary,params Button[] options)
    {
        buttons=options; this.primary=primary;
        var tray=new Grid();
        Background=Brushes.Transparent;
        Padding=new(3); CornerRadius=new(10);
        highlight=new Border { BorderBrush=B(Palette.Accent), BorderThickness=new(0,0,0,2),
            Margin=Pad(9,0),CornerRadius=new(0),IsHitTestVisible=false,RenderTransform=offset };
        for(int i=0;i<buttons.Length;i++) tray.ColumnDefinitions.Add(new ColumnDefinition());
        tray.Children.Add(highlight);
        for(int i=0;i<buttons.Length;i++)
        {
            var button=buttons[i];
            Grid.SetColumn(button,i);
            button.HorizontalAlignment=HorizontalAlignment.Stretch;
            button.Padding=Pad(1,3); button.Margin=new(0);
            button.Height=button.MinHeight=primary ? 34 : 32;
            button.Background=Brushes.Transparent;button.BorderThickness=new(0);
            button.PreviewKeyDown+=(_,e)=>{
                if (e.Key!=Key.Left && e.Key!=Key.Right) return;
                e.Handled=true;
                int next=(Grid.GetColumn(button)+(e.Key==Key.Right ? 1 : -1)+buttons.Length)%buttons.Length;
                if (!buttons[next].IsEnabled) return;
                buttons[next].Focus();
                buttons[next].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            tray.Children.Add(button);
        }
        Child=tray;
    }

    internal void Select(int selected)
    {
        if (selected==current) return;
        var old=current;
        current=selected;
        double from=offset.X+(old-selected)*buttons[0].ActualWidth;
        highlight.Visibility=selected<0 ? Visibility.Hidden : Visibility.Visible;
        Grid.SetColumn(highlight,Math.Max(0,selected));
        offset.BeginAnimation(TranslateTransform.XProperty,null);
        if (!primary && Motion.Enabled && old>=0 && selected>=0 && IsVisible && Math.Abs(from)>1)
            offset.BeginAnimation(TranslateTransform.XProperty,
                new System.Windows.Media.Animation.DoubleAnimation(from,0,TimeSpan.FromMilliseconds(145)){
                    EasingFunction=new System.Windows.Media.Animation.CubicEase { EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut },
                    FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop });
        for(int i=0;i<buttons.Length;i++)
        {
            bool on=i==selected;
            var button=buttons[i];
            foreach(var text in ((StackPanel)button.Content).Children.OfType<TextBlock>())
            {
                text.Foreground=B(on ? Palette.Accent : Palette.Ink);
                if (text.Text.Length>1)
                {
                    text.FontWeight=on ? FontWeights.SemiBold : FontWeights.Normal;
                    text.FontSize=buttons.Length>2 ? 13 : 14;
                }
            }
            System.Windows.Automation.AutomationProperties.SetItemStatus(button,on ? L("当前页") : "");
        }
    }
}
