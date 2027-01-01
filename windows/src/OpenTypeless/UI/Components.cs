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
// The round 9 ("Ember Stage") building blocks, docs/evolution/research/design-direction-round9.md §5.2: the page hues,
// the feature card (Card.Feature, in DesignSystem.cs), stat and mode tiles, the large key cap and a chord, monograms, the
// meta chip, the floating action bar and the setup checklist. macOS
// has the same names in macos/Sources/OpenTypeless/Components.swift. They take every colour, size and space from
// DesignSystem.cs; the words the round 9 pages share are here too (HomeMode, SetupStep, UiLines), so both platforms say
// the same thing.

/// <summary>
/// The page hues (<see cref="Hue"/>): one colour per settings page, the same in Light and Dark mode. They mark the
/// navigation and Home's mode tiles (as a glyph tint), nowhere else; amber, crimson and the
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
        SettingsPage.Modes => Hue.Shortcut,
        SettingsPage.Recording => Hue.Recording,
        // Words keeps the old Vocabulary & Style's teal and its dictionary; Style takes the green Providers had, and AI
        // providers the blue of Models (WO-100).
        SettingsPage.Words => Hue.Style,
        SettingsPage.You => Hue.Providers,
        SettingsPage.Apps => Hue.Apps,
        SettingsPage.AI => Hue.Models,
        _ => Hue.General,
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
        SettingsPage.Modes => Glyphs.Keyboard,
        SettingsPage.Recording => Glyphs.Microphone,
        SettingsPage.Words => Glyphs.Dictionary,
        SettingsPage.You => Glyphs.Font,
        SettingsPage.Apps => Glyphs.AllApps,
        SettingsPage.AI => Glyphs.Component,
        _ => Glyphs.Settings,
    };

    /// <summary>
    /// The page's one-line description: what Narrator reads with its title (<see cref="PageBase"/>; round 9's masthead
    /// line). Empty for Home and History, whose heads say it themselves.
    /// </summary>
    public static string Subtitle(SettingsPage page) => page switch
    {
        SettingsPage.Modes => L("按住一个键说话；再加几个键，就能提问、翻译或用语音编辑。", "Hold a key to talk. Add keys to ask, translate or edit by voice."),
        SettingsPage.Recording => L("听写需要的权限、麦克风，以及文字怎么插入", "What dictation needs, the microphone, and how text goes in"),
        SettingsPage.Words => L("要拼对的名字、学到的词和快捷短语", "Names to spell right, words it learned, and snippets"),
        SettingsPage.You => L("整理时怎么写你的文字", "How clean-up writes your text"),
        SettingsPage.Apps => L("给不同应用设置不同的整理方式和排版", "Different clean-up and layout for the apps you dictate into"),
        SettingsPage.AI => L("用哪些模型把语音变成文字、再整理，用你自己的 API Key", "The models that turn speech into text and clean it up, with your own API keys"),
        SettingsPage.General => L("应用本身：语言、启动、设置文件和更新", "The app itself: language, startup, settings file and updates"),
        _ => "",
    };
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
        TextRole.Hero => 20,
        TextRole.Stat => 16,
        TextRole.Title2 => 12, // a figure's row beside Home's activity (4.0)
        _ => 14,
    };
}

/// <summary>
/// The modes that come with the app (WO-98: the product's verbs as one family, Dictate and Ask included), and Live preview,
/// which the panel switches among them: their names, their pictures and where each lands. Their keys come from the hotkeys,
/// so Home and the panel say those. As macOS' <c>HomeMode</c>.
/// </summary>
public enum HomeMode { Dictate, Ask, EditSelection, Translate, LivePreview }

public static class HomeModes
{
    public static readonly HomeMode[] All = [HomeMode.Dictate, HomeMode.Ask, HomeMode.EditSelection, HomeMode.Translate, HomeMode.LivePreview];

    /// <summary>What the family is called: Home's strip, and the section in Modes.</summary>
    public static string SectionTitle => L("模式", "Modes");

    /// <summary>What a mode without a key says in its place: a click then opens its page, which sets one.</summary>
    public static string SetAKey => L("设置按键", "Set a key");

