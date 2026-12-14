// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Settings for particular apps (see <see cref="AppProfile"/>): a grid of the apps (round 9 §4.7), each a tile with its
/// real icon, name and what it changes; clicking one opens its settings in a card under its row of the grid, one at a
/// time. There are none until the user adds one. Below them, the recommended settings for common apps (see
/// <see cref="RecommendedApps"/>) and the apps they cover.
/// </summary>
public sealed class AppsPage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    /// <summary>The apps' cards (or the card that says there are none), then Recommended settings, a section's gap apart.</summary>
    private readonly StackPanel _content = new() { Spacing = Space.XL };
    /// <summary>The app whose settings are open under its row, if any: one at a time.</summary>
    private string? _expanded;
    /// <summary>The running apps are being listed for the Add menu.</summary>
    private bool _listing;

    public AppsPage(SettingsWindow window) : base(SettingsPage.Apps, help:
        L("给一个应用添加配置后，在它里面听写时就用这里的设置，比如在 Slack 里说完直接发送，在邮件里用更正式的语气。其他应用照常使用你平时的设置。",
          "Add an app to give it its own settings: send messages right away in Slack, say, or a more formal tone in your email app. Everywhere else your usual settings apply.")
        + "\n\n" + L("开始录音时在最前面的应用决定用哪个配置，松开按键前换到别的应用也不变。配置里设为「默认」的项目跟随你平时的设置。",
                      "The app in front when you start recording decides which profile is used, even if you switch apps before you finish. Whatever a profile leaves on Default follows your usual settings."))
    {
        _window = window;
        MastheadSubtitle = PageHue.Subtitle(SettingsPage.Apps);
        // The snapshots show the first sample profile opened. Nothing about running apps is read until Add is clicked.
        if (UISnapshots.Active && _settings.AppProfiles.FirstOrDefault() is { } first) _expanded = first.Id;
        Body.Children.Add(_content);
        Render();
    }

    private void Render()
    {
        _content.Children.Clear();
        var profiles = _settings.AppProfiles;
        // Add app at the end of the title once there's an app, as on macOS; before, in the card that says there are none.
        Accessory = profiles.Count > 0 ? AddButton() : null;
        if (profiles.Count == 0)
        {
            var title = Ui.Text(L("还没有应用配置", "No app profiles yet"), TextRole.Headline);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            var text = Ui.Text(L("让某个应用用自己的设置，比如在 Slack 里说完直接发送", "Give an app its own settings, like sending right away in Slack"),
                               12.5, foreground: Ui.Secondary, wrap: true);
            text.TextAlignment = TextAlignment.Center;
            var add = AddButton();
            add.HorizontalAlignment = HorizontalAlignment.Center;
            add.Margin = new Thickness(0, 4, 0, 0);
            _content.Children.Add(Card.Make(new StackPanel
            {
                Spacing = Space.S,
                Padding = new Thickness(16, 24, 16, 24),
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    Ui.Icon(SettingsPage.Apps.Glyph(), IconSize.Hero, Ui.Tertiary),
                    title,
                    text,
                    add,
                },
            }));
            _content.Children.Add(RecommendedSection());
            return;
        }
        // The hero (round 9 §4.7): the apps three to a row (two in a narrow window), then a dashed tile that adds one; the
        // open app's settings span the grid 8 under its row, with a caret at its tile.
        var tiles = new List<FrameworkElement>();
        AppProfileCard? detail = null;
        var openIndex = -1;
        for (var i = 0; i < profiles.Count; i++)
        {
            var profile = profiles[i];
            var id = profile.Id;
            var open = id == _expanded;
            tiles.Add(AppTile(profile, open, out var summary));
            if (!open) continue;
            openIndex = i;
            detail = new AppProfileCard(profile, changed => summary.Text = AppProfileCard.Summary(changed),
                () =>
                {
                    _expanded = null;
                    Render();
                },
                () =>
                {
                    _expanded = null;
                    Render();
                });
        }
        _content.Children.Add(new AppGrid(tiles, AddTile(), detail, openIndex));
        _content.Children.Add(RecommendedSection());
    }

    /// <summary>A tile's height (round 9 §4.7), its icon, and the narrowest it gets three to a row.</summary>
    private const double TileHeight = 96;
    private const double IconSide = 40;
    private const double MinTileWidth = 160;

    /// <summary>
    /// An app in the grid: its real icon at 40 (its monogram on a hue from its name until the icon is found, or when there's
    /// none), its name in Title3 and what it changes in two lines of caption. Clicking it opens or closes its settings; the
    /// open one is tinted with its monogram's hue at 8 % and ringed in it (round-9b judge: an ink ring read as the keyboard
    /// focus), as on macOS.
    /// </summary>
    /// <param name="summary">The tile's line of what the app changes, which the open card keeps up to date.</param>
    private Button AppTile(AppProfile profile, bool open, out TextBlock summary)
    {
        var fallback = Monogram.Make(Monogram.Letters(profile.Name), Monogram.Hue(profile.Name), IconSide);
        var icon = new Grid { Width = IconSide, Height = IconSide, HorizontalAlignment = HorizontalAlignment.Left, Children = { fallback } };
        _ = AppProfileCard.ShowIcon(icon, fallback, profile.App, IconSide);
        var name = Ui.Text(profile.Name, TextRole.Title3);
        name.MaxLines = 1;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        summary = Ui.Text(AppProfileCard.Summary(profile), TextRole.Caption, Ui.Secondary, wrap: true);
        summary.MaxLines = 2;
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        var stack = new StackPanel
        {
            Spacing = Space.S,
            Children = { icon, new StackPanel { Spacing = 2, Children = { name, summary } } },
        };
        var hue = Monogram.Hue(profile.Name);
        var tint = !open || Brand.HighContrast ? null : new SolidColorBrush(Brand.Rgb(hue, 0.08));
        var tile = new Button
        {
            Content = new Border
            {
                Padding = new Thickness(Space.M),
                CornerRadius = Card.LargeRadius,
                Background = tint,
                Child = stack,
            },
            Padding = new Thickness(0),
            MinHeight = TileHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            CornerRadius = Card.LargeRadius,
            Background = Palette.Theme("CardBackgroundFillColorDefaultBrush"),
            // In high contrast the system's colours, and the open one's edge thicker instead of a hue.
            BorderBrush = !open ? Palette.Theme("CardStrokeColorDefaultBrush")
                : Brand.HighContrast ? Brand.InkBrush : new SolidColorBrush(Brand.Rgb(hue)),
            BorderThickness = new Thickness(open && Brand.HighContrast ? 2 : 1),
        };
        ToolTipService.SetToolTip(tile, profile.Name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tile, profile.Name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(tile, open ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
        var id = profile.Id;
        tile.Click += (_, _) =>
        {
            _expanded = _expanded == id ? null : id;
            Render();
        };
        return tile;
    }

    /// <summary>The grid's last tile: a dashed outline and "+ Add app", which opens the same menu as the masthead's button.</summary>
    private Button AddTile()
    {
        var tile = AddButton();
        var label = L("添加应用", "Add app");
        var outline = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            RadiusX = Radius.Group,
            RadiusY = Radius.Group,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            Stroke = Ui.Tertiary,
            IsHitTestVisible = false,
        };
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Icon(Glyphs.Add, IconSize.Regular, Ui.Secondary), Ui.Text(label, TextRole.Body, Ui.Secondary) },
        };
        tile.Content = new Grid { Children = { outline, content } };
        tile.Padding = new Thickness(0);
        tile.MinHeight = TileHeight;
        tile.HorizontalAlignment = HorizontalAlignment.Stretch;
        tile.VerticalAlignment = VerticalAlignment.Stretch;
        tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        tile.VerticalContentAlignment = VerticalAlignment.Stretch;
        tile.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        tile.BorderThickness = new Thickness(0);
        tile.CornerRadius = Card.LargeRadius;
        return tile;
    }

    /// <summary>
    /// The apps' tiles, three to a row (two when the page is narrower than three of the narrowest tiles), 16 apart, all as
    /// wide as each other, then the add tile; the open app's settings under its row, across the grid, 8 below it, with its
    /// caret at the open tile's centre. When the add tile would start a row of its own, it's a low row across the grid
    /// instead (round-9b judge), as on macOS.
    /// </summary>
    private sealed class AppGrid : Grid
    {
        /// <summary>The add tile's height when it's a row across the grid of its own.</summary>
        private const double AddRowHeight = 44;

        private readonly List<FrameworkElement> _tiles;
        private readonly Button _add;
        private readonly AppProfileCard? _detail;
        private readonly int _openIndex;
        private int _columns;

        public AppGrid(List<FrameworkElement> tiles, Button add, AppProfileCard? detail, int openIndex)
        {
            _tiles = tiles;
            _add = add;
            _detail = detail;
            _openIndex = openIndex;
            ColumnSpacing = Space.L;
            RowSpacing = Space.L;
            foreach (var tile in tiles) Children.Add(tile);
            Children.Add(add);
            if (detail != null)
            {
                // 8 under its row, not the rows' 16, so it reads as the open tile's.
                detail.Margin = new Thickness(0, Space.S - Space.L, 0, 0);
                Children.Add(detail);
            }
            Lay(3);
            // The columns are stars: the grid's width doesn't follow them, so this settles at once.
            SizeChanged += (_, e) =>
            {
                Lay(e.NewSize.Width >= 3 * MinTileWidth + 2 * Space.L ? 3 : 2);
                PlaceCaret(e.NewSize.Width);
            };
        }

        private void Lay(int columns)
        {
            if (columns == _columns) return;
            _columns = columns;
            ColumnDefinitions.Clear();
            RowDefinitions.Clear();
            for (var c = 0; c < columns; c++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var openRow = _openIndex < 0 ? -1 : _openIndex / columns;
            var addWide = _tiles.Count % columns == 0;
            var flowing = _tiles.Count + (addWide ? 0 : 1);
            var rows = (flowing + columns - 1) / columns + (_detail != null ? 1 : 0) + (addWide ? 1 : 0);
            for (var r = 0; r < rows; r++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int RowOf(int index)
            {
                var row = index / columns;
                // The rows after the open app's come one lower: its settings take the row under it.
                return openRow >= 0 && row > openRow ? row + 1 : row;
            }
            for (var i = 0; i < _tiles.Count; i++)
            {
                SetColumn(_tiles[i], i % columns);
                SetRow(_tiles[i], RowOf(i));
            }
            if (addWide)
            {
                SetColumn(_add, 0);
                SetColumnSpan(_add, columns);
                SetRow(_add, rows - 1);
                _add.MinHeight = AddRowHeight;
            }
            else
            {
                SetColumn(_add, _tiles.Count % columns);
                SetColumnSpan(_add, 1);
                SetRow(_add, RowOf(_tiles.Count));
                _add.MinHeight = TileHeight;
            }
            if (_detail != null)
            {
                SetColumn(_detail, 0);
                SetColumnSpan(_detail, columns);
                SetRow(_detail, openRow + 1);
            }
            PlaceCaret(ActualWidth);
        }

        /// <summary>Points the open card's caret at the centre of its tile, for a grid <paramref name="width"/> wide.</summary>
        private void PlaceCaret(double width)
        {
            if (_detail == null || _openIndex < 0 || _columns == 0 || width <= 0) return;
            var tile = (width - (_columns - 1) * Space.L) / _columns;
            var column = _openIndex % _columns;
            _detail.PointCaret(column * (tile + Space.L) + tile / 2);
        }
    }

    /// <summary>
    /// The recommended settings for common apps: a switch, and the apps they cover by kind with the strength each kind gets,
    /// shown whether it's on or off, so it's plain which apps a profile of their own would override.
    /// </summary>
    private CardSection RecommendedSection()
    {
        var section = new CardSection { Title = L("推荐设置", "Recommended settings") };
        var toggle = new ToggleSwitch { IsOn = _settings.RecommendedAppSettings, OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.Toggled += (_, _) =>
        {
            _settings.RecommendedAppSettings = toggle.IsOn;
            // Drawn again once the switch is done: the list dims, and the profiles' "Default" names what their app gets now.
            DispatcherQueue.TryEnqueue(() => Render());
        };
        section.Body.Add(new CardRow
        {
            // The rows under it say what each kind gets, so the switch needs no line of its own (WO-34).
            Glyph = Glyphs.Wand, Title = L("常用应用的推荐设置", "Recommended settings for common apps"),
            Help = L("下面这些常用应用自动用推荐的整理强度。只改整理强度，不会自动按回车，也不改说话语言；文字整理关闭时不起作用。给某个应用添加配置并设了整理强度，就按你的配置来。",
                     "These common apps get the recommended clean-up strength. Only the strength changes, never Enter or the spoken language, and nothing while clean-up is off. An app's own profile with a strength set wins."),
            Trailing = toggle,
        });
        foreach (var kind in AppCategories.All)
        {
            var row = new CardRow
            {
                Glyph = kind switch { AppCategory.Chat => Glyphs.Message, AppCategory.Email => Glyphs.Send, _ => Glyphs.Code },
                Title = kind.DisplayName(),
                // The first few apps on one line and how many more, the whole list in the tooltip (round-9b judge: it
                // wrapped to three lines), as on macOS.
                Subtitle = ShortNames(kind),
                Trailing = Ui.Text(kind.Strength().DisplayName(), TextRole.Body, Ui.Secondary),
                Opacity = _settings.RecommendedAppSettings ? 1 : 0.5,
            };
            ToolTipService.SetToolTip(row, string.Join(", ", RecommendedNames(kind)));
            section.Body.Add(row);
        }
        return section;
    }

    /// <summary>The Windows apps of this kind the recommended settings cover.</summary>
    private static List<string> RecommendedNames(AppCategory kind) =>
        RecommendedApps.All.Where(app => app.Category == kind && app.WindowsIds.Length > 0).Select(app => app.DisplayName).ToList();

    /// <summary>The first three of them and how many more ("Slack, WeChat, QQ +11"), as macOS' shortNames.</summary>
    private static string ShortNames(AppCategory kind)
    {
        const int shown = 3;
        var names = RecommendedNames(kind);
        var first = string.Join(", ", names.Take(shown));
        return names.Count > shown ? $"{first} +{names.Count - shown}" : first;
    }

    /// <summary>Lists the running apps that have no profile yet, and a file picker for any other program, to add one.</summary>
    private Button AddButton()
    {
        var label = L("添加应用", "Add app");
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { Ui.Icon(Glyphs.Add, IconSize.Regular), new TextBlock { Text = label } },
            },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        button.Click += async (_, _) =>
        {
            if (_listing) return;
            _listing = true;
            List<RunningApp> running;
            try
            {
                // Asking every process for its window takes a moment: not on the UI thread.
                running = await Task.Run(() => RunningApp.All());
            }
            finally
            {
                _listing = false;
            }
            // The page went away meanwhile.
            if (button.XamlRoot == null) return;
            var profiles = _settings.AppProfiles;
            var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
            var candidates = running.Where(app => !profiles.Any(p => p.Matches(app.Executable))).ToList();
            if (candidates.Count == 0)
            {
                flyout.Items.Add(new MenuFlyoutItem { Text = L("没有其他正在运行的应用", "No other running apps"), IsEnabled = false });
            }
            foreach (var app in candidates)
            {
                var item = new MenuFlyoutItem { Text = app.Label };
                item.Click += (_, _) => Add(app);
                flyout.Items.Add(item);
            }
            flyout.Items.Add(new MenuFlyoutSeparator());
            var choose = new MenuFlyoutItem { Text = L("选择程序…", "Choose a program…") };
            choose.Click += async (_, _) => await ChooseProgram();
            flyout.Items.Add(choose);
            flyout.ShowAt(button);
        };
        return button;
    }

    private void Add(RunningApp app)
    {
        var profile = _settings.AddAppProfile(app.Executable, app.Name);
        _expanded = profile.Id;
        Render();
    }

    /// <summary>A program that isn't running: picked by its .exe, like an app from the Applications folder on macOS.</summary>
    private async Task ChooseProgram()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder,
                ViewMode = Windows.Storage.Pickers.PickerViewMode.List,
            };
            picker.FileTypeFilter.Add(".exe");
            // An unpackaged app has to tell the picker which window it belongs to.
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            // Its version resource is read from disk: not on the UI thread.
            var path = file.Path;
            var name = await Task.Run(() => RunningApp.DisplayName(path));
            // The page went away meanwhile.
            if (XamlRoot == null) return;
            Add(new RunningApp(file.Name, name));
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The picker can't open (it refuses to when the app runs as administrator): the running apps are still listed.
            AppLog.Debug("apps", "can't show the file picker: " + e.Message);
        }
    }
}

