using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SlideHawk.Models;
using SlideHawk.Services;
using SlideHawk.Views;

namespace SlideHawk;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private Deck? _pendingDeck;
    private Slide? _pendingSlide;

    /// <summary>The presentation the Slides, Slide Sorter and Presenter view pages show.</summary>
    public Deck CurrentDeck { get; private set; } = SampleDecks.All[0];

    /// <summary>The slide last selected on any page, so switching views keeps your place.</summary>
    public Slide? CurrentSlide { get; private set; }

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        NavList.ItemsSource = ModuleCatalog.Sidebar;
        BuildDeckList();

        App.ThemeChanged += OnThemeChanged;
        SourceInitialized += (_, _) => SystemTheme.ApplyTitleBar(this, App.IsDark);
        UpdateThemeButton();
        RestorePlacement();

        Loaded += async (_, _) =>
        {
            if (SelfTest.IsRunning) { Application.Current.Shutdown(await SelfTest.RunAsync(this)); return; }
            if (Screenshots.IsRunning) { Application.Current.Shutdown(await Screenshots.RunAsync(this)); return; }
        };

        GoTo(App.StartPage ?? "home");
    }

    // ----- Navigation -----

    private string? _currentKey;
    private bool _selecting;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_selecting) return; // GoTo is choosing the page itself
        if (sender is FrameworkElement { DataContext: ModuleInfo module } && module.Key != _currentKey)
            Show(module);
    }

    /// <summary>Selects a sidebar section (or Settings) by key. <paramref name="force"/> rebuilds the page even if it's showing.</summary>
    public void GoTo(string key, bool force = false)
    {
        var module = ModuleCatalog.Find(key) ?? ModuleCatalog.Home;
        // Selecting the sidebar item raises Nav_Checked; don't let that build the page a second time
        // (it would use up a pending deck/slide and then show the default one).
        _selecting = true;
        try
        {
            if (module == ModuleCatalog.Settings)
                foreach (var m in ModuleCatalog.Sidebar) m.IsSelected = false;
            else
                module.IsSelected = true;
        }
        finally { _selecting = false; }
        if (force || _currentKey != module.Key) Show(module);
    }

    private void Show(ModuleInfo module)
    {
        _currentKey = module.Key;
        if (_pendingDeck != null && _pendingDeck != CurrentDeck) { CurrentDeck = _pendingDeck; CurrentSlide = null; }
        if (_pendingSlide != null) CurrentSlide = _pendingSlide;
        _pendingDeck = null;
        _pendingSlide = null;
        var slide = CurrentSlide?.Deck == CurrentDeck ? CurrentSlide : null;
        FrameworkElement page = module.Key switch
        {
            "home" => new HomeView(),
            "slides" => new EditorView(CurrentDeck, slide),
            "sorter" => new SorterView(CurrentDeck, slide),
            "presenter" => new PresenterView(CurrentDeck, slide),
            _ => new ComingSoonView(module),
        };
        SetPage(page);
        BuildDeckList();
    }

    /// <summary>Opens a presentation in the Slides view (or in the deck page that's showing).</summary>
    public void OpenDeck(Deck deck, string? page = null)
    {
        page ??= _currentKey is "sorter" or "presenter" ? _currentKey : "slides";
        _pendingDeck = deck;
        GoTo(page, force: true);
    }

    /// <summary>Opens a presentation at one slide (Home, Slide Sorter).</summary>
    public void OpenSlide(Slide slide, string page = "slides")
    {
        _pendingDeck = slide.Deck;
        _pendingSlide = slide;
        GoTo(page, force: true);
    }

    /// <summary>Pages call this when the selected slide changes, so the other views follow.</summary>
    public void SetCurrentSlide(Slide? slide)
    {
        CurrentSlide = slide;
        if (slide != null && slide.Deck != CurrentDeck)
        {
            CurrentDeck = slide.Deck;
            BuildDeckList();
        }
    }

    /// <summary>Plays the slide show full screen, from <paramref name="from"/> or from the first slide.</summary>
    public SlideShowWindow Present(Deck deck, Slide? from = null)
    {
        var show = new SlideShowWindow(deck, from ?? deck.Slides[0]) { Owner = this };
        show.Closed += (_, _) =>
        {
            if (show.LastSlide != null) SetCurrentSlide(show.LastSlide);
            Activate();
        };
        show.Show();
        return show;
    }

    public object? CurrentPage => PageHost.Content is ScrollViewer { Content: ContentControl { Content: var inner } } ? inner : PageHost.Content;

    private void SetPage(FrameworkElement page)
    {
        // The Slides and Presenter views fill the window; every other page scrolls with the usual Hawkline margins.
        FrameworkElement host = page is EditorView or PresenterView
            ? page
            : new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(40, 32, 40, 36),
                Focusable = false,
                Content = new ContentControl { MaxWidth = 1240, Content = page, Focusable = false },
            };
        PageHost.Content = host;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;

        // A short fade-and-rise so page changes feel smooth.
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void BuildDeckList()
    {
        DeckList.Children.Clear();
        foreach (var deck in SampleDecks.All)
        {
            bool current = deck == CurrentDeck && _currentKey is "slides" or "sorter" or "presenter";
            var row = new DockPanel();
            var count = new TextBlock { Text = $"{deck.Slides.Count}", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.SidebarMuted");
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            // A tiny swatch in the deck's theme colors
            var swatch = new Border
            {
                Width = 18, Height = 12, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = SlideRenderer.B(deck.Theme.Background), BorderThickness = new Thickness(0, 0, 0, 3), BorderBrush = SlideRenderer.B(deck.Theme.Accent),
            };
            row.Children.Add(swatch);
            row.Children.Add(new TextBlock { Text = deck.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal });
            var b = new Button
            {
                Style = (Style)FindResource("SidebarButton"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 8, 14, 8),
                ToolTip = $"{deck.Category} · {deck.Slides.Count} slides · {deck.Theme.Name} theme · {deck.EditedText}",
            };
            if (current) b.SetResourceReference(BackgroundProperty, "Brush.SidebarSelected");
            System.Windows.Automation.AutomationProperties.SetName(b, deck.Name);
            b.Click += (_, _) => OpenDeck(deck);
            DeckList.Children.Add(b);
        }
    }

    // ----- Sidebar buttons -----

    private void NewSlide_Click(object sender, RoutedEventArgs e) => Toaster.Soon("Adding slides");
    private void NewDeck_Click(object sender, RoutedEventArgs e) => Toaster.Soon("New presentations");
    private void Search_Click(object sender, MouseButtonEventArgs e) => Toaster.Soon("Search");
    private void Settings_Click(object sender, RoutedEventArgs e) => GoTo("settings");
    private void Theme_Click(object sender, RoutedEventArgs e) => App.SetThemePreference(App.IsDark ? AppTheme.Light : AppTheme.Dark);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.M: Toaster.Soon("Adding slides"); e.Handled = true; break;
                case Key.N: Toaster.Soon("New presentations"); e.Handled = true; break;
                case Key.O: Toaster.Soon("Opening PowerPoint files"); e.Handled = true; break;
                case Key.S: Toaster.Soon("Saving"); e.Handled = true; break;
                case Key.F: Toaster.Soon("Search"); e.Handled = true; break;
                case Key.OemComma: GoTo("settings"); e.Handled = true; break;
            }
        }
        else if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
        {
            Present(CurrentDeck);
            e.Handled = true;
        }
        else if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.Shift)
        {
            Present(CurrentDeck, CurrentSlide?.Deck == CurrentDeck ? CurrentSlide : null);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeButton();
        SystemTheme.ApplyTitleBar(this, App.IsDark);
    }

    private void UpdateThemeButton()
    {
        // Sun when dark (click for light), moon when light (click for dark).
        ThemeGlyph.Text = App.IsDark ? Ic.Sun : Ic.Moon;
        ThemeLabel.Text = App.IsDark ? "Light mode" : "Dark mode";
        ThemeButton.ToolTip = App.IsDark ? "Switch to light mode" : "Switch to dark mode";
    }

    // ----- Toast -----

    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => { if (Toast.Opacity == 0) Toast.Visibility = Visibility.Collapsed; };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    // ----- Window placement -----

    private void RestorePlacement()
    {
        var s = App.Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            // Only restore if it's still on screen
            if (l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && t >= SystemParameters.VirtualScreenTop - 10 &&
                l + w > SystemParameters.VirtualScreenLeft + 100 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = Math.Max(w, MinWidth); Height = Math.Max(h, MinHeight);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        var s = App.Settings;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.ThemeChanged -= OnThemeChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
