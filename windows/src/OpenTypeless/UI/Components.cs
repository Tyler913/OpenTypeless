using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)
//
// The round 9 ("Ember Stage") building blocks, docs/evolution/research/design-direction-round9.md §5.2: the page hues
// and their tiles, the masthead, the feature card (Card.Feature, in DesignSystem.cs), stat and mode tiles, the large key
// cap and a chord, monograms, the meta chip, the floating action bar, the setup checklist and the picture picker. macOS
// has the same names in macos/Sources/OpenTypeless/Components.swift. They take every colour, size and space from
// DesignSystem.cs; the words the round 9 pages share are here too (HomeMode, SetupStep, UiLines), so both platforms say
// the same thing.

/// <summary>
/// The page hues (<see cref="Hue"/>): one colour per settings page, the same in Light and Dark mode. They mark the
/// navigation, a page's masthead tile and Home's mode tiles (as a glyph tint), nowhere else; amber, crimson and the
/// warning yellow stay the only state colours. Home has no hue: its tile is the app's own (<see cref="AppTile"/>). In high
/// contrast the hue gives way to the system's button text colour.
/// </summary>
public static class PageHue
{
    /// <summary>The page's hue as 0xRRGGBB; null for Home.</summary>
    public static uint? Rgb(SettingsPage page) => page switch
    {
        SettingsPage.Home => null,
        SettingsPage.History => Hue.History,
        SettingsPage.General => Hue.General,
        SettingsPage.Shortcut => Hue.Shortcut,
        SettingsPage.Style => Hue.Style,
        SettingsPage.Apps => Hue.Apps,
        SettingsPage.Providers => Hue.Providers,
        _ => Hue.Models,
    };

    /// <summary>The page's hue; Light ink for Home.</summary>
    public static Color Of(SettingsPage page) => Brand.Rgb(Rgb(page) ?? Brand.Ink.Light);

    /// <summary>The page's hue as a brush, or the system's button text colour in high contrast.</summary>
    public static Brush Brush(SettingsPage page) =>
        Brand.HighContrast ? Palette.Resource<Brush>("SystemColorButtonTextColorBrush", Ui.Primary) : new SolidColorBrush(Of(page));

    /// <summary>The page's Fluent glyph, drawn filled on its hue tile (the sidebar keeps <c>SettingsPageInfo.Glyph</c> until WO-38).</summary>
    public static string Glyph(SettingsPage page) => page switch
    {
        SettingsPage.Home => Glyphs.Home,
        SettingsPage.History => Glyphs.History,
        SettingsPage.General => Glyphs.Settings,
        SettingsPage.Shortcut => Glyphs.Keyboard,
        SettingsPage.Style => Glyphs.Dictionary,
        SettingsPage.Apps => Glyphs.AllApps,
        SettingsPage.Providers => Glyphs.Key,
        _ => Glyphs.Component,
    };

    /// <summary>
    /// The page's one-line description under its masthead title (<c>PageBase.Masthead</c>). Home and History have heads
    /// of their own: empty for Home, and History's line counts its dictations (<see cref="HistorySubtitle"/>).
    /// </summary>
    public static string Subtitle(SettingsPage page) => page switch
    {
        SettingsPage.General => L("文字怎么插入、录音时怎么表现，以及应用本身", "How text lands, what happens while you talk, and the app itself"),
        SettingsPage.Shortcut => L("按住一个键说话；再加一个键，就能翻译或用语音编辑。", "Hold a key to talk. Add keys to translate or edit by voice."),
        SettingsPage.Style => L("要拼对的名字、整理的写法，以及翻译", "Names to spell right, how clean-up writes, and translation"),
        SettingsPage.Apps => L("给不同应用设置不同的整理方式和排版", "Different clean-up and layout for the apps you dictate into"),
        SettingsPage.Providers => L("录音和文字发给谁，用你自己的 API Key", "Where your audio and text go, with your own API keys"),
        SettingsPage.Models => L("用什么把语音变成文字，又用什么整理", "What turns speech into text, and what cleans it up"),
        _ => "",
    };

    /// <summary>History's head line: "2,159 dictations · 90 KB", with both figures already formatted for the UI language.</summary>
    public static string HistorySubtitle(string count, string size) => L($"{count} 条听写 · {size}", $"{count} dictations · {size}");
}

/// <summary>
/// A page's hue tile for the masthead (52, the card's corners): the hue, a white highlight from 18 % at the top to nothing
/// at the middle, and the page's filled glyph in white. In high contrast, no fill and a 1 px outline in the text colour.
/// Home's tile is the app tile. Narrator skips it: the page's title says it. (The sidebar colours its glyphs instead.)
/// </summary>
public sealed class HueTile : UserControl
{
    /// <summary>The masthead's tile.</summary>
    public const double MastheadSide = 52;