    public static string Title(this HomeMode mode) => mode switch
    {
        HomeMode.Dictate => L("听写", "Dictate"),
        HomeMode.Ask => L("提问", "Ask"),
        HomeMode.Translate => L("翻译", "Translate"),
        HomeMode.EditSelection => L("编辑选中文字", "Edit selection"),
        _ => L("实时预览", "Live preview"),
    };

    /// <summary>The caption of a mode whose caption isn't a key or chord; null for those.</summary>
    public static string? FixedCaption(this HomeMode mode) => mode switch
    {
        HomeMode.LivePreview => L("边说边显示", "While you speak"),
        _ => null,
    };

    public static SettingsPage Page(this HomeMode mode) => mode switch
    {
        // Modes are one family on Modes (WO-100); Live preview is how the capsule looks while recording (WO-169).
        HomeMode.LivePreview => SettingsPage.Recording,
        _ => SettingsPage.Modes,
    };

    public static string Glyph(this HomeMode mode) => mode switch
    {
        HomeMode.Dictate => Glyphs.Microphone,
        HomeMode.Ask => Glyphs.Help,
        HomeMode.Translate => Glyphs.Translate,
        HomeMode.EditSelection => Glyphs.Edit,
        _ => Glyphs.Message,
    };

    /// <summary>The picture of one of the speaker's own modes in Home's strip (4.0).</summary>
    public static string Glyph(TypelessCore.CustomMode mode) => Glyphs.Compose;

    /// <summary>
    /// Where a mode's tile lands (the settings index's titles): on the mode's own page in Modes (WO-194), whose
    /// section is the name the tile shows; Live preview's is a row in Recording &amp; text's While recording (WO-169).
    /// </summary>
    public static SettingsAnchor Anchor(this HomeMode mode) => mode switch
    {
        HomeMode.LivePreview => new SettingsAnchor(SettingsPage.Recording, L("录音时", "While recording"), mode.Title()),
        _ => new SettingsAnchor(SettingsPage.Modes, mode.Title()),
    };
}

/// <summary>A large key's state: at rest, picked (a 2 px ink ring), or held down (the face sits on its lip).</summary>
public enum KeyCapState { Idle, Selected, Pressed }

/// <summary>
/// A large keyboard key (round 9): 72 × 64, <see cref="Radius.KeycapLarge"/>, the key's name in Title3 and, if given, a
/// second line in Caption (which side: "Right"); the face, hairline and lip of <see cref="KeyCaps"/>. The Shortcut page's
/// picker uses it, and <see cref="LargeKey"/>.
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
            // The hairline lies on the face, not on the lip (KeyCaps).
            BackgroundSizing = highContrast ? BackgroundSizing.InnerBorderEdge : BackgroundSizing.OuterBorderEdge,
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

/// <summary>
/// The dictation shortcut as one <see cref="KeyCapLarge"/> (<see cref="Onboarding.LargeKey"/>). Held, the key sits down on
/// its lip inside an amber ring on the stage's amber: the voice colour, as the capsule shows it while recording. Tapped
/// ("pressed once"), the key stays up inside a 2-px ink ring at 30 %. The same key as macOS' <c>LargeKey</c>.
/// The onboarding shows it, and a page that says how to dictate.
/// </summary>
internal sealed class LargeKey : UserControl
{
    /// <summary>
    /// How far the ring and the room round the key reach past its face on every side: a negative margin of this much puts
    /// the face itself on an edge that text stands on.
    /// </summary>
    public const double Outset = Space.XS + 2;

    private readonly KeyCapLarge _key;
    private readonly Border _ring;
    private bool _held;
    private bool _tapped;

