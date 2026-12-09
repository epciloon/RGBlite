using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace RGBlight.UI;

/// <summary>Small building blocks shared by all windows, so they look the same.</summary>
internal static class Ui
{
    public static readonly Brush TileBg = Fixed(38, 255, 255, 255), TileHover = Fixed(58, 255, 255, 255), BarBg = Fixed(16, 255, 255, 255);
    public static readonly Brush Accent = Fixed(255, 76, 170, 245);
    private static Brush Fixed(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

    private static readonly Lazy<System.Windows.Media.ImageSource> WindowIcon = new(() => Logo.Image(64, withText: false));
    private static readonly Lazy<System.Windows.Media.ImageSource> TitleIcon = new(() => Logo.Image(32, withText: false));

    public static FrameworkElement Icon(string name, double size = 20) => new SymbolIcon(
        Enum.TryParse<SymbolRegular>(name, out var s) ? s : SymbolRegular.Circle24) { FontSize = size, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Text(string t, double size = 13, double opacity = 1) => new()
    {
        Text = t, FontSize = size, Opacity = opacity, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>Section heading bar: icon + title, optional control on the right.</summary>
    public static Border Section(string icon, TextBlock title, FrameworkElement right = null)
    {
        title.FontSize = 14; title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(8, 0, 0, 0);
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Icon(icon, 18)); left.Children.Add(title);
        var dock = new DockPanel { LastChildFill = false, MinHeight = 30 };
        dock.Children.Add(left);
        if (right != null) { DockPanel.SetDock(right, Dock.Right); right.VerticalAlignment = VerticalAlignment.Center; dock.Children.Add(right); }
        return new Border { Background = BarBg, CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2, 6, 2), Margin = new Thickness(0, 14, 0, 8), Child = dock };
    }

    public static Grid Row(string label, FrameworkElement control)
    {
        var g = new Grid { Margin = new Thickness(8, 4, 4, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(Text(label));
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return g;
    }

    public static Border Tile(UIElement content, Action click, bool selected = false)
    {
        var b = new Border
        {
            Background = TileBg, CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Margin = new Thickness(0, 0, 6, 6),
            BorderThickness = new Thickness(2), BorderBrush = selected ? Accent : Brushes.Transparent, Cursor = Cursors.Hand, Child = content,
        };
        b.MouseEnter += (_, _) => b.Background = TileHover;
        b.MouseLeave += (_, _) => b.Background = TileBg;
        b.MouseLeftButtonUp += (_, _) => click();
        return b;
    }

    public static Wpf.Ui.Controls.Button Button(string text, string icon, Action click)
    {
        var b = new Wpf.Ui.Controls.Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 6, 0) };
        if (icon != null && Enum.TryParse<SymbolRegular>(icon, out var s)) b.Icon = new SymbolIcon(s);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Slider whose handler only runs for real changes (templates can re-coerce Value while loading).</summary>
    public static Slider Slider(double min, double max, double step, double value, Action<double> changed)
    {
        var s = new Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        bool wired = false;
        s.Loaded += (_, _) =>
        {
            if (wired) return;
            wired = true;
            s.Value = value;
            s.ValueChanged += (_, e) => changed(e.NewValue);
        };
        return s;
    }

    /// <summary>Standard dark window: title bar + scrolling body.</summary>
    public static void Frame(FluentWindow w, string title, UIElement body)
    {
        w.Title = title;
        w.ExtendsContentIntoTitleBar = true;
        w.WindowBackdropType = WindowBackdropType.Mica;
        w.WindowCornerPreference = WindowCornerPreference.Round;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        w.Icon = WindowIcon.Value; // taskbar and Alt+Tab
        grid.Children.Add(new TitleBar { Title = title, ShowMaximize = false, Icon = new ImageIcon { Source = TitleIcon.Value, Width = 16, Height = 16 } });
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Padding = new Thickness(16, 0, 10, 14) };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        w.Content = grid;
        w.SizeChanged += (_, _) =>
        {
            // Content can grow after opening (devices appear, settings unfold): stay on screen.
            var a = SystemParameters.WorkArea;
            if (w.IsLoaded && w.Top + w.ActualHeight > a.Bottom) w.Top = Math.Max(a.Top, a.Bottom - w.ActualHeight - 8);
        };
        w.Loaded += (_, _) => Wpf.Ui.Appearance.ApplicationThemeManager.Apply(Wpf.Ui.Appearance.ApplicationTheme.Dark, WindowBackdropType.Mica);
    }

    public static string Ask(Window owner, string title, string initial)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, MinWidth = 280 };
        var ok = new Wpf.Ui.Controls.Button { Content = L.T("Tamam"), Appearance = ControlAppearance.Primary, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Wpf.Ui.Controls.Button { Content = L.T("Vazgeç"), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel();
        panel.Children.Add(box); panel.Children.Add(buttons);
        var dlg = new FluentWindow { Owner = owner, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
        Frame(dlg, title, panel);
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
}