    public HueTile(SettingsPage page, double side = MastheadSide)
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Width = side;
        Height = side;
        if (PageHue.Rgb(page) is not { } rgb)
        {
            Content = new AppTile { TileSize = side };
            return;
        }
        var corners = new CornerRadius(side >= MastheadSide ? Radius.Group : Radius.Control);
        var highContrast = Brand.HighContrast;
        var glyph = Ui.Icon(PageHue.Glyph(page), side / 2, highContrast ? Ui.Primary : new SolidColorBrush(Colors.White), filled: true);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        if (!highContrast)
        {
            grid.Children.Add(new Border
            {
                CornerRadius = corners,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0.5, 0),
                    EndPoint = new Windows.Foundation.Point(0.5, 0.5),
                    GradientStops =
                    {
                        new GradientStop { Color = Brand.Rgb(0xFFFFFF, 0.18), Offset = 0 },
                        new GradientStop { Color = Brand.Rgb(0xFFFFFF, 0), Offset = 1 },
                    },
                },
            });
        }
        grid.Children.Add(glyph);
        Content = new Border
        {
            Width = side,
            Height = side,
            CornerRadius = corners,
            Background = highContrast ? null : new SolidColorBrush(Brand.Rgb(rgb)),
            BorderBrush = highContrast ? Ui.Primary : null,
            BorderThickness = new Thickness(highContrast ? 1 : 0),
            Child = grid,
        };
    }
}

/// <summary>
/// A settings page's head (round 9): its <see cref="HueTile"/>, its title in <see cref="TextRole.Title"/> with the page's
/// "?" beside it, a description of up to two lines in secondary Body (cut with an ellipsis after that, whole in a tooltip), and the page's
/// actions at the end. 96 tall; it scrolls away with the page. <c>PageBase.Masthead</c> puts it first.
/// </summary>
public static class Masthead
{
    /// <summary>The masthead's height: the 52 tile and two lines of text, centred.</summary>
    public const double Height = 96;

    public static FrameworkElement Make(SettingsPage page, string subtitle, UIElement? trailing = null, string? help = null)
    {
        var title = Ui.Text(page.Title(), TextRole.Title);
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var titleLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { title } };
        if (help != null) titleLine.Children.Add(new HelpTip(help, page.Title()));
        var text = new StackPanel { Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center, Children = { titleLine } };
        if (subtitle.Length > 0)
        {
            // Up to two lines (round-9 judge): at the window's minimum a long language (de, fr) was cut after a few
            // words, and it's the page's one explanation; the 96 masthead holds two. As on macOS.
            var line = Ui.Text(subtitle, TextRole.Body, Ui.Secondary);
            line.MaxLines = 2;
            line.TextWrapping = TextWrapping.Wrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTipService.SetToolTip(line, subtitle);
            text.Children.Add(line);
        }
        var tile = new HueTile(page) { VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid
        {
            MinHeight = Height,
            ColumnSpacing = Space.L,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(tile);
        grid.Children.Add(text);
        if (trailing is FrameworkElement end)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(end, 2);
            grid.Children.Add(end);
        }
        return grid;
    }
}

/// <summary>
/// A figure split into its numbers and its unit words: "9 h 24 min" gives ("9", number), (" h ", unit), ("24", number),
/// (" min", unit). Digits, the separators between them, a sign, a currency symbol, "%" and "×" belong to the number;
/// letters, CJK words and the spaces round them are the unit. The same rule as macOS' <c>FigureRuns</c>.
/// </summary>
public static class FigureRuns
{
    public static IReadOnlyList<(string Text, bool IsNumber)> Split(string text)
    {
        var runs = new List<(string Text, bool IsNumber)>();
        for (var i = 0; i < text.Length; i++)
        {
            var number = IsNumeric(text, i);
            if (runs.Count > 0 && runs[^1].IsNumber == number) runs[^1] = (runs[^1].Text + text[i], number);
            else runs.Add((text[i].ToString(), number));
        }
        return runs;
    }

    private static bool IsNumeric(string text, int i)
    {
        var c = text[i];
        if (char.IsDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.CurrencySymbol || "%×+-−".Contains(c)) return true;
        // A separator counts between two digits only: "2,159", "1.5", "9:41", "176 789" (a space as the group mark).
        if (!".,:'’   ".Contains(c) || i == 0 || i + 1 >= text.Length) return false;
        return char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]);
    }

    /// <summary>
    /// A figure in <see cref="TextRole.Hero"/> or <see cref="TextRole.Stat"/>: its numbers in the role, its unit words half
    /// the size, regular and secondary, as Runs on one baseline.
    /// </summary>
    public static TextBlock Text(string value, TextRole role = TextRole.Stat)
    {
        var block = Ui.Text("", role);
        block.MaxLines = 1;
        Fill(block, value, role);
        return block;
    }

    /// <summary>Puts <paramref name="value"/> into a block made by <see cref="Text"/>, in place of what it showed.</summary>
    public static void Fill(TextBlock block, string value, TextRole role = TextRole.Stat)
    {
        block.Inlines.Clear();
        foreach (var (text, isNumber) in Split(value))
        {
            var run = new Run { Text = text };
            if (!isNumber)
            {
                run.FontSize = UnitSize(role);
                run.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
                run.Foreground = Ui.Secondary;
            }
            block.Inlines.Add(run);
        }
        AutomationProperties.SetName(block, value);
    }

    /// <summary>The unit words' size beside a figure in <paramref name="role"/>: Hero's are Stat's size, Stat's Title3's.</summary>
    public static double UnitSize(TextRole role) => role switch // token-exempt: definition
    {
        TextRole.Hero => 28,
        TextRole.Stat => 16,
        _ => 14,
    };
}

