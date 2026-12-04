using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KrakenMp3.App;

/// <summary>
/// Classic Winamp "Jump to File" (J / Ctrl+F) instant multi-word search popup.
/// Type to filter the playlist by title, artist, album, or file path; press
/// Enter to play immediately, Alt+Q / Ctrl+Enter to queue as Play Next, Esc to close.
/// </summary>
public sealed class JumpWindow : Window
{
    private readonly MainWindow _host;
    private readonly PlaylistModel _model;
    private readonly TextBox _search;
    private readonly ListBox _results;
    private readonly TextBlock _status;
    private List<PlaylistRow> _matches = [];

    public JumpWindow(MainWindow host, PlaylistModel model)
    {
        _host = host;
        _model = model;
        Title = "Jump to File";
        Width = 440;
        Height = 320;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        SetResourceReference(BackgroundProperty, "PanelBg");
        SetResourceReference(BorderBrushProperty, "Accent");
        BorderThickness = new Thickness(1);
        Owner = host;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel();

        // Title bar
        var titleGrid = new Grid { Height = 20 };
        titleGrid.SetResourceReference(Panel.BackgroundProperty, "TitleBg");
        var titleText = new TextBlock
        {
            Text = "✦ JUMP TO FILE ✦",
            FontSize = 9, FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "Lcd");
        var closeBtn = new Button
        {
            Content = "×", ToolTip = "Close (Esc)",
            Style = (Style)Application.Current.Resources["TitleButton"],
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 3, 0),
        };
        closeBtn.Click += (_, _) => Close();
        titleGrid.Children.Add(titleText);
        titleGrid.Children.Add(closeBtn);
        titleGrid.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button) DragMove(); };
        DockPanel.SetDock(titleGrid, Dock.Top);
        root.Children.Add(titleGrid);

        // Search input
        var searchHost = new Border { Padding = new Thickness(8, 8, 8, 6) };
        _search = new TextBox
        {
            Height = 26, FontSize = 12,
            Padding = new Thickness(6, 3, 6, 3),
            VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
        };
        _search.SetResourceReference(TextBox.BackgroundProperty, "LcdBg");
        _search.SetResourceReference(TextBox.ForegroundProperty, "Lcd");
        _search.SetResourceReference(TextBox.BorderBrushProperty, "Accent");
        _search.SetResourceReference(TextBox.CaretBrushProperty, "Lcd");
        _search.TextChanged += (_, _) => Filter();
        searchHost.Child = _search;
        DockPanel.SetDock(searchHost, Dock.Top);
        root.Children.Add(searchHost);

        // Footer actions
        var footer = new DockPanel { Margin = new Thickness(8, 4, 8, 8) };
        var playBtn = new Button { Content = "PLAY (Enter)", MinWidth = 76 };
        playBtn.Tag = "active";
        playBtn.Click += (_, _) => PlaySelected();
        var queueBtn = new Button { Content = "PLAY NEXT (Alt+Q)", MinWidth = 96, Margin = new Thickness(4, 1, 1, 1) };
        queueBtn.Click += (_, _) => QueueSelected();
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(playBtn);
        btns.Children.Add(queueBtn);
        DockPanel.SetDock(btns, Dock.Right);
        _status = new TextBlock
        {
            FontSize = 9.5, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextMid");
        footer.Children.Add(btns);
        footer.Children.Add(_status);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        // Results list
        _results = new ListBox
        {
            Margin = new Thickness(8, 0, 8, 2),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        _results.SetResourceReference(ListBox.BackgroundProperty, "PanelBgDark");
        _results.SetResourceReference(ListBox.BorderBrushProperty, "BevelLight");
        _results.SetValue(VirtualizingPanel.IsVirtualizingProperty, true);
        _results.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        _results.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        _results.MouseDoubleClick += (_, _) => PlaySelected();
        _results.ItemTemplate = BuildItemTemplate();
        _results.ItemContainerStyle = BuildRowStyle();
        root.Children.Add(_results);

        Content = root;

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            Filter();
            _search.Focus();
            Keyboard.Focus(_search);
        };
    }

    private static DataTemplate BuildItemTemplate()
    {
        var dp = new FrameworkElementFactory(typeof(DockPanel));

        var dur = new FrameworkElementFactory(typeof(TextBlock));
        dur.SetValue(DockPanel.DockProperty, Dock.Right);
        dur.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PlaylistRow.DurationText)));
        dur.SetValue(TextBlock.FontSizeProperty, 10.0);
        dur.SetResourceReference(TextBlock.FontFamilyProperty, "LcdFont");
        dur.SetResourceReference(TextBlock.ForegroundProperty, "TextMid");
        dur.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
        dp.AppendChild(dur);

        var badge = new FrameworkElementFactory(typeof(TextBlock));
        badge.SetValue(DockPanel.DockProperty, Dock.Right);
        badge.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PlaylistRow.QueueBadgeText)));
        badge.SetValue(TextBlock.FontSizeProperty, 9.0);
        badge.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
        badge.SetResourceReference(TextBlock.FontFamilyProperty, "LcdFont");
        badge.SetResourceReference(TextBlock.ForegroundProperty, "Lcd");
        badge.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
        dp.AppendChild(badge);

        var num = new FrameworkElementFactory(typeof(TextBlock));
        num.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PlaylistRow.Number)) { StringFormat = "{0}." });
        num.SetValue(TextBlock.FontSizeProperty, 10.0);
        num.SetValue(FrameworkElement.MinWidthProperty, 28.0);
        num.SetResourceReference(TextBlock.ForegroundProperty, "TextLo");
        dp.AppendChild(num);

        var title = new FrameworkElementFactory(typeof(TextBlock));
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PlaylistRow.Title)));
        title.SetValue(TextBlock.FontSizeProperty, 11.0);
        title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextHi");
        dp.AppendChild(title);

        return new DataTemplate { VisualTree = dp };
    }

    private static Style BuildRowStyle()
    {
        var st = new Style(typeof(ListBoxItem));
        st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(5, 2, 5, 2)));
        st.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        var tpl = new ControlTemplate(typeof(ListBoxItem));
        var bd = new FrameworkElementFactory(typeof(Border), "Bd");
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        tpl.VisualTree = bd;
        var selTrig = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selTrig.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("PlSelected"), "Bd"));
        tpl.Triggers.Add(selTrig);
        st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
        return st;
    }

    private void Filter()
    {
        var query = _search.Text.Trim();
        var terms = query.Length == 0
            ? []
            : query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var all = _model.Rows;
        if (terms.Length == 0)
        {
            _matches = [.. all];
        }
        else
        {
            _matches = [];
            foreach (var row in all)
            {
                string haystack = row.Title + " " + row.Item.Path;
                if (_model.TryGetInfo(row.Item.Path, out var info))
                    haystack += " " + info.Artist + " " + info.Album;
                bool ok = true;
                foreach (var term in terms)
                {
                    if (!haystack.Contains(term, StringComparison.OrdinalIgnoreCase)) { ok = false; break; }
                }
                if (ok) _matches.Add(row);
            }
        }

        _results.ItemsSource = _matches;
        if (_matches.Count > 0)
        {
            _results.SelectedIndex = 0;
            _results.ScrollIntoView(_matches[0]);
        }
        _status.Text = _matches.Count == all.Count
            ? $"{all.Count} tracks · type to filter"
            : $"{_matches.Count} of {all.Count} matching";
    }

    private void PlaySelected()
    {
        if (_results.SelectedItem is not PlaylistRow row) return;
        int idx = _model.Rows.IndexOf(row);
        if (idx >= 0) _host.PlayIndex(idx);
        Close();
    }

    private void QueueSelected()
    {
        if (_results.SelectedItem is not PlaylistRow row) return;
        int idx = _model.Rows.IndexOf(row);
        if (idx < 0) return;
        bool added = _model.Queue.ToggleEnqueue(idx);
        _status.Text = added ? $"Queued next: {row.Title}" : $"Removed from Play Next: {row.Title}";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

        switch (key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Enter when ctrl:
            case Key.Q when alt:
                QueueSelected();
                e.Handled = true;
                break;
            case Key.Enter:
                PlaySelected();
                e.Handled = true;
                break;
            case Key.Down:
                if (_matches.Count > 0)
                {
                    _results.SelectedIndex = Math.Min(_matches.Count - 1, _results.SelectedIndex + 1);
                    _results.ScrollIntoView(_results.SelectedItem);
                }
                e.Handled = true;
                break;
            case Key.Up:
                if (_matches.Count > 0)
                {
                    _results.SelectedIndex = Math.Max(0, _results.SelectedIndex - 1);
                    _results.ScrollIntoView(_results.SelectedItem);
                }
                e.Handled = true;
                break;
        }
    }
}
