// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.Diagnostics;
using System.Runtime.InteropServices;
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
/// Settings for particular apps (see <see cref="AppProfile"/>), on the quiet sheet (round 11 §4): one column. "App
/// profiles" has each as a row between hairlines: the app's own icon (it identifies the app) or a website's globe, its
/// name and what it changes on one line. Clicking a row folds its settings open under it, from the name's edge on, one app
/// at a time. What adds an app and a website (WO-209) stands at the end of the section's title line; until there's a
/// profile, which there is none of to start with, the two are the card's rows and say what they're for. Below them, the
/// recommended settings for common apps (see <see cref="RecommendedApps"/>) and the apps they cover. As macOS' AppsPage.
/// </summary>
public sealed class AppsPage : PageBase
{
    /// <summary>An app's icon in its row, and the add row's "+" in the same place, so the names line up under it.</summary>
    internal const double IconSide = 24;
    /// <summary>Where the names start, from the row's edge, and under them the open app's settings.</summary>
    internal const double NameEdge = IconSide + Space.M;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    /// <summary>The app whose settings are open under its row, if any: one at a time.</summary>
    private string? _expanded;
    /// <summary>Undo for the removed profiles (WO-68, WO-78), in the foot of the list. It outlives the page (<see cref="UndoFootModel"/>).</summary>
    private readonly UndoFootModel _undo = UndoFootModel.Apps;
    /// <summary>
    /// The profile an Undo just brought back, to open on the page that draws it (WO-78: the Undo may run on this page
    /// opened again later). Read and written on the UI thread only.
    /// </summary>
    private static string? s_reopen;
    /// <summary>The profiles as drawn, top to bottom, for the focus after a removal or an Undo (WO-83).</summary>
    private readonly List<string> _drawn = [];
    private Control? _addRow;
    /// <summary>The open app's settings, while one is open.</summary>
    private AppProfileFold? _fold;
    /// <summary>Where the focus goes once the list is drawn again: the row at this index, or the profile with this ID.</summary>
    private (int Index, string? Id, FocusState How)? _refocus;
    private readonly UndoFoot _foot;
    /// <summary>The name of the profiles' list for its Undo foot.</summary>
    private const string UndoList = "apps";

    public AppsPage(SettingsWindow window) : base(SettingsPage.Apps, help:
        L("给一个应用添加配置后，在它里面听写时就用这里的设置，比如在 Slack 里说完直接发送，在邮件里用更正式的语气。其他应用照常使用你平时的设置。",
          "Add an app to give it its own settings: send messages right away in Slack, say, or a more formal tone in your email app. Everywhere else your usual settings apply.")
        + "\n\n" + L("开始录音时在最前面的应用决定用哪个配置，松开按键前换到别的应用也不变。配置里设为「默认」的项目跟随你平时的设置。",
                      "The app in front when you start recording decides which profile is used, even if you switch apps before you finish. Whatever a profile leaves on Default follows your usual settings."))
    {
        _window = window;
        _foot = new UndoFoot(_undo, UndoList);
        _undo.AttachKeys(this);
        _undo.Undone += OnUndone;
        // The snapshots show the first sample profile opened, but for apps-closed-<lang>.png: the page as it opens. Nothing
        // about running apps is read until Add is clicked.
        if (UISnapshots.Active && _settings.AppProfiles.FirstOrDefault() is { } first) _expanded = first.Id;
        if (UISnapshots.AppsClosed) _expanded = null;
        Render();
    }

    private void Render()
    {
        // 3.0: two columns on a wide window, your apps on the left, the recommended settings on the right (as macOS).
        Body.Children.Clear();
        var columns = new SheetColumns();
        var section = new CardSection { Title = ProfilesTitle };
        if (_settings.AppProfiles.Count == 0)
        {
            _addRow = AddRow();
            section.Body.Add(_addRow);
            section.Body.Add(WebsiteRow());
        }
        else
        {
            // Done once or twice, not each time: at the title's end, so that what the card starts with is an app.
            section.Body.Add(AddLinks(section));
        }
        _drawn.Clear();
        _fold = null;
        // WO-51: the apps in a list that scrolls inside the panel past a few rows, with room for one open and a search
        // field over it once there are enough, so forty apps don't run the column down the page (as macOS).
        var list = new BoundedList(L("搜索应用", "Search apps"), BoundedList.TallMaxHeight);
        Control? openRow = null;
        foreach (var profile in _settings.AppProfiles)
        {
            _drawn.Add(profile.Id);
            var key = $"{profile.Name} {profile.App}";
            if (profile.Id != _expanded)
            {
                // WO-215: made as it comes near what can be seen, as the words' rows are.
                list.Add(new BoundedList.LazyRow(profile.Id, "", RowHeight, _ => ProfileRow(profile, false, out var _)), key);
                continue;
            }
            var row = openRow = ProfileRow(profile, true, out var summary);
            // The row and its settings are one item of the list: the hairline over the row is the list's, the ones in
            // the fold start under the name.
            var fold = new AppProfileFold(profile, changed =>
            {
                // A changed setting is an edit, after which a removal can't be undone (WO-68).
                _undo.Edited();
                summary.Text = AppProfileFold.Summary(changed, _settings.CustomModes);
            }, Close, () => Remove(profile), OpenNewMode);
            _fold = fold;
            var item = new StackPanel { Children = { row, fold } };
            list.Add(item, key);
            list.Reveal(item);
        }
        section.Body.Add(list);
        section.Body.Add(_foot);
        columns.Left.Add(section);
        columns.Right.Add(RecommendedSection());
        UseColumns(columns);
        // After a removal, the row that took its place (or the one before, or Add app); after an Undo, the row back (WO-83).
        if (_refocus is { } request)
        {
            _refocus = null;
            var id = request.Id ?? (_drawn.Count == 0 ? null : _drawn[Math.Clamp(request.Index, 0, _drawn.Count - 1)]);
            var target = id == null ? _addRow : id == _expanded ? openRow : list.Make(id) as Control;
            UndoFoot.FocusWhenReady(target, request.How);
        }
    }