/// <summary>
/// One of Home's stat tiles (round 9): a label in secondary Caption, the figure in <see cref="TextRole.Stat"/> (numbers
/// and units split, <see cref="FigureRuns"/>), one trend line in Caption, and an optional accessory under them (the
/// spending limit's bar), on a card 104 tall. <see cref="Value"/> and <see cref="Trend"/> change it in place.
/// </summary>
public sealed class StatTile : UserControl
{
    /// <summary>A stat tile's height (Home's row of four).</summary>
    public const double TileHeight = 104;

    private readonly TextBlock _value;
    private readonly TextBlock _trend = Ui.Text("", TextRole.Caption, Ui.Secondary);

    public StatTile(string label, string value, string? trend = null, UIElement? accessory = null, string? help = null)
    {
        var caption = Ui.Text(label, TextRole.Caption, Ui.Secondary);
        caption.MaxLines = 1;
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { caption } };
        if (help != null) head.Children.Add(new HelpTip(help, label));
        _value = FigureRuns.Text(value, TextRole.Stat);
        _trend.MaxLines = 1;
        _trend.TextTrimming = TextTrimming.CharacterEllipsis;
        Trend = trend;
        var stack = new StackPanel { Spacing = Space.XS, Children = { head, _value, _trend } };
        if (accessory != null) stack.Children.Add(accessory);
        var card = Card.Make(stack);
        card.Padding = new Thickness(Space.L);
        card.MinHeight = TileHeight;
        Content = card;
    }

    public string Value { set => FigureRuns.Fill(_value, value, TextRole.Stat); }

    public string? Trend
    {
        set
        {
            _trend.Text = value ?? "";
            _trend.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}

/// <summary>
/// One of Home's mode tiles (round 9): a 20 px glyph in its page's hue, the title in Headline on one line, the chord or
/// state in secondary Caption on up to two (round 9b: German and French captions were cut even at the widest window),
/// and a switch at the end with no On/Off text. The switch is the setting itself: the page sets
/// <see cref="Switch"/>'s IsOn and handles its Toggled as the setting's own row does. Clicking the rest of the tile calls
/// <c>open</c>, which lands on that row, as settings search does.
/// </summary>
public sealed class ModeTile : UserControl
{
    public const double RegularHeight = 72;
    public const double CompactHeight = 56;

    private readonly TextBlock _caption = Ui.Text("", TextRole.Caption, Ui.Secondary);

    /// <summary>The mode's switch (no On/Off text, its track at the tile's edge).</summary>
    public ToggleSwitch Switch { get; } = new() { OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };

    public ModeTile(string title, string caption, SettingsPage page, Action open, string? glyph = null, bool compact = false)
    {
        var icon = Ui.Icon(glyph ?? PageHue.Glyph(page), IconSize.Large, PageHue.Brush(page));
        icon.VerticalAlignment = VerticalAlignment.Center;
        var name = Ui.Text(title, TextRole.Headline);
        name.MaxLines = 1;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        _caption.MaxLines = 2;
        _caption.TextWrapping = TextWrapping.WrapWholeWords;
        _caption.TextTrimming = TextTrimming.CharacterEllipsis;
        Caption = caption;
        var body = new Button
        {
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = TileBody(icon, name),
        };
        body.Click += (_, _) => open();
        AutomationProperties.SetName(body, title);
        AutomationProperties.SetHelpText(body, page.Title());
        AutomationProperties.SetName(Switch, title);
        CardRow.AlignSwitchEdge(Switch);
        var grid = new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(Switch, 1);
        grid.Children.Add(body);
        grid.Children.Add(Switch);
        var card = Card.Make(grid);
        card.Padding = new Thickness(Space.L, 0, Space.L, 0);
        card.MinHeight = compact ? CompactHeight : RegularHeight;
        Content = card;
    }

    /// <summary>The chord or state under the title.</summary>
    public string Caption { set => _caption.Text = value; }

    /// <summary>
    /// The glyph, then the title over the caption in the width that's left (a Grid, not a horizontal StackPanel, which
    /// would give the caption all the width it asks for, so it never wrapped).
    /// </summary>
    private Grid TileBody(FontIcon icon, TextBlock name)
    {
        var words = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            // Off the card's edges when the caption takes two lines.
            Padding = new Thickness(0, Space.S, 0, Space.S),
            Children = { name, _caption },
        };
        Grid.SetColumn(words, 1);
        return new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { icon, words },
        };
    }
}