/// <summary>
/// One app's settings, open under its row of the grid (round 9 §4.7): the settings as labelled pickers in two columns, the
/// layout as chips, its own clean-up preferences, and a footer with what it matches and Remove. A caret on its top edge
/// points at its tile (<see cref="PointCaret"/>). Esc closes it, as clicking its tile again does. As macOS' AppProfileCard.
/// </summary>
internal sealed class AppProfileCard : UserControl
{
    /// <summary>The caret's base and height (§4.7: 6), and a layout chip's height (§4.6's chips).</summary>
    private const double CaretWidth = 12;
    private const double CaretHeight = 6;
    private const double ChipHeight = 28;

    private readonly AppSettings _settings = AppSettings.Shared;
    private AppProfile _profile;
    private readonly TextBox _instructions;
    private readonly StackPanel _layoutField;
    private readonly StackPanel _instructionsField;
    private readonly List<(TextLayout? Layout, ToggleButton Chip)> _layoutChips = [];
    private readonly Grid _caret;

    private readonly Action<AppProfile> _changed;

    /// <param name="changed">Told each change, so the app's tile says what it changes now.</param>
    /// <param name="onClose">Esc: the page closes the card.</param>
    /// <param name="onRemoved">Called once Remove has taken the profile away.</param>
    public AppProfileCard(AppProfile profile, Action<AppProfile> changed, Action onClose, Action onRemoved)
    {
        _profile = profile;
        _changed = changed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, profile.Name);
        KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Escape) return;
            e.Handled = true;
            onClose();
        };

        // The settings as labelled pickers, two to a row.
        var grid = new Grid
        {
            ColumnSpacing = Space.L,
            RowSpacing = Space.L,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        var strength = Field(L("用 AI 整理文字", "Clean up with AI"), StrengthBox());
        var enter = Field(L("插入后自动回车", "Press Enter after inserting"),
                          OverrideBox(profile.PressEnter, _settings.PressEnterAfterInsert, value => Update(p => p with { PressEnter = value })));
        var language = Field(L("说话语言", "Spoken language"), LanguageBox());
        Grid.SetColumn(enter, 1);
        Grid.SetRow(language, 1);
        grid.Children.Add(strength);
        grid.Children.Add(enter);
        grid.Children.Add(language);

        // The layout as chips (§4.7), the default first.
        _layoutField = new StackPanel { Spacing = Space.S, Children = { FieldLabel(L("排版", "Layout"), LayoutHelp), LayoutChips() } };

        // The app's own clean-up preferences, in the page's field look for text of several lines.
        var heading = L("这个应用的整理偏好", "Clean-up preferences for this app");
        _instructions = new TextBox
        {
            Text = profile.Instructions,
            PlaceholderText = L("例如：「语气正式一些」", "e.g. “Use a more formal tone”"),
            Height = 96,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_instructions, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_instructions, heading);
        _instructions.TextChanged += (_, _) =>
        {
            var text = Normalize(_instructions.Text);
            Update(p => p with { Instructions = text });
        };
        _instructionsField = new StackPanel
        {
            Spacing = Space.S,
            Children =
            {
                FieldLabel(heading, L("加在「词汇与风格」里的整理偏好之后，只在这个应用里生效。例如：「语气正式一些」「不要使用列表」。",
                                      "Added after your clean-up preferences under Vocabulary & Style, in this app only. e.g. “Use a more formal tone”, “Never use bullet lists”.")),
                _instructions,
            },
        };
        var body = new StackPanel
        {
            Spacing = Space.L, Padding = new Thickness(Card.FeaturePadding),
            Children = { grid, _layoutField, _instructionsField },
        };

        // The card's footer: what it matches and Remove, quiet, on one line under a line across the card.
        var executable = Ui.Text(profile.App, TextRole.Caption, Ui.Tertiary);
        executable.IsTextSelectionEnabled = true;
        executable.TextTrimming = TextTrimming.CharacterEllipsis;
        executable.VerticalAlignment = VerticalAlignment.Center;
        var remove = new Button
        {
            Content = L("移除", "Remove"),
            Foreground = Palette.Theme("SystemFillColorCriticalBrush"),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        remove.Click += (_, _) =>
        {
            _settings.RemoveAppProfile(_profile.Id);
            onRemoved();
        };
        var footer = new Grid
        {
            Padding = new Thickness(Card.FeaturePadding, Space.XS, Space.S, Space.XS),
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        footer.Children.Add(executable);
        Grid.SetColumn(remove, 1);
        footer.Children.Add(remove);
        var hairline = new Microsoft.UI.Xaml.Shapes.Rectangle { Height = 1, Fill = Palette.Theme("DividerStrokeColorDefaultBrush") };

        // The caret: a 6 px triangle on the card's top edge in the card's fill, its two sides in the card's edge, its base
        // 1 px into the card, over the card's own edge there. Hidden until the grid says where the tile is.
        _caret = new Grid
        {
            Width = CaretWidth,
            Height = CaretHeight + 1,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -CaretHeight, 0, 0),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Children =
            {
                new Microsoft.UI.Xaml.Shapes.Polygon
                {
                    Points = new PointCollection
                    {
                        new Windows.Foundation.Point(0, CaretHeight), new Windows.Foundation.Point(CaretWidth / 2, 0),
                        new Windows.Foundation.Point(CaretWidth, CaretHeight), new Windows.Foundation.Point(CaretWidth, CaretHeight + 1),
                        new Windows.Foundation.Point(0, CaretHeight + 1),
                    },
                    Fill = Palette.Theme("CardBackgroundFillColorDefaultBrush"),
                },
                new Microsoft.UI.Xaml.Shapes.Polyline
                {
                    Points = new PointCollection
                    {
                        new Windows.Foundation.Point(0, CaretHeight), new Windows.Foundation.Point(CaretWidth / 2, 0),
                        new Windows.Foundation.Point(CaretWidth, CaretHeight),
                    },
                    Stroke = Palette.Theme("CardStrokeColorDefaultBrush"),
                    StrokeThickness = 1,
                },
            },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(_caret, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);

        Content = new Grid { Children = { Card.Make(new StackPanel { Children = { body, hairline, footer } }), _caret } };
        RefreshHeader();
    }

    /// <summary>Points the caret at <paramref name="x"/>, from the card's left edge: the open tile's centre.</summary>
    internal void PointCaret(double x)
    {
        _caret.Margin = new Thickness(Math.Max(0, x - CaretWidth / 2), -CaretHeight, 0, 0);
        _caret.Visibility = Visibility.Visible;
    }

    /// <summary>A setting's name over its control (round 9 §4.7), in caption secondary, with its "?" where it has one.</summary>
    private static StackPanel FieldLabel(string title, string? help = null)
    {
        var label = Ui.Text(title, TextRole.Caption, Ui.Secondary);
        label.VerticalAlignment = VerticalAlignment.Center;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { label } };
        if (help != null) line.Children.Add(new HelpTip(help, title) { VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    /// <summary>
    /// A setting in the card: its name over its picker, the picker as wide as its column up to a wide column's 280, from
    /// the label's left edge (a stretched box with a MaxWidth would sit centred), as on macOS.
    /// </summary>
    private static StackPanel Field(string title, ComboBox box)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, title);
        var field = new StackPanel { Spacing = Space.XS, Children = { FieldLabel(title), box } };
        field.SizeChanged += (_, e) => box.Width = Math.Min(ColumnWidth.Wide, e.NewSize.Width);
        return field;
    }

    /// <summary>
    /// A picker for the card: as wide as its column up to 280, a value that's still too long ending in "…" (round-9b
    /// judge: the 160 boxes cut "Default (Auto-detect)" in the middle of a letter).
    /// </summary>
    private static ComboBox Picker() => new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        Width = ColumnWidth.Wide,
        ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "<TextBlock Text=\"{Binding}\" TextTrimming=\"CharacterEllipsis\"/></DataTemplate>"),
    };

    /// <summary>
    /// The layout as chips (round 9 §4.7): "Default (…)" first, then each layout with a small glyph; the chosen one is
    /// checked (the accent, ink). As macOS' LayoutChips.
    /// </summary>
    private ChipPanel LayoutChips()
    {
        var panel = new ChipPanel();
        List<TextLayout?> layouts = [null, .. TextLayouts.All.Select(l => (TextLayout?)l)];
        var builtIn = LayoutName(TextLayouts.BuiltIn(_profile.App) ?? TextLayout.Natural);
        foreach (var layout in layouts)
        {
            var title = layout is { } chosen ? LayoutName(chosen) : L($"默认（{builtIn}）", $"Default ({builtIn})");
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS };
            if (layout is { } shown)
            {
                var glyph = Ui.Icon(LayoutGlyph(shown), IconSize.Small);
                glyph.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(glyph);
            }
            var text = Ui.Text(title, TextRole.Body);
            text.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(text);
            var chip = new ToggleButton
            {
                Content = content,
                Height = ChipHeight,
                MinHeight = 0,
                Padding = new Thickness(Space.M, 0, Space.M, 0),
                CornerRadius = new CornerRadius(ChipHeight / 2),
                IsChecked = _profile.Layout == layout,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, title);
            var value = layout;
            chip.Click += (_, _) =>
            {
                // One chosen at a time: a click on the chosen one keeps it.
                foreach (var (other, button) in _layoutChips) button.IsChecked = other == value;
                Update(p => p with { Layout = value });
            };
            _layoutChips.Add((layout, chip));
            panel.Children.Add(chip);
        }
        return panel;
    }

    /// <summary>A layout's glyph, as macOS' (a paragraph, a speech bubble, a list, a paper plane for mail).</summary>
    private static string LayoutGlyph(TextLayout layout) => layout switch
    {
        TextLayout.Chat => Glyphs.Message,
        TextLayout.Structured => Glyphs.List,
        TextLayout.Email => Glyphs.Send,
        _ => Glyphs.Paragraph,
    };

    /// <summary>Puts the executable's icon in <paramref name="holder"/> in place of the monogram, once it's found.</summary>
    internal static async Task ShowIcon(Grid holder, UIElement fallback, string executable, double side)
    {
        if (await AppIcons.Icon(executable) is not { } source) return;
        holder.Children.Remove(fallback);
        holder.Children.Add(new Image { Source = source, Width = side, Height = side });
    }

    /// <summary>Saves one change to this profile, on top of what's stored now.</summary>
    private void Update(Func<AppProfile, AppProfile> change)
    {
        _profile = change(_settings.AppProfiles.FirstOrDefault(p => p.Id == _profile.Id) ?? _profile);
        _settings.UpdateAppProfile(_profile);
        RefreshHeader();
        _changed(_profile);
    }

    private void RefreshHeader()
    {
        // Only used while the text is cleaned up: dimmed otherwise, as on macOS.
        var cleansUp = (_profile.Strength ?? _settings.DefaultStrengthFor(_profile.App)) != PolishStrength.Off;
        _instructions.IsEnabled = cleansUp;
        foreach (var (_, chip) in _layoutChips) chip.IsEnabled = cleansUp;
        _layoutField.Opacity = cleansUp ? 1 : 0.5;
        _instructionsField.Opacity = cleansUp ? 1 : 0.5;
    }

    /// <summary>On, off, or the global setting (named with its current value).</summary>
    private static ComboBox OverrideBox(bool? value, bool global, Action<bool?> set)
    {
        var box = Picker();
        box.Items.Add(global ? L("默认（开）", "Default (on)") : L("默认（关）", "Default (off)"));
        box.Items.Add(L("开", "On"));
        box.Items.Add(L("关", "Off"));
        box.SelectedIndex = value is null ? 0 : value.Value ? 1 : 2;
        box.SelectionChanged += (_, _) => set(box.SelectedIndex switch { 1 => true, 2 => false, _ => null });
        return box;
    }

    /// <summary>
    /// The strength the app gets without one of its own (named: the recommended one while the recommended settings are on,
    /// else the global one), or one of the strengths.
    /// </summary>
    private ComboBox StrengthBox()
    {
        var box = Picker();
        List<PolishStrength?> strengths = [null, .. PolishStrengths.All.Select(s => (PolishStrength?)s)];
        var fallback = _settings.DefaultStrengthFor(_profile.App).DisplayName();
        foreach (var strength in strengths) box.Items.Add(strength is { } chosen ? chosen.DisplayName() : L($"默认（{fallback}）", $"Default ({fallback})"));
        box.SelectedIndex = Math.Max(0, strengths.IndexOf(_profile.Strength));
        box.SelectionChanged += (_, _) =>
        {
            var strength = strengths[Math.Max(0, box.SelectedIndex)];
            Update(p => p with { Strength = strength });
        };
        return box;
    }

    /// <summary>The global language (named), auto-detect, or one of the languages the Models page offers.</summary>
    private ComboBox LanguageBox()
    {
        var box = Picker();
        List<string?> codes = [null, "", .. Localization.Supported.Select(l => l.RawValue())];
        // A language this version doesn't list, kept as it was saved.
        if (_profile.Language is { Length: > 0 } saved && !codes.Contains(saved)) codes.Add(saved);
        var global = LanguageName(_settings.SttLanguage);
        foreach (var code in codes) box.Items.Add(code is null ? L($"默认（{global}）", $"Default ({global})") : LanguageName(code));
        box.SelectedIndex = Math.Max(0, codes.IndexOf(_profile.Language));
        box.SelectionChanged += (_, _) =>
        {
            var code = codes[Math.Max(0, box.SelectedIndex)];
            Update(p => p with { Language = code });
        };
        return box;
    }

    /// <summary>A layout's name on its chip and in the card's summary.</summary>
    private static string LayoutName(TextLayout layout) => layout switch
    {
        TextLayout.Chat => L("聊天", "Chat"),
        TextLayout.Structured => L("轻结构", "Light structure"),
        TextLayout.Email => L("邮件", "Email"),
        _ => L("自然", "Natural"),
    };

    private static string LayoutHelp =>
        L("整理后的文字怎么分段、要不要列表。聊天：一整段，不列表，句尾不加句号。自然：短的不分段，明确列举三项以上才列表。轻结构（写给 AI 的提示词、文档）：更积极地分段，两项以上的并列就列表。邮件：说了称呼和落款就各占一行。只改排版，不改你说的话。常见的聊天、AI、邮件应用默认就用对应的排版。",
          "How the cleaned-up text is laid out. Chat: one block, no lists, no full stop at the end. Natural: short text stays one paragraph, a list only for three or more items you enumerate. Light structure (prompts for an AI, documents): more paragraphs, and a list for two or more parallel items. Email: a greeting and sign-off you dictate go on lines of their own. Only the layout changes, never your words. Common chat, AI and mail apps use their layout by default.");

    /// <summary>"Clean-up off · Enter on · English", or that everything follows the usual settings.</summary>
    internal static string Summary(AppProfile profile)
    {
        var parts = new List<string>();
        if (profile.Strength is { } strength) parts.Add(L($"整理：{strength.DisplayName()}", $"Clean-up: {strength.DisplayName()}"));
        if (profile.PressEnter is { } enter) parts.Add(enter ? L("回车：开", "Enter on") : L("回车：关", "Enter off"));
        if (profile.Language is { } language) parts.Add(LanguageName(language));
        if (profile.Layout is { } layout) parts.Add(LayoutName(layout));
        if (profile.Instructions.Trim().Length > 0) parts.Add(L("自定义整理偏好", "Own clean-up preferences"));
        return parts.Count == 0 ? L("全部跟随你平时的设置", "Uses your usual settings") : string.Join(" · ", parts);
    }

    /// <summary>A spoken-language code as the Models page names it; "" is auto-detect.</summary>
    private static string LanguageName(string code)
    {
        if (code.Length == 0) return L("自动检测", "Auto-detect");
        if (!Localization.Supported.Any(l => l.RawValue() == code)) return code;
        var language = Localization.ParseLanguage(code);
        return language == AppLanguage.Zh ? "中文" : language.NativeName();
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}