    /// <summary>About how tall an app's row is, a name and one line under it, until it's made.</summary>
    private const double RowHeight = 48;

    private void Close()
    {
        _expanded = null;
        Render();
    }

    /// <summary>The section the apps are in, as the settings index names it.</summary>
    private static string ProfilesTitle => L("应用配置", "App profiles");

    /// <summary>
    /// WO-173: a landing on a row of "Clean-up and layout" (search: "layout", "strength") opens an app to show it in, the
    /// one that's open, else the first, and that app's line. As macOS.
    /// </summary>
    protected override bool RevealForLanding(string section, string? row)
    {
        if (section != ProfilesTitle || !AppProfileFold.IsInLine(row)) return false;
        var opened = false;
        if (_fold == null)
        {
            if (_settings.AppProfiles.FirstOrDefault() is not { } first) return false;
            _expanded = first.Id;
            Render();
            opened = true;
        }
        if (_fold is { LineOpen: false } fold)
        {
            fold.LineOpen = true;
            opened = true;
        }
        return opened;
    }

    /// <summary>The Mode pop-up's "New mode…" (WO-135): Settings lands on Modes' New mode row.</summary>
    private void OpenNewMode() => _window.Land(new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, L("新建模式", "New mode")));

    /// <summary>
    /// Removes the profile, with Undo in the list's foot (WO-68), which puts the whole profile back at its place, its
    /// preferences included, and opens it again.
    /// </summary>
    private void Remove(AppProfile profile)
    {
        var at = _drawn.IndexOf(profile.Id);
        _refocus = (Math.Max(0, at), null, UndoFoot.HowFocused(null, XamlRoot));
        var removal = _settings.RemoveAppProfile(profile.Id);
        _expanded = null;
        Render();
        if (removal is not { } taken) return;
        // Only the data: the page that's open when Undo runs draws it, opened (OnUndone).
        var settings = _settings;
        _undo.Offer(UndoNotes.Removed(profile.Name), UndoList, () =>
        {
            if (settings.RestoreAppProfile(taken)) s_reopen = taken.Item.Id;
        });
    }

    /// <summary>An Undo of the page's ran (WO-78): the profile it brought back is drawn again, opened.</summary>
    private void OnUndone(string list)
    {
        if (list != UndoList) return;
        if (s_reopen is { } id)
        {
            _expanded = id;
            _refocus = (0, id, UndoFoot.HowFocused(null, XamlRoot));
        }
        s_reopen = null;
        Render();
    }

    protected override void OnClosed() => _undo.Undone -= OnUndone;

    /// <summary>
    /// A row of the list as a button (round 11): no fill until the pointer is over it, then the control's hover fill
    /// reaching 8 past the row's ends, as a landing's soft selection does; the content at the row's own edges.
    /// </summary>
    private static Button RowButton(UIElement content) => new()
    {
        Content = content,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderThickness = new Thickness(0),
        CornerRadius = new CornerRadius(Sheet.ControlRadius),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        MinHeight = Sheet.RowMinHeight,
        Margin = new Thickness(-Space.S, 0, -Space.S, 0),
        Padding = new Thickness(Space.S, Sheet.RowVerticalPadding, Space.S, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
    };

    /// <summary>A row's chevron: right while closed, turned down while open (or for a menu).</summary>
    private static FontIcon Chevron(bool down)
    {
        var glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        glyph.RenderTransform = new RotateTransform { Angle = down ? 90 : 0 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(glyph, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return glyph;
    }

    /// <summary>
    /// The icon, the two lines and the chevron of a row: the icon <see cref="IconSide"/> wide, 12 to the text, the name
    /// in the row title's role and the line under it in the detail role and the secondary colour.
    /// </summary>
    private static Grid RowContent(UIElement icon, TextBlock title, TextBlock line, FontIcon? chevron)
    {
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        // The line under the name takes up to two lines, as on macOS (round 13c SF-10: German and French "Eigene
        // Einstellungen für eine App, etwa sofort senden in Sl…" and a profile's summary were cut at the column's width).
        line.TextWrapping = TextWrapping.Wrap;
        line.MaxLines = 2;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, line } };
        var grid = new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        if (chevron != null)
        {
            Grid.SetColumn(chevron, 2);
            grid.Children.Add(chevron);
        }
        return grid;
    }

    /// <summary>
    /// An app's row: its real icon at 24 (its monogram on a hue from its name until the icon is found, or when there's
    /// none), its name, and what its profile changes on up to two lines in the secondary colour; a chevron that turns down while
    /// its settings are open under it. Clicking it opens or closes them, as on macOS.
    /// </summary>
    /// <param name="summary">The row's line of what the app changes, which the open fold keeps up to date.</param>
    private Button ProfileRow(AppProfile profile, bool open, out TextBlock summary)
    {
        // A website's globe (WO-209): its own icon would have to be fetched.
        FrameworkElement fallback = profile.Site != null
            ? ProviderMark.GlyphTile(Glyphs.Globe, IconSide)
            : Monogram.Make(Monogram.Letters(profile.Name), Monogram.Hue(profile.Name), IconSide);
        var icon = new Grid { Width = IconSide, Height = IconSide, VerticalAlignment = VerticalAlignment.Center, Children = { fallback } };
        if (profile.Site == null) _ = AppProfileFold.ShowIcon(icon, fallback, profile.App, IconSide);
        summary = Ui.Text(AppProfileFold.Summary(profile, _settings.CustomModes), TextRole.Detail, Sheet.SecondaryBrush);
        var button = RowButton(RowContent(icon, Ui.Text(profile.Name, TextRole.RowTitle, Sheet.PrimaryBrush), summary, Chevron(open)));
        // The app's name and what it matches (its executable, a website's host) in the tooltip, as the fold's last row shows it quietly.
        ToolTipService.SetToolTip(button, $"{profile.Name} ({profile.Site ?? profile.App})");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, profile.Name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, open ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
        var id = profile.Id;
        button.Click += (_, _) =>
        {
            _expanded = _expanded == id ? null : id;
            Render();
        };
        return button;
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
            Glyph = Glyphs.Options, Title = L("常用应用的推荐设置", "Recommended settings for common apps"),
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
                Trailing = Ui.Text(kind.Strength().DisplayName(), TextRole.RowTitle, Sheet.SecondaryBrush),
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

    /// <summary>
    /// The first row of "App profiles" while there are none: a "+" where the apps' icons will stand, "Add app" and what it's
    /// for. It opens a menu (the running apps, and a file picker for any other program), which the "+" alone says.
    /// </summary>
    private Button AddRow()
    {
        var button = AddRowButton(L("添加应用", "Add app"), AppLine);
        button.Click += (_, _) => _ = AppChooser.Show(button, _window.Hwnd, () => _settings.AppProfiles, Add);
        return button;
    }

    /// <summary>What each is for: under its row's title, or its link's tooltip.</summary>
    private static string AppLine => L("让某个应用用自己的设置，比如在 Slack 里说完直接发送", "Give an app its own settings, like sending right away in Slack");
    private static string WebsiteLine => L("让某个网站用自己的设置，比如在 Gmail 里用更正式的语气", "Give a website its own settings, like a formal tone in Gmail");

    /// <summary>What the two adding rows show: a "+" where the apps' icons stand, the title and what it's for.</summary>
    private static Button AddRowButton(string label, string line)
    {
        var plus = new Border
        {
            Width = IconSide,
            Height = IconSide,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(Radius.Tile),
            Background = Sheet.ControlFillBrush,
        };
        var glyph = Ui.Icon(Glyphs.Add, IconSize.Regular, Sheet.SecondaryBrush);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        plus.Child = glyph;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(plus, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var button = RowButton(RowContent(plus, Ui.Text(label, TextRole.RowTitle, Sheet.PrimaryBrush),
            Ui.Text(line, TextRole.Detail, Sheet.SecondaryBrush), null));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        return button;
    }

    /// <summary>
    /// The second row (WO-209): "Add website", with a "?" at its end that says what the app asks a browser for and what it
    /// keeps. A click folds the field open under it (<see cref="WebsiteField"/>). As macOS' AddWebsiteRow.
    /// </summary>
    private StackPanel WebsiteRow()
    {
        var label = WebsiteTitle;
        var button = AddRowButton(label, WebsiteLine);
        // The text stops short of the "?", which stands in the chevrons' column.
        button.Padding = new Thickness(Space.S, Sheet.RowVerticalPadding, Space.S + IconSize.Medium + Space.M, Sheet.RowVerticalPadding); // spacing-exempt: the sheet's 5
        var help = WebsiteHelp();
        help.HorizontalAlignment = HorizontalAlignment.Right;
        var field = WebsiteField(button);
        field.Margin = new Thickness(NameEdge, Space.XS, 0, Space.S);
        return new StackPanel { Children = { new Grid { Children = { button, help } }, field } };
    }

    private static string WebsiteTitle => L("添加网站", "Add website");

    private static string WebsiteHelpText =>
        L("只要这里有网站，开始录音时，以及替你发送之前，会向最前面的浏览器要当前网页的地址，只取网站名（如 mail.google.com）用于这一次听写，无痕窗口也一样。它不写进日志和历史记录，也不会发送；浏览器不给地址时，就用浏览器自己的设置。",
          "While you have a website here, the app asks the browser in front for its page's address as a recording starts, and again before it sends the text for you, and keeps only the site's name (mail.google.com) for that one dictation, in a private window too. It's never logged, kept in History or sent; a browser that doesn't give it uses its own settings.");

    private static HelpTip WebsiteHelp() => new(WebsiteHelpText, WebsiteTitle) { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>
    /// Once there's a profile: "+ Add app" and "+ Add website" as quiet links at the end of <paramref name="section"/>'s title
    /// line, both under it where they don't fit beside it. Returns the card's first row, which shows only while Add website's
    /// field is open: a globe where the apps' icons stand, the field, and the "?" in the chevrons' column.
    /// </summary>
    private StackPanel AddLinks(CardSection section)
    {
        var app = StylePage.TitleLink(Ui.Text(L("添加应用", "Add app"), TextRole.Detail, Sheet.SecondaryBrush), before: Glyphs.Add);
        app.Click += (_, _) => _ = AppChooser.Show(app, _window.Hwnd, () => _settings.AppProfiles, Add);
        ToolTipService.SetToolTip(app, AppLine);
        var site = StylePage.TitleLink(Ui.Text(WebsiteTitle, TextRole.Detail, Sheet.SecondaryBrush), before: Glyphs.Add);
        ToolTipService.SetToolTip(site, WebsiteLine);
        _addRow = app;
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.L, Children = { app, site } };
        section.Accessory = links;
        // As wide as the two are, in either place, which the title's line is compared with.
        links.HorizontalAlignment = HorizontalAlignment.Left;

        var title = Ui.Text(ProfilesTitle, TextRole.SectionLabel);
        title.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var heading = (Grid)section.Heading;
        heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var beside = links.Margin;
        heading.SizeChanged += (_, e) =>
        {
            var under = title.DesiredSize.Width + Space.L + links.DesiredSize.Width > e.NewSize.Width;
            if (Grid.GetRow(links) == (under ? 1 : 0)) return;
            Grid.SetRow(links, under ? 1 : 0);
            Grid.SetColumn(links, under ? 0 : 1);
            Grid.SetColumnSpan(links, under ? 2 : 1);
            links.Margin = under ? new Thickness(0, 0, 0, -Space.XS) : beside;
        };

        var field = WebsiteField(site, asRow: true);
        field.Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding);
        return field;
    }

    /// <summary>
    /// The field that takes "mail.google.com" or a pasted address, with Add at its end; what is wrong with one is said under
    /// it, and nothing is added. Enter adds, Esc closes it, and <paramref name="button"/> opens and closes it.
    /// </summary>
    /// <param name="asRow">It's a row of the card by itself: a globe where the apps' icons stand, and the "?" at its end.</param>
    private StackPanel WebsiteField(Button button, bool asRow = false)
    {
        // One field's few letters: no pop-up of old entries, no spelling marks under an address.
        var box = StylePage.SheetBox(new TextBox { PlaceholderText = "mail.google.com", IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, Text = UISnapshots.WebsiteTyped ?? "" });
        var add = Sheet.Prominent(L("添加", "Add"));
        var error = Ui.Text("", TextRole.Caption, Palette.Brush(Tint.Orange), wrap: true);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, L("网址", "Website address"));
        var line = new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { box, add },
        };
        Grid.SetColumn(box, 1);
        Grid.SetColumn(add, 2);
        if (asRow)
        {
            var globe = ProviderMark.GlyphTile(Glyphs.Globe, IconSide);
            globe.VerticalAlignment = VerticalAlignment.Center;
            globe.Margin = new Thickness(0, 0, NameEdge - IconSide - Space.S, 0);
            var help = WebsiteHelp();
            Grid.SetColumn(help, 3);
            line.Children.Add(globe);
            line.Children.Add(help);
            error.Margin = new Thickness(NameEdge, 0, 0, 0);
        }
        else
        {
            line.ColumnSpacing = 0;
            add.Margin = new Thickness(Space.S, 0, 0, 0);
        }
        var field = new StackPanel
        {
            Spacing = Space.XS,
            Children = { line, error },
        };

        void Say(WebSite.Problem? problem)
        {
            error.Text = problem is { } found ? WebsiteProblem(found) : "";
            error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(box, error.Text);
        }
        void Open(bool open)
        {
            field.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, open ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
            if (open) return;
            // What was typed is forgotten.
            box.Text = "";
            Say(null);
        }
        void Submit()
        {
            if (string.IsNullOrWhiteSpace(box.Text)) return;
            var (host, problem) = WebSite.Parse(box.Text);
            if (host != null)
            {
                AddWebsite(host);
                return;
            }
            Say(problem);
            Announce(box, error.Text);
        }

        add.IsEnabled = !string.IsNullOrWhiteSpace(box.Text);
        box.TextChanged += (_, _) =>
        {
            add.IsEnabled = !string.IsNullOrWhiteSpace(box.Text);
            // The snapshots' text may still be told as a change once the box is up; what's said about it stays.
            if (UISnapshots.WebsiteTyped == null) Say(null);
        };
        add.Click += (_, _) => Submit();
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                Open(false);
                button.Focus(FocusState.Programmatic);
            }
            else if (e.Key == Windows.System.VirtualKey.Enter && ReferenceEquals(e.OriginalSource, box))
            {
                e.Handled = true;
                Submit();
            }
        };
        button.Click += (_, _) =>
        {
            var open = field.Visibility == Visibility.Collapsed;
            Open(open);
            if (open) box.Focus(FocusState.Programmatic);
        };
        Open(UISnapshots.WebsiteTyped != null);
        // apps-website-error-<lang>.png: what the field says about a word no website is called.
        if (UISnapshots.WebsiteTyped is { } typed) Say(WebSite.Parse(typed).Problem);
        return field;
    }

    /// <summary>What the field says about a text that names no website.</summary>
    private static string WebsiteProblem(WebSite.Problem problem) => problem switch
    {
        WebSite.Problem.NotWeb => L("这不是网站的地址。可以填 mail.google.com 这样的地址。", "That isn't a website's address. Try one like mail.google.com."),
        WebSite.Problem.Invalid => L("没有网站会叫这个名字，请检查有没有打错。", "No website can be called that. Check for a typo."),
        _ => L("请填写完整的地址，例如 mail.google.com。", "Type the whole address, like mail.google.com."),
    };

    /// <summary>Settings for a website (WO-209), opened; one that has them already is opened as it is.</summary>
    private void AddWebsite(string host)
    {
        _undo.Edited();
        var profile = _settings.AddWebsite(host);
        _expanded = profile.Id;
        _refocus = (0, profile.Id, FocusState.Programmatic);
        Render();
    }

    private void Add(RunningApp app)
    {
        _undo.Edited();
        var profile = _settings.AddAppProfile(app.Executable, app.Name);
        _expanded = profile.Id;
        Render();
    }
}