/// <summary>
/// Home's four modes (round 9 §4.2): their fixed words and the page each lands on. The chord captions ("Right Alt + Shift
/// → English") come from the hotkeys, so Home builds those; Live preview and Learn my style have fixed captions.
/// </summary>
public enum HomeMode { Translate, EditSelection, LivePreview, LearnStyle }

public static class HomeModes
{
    public static readonly HomeMode[] All = [HomeMode.Translate, HomeMode.EditSelection, HomeMode.LivePreview, HomeMode.LearnStyle];

    /// <summary>The row's title above the tiles.</summary>
    public static string SectionTitle => L("模式", "Modes");

    public static string Title(this HomeMode mode) => mode switch
    {
        HomeMode.Translate => L("翻译", "Translate"),
        HomeMode.EditSelection => L("编辑选中文字", "Edit selection"),
        HomeMode.LivePreview => L("实时预览", "Live preview"),
        _ => L("学习写作风格", "Learn my style"),
    };

    /// <summary>The caption of a mode whose caption isn't a chord; null for the chord ones.</summary>
    public static string? FixedCaption(this HomeMode mode) => mode switch
    {
        HomeMode.LivePreview => L("边说边显示", "While you speak"),
        HomeMode.LearnStyle => L("从你发出的文字中学习", "From what you send"),
        _ => null,
    };

    public static SettingsPage Page(this HomeMode mode) => mode switch
    {
        HomeMode.Translate or HomeMode.LearnStyle => SettingsPage.Style,
        HomeMode.EditSelection => SettingsPage.Shortcut,
        _ => SettingsPage.General,
    };

    public static string Glyph(this HomeMode mode) => mode switch
    {
        HomeMode.Translate => Glyphs.Translate,
        HomeMode.EditSelection => Glyphs.Edit,
        HomeMode.LivePreview => Glyphs.Message,
        _ => Glyphs.Wand,
    };
}

/// <summary>A large key's state: at rest, picked (a 2 px ink ring), or held down (the face sits on its lip).</summary>
public enum KeyCapState { Idle, Selected, Pressed }

/// <summary>
/// A large keyboard key (round 9): 72 × 64, <see cref="Radius.KeycapLarge"/>, the key's name in Title3 and, if given, a
/// second line in Caption (which side: "Right"); the face, hairline and lip of <see cref="KeyCaps"/>. The Shortcut page's
/// picker and the onboarding use it.
/// </summary>
public sealed class KeyCapLarge : UserControl
{
    public const double KeyWidth = 72;
    public const double KeyHeight = 64;

    private string _text = "";
    private string? _detail;
    private KeyCapState _state;

    public KeyCapLarge(string text, string? detail = null, KeyCapState state = KeyCapState.Idle)
    {
        _text = text;
        _detail = detail;
        _state = state;
        Loaded += (_, _) => Render();
        ActualThemeChanged += (_, _) => Render();
        Render();
    }

    public KeyCapState State { get => _state; set { _state = value; Render(); } }
    public string Text { get => _text; set { _text = value; Render(); } }
    public string? Detail { get => _detail; set { _detail = value; Render(); } }

    private void Render()
    {
        var theme = Brand.ThemeOf(this);
        var highContrast = Brand.HighContrast;
        var pressed = _state == KeyCapState.Pressed;
        var name = Ui.Text(_text, TextRole.Title3);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.MaxLines = 1;
        var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (_detail != null)
        {
            var detail = Ui.Text(_detail, TextRole.Caption, Ui.Secondary);
            detail.HorizontalAlignment = HorizontalAlignment.Center;
            lines.Children.Add(detail);
        }
        var face = new Border
        {
            Width = KeyWidth,
            Height = KeyHeight,
            CornerRadius = new CornerRadius(Radius.KeycapLarge),
            Background = highContrast ? Palette.Theme("ControlFillColorDefaultBrush") : Brand.Brush(KeyCapColors.Face, theme),
            BorderBrush = highContrast ? Palette.Theme("ControlStrongStrokeColorDefaultBrush") : KeyCapColors.Brush(KeyCapColors.Border, theme),
            BorderThickness = new Thickness(1),
            Child = lines,
        };
        // The lip: the key's own shape 2 px lower; held down, the face drops onto it.
        var key = new Border
        {
            CornerRadius = new CornerRadius(Radius.KeycapLarge),
            Padding = new Thickness(0, pressed ? 2 : 0, 0, pressed ? 0 : 2),
            Background = highContrast || pressed ? null : KeyCapColors.Brush(KeyCapColors.Lip, theme),
            Child = face,
        };
        Content = new Border
        {
            Padding = new Thickness(Space.XS),
            CornerRadius = new CornerRadius(Radius.KeycapLarge + Space.XS),
            BorderThickness = new Thickness(_state == KeyCapState.Selected ? 2 : 0),
            BorderBrush = Brand.InkBrush,
            Child = key,
        };
        AutomationProperties.SetName(this, _detail == null ? _text : $"{_text}, {_detail}");
    }
}