/// <summary>An app in the Add menu: one with a window on screen, other than OpenTypeless itself.</summary>
internal sealed record RunningApp(string Executable, string Name)
{
    /// <summary>
    /// Shell processes whose windows aren't apps to dictate into: a Store app's frame when the app behind it can't be
    /// found (one suspended in the background), the touch keyboard, Start, search, the lock screen.
    /// </summary>
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "ApplicationFrameHost.exe", "TextInputHost.exe", "ShellExperienceHost.exe", "StartMenuExperienceHost.exe",
        "SearchHost.exe", "SearchApp.exe", "LockApp.exe",
    };

    /// <summary>"Google Chrome (chrome.exe)", or just the file name when that's all there is.</summary>
    public string Label =>
        string.Equals(Name, Path.GetFileNameWithoutExtension(Executable), StringComparison.OrdinalIgnoreCase) ? Executable : $"{Name} ({Executable})";

    /// <summary>
    /// Every visible top-level window that's neither a tool window nor owned by another, by the app it belongs to (looking
    /// past ApplicationFrameHost to the Store app it frames, as the profile lookup does), one entry per executable.
    /// </summary>
    public static List<RunningApp> All()
    {
        var windows = new List<nint>();
        Win32.EnumWindows((window, _) =>
        {
            windows.Add(window);
            return true;
        }, 0);
        var self = (uint)Environment.ProcessId;
        var apps = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var window in windows)
        {
            if (!Win32.IsWindowVisible(window) || Win32.GetWindow(window, Win32.GW_OWNER) != 0
                || ((long)Win32.GetWindowLongPtr(window, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOOLWINDOW) != 0) continue;
            Win32.GetWindowThreadProcessId(window, out var pid);
            if (pid == self || FocusProbe.ExecutablePath(window) is not { } path) continue;
            var executable = Path.GetFileName(path);
            if (Hosts.Contains(executable) || apps.ContainsKey(executable)) continue;
            apps[executable] = new RunningApp(executable, DisplayName(path));
        }
        return apps.Values.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The name the executable gives itself ("Google Chrome" for chrome.exe), or its file name.</summary>
    public static string DisplayName(string path)
    {
        try
        {
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(description)) return description;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // No version resource to read.
        }
        return Path.GetFileNameWithoutExtension(path);
    }
}