/// <summary>Chooses an app to give a profile: Apps' own Add app, and a mode's editor's "Another app…" (WO-177). As macOS'.</summary>
internal static class AppChooser
{
    /// <summary>The running apps are being listed.</summary>
    private static bool s_listing;

    /// <summary>
    /// A menu under <paramref name="at"/>: the running apps that have no profile in <paramref name="taken"/>, and a file picker
    /// for any other program. Nothing about running apps is read until then. <paramref name="add"/> is told the app chosen,
    /// unless <paramref name="at"/> has left the window meanwhile. UI thread only.
    /// </summary>
    /// <param name="hwnd">The window the file picker belongs to.</param>
    public static async Task Show(FrameworkElement at, nint hwnd, Func<IReadOnlyList<AppProfile>> taken, Action<RunningApp> add)
    {
        if (s_listing) return;
        s_listing = true;
        List<RunningApp> running;
        try
        {
            // Asking every process for its window takes a moment: not on the UI thread.
            running = await Task.Run(() => RunningApp.All());
        }
        finally
        {
            s_listing = false;
        }
        // The page went away meanwhile.
        if (at.XamlRoot == null) return;
        var profiles = taken();
        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        var candidates = running.Where(app => !profiles.Any(p => p.Matches(app.Executable))).ToList();
        if (candidates.Count == 0)
        {
            flyout.Items.Add(new MenuFlyoutItem { Text = L("没有其他正在运行的应用", "No other running apps"), IsEnabled = false });
        }
        foreach (var app in candidates)
        {
            var item = new MenuFlyoutItem { Text = app.Label };
            item.Click += (_, _) => add(app);
            flyout.Items.Add(item);
        }
        flyout.Items.Add(new MenuFlyoutSeparator());
        var choose = new MenuFlyoutItem { Text = L("选择程序…", "Choose a program…") };
        choose.Click += async (_, _) => await ChooseProgram(at, hwnd, add);
        flyout.Items.Add(choose);
        flyout.ShowAt(at);
    }