    public LargeKey(IReadOnlyList<string> caps)
    {
        var face = Ui.Text("", TextRole.Title3);
        var (text, detail) = Onboarding.LargeKey(caps, label => TextFit.Width(face, label));
        _key = new KeyCapLarge(text, detail);
        _ring = new Border
        {
            CornerRadius = new CornerRadius(Radius.KeycapLarge + Space.XS),
            BorderThickness = new Thickness(2),
            Child = _key,
        };
        Content = _ring;
        IsTabStop = false;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, string.Join(" ", caps));
        // The stage's amber is the theme's: drawn again once the key knows its theme, and when it changes.
        Loaded += (_, _) => Render();
        ActualThemeChanged += (_, _) => Render();
        Render();
    }

    public bool Held
    {
        get => _held;
        set
        {
            if (_held == value) return;
            _held = value;
            Render();
        }
    }

    public bool Tapped
    {
        get => _tapped;
        set
        {
            if (_tapped == value) return;
            _tapped = value;
            Render();
        }
    }

    private void Render()
    {
        _key.State = _held ? KeyCapState.Pressed : KeyCapState.Idle;
        _ring.BorderBrush = _held ? Brand.VoiceFillBrush
            : _tapped ? (Brand.HighContrast ? Ui.Primary : Brand.Brush(Brand.Ink, Brand.ThemeOf(this), 0.3))
            : new SolidColorBrush(Colors.Transparent);
        _ring.Background = _held && !Brand.HighContrast ? Brand.StageTintBrush(Brand.ThemeOf(this)) : null;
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
            CornerRadius = new CornerRadius(Radius.Tile),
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

    /// <summary>The foot's words (the sidebar's, WO-217) when dictation is ready: "Ready · Right Alt".</summary>
    public static string ReadyText(string key) => L($"就绪 · {key}", $"Ready · {key}");
    /// <summary>The foot's words (the sidebar's, WO-217) when something blocks dictation.</summary>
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
/// title (on up to two lines), and its button. The items are the existing setup issues plus the try step; Home builds them.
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
        // Its track (WO-97), as macOS draws it: a second ring, full, in the tile's subtle colour under the value, so
        // "2 of 4" sits beside a ring half done, not a half-arc that looks clipped.
        var track = new ProgressRing
        {
            IsActive = true,
            IsIndeterminate = false,
            Minimum = 0,
            Maximum = 1,
            Value = 1,
            Width = RingSide,
            Height = RingSide,
        };
        track.Loaded += (_, _) => track.Foreground = Brand.TileBrush(Brand.ThemeOf(track));
        track.ActualThemeChanged += (_, _) => track.Foreground = Brand.TileBrush(Brand.ThemeOf(track));
        AutomationProperties.SetAccessibilityView(track, AccessibilityView.Raw);
        var rings = new Grid { Width = RingSide, Height = RingSide, VerticalAlignment = VerticalAlignment.Center, Children = { track, ring } };
        var head = new Grid
        {
            ColumnSpacing = Space.S,
            Margin = new Thickness(0, 0, 0, Space.S),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(count, 1);
        Grid.SetColumn(rings, 2);
        head.Children.Add(title);
        head.Children.Add(count);
        head.Children.Add(rings);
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
        // Two lines (WO-63): "Aucune clé API pour OpenRouter" was cut at every size.
        title.MaxLines = 2;
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Margin = new Thickness(0, Space.XS, 0, Space.XS);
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
            Sheet.Shape(button);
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
                mark = new Ellipse { Width = Space.S, Height = Space.S, Fill = Brand.WarningFillBrush };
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

/// <summary>
/// Short words the round 9 pages share, so both platforms say the same (docs/evolution/research/design-direction-round9.md
/// §5.5). Each later order uses the ones its pages show.
/// </summary>
public static class UiLines
{
    /// <summary>Providers.</summary>
    public static string Failing => L("连接失败", "Failing");
    /// <summary>General's About card.</summary>
    public static string OpenSourceLicence => L("开源 · MIT 许可", "Open source · MIT licence");
    /// <summary>Home's first run, under the hotkey line.</summary>
    public static string FirstRunLine => L("松开，整理好的文字就出现在光标处。", "Let go, and clean text appears at your cursor.");
    /// <summary>The onboarding's chips (with "Hold to talk", which exists).</summary>
    public static string AiCleanUp => L("AI 整理", "AI clean-up");
    /// <summary>Where the strength is set, for the tooltip of AI providers' Strength row and Style's.</summary>
    public static string StrengthHome => L("在「模式」里设置", "Set in Modes");
    public static string StrengthTitle => L("整理强度", "Clean-up strength");
    /// <summary>The strength's one home (WO-194): Dictate's page.</summary>
    public static SettingsAnchor StrengthAnchor => new(SettingsPage.Modes, HomeMode.Dictate.Title(), StrengthTitle);
    public static string OpenSourceShort => L("开源 · MIT", "Open source · MIT");
    /// <summary>The clean-up strength samples: what was said, then Light, Standard and Polished, each a step further.</summary>
    public static string StrengthSampleRaw => L("嗯那个我觉得我们，呃，周五发吧", "um so I think we should, uh, ship it Friday");
    public static string StrengthSampleLight => L("那个我觉得我们周五发吧。", "So I think we should ship it Friday.");
    public static string StrengthSampleStandard => L("我觉得我们周五发吧。", "I think we should ship it Friday.");
    public static string StrengthSamplePolished => L("我觉得我们可以周五发布。", "I think we should ship it on Friday.");
    /// <summary>What a trial starts with while there's no dictation to try (WO-201: another sentence than the strengths', which stands on the same page).</summary>
    public static string TrialSampleRaw => L("嗯那个你能不能，呃，午饭前把幻灯片发我", "um could you, uh, send me the slides before lunch");
}

/// <summary>
/// What a clean-up strength does, for AI providers' Strength row and Dictate's page
/// alike: a line, the "?" that explains every strength, and one fixed sentence (round 9 §4.9, "settings that
/// teach") as said, the words the strength drops struck through, and as it goes in, finished (WO-180). The sentences are
/// fixed pairs (<see cref="UiLines"/>), not a model's output. As macOS's <c>StrengthText</c>.
/// </summary>
public static class StrengthText
{
    /// <summary>What the clean-up does at <paramref name="strength"/>, in a line.</summary>
    public static string Line(TypelessCore.PolishStrength strength) => strength switch
    {
        TypelessCore.PolishStrength.Off => L("按识别结果直接插入", "Text goes in as recognised"),
        TypelessCore.PolishStrength.Light => L("只修标点、口头禅和明确的口误", "Only punctuation, fillers and clear slips"),
        TypelessCore.PolishStrength.Polished => L("把口语顺成书面文字，意思不变", "Smooths speech into written prose, same meaning"),
        _ => L("去掉口头禅和自我修正，自动分段、整理成列表", "Removes fillers and false starts, adds paragraphs and lists"),
    };

    public static string Help =>
        L("轻度：改标点和大小写，去掉口头禅、结巴和明确的自我修正，修正有把握的识别错误，其余照你说的。标准：还会处理没说「不对」的改口和说话时的赘词，补好因此断开的句子，分段、整理成列表。润色：还会把啰嗦的口语改得简洁通顺、修正语法，读起来像写的一样；意思、事实、数字和名字不变，也不添内容。在「应用」页可以给某个应用单独设置。",
          "Light: punctuation and capitalisation, fillers, stutters and explicit self-corrections, and recognition errors it's sure of; the rest as you said it. Standard: also corrections without a “no wait” and verbal padding, mends what that leaves broken, and adds paragraphs and lists. Polished: also tightens wordy speech and fixes grammar so it reads as written, keeping your meaning and every fact, number and name, and adding nothing. Apps can have their own on the Apps page.");

    /// <summary>The sample sentence as it goes in at <paramref name="strength"/>.</summary>
    public static string Result(TypelessCore.PolishStrength strength) => strength switch
    {
        TypelessCore.PolishStrength.Off => UiLines.StrengthSampleRaw,
        TypelessCore.PolishStrength.Standard => UiLines.StrengthSampleStandard,
        TypelessCore.PolishStrength.Polished => UiLines.StrengthSamplePolished,
        _ => UiLines.StrengthSampleLight,
    };

    /// <summary>
    /// Puts the sentence as said into <paramref name="text"/>, the words <paramref name="strength"/> drops struck through in
    /// the secondary colour (WO-180, Style's Before line, <see cref="TypelessCore.CleanupDiff.StruckRuns"/>); Off drops none.
    /// The strikes are visual only: Narrator reads the whole sentence.
    /// </summary>
    public static void Before(TextBlock text, TypelessCore.PolishStrength strength)
    {
        text.Inlines.Clear();
        foreach (var (part, isStruck) in TypelessCore.CleanupDiff.StruckRuns(UiLines.StrengthSampleRaw, Result(strength)))
        {
            var run = new Microsoft.UI.Xaml.Documents.Run { Text = part };
            if (isStruck)
            {
                run.Foreground = Ui.Secondary;
                run.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
            }
            text.Inlines.Add(run);
        }
        AutomationProperties.SetName(text, UiLines.StrengthSampleRaw);
    }
}