/// <summary>A chord: small key caps joined by "+", then an arrow and what it does, if given ("Right Alt + Shift → English").</summary>
public sealed class Chord : UserControl
{
    public Chord(IReadOnlyList<string> keys, string? result = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS };
        for (var i = 0; i < keys.Count; i++)
        {
            if (i > 0)
            {
                var plus = Ui.Text("+", TextRole.Caption, Ui.Secondary);
                plus.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(plus);
            }
            row.Children.Add(new KeyCaps { Caps = [keys[i]], VerticalAlignment = VerticalAlignment.Center });
        }
        if (result != null)
        {
            var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Secondary);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(arrow);
            var text = Ui.Text(result, TextRole.Caption, Ui.Secondary);
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
        }
        AutomationProperties.SetName(this, string.Join(" + ", keys) + (result == null ? "" : $", {result}"));
        Content = row;
    }
}

/// <summary>
/// A letter tile for something with no icon of its own (a provider, an app without one): its first letter or two on a hue
/// from the eight monogram hues (<see cref="Hue.Monograms"/>), picked by <see cref="Hue(string)"/> from a stable id so a
/// provider keeps its colour; or, with no hue, the neutral <see cref="Brand.Tile"/> fill with the letter in the secondary
/// text colour (the look rows had before round 9). Narrator skips it: the name is beside it.
/// </summary>
public static class Monogram
{
    public static Border Make(string letters, uint? hue = null, double size = CardRow.GlyphSide)
    {
        var letter = new TextBlock
        {
            Text = letters,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        Ui.StyleFont(letter, TextRole.Headline);
        // Two letters at the one-letter scale touched the tile's edges ("Gm", "Qw"): smaller, as on macOS.
        var twoLetters = new System.Globalization.StringInfo(letters).LengthInTextElements > 1;
        letter.FontSize = Math.Round(size * (twoLetters ? 0.46 : 0.62)); // token-exempt: icon (a monogram's letters scale with its tile)
        letter.MaxLines = 1;
        var tile = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size >= HueTile.MastheadSide ? Radius.Group : Radius.Tile),
            Child = letter,
        };
        if (hue is { } rgb && !Brand.HighContrast)
        {
            tile.Background = new SolidColorBrush(Brand.Rgb(rgb));
            letter.Foreground = new SolidColorBrush(Colors.White);
        }
        else
        {
            letter.Foreground = Ui.Secondary;
            // The neutral fill follows the theme, as a chip's does.
            tile.Loaded += (_, _) => tile.Background = Brand.TileBrush(Brand.ThemeOf(tile));
            tile.ActualThemeChanged += (_, _) => tile.Background = Brand.TileBrush(Brand.ThemeOf(tile));
        }
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    /// <summary>One of the eight monogram hues for <paramref name="id"/>, the same on every launch and both platforms (FNV-1a over its UTF-8).</summary>
    public static uint Hue(string id)
    {
        var hash = 2166136261u;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(id))
        {
            hash ^= b;
            hash = unchecked(hash * 16777619u);
        }
        var hues = OpenTypeless.UI.Hue.Monograms;
        return hues[(int)(hash % (uint)hues.Length)];
    }

    /// <summary>
    /// The first character of each of the name's first <paramref name="count"/> words, as whole graphemes (an accented
    /// letter, a CJK character, a surrogate pair), upper-cased where that stays one character; "?" for an empty name.
    /// </summary>
    public static string Letters(string name, int count = 1)
    {
        var words = name.Split([' ', '\t', '\n', '-', '_'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        var letters = "";
        foreach (var word in words.Take(Math.Max(1, count)))
        {
            var first = StringInfo.GetNextTextElement(word);
            var upper = first.ToUpperInvariant();
            letters += new StringInfo(upper).LengthInTextElements == 1 ? upper : first;
        }
        return letters;
    }
}

/// <summary>
/// A small capsule of facts beside a title (round 9): 22 tall, the neutral <see cref="Brand.Tile"/> fill, Caption in the
/// secondary text colour, an optional glyph before it. A state belongs in the glyph's colour, not the chip's.
/// </summary>
public sealed class MetaChip : UserControl
{
    public const double ChipHeight = 22;

    private readonly TextBlock _text = Ui.Text("", TextRole.Caption, Ui.Secondary);
    private readonly FontIcon _icon = Ui.Icon("", IconSize.Small, Ui.Secondary);

    public MetaChip(string text, string? glyph = null, Brush? glyphBrush = null)
    {
        _text.MaxLines = 1;
        _text.VerticalAlignment = VerticalAlignment.Center;
        _icon.VerticalAlignment = VerticalAlignment.Center;
        Text = text;
        SetGlyph(glyph, glyphBrush);
        var chip = new Border
        {
            Height = ChipHeight,
            CornerRadius = new CornerRadius(ChipHeight / 2),
            Padding = new Thickness(Space.S, 0, Space.S, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { _icon, _text } },
        };
        chip.Loaded += (_, _) => chip.Background = Brand.TileBrush(Brand.ThemeOf(chip));
        chip.ActualThemeChanged += (_, _) => chip.Background = Brand.TileBrush(Brand.ThemeOf(chip));
        Content = chip;
    }

    public string Text
    {
        get => _text.Text;
        set { _text.Text = value; AutomationProperties.SetName(this, value); }
    }

    public void SetGlyph(string? glyph, Brush? brush = null)
    {
        _icon.Visibility = glyph == null ? Visibility.Collapsed : Visibility.Visible;
        if (glyph != null) Ui.SetGlyph(_icon, glyph);
        _icon.Foreground = brush ?? Ui.Secondary;
    }

    /// <summary>The status chip's words when dictation is ready: "Ready · Right Alt".</summary>
    public static string ReadyText(string key) => L($"就绪 · {key}", $"Ready · {key}");
    /// <summary>The status chip's words when something blocks dictation.</summary>
    public static string NeedsSetupText => L("需要设置", "Needs setup");
}

/// <summary>
/// A bar of actions floating over a page's bottom edge (round 9: History's selection, Scratchpad's actions): a
/// <see cref="CommandBar"/> on in-app acrylic with the flyouts' stroke, raised by a <see cref="ThemeShadow"/>, as macOS
/// floats Liquid Glass buttons.
/// </summary>
public static class FloatingActionBar
{
    public static Border Make(IEnumerable<ICommandBarElement> commands)
    {
        var bar = new CommandBar
        {
            DefaultLabelPosition = CommandBarDefaultLabelPosition.Right,
            IsDynamicOverflowEnabled = false,
            OverflowButtonVisibility = CommandBarOverflowButtonVisibility.Collapsed,
            Background = new SolidColorBrush(Colors.Transparent),
        };
        foreach (var command in commands) bar.PrimaryCommands.Add(command);
        var border = new Border
        {
            Padding = new Thickness(Space.XS),
            CornerRadius = new CornerRadius(Radius.Group),
            Background = Palette.Resource<Brush>("AcrylicInAppFillColorDefaultBrush", Palette.Theme("CardBackgroundFillColorDefaultBrush")),
            BorderBrush = Palette.Resource<Brush>("SurfaceStrokeColorFlyoutBrush", Palette.Theme("CardStrokeColorDefaultBrush")),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = bar,
        };
        border.Shadow = new ThemeShadow();
        border.Translation = new System.Numerics.Vector3(0, 0, 16);
        return border;
    }

    /// <summary>
    /// A button of the bar drawn as a command bar's: no fill or border until the pointer is over it, so the bar's acrylic
    /// is the one frame (round 9b judge: bordered buttons in a bordered bar). Off, it fades to 40 % and keeps no box.
    /// </summary>
    public static void Quiet(Control button)
    {
        var transparent = new SolidColorBrush(Colors.Transparent);
        button.Background = transparent;
        button.BorderBrush = transparent;
        button.Resources["ButtonBackgroundDisabled"] = transparent;
        button.Resources["ButtonBorderBrushDisabled"] = transparent;
        button.Opacity = button.IsEnabled ? 1 : 0.4;
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.4;
    }
}

/// <summary>
/// The first-run steps (round 9 §4.2): their titles, the same on both platforms (Windows asks for keyboard &amp; paste
/// where macOS asks for Accessibility).
/// </summary>
public enum SetupStep { ApiKey, Microphone, Accessibility, FirstDictation }

public static class SetupSteps
{
    public static string Title(this SetupStep step) => step switch
    {
        SetupStep.ApiKey => L("添加 API Key", "Add an API key"),
        SetupStep.Microphone => L("允许使用麦克风", "Allow the microphone"),
        SetupStep.Accessibility => L("允许键盘与粘贴", "Allow keyboard & paste"),
        _ => L("试一次听写", "Try your first dictation"),
    };

    /// <summary>The step's button: Fix for the key (landing on Providers), Grant… for a permission, none for the try step.</summary>
    public static string? ActionTitle(this SetupStep step) => step switch
    {
        SetupStep.ApiKey => L("设置", "Fix"),
        SetupStep.Microphone or SetupStep.Accessibility => L("授权…", "Grant…"),
        _ => null,
    };
}

/// <summary>
/// Home's first-run checklist (round 9): "Get started" with "1 of 4" and a 20 px progress ring, then a row of 32 per
/// step: a 16 px mark (an ink check when done, a warning dot when it blocks dictation, an empty ring otherwise), the
/// title, and its button. The items are the existing setup issues plus the try step; Home builds them.
/// </summary>
public sealed class SetupChecklist : UserControl
{
    public enum StepState { Done, Blocking, Todo }

    public sealed record Item(string Id, string Title, StepState State, string? ActionTitle = null, Action? Action = null);

    public const double RowHeight = 32;
    public const double RingSide = 20;

    public SetupChecklist(IReadOnlyList<Item> items)
    {
        var done = items.Count(i => i.State == StepState.Done);
        var title = Ui.Text(L("开始使用", "Get started"), TextRole.Headline);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var count = Ui.Text(ProgressText(done, items.Count), TextRole.Caption, Ui.Secondary);
        count.VerticalAlignment = VerticalAlignment.Center;
        var ring = new ProgressRing
        {
            IsActive = true,
            IsIndeterminate = false,
            Minimum = 0,
            Maximum = Math.Max(1, items.Count),
            Value = done,
            Width = RingSide,
            Height = RingSide,
            Foreground = Brand.InkBrush,
        };
        AutomationProperties.SetAccessibilityView(ring, AccessibilityView.Raw);
        var head = new Grid
        {
            ColumnSpacing = Space.S,
            Margin = new Thickness(0, 0, 0, Space.XS),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(count, 1);
        Grid.SetColumn(ring, 2);
        head.Children.Add(title);
        head.Children.Add(count);
        head.Children.Add(ring);
        var stack = new StackPanel { Children = { head } };
        foreach (var item in items) stack.Children.Add(Row(item));
        Content = stack;
    }

    /// <summary>"1 of 4".</summary>
    public static string ProgressText(int done, int total) => L($"{done}/{total}", $"{done} of {total}");

    private static Grid Row(Item item)
    {
        var mark = Mark(item.State);
        var title = Ui.Text(item.Title, TextRole.Body, item.State == StepState.Done ? Ui.Secondary : Ui.Primary);
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid
        {
            MinHeight = RowHeight,
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(title, 1);
        row.Children.Add(mark);
        row.Children.Add(title);
        if (item.State != StepState.Done && item.ActionTitle is { } label && item.Action is { } action)
        {
            var button = new Button { Content = label, VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, _) => action();
            AutomationProperties.SetName(button, $"{label}, {item.Title}");
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }
        return row;
    }

    private static FrameworkElement Mark(StepState state)
    {
        FrameworkElement mark;
        switch (state)
        {
            case StepState.Done:
                mark = Ui.Icon(Glyphs.Completed, IconSize.Medium, Brand.InkBrush, filled: true);
                AutomationProperties.SetName(mark, L("已完成", "Done"));
                break;
            case StepState.Blocking:
                mark = new Ellipse { Width = Space.S, Height = Space.S, Fill = Brand.WarningBrush };
                ToolTipService.SetToolTip(mark, L("听写需要它", "Needed for dictation"));
                AutomationProperties.SetName(mark, L("听写需要它", "Needed for dictation"));
                break;
            default:
                mark = new Ellipse { Width = IconSize.Medium, Height = IconSize.Medium, Stroke = Ui.Tertiary, StrokeThickness = 1.5 };
                break;
        }
        return new Grid
        {
            Width = IconSize.Medium,
            Height = IconSize.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { mark },
        };
    }
}

/// <summary>Where the dictation capsule sits, as <see cref="PicturePicker"/> draws it: the capsule picker's three pictures.</summary>
public enum CapsulePicture { Bottom, Top, NearText }

public static class CapsulePictures
{
    public static string Title(this CapsulePicture picture) => picture switch
    {
        CapsulePicture.Bottom => L("底部", "Bottom"),
        CapsulePicture.Top => L("顶部", "Top"),
        _ => L("文字旁", "Near the text"),
    };
}

/// <summary>
/// A radio group of small drawn pictures, each with its name under it (round 9: where the capsule sits): a
/// <see cref="RadioButtons"/> group of radio buttons re-templated to their content, so the arrow keys move the choice and
/// Narrator hears "Bottom, selected, 1 of 3". The picked one has a 2 px ink ring.
/// </summary>
public sealed class PicturePicker : UserControl
{
    public const double PictureWidth = 88;
    public const double PictureHeight = 56;

    private readonly RadioButtons _group = new();
    private readonly List<(Border Ring, TextBlock Label)> _looks = [];

    /// <summary>The index of the picked picture, as the user picks it.</summary>
    public event EventHandler<int>? Picked;

    public PicturePicker(IReadOnlyList<CapsulePicture> pictures, int selected, string name, IReadOnlyList<string>? titles = null)
    {
        _group.MaxColumns = Math.Max(1, pictures.Count);
        _group.Resources["RadioButtonsTopHeaderMargin"] = new Thickness(0);
        for (var i = 0; i < pictures.Count; i++)
        {
            var title = titles != null && i < titles.Count ? titles[i] : pictures[i].Title();
            var ring = new Border
            {
                Padding = new Thickness(Space.XS),
                CornerRadius = new CornerRadius(Radius.Control + Space.XS),
                BorderBrush = Brand.InkBrush,
                Child = Picture(pictures[i]),
            };
            var label = Ui.Text(title, TextRole.Caption);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            _looks.Add((ring, label));
            var button = new RadioButton
            {
                Template = BareTemplate(),
                MinWidth = 0,
                Padding = new Thickness(0),
                Content = new StackPanel { Spacing = Space.XS, Children = { ring, label } },
            };
            AutomationProperties.SetName(button, title);
            AutomationProperties.SetPositionInSet(button, i + 1);
            AutomationProperties.SetSizeOfSet(button, pictures.Count);
            _group.Items.Add(button);
        }
        _group.SelectedIndex = selected;
        AutomationProperties.SetName(_group, name);
        _group.SelectionChanged += (_, _) =>
        {
            Show();
            if (_group.SelectedIndex >= 0) Picked?.Invoke(this, _group.SelectedIndex);
        };
        Show();
        Content = _group;
    }

    public int SelectedIndex
    {
        get => _group.SelectedIndex;
        set { _group.SelectedIndex = value; Show(); }
    }

    private void Show()
    {
        for (var i = 0; i < _looks.Count; i++)
        {
            var picked = i == _group.SelectedIndex;
            _looks[i].Ring.BorderThickness = new Thickness(picked ? 2 : 0);
            _looks[i].Ring.Padding = new Thickness(picked ? 2 : Space.XS);
            _looks[i].Label.Foreground = picked ? Ui.Primary : Ui.Secondary;
        }
    }

    /// <summary>A screen in miniature: a few lines of text and the capsule where the picture puts it.</summary>
    private static FrameworkElement Picture(CapsulePicture picture)
    {
        var lines = new StackPanel { Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Space.S, 0, Space.S, 0) };
        lines.Children.Add(Line(52));
        lines.Children.Add(Line(40));
        var last = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { Line(28) } };
        if (picture == CapsulePicture.NearText) last.Children.Add(Capsule());
        lines.Children.Add(last);
        var grid = new Grid { Width = PictureWidth, Height = PictureHeight, Children = { lines } };
        if (picture != CapsulePicture.NearText)
        {
            var capsule = Capsule();
            capsule.HorizontalAlignment = HorizontalAlignment.Center;
            capsule.VerticalAlignment = picture == CapsulePicture.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            capsule.Margin = new Thickness(0, Space.XS, 0, Space.XS);
            grid.Children.Add(capsule);
        }
        var screen = new Border
        {
            CornerRadius = new CornerRadius(Radius.Control),
            Background = Palette.Theme("ControlFillColorSecondaryBrush"),
            BorderBrush = Palette.Theme("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
        AutomationProperties.SetAccessibilityView(screen, AccessibilityView.Raw);
        return screen;
    }

    private static Rectangle Line(double width)
    {
        var line = new Rectangle { Width = width, Height = 4, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left };
        line.Loaded += (_, _) => line.Fill = Brand.TileBrush(Brand.ThemeOf(line));
        return line;
    }

    private static Rectangle Capsule() =>
        new() { Width = 24, Height = 8, RadiusX = 4, RadiusY = 4, Fill = HudColors.Brush(HudColors.Fill) };

    private static ControlTemplate BareTemplate() => (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"RadioButton\">" +
        "<ContentPresenter Content=\"{TemplateBinding Content}\" Background=\"Transparent\"/>" +
        "</ControlTemplate>");
}

/// <summary>
/// Short words the round 9 pages share, so both platforms say the same (docs/evolution/research/design-direction-round9.md
/// §5.5). Each later order uses the ones its pages show.
/// </summary>
public static class UiLines
{
    /// <summary>Models' pipeline: where it starts and where it ends.</summary>
    public static string PipelineVoice => L("语音", "Voice");
    public static string PipelineCursor => L("你的光标", "Your cursor");
    /// <summary>Providers.</summary>
    public static string AddProvider => L("添加服务商", "Add a provider");
    public static string Failing => L("连接失败", "Failing");
    public static string ConnectedCount(string count) => L($"已连接 {count} 个", $"{count} connected");
    /// <summary>General's About card.</summary>
    public static string OpenSourceLicence => L("开源 · MIT 许可", "Open source · MIT licence");
    /// <summary>Home's first run, under the hotkey line.</summary>
    public static string FirstRunLine => L("松开，整理好的文字就出现在光标处。", "Let go, and clean text appears at your cursor.");
    /// <summary>Vocabulary's empty state.</summary>
    public static string VocabularyEmpty => L("添加人名、产品名、行话", "Add names, products, jargon");
    /// <summary>The onboarding's chips (with "Hold to talk", which exists).</summary>
    public static string AiCleanUp => L("AI 整理", "AI clean-up");
    public static string OpenSourceShort => L("开源 · MIT", "Open source · MIT");
    /// <summary>The clean-up strength samples: what was said, then Light, Standard and Polished, each a step further.</summary>
    public static string StrengthSampleRaw => L("嗯那个我觉得我们，呃，周五发吧", "um so I think we should, uh, ship it Friday");
    public static string StrengthSampleLight => L("那个我觉得我们周五发吧。", "So I think we should ship it Friday.");
    public static string StrengthSampleStandard => L("我觉得我们周五发吧。", "I think we should ship it Friday.");
    public static string StrengthSamplePolished => L("我觉得我们可以周五发布。", "I think we should ship it on Friday.");
}