    /// <summary>A program that isn't running: picked by its .exe, like an app from the Applications folder on macOS.</summary>
    private static async Task ChooseProgram(FrameworkElement at, nint hwnd, Action<RunningApp> add)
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
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            // Its version resource is read from disk: not on the UI thread.
            var path = file.Path;
            var name = await Task.Run(() => RunningApp.DisplayName(path));
            // The page went away meanwhile.
            if (at.XamlRoot == null) return;
            add(new RunningApp(file.Name, name));
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The picker can't open (it refuses to when the app runs as administrator): the running apps are still listed.
            AppLog.Debug("apps", "can't show the file picker: " + e.Message);
        }
    }
}

/// <summary>
/// One app's settings, folded open under its row (round 11 §4): from the app's name on (<see cref="AppsPage.NameEdge"/>),
/// so one edge runs through the names and the settings, with a hairline on top of each row. First what people change (WO-173): the mode the dictation key runs (WO-135), the
/// spoken language and Enter as pop-ups that name what Default gives, and the app's own preferences in a field under
/// their title (for the clean-up and the mode, WO-141). Then the strength and the layout (only used while the text is
/// cleaned up) under one line, "Clean-up and layout ›", which says both while it's closed; under a mode that runs they're
/// for when it can't, and say so. Last, what the profile matches and Remove. Esc closes it, as clicking its row again
/// does. As macOS' AppProfileFold.
/// </summary>
internal sealed class AppProfileFold : UserControl
{
    /// <summary>
    /// The clean-up preferences' field: as tall as its text, from one line to four (WO-173: an open app fits in one look),
    /// then its own scroller. A line in Segoe UI 14 is about 20; Space.XS above and below, and the edges.
    /// </summary>
    private static double PreferencesHeight(int lines) => lines * 20 + 2 * Space.XS + 2;