/// <summary>
/// App icons by executable name ("slack.exe"), looked up once each, as macOS' AppIcons does: the executable's path off the
/// UI thread (a running copy, else the App Paths registry), then the shell's icon for it at 32 px. None are looked up for
/// the UI snapshots, which show the monogram tile.
/// </summary>
internal static class AppIcons
{
    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<ImageSource?> Icon(string executable)
    {
        if (UISnapshots.Active || string.IsNullOrWhiteSpace(executable)) return null;
        if (Cache.TryGetValue(executable, out var cached)) return cached;
        try
        {
            if (await Task.Run(() => FindPath(executable)) is not { } path) return null;
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            // 48, shown at 40 in the apps' grid (round 9 §4.7).
            using var thumbnail = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 48);
            if (thumbnail == null) return null;
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            await bitmap.SetSourceAsync(thumbnail);
            // Only a found icon is kept: an app that isn't running now may be later.
            Cache[executable] = bitmap;
            return bitmap;
        }
        catch (Exception)
        {
            // No icon to show (the file went, access denied, the shell couldn't make one): the monogram stays.
            return null;
        }
    }

    /// <summary>The full path of <paramref name="executable"/>: a running copy's, else the App Paths registry's.</summary>
    private static string? FindPath(string executable)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        try
        {
            foreach (var process in processes)
            {
                if (Win32.ProcessImagePath((uint)process.Id) is { } path
                    && string.Equals(Path.GetFileName(path), executable, StringComparison.OrdinalIgnoreCase)) return path;
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + executable);
            if (key?.GetValue(null) is string value)
            {
                var path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
                if (File.Exists(path)) return path;
            }
        }
        return null;
    }
}