    private readonly AppSettings _settings = AppSettings.Shared;
    private AppProfile _profile;
    private readonly TextBox _instructions;
    private readonly CardRow _strengthRow;
    private readonly CardRow _layoutRow;
    private readonly StackPanel _preferences;
    /// <summary>"Clean-up and layout ›" (WO-173): the strength and the layout, in words while it's closed.</summary>
    private readonly FoldGroup _line;

    private readonly Action<AppProfile> _changed;

    /// <param name="changed">Told each change, so the app's row says what it changes now.</param>
    /// <param name="onClose">Esc: the page closes the fold.</param>
    /// <param name="onRemove">Remove: the page takes the profile away, with Undo (WO-68).</param>
    /// <param name="onNewMode">The Mode pop-up's "New mode…": Settings opens Modes' New mode (WO-135).</param>
    public AppProfileFold(AppProfile profile, Action<AppProfile> changed, Action onClose, Action onRemove, Action onNewMode)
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

        // WO-135: what the dictation key runs here, first, since it decides what the other rows are for.
        var mode = Row(L("模式", "Mode"), ModeBox(onNewMode));
        mode.Help = ModeHelp(profile);
        _strengthRow = Row(StrengthTitle, StrengthBox());
        var enter = Row(L("插入后自动回车", "Press Enter after inserting"),
                        OverrideBox(profile.PressEnter, _settings.PressEnterAfterInsert, value => Update(p => p with { PressEnter = value })));
        var language = Row(L("说话语言", "Spoken language"), LanguageBox());
        _layoutRow = Row(LayoutTitle, LayoutBox());
        _layoutRow.Help = LayoutHelp;

        // The app's own preferences: the title with its "?", and a field of a few lines under it. They go with the
        // clean-up and, since WO-141, with the mode that runs here, so the title names neither.
        var heading = PreferencesTitle(profile);
        // WO-131: AcceptsReturn before Text. A TextBox that's single-line when its Text is set keeps only the first line.
        _instructions = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = profile.Instructions,
            PlaceholderText = L("例如：「语气正式一些」", "e.g. “Use a more formal tone”"),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            MinHeight = PreferencesHeight(1),
            MaxHeight = PreferencesHeight(4),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            FontSize = Ui.SizeOf(TextRole.RowTitle),
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_instructions, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_instructions, heading);
        _instructions.TextChanged += (_, _) =>
        {
            var text = Normalize(_instructions.Text);
            // The box loading its own text isn't an edit (WO-131): nothing is saved, and a removal's Undo stays.
            if (text == Normalize(_profile.Instructions)) return;
            Update(p => p with { Instructions = text });
        };
        var title = Ui.Text(heading, TextRole.RowTitle, Sheet.PrimaryBrush);
        title.VerticalAlignment = VerticalAlignment.Center;
        var titleLine = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS,
            Children =
            {
                title,
                new HelpTip(PreferencesHelp(profile), heading)
                { VerticalAlignment = VerticalAlignment.Center },
            },
        };
        _preferences = new StackPanel { Spacing = Space.S, Padding = new Thickness(0, Space.S, 0, Space.S), Children = { titleLine, _instructions } };

        // The last row: what the profile matches (selectable) and Remove, quiet. The executable small and
        // in the secondary colour, as macOS (WO-192: in tertiary it was about 3.3:1).
        var executable = Ui.Text(profile.Site ?? profile.App, TextRole.Detail, Sheet.SecondaryBrush);
        executable.IsTextSelectionEnabled = true;
        executable.TextTrimming = TextTrimming.CharacterEllipsis;
        executable.VerticalAlignment = VerticalAlignment.Center;
        var remove = new Button
        {
            Content = Ui.Text(L("移除", "Remove"), TextRole.Detail, Palette.Theme("SystemFillColorCriticalBrush")),
            Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            // Its text at the card's edge, as macOS' and Sheet.Link's.
            Margin = new Thickness(0, 0, -Space.XS, 0),
            MinWidth = 0,
            MinHeight = Sheet.ControlHeight,
            Height = Sheet.ControlHeight,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, L("移除", "Remove"));
        remove.Click += (_, _) => onRemove();
        var footer = new Grid
        {
            MinHeight = Sheet.ControlHeight,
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

        // WO-173: the strength and the layout under one line, open from the start when the app has one of its own (never
        // hidden). A click anywhere on the line opens and closes it, as the chevron does.
        var lineHeader = new CardRow { Title = L("整理与排版", "Clean-up and layout") };
        _line = new FoldGroup(lineHeader);
        _line.UseSheetLook();
        _line.Add(_strengthRow);
        _line.Add(_layoutRow);
        _line.IsOpen = CleanUpLine().StartsOpen;
        lineHeader.Tapped += (_, e) =>
        {
            // The chevron is a button of its own and has opened or closed it already.
            for (var node = e.OriginalSource as DependencyObject; node != null && !ReferenceEquals(node, lineHeader); node = VisualTreeHelper.GetParent(node))
            {
                if (node is ButtonBase) return;
            }
            e.Handled = true;
            _line.IsOpen = !_line.IsOpen;
        };

        // A hairline on top of every row, from the names' edge (the first under the app's row).
        var rows = new StackPanel { Padding = new Thickness(AppsPage.NameEdge, 0, 0, 0) };
        foreach (var element in new UIElement[] { mode, language, enter, _preferences, _line, footer })
        {
            rows.Children.Add(new CardDivider { Inset = 0 });
            rows.Children.Add(element);
        }
        Content = rows;
        RefreshDimming();
    }

    private static string StrengthTitle => L("用 AI 整理文字", "Clean up with AI");
    private static string LayoutTitle => L("排版", "Layout");

    /// <summary>Whether "Clean-up and layout" folds away the row with this title (a landing opens it, WO-173).</summary>
    internal static bool IsInLine(string? row) => row != null && (row == StrengthTitle || row == LayoutTitle);

    /// <summary>Whether the strength and the layout show under "Clean-up and layout".</summary>
    internal bool LineOpen
    {
        get => _line.IsOpen;
        set => _line.IsOpen = value;
    }

    private AppProfileSummary.CleanUpLine CleanUpLine() =>
        AppProfileSummary.CleanUpLineOf(_profile, _settings.CustomModes, _settings.DefaultStrengthFor(_profile.App));

    /// <summary>
    /// "Standard · as the app does", "Light · Chat", or "If “Email reply” can't run: Standard". A website has no layout of
    /// its own to follow, so Default is the natural one, by name.
    /// </summary>
    private static string LineSummary(AppProfileSummary.CleanUpLine line, bool site)
    {
        var said = line.Strength.DisplayName();
        if (line.NamesLayout) said += " · " + (line.Layout is { } layout ? LayoutName(layout)
                                                   : site ? LayoutName(TextLayout.Natural) : L("跟随应用", "as the app does"));
        return line.Mode is { } mode ? L($"“{mode.Name}”无法运行时：{said}", $"If “{mode.Name}” can't run: {said}") : said;
    }

    /// <summary>A row of the fold: its title and the pop-up at its end, named for Narrator by the row's title.</summary>
    private static CardRow Row(string title, ComboBox box)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, title);
        return new CardRow { Title = title, Trailing = box, SheetLook = true };
    }

    /// <summary>
    /// A pop-up for the fold (round 11 §2): as wide as its value up to a wide column's 280, a value that's still too long
    /// ending in "…". The sheet gives it its height, corners and fill (<see cref="Sheet.Shape"/>).
    /// </summary>
    private static ComboBox Picker() => new()
    {
        HorizontalAlignment = HorizontalAlignment.Right,
        MaxWidth = ColumnWidth.Wide,
        ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
            "<TextBlock Text=\"{Binding}\" TextTrimming=\"CharacterEllipsis\"/></DataTemplate>"),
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
        RefreshDimming();
        _changed(_profile);
    }

    private void RefreshDimming()
    {
        // The layout is only used while the text is cleaned up, and the preferences while it is or a mode runs (WO-141):
        // dimmed otherwise, as on macOS.
        var cleansUp = (_profile.Strength ?? _settings.DefaultStrengthFor(_profile.App)) != PolishStrength.Off;
        var running = _profile.ModeChoiceIn(_settings.CustomModes) is AppProfile.ModeChoice.Runs runs ? runs.Mode : null;
        var usesPreferences = cleansUp || running != null;
        _instructions.IsEnabled = usesPreferences;
        if (_layoutRow.TrailingControl is { } layout) layout.IsEnabled = cleansUp;
        _layoutRow.Opacity = cleansUp ? 1 : 0.5;
        _preferences.Opacity = usesPreferences ? 1 : 0.5;
        // WO-141: under a mode that runs, the strength and the layout are for when it can't, and say so.
        var caption = running is { } mode ? CantRunCaption(mode) : null;
        _strengthRow.Subtitle = caption;
        _layoutRow.Subtitle = caption;
        _line.Summary = LineSummary(CleanUpLine(), _profile.Site != null);
    }

    /// <summary>The preferences' title (WO-141: they go with the clean-up and with your modes).</summary>
    private static string PreferencesTitle(AppProfile profile) => profile.Site != null
        ? L("这个网站的偏好", "Preferences for this website")
        : L("这个应用的偏好", "Preferences for this app");

    private static string PreferencesHelp(AppProfile profile) => profile.Site != null
        ? L("只在这个网站上生效：整理时加在「词汇 › 你」里的整理偏好之后，在这里用你的模式时也交给模式（模式的说明优先）。例如：「语气正式一些」「落款写 Sam」。",
            "On this website only. They're added after your clean-up preferences under You in Words, and go with your mode when one runs here (its instruction wins). e.g. “Use a more formal tone”, “Sign off as Sam”.")
        : L("只在这个应用里生效：整理时加在「词汇 › 你」里的整理偏好之后，在这里用你的模式时也交给模式（模式的说明优先）。例如：「语气正式一些」「落款写 Sam」。",
            "In this app only. They're added after your clean-up preferences under You in Words, and go with your mode when one runs here (its instruction wins). e.g. “Use a more formal tone”, “Sign off as Sam”.");

    /// <summary>The caption of the strength and the layout under a mode that runs (WO-141): they're for when it can't.</summary>
    internal static string CantRunCaption(CustomMode mode) => L($"“{mode.Name}”无法运行时", $"If “{mode.Name}” can't run");

    /// <summary>
    /// The Mode pop-up (WO-135): "Dictate (clean-up)", each of the speaker's modes by name, a mode deleted since it was
    /// chosen as "Mode deleted", then "New mode…", which opens Modes and leaves the profile as it is.
    /// </summary>
    private ComboBox ModeBox(Action onNewMode)
    {
        var box = Picker();
        var modes = _settings.CustomModes;
        List<string?> ids = [null, .. modes.Select(m => (string?)m.Id)];
        box.Items.Add(DictateName);
        foreach (var mode in modes) box.Items.Add(ModeName(mode));
        // Kept as it was saved: Undo in Modes brings the mode back.
        if (_profile.ModeChoiceIn(modes) is AppProfile.ModeChoice.Deleted)
        {
            ids.Add(_profile.ModeId);
            box.Items.Add(ModeDeletedName);
        }
        box.Items.Add(L("新建模式…", "New mode…"));
        var chosen = Math.Max(0, ids.IndexOf(_profile.ModeId));
        box.SelectedIndex = chosen;
        var restoring = false;
        box.SelectionChanged += (_, _) =>
        {
            if (restoring || box.SelectedIndex < 0) return;
            if (box.SelectedIndex >= ids.Count)
            {
                restoring = true;
                box.SelectedIndex = chosen;
                restoring = false;
                // Once the pop-up has closed: the page goes away.
                DispatcherQueue.TryEnqueue(() => onNewMode());
                return;
            }
            chosen = box.SelectedIndex;
            var id = ids[chosen];
            Update(p => p with { ModeId = id });
        };
        return box;
    }

    /// <summary>The clean-up, the Mode pop-up's first choice.</summary>
    internal static string DictateName => L("听写（整理）", "Dictate (clean-up)");

    /// <summary>A mode that's gone, in the pop-up and the summary.</summary>
    internal static string ModeDeletedName => L("模式已删除", "Mode deleted");

    /// <summary>A mode in the pop-up and the summary: its name, and that it's off when it is (the clean-up runs then).</summary>
    internal static string ModeName(CustomMode mode) => mode.IsOn ? mode.Name : L($"{mode.Name}（已关闭）", $"{mode.Name} (off)");

    /// <summary>What the Mode pop-up shows for <paramref name="profile"/>.</summary>
    internal static string ModeName(AppProfile profile, IReadOnlyList<CustomMode> modes) => profile.ModeChoiceIn(modes) switch
    {
        AppProfile.ModeChoice.Runs runs => ModeName(runs.Mode),
        AppProfile.ModeChoice.Off off => ModeName(off.Mode),
        AppProfile.ModeChoice.Deleted => ModeDeletedName,
        _ => DictateName,
    };

    private static string ModeHelp(AppProfile profile) => profile.Site != null
        ? L("在这个网站上按听写键时用哪个模式。选你的模式后，说的话按它的说明改写；模式删除或关闭后，照常整理。",
            "What the dictation key does on this website. With one of your modes, what you say is rewritten as its instruction asks; if the mode is deleted or off, it's cleaned up as usual.")
        : L("在这个应用里按听写键时用哪个模式。选你的模式后，说的话按它的说明改写；模式删除或关闭后，照常整理。",
            "What the dictation key does in this app. With one of your modes, what you say is rewritten as its instruction asks; if the mode is deleted or off, it's cleaned up as usual.");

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

    /// <summary>
    /// The global language (named), auto-detect, or one of the languages the Models page offers. Closed, the box names the
    /// language in the UI language ("英语", "Englisch"), as the summary does; its open list keeps each language's own name
    /// (WO-120, WO-111's rule). The items are ComboBoxItems whose text is swapped as the list opens and closes; the
    /// selection is set again after the swap back, so the closed box shows the new text, without saving anything.
    /// </summary>
    private ComboBox LanguageBox()
    {
        var box = Picker();
        List<string?> codes = [null, "", .. Localization.Supported.Select(l => l.RawValue())];
        // A language this version doesn't list, kept as it was saved.
        if (_profile.Language is { Length: > 0 } saved && !codes.Contains(saved)) codes.Add(saved);
        var global = LanguageName(_settings.SttLanguage);
        string ClosedName(string? choice) => choice is null ? L($"默认（{global}）", $"Default ({global})") : LanguageName(choice);
        string ListName(string? choice) => choice is null ? ClosedName(choice) : NativeLanguageName(choice);
        var items = codes.Select(c => new ComboBoxItem { Content = ClosedName(c) }).ToList();
        foreach (var item in items) box.Items.Add(item);
        box.SelectedIndex = Math.Max(0, codes.IndexOf(_profile.Language));
        var relabelling = false;
        box.DropDownOpened += (_, _) =>
        {
            for (var i = 0; i < items.Count; i++) items[i].Content = ListName(codes[i]);
        };
        box.DropDownClosed += (_, _) =>
        {
            for (var i = 0; i < items.Count; i++) items[i].Content = ClosedName(codes[i]);
            var chosen = box.SelectedIndex;
            relabelling = true;
            box.SelectedIndex = -1;
            box.SelectedIndex = chosen;
            relabelling = false;
        };
        box.SelectionChanged += (_, _) =>
        {
            if (relabelling || box.SelectedIndex < 0) return;
            var code = codes[box.SelectedIndex];
            Update(p => p with { Language = code });
        };
        return box;
    }

    /// <summary>The app's built-in layout (named, as Default), or one of the layouts (round 11: a pop-up, as on macOS).</summary>
    private ComboBox LayoutBox()
    {
        var box = Picker();
        List<TextLayout?> layouts = [null, .. TextLayouts.All.Select(l => (TextLayout?)l)];
        var builtIn = LayoutName(TextLayouts.BuiltIn(_profile.App) ?? TextLayout.Natural);
        foreach (var layout in layouts) box.Items.Add(layout is { } chosen ? LayoutName(chosen) : L($"默认（{builtIn}）", $"Default ({builtIn})"));
        box.SelectedIndex = Math.Max(0, layouts.IndexOf(_profile.Layout));
        box.SelectionChanged += (_, _) =>
        {
            var layout = layouts[Math.Max(0, box.SelectedIndex)];
            Update(p => p with { Layout = layout });
        };
        return box;
    }

    /// <summary>A layout's name in its pop-up and the row's summary.</summary>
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

    /// <summary>
    /// "Email reply · English · Own preferences" under a mode that runs (WO-141: what runs, not the strength or the
    /// layout), else "Clean-up off · Enter on · English", or that everything follows the usual settings. The mode first
    /// (WO-135), by name, "Mode deleted" when it's gone. The parts are <see cref="AppProfileSummary"/>'s, as on macOS.
    /// </summary>
    internal static string Summary(AppProfile profile, IReadOnlyList<CustomMode> modes)
    {
        var parts = AppProfileSummary.Parts(profile, modes).Select(part => part switch
        {
            AppProfileSummary.Part.Mode runs => ModeName(runs.Running),
            AppProfileSummary.Part.ModeOff off => ModeName(off.Chosen),
            AppProfileSummary.Part.ModeDeleted => ModeDeletedName,
            AppProfileSummary.Part.Strength strength => L($"整理：{strength.Value.DisplayName()}", $"Clean-up: {strength.Value.DisplayName()}"),
            AppProfileSummary.Part.PressEnter enter => enter.Value ? L("回车：开", "Enter on") : L("回车：关", "Enter off"),
            AppProfileSummary.Part.Language language => LanguageName(language.Code),
            AppProfileSummary.Part.Layout layout => LayoutName(layout.Value),
            AppProfileSummary.Part.CleanUpPreferences => L("自定义整理偏好", "Own clean-up preferences"),
            _ => L("自定义偏好", "Own preferences"),
        }).ToList();
        return parts.Count == 0 ? L("全部跟随你平时的设置", "Uses your usual settings") : string.Join(" · ", parts);
    }

    /// <summary>
    /// A spoken-language code as a sentence or a summary names it, in the UI language (WO-120, WO-111's rule): "英语" in
    /// Chinese, "Englisch" in German, from WO-111's table (<see cref="TranslationLanguages.LocalizedName(TranslationLanguage)"/>);
    /// Chinese is the spoken language, not the written "Simplified Chinese". "" is auto-detect.
    /// </summary>
    internal static string LanguageName(string code)
    {
        if (code.Length == 0) return L("自动检测", "Auto-detect");
        if (!Localization.Supported.Any(l => l.RawValue() == code)) return code;
        if (code == AppLanguage.Zh.RawValue()) return L("中文", "Chinese");
        var spoken = TranslationLanguages.All.Where(t => t.Code() == code).Select(t => (TranslationLanguage?)t).FirstOrDefault();
        return spoken is { } listed ? listed.LocalizedName() : Localization.ParseLanguage(code).NativeName();
    }

    /// <summary>A spoken-language code as a picker's list names it: in its own name ("English", "中文"); "" is auto-detect.</summary>
    internal static string NativeLanguageName(string code)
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
