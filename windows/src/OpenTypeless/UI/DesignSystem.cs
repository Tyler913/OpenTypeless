using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Windows.UI.Text;

namespace OpenTypeless.UI;

// design-tokens: strict
//
// The design tokens ("Ink & Ember", docs/DESIGN.md §UI) and the building blocks made from them. Every surface takes its
// colours, text roles, spacing and motion from here; macOS has the same tokens with the same values in
// macos/Sources/OpenTypeless/DesignSystem.swift, and scripts/ci/test_design_tokens.py keeps the two equal:
//   • a line defining a colour token ends in `// token: <name>` and writes its colours as 0xRRGGBB literals;
//   • App.xaml's theme dictionaries hold the same Brand colours as brushes, and the accent ramp made from ink;
//   • in a file marked `design-tokens: strict` (this one), a raw font size needs `token-exempt` on its line.

/// <summary>
/// The brand's colour roles, each a (Light, Dark) pair of 0xRRGGBB. Colour means state, and the brand owns two states:
/// amber is the voice (recording), crimson is the caret (text landing). Ink is everything at rest, and is the app accent
/// (App.xaml re-keys the system accent ramp to it). Errors stay SystemFillColorCriticalBrush, success the system green.
/// </summary>
public static class Brand
{
    /// <summary>The app accent: selection, switches, prominent buttons, focus, step dots, brand-neutral icons.</summary>
    public static readonly (uint Light, uint Dark) Ink = (0x2C2C30, 0xE6E6EA); // token: ink
    /// <summary>Text and glyphs on an ink fill.</summary>
    public static readonly (uint Light, uint Dark) OnInk = (0xFFFFFF, 0x141416); // token: onInk
    /// <summary>Amber text and icons on the page background (4.7:1 on white).</summary>
    public static readonly (uint Light, uint Dark) Voice = (0xA86400, 0xFFB020); // token: voice
    /// <summary>Amber fills: the heatmap, level bars, the recording state, the onboarding wash.</summary>
    public static readonly (uint Light, uint Dark) VoiceFill = (0xFFA000, 0xFFB020); // token: voiceFill
    /// <summary>
    /// The heatmap's in-between levels (1–3; level 4 is <see cref="VoiceFill"/>). Opaque, so that in Dark they stay amber: voiceFill faded over the grey card lost its
    /// saturation and read as brown. Light: what voiceFill at 30, 50 and 75 % made on the light card. Dark: a ramp from
    /// ember (redder and darker) up toward voiceFill, every level at hue 30–42° and HSV saturation at least 0.85, level 1
    /// at least 1.8:1 on the card and each level at least 1.3:1 above the one before (scripts/ci/test_design_tokens.py).
    /// </summary>
    public static readonly (uint Light, uint Dark) Heat1 = (0xFADEAE, 0x6C440F); // token: heat.1
    public static readonly (uint Light, uint Dark) Heat2 = (0xFBCC7C, 0x976314); // token: heat.2
    public static readonly (uint Light, uint Dark) Heat3 = (0xFEB63E, 0xC6871A); // token: heat.3
    /// <summary>Crimson: "text lands here", the processing ring, the Home hero rule.</summary>
    public static readonly (uint Light, uint Dark) Caret = (0xD41239, 0xFF4D6A); // token: caret
    /// <summary>The setup-warning dot, and a warning glyph's tint.</summary>
    public static readonly (uint Light, uint Dark) Warning = (0x8A6700, 0xFFD60A); // token: warning
    /// <summary>A warning's dot and its sign (4.10): the text's dark gold is a brown speck at 6 px. Never a text colour.</summary>
    public static readonly (uint Light, uint Dark) WarningFill = (0xEBA500, 0xFFD60A); // token: warningFill
    /// <summary>
    /// The soft selection: ink at 8 % in Light, white at 10 % in Dark. The setting a search result, a Fix or the launch
    /// lands on is lit with it for <see cref="Motion.Feedback"/> (WO-22); macOS's selected sidebar row is drawn in it too.
    /// </summary>
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Selection = (0x2C2C30, 0.08, 0xFFFFFF, 0.10); // token: selection.soft

    /// <summary>
    /// The neutral tile under a settings row's icon (WO-32, <see cref="CardRow.Glyph"/>): ink at 7 % in Light, white at
    /// 10 % in Dark, a step off the card so the icon has a place of its own without colour (colour still means state).
    /// </summary>
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Tile = (0x2C2C30, 0.07, 0xFFFFFF, 0.10); // token: tile

    /// <summary>The stage's wash (round 9, "Ember Stage"): voiceFill faint, the top-left of Home's stage band and the onboarding.</summary>
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) StageTint = (0xFFA000, 0.10, 0xFFB020, 0.14); // token: stage.tint

    /// <summary><see cref="StageTint"/> in <paramref name="theme"/> (Dark, or anything else for Light).</summary>
    public static SolidColorBrush StageTintBrush(ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Rgb(StageTint.Dark, StageTint.DarkOpacity) : Rgb(StageTint.Light, StageTint.LightOpacity));

    /// <summary>
    /// What clean-up changed, in History: a dropped word's letters and its tint (the caret's crimson), and the tint of a word it
    /// wrote (the voice's amber, under letters of the text's own colour). The icon's two colours, for what the app does.
    /// </summary>
    public static readonly (uint Light, uint Dark) Dropped = (0xB3183C, 0xFF8B9B); // token: change.dropped
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) DroppedTint = (0xD41239, 0.12, 0xFF4D6A, 0.16); // token: change.droppedTint
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) WrittenTint = (0xFFA000, 0.30, 0xFFB020, 0.30); // token: change.writtenTint

    /// <summary>One of those in <paramref name="theme"/>.</summary>
    public static SolidColorBrush ChangeBrush((uint Light, uint Dark) colour, ElementTheme theme) =>
        new(Rgb(theme == ElementTheme.Dark ? colour.Dark : colour.Light));
    public static SolidColorBrush ChangeBrush((uint Light, double LightOpacity, uint Dark, double DarkOpacity) tint, ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Rgb(tint.Dark, tint.DarkOpacity) : Rgb(tint.Light, tint.LightOpacity));

    /// <summary>The role's colour in <paramref name="theme"/> (Dark, or anything else for Light).</summary>
    public static Color Of((uint Light, uint Dark) role, ElementTheme theme) => Rgb(theme == ElementTheme.Dark ? role.Dark : role.Light);

    public static SolidColorBrush Brush((uint Light, uint Dark) role, ElementTheme theme, double opacity = 1) =>
        new(Of(role, theme)) { Opacity = opacity };

    /// <summary>An opaque colour from 0xRRGGBB, or with <paramref name="opacity"/>.</summary>
    public static Color Rgb(uint rgb, double opacity = 1) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>
    /// A brush from App.xaml's theme dictionaries ("BrandInkBrush", "BrandVoiceBrush"…), which follows the app's theme.
    /// High contrast keeps the system's colours, so there it's <paramref name="fallbackKey"/>.
    /// </summary>
    public static Brush Theme(string key, string fallbackKey = "TextFillColorPrimaryBrush") =>
        Palette.Resource<Brush?>(key, null) ?? Palette.Theme(fallbackKey);

    public static Brush InkBrush => Theme("BrandInkBrush");
    public static Brush VoiceBrush => Theme("BrandVoiceBrush");
    public static Brush VoiceFillBrush => Theme("BrandVoiceFillBrush");
    public static Brush CaretBrush => Theme("BrandCaretBrush");
    public static Brush WarningBrush => Theme("BrandWarningBrush", "SystemFillColorCautionBrush");
    public static Brush WarningFillBrush => Theme("BrandWarningFillBrush", "SystemFillColorCautionBrush");

    /// <summary><see cref="Selection"/> in <paramref name="theme"/> (Dark, or anything else for Light).</summary>
    public static SolidColorBrush SelectionBrush(ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Rgb(Selection.Dark, Selection.DarkOpacity) : Rgb(Selection.Light, Selection.LightOpacity));

    /// <summary><see cref="Tile"/> in <paramref name="theme"/> (Dark, or anything else for Light).</summary>
    public static SolidColorBrush TileBrush(ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Rgb(Tile.Dark, Tile.DarkOpacity) : Rgb(Tile.Light, Tile.LightOpacity));

    /// <summary>The theme an element is drawn in: its own once it's in a window, otherwise the app's.</summary>
    public static ElementTheme ThemeOf(FrameworkElement element) =>
        (element.ActualTheme is ElementTheme.Light or ElementTheme.Dark) ? element.ActualTheme
        : (Application.Current?.RequestedTheme == ApplicationTheme.Dark ? ElementTheme.Dark : ElementTheme.Light);

    /// <summary>Whether Windows' high-contrast mode is on, where the system's own colours replace the brand's.</summary>
    public static bool HighContrast
    {
        get
        {
            try
            {
                return new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

/// <summary>
/// The page hues (round 9, <see cref="PageHue"/>): one colour per settings page, the same in Light and Dark mode. They
/// appear only in the navigation (the glyph's colour), a page's masthead tile and Home's mode tiles (as a glyph tint):
/// amber, crimson and the warning yellow stay the only state colours. None lies within 25° of amber or crimson (greys
/// aside), and white on each is at least 4.5:1 (scripts/ci/test_design_tokens.py). The same values as macOS' <c>Hue</c>.
/// </summary>
public static class Hue
{
    public const uint History = 0x5A6B8F; // token: hue.history
    public const uint General = 0x6B6B70; // token: hue.general
    public const uint Shortcut = 0x5B57D1; // token: hue.shortcut
    public const uint Style = 0x0B7F80; // token: hue.style
    public const uint Apps = 0x8A55D6; // token: hue.apps
    public const uint Providers = 0x2A8055; // token: hue.providers
    public const uint Models = 0x2D6CD8; // token: hue.models
    /// <summary>Recording &amp; text (WO-100): a magenta well clear of amber and crimson.</summary>
    public const uint Recording = 0xA2479B; // token: hue.recording

    /// <summary>The muted hues of a provider's or an app's <see cref="Monogram"/>, by <see cref="Monogram.Hue"/>.</summary>
    public const uint Monogram1 = 0x3A76BC; // token: monogram.1
    public const uint Monogram2 = 0x7A5CC9; // token: monogram.2
    public const uint Monogram3 = 0x2A8264; // token: monogram.3
    public const uint Monogram4 = 0x46728E; // token: monogram.4
    public const uint Monogram5 = 0x4F6D7A; // token: monogram.5
    public const uint Monogram6 = 0x9C4F96; // token: monogram.6
    public const uint Monogram7 = 0x5E7D2E; // token: monogram.7
    public const uint Monogram8 = 0x3F5FA8; // token: monogram.8
    public static readonly uint[] Monograms = [Monogram1, Monogram2, Monogram3, Monogram4, Monogram5, Monogram6, Monogram7, Monogram8];

    /// <summary>
    /// The page hues lifted for a glyph on a dark surface (round 9b judge, "a Dark hue ramp"): a page hue is a tile's
    /// fill, dark enough to carry white, so as a glyph on a dark card it sank to 2–3:1. Each keeps its hue's angle (within
    /// 5°) and stands at least 4.5:1 on the dark card and 3:1 on an "on" mode tile (scripts/ci/test_design_tokens.py).
    /// Glyphs only, in Dark only (<see cref="Glyph"/>): a tile's fill and a glyph in Light keep the hue itself. The same
    /// values as macOS' <c>HueGlyph</c>.
    /// </summary>
    public const uint HistoryDark = 0x96A3BD; // token: hue.history.dark
    public const uint GeneralDark = 0xA2A2A6; // token: hue.general.dark
    public const uint ShortcutDark = 0x9D9BE3; // token: hue.shortcut.dark
    public const uint StyleDark = 0x2AB4B5; // token: hue.style.dark
    public const uint AppsDark = 0xB493E5; // token: hue.apps.dark
    public const uint ProvidersDark = 0x3CB779; // token: hue.providers.dark
    public const uint ModelsDark = 0x7FA3E1; // token: hue.models.dark
    public const uint RecordingDark = 0xD58ACF; // token: hue.recording.dark

    /// <summary>A page hue's lifted twin (<see cref="HistoryDark"/>…); a colour that isn't a page hue is its own.</summary>
    public static uint Lifted(uint hue) => hue switch
    {
        History => HistoryDark,
        General => GeneralDark,
        Shortcut => ShortcutDark,
        Style => StyleDark,
        Apps => AppsDark,
        Providers => ProvidersDark,
        Models => ModelsDark,
        Recording => RecordingDark,
        _ => hue,
    };

    /// <summary>A hue as a glyph's colour in <paramref name="theme"/>: the hue itself in Light, its lifted twin in Dark.</summary>
    public static uint Glyph(uint hue, ElementTheme theme) => theme == ElementTheme.Dark ? Lifted(hue) : hue;
}

/// <summary>The capsule's colours, each 0xRRGGBB with an opacity: fixed, the same in Light and Dark mode.</summary>
public static class HudColors
{
    /// <summary>Opaque on Windows (0.94 on macOS): a window cut to a region can't be translucent.</summary>
    public static readonly (uint Rgb, double Opacity) Fill = (0x18181B, 1.0); // token: hud.fill
    public static readonly (uint Rgb, double Opacity) Stroke = (0xFFFFFF, 0.10); // token: hud.stroke
    public static readonly (uint Rgb, double Opacity) Text = (0xFFFFFF, 0.92); // token: hud.text
    public static readonly (uint Rgb, double Opacity) TextSecondary = (0xFFFFFF, 0.60); // token: hud.textSecondary
    public static readonly (uint Rgb, double Opacity) Control = (0xFFFFFF, 0.14); // token: hud.control
    public static readonly (uint Rgb, double Opacity) Voice = (0xFFB020, 1.0); // token: hud.voice
    public static readonly (uint Rgb, double Opacity) Caret = (0xFF3B5C, 1.0); // token: hud.caret
    public static readonly (uint Rgb, double Opacity) Warning = (0xFFD60A, 1.0); // token: hud.warning
    public static readonly (uint Rgb, double Opacity) Danger = (0xFF453A, 1.0); // token: hud.danger

    public static Color Of((uint Rgb, double Opacity) token) => Brand.Rgb(token.Rgb, token.Opacity);

    public static SolidColorBrush Brush((uint Rgb, double Opacity) token) => new(Of(token));
}

/// <summary>A solid keyboard key: a face, a hairline round it and a lip under it, each (Light, Dark).</summary>
public static class KeyCapColors
{
    public static readonly (uint Light, uint Dark) Face = (0xFFFFFF, 0x3A3A3E); // token: keycap.face
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Border = (0x000000, 0.12, 0xFFFFFF, 0.10); // token: keycap.border
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Lip = (0x000000, 0.18, 0x000000, 0.45); // token: keycap.lip

    public static SolidColorBrush Brush((uint Light, double LightOpacity, uint Dark, double DarkOpacity) token, ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Brand.Rgb(token.Dark, token.DarkOpacity) : Brand.Rgb(token.Light, token.LightOpacity));
}

/// <summary>
/// The quiet sheet (round 11, docs/evolution/research/design-direction-round11.md §1–3): the look of every settings page
/// (General, Shortcut, Vocabulary &amp; Style, Apps, Providers, Models; <see cref="PageBase.IsSheet"/>). A flat page on
/// <see cref="Page"/> with no cards: a plain 24 px title, quiet section labels, rows between hairlines and a control at
/// each row's end. Home, the sidebar, the capsule and the onboarding keep their own colours. The same names and values
/// as macOS' <c>Sheet</c> (scripts/ci/test_design_tokens.py); App.xaml holds the colours as theme brushes
/// (<c>Sheet…Brush</c>), and <see cref="PageResources"/> re-keys the system controls' own brushes to them on a sheet page.
/// </summary>
public static class Sheet
{
    /// <summary>The sidebar's ground, a step under the page's: the two meet without a line (docs/DESIGN-LANGUAGE.md).</summary>
    public static readonly (uint Light, uint Dark) Sidebar = (0xEFEFF2, 0x0F0F11); // token: surface.sidebar
    /// <summary>The page behind the sections.</summary>
    public static readonly (uint Light, uint Dark) Page = (0xF5F5F7, 0x151517); // token: sheet.page
    /// <summary>A section's panel (3.0): the rounded group its rows stand in, a step off the page, with a 1 px edge.</summary>
    public static readonly (uint Light, uint Dark) Panel = (0xFFFFFF, 0x1F1F22); // token: sheet.panel
    public static readonly (uint Light, uint Dark) PanelBorder = (0xEBEBEE, 0x28282B); // token: sheet.panelBorder
    /// <summary>The 1 px line on top of every row (and under a section's label, the first row's line).</summary>
    public static readonly (uint Light, uint Dark) Hairline = (0xECECEF, 0x2B2B2F); // token: sheet.hairline
    /// <summary>The 1 px line under an open part's heading (<see cref="PartHeading"/>): it stands on the page, where <see cref="Hairline"/>,
    /// drawn for a white panel, all but vanishes.</summary>
    public static readonly (uint Light, uint Dark) Rule = (0xE2E2E6, 0x2F2F34); // token: sheet.rule
    /// <summary>A section's label, a row's title, a control's value.</summary>
    public static readonly (uint Light, uint Dark) Primary = (0x1C1C1E, 0xEDEDEF); // token: sheet.primary
    /// <summary>A row's description, a status value ("✓ Allowed"), a link-like action: at least 4.5:1 on every
    /// ground it stands on (WO-192, test_design_tokens.py). Elsewhere <see cref="Ui.Secondary"/>, about 6:1.</summary>
    public static readonly (uint Light, uint Dark) Secondary = (0x626267, 0xA9A9AE); // token: sheet.secondary
    /// <summary>What an empty field says: as <see cref="Secondary"/>, a step quieter on the fields' deep grey in Dark, so it doesn't read as typed.</summary>
    public static readonly (uint Light, uint Dark) Prompt = (0x626267, 0x9A9AA0); // token: sheet.prompt
    /// <summary>The fill of a pop-up and a button: what's pressed is filled and has no edge, what's typed in
    /// (<see cref="Field"/>) has an edge, so a form doesn't read as a stack of grey blocks (4.10).</summary>
    public static readonly (uint Light, uint Dark) ControlFill = (0xF0F0F3, 0x2D2D31); // token: sheet.controlFill
    public static readonly (uint Light, uint Dark) ControlFillHover = (0xE6E6EA, 0x38383D); // token: sheet.controlFillHover
    /// <summary>A field's ground and its edge at rest (4.10); typed in, the edge is ink.</summary>
    public static readonly (uint Light, uint Dark) Field = (0xFFFFFF, 0x19191B); // token: sheet.field
    public static readonly (uint Light, uint Dark) FieldBorder = (0xDADADF, 0x3A3A3F); // token: sheet.fieldBorder
    /// <summary>A search field's ground, and no edge: a tint of whatever it stands on, so the sidebar's, a list's and a panel's are
    /// one field.</summary>
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Search = (0x000000, 0.05, 0xFFFFFF, 0.06); // token: sheet.search
    /// <summary>A row of segments or tabs (4.10): the track they stand in, and the chosen one on it, white and lifted by a faint edge.</summary>
    public static readonly (uint Light, uint Dark) Track = (0xEAEAEE, 0x2A2A2E); // token: sheet.track
    public static readonly (uint Light, uint Dark) Thumb = (0xFFFFFF, 0x48484E); // token: sheet.thumb
    /// <summary>What's on: a switch's track, a finished check, Undo. Ink, as the button that leads on and the chosen place: the
    /// window has no colour of its own but the voice's amber and the caret's crimson (docs/DESIGN-LANGUAGE.md).</summary>
    public static readonly (uint Light, uint Dark) Accent = (0x2C2C30, 0xE6E6EA); // token: sheet.accent
    /// <summary>An "on" switch's knob, and text on an <see cref="Accent"/> fill.</summary>
    public static readonly (uint Light, uint Dark) OnAccent = (0xFFFFFF, 0x1C1C1E); // token: sheet.onAccent
    /// <summary>An "off" switch: a neutral track and knob.</summary>
    public static readonly (uint Light, uint Dark) SwitchOff = (0xD4D4DA, 0x46464C); // token: sheet.switchOff
    public static readonly (uint Light, uint Dark) SwitchOffKnob = (0xFFFFFF, 0xD0D0D5); // token: sheet.switchOffKnob

    /// <summary>The page's column: centred, at most this wide, <see cref="Padding"/> in from the content area's sides.</summary>
    public const double ColumnMax = 960; // metric: sheet.columnMax
    public const double Padding = 32; // metric: sheet.padding
    /// <summary>
    /// Two columns from this content width up (<see cref="SheetColumns"/>), <see cref="Gutter"/> apart; one column of at
    /// most <see cref="SingleColumnMax"/> below it.
    /// </summary>
    public const double TwoColumnsFrom = 820; // metric: sheet.twoColumnsFrom
    public const double Gutter = 24; // metric: sheet.gutter
    public const double SingleColumnMax = 680; // metric: sheet.singleColumnMax
    /// <summary>
    /// A page laid out in one column (WO-101, <see cref="PageLayout.Single"/>): at most this wide, centred in the frame, its
    /// bounded lists at full width. A two-column page below <see cref="TwoColumnsFrom"/> keeps <see cref="SingleColumnMax"/>.
    /// </summary>
    /// <summary>The most a two-column page's taller column may be over its shorter one at the size the window opens at (WO-101, check_snapshots.py).</summary>
    public const double ColumnRatioMax = 2.5;
    /// <summary>The title: 8 under the title bar, 28 above the first section. Sections are 24 apart in a column (<see cref="Space.XL"/>).</summary>
    public const double TitleTop = 12; // metric: sheet.titleTop
    public const double TitleBottom = 24; // metric: sheet.titleBottom
    /// <summary>Between two parts of a page that stand open on it (<see cref="PartHeading"/>), more than any gap inside one.</summary>
    public const double PartGap = 28; // metric: sheet.partGap
    /// <summary>Between a section's label and its panel; above and below an open part's rule.</summary>
    public const double LabelGap = 8; // metric: sheet.labelGap
    /// <summary>How far a folded group's rows are set in.</summary>
    public const double FoldIndent = 16; // metric: sheet.foldIndent
    /// <summary>A pop-up's, a button's and a field's height and corners.</summary>
    public const double ControlHeight = 28; // metric: sheet.controlHeight
    public const double ControlRadius = 8; // metric: sheet.controlRadius
    /// <summary>Between two controls at a row's end.</summary>
    public const double ControlGap = 10; // metric: sheet.controlGap
    /// <summary>The switch: 28 × 16, a 12 px knob 2 in from the track's edge (App.xaml's SheetToggleSwitchStyle draws it so).</summary>
    public const double SwitchWidth = 36; // metric: sheet.switchWidth
    public const double SwitchHeight = 20; // metric: sheet.switchHeight
    public const double SwitchKnob = 16; // metric: sheet.switchKnob
    /// <summary>A section's panel (3.0): its corners, and how far its rows are set in from its edges.</summary>
    public const double PanelRadius = 12; // metric: sheet.panelRadius
    public const double PanelInset = 20; // metric: sheet.panelInset
    /// <summary>A row on a sheet: no inset and no icon, at least 36 tall, 5 above and below its content.</summary>
    public const double RowMinHeight = 44; // metric: row.sheetMinHeight
    public const double RowVerticalPadding = 8; // metric: row.sheetVerticalPadding

    /// <summary>The theme brushes (App.xaml); in high contrast, where App.xaml has none, the system's own.</summary>
    public static Brush SidebarBrush => Brand.Theme("SidebarBrush", "SolidBackgroundFillColorBaseBrush");
    public static Brush SearchBrush => Brand.Theme("SheetSearchBrush", "ControlFillColorDefaultBrush");
    public static Brush PageBrush => Brand.Theme("SheetPageBrush", "SolidBackgroundFillColorBaseBrush");
    public static Brush HairlineBrush => Brand.Theme("SheetHairlineBrush", "DividerStrokeColorDefaultBrush");
    public static Brush RuleBrush => Brand.Theme("SheetRuleBrush", "DividerStrokeColorDefaultBrush");
    public static Brush PrimaryBrush => Brand.Theme("SheetPrimaryBrush", "TextFillColorPrimaryBrush");
    public static Brush SecondaryBrush => Brand.Theme("SheetSecondaryBrush", "TextFillColorSecondaryBrush");
    public static Brush PromptBrush => Brand.Theme("SheetPromptBrush", "TextFillColorSecondaryBrush");
    public static Brush ControlFillBrush => Brand.Theme("SheetControlFillBrush", "ControlFillColorDefaultBrush");
    public static Brush ControlFillHoverBrush => Brand.Theme("SheetControlFillHoverBrush", "ControlFillColorSecondaryBrush");
    public static Brush FieldBrush => Brand.Theme("SheetFieldBrush", "ControlFillColorDefaultBrush");
    public static Brush FieldBorderBrush => Brand.Theme("SheetFieldBorderBrush", "ControlStrongStrokeColorDefaultBrush");
    public static Brush TrackBrush => Brand.Theme("SheetTrackBrush", "ControlFillColorDefaultBrush");
    public static Brush SwitchOffBrush => Brand.Theme("SheetSwitchOffBrush", "ControlFillColorDefaultBrush");
    public static Brush ThumbBrush => Brand.Theme("SheetThumbBrush", "CardBackgroundFillColorDefaultBrush");
    /// <summary>A section's panel and its edge (3.0); in high contrast the system's card brushes.</summary>
    public static Brush PanelBrush => Brand.Theme("SheetPanelBrush", "CardBackgroundFillColorDefaultBrush");
    public static Brush PanelBorderBrush => Brand.Theme("SheetPanelBorderBrush", "CardStrokeColorDefaultBrush");

    /// <summary>
    /// The system controls' own brushes re-keyed to the sheet's (WinUI's lightweight styling), for a sheet page's
    /// resources: buttons and pop-ups filled with <see cref="ControlFill"/> and no border, fields the same, the text in
    /// <see cref="Primary"/> and their placeholders in <see cref="Prompt"/>, and a message bar (InfoBar) flat, a hairline box with no fill. Controls with a style of
    /// their own (the accent button) keep it. Null in high contrast, which keeps the system's colours.
    /// </summary>
    public static ResourceDictionary? PageResources()
    {
        if (Brand.HighContrast) return null;
        var resources = new ResourceDictionary();
        foreach (var (name, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
        {
            SolidColorBrush Of((uint Light, uint Dark) token) => new(Brand.Of(token, theme));
            var clear = new SolidColorBrush(Colors.Transparent);
            var dictionary = new ResourceDictionary();
            void Set(Brush brush, params string[] keys)
            {
                foreach (var key in keys) dictionary[key] = brush;
            }
            Set(Of(ControlFill), "ButtonBackground", "ComboBoxBackground", "ComboBoxBackgroundFocused", "ToggleButtonBackground");
            Set(Of(ControlFillHover), "ButtonBackgroundPointerOver", "ButtonBackgroundPressed", "ComboBoxBackgroundPointerOver",
                "ComboBoxBackgroundPressed", "ToggleButtonBackgroundPointerOver", "ToggleButtonBackgroundPressed");
            Set(clear, "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled",
                "ComboBoxBorderBrush", "ComboBoxBorderBrushPointerOver", "ComboBoxBorderBrushPressed", "ComboBoxBorderBrushFocused",
                "ToggleButtonBorderBrush",
                "ToggleButtonBorderBrushPointerOver", "ToggleButtonBorderBrushPressed",
                "InfoBarErrorSeverityBackgroundBrush", "InfoBarWarningSeverityBackgroundBrush",
                "InfoBarSuccessSeverityBackgroundBrush", "InfoBarInformationalSeverityBackgroundBrush");
            Set(Of(Primary), "ButtonForeground", "ButtonForegroundPointerOver", "ButtonForegroundPressed", "ComboBoxForeground",
                "ComboBoxForegroundPointerOver", "ComboBoxForegroundPressed", "ComboBoxForegroundFocused", "ToggleButtonForeground",
                "ToggleButtonForegroundPointerOver", "ToggleButtonForegroundPressed");
            Set(Of(Secondary), "ComboBoxDropDownGlyphForeground", "ComboBoxDropDownGlyphForegroundFocused");
            // A field's placeholder in its own colour, as macOS draws a prompt, so an empty field doesn't read as typed.
            Set(Of(Prompt), "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver",
                "TextControlPlaceholderForegroundFocused", "TextControlPlaceholderForegroundDisabled");
            Set(Of(Hairline), "InfoBarBorderBrush");
            SetFieldKeys(dictionary, theme);
            resources.ThemeDictionaries[name] = dictionary;
        }
        // The keys above don't reach a field's placeholder: the TextBox template falls back to the app's own
        // TextControlPlaceholderForeground, not the page's (round 11b: empty fields read as filled in Dark). So the
        // page's text fields also take an implicit style that sets the placeholder's colour itself.
        if (Application.Current.Resources.TryGetValue("DefaultTextBoxStyle", out var textBoxStyle) && textBoxStyle is Style basedOn)
        {
            resources[typeof(TextBox)] = new Style(typeof(TextBox))
            {
                BasedOn = basedOn,
                Setters = { new Setter(TextBox.PlaceholderForegroundProperty, PromptBrush) },
            };
        }
        return resources;
    }

    /// <summary>
    /// A page whose buttons and pop-ups stand on its ground, not in a card (History): over <see cref="PageResources"/>, the
    /// buttons white with a field's edge. Null in high contrast.
    /// </summary>
    public static ResourceDictionary? OnPageResources()
    {
        if (Brand.HighContrast) return null;
        var resources = new ResourceDictionary();
        foreach (var (name, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
        {
            SolidColorBrush Of((uint Light, uint Dark) token, double opacity = 1) => new(Brand.Of(token, theme)) { Opacity = opacity };
            // Dark: the panel's step over the page; the field's own is a shade under it and would read as a hole.
            var face = theme == ElementTheme.Dark ? Panel : Field;
            resources.ThemeDictionaries[name] = new ResourceDictionary
            {
                ["ButtonBackground"] = Of(face),
                ["ButtonBackgroundPointerOver"] = Of(ControlFill),
                ["ButtonBackgroundPressed"] = Of(ControlFillHover),
                ["ButtonBorderBrush"] = Of(FieldBorder),
                ["ButtonBorderBrushPointerOver"] = Of(FieldBorder),
                ["ButtonBorderBrushPressed"] = Of(FieldBorder),
                ["ButtonBorderBrushDisabled"] = Of(FieldBorder, 0.5),
            };
        }
        return resources;
    }

    /// <summary>
    /// A field's look in its four states (4.10): <see cref="Field"/> in a 1 px <see cref="FieldBorder"/>, a darker edge under
    /// the pointer, a <see cref="Secondary"/> one while it's typed in: plain to see (5:1 on the field), and never the darkest
    /// line in the window. WinUI's own heavy line under a field goes: at rest it read as a shadow,
    /// and nothing else on the page has one.
    /// </summary>
    private static void SetFieldKeys(ResourceDictionary dictionary, ElementTheme theme)
    {
        SolidColorBrush Of((uint Light, uint Dark) token, double opacity = 1) => new(Brand.Of(token, theme)) { Opacity = opacity };
        foreach (var state in new[] { "", "PointerOver", "Focused" }) dictionary["TextControlBackground" + state] = Of(Field);
        dictionary["TextControlBorderBrush"] = Of(FieldBorder);
        dictionary["TextControlBorderBrushPointerOver"] = Of(Secondary, 0.5);
        dictionary["TextControlBorderBrushFocused"] = Of(Secondary);
        dictionary["TextControlBorderThemeThickness"] = new Thickness(1);
        dictionary["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
    }

    /// <summary>
    /// The sheet's field look for a box that stands on no sheet page: the onboarding's (<see cref="PageResources"/> gives
    /// it to a page's boxes). Nothing in high contrast.
    /// </summary>
    public static void ShapeField(Control box)
    {
        if (Brand.HighContrast) return;
        foreach (var (name, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
        {
            var dictionary = new ResourceDictionary();
            SetFieldKeys(dictionary, theme);
            box.Resources.ThemeDictionaries[name] = dictionary;
        }
        box.CornerRadius = new CornerRadius(ControlRadius);
    }

    /// <summary>A search field's height, and a place's row's in the sidebar; where its text starts, which is where a place's name does.</summary>
    public const double SearchHeight = 32; // metric: sheet.searchHeight
    public const double SearchText = 36; // metric: sheet.searchText

    /// <summary>
    /// Every search field in the app (the sidebar's, History's, a list's, the Scratchpad's): the magnifier at the left where
    /// what follows has its icons, the words where it has its names, a tint of the ground (<see cref="Search"/>) and no edge
    /// but while it's typed in. <paramref name="shortcut"/> stands at its end while it's empty. High contrast keeps the
    /// system's box.
    /// </summary>
    public static Grid SearchField(Control box, string? shortcut = null)
    {
        box.Height = SearchHeight;
        box.MinHeight = SearchHeight;
        box.CornerRadius = new CornerRadius(ControlRadius);
        box.VerticalAlignment = VerticalAlignment.Center;
        if (!Brand.HighContrast)
        {
            foreach (var (name, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
            {
                var dark = theme == ElementTheme.Dark;
                var fill = new SolidColorBrush(dark ? Brand.Rgb(Search.Dark, Search.DarkOpacity) : Brand.Rgb(Search.Light, Search.LightOpacity));
                var dictionary = new ResourceDictionary();
                foreach (var state in new[] { "", "PointerOver", "Focused" }) dictionary["TextControlBackground" + state] = fill;
                dictionary["TextControlBorderBrush"] = dictionary["TextControlBorderBrushPointerOver"] = new SolidColorBrush(Colors.Transparent);
                dictionary["TextControlBorderBrushFocused"] = new SolidColorBrush(Brand.Of(Secondary, theme));
                dictionary["TextControlBorderThemeThickness"] = new Thickness(0);
                dictionary["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
                box.Resources.ThemeDictionaries[name] = dictionary;
            }
        }
        var glyph = Ui.Icon(Glyphs.Search, IconSize.Regular, SecondaryBrush);
        glyph.Width = IconSize.Medium;
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        glyph.Margin = new Thickness(Space.M, 0, 0, 0);
        var hint = Ui.Text(shortcut ?? "", TextRole.Detail, SecondaryBrush);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        hint.Margin = new Thickness(0, 0, Space.M, TextLift);
        foreach (var mark in new FrameworkElement[] { glyph, hint })
        {
            mark.VerticalAlignment = VerticalAlignment.Center;
            mark.IsHitTestVisible = false;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        }
        void Shape(TextBox input)
        {
            input.Padding = new Thickness(SearchText, SearchTop, Space.S, 0);
            input.PlaceholderForeground = PromptBrush;
            if (!Brand.HighContrast) input.BorderThickness = new Thickness(0);
        }
        switch (box)
        {
            case AutoSuggestBox suggest:
                suggest.QueryIcon = null;
                suggest.TextChanged += (_, _) => Hint(suggest.Text);
                break;
            case TextBox text:
                Shape(text);
                text.TextChanged += (_, _) => Hint(text.Text);
                break;
        }
        void Hint(string typed) => hint.Visibility = typed.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        // An AutoSuggestBox's own text box is there once it has its template.
        void Inner()
        {
            foreach (var input in PageBase.Descendants<TextBox>(box)) Shape(input);
        }
        box.Loaded += (_, _) => Inner();
        var field = new Grid { Children = { box, glyph, hint } };
        field.ActualThemeChanged += (_, _) =>
        {
            glyph.Foreground = hint.Foreground = SecondaryBrush;
            if (box is TextBox text) Shape(text);
            else Inner();
        };
        return field;
    }

    /// <summary>Over a search field's words, which a text box sets from its top: centred in the field, and up by half of <see cref="TextLift"/>.</summary>
    private const double SearchTop = 6;

    /// <summary>
    /// The room under a control's words that isn't over them. A line of Segoe UI or Microsoft YaHei has more of its room over
    /// its letters than under them, so words centred by their line stand low in a 28 px control: at 125 % scaling, by a pixel
    /// and a half that anyone sees. Half of this brings their letters to the middle.
    /// </summary>
    public const double TextLift = 1.5;

    /// <summary><paramref name="text"/> with its letters, not its line, in the middle of the control it stands in.</summary>
    public static TextBlock Lift(TextBlock text)
    {
        text.Margin = new Thickness(text.Margin.Left, text.Margin.Top, text.Margin.Right, TextLift);
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
    }

    /// <summary>
    /// One of a few choices side by side (4.10: <see cref="SegmentedChoice"/>, a place's tabs, the panel's Clean-up), as macOS
    /// draws it: text on the track, a faint fill under the pointer, and the chosen one on a white thumb
    /// (<see cref="SegmentTrack"/>). App.xaml's SheetSegmentStyle draws it: WinUI's own button put its edge and its heavy
    /// bottom line on whichever segment the pointer was over, which looked like a second choice.
    /// </summary>
    public static void ShapeSegment(Button segment)
    {
        if (!Brand.HighContrast && Palette.Resource<Style?>("SheetSegmentStyle", null) is { } style) segment.Style = style;
        segment.MinWidth = 0;
        segment.MinHeight = 0;
        segment.Height = ControlHeight - 4;
        segment.Padding = new Thickness(Space.M, 0, Space.M, 0);
        segment.CornerRadius = new CornerRadius(ControlRadius - 2);
        segment.BorderThickness = new Thickness(0);
        foreach (var text in segment.Content switch
                 {
                     TextBlock alone => new[] { alone },
                     Panel panel => panel.Children.OfType<TextBlock>().ToArray(),
                     _ => [],
                 }) Lift(text);
    }

    /// <summary>
    /// A shortcut's key caps to press (4.10): the caps alone, and a menu's chevron after them, with the controls' hover fill round
    /// them only under the pointer. On the control fill they were a box in a box. Its edge is there and clear, so an amber one
    /// (the key is held) moves nothing. High contrast keeps the system's button.
    /// </summary>
    public static void ShapeKeyChip(Button chip)
    {
        chip.MinWidth = 0;
        chip.MinHeight = ControlHeight;
        chip.Height = ControlHeight;
        chip.CornerRadius = new CornerRadius(ControlRadius);
        chip.Padding = new Thickness(Space.XS, 0, Space.XS, 0);
        chip.VerticalAlignment = VerticalAlignment.Center;
        if (Brand.HighContrast) return;
        chip.Background = new SolidColorBrush(Colors.Transparent);
        chip.BorderBrush = new SolidColorBrush(Colors.Transparent);
        chip.BorderThickness = new Thickness(1);
        // What's in it ends on the row's edge; the hover fill reaches past it, as a link's does.
        chip.Margin = new Thickness(0, 0, -Space.XS - 1, 0);
    }

    /// <summary>
    /// The chosen row of a list that stands on the page (History's entries, Modes' modes, the Scratchpad's notes): the soft grey and nothing else. White
    /// is for what's operated, so it's no card; the bar at the edge is the sidebar's alone. High contrast keeps the system's bar.
    /// <paramref name="fill"/>: another grey than <see cref="TrackBrush"/>, for a list that stands on the window's own ground.
    /// </summary>
    public static void ShapeChosenRow(ListView list, Brush? fill = null)
    {
        foreach (var state in new[] { "", "PointerOver", "Pressed" }) list.Resources["ListViewItemBackgroundSelected" + state] = fill ?? TrackBrush;
        if (Brand.HighContrast) return;
        foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled" })
        {
            list.Resources["ListViewItemSelectionIndicator" + state + "Brush"] = new SolidColorBrush(Colors.Transparent);
        }
    }

    /// <summary>App.xaml's switch for a sheet (28 × 16, ink when on); null in high contrast, which keeps the system's.</summary>
    public static Style? SwitchStyle => Brand.HighContrast ? null : Palette.Resource<Style?>("SheetToggleSwitchStyle", null);

    /// <summary>
    /// Shapes a control at a sheet row's end (§2): a button, a pop-up or a field 26 tall with 8 px corners and the row
    /// title's text size (its fill comes from <see cref="PageResources"/>); a switch takes <see cref="SwitchStyle"/>. A
    /// control with a style of its own (the accent button, a borderless icon button) keeps its shape.
    /// </summary>
    public static void Shape(Control control)
    {
        if (control is ToggleSwitch toggle)
        {
            if (toggle.ReadLocalValue(FrameworkElement.StyleProperty) == DependencyProperty.UnsetValue && SwitchStyle is { } style) toggle.Style = style;
            return;
        }
        if (control.ReadLocalValue(FrameworkElement.StyleProperty) != DependencyProperty.UnsetValue) return;
        if (control is not (Button or ComboBox or SplitButton or DropDownButton)) return;
        // A borderless button (an icon, a link-like action) set its own background: it keeps its size.
        if (control.ReadLocalValue(Control.BackgroundProperty) != DependencyProperty.UnsetValue) return;
        control.CornerRadius = new CornerRadius(ControlRadius);
        control.MinHeight = ControlHeight;
        control.Height = ControlHeight;
        control.FontSize = Ui.SizeOf(TextRole.RowTitle);
        control.VerticalAlignment = VerticalAlignment.Center;
        // No edge, so the fill ends where the switches do (a clear 1 px edge left it a pixel short of them).
        if (!Brand.HighContrast && control.ReadLocalValue(Control.BorderThicknessProperty) == DependencyProperty.UnsetValue)
            control.BorderThickness = new Thickness(0);
        // A word alone is set by the padding; words beside an icon by their own margin, so the icon stays where it is.
        if (control is ComboBox) control.Padding = new Thickness(Space.M, 0, 0, TextLift);
        else if (control.ReadLocalValue(Control.PaddingProperty) == DependencyProperty.UnsetValue)
            control.Padding = new Thickness(Space.M, 0, Space.M, control is ContentControl { Content: string } ? TextLift : 0);
        if (control is ContentControl { Content: Panel panel })
            foreach (var text in panel.Children.OfType<TextBlock>()) Lift(text);
        else if (control is ContentControl { Content: TextBlock alone }) Lift(alone);
    }

    /// <summary>
    /// A sheet's prominent button (WO-180, a snippet's Save): ink, as every button that leads on, the height and corners of the buttons beside it, dimmed while it can't be pressed. As
    /// macOS' <c>SheetButtonStyle(prominent: true)</c>. In high contrast, the system's accent button.
    /// </summary>
    public static Button Prominent(string text)
    {
        return new Button
        {
            Content = text,
            // The app's accent is ink (App.xaml).
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            CornerRadius = new CornerRadius(ControlRadius),
            MinHeight = ControlHeight,
            Height = ControlHeight,
            FontSize = Ui.SizeOf(TextRole.RowTitle),
            Padding = new Thickness(Space.M, 0, Space.M, TextLift),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>
    /// A link-like action at a row's end (§2: "Show log", "Project page"): text only, in the secondary colour. Its text
    /// sits on its own edges (round 11a: it ended 4 px inside the column's edge), the hit area 4 px past them.
    /// </summary>
    public static Button Link(string text, Action click)
    {
        var label = Ui.Text(text, TextRole.Detail, SecondaryBrush);
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            Margin = new Thickness(-Space.XS, 0, -Space.XS, 0),
            MinWidth = 0,
            MinHeight = ControlHeight,
            Height = ControlHeight,
            CornerRadius = new CornerRadius(ControlRadius),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        // The label's colour is set on it, so the button's disabled state never reaches it: dim it here (round 11b), as
        // macOS dims a disabled link.
        void Dim() => label.Opacity = button.IsEnabled ? 1 : 0.45;
        button.IsEnabledChanged += (_, _) => Dim();
        button.Loaded += (_, _) => Dim();
        return button;
    }

    /// <summary>A status value at a row's end (§2: "✓ Allowed"): a small check and the secondary text, no pill.</summary>
    public static StackPanel Status(string text, bool check = true)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS + 2, VerticalAlignment = VerticalAlignment.Center }; // spacing-exempt: the mockup's 6
        if (check)
        {
            var mark = Ui.Icon(Glyphs.CheckMark, IconSize.Regular, SecondaryBrush);
            mark.VerticalAlignment = VerticalAlignment.Center;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            panel.Children.Add(mark);
        }
        var label = Ui.Text(text, TextRole.RowTitle, SecondaryBrush);
        label.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(label);
        return panel;
    }

    /// <summary>
    /// A number with its unit inside one filled field (§2: "97 wpm"): <paramref name="box"/> without a fill of its own,
    /// then the unit in the secondary colour, on the control fill with the control's corners.
    /// </summary>
    public static Border UnitField(Control box, string unit)
    {
        box.Background = new SolidColorBrush(Colors.Transparent);
        box.VerticalAlignment = VerticalAlignment.Center;
        var label = Ui.Text(unit, TextRole.RowTitle, SecondaryBrush);
        Lift(label);
        return new Border
        {
            Background = ControlFillBrush,
            CornerRadius = new CornerRadius(ControlRadius),
            Padding = new Thickness(0, 0, Space.M, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { box, label } },
        };
    }

    /// <summary>
    /// A whole number with its unit and a small stepper in one filled field, as macOS' <c>SheetNumberField</c> (§2,
    /// round 11a: "20 min ⌃⌄"): <paramref name="box"/> with its own spin buttons hidden, no fill and the control's height,
    /// its number set against the unit; the unit in the secondary colour; and up and down at the end, which step it by its
    /// SmallChange (the arrow keys and the wheel still do, in the box). At least <paramref name="width"/> wide, so the
    /// fields down a column share their left edge whatever their unit.
    /// </summary>
    public static Border NumberField(NumberBox box, string unit, double width)
    {
        var clear = new SolidColorBrush(Colors.Transparent);
        box.SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden;
        box.Background = clear;
        box.BorderThickness = new Thickness(0);
        box.MinWidth = 0;
        box.MinHeight = 0;
        box.Height = ControlHeight;
        box.VerticalAlignment = VerticalAlignment.Center;
        var label = Ui.Text(unit, TextRole.RowTitle, SecondaryBrush);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(Space.XS, 0, Space.XS, TextLift);
        // The box's text field is WinUI's 32 tall with its padding: brought to the sheet's height, the number at its end,
        // on the unit's baseline (WO-184: the field sets its text from the top, which put the number 3 px over its unit).
        box.Loaded += (_, _) =>
        {
            foreach (var input in PageBase.Descendants<TextBox>(box))
            {
                input.MinHeight = 0;
                input.MinWidth = 0;
                input.Height = ControlHeight;
                input.Padding = new Thickness(Space.S, NumberTop(input, label), 0, 0);
                input.TextAlignment = Microsoft.UI.Xaml.TextAlignment.Right;
                input.Background = clear;
                input.BorderThickness = new Thickness(0);
            }
        };
        RepeatButton Step(int direction)
        {
            var glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, SecondaryBrush);
            glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            glyph.RenderTransform = new RotateTransform { Angle = direction > 0 ? -90 : 90 };
            var step = new RepeatButton
            {
                Content = glyph,
                Width = IconSize.Medium,
                Height = ControlHeight / 2,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                Background = clear,
                BorderThickness = new Thickness(0),
                IsTabStop = false,
            };
            step.Resources["RepeatButtonBackgroundPointerOver"] = clear;
            step.Resources["RepeatButtonBackgroundPressed"] = clear;
            // The box itself is what Narrator and the keyboard use (its value, the arrow keys).
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(step, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            step.Click += (_, _) =>
            {
                var value = double.IsNaN(box.Value) ? box.Minimum : box.Value;
                box.Value = Math.Clamp(value + direction * box.SmallChange, box.Minimum, box.Maximum);
            };
            return step;
        }
        var stepper = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Step(1), Step(-1) } };
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(label, 1);
        Grid.SetColumn(stepper, 2);
        grid.Children.Add(box);
        grid.Children.Add(label);
        grid.Children.Add(stepper);
        return new Border
        {
            // The body of the pop-up over it: its number is changed as often with the arrows as it's typed.
            Background = ControlFillBrush,
            CornerRadius = new CornerRadius(ControlRadius),
            Height = ControlHeight,
            MinWidth = width,
            Padding = new Thickness(0, 0, Space.XS, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = grid,
        };
    }

    /// <summary>
    /// The padding over <paramref name="input"/>'s text that puts its baseline on <paramref name="unit"/>'s, which is centred
    /// in the field: both measured on one line in their own fonts.
    /// </summary>
    private static double NumberTop(TextBox input, TextBlock unit)
    {
        static (double Height, double Baseline) Line(TextBlock probe)
        {
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            return (probe.DesiredSize.Height, probe.BaselineOffset);
        }
        var number = Line(new TextBlock
        {
            Text = "0", FontFamily = input.FontFamily, FontSize = input.FontSize, FontWeight = input.FontWeight,
        });
        var beside = Line(new TextBlock
        {
            Text = unit.Text, FontFamily = unit.FontFamily, FontSize = unit.FontSize, FontWeight = unit.FontWeight,
        });
        // A probe that measured nothing: a 14-px line's height, centred.
        if (number.Height <= 0 || beside.Height <= 0) return (ControlHeight - 19) / 2;
        return Math.Max(0, (ControlHeight - TextLift - beside.Height) / 2 + beside.Baseline - number.Baseline);
    }

    /// <summary>Whether <paramref name="element"/> is on a sheet page (<see cref="PageBase.IsSheet"/>), going by its place in the tree.</summary>
    public static bool IsOn(DependencyObject element)
    {
        for (var node = VisualTreeHelper.GetParent(element); node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is PageBase page) return page.IsSheet;
        }
        return false;
    }
}

/// <summary>
/// The text roles, plus one size for reading; nothing else. Colour is separate (<see cref="Ui.Secondary"/>). Old sizes
/// map as 9–11.5 → Caption; 12–12.5 → Caption if secondary, else Body; 13–14 → Body (Headline if bold); 15–16 → Body
/// (Reading for editors); 17–22 → Title2; 24–32 → Title; 36–40 → Display. Segoe UI Variable's digits are tabular already.
/// </summary>
public enum TextRole
{
    /// <summary>40 px semibold Display: one hero figure per screen, the onboarding title.</summary>
    Display,
    /// <summary>28 px semibold Display: page titles (the masthead), the Home headline, onboarding step titles.</summary>
    Title,
    /// <summary>20 px semibold: secondary figures, the History detail heading.</summary>
    Title2,
    /// <summary>56 px semibold Display: the one hero figure of Home's stage band (round 9).</summary>
    Hero,
    /// <summary>28 px semibold Display: a stat tile's number (<see cref="StatTile"/>).</summary>
    Stat,
    /// <summary>16 px semibold: an open part's heading (<see cref="PartHeading"/>), a provider's or an app's name.</summary>
    Title3,
    /// <summary>14 px semibold: section titles, row titles that need weight, buttons in cards.</summary>
    Headline,
    /// <summary>14 px: rows, list text, flyout text.</summary>
    Body,
    /// <summary>12 px: sublines, timestamps, legends, footers.</summary>
    Caption,
    /// <summary>15 px on 22 px lines: long text people read (the History detail, the Scratchpad editor).</summary>
    Reading,
    /// <summary>17 px on 29 px lines: what you get, on the stage (4.0, <see cref="Stage"/>), the largest running text in the app.</summary>
    Stage,
    /// <summary>22 px semibold, tracked −0.015 em: a page's title, on the line the sidebar's search stands on (<see cref="Sheet"/>).</summary>
    PageTitle,
    /// <summary>14 px semibold: a section's label over its panel, in ink: it leads the rows under it.</summary>
    SectionLabel,
    /// <summary>13 px: a row's title on a sheet (round 11; macOS' body is 13 pt already, so this one is Windows' own).</summary>
    RowTitle,
    /// <summary>12 px: a row's short description under its title on a sheet, a link-like action (round 11).</summary>
    Detail,
}

/// <summary>
/// A multi-line box's edges fade where there's more text past them (WO-137), as the HUD's long answer does (WO-130) and
/// macOS' EditorEdgeFade: two <see cref="FadeHeight"/>-tall overlays on the box's top and bottom edges, each a vertical
/// gradient from the box's fill to the same colour at alpha 0. The top one shows while the text is scrolled away from its
/// start, the bottom one while there's more below; a box whose text fits shows neither. The fill is the sheet's field
/// (<see cref="Sheet.PageResources"/>). None in high
/// contrast, which keeps the system's own brushes.
/// </summary>
public static class EditorFade
{
    public const double FadeHeight = 12;

    /// <summary>The box in a cell of its own with its two fades over it. The box goes nowhere else (an element has one
    /// parent).</summary>
    public static Grid Around(TextBox box)
    {
        var top = Overlay(VerticalAlignment.Top);
        var bottom = Overlay(VerticalAlignment.Bottom);
        var host = new Grid();
        host.Children.Add(box);
        host.Children.Add(top);
        host.Children.Add(bottom);
        ScrollViewer? scroll = null;
        uint? painted = null;
        void Update()
        {
            if (scroll is null) return;
            var visible = scroll.ViewportHeight;
            var offset = scroll.VerticalOffset;
            var showTop = !Brand.HighContrast && visible > 0 && offset > 0.5;
            var showBottom = !Brand.HighContrast && visible > 0 && offset + visible < scroll.ExtentHeight - 0.5;
            if (showTop || showBottom)
            {
                var token = Sheet.Field;
                var theme = box.ActualTheme == ElementTheme.Dark ? ElementTheme.Dark : ElementTheme.Light;
                var rgb = theme == ElementTheme.Dark ? token.Dark : token.Light;
                if (painted != rgb)
                {
                    painted = rgb;
                    var fill = Brand.Of(token, theme);
                    top.Fill = Gradient(fill, towardBottom: true);
                    bottom.Fill = Gradient(fill, towardBottom: false);
                }
            }
            top.Visibility = showTop ? Visibility.Visible : Visibility.Collapsed;
            bottom.Visibility = showBottom ? Visibility.Visible : Visibility.Collapsed;
        }
        box.Loaded += (_, _) =>
        {
            if (scroll is null && FirstScrollViewer(box) is { } found)
            {
                scroll = found;
                found.ViewChanged += (_, _) => Update();
                found.SizeChanged += (_, _) => Update();
                if (found.Content is FrameworkElement content) content.SizeChanged += (_, _) => Update();
            }
            Update();
        };
        box.TextChanged += (_, _) => Update();
        box.SizeChanged += (_, _) => Update();
        box.GotFocus += (_, _) => Update();
        box.LostFocus += (_, _) => Update();
        box.ActualThemeChanged += (_, _) => Update();
        return host;
    }

    /// <summary>
    /// <paramref name="scroll"/>, a text on the sheet's control fill that scrolls past its most height, with the same two
    /// fades (WO-187: Try it's result). It goes nowhere else, as a box.
    /// </summary>
    public static Grid Around(ScrollViewer scroll)
    {
        var top = Overlay(VerticalAlignment.Top);
        var bottom = Overlay(VerticalAlignment.Bottom);
        // No edge and no corners of its own: it stands inside the box's padding.
        foreach (var fade in new[] { top, bottom })
        {
            fade.Margin = new Thickness(0);
            fade.RadiusX = fade.RadiusY = 0;
        }
        void Paint()
        {
            var fill = Brand.Of(Sheet.ControlFill, scroll.ActualTheme == ElementTheme.Dark ? ElementTheme.Dark : ElementTheme.Light);
            top.Fill = Gradient(fill, towardBottom: true);
            bottom.Fill = Gradient(fill, towardBottom: false);
        }
        void Update()
        {
            var visible = scroll.ViewportHeight;
            var offset = scroll.VerticalOffset;
            top.Visibility = !Brand.HighContrast && visible > 0 && offset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            bottom.Visibility = !Brand.HighContrast && visible > 0 && offset + visible < scroll.ExtentHeight - 0.5
                ? Visibility.Visible : Visibility.Collapsed;
        }
        Paint();
        scroll.Loaded += (_, _) =>
        {
            Paint();
            Update();
        };
        scroll.ActualThemeChanged += (_, _) => Paint();
        scroll.ViewChanged += (_, _) => Update();
        scroll.SizeChanged += (_, _) => Update();
        if (scroll.Content is FrameworkElement content) content.SizeChanged += (_, _) => Update();
        return new Grid { Children = { scroll, top, bottom } };
    }

    /// <summary>One fade, inside the box's 1 px edge, with the box's corners; never hit, so clicks and scrolling reach the
    /// text under it.</summary>
    private static Rectangle Overlay(VerticalAlignment edge) => new()
    {
        Height = FadeHeight, VerticalAlignment = edge, HorizontalAlignment = HorizontalAlignment.Stretch,
        Margin = new Thickness(1), RadiusX = Sheet.ControlRadius - 1, RadiusY = Sheet.ControlRadius - 1,
        IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };

    /// <summary>From <paramref name="fill"/> at the box's edge to clear toward the text: <paramref name="towardBottom"/>
    /// for the top fade (opaque at its top), otherwise the bottom one (opaque at its bottom).</summary>
    private static LinearGradientBrush Gradient(Color fill, bool towardBottom)
    {
        var clear = fill;
        clear.A = 0;
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1) };
        brush.GradientStops.Add(new GradientStop { Color = towardBottom ? fill : clear, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = towardBottom ? clear : fill, Offset = 1 });
        return brush;
    }

    /// <summary>The box's own scroll view (its template's ContentElement), once it's in the tree.</summary>
    private static ScrollViewer? FirstScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer scroll) return scroll;
            if (FirstScrollViewer(child) is { } found) return found;
        }
        return null;
    }
}

/// <summary>Fluent icon sizes. An icon isn't text: size it with these, not a text role.</summary>
public static class IconSize
{
    public const double Small = 11; // metric: icon.small
    public const double Regular = 13; // metric: icon.regular
    public const double Medium = 16; // metric: icon.medium
    public const double Large = 20; // metric: icon.large
    public const double Hero = 24; // metric: icon.hero
}

/// <summary>Spacing on a 4 px grid.</summary>
public static class Space
{
    public const double XS = 4; // metric: space.xs
    public const double S = 8; // metric: space.s
    public const double M = 12; // metric: space.m
    public const double L = 16; // metric: space.l
    public const double XL = 24; // metric: space.xl
    public const double XXL = 32; // metric: space.xxl
    public const double XXXL = 48; // metric: space.xxxl
}

/// <summary>
/// Corner radii: Windows 11's control and overlay radii, a key cap's, and the app's own card and icon tile (WO-32), the
/// same as macOS' <c>Radius.card</c> and <c>Radius.tile</c>.
/// </summary>
public static class Radius
{
    public const double Control = 4; // metric: radius.control
    public const double Overlay = 8; // metric: radius.overlay
    public const double Keycap = 5; // metric: radius.keycap
    /// <summary>A card's corners: a section's grouped card (<see cref="CardSection"/>), and every <see cref="Card.Make"/>.</summary>
    public const double Group = 12; // metric: radius.card
    /// <summary>A small neutral tile's corners (a chip's); since round 9 a row's glyph has no tile.</summary>
    public const double Tile = 7; // metric: radius.tile
    /// <summary>A <see cref="KeyCapLarge"/>, the 72 × 64 keys of the Shortcut page's picker and the onboarding.</summary>
    public const double KeycapLarge = 10; // metric: radius.keycapLarge
}

/// <summary>
/// Animation timings, as Fluent's ControlFast / ControlNormal / emphasized durations. With <see cref="Reduced"/>, use no
/// motion (an instant change or a <see cref="Quick"/> fade) and skip decorative motion.
/// </summary>
public static class Motion
{
    /// <summary>Hover, press, a "?" appearing.</summary>
    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(83); // metric: motion.quick
    /// <summary>Page content, a card expanding, a list selection (decelerate).</summary>
    public static readonly TimeSpan Standard = TimeSpan.FromMilliseconds(167); // metric: motion.standard
    /// <summary>The capsule appearing and going, an onboarding step changing (with <see cref="EmphasizedEasing"/>).</summary>
    public static readonly TimeSpan Emphasized = TimeSpan.FromMilliseconds(333); // metric: motion.emphasized
    /// <summary>How long a "Copied" / ✓ stays before the control goes back: History, Home's Recent, the tray, Links.</summary>
    public static readonly TimeSpan Feedback = TimeSpan.FromMilliseconds(1500); // metric: motion.feedback
    /// <summary>Between one tile and the next as a row of them comes in (Home's stat and mode tiles); none with <see cref="Reduced"/>.</summary>
    public static readonly TimeSpan EntranceStagger = TimeSpan.FromMilliseconds(40); // metric: motion.entranceStagger
    /// <summary>How long it takes for what was chosen to show: a mode, a tab, an entry in a list (4.0). The one motion of a choice (<see cref="ShowChoice"/>).</summary>
    public static readonly TimeSpan Choice = TimeSpan.FromMilliseconds(180); // metric: motion.choice
    /// <summary>The emphasized curve's control points, for a compositor CubicBezierEasingFunction.</summary>
    public static readonly (float X1, float Y1, float X2, float Y2) EmphasizedEasing = (0.1f, 0.9f, 0.2f, 1f);

    /// <summary>A choice's curve for the compositor, the ease-out <see cref="ShowChoice"/> has: off at once, and to rest slowly.</summary>
    public static Microsoft.UI.Composition.CompositionEasingFunction Decelerate(Microsoft.UI.Composition.Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(0.33f, 1), new System.Numerics.Vector2(0.68f, 1));

    /// <summary>Settings → Accessibility → Visual effects → Animation effects turned off.</summary>
    public static bool Reduced
    {
        get
        {
            try
            {
                return !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Lets what was just chosen (a mode's pane, a tab's page, an entry's detail) come in over <see cref="Choice"/>: call it
    /// once <paramref name="element"/> holds the new content. It starts at half its strength, not at nothing, so holding an
    /// arrow key down in a list doesn't blink. At once with <see cref="Reduced"/>, before it's on screen, and in the pictures.
    /// macOS: <c>Motion.choice</c>.
    /// </summary>
    public static void ShowChoice(FrameworkElement element)
    {
        if (UISnapshots.Active || !element.IsLoaded || Reduced) return;
        var fade = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = 0.5, To = 1, Duration = Choice,
            EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut },
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, element);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
        new Microsoft.UI.Xaml.Media.Animation.Storyboard { Children = { fade } }.Begin();
    }
}

/// <summary>The accent colours used for pills and banners (the macOS system palette).</summary>
public enum Tint { Gray, Blue, Orange, Purple, Green, Indigo, Red, Teal, Brown, Pink, Secondary, Accent, Voice, Caret }

public static class Palette
{
    public static Color Of(Tint tint) => tint switch
    {
        Tint.Gray => Color.FromArgb(255, 142, 142, 147),
        Tint.Blue => Color.FromArgb(255, 0, 122, 255),
        Tint.Orange => Color.FromArgb(255, 255, 149, 0),
        Tint.Purple => Color.FromArgb(255, 175, 82, 222),
        Tint.Green => Color.FromArgb(255, 40, 180, 80),
        Tint.Indigo => Color.FromArgb(255, 88, 86, 214),
        Tint.Red => Color.FromArgb(255, 255, 59, 48),
        Tint.Teal => Color.FromArgb(255, 48, 176, 199),
        Tint.Brown => Color.FromArgb(255, 162, 132, 94),
        Tint.Pink => Color.FromArgb(255, 255, 45, 85),
        // The brand's state roles, following the theme: amber while recording, crimson while processing.
        Tint.Voice => (Brand.VoiceBrush as SolidColorBrush)?.Color ?? Color.FromArgb(255, 0xA8, 0x64, 0x00),
        Tint.Caret => (Brand.CaretBrush as SolidColorBrush)?.Color ?? Color.FromArgb(255, 0xD4, 0x12, 0x39),
        Tint.Accent => Resource<Color>("SystemAccentColor", Color.FromArgb(255, 0, 103, 192)),
        _ => Color.FromArgb(255, 128, 128, 128),
    };

    public static SolidColorBrush Brush(Tint tint, double opacity = 1) =>
        new(Of(tint)) { Opacity = opacity };

    public static Brush Theme(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>
    /// An app resource, theme dictionaries included (App.xaml's Brand brushes, the accent ramp), or
    /// <paramref name="fallback"/> where there's none (high contrast has no Brand brushes).
    /// </summary>
    public static T Resource<T>(string key, T fallback)
    {
        if (Application.Current?.Resources is not { } resources) return fallback;
        if (resources.TryGetValue(key, out var value) && value is T typed) return typed;
        try
        {
            // The indexer looks in the theme and merged dictionaries for the app's theme.
            return resources[key] is T found ? found : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}

/// <summary>
/// The app's icons are Fluent UI System Icons, the ones it uses bundled as one small font (scripts/make-icon-font.py),
/// so they look the same on Windows 10 and 11. Each is drawn for 16, 20 and 24 px, regular and filled.
/// </summary>
public static class Icons
{
    public static FontFamily Font => new("ms-appx:///Assets/Fonts/FluentIcons.ttf#OpenTypeless Fluent Icons");

    /// <summary>The <see cref="Glyphs"/> icon as drawn for the nearest size to <paramref name="size"/>, regular or filled.</summary>
    public static string Glyph(string glyph, double size, bool filled = false)
    {
        if (glyph.Length != 1 || glyph[0] < Glyphs.First || glyph[0] > Glyphs.Last) return glyph;
        var offset = size < 18 ? Glyphs.Size16 : size < 22 ? 0 : Glyphs.Size24;
        if (filled) offset += Glyphs.Filled;
        return ((char)(glyph[0] + offset)).ToString();
    }
}

public static class Ui
{
    public static FontIcon Icon(string glyph, double size, Brush? foreground = null, bool filled = false)
    {
        var icon = new FontIcon { Glyph = Icons.Glyph(glyph, size, filled), FontSize = size, FontFamily = Icons.Font };
        if (foreground != null) icon.Foreground = foreground;
        return icon;
    }

    /// <summary>Changes an icon made by <see cref="Icon"/>, keeping its size.</summary>
    public static void SetGlyph(FontIcon icon, string glyph, bool filled = false) =>
        icon.Glyph = Icons.Glyph(glyph, icon.FontSize, filled);

    /// <summary>A text in a raw size: for files not moved to <see cref="TextRole"/> yet.</summary>
    public static TextBlock Text(string text, double size = 13, FontWeight? weight = null, Brush? foreground = null, bool wrap = false)
    {
        var block = new TextBlock { Text = text, FontSize = size };
        if (weight is { } w) block.FontWeight = w;
        if (foreground != null) block.Foreground = foreground;
        if (wrap) block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>A text in one of the text roles.</summary>
    public static TextBlock Text(string text, TextRole role, Brush? foreground = null, bool wrap = false)
    {
        var block = new TextBlock { Text = text };
        Style(block, role);
        if (foreground != null) block.Foreground = foreground;
        if (wrap) block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    /// <summary>
    /// Sets <paramref name="label"/> down so its baseline is on <paramref name="text"/>'s first one, when the two stand
    /// side by side at the top of a grid row in different sizes (WO-64: Style's "Before"/"After" beside the sample sat
    /// above its line). As macOS' <c>.leadingFirstTextBaseline</c>. Measured once laid out, and again when either
    /// changes size; the label's margin doesn't move either baseline, so this can't loop.
    /// </summary>
    public static void AlignFirstBaseline(TextBlock label, TextBlock text)
    {
        if (label.ActualHeight <= 0 || text.ActualHeight <= 0) return;
        var top = Math.Max(0, Math.Round(text.BaselineOffset - label.BaselineOffset));
        if (Math.Abs(label.Margin.Top - top) > 0.5) label.Margin = new Thickness(label.Margin.Left, top, label.Margin.Right, label.Margin.Bottom);
    }

    /// <summary>
    /// How far <paramref name="end"/>, in the smaller type, is raised off the bottom it shares with <paramref name="name"/> for one
    /// baseline: what the larger type needs more under its line. Both measured on one line, so it's right before they're laid out.
    /// </summary>
    public static double RaiseToBaseline(TextBlock end, TextBlock name)
    {
        static double Under(TextBlock like)
        {
            var probe = new TextBlock { Text = "0", FontFamily = like.FontFamily, FontSize = like.FontSize, FontWeight = like.FontWeight };
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            return probe.DesiredSize.Height - probe.BaselineOffset;
        }
        return Math.Max(0, Math.Round(Under(name) - Under(end)));
    }

    /// <summary>Gives <paramref name="block"/> the role's size, weight and face (and for Reading and Stage, its line height).</summary>
    public static void Style(TextBlock block, TextRole role)
    {
        block.FontSize = SizeOf(role);
        StyleFont(block, role);
        // The sheet's title is set tight (−0.015 em), as the round 11 mockup and macOS' pageTitle.
        if (role == TextRole.PageTitle) block.CharacterSpacing = -15;
        if (role is TextRole.Reading or TextRole.Stage)
        {
            block.LineHeight = role == TextRole.Stage ? 29 : 22;
            block.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
    }

    /// <summary>The role's size: also a control's own text on a sheet (its buttons and pop-ups take the row title's).</summary>
    public static double SizeOf(TextRole role) => role switch // token-exempt: definition
        {
            TextRole.Hero => 40, // metric: text.hero
            TextRole.Display => 40, // metric: text.display
            TextRole.Title => 28, // metric: text.title
            TextRole.Stat => 28, // metric: text.stat
            TextRole.Title2 => 20, // metric: text.title2
            TextRole.Title3 => 16, // metric: text.title3
            TextRole.Headline or TextRole.Body => 14, // metric: text.headline, text.body
            TextRole.Caption => 12, // metric: text.caption
            TextRole.Stage => 17, // metric: text.stage
            TextRole.PageTitle => 22, // metric: text.pageTitle
            TextRole.SectionLabel => 14, // metric: text.sectionLabel
            TextRole.RowTitle => 14, // metric: text.rowTitle
            TextRole.Detail => 12, // metric: text.detail
            _ => 15, // metric: text.reading
        };

    /// <summary>
    /// Gives <paramref name="block"/> the role's face and weight in the UI language (<c>TypelessCore.UiFonts</c>). In
    /// Chinese, Japanese and Korean every role names that language's Windows face after the Segoe face, and headings are
    /// Bold, which those faces have; otherwise headings are SemiBold and only Display and Title name a face (Segoe UI
    /// Variable Display). Windows 10 has no Segoe UI Variable and falls back to Segoe UI by itself.
    /// </summary>
    public static void StyleFont(TextBlock block, TextRole role)
    {
        var language = TypelessCore.Localization.Resolved;
        FollowLanguage(language);
        var font = TypelessCore.UiFonts.For(language, FontRoleOf(role));
        block.FontWeight = font.Weight switch
        {
            TypelessCore.UiFontWeight.Bold => FontWeights.Bold,
            TypelessCore.UiFontWeight.SemiBold => FontWeights.SemiBold,
            _ => FontWeights.Normal,
        };
        if (font.Family is { } family) block.FontFamily = new FontFamily(family);
    }

    private static TypelessCore.UiFontRole FontRoleOf(TextRole role) => role switch
    {
        // The figures take the display face (Segoe UI Variable Display, semibold), a card's title the title2 weight.
        TextRole.Hero or TextRole.Stat or TextRole.Display => TypelessCore.UiFontRole.Display,
        TextRole.Title3 => TypelessCore.UiFontRole.Title2,
        TextRole.Title => TypelessCore.UiFontRole.Title,
        TextRole.Title2 => TypelessCore.UiFontRole.Title2,
        TextRole.Headline or TextRole.SectionLabel => TypelessCore.UiFontRole.Headline,
        TextRole.Body => TypelessCore.UiFontRole.Body,
        TextRole.Caption or TextRole.Detail => TypelessCore.UiFontRole.Caption,
        TextRole.PageTitle => TypelessCore.UiFontRole.Title,
        TextRole.RowTitle => TypelessCore.UiFontRole.Body,
        _ => TypelessCore.UiFontRole.Reading,
    };

    /// <summary>The UI language the controls' face was last set for; null before the first text is styled.</summary>
    private static TypelessCore.AppLanguage? _controlFontLanguage;
    /// <summary>Whether <see cref="FollowLanguage"/> set the controls' face (a Latin language then gives WinUI's back).</summary>
    private static bool _controlFontSet;

    /// <summary>
    /// The controls the app doesn't style through a role (navigation items, buttons, boxes, menus) take their face from
    /// WinUI's <c>ContentControlThemeFontFamily</c>. In Chinese, Japanese and Korean it becomes the text roles' family,
    /// so those controls don't fall back character by character either; Latin languages keep WinUI's own. It is set when
    /// the first text in a new UI language is styled. A language change rebuilds the settings window's navigation and
    /// page (<c>SettingsWindow.OnSettingsChanged</c>), and the Scratchpad builds itself again when it's shown, so their
    /// new controls take it; a control built before the change (the settings search box) keeps its face until restart.
    /// </summary>
    private static void FollowLanguage(TypelessCore.AppLanguage language)
    {
        if (_controlFontLanguage == language) return;
        if (Application.Current?.Resources is not { } resources) return;
        _controlFontLanguage = language;
        const string key = "ContentControlThemeFontFamily";
        try
        {
            if (TypelessCore.UiFonts.ControlFamily(language) is { } family)
            {
                resources[key] = new FontFamily(family);
                _controlFontSet = true;
            }
            else if (_controlFontSet)
            {
                resources.Remove(key);
                _controlFontSet = false;
            }
        }
        catch (Exception)
        {
            // The controls keep WinUI's face; the text roles still name theirs.
        }
    }

    /// <summary>Tooltip plus accessible name, for buttons that show only an icon.</summary>
    public static void Label(FrameworkElement element, string text)
    {
        ToolTipService.SetToolTip(element, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, text);
    }

    public static Brush Secondary => Palette.Theme("TextFillColorSecondaryBrush");
    /// <summary>For glyphs, separators and placeholders only (WO-192): about 3.3:1 in Light, too faint for a text that says something.</summary>
    public static Brush Tertiary => Palette.Theme("TextFillColorTertiaryBrush");
    public static Brush Primary => Palette.Theme("TextFillColorPrimaryBrush");
}

/// <summary>
/// The app's mark as a glyph in one colour: three voice bars running into a text cursor, so what you say becomes text at
/// your cursor. In units of its frame (0…1, y down), the same numbers as macOS' <c>Logo</c>; the bars and the cursor's
/// stem are all <see cref="Stroke"/> wide and centred on y = 0.5. The tray draws it too. The coloured icon is never
/// drawn here: it is a picture (<see cref="AppMark"/>).
/// </summary>
public static class Logo
{
    /// <summary>Centre x and height of each voice bar.</summary>
    public static readonly (double X, double Height)[] Bars = [(0.22, 0.26), (0.37, 0.50), (0.52, 0.34)];

    /// <summary>The text cursor: a stem with a round-ended arm across its top and its bottom.</summary>
    public static readonly (double X, double Height, double Arm, double ArmHeight) Caret = (0.71, 0.62, 0.25, 0.09);

    public const double Stroke = 0.104;

    /// <summary>Horizontal centre of the whole glyph, bars and cursor.</summary>
    public static double CenterX => (Bars[0].X - Stroke / 2 + Caret.X + Caret.Arm / 2) / 2;

    /// <summary>The cursor in a frame of <paramref name="size"/>, one outline.</summary>
    public static Geometry CaretGeometry(double size)
    {
        var (top, bottom) = ((0.5 - Caret.Height / 2) * size, (0.5 + Caret.Height / 2) * size);
        var (left, right) = ((Caret.X - Caret.Arm / 2) * size, (Caret.X + Caret.Arm / 2) * size);
        var (stemLeft, stemRight) = ((Caret.X - Stroke / 2) * size, (Caret.X + Stroke / 2) * size);
        var arm = Caret.ArmHeight * size;
        var end = arm / 2;
        static Windows.Foundation.Point At(double x, double y) => new(x, y);
        PathSegment To(double x, double y) => new LineSegment { Point = At(x, y) };
        PathSegment Round(double x, double y) => new ArcSegment { Point = At(x, y), Size = new Windows.Foundation.Size(end, end), SweepDirection = SweepDirection.Clockwise };
        return new PathGeometry
        {
            Figures =
            {
                new PathFigure
                {
                    StartPoint = At(left + end, top),
                    IsClosed = true,
                    Segments =
                    {
                        To(right - end, top), Round(right - end, top + arm), To(stemRight, top + arm),
                        To(stemRight, bottom - arm), To(right - end, bottom - arm), Round(right - end, bottom),
                        To(left + end, bottom), Round(left + end, bottom - arm), To(stemLeft, bottom - arm),
                        To(stemLeft, top + arm), To(left + end, top + arm), Round(left + end, top),
                    },
                },
            },
        };
    }
}

/// <summary>
/// The app's icon without a plate, beside the app's name: the artwork's own drawing for the pixels it takes on this screen
/// (<c>Assets/Mark</c>, which <c>scripts/app_marks.py</c> takes out of the icon), so its strokes stay on whole pixels
/// at every scale, as the taskbar's do.
/// </summary>
public sealed class AppMark : UserControl
{
    private static readonly int[] Drawings = [16, 20, 24, 32, 40, 48, 64];
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly double _size;
    private int _drawing;

    public AppMark(double size)
    {
        _size = size;
        Width = size;
        Height = size;
        IsTabStop = false;
        IsHitTestVisible = false;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(this, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Content = _image;
        Loaded += (_, _) =>
        {
            Show();
            if (XamlRoot is not { } root) return;
            root.Changed += OnRootChanged;
            _root = root;
        };
        Unloaded += (_, _) =>
        {
            if (_root != null) _root.Changed -= OnRootChanged;
            _root = null;
        };
    }

    private XamlRoot? _root;

    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => Show();

    /// <summary>The smallest drawing with a pixel for each of the screen's.</summary>
    private void Show()
    {
        var pixels = _size * (XamlRoot?.RasterizationScale ?? 1);
        var drawing = Array.Find(Drawings, side => side >= pixels - 0.5);
        if (drawing == 0) drawing = Drawings[^1];
        if (drawing == _drawing) return;
        _drawing = drawing;
        _image.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"ms-appx:///Assets/Mark/{drawing}.png"));
    }
}

/// <summary>
/// The brand's glyph: the three voice bars and the text cursor, in TileSize × TileSize. For empty
/// states, the tray panel's status and the onboarding's finale. <see cref="Animated"/> plays it once as it loads: the
/// bars rise one after another, then the caret blinks once. With <see cref="Motion.Reduced"/> it is drawn finished.
/// </summary>
public sealed class VoiceBars : UserControl
{
    private double _tileSize = 24;
    private Brush? _barBrush;
    private Brush? _caretBrush;
    private readonly List<Rectangle> _bars = [];
    private Microsoft.UI.Xaml.Shapes.Path? _caret;
    private bool _played;

    public VoiceBars()
    {
        IsTabStop = false;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(this, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Render();
        Loaded += (_, _) => Play();
    }

    public double TileSize { get => _tileSize; set { _tileSize = value; Render(); } }

    /// <summary>The bars' brush; ink unless set.</summary>
    public Brush BarBrush { get => _barBrush ?? Brand.InkBrush; set { _barBrush = value; Render(); } }

    /// <summary>The caret's brush; ink unless set.</summary>
    public Brush CaretBrush { get => _caretBrush ?? Brand.InkBrush; set { _caretBrush = value; Render(); } }

    /// <summary>Whether it plays once as it loads.</summary>
    public bool Animated { get; set; }

    private void Render()
    {
        var size = _tileSize;
        var canvas = new Canvas { Width = size, Height = size };
        _bars.Clear();
        foreach (var bar in Logo.Bars)
        {
            var rectangle = Capsule(bar, size, BarBrush);
            _bars.Add(rectangle);
            canvas.Children.Add(rectangle);
        }
        _caret = new Microsoft.UI.Xaml.Shapes.Path { Data = Logo.CaretGeometry(size), Fill = CaretBrush };
        canvas.Children.Add(_caret);
        Content = canvas;
    }

    private static Rectangle Capsule((double X, double Height) item, double size, Brush fill)
    {
        var width = Logo.Stroke * size;
        var capsule = new Rectangle { Width = width, Height = item.Height * size, RadiusX = width / 2, RadiusY = width / 2, Fill = fill };
        Canvas.SetLeft(capsule, (item.X - Logo.Stroke / 2) * size);
        Canvas.SetTop(capsule, (0.5 - item.Height / 2) * size);
        return capsule;
    }

    /// <summary>The bars rise from 0.3 of their height, 60 ms apart, on the emphasized curve; then the caret blinks.</summary>
    private void Play()
    {
        if (!Animated || _played || Motion.Reduced || _caret == null) return;
        _played = true;
        var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(this).Compositor;
        var (x1, y1, x2, y2) = Motion.EmphasizedEasing;
        var easing = compositor.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(x1, y1), new System.Numerics.Vector2(x2, y2));
        for (var i = 0; i < _bars.Count; i++)
        {
            var bar = _bars[i];
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(bar);
            visual.CenterPoint = new System.Numerics.Vector3((float)(bar.Width / 2), (float)(bar.Height / 2), 0);
            var rise = compositor.CreateScalarKeyFrameAnimation();
            rise.InsertKeyFrame(0f, 0.3f);
            rise.InsertKeyFrame(1f, 1f, easing);
            rise.Duration = Motion.Emphasized;
            rise.DelayTime = TimeSpan.FromMilliseconds(60 * i);
            rise.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
            visual.StartAnimation("Scale.Y", rise);
        }
        var caret = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(_caret);
        var blink = compositor.CreateScalarKeyFrameAnimation();
        blink.InsertKeyFrame(0f, 1f);
        blink.InsertKeyFrame(0.5f, 0.15f);
        blink.InsertKeyFrame(1f, 1f);
        blink.Duration = TimeSpan.FromMilliseconds(500);
        blink.DelayTime = TimeSpan.FromMilliseconds(60 * (_bars.Count - 1)) + Motion.Emphasized;
        caret.StartAnimation("Opacity", blink);
    }
}

/// <summary>
/// A grouped container with a hairline border: Windows 11's card fill and stroke, with the app's card corners (WO-32,
/// <see cref="OpenTypeless.UI.Radius.Group"/>, the same 12 as macOS), so a section's card, Home's and History's match.
/// </summary>
public static class Card
{
    /// <summary>Windows 11's control corner radius (ControlCornerRadius): a landing's fill on a section title, controls.</summary>
    public static CornerRadius Radius => Palette.Resource("ControlCornerRadius", new CornerRadius(4));

    /// <summary>A card's corners (<see cref="OpenTypeless.UI.Radius.Group"/>): every card's, Home's included.</summary>
    public static CornerRadius LargeRadius => new(OpenTypeless.UI.Radius.Group);

    /// <summary>A card. <paramref name="large"/> is kept for the pages that ask for it; every card now has the same corners.</summary>
    public static Border Make(UIElement? child = null, bool large = false) => new()
    {
        Background = Sheet.PanelBrush,
        BorderBrush = Sheet.PanelBorderBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = LargeRadius,
        Child = child,
    };

    /// <summary>A feature card's padding, all round (round 9).</summary>
    public const double FeaturePadding = 20;
}

/// <summary>
/// A "?" beside a title, holding what the page doesn't spell out. Pointing at it shows the text in a tooltip; clicking
/// keeps it open in a flyout, for reading at leisure (and for the keyboard and Narrator).
/// </summary>
public sealed class HelpTip : UserControl
{
    private readonly TextBlock _body = Ui.Text("", TextRole.Body, wrap: true);
    private readonly Button _button;
    private string? _topic;

    public HelpTip()
    {
        _body.MaxWidth = 300;
        _button = new Button
        {
            // Secondary, not tertiary: a "?" has to be seen (WO-223: at least 3:1, as macOS').
            Content = Ui.Icon(Glyphs.Help, IconSize.Regular, Ui.Secondary),
            Padding = new Thickness(3),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The pop-up is made on the first click: every row has a "?" (most of them hidden), and a page made all of theirs
        // up front as it opened.
        _button.Click += (_, _) =>
        {
            _flyout ??= new Flyout { Content = _body };
            _flyout.ShowAt(_button);
        };
        _button.GotFocus += (_, _) => { _focused = true; UpdateOpacity(); };
        _button.LostFocus += (_, _) => { _focused = false; UpdateOpacity(); };
        Content = _button;
        UpdateName();
    }

    private Flyout? _flyout;
    private bool _revealed = true;
    private bool _focused;

    /// <summary>
    /// False keeps the "?" out of sight until this turns true (a row's tip shows while the pointer is over the row, so a
    /// page of rows isn't a column of question marks). It's still there for the keyboard and Narrator, and shows while focused.
    /// </summary>
    public bool Revealed
    {
        get => _revealed;
        set
        {
            _revealed = value;
            UpdateOpacity();
        }
    }

    private void UpdateOpacity() => _button.Opacity = _revealed || _focused ? 1 : 0;

    public HelpTip(string text, string? topic = null) : this()
    {
        Topic = topic;
        Text = text;
    }

    public string Text
    {
        get => _body.Text;
        set
        {
            _body.Text = value;
            ToolTipService.SetToolTip(_button, value);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_button, value);
        }
    }

    /// <summary>What it explains, which Narrator says.</summary>
    public string? Topic
    {
        get => _topic;
        set
        {
            _topic = value;
            UpdateName();
        }
    }

    private void UpdateName() => Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
        _button, _topic is { } topic ? L($"关于「{topic}」", $"About {topic}") : L("说明", "More information"));
}

/// <summary>A title with its explanation behind a "?"; the "?" shows once there's something to say.</summary>
internal sealed class TitleLine : UserControl
{
    public readonly TextBlock Label;
    /// <summary>The "?", made with the first explanation (4.0): most titles have none, and every row has a title.</summary>
    private HelpTip? _help;
    private bool _helpRevealed = true;
    private readonly TitleLinePanel _line;

    public TitleLine(TextBlock label)
    {
        Label = label;
        label.VerticalAlignment = VerticalAlignment.Center;
        // A title longer than the room a wide control leaves wraps onto a second line, as in Windows 11 Settings,
        // rather than being cut mid-glyph: it's measured at the room there is. Aligned left, the line is only as wide as
        // its text, so a short title keeps its "?" right after it; a wrapped one has the "?" beside its last line.
        label.TextWrapping = TextWrapping.Wrap;
        HorizontalAlignment = HorizontalAlignment.Left;
        _line = new TitleLinePanel(label);
        Content = _line;
    }

    /// <summary>
    /// How far the "?" may reach past the title's column (into the gap before the row's control) rather than push the
    /// title's last word onto a line of its own (WO-67). 0, the default, never.
    /// </summary>
    public double HelpHang { get => _line.Hang; set => _line.Hang = value; }

    /// <summary>Whether the "?" is in sight; see <see cref="HelpTip.Revealed"/>.</summary>
    public bool HelpRevealed
    {
        get => _helpRevealed;
        set
        {
            _helpRevealed = value;
            if (_help != null) _help.Revealed = value;
        }
    }

    public string? Help
    {
        get => _help is { Visibility: Visibility.Visible } help ? help.Text : null;
        set
        {
            if (_help == null)
            {
                if (string.IsNullOrEmpty(value)) return;
                _help = new HelpTip { VerticalAlignment = VerticalAlignment.Bottom, Revealed = _helpRevealed };
                _line.Tip = _help;
            }
            _help.Topic = Label.Text;
            _help.Text = value ?? "";
            _help.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}

/// <summary>
/// <see cref="TitleLine"/>'s layout: the title, and its "?" 3 px after the title's last line, at the bottom. The "?" takes
/// its room from the title's width, unless that alone would put a word on a line of its own: then, when the "?" fits in
/// <see cref="Hang"/> past the column's edge, the title takes the whole width and the "?" reaches past it (it shows
/// only while the pointer is over the row, in the gap before the row's control).
/// </summary>
internal sealed class TitleLinePanel : Panel
{
    private const double HelpGap = 3;
    private readonly TextBlock _label;
    private FrameworkElement? _help;
    private double _hang;

    public TitleLinePanel(TextBlock label)
    {
        _label = label;
        Children.Add(label);
    }

    /// <summary>The "?", once the title has one. Set once.</summary>
    public FrameworkElement Tip
    {
        set
        {
            _help = value;
            Children.Add(value);
        }
    }

    public double Hang
    {
        get => _hang;
        set
        {
            if (Math.Abs(_hang - value) < 0.01) return;
            _hang = value;
            InvalidateMeasure();
        }
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        _help?.Measure(new Windows.Foundation.Size(double.PositiveInfinity, availableSize.Height));
        var helpWidth = _help is { Visibility: Visibility.Visible } ? _help.DesiredSize.Width + HelpGap : 0;
        var width = availableSize.Width;
        if (double.IsFinite(width) && helpWidth > 0)
        {
            var beside = Math.Max(0, width - helpWidth);
            _label.Measure(new Windows.Foundation.Size(beside, availableSize.Height));
            var besideHeight = _label.DesiredSize.Height;
            if (_hang > 0)
            {
                _label.Measure(new Windows.Foundation.Size(width, availableSize.Height));
                var whole = _label.DesiredSize;
                // The "?" alone put a word on another line, and it fits in the hang: keep the title's lines.
                var fewerLines = whole.Height < besideHeight - 0.5;
                if (!(fewerLines && whole.Width + helpWidth <= width + _hang))
                {
                    _label.Measure(new Windows.Foundation.Size(beside, availableSize.Height));
                }
            }
        }
        else
        {
            _label.Measure(new Windows.Foundation.Size(double.IsFinite(width) ? width : double.PositiveInfinity, availableSize.Height));
        }
        var label = _label.DesiredSize;
        var desiredWidth = label.Width + helpWidth;
        if (double.IsFinite(width)) desiredWidth = Math.Min(width, desiredWidth);
        var height = Math.Max(label.Height, helpWidth > 0 ? _help!.DesiredSize.Height : 0);
        return new Windows.Foundation.Size(desiredWidth, height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var label = _label.DesiredSize;
        _label.Arrange(new Windows.Foundation.Rect(0, Math.Max(0, (finalSize.Height - label.Height) / 2), label.Width, label.Height));
        if (_help is { Visibility: Visibility.Visible })
        {
            var help = _help.DesiredSize;
            _help.Arrange(new Windows.Foundation.Rect(label.Width + HelpGap, Math.Max(0, finalSize.Height - help.Height), help.Width, help.Height));
        }
        else
        {
            _help?.Arrange(new Windows.Foundation.Rect(0, 0, 0, 0));
        }
        return finalSize;
    }
}

/// <summary>
/// A group of settings under a label (<see cref="Sheet"/>): the label in <see cref="TextRole.SectionLabel"/> and ink,
/// <see cref="Sheet.LabelGap"/> above the panel its rows stand in. Label, panel and footer start at one edge, the page
/// title's. What isn't operated but read stands open on the page instead, under a <see cref="PartHeading"/>.
/// <see cref="Help"/> explains the section; the footer is for what needs noticing now, such as a warning.
/// </summary>
public sealed class CardSection : UserControl
{
    private readonly TitleLine _title = new(Ui.Text("", TextRole.SectionLabel, Sheet.PrimaryBrush));
    private readonly TextBlock _footer = Ui.Text("", TextRole.Detail, foreground: Sheet.SecondaryBrush, wrap: true);
    /// <summary>The soft fill behind the title while the section is landed on (<see cref="Land"/>), made by the first landing.</summary>
    private LandingHighlight? _highlight;

    public CardSection()
    {
        _footer.Margin = new Thickness(0, Space.XS, 0, 0);
        _footer.Visibility = Visibility.Collapsed;
        // 3.0: the rows stand in a rounded panel (Sheet.Panel, a 1 px edge), PanelInset in from its sides; the label over it on the panel's edge, which
        // is the page's. The same as macOS' CardSection.
        var card = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            // With no line between the rows, a step more room round them than between them.
            Padding = new Thickness(Sheet.PanelInset, Space.S, Sheet.PanelInset, Space.S),
        };
        Body = new SectionBody(card);
        // The title over its highlight, which reaches a little past it on every side.
        // As tall with a "?" as without, so two sections side by side start on one line (4.10: Words' stood 1 px apart).
        Heading = new Grid { Children = { _title }, MinHeight = HeadingHeight };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(_title.Label, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        _title.VerticalAlignment = VerticalAlignment.Center;
        _stack = new StackPanel { Spacing = Sheet.LabelGap, Children = { Heading, card, _footer } };
        Content = _stack;
    }

    private readonly StackPanel _stack;
    private const double HeadingHeight = 20;

    /// <summary>
    /// What stands between the title and the panel as a card of its own (a mode's <see cref="Stage"/>), <see cref="Space.L"/> over
    /// the panel. Set once.
    /// </summary>
    internal FrameworkElement Lead
    {
        set
        {
            value.Margin = new Thickness(0, 0, 0, Space.L - Sheet.LabelGap);
            _stack.Children.Insert(1, value);
        }
    }

    /// <summary>What stands at the end of the title's line, over the panel's trailing edge (4.0: the vocabulary's Import and Export). Set once.</summary>
    internal FrameworkElement Accessory
    {
        set
        {
            var heading = (Grid)Heading;
            heading.ColumnSpacing = Space.M;
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _title.VerticalAlignment = VerticalAlignment.Center;
            value.VerticalAlignment = VerticalAlignment.Center;
            // The line stays as tall as the labels beside it that have none.
            value.Margin = new Thickness(0, -Space.S, 0, -Space.S);
            Grid.SetColumn(value, 1);
            heading.Children.Add(value);
        }
    }

    /// <summary>The section title, for landing on the section (<see cref="PageBase.Land"/>).</summary>
    internal FrameworkElement Heading { get; }

    /// <summary>Lights the title with the soft selection; it fades after a moment unless <paramref name="hold"/>.</summary>
    public void Land(bool hold = false)
    {
        if (_highlight == null)
        {
            _highlight = new LandingHighlight(new Thickness(-Space.S, -Space.XS, -Space.S, -Space.XS), Card.Radius);
            ((Grid)Heading).Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }

    public string Title { get => _title.Label.Text; set => _title.Label.Text = value; }

    public string? Help { get => _title.Help; set => _title.Help = value; }

    public string? Footer
    {
        get => _footer.Text;
        set
        {
            _footer.Text = value ?? "";
            _footer.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>The rows, all on the section's one card.</summary>
    public SectionBody Body { get; }
}

/// <summary>
/// The heading of a part that stands open on the page, with no panel: <see cref="Title"/> in <see cref="TextRole.Title3"/>
/// and ink at the page's edge, <see cref="HeadingGap"/> over what follows, which needs no gap of its own. At the line's end, on the title's baseline, what
/// <c>trailing</c> says: with an <c>action</c>, the way to all of it ("History ›": the "›" is drawn
/// here, the words come without); with none, a quiet fact. Between two parts stand <see cref="Sheet.PartGap"/>. What's
/// operated stands in a <see cref="CardSection"/>. The same as macOS' <c>PartHeading</c>.
/// </summary>
public sealed class PartHeading : UserControl
{
    private readonly TextBlock _title = Ui.Text("", TextRole.Title3, Sheet.PrimaryBrush);
    private readonly TextBlock? _end;
    private readonly Button? _link;

    public PartHeading(string title, string? trailing = null, Action? action = null)
    {
        IsTabStop = false;
        Title = title;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.VerticalAlignment = VerticalAlignment.Top;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(_title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        var line = new Grid
        {
            ColumnSpacing = Space.L,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { _title },
        };
        if (trailing != null)
        {
            FrameworkElement end;
            if (action != null)
            {
                _link = Sheet.Link(trailing + "\u00A0›", action);
                // The line's height is the title's; what can be hit is more, by the link's own padding.
                _link.MinHeight = 0;
                _link.Height = double.NaN;
                _link.VerticalAlignment = VerticalAlignment.Stretch;
                _link.VerticalContentAlignment = VerticalAlignment.Top;
                _link.Margin = new Thickness(-Space.XS);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_link, trailing);
                _end = (TextBlock)_link.Content;
                end = _link;
            }
            else
            {
                _end = Ui.Text(trailing, TextRole.Detail, Sheet.SecondaryBrush);
                _end.VerticalAlignment = VerticalAlignment.Top;
                end = _end;
            }
            Grid.SetColumn(end, 1);
            line.Children.Add(end);
            _title.SizeChanged += (_, _) => AlignEnd();
            _end.SizeChanged += (_, _) => AlignEnd();
        }
        line.Margin = new Thickness(0, 0, 0, HeadingGap);
        Content = line;
    }

    /// <summary>Between the title and what it's over.</summary>
    private const double HeadingGap = Space.M;

    public string Title { get => _title.Text; set => _title.Text = value; }

    /// <summary>Sets what stands at the end down to the title's baseline, once both are laid out: the link by its padding.</summary>
    private void AlignEnd()
    {
        if (_end is not { } end) return;
        if (_link is not { } link)
        {
            Ui.AlignFirstBaseline(end, _title);
            return;
        }
        if (end.ActualHeight <= 0 || _title.ActualHeight <= 0) return;
        var top = Space.XS + Math.Max(0, Math.Round(_title.BaselineOffset - end.BaselineOffset));
        if (Math.Abs(link.Padding.Top - top) > 0.5) link.Padding = new Thickness(Space.XS, top, Space.XS, 0);
    }
}

/// <summary>
/// A section's rows, one under the other with no line between (docs/DESIGN-LANGUAGE.md): each has room of its own, and the
/// panel says what belongs together. They take the sheet's look (<see cref="CardRow.SheetLook"/>); with none showing, the
/// panel goes too.
/// </summary>
public sealed class SectionBody
{
    private readonly Border _card;
    private readonly StackPanel _rows = new();
    private readonly List<Item> _items = [];

    /// <summary>A row on the card: the row, what holds it, and its visibility callback.</summary>
    private sealed record Item(UIElement Element, Grid Holder, long Token);

    internal SectionBody(Border card)
    {
        _card = card;
        _card.Child = _rows;
        Restyle();
    }

    /// <summary>How many have been added since the last <see cref="Clear"/>.</summary>
    public int Count { get; private set; }

    public void Add(UIElement element)
    {
        Count++;
        CardRow.UseSheetLook(element);
        var holder = new Grid { Visibility = element.Visibility };
        holder.Children.Add(element);
        var token = element.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (sender, _) =>
        {
            holder.Visibility = ((UIElement)sender).Visibility;
            Restyle();
        });
        _items.Add(new Item(element, holder, token));
        _rows.Children.Add(holder);
        Restyle();
    }

    public void Remove(UIElement element)
    {
        if (_items.FirstOrDefault(item => ReferenceEquals(item.Element, element)) is not { } found) return;
        Detach(found);
        _rows.Children.Remove(found.Holder);
        _items.Remove(found);
        Count = Math.Max(0, Count - 1);
        Restyle();
    }

    public void Clear()
    {
        // Rows are added again after a rebuild, and a row can only have one parent.
        foreach (var item in _items) Detach(item);
        _items.Clear();
        _rows.Children.Clear();
        Count = 0;
        Restyle();
    }

    private static void Detach(Item item)
    {
        item.Element.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, item.Token);
        item.Holder.Children.Remove(item.Element);
    }

    /// <summary>The panel only while a row shows.</summary>
    private void Restyle() =>
        _card.Visibility = _items.Exists(item => item.Holder.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// A section's list of rows that never grows without bound (WO-51), as macOS' <c>BoundedList</c>: up to
/// <see cref="MaxHeightDefault"/> it is the rows, as the section's other rows are; past it, it
/// scrolls inside the panel (the scroll bar at the panel's edge), with a fade over the edge that has more rows past it.
/// From <see cref="SearchFrom"/> rows it has a search field over it (<see cref="TypelessCore.ListFilter"/> keeps the rows it finds),
/// unless the page says which rows show, from a field of its own (<see cref="Set"/> and <see cref="Show"/>: Words). Added to a
/// <see cref="SectionBody"/> as one item. Rows that open in place stay in the list; give such a list <see cref="TallMaxHeight"/>. A page keeps its
/// proportions with 5 terms or 100, 3 apps or 40, and in two columns a long list doesn't stretch its column.
/// </summary>
/// <remarks>
/// WO-215: rows given as a <see cref="LazyRow"/> are made as they come near what can be seen, and only they are in the
/// window: a <see cref="RowsPanel"/> puts each at its place, and one that's gone out of sight shows another item instead of a
/// new one being made (<see cref="LazyRow.Reuses"/>; <see cref="TypelessCore.ListRows"/> says which). What can be seen is made at once, the
/// rows a list's height past each edge a few at a time while nothing else is to do (<see cref="Fill"/>). A list of up to
/// <see cref="LazyFrom"/> rows, and any list while a screen reader listens, gets all of them that way. The snapshots get
/// all of it at once.
/// </remarks>
public sealed class BoundedList : UserControl
{
    /// <summary>The most a list shows before it scrolls inside its panel: about seven rows, so the row cut by the edge says there is more.</summary>
    public const double MaxHeightDefault = 340; // metric: list.maxHeight
    /// <summary>A list whose rows open in place (a provider's key, an app's settings, a snippet's editor): room for one open row.</summary>
    public const double TallMaxHeight = 520; // metric: list.maxHeightTall
    /// <summary>From this many rows a list has a search field over it.</summary>
    public const int SearchFrom = 9; // metric: list.searchFrom
    /// <summary>The fade over an edge with more rows past it.</summary>
    public const double EdgeFade = 24; // metric: list.edgeFade

    /// <summary>Past this many rows, only those near what can be seen are made (WO-190).</summary>
    public const int LazyFrom = 60; // metric: list.lazyFrom

    /// <summary>How far past what can be seen rows are made at once: two rows, for a small turn of the wheel.</summary>
    private const double JustPast = 2 * Sheet.RowMinHeight;
    /// <summary>How many of the others are made at a time.</summary>
    private const int Chunk = 6;
    /// <summary>The same while a screen reader waits for all of them.</summary>
    private const int ReaderChunk = 20;

    /// <summary>
    /// A row not made yet (<see cref="Set"/>, <see cref="Add(LazyRow, string)"/>): <paramref name="Id"/> its own,
    /// <paramref name="Drawn"/> all that it shows (as long as that's the same, <see cref="Set"/> leaves the row that's there),
    /// <paramref name="Height"/> about how tall it is, whose room it has until <paramref name="Make"/> makes it.
    /// <paramref name="Make"/> is given a row of this list's that isn't needed any more, if there's one, to show this in and
    /// return (<see cref="Reuses"/>), or null: then it makes one.
    /// </summary>
    public sealed record LazyRow(string Id, string Drawn, double Height, Func<UIElement?, UIElement> Make)
    {
        /// <summary>Its row can show another item of the list later, and is given to that one's <see cref="Make"/>. Off, a row made stays.</summary>
        public bool Reuses { get; init; }

        /// <summary>Tells the row which it is of how many that show ("12 of 1,000", for a screen reader).</summary>
        public Action<UIElement, int, int>? Place { get; init; }
    }

    /// <summary>An item of the list: what its row is made from, or the row it was given, and the text the search finds it by.</summary>
    private sealed class Entry(string id, string key, double estimate)
    {
        public string Id { get; } = id;
        /// <summary>What it's made from; null for a row given made.</summary>
        public LazyRow? Lazy { get; set; }
        /// <summary>Its row in the panel, in sight or not; null while it has none.</summary>
        public Slot? Row { get; set; }
        /// <summary>The search, or the page, leaves it in the list.</summary>
        public bool Shown { get; set; }
        /// <summary>Its row is needed now (<see cref="Fill"/>).</summary>
        public bool Wanted { get; set; }
        /// <summary>Its place among the rows that show.</summary>
        public int Index { get; set; }
        /// <summary>Its row shows what it was before (<see cref="Set"/>).</summary>
        public bool Stale { get; set; }
        /// <summary>About how tall it is.</summary>
        public double Estimate { get; set; } = estimate;
        /// <summary>How tall it was as last laid out; 0: never.</summary>
        public double Measured { get; set; }

        private TypelessCore.ListFilter.Folded? _folded;
        /// <summary>The text the search finds it by, folded once.</summary>
        public TypelessCore.ListFilter.Folded Folded => _folded ??= new TypelessCore.ListFilter.Folded(key);
    }

    /// <summary>
    /// A row in the panel: the row and what holds it. What's set is kept here too, so nothing asks or tells
    /// WinUI what's as it was (WO-208).
    /// </summary>
    private sealed class Slot
    {
        public Slot(Entry entry, UIElement row, bool isFixed)
        {
            Entry = entry;
            Row = row;
            IsFixed = isFixed;
            Holder = new Grid { Children = { row } };
        }

        /// <summary>What it shows; null once that has left the list or has another row.</summary>
        public Entry? Entry { get; set; }
        public UIElement Row { get; private set; }
        public Grid Holder { get; }
        /// <summary>It never shows another item: a row given made, or one that can't (<see cref="LazyRow.Reuses"/>).</summary>
        public bool IsFixed { get; }
        public bool Shown { get; private set; } = true;
        /// <summary>Which it was told it is, of how many.</summary>
        public (int, int) Place { get; set; }

        public void Show(bool shown)
        {
            if (shown == Shown) return;
            Shown = shown;
            Holder.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Another row in place of the one there.</summary>
        public void Put(UIElement row)
        {
            Place = default;
            if (ReferenceEquals(row, Row)) return;
            Holder.Children.Remove(Row);
            Holder.Children.Insert(0, row);
            Row = row;
        }
    }

    private readonly List<Entry> _entries = [];
    /// <summary>The items that show, in their order.</summary>
    private List<Entry> _shown = [];
    /// <summary>The panel's children, in their order: the rows made, those out of sight for later among them.</summary>
    private readonly List<Slot> _slots = [];
    private readonly RowsPanel _panel;
    /// <summary>What an item not laid out yet will be, by its estimate: the least that one like it was.</summary>
    private readonly Dictionary<double, double> _typical = [];
    /// <summary>The rows' heights together while they're added one after the other.</summary>
    private double _added;
    /// <summary>The item the page asked to have made (<see cref="Make"/>), until something else shows.</summary>
    private string? _requested;
    /// <summary>The next few rows are to be made once there's nothing else to do.</summary>
    private bool _more;
    private bool _filling;
    private readonly ScrollViewer _scroll;
    private readonly Rectangle _topFade = Fade();
    private readonly Rectangle _bottomFade = Fade();
    private readonly TextBox? _search;
    private readonly Grid? _searchRow;
    private readonly TextBlock _empty = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly Grid _emptyRow;
    /// <summary>The rows that show, of a list whose page says so (<see cref="Show"/>): no field of the list's own. Null: the search says.</summary>
    private IReadOnlySet<string>? _only;
    private string _query = "";
    /// <summary>How tall the list gets before it scrolls; it ends partway into a row under that (<see cref="UpdateCut"/>).</summary>
    private readonly double _maxHeight;

    /// <param name="searchPrompt">The search field's placeholder; null: never a field of its own.</param>
    /// <param name="maxHeight">How tall the list gets before it scrolls.</param>
    public BoundedList(string? searchPrompt = null, double maxHeight = MaxHeightDefault)
    {
        IsTabStop = false;
        _maxHeight = maxHeight;
        _panel = new RowsPanel(MeasureRows, ArrangeRows);
        _emptyRow = new Grid { MinHeight = Sheet.RowMinHeight, Visibility = Visibility.Collapsed, Children = { _empty } };
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Padding = new Thickness(Sheet.PanelInset, 0, Sheet.PanelInset, 0), Children = { _panel, _emptyRow } },
            MaxHeight = maxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsTabStop = false,
        };
        // The scroll bar stands at the panel's edge, and a row's fill isn't cut: the list takes the panel's inset back,
        // and its rows keep it.
        _topFade.VerticalAlignment = VerticalAlignment.Top;
        _bottomFade.VerticalAlignment = VerticalAlignment.Bottom;
        var viewport = new Grid
        {
            Margin = new Thickness(-Sheet.PanelInset, 0, -Sheet.PanelInset, 0),
            Children = { _scroll, _topFade, _bottomFade },
        };
        _scroll.ViewChanged += (_, _) =>
        {
            Fill();
            UpdateFades();
        };
        _scroll.SizeChanged += (_, _) => UpdateFades();
        _panel.SizeChanged += (_, _) =>
        {
            // The rows' own heights are known now.
            Fill();
            UpdateCut();
            UpdateFades();
        };
        ActualThemeChanged += (_, _) => PaintFades();
        Loaded += (_, _) =>
        {
            PaintFades();
            Fill();
        };

        var stack = new StackPanel();
        if (searchPrompt != null)
        {
            _search = new TextBox
            {
                PlaceholderText = searchPrompt,
                FontSize = Ui.SizeOf(TextRole.RowTitle),
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_search, searchPrompt);
            _search.TextChanged += (_, _) => Apply(_search.Text);
            _search.KeyDown += (_, e) =>
            {
                if (e.Key != Windows.System.VirtualKey.Escape || _search.Text.Length == 0) return;
                _search.Text = "";
                e.Handled = true;
            };
            _searchRow = new Grid
            {
                Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding),
                Visibility = Visibility.Collapsed,
                Children = { Sheet.SearchField(_search) },
            };
            stack.Children.Add(_searchRow);
        }
        stack.Children.Add(viewport);
        Content = stack;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>How many rows the list holds, shown or not.</summary>
    public int Count => _entries.Count;

    /// <summary>Whether the list's own search field shows: long enough, or something is typed in it.</summary>
    private bool Searching => _only == null && _search != null && (_entries.Count >= SearchFrom || _query.Trim().Length > 0);

    /// <summary>
    /// Adds a row at the end; <paramref name="searchKey"/> is what the search finds it by. Nothing typed, the rows there
    /// already stay as they are, so a page adding N rows does N rows' work (WO-190: it was N²/2).
    /// </summary>
    public void Add(UIElement row, string searchKey = "")
    {
        CardRow.UseSheetLook(row);
        var entry = new Entry("", searchKey, Sheet.RowMinHeight);
        var slot = entry.Row = new Slot(entry, row, isFixed: true);
        _slots.Add(slot);
        _panel.Children.Add(slot.Holder);
        Add(entry);
    }

    /// <summary>
    /// A row at the end that's made as it comes near what can be seen (WO-208), for a list with a search field of its own.
    /// </summary>
    public void Add(LazyRow row, string searchKey) => Add(new Entry(row.Id, searchKey, row.Height) { Lazy = row });

    private void Add(Entry entry)
    {
        var searched = Searching;
        _entries.Add(entry);
        // The first row has no line over it and shows the list, and the search field comes over all of them. Any other is
        // shown as it is, a line over it; the cut follows as it's laid out.
        if (_entries.Count == 1 || _query.Trim().Length > 0 || _only != null || Searching != searched)
        {
            Apply(_query);
            return;
        }
        entry.Shown = true;
        entry.Index = _shown.Count;
        _shown.Add(entry);
        // Out of sight, it waits for the list to be laid out.
        if (_added < (UISnapshots.Active ? 2 : 1) * _maxHeight + JustPast) Fill();
        _added += HeightOf(entry);
        InvalidateRows();
    }

    /// <summary>
    /// The list's rows, all at once (WO-190), in place of <see cref="Add(LazyRow, string)"/> for a list whose page says which show
    /// (<see cref="Show"/>, which draws them). A row there already that shows the same stays, wherever it goes, so one
    /// removed takes out one row and one added makes one.
    /// </summary>
    public void Set(IReadOnlyList<LazyRow> rows)
    {
        var known = new Dictionary<string, Entry>(_entries.Count, StringComparer.Ordinal);
        foreach (var entry in _entries) known.TryAdd(entry.Id, entry);
        var entries = new List<Entry>(rows.Count);
        foreach (var row in rows)
        {
            if (known.Remove(row.Id, out var there))
            {
                if (there.Lazy?.Drawn != row.Drawn)
                {
                    there.Stale = true;
                    there.Measured = 0;
                    there.Estimate = row.Height;
                }
                there.Lazy = row;
            }
            else
            {
                there = new Entry(row.Id, "", row.Height) { Lazy = row };
            }
            entries.Add(there);
        }
        // What's left isn't in the list any more: its row is free for another.
        foreach (var gone in known.Values)
        {
            if (gone.Row is not { } slot) continue;
            gone.Row = null;
            slot.Entry = null;
            if (slot.IsFixed) TakeOut(_slots.IndexOf(slot));
        }
        _entries.Clear();
        _entries.AddRange(entries);
        _shown = [];
    }

    /// <summary>Shows the rows of <see cref="Set"/> whose ID is one of <paramref name="ids"/>.</summary>
    public void Show(IReadOnlySet<string> ids)
    {
        // The same ones as now (a keystroke that finds what the last one found).
        if (_only != null && _shown.Count > 0 && _shown.Count == ids.Count && _shown.TrueForAll(entry => ids.Contains(entry.Id))) return;
        _only = ids;
        Apply("");
    }

    /// <summary>The row with <paramref name="id"/>, made now, in sight or not: the focus goes to it. Null when it doesn't show.</summary>
    public UIElement? Make(string id)
    {
        if (_shown.Find(entry => entry.Id == id) is not { } entry) return null;
        _requested = id;
        Fill();
        return entry.Row?.Row;
    }

    private double HeightOf(Entry entry) =>
        entry.Measured > 0 ? entry.Measured : _typical.TryGetValue(entry.Estimate, out var height) ? height : entry.Estimate;

    /// <summary>
    /// Has the rows that are needed in the panel, each showing its item, and the others out of sight or showing one that is:
    /// what can be seen and <see cref="JustPast"/> past it, always; with <paramref name="more"/> a few more of those a list's
    /// height past each edge (the next Tab, or a turn of the wheel, finds them there) and the last few, where Shift+Tab comes
    /// in from below. The rest of them, a few at a time, once nothing else is to do.
    /// </summary>
    private void Fill(bool more = false)
    {
        if (_filling) return;
        _filling = true;
        try
        {
            if (FillNow(more) && IsLoaded) FillLater();
        }
        finally
        {
            _filling = false;
        }
    }

    private void FillLater()
    {
        if (_more) return;
        _more = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _more = false;
            if (IsLoaded) Fill(more: true);
        });
    }

    /// <summary>
    /// Narrator reads from row to row without scrolling, so with a screen reader on every row is made (WO-190).
    /// </summary>
    private static bool HasReader => Microsoft.UI.Xaml.Automation.Peers.AutomationPeer.ListenerExists(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.AutomationFocusChanged);

    /// <summary>The work of <see cref="Fill"/>; whether there are more rows to make.</summary>
    private bool FillNow(bool more)
    {
        var heights = _shown.ConvertAll(HeightOf);
        var total = 0.0;
        foreach (var height in heights) total += height;
        // Where the list stands once what shows now is laid out: it may be shorter than it was.
        var offset = Math.Min(_scroll.VerticalOffset, Math.Max(0, total - _maxHeight));
        var (from, to) = TypelessCore.ListRows.Within(heights, offset - JustPast, offset + _maxHeight + JustPast);
        var atOnce = UISnapshots.Active;
        var reads = !atOnce && HasReader;
        var (nearFrom, nearTo) = reads || _shown.Count <= LazyFrom ? (0, _shown.Count)
            : TypelessCore.ListRows.Within(heights, offset - _maxHeight, offset + 2 * _maxHeight);
        var last = TypelessCore.ListRows.Within(heights, total - _maxHeight / 2, total).From;
        var left = atOnce ? int.MaxValue : !more ? 0 : reads ? ReaderChunk : Chunk;
        var focused = FocusedSlot();

        var waiting = false;
        var wanted = new List<int>();
        for (var i = 0; i < _shown.Count; i++)
        {
            var entry = _shown[i];
            entry.Index = i;
            entry.Wanted = (i >= from && i < to) || (entry.Row is { } slot && (slot.IsFixed || slot == focused)) || entry.Id == _requested;
            if (!entry.Wanted && ((i >= nearFrom && i < nearTo) || i >= last))
            {
                if (entry.Row != null) entry.Wanted = true;
                else if (left > 0)
                {
                    left--;
                    entry.Wanted = true;
                }
                else waiting = true;
            }
            if (entry.Wanted) wanted.Add(i);
        }

        var before = _slots.ToArray();
        var held = new TypelessCore.ListRows.Held[before.Length];
        for (var i = 0; i < before.Length; i++)
        {
            held[i] = new(before[i].Entry is { Shown: true, Wanted: true } entry ? entry.Index : -1, before[i].IsFixed || before[i] == focused);
        }
        var plan = TypelessCore.ListRows.Arrange(held, wanted);

        var changed = false;
        foreach (var place in plan.Where(place => place.Moves).OrderByDescending(place => place.From))
        {
            TakeOut(place.From);
            changed = true;
        }
        for (var i = 0; i < plan.Count; i++)
        {
            var slot = plan[i].From >= 0 ? before[plan[i].From] : null;
            if (plan[i].Row < 0)
            {
                changed |= slot!.Shown;
                slot.Show(false);
                continue;
            }
            var entry = _shown[plan[i].Row];
            if (slot == null || slot.Entry != entry || entry.Stale)
            {
                slot = Draw(entry, slot);
                changed = true;
            }
            if (plan[i].From < 0 || plan[i].Moves)
            {
                _slots.Insert(i, slot);
                _panel.Children.Insert(i, slot.Holder);
            }
            changed |= !slot.Shown;
            slot.Show(true);
            if (entry.Lazy?.Place is { } tell && slot.Place != (plan[i].Row + 1, _shown.Count))
            {
                slot.Place = (plan[i].Row + 1, _shown.Count);
                tell(slot.Row, plan[i].Row + 1, _shown.Count);
            }
        }
        if (changed) InvalidateRows();
        return waiting;
    }

    /// <summary><paramref name="entry"/> shown in <paramref name="slot"/>, a row that's free, or in a new one.</summary>
    private static Slot Draw(Entry entry, Slot? slot)
    {
        // Only rows that weren't given made come here.
        var lazy = entry.Lazy!;
        var row = lazy.Make(lazy.Reuses ? slot?.Row : null);
        CardRow.UseSheetLook(row);
        // Neither the row's last item nor another row of this one's says otherwise from here on.
        if (slot?.Entry is { } old && old.Row == slot) old.Row = null;
        if (entry.Row is { } other && other != slot) other.Entry = null;
        if (slot == null)
        {
            slot = new Slot(entry, row, isFixed: !lazy.Reuses);
        }
        else
        {
            slot.Put(row);
            slot.Entry = entry;
        }
        entry.Row = slot;
        entry.Stale = false;
        return slot;
    }

    /// <summary>The row the focus is in, which keeps its item: the focus stays on what it was on.</summary>
    private Slot? FocusedSlot()
    {
        if (XamlRoot == null || _slots.Count == 0) return null;
        for (var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
             node != null && !ReferenceEquals(node, this); node = VisualTreeHelper.GetParent(node))
        {
            if (node is Grid && _slots.Find(slot => ReferenceEquals(slot.Holder, node)) is { } slot) return slot;
        }
        return null;
    }

    /// <summary>Takes the panel's child at <paramref name="index"/> out.</summary>
    private void TakeOut(int index)
    {
        _slots.RemoveAt(index);
        _panel.Children.RemoveAt(index);
    }

    /// <summary>The rows are laid out again: which there are has changed, or where they stand, which their own sizes don't say.</summary>
    private void InvalidateRows()
    {
        _panel.InvalidateMeasure();
        _panel.InvalidateArrange();
    }

    /// <summary>Measures the rows there are, <paramref name="width"/> wide: the widest one's width, and the height of all that show.</summary>
    private Windows.Foundation.Size MeasureRows(double width)
    {
        var widest = 0.0;
        foreach (var slot in _slots)
        {
            slot.Holder.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
            if (!slot.Shown || slot.Entry is not { } entry) continue;
            var size = slot.Holder.DesiredSize;
            widest = Math.Max(widest, size.Width);
            if (size.Height <= 0) continue;
            entry.Measured = size.Height;
            if (entry.Lazy != null && (!_typical.TryGetValue(entry.Estimate, out var least) || size.Height < least)) _typical[entry.Estimate] = size.Height;
        }
        var height = 0.0;
        foreach (var entry in _shown) height += HeightOf(entry);
        return new Windows.Foundation.Size(widest, height);
    }

    /// <summary>Puts each row at its place, as if all of them were there.</summary>
    private void ArrangeRows(double width)
    {
        foreach (var slot in _slots)
        {
            if (!slot.Shown) slot.Holder.Arrange(new Windows.Foundation.Rect(0, 0, 0, 0));
        }
        var top = 0.0;
        foreach (var entry in _shown)
        {
            var height = HeightOf(entry);
            if (entry.Row is { Shown: true } slot) slot.Holder.Arrange(new Windows.Foundation.Rect(0, top, width, height));
            top += height;
        }
    }

    /// <summary>Takes <paramref name="row"/> out of the list, the other rows staying as they are (WO-79: a provider whose removal ran out).</summary>
    public void Remove(UIElement row)
    {
        if (_entries.Find(entry => ReferenceEquals(entry.Row?.Row, row)) is not { Row: { } slot } entry) return;
        slot.Holder.Children.Remove(row);
        TakeOut(_slots.IndexOf(slot));
        _entries.Remove(entry);
        Apply(_query);
    }

    public void Clear()
    {
        // The rows may be added again, and a row can only have one parent.
        foreach (var slot in _slots) slot.Holder.Children.Remove(slot.Row);
        _slots.Clear();
        _panel.Children.Clear();
        _entries.Clear();
        Apply(_query);
    }

    /// <summary>
    /// Scrolls the list, and only the list, the least that brings <paramref name="row"/>, one of its rows, into view: a
    /// row just opened or added (its top first when it's taller than the list). As macOS' <c>reveal</c>.
    /// </summary>
    public void Reveal(UIElement row)
    {
        if (_entries.Find(entry => ReferenceEquals(entry.Row?.Row, row)) is not { Row: { } slot } entry) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (slot.Holder.XamlRoot == null || !entry.Shown || slot.Entry != entry) return;
            _panel.UpdateLayout();
            var top = 0.0;
            foreach (var above in _shown)
            {
                if (above == entry) break;
                top += HeightOf(above);
            }
            var bottom = top + HeightOf(entry);
            var view = _scroll.VerticalOffset;
            double target;
            if (top < view) target = top;
            else if (bottom > view + _scroll.ViewportHeight) target = Math.Min(top, bottom - _scroll.ViewportHeight);
            else return;
            _scroll.ChangeView(null, target, null, Motion.Reduced || UISnapshots.Active);
        });
    }

    /// <summary>Shows the rows <paramref name="query"/> finds.</summary>
    private void Apply(string query)
    {
        _query = query;
        _requested = null;
        var searching = Searching;
        if (_searchRow != null) _searchRow.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
        foreach (var entry in _entries) entry.Shown = false;
        _shown = _only is { } only ? _entries.FindAll(entry => only.Contains(entry.Id))
            : searching ? TypelessCore.ListFilter.Filter(_entries, query, entry => entry.Folded) : [.. _entries];
        _added = 0;
        foreach (var entry in _shown)
        {
            entry.Shown = true;
            _added += HeightOf(entry);
        }
        var none = _shown.Count == 0 && _entries.Count > 0 && searching;
        _empty.Text = none ? L($"没有匹配“{query.Trim()}”的项", $"Nothing matches “{query.Trim()}”") : "";
        _emptyRow.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        Visibility = _entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Which show may be all that changed, and then no row says so.
        InvalidateRows();
        Fill();
        UpdateCut();
        UpdateFades();
    }

    /// <summary>
    /// Past its most, the list ends partway into a row, so the row cut by the edge says there is more (WO-64, as macOS):
    /// the shown rows' heights as last laid out. Their sizes don't depend on the list's height, so
    /// this can't loop.
    /// </summary>
    private void UpdateCut()
    {
        var rows = new List<double>();
        var total = 0.0;
        foreach (var entry in _shown)
        {
            rows.Add(HeightOf(entry));
            total += rows[^1];
            // The row at the edge says where the list ends; the hundreds past it don't.
            if (total > _maxHeight) break;
        }
        var height = total <= _maxHeight ? _maxHeight : TypelessCore.ListCut.Height(rows, _maxHeight);
        if (Math.Abs(_scroll.MaxHeight - height) > 0.5) _scroll.MaxHeight = height;
    }

    /// <summary>The fade over each edge with more rows past it; none in high contrast, where the scroll bar says so.</summary>
    private void UpdateFades()
    {
        var more = !Brand.HighContrast && _scroll.ScrollableHeight > 0.5;
        _topFade.Visibility = more && _scroll.VerticalOffset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        _bottomFade.Visibility = more && _scroll.VerticalOffset < _scroll.ScrollableHeight - 0.5 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The fades in the panel's colour, fading to nothing toward the rows, for the theme the list is drawn in.</summary>
    private void PaintFades()
    {
        var panel = Brand.Of(Sheet.Panel, Brand.ThemeOf(this));
        var clear = Color.FromArgb(0, panel.R, panel.G, panel.B);
        _topFade.Fill = Gradient(panel, clear);
        _bottomFade.Fill = Gradient(clear, panel);
    }

    private static LinearGradientBrush Gradient(Color top, Color bottom) => new()
    {
        StartPoint = new Windows.Foundation.Point(0, 0),
        EndPoint = new Windows.Foundation.Point(0, 1),
        GradientStops =
        {
            new GradientStop { Color = top, Offset = 0 },
            new GradientStop { Color = bottom, Offset = 1 },
        },
    };

    private static Rectangle Fade() => new()
    {
        Height = EdgeFade,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
    };
}

/// <summary>
/// The rows of a <see cref="BoundedList"/> (WO-215), which says how tall each is and where it stands: only some of them are
/// children, and the others have their room all the same.
/// </summary>
internal sealed class RowsPanel(Func<double, Windows.Foundation.Size> measure, Action<double> arrange) : Panel
{
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize) => measure(availableSize.Width);

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        arrange(finalSize.Width);
        return finalSize;
    }
}

/// <summary>
/// Text measured in a text block's font, off the visual tree (WO-63): a row's title and its widest word, and the
/// snapshots' check for a word a line broke inside. UI thread only.
/// </summary>
internal static class TextFit
{
    private static TextBlock? _probe;

    /// <summary>How wide <paramref name="text"/> is on one line in <paramref name="like"/>'s font.</summary>
    public static double Width(TextBlock like, string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var probe = _probe ??= new TextBlock { TextWrapping = TextWrapping.NoWrap };
        probe.FontFamily = like.FontFamily;
        probe.FontSize = like.FontSize;
        probe.FontWeight = like.FontWeight;
        probe.FontStyle = like.FontStyle;
        probe.FontStretch = like.FontStretch;
        probe.CharacterSpacing = like.CharacterSpacing;
        probe.Text = text;
        probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = probe.DesiredSize.Width;
        // Should a probe off the tree ever measure nothing, an estimate: about half an em a character.
        return width > 0 ? width : text.Length * like.FontSize * 0.55;
    }
}

/// <summary>
/// A settings row (WO-32; round 9 took the tile away): an optional glyph (<see cref="Glyph"/>, 16 px in a 20 px frame, no
/// tile), the title, an optional line under it (only for what the title can't say; the rest goes behind the row's "?"),
/// and a control on the trailing edge, centred. At least 48 px tall, 56 with a line under the title. The same row as
/// macOS' <c>CardRow(icon:)</c>. Every control ends on the same trailing edge, a switch included (WO-37: a
/// <see cref="ToggleSwitch"/>'s template keeps room for its On/Off text after the track, which left switches 12 px short
/// of the buttons and lists; <see cref="AlignSwitchEdge"/> takes that room back).
/// With <see cref="DetailBelow"/> (WO-89: the sync row's folder, status and kept versions), the title and the control share
/// the first line, and the line runs under both, across the row, wrapping freely up to <see cref="DetailBelowLines"/> lines.
/// </summary>
[ContentProperty(Name = nameof(Trailing))]
public sealed class CardRow : UserControl
{
    /// <summary>How far the row's content is set in from the card's edges.</summary>
    public const double Inset = 16; // metric: row.inset
    /// <summary>The frame of the row's leading glyph (no tile since round 9).</summary>
    public const double GlyphSide = 20; // metric: row.glyph
    /// <summary>Between the glyph and the title.</summary>
    public const double GlyphGap = 12; // metric: row.glyphGap
    /// <summary>Where the text starts in a row with a glyph (48).</summary>
    public const double TextInsetWithIcon = Inset + GlyphSide + GlyphGap;
    /// <summary>The row's height at least, with a title alone and with a line under it.</summary>
    private const double MinRowHeight = 48; // metric: row.minHeight
    private const double MinRowHeightWithSubtitle = 56; // metric: row.minHeightWithSubtitle

    /// <summary>The glyph: 16 px, in the secondary text colour, centred in <see cref="GlyphSide"/>.</summary>
    private FontIcon? _icon;
    /// <summary>The glyph's frame: no fill, no corners (round 9), only the room the glyph is centred in. Made only for a row that shows one (4.0): a sheet's rows don't.</summary>
    private Border? _tile;
    private string _glyph = "";
    private readonly Grid _grid;
    private readonly TitleLine _title = new(Ui.Text("", TextRole.Body));
    private readonly TextBlock _subtitle = Ui.Text("", TextRole.Caption, foreground: Ui.Secondary, wrap: true);
    private readonly StackPanel _textStack;
    private readonly ContentPresenter _trailing = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Space.L, 0, 0, 0) };
    /// <summary>The accessible name this row gave its control, so a later title replaces it but a control's own name stays.</summary>
    private string? _givenName;
    /// <summary>
    /// The soft fill over the row while it's landed on (<see cref="Land"/>): the row's whole box, padding and all. Its
    /// corners are the inside of the section card's border (<see cref="LandingHighlight.Inside"/>), so a first or last
    /// row's fill doesn't show a corner past the card's curve (WO-26). Made by the first landing (4.0).
    /// </summary>
    private LandingHighlight? _highlight;

    /// <summary>Whether the row is drawn as a sheet's (<see cref="SheetLook"/>).</summary>
    private bool _sheet;

    public CardRow()
    {
        // A row a section didn't mark (a page's own panel) takes the sheet's look once it's on a sheet page; Home's rows
        // keep theirs.
        Loaded += (_, _) =>
        {
            if (!_sheet && Sheet.IsOn(this)) SheetLook = true;
        };
        // As the row goes into the page, before it's measured: by then a section has said whether it's a sheet's.
        Loading += (_, _) => ShowTile();
        _subtitle.Visibility = Visibility.Collapsed;
        var text = _textStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _subtitle } };
        _grid = new Grid
        {
            Padding = new Thickness(Inset, Space.S, Inset, Space.S),
            MinHeight = MinRowHeight,
            ColumnSpacing = 0,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            // The second row holds the control only when it's put under the title (WO-63, see MeasureOverride); the third,
            // the line under the title and the control (DetailBelow, WO-89).
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(_trailing, 2);
        _grid.Children.Add(text);
        _grid.Children.Add(_trailing);
        // The row's "?" shows while the pointer is over the row; the transparent background makes all of it count.
        _grid.Background = new SolidColorBrush(Colors.Transparent);
        _title.HelpRevealed = false;
        _grid.PointerEntered += (_, _) => _title.HelpRevealed = true;
        _grid.PointerExited += (_, _) => _title.HelpRevealed = _showsHelp;
        _grid.PointerCanceled += (_, _) => _title.HelpRevealed = _showsHelp;
        Content = _grid;
    }

    /// <summary>
    /// The Fluent glyph the row leads with (no tile since round 9). On a sheet (round 11) it isn't drawn: it stays for
    /// the code that reads it.
    /// </summary>
    public string Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value;
            if (_icon != null) Ui.SetGlyph(_icon, value);
            else if (IsLoaded) ShowTile();
        }
    }

    private void ShowTile()
    {
        if (_sheet || _glyph.Length == 0 || _tile != null) return;
        _icon = Ui.Icon(_glyph, IconSize.Medium, Ui.Secondary);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _tile = new Border
        {
            Width = GlyphSide,
            Height = GlyphSide,
            Margin = new Thickness(0, 0, GlyphGap, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _icon,
        };
        _grid.Children.Insert(0, _tile);
    }

    /// <summary>
    /// The quiet sheet's row (round 11 §1): no icon, no inset, at least <see cref="Sheet.RowMinHeight"/> tall with
    /// <see cref="Sheet.RowVerticalPadding"/> above and below, the title in <see cref="TextRole.RowTitle"/>, the line under
    /// it in <see cref="TextRole.Detail"/> and the secondary colour, and the controls at its end shaped as the sheet's
    /// (<see cref="Sheet.Shape"/>), <see cref="Sheet.ControlGap"/> apart. Set by the section that holds the row, or once the row is on a sheet page; never undone.
    /// </summary>
    public bool SheetLook
    {
        get => _sheet;
        set
        {
            if (!value || _sheet) return;
            _sheet = true;
            if (_tile != null) _tile.Visibility = Visibility.Collapsed;
            _grid.Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding); // spacing-exempt: the sheet's row padding (a token)
            _grid.MinHeight = Sheet.RowMinHeight;
            Ui.Style(_title.Label, TextRole.RowTitle);
            _title.Label.Foreground = Sheet.PrimaryBrush;
            Ui.Style(_subtitle, TextRole.Detail);
            _subtitle.Foreground = Sheet.SecondaryBrush;
            _textStack.Spacing = 0;
            if (!_stacked) _trailing.Margin = new Thickness(TrailingGap, 0, 0, 0);
            UpdateHelpHang();
            ShapeTrailing(_trailing.Content);
        }
    }

    /// <summary>
    /// Gives every <see cref="CardRow"/> in <paramref name="element"/> (a row, a panel of rows, a folded group) the
    /// sheet's look, before it's laid out: a section calls it for what it's given.
    /// </summary>
    internal static void UseSheetLook(object? element)
    {
        switch (element)
        {
            case CardRow row:
                row.SheetLook = true;
                break;
            case FoldGroup fold:
                fold.UseSheetLook();
                break;
            case Panel panel:
                foreach (var child in panel.Children) UseSheetLook(child);
                break;
            case Border border:
                UseSheetLook(border.Child);
                break;
            case ContentControl control:
                UseSheetLook(control.Content);
                break;
        }
    }

    /// <summary>The sheet's shape for the controls at the row's end, and its gap between them.</summary>
    private void ShapeTrailing(object? content)
    {
        if (!_sheet) return;
        switch (content)
        {
            case Control control:
                Sheet.Shape(control);
                break;
            case StackPanel { Orientation: Orientation.Horizontal } panel:
                panel.Spacing = Sheet.ControlGap;
                foreach (var child in panel.Children.OfType<Control>()) Sheet.Shape(child);
                break;
            case Panel panel:
                foreach (var child in panel.Children.OfType<Control>()) Sheet.Shape(child);
                break;
        }
    }

    public string Title
    {
        get => _title.Label.Text;
        set
        {
            _title.Label.Text = value;
            NameControl();
        }
    }

    public string? Subtitle
    {
        get => _subtitleText;
        set
        {
            _subtitleText = value ?? "";
            ShowSubtitle();
            var shown = !string.IsNullOrEmpty(value);
            _subtitle.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            _grid.MinHeight = _sheet ? Sheet.RowMinHeight : shown ? MinRowHeightWithSubtitle : MinRowHeight;
        }
    }

    private string _subtitleText = "";

    /// <summary>The line under the title.</summary>
    private void ShowSubtitle() => _subtitle.Text = _subtitleText;

    /// <summary>How many lines the line under the title and the control may take (<see cref="DetailBelow"/>, WO-89).</summary>
    public const int DetailBelowLines = 3;

    /// <summary>
    /// The line under the title is one line, cut with "…" (the apps a custom mode runs in, WO-169), a cut the trim audit
    /// expects (<see cref="TrimAudit.Expected"/>). It never asks for more room than the control leaves. Set once, when the
    /// row is made.
    /// </summary>
    public bool CutsLine
    {
        get => _subtitle.MaxLines == 1;
        init
        {
            if (!value) return;
            _subtitle.TextWrapping = TextWrapping.NoWrap;
            _subtitle.MaxLines = 1;
            _subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            TrimAudit.Expected(_subtitle);
        }
    }

    private bool _detailBelow;

    /// <summary>
    /// The line under the title goes under the title and the control both, across the row (WO-89), wrapping between words,
    /// up to <see cref="DetailBelowLines"/> lines. Set once, when the row is made.
    /// </summary>
    public bool DetailBelow
    {
        get => _detailBelow;
        set
        {
            if (!value || _detailBelow) return;
            _detailBelow = true;
            _textStack.Children.Remove(_subtitle);
            _subtitle.TextWrapping = TextWrapping.WrapWholeWords;
            _subtitle.MaxLines = DetailBelowLines;
            _subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            _subtitle.Margin = new Thickness(0, Space.XS, 0, 0);
            Grid.SetRow(_subtitle, 2);
            Grid.SetColumn(_subtitle, 1);
            Grid.SetColumnSpan(_subtitle, 2);
            _grid.Children.Add(_subtitle);
        }
    }

    /// <summary>
    /// The line's tooltip and accessible name, when they aren't the line itself (the sync row's full folder path, WO-89);
    /// null for none.
    /// </summary>
    public string? DetailTip
    {
        get => _detailTip;
        set
        {
            if (_detailTip == value) return;
            _detailTip = value;
            ToolTipService.SetToolTip(_subtitle, string.IsNullOrEmpty(value) ? null : value);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_subtitle, value ?? "");
        }
    }

    private string? _detailTip;

    /// <summary>What the row's title doesn't say, behind a "?" beside it.</summary>
    public string? Help { get => _title.Help; set => _title.Help = value; }

    /// <summary>The "?" is there without the pointer over the row too: what the row does can't be told without it (WO-223).</summary>
    public bool ShowsHelp
    {
        get => _showsHelp;
        set => _title.HelpRevealed = _showsHelp = value;
    }

    private bool _showsHelp;

    public object? Trailing
    {
        get => _trailing.Content;
        set
        {
            _trailing.Content = value;
            UpdateHelpHang();
            NameControl();
            ShapeTrailing(value);
            AlignSwitches(value);
        }
    }

    /// <summary>
    /// A switch at the end of the row ends on the row's trailing edge; one in a panel there (a fold's switch before its
    /// chevron) ends where the panel's spacing says, not 12 px earlier.
    /// </summary>
    private static void AlignSwitches(object? content)
    {
        if (content is ToggleSwitch toggle) AlignSwitchEdge(toggle);
        else if (content is Panel panel)
        {
            foreach (var child in panel.Children.OfType<ToggleSwitch>()) AlignSwitchEdge(child);
        }
    }

    /// <summary>
    /// Ends <paramref name="toggle"/> where its track ends, as buttons, lists and boxes end on a row's trailing edge (WO-37):
    /// the template keeps room after the track for the On/Off text the app leaves empty (ToggleSwitchPreContentMargin and
    /// the content column), so a negative right margin of that room's width takes it back. Measured from the track
    /// ("OuterBorder", the template part WinUI's own styles name) each time the switch is laid out, so it follows the
    /// template; when the part can't be found the switch is left as it is. Pages that put a switch elsewhere can call it.
    /// </summary>
    public static void AlignSwitchEdge(ToggleSwitch toggle)
    {
        void Measure()
        {
            if (toggle.ActualWidth <= 0 || FindNamed(toggle, "OuterBorder") is not FrameworkElement track || track.ActualWidth <= 0) return;
            try
            {
                var end = track.TransformToVisual(toggle).TransformPoint(new Windows.Foundation.Point(track.ActualWidth, 0)).X;
                var room = Math.Max(0, Math.Round(toggle.ActualWidth - end));
                var margin = toggle.Margin;
                if (Math.Abs(margin.Right + room) > 0.5) toggle.Margin = new Thickness(margin.Left, margin.Top, -room, margin.Bottom);
            }
            catch (Exception)
            {
                // Not in a tree yet (a transform needs both in one): the next layout measures again.
            }
        }
        toggle.SizeChanged += (_, _) => Measure();
        toggle.Loaded += (_, _) => Measure();
    }

    /// <summary>The element named <paramref name="name"/> in <paramref name="root"/>'s visual tree (its template), or null.</summary>
    private static DependencyObject? FindNamed(DependencyObject root, string name)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var childName } && childName == name) return child;
            if (FindNamed(child, name) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// Between the title and the control beside it: on a sheet, <see cref="Sheet.ControlGap"/>, so a title takes all the
    /// row but the control and that gap (WO-67: "Save to Scratchpad when there's nowhere to / type" wrapped its last word
    /// beside a 36 px switch); a card row keeps <see cref="Space.L"/>.
    /// </summary>
    private double TrailingGap => _sheet ? Sheet.ControlGap : Space.L;

    /// <summary>
    /// Lets the title's "?" reach into the gap before the control beside it (all but 2 px of it) rather than wrap the
    /// title's last word (WO-67); none while the control is under the title or there's no control.
    /// </summary>
    private void UpdateHelpHang() => _title.HelpHang = _stacked || _trailing.Content is null ? 0 : TrailingGap - 2;

    /// <summary>Whether the control stands under the title rather than beside it (WO-63).</summary>
    private bool _stacked;
    /// <summary>The title and font <see cref="_need"/> was measured for.</summary>
    private (string Text, double Size, ushort Weight) _measured;
    private double _need;
    /// <summary>The room the row's "?" takes beside a title: the button (3 + 14 + 3) and its gap.</summary>
    private const double HelpRoom = 24;

    /// <summary>
    /// A title never breaks inside a word (WO-63): a wide control (Send key's or Clean up with AI's four segments) beside
    /// it took all the row and the title broke letter by letter ("Sen / d / key"), or vanished. When the row's width less
    /// the control leaves the title less than it asks for (<c>RowFit.TitleNeed</c>: all of a short title; the
    /// widest word and 120 of a long one), the control goes on a line of its own under the title, at its leading edge.
    /// A row with a line under its title beside the control stacks too when that line would get less than
    /// <c>min(its width on one line, RowFit.LineMin)</c> (WO-110: Translate's line squeezed to a word a line beside its
    /// chord); the control then goes under the line, <see cref="Space.S"/> below. The same on macOS (<c>RowLayout</c>).
    /// </summary>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var stack = false;
        var taken = 0.0;
        if (_trailing.Content is UIElement && double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            _trailing.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var margin = _trailing.Margin;
            var trailing = _trailing.DesiredSize.Width - margin.Left - margin.Right;
            if (trailing > 0) trailing += TrailingGap;
            var lead = _grid.Padding.Left + _grid.Padding.Right + (_tile is { Visibility: Visibility.Visible } ? GlyphSide + GlyphGap : 0);
            var measured = new TypelessCore.RowFit.FamilyRow(availableSize.Width, lead, trailing, TitleNeed(), LineNeed());
            stack = TypelessCore.RowFit.FamilyStacks([measured]);
            // A row of a family (WO-123) stacks as the family does: if any of its rows would, they all do.
            if (Family is { } family) stack = family.Report(this, measured) && trailing > 0;
            taken = stack ? 0 : _trailing.DesiredSize.Width - margin.Left - margin.Right + TrailingGap;
        }
        if (stack != _stacked)
        {
            _stacked = stack;
            Grid.SetRow(_trailing, stack ? 1 : 0);
            Grid.SetColumn(_trailing, stack ? 1 : 2);
            Grid.SetColumnSpan(_trailing, stack ? 2 : 1);
            // A family row's controls take the whole line under the text, so its spread (ControlSpread) puts the switch
            // and chevron at the row's trailing edge (WO-123); any other row's stay at the text's leading edge.
            _trailing.HorizontalAlignment = stack && Family == null ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            _trailing.Margin = stack ? new Thickness(0, Space.S, 0, 0) : new Thickness(TrailingGap, 0, 0, 0);
            UpdateHelpHang();
        }
        FitText(availableSize.Width, taken);
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// Gives the title and its line the width they'll have (WO-184), the row's less the control and its gap, in whole
    /// pixels: the grid measured them at one width and placed them at another a hair wider, so a line that just fitted was
    /// measured on two lines and drawn on one, with an empty line under it ("Other audio").
    /// </summary>
    private void FitText(double available, double taken)
    {
        if (!double.IsFinite(available) || available <= 0 || _trailing.Content is not UIElement)
        {
            if (double.IsNaN(_textStack.Width)) return;
            _textStack.Width = double.NaN;
            _textStack.HorizontalAlignment = HorizontalAlignment.Stretch;
            return;
        }
        var lead = _grid.Padding.Left + _grid.Padding.Right + (_tile is { Visibility: Visibility.Visible } ? GlyphSide + GlyphGap : 0);
        var scale = XamlRoot?.RasterizationScale ?? 1;
        // A hair of tolerance, so a whole width isn't floored a pixel by a rounding error.
        var width = Math.Max(0, Math.Floor((available - lead - taken) * scale + 1e-3) / scale);
        if (Math.Abs(_textStack.Width - width) < 0.01) return;
        _textStack.HorizontalAlignment = HorizontalAlignment.Left;
        _textStack.Width = width;
    }

    /// <summary>
    /// How much taller the line under the title is laid out than its text needs at the width it has (WO-184), in DIPs:
    /// about 0, and a line's height when it was measured at another width. The snapshots write it down (<c>rows.txt</c>).
    /// </summary>
    internal double TextSlack()
    {
        if (_detailBelow || _subtitle.Visibility != Visibility.Visible || _subtitle.ActualHeight <= 0 || _textStack.ActualWidth <= 0) return 0;
        var probe = new TextBlock
        {
            Text = _subtitle.Text, TextWrapping = _subtitle.TextWrapping, MaxLines = _subtitle.MaxLines, FontFamily = _subtitle.FontFamily,
            FontSize = _subtitle.FontSize, FontWeight = _subtitle.FontWeight, CharacterSpacing = _subtitle.CharacterSpacing,
        };
        probe.Measure(new Windows.Foundation.Size(_textStack.ActualWidth, double.PositiveInfinity));
        return probe.DesiredSize.Height <= 0 ? 0 : Math.Max(0, _subtitle.ActualHeight - probe.DesiredSize.Height);
    }

    /// <summary>The width the title asks for beside the control, measured in its font once per title and style.</summary>
    private double TitleNeed()
    {
        var label = _title.Label;
        var key = (label.Text ?? "", label.FontSize, label.FontWeight.Weight);
        if (key != _measured)
        {
            _measured = key;
            _need = key.Item1.Length == 0
                ? 0
                : TypelessCore.RowFit.TitleNeed(TextFit.Width(label, key.Item1), TextFit.Width(label, TypelessCore.RowFit.WidestWord(key.Item1)));
        }
        return _need == 0 ? 0 : _need + (_title.Help != null ? HelpRoom : 0);
    }

    /// <summary>The line and font <see cref="_lineNeed"/> was measured for.</summary>
    private (string Text, double Size, ushort Weight) _lineMeasured;
    private double _lineNeed;

    /// <summary>
    /// The width the line under the title asks for on one line (WO-110), measured in its font once per line and style; 0
    /// with no line, one that's cut (<see cref="CutsLine"/>), or one under the control too (<see cref="DetailBelow"/>).
    /// </summary>
    private double LineNeed()
    {
        if (_detailBelow || CutsLine || _subtitle.Visibility != Visibility.Visible || _subtitleText.Length == 0) return 0;
        var key = (_subtitleText, _subtitle.FontSize, _subtitle.FontWeight.Weight);
        if (key != _lineMeasured)
        {
            _lineMeasured = key;
            _lineNeed = TextFit.Width(_subtitle, _subtitleText);
        }
        return _lineNeed;
    }

    /// <summary>
    /// Where the middle of the title and its line is, from the row's top, while the control stands under them (WO-110);
    /// null while it's beside them, or before the row is laid out. A glyph beside the row (a mode's) centres on it.
    /// </summary>
    public double? StackedTextCentre()
    {
        if (!_stacked || _textStack.ActualHeight <= 0) return null;
        try
        {
            var top = _textStack.TransformToVisual(this).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            return top + _textStack.ActualHeight / 2;
        }
        catch (Exception)
        {
            return null; // not in one tree yet: the next layout asks again
        }
    }

    /// <summary>Whether the control stands under the title (and its line) rather than beside them (WO-63, WO-110).</summary>
    public bool IsStacked => _stacked;

    /// <summary>
    /// The rows this one decides with whether their controls stack (WO-123: the chord rows of Keys &amp; modes' Modes
    /// card); null for a row on its own. Set once, when the row is made.
    /// </summary>
    public RowFamily? Family { get; init; }

    /// <summary>
    /// How far before the row its landing's soft selection starts (WO-133): a mode row's glyph stands before the row
    /// (Keys &amp; modes), and the selection takes it in, from the card's inner edge as every other row's does. 0 elsewhere.
    /// </summary>
    public double HighlightLead { get; set; }

    /// <summary>The control at the end of the row (its first, in a panel): what a landing gives the keyboard focus.</summary>
    public Control? TrailingControl => _trailing.Content as Control
        ?? (_trailing.Content as Panel)?.Children.OfType<Control>().FirstOrDefault()
        // A family row's spread (WO-123): its keys' panel, then the switch's.
        ?? (_trailing.Content as ControlSpread)?.Children.OfType<Panel>().SelectMany(panel => panel.Children.OfType<Control>()).FirstOrDefault();

    /// <summary>Lights the row with the soft selection; it fades after a moment unless <paramref name="hold"/>.</summary>
    public void Land(bool hold = false)
    {
        if (_highlight == null)
        {
            _highlight = _sheet
                ? new LandingHighlight(new Thickness(-Space.S - HighlightLead, 0, -Space.S, 0), Card.Radius)
                : new LandingHighlight(new Thickness(-Inset - HighlightLead, -Space.S, -Inset, -Space.S), LandingHighlight.Inside(Card.LargeRadius));
            Grid.SetColumnSpan(_highlight.Fill, 3);
            Grid.SetRowSpan(_highlight.Fill, 3);
            // Behind the row's text.
            _grid.Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }

    /// <summary>
    /// Gives the switch, list or number box at the end of the row the row's title as its accessible name, so Narrator
    /// says what it changes (the title is a separate text block). Buttons keep their own text as their name.
    /// </summary>
    private void NameControl()
    {
        static bool Nameable(object? element) => element is ToggleSwitch or ComboBox or NumberBox;
        var control = Nameable(_trailing.Content)
            ? (Control)_trailing.Content!
            : (_trailing.Content as Panel)?.Children.OfType<Control>().FirstOrDefault(c => Nameable(c));
        if (control == null || string.IsNullOrEmpty(_title.Label.Text)) return;
        var name = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(control);
        if (!string.IsNullOrEmpty(name) && name != _givenName) return;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control, _title.Label.Text);
        _givenName = _title.Label.Text;
    }
}

/// <summary>
/// Rows that decide together whether their controls stack under their text (WO-123: the chord rows of Keys &amp; modes'
/// Modes card, Ask's, Edit selection's, Translate's and the custom modes'), so one card never holds two designs. Each row
/// reports what it's measured by as it's measured (<see cref="CardRow"/>); the answer is <c>RowFit.FamilyStacks</c> of
/// them all, and when it changes the other rows are measured again. A page that draws itself again makes a new family,
/// so a row that's gone (a deleted mode) has no say. As macOS' <c>RowFamily</c>.
/// </summary>
public sealed class RowFamily
{
    private readonly Dictionary<CardRow, TypelessCore.RowFit.FamilyRow> _rows = [];

    /// <summary>The family's answer now.</summary>
    public bool Stacks { get; private set; }

    /// <summary>What <paramref name="row"/> is measured by now; the family's answer, with it.</summary>
    internal bool Report(CardRow row, TypelessCore.RowFit.FamilyRow measured)
    {
        if (_rows.TryGetValue(row, out var known) && known == measured) return Stacks;
        _rows[row] = measured;
        var stacks = TypelessCore.RowFit.FamilyStacks(_rows.Values);
        if (stacks == Stacks) return Stacks;
        Stacks = stacks;
        foreach (var other in _rows.Keys)
        {
            if (other != row) other.InvalidateMeasure();
        }
        return Stacks;
    }
}

/// <summary>
/// A family row's controls (WO-123): the keys, then the switch and the chevron, side by side at their own width; given
/// the whole line under the text (a stacked <see cref="CardRow"/> of a <see cref="RowFamily"/>), the keys stay at the
/// leading edge and the switch and chevron go to the trailing edge, in the column of every other switch. As macOS'
/// <c>ControlsSpread</c>.
/// </summary>
public sealed class ControlSpread : Grid
{
    public ControlSpread(FrameworkElement keys, FrameworkElement end)
    {
        VerticalAlignment = VerticalAlignment.Center;
        // No gap after the keys when nothing stands at the end (Ask's row: its keys end on the row's edge).
        ColumnSpacing = end is Panel { Children.Count: 0 } ? 0 : Sheet.ControlGap;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keys.HorizontalAlignment = HorizontalAlignment.Left;
        keys.VerticalAlignment = VerticalAlignment.Center;
        end.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(keys);
        SetColumn(end, 1);
        Children.Add(end);
    }
}

/// <summary>
/// The soft selection (<see cref="Brand.Selection"/>) a landed-on section title or row is lit with (WO-22): shown at
/// once, held for <see cref="Motion.Feedback"/>, then faded over <see cref="Motion.Standard"/>; with animation effects
/// off it goes at once after the same time. In high contrast it's an outline in the system's highlight colour instead.
/// <see cref="Fill"/> goes behind what it lights, never taking a click.
/// </summary>
public sealed class LandingHighlight
{
    public Border Fill { get; }
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _timer;
    private Microsoft.UI.Xaml.Media.Animation.Storyboard? _fade;

    /// <summary>
    /// The corners of a fill that lines the inside of a card's border: each of the card's own <paramref name="outer"/>
    /// corners less the border's <paramref name="border"/> thickness, so the fill's edge follows the border's inner curve.
    /// </summary>
    public static CornerRadius Inside(CornerRadius outer, double border = 1) => new(
        Math.Max(0, outer.TopLeft - border), Math.Max(0, outer.TopRight - border),
        Math.Max(0, outer.BottomRight - border), Math.Max(0, outer.BottomLeft - border));

    /// <param name="bleed">How far past the element's own box it reaches (negative margins).</param>
    /// <param name="radius">Its corners.</param>
    public LandingHighlight(Thickness bleed, CornerRadius radius)
    {
        Fill = new Border { Margin = bleed, CornerRadius = radius, Opacity = 0, IsHitTestVisible = false };
    }

    public void Light(bool hold)
    {
        _timer?.Stop();
        _fade?.Stop();
        _fade = null;
        if (Brand.HighContrast)
        {
            Fill.Background = null;
            Fill.BorderBrush = Brand.Theme("SystemColorHighlightColorBrush", "TextFillColorPrimaryBrush");
            Fill.BorderThickness = new Thickness(2);
        }
        else
        {
            Fill.Background = Brand.SelectionBrush(Brand.ThemeOf(Fill));
            Fill.BorderBrush = null;
            Fill.BorderThickness = new Thickness(0);
        }
        Fill.Opacity = 1;
        if (hold) return;
        if (_timer == null)
        {
            // Owned (OwnedTimer): kept in a field, a tick into this highlight would keep it, and the page under it, alive.
            _timer = OwnedTimer.Create(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread(), this, static (highlight, timer) =>
            {
                timer.Stop();
                highlight.Fade();
            });
            _timer.IsRepeating = false;
        }
        _timer.Interval = Motion.Feedback;
        _timer.Start();
    }

    private void Fade()
    {
        if (Motion.Reduced)
        {
            Fill.Opacity = 0;
            return;
        }
        var fade = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            To = 0,
            Duration = Motion.Standard,
            EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut },
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, Fill);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
        var storyboard = new Microsoft.UI.Xaml.Media.Animation.Storyboard { Children = { fade } };
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_fade, storyboard)) return;
            // Hand the opacity back to the fill itself, so the next landing starts from it.
            Fill.Opacity = 0;
            storyboard.Stop();
            _fade = null;
        };
        _fade = storyboard;
        storyboard.Begin();
    }
}

/// <summary>
/// Children laid out left to right in rows, starting a new row where the next one doesn't fit (chips such as the
/// vocabulary's terms). Each row's children are centred on the row; a child wider than the whole width gets that width.
/// The same layout as macOS' <c>ChipFlow</c>.
/// </summary>
public sealed class ChipPanel : Panel
{
    public double Spacing { get; set; } = Space.S;
    public double LineSpacing { get; set; } = Space.S;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        foreach (var child in Children) child.Measure(new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity));
        return Flow(availableSize.Width, place: false);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        Flow(finalSize.Width, place: true);
        return finalSize;
    }

    /// <summary>The size of the rows in <paramref name="width"/>, placing each child when <paramref name="place"/>.</summary>
    private Windows.Foundation.Size Flow(double width, bool place)
    {
        var rows = new List<List<UIElement>>();
        double x = 0;
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var childWidth = Math.Min(child.DesiredSize.Width, width);
            if (rows.Count == 0 || (x > 0 && x + childWidth > width))
            {
                rows.Add(new List<UIElement>());
                x = 0;
            }
            rows[rows.Count - 1].Add(child);
            x += childWidth + Spacing;
        }
        double y = 0, widest = 0;
        foreach (var row in rows)
        {
            var height = row.Max(child => child.DesiredSize.Height);
            double left = 0;
            foreach (var child in row)
            {
                var size = child.DesiredSize;
                var childWidth = Math.Min(size.Width, width);
                if (place) child.Arrange(new Windows.Foundation.Rect(left, y + (height - size.Height) / 2, childWidth, size.Height));
                left += childWidth + Spacing;
            }
            widest = Math.Max(widest, left - Spacing);
            y += height + LineSpacing;
        }
        var total = rows.Count == 0 ? 0 : y - LineSpacing;
        return new Windows.Foundation.Size(double.IsInfinity(width) ? widest : width, total);
    }
}

/// <summary>
/// Keyboard key caps, e.g. [Right Ctrl] or [Alt] [Space]: solid keys, a face with a hairline round it and a lip under
/// it, the same as on macOS. High contrast keeps the system's colours. Three keys or more ("Ctrl" "Alt" "3") stand closer
/// round their words, so the name beside them keeps its line (WO-223: "Förmliche E-Mail-Antwort" in the panel).
/// </summary>
public sealed class KeyCaps : UserControl
{
    private IReadOnlyList<string> _caps = [];
    private bool _large;
    /// <summary>The theme the keys were last drawn in.</summary>
    private ElementTheme _drawnIn;

    public KeyCaps()
    {
        // The keys' colours are the theme's: drawn again once the control knows its theme, and when it changes.
        Loaded += (_, _) => { if (Brand.ThemeOf(this) != _drawnIn) Render(); };
        ActualThemeChanged += (_, _) => Render();
    }

    public IReadOnlyList<string> Caps { get => _caps; set { _caps = value; Render(); } }
    public bool Large { get => _large; set { _large = value; Render(); } }

    private void Render()
    {
        var theme = _drawnIn = Brand.ThemeOf(this);
        var highContrast = Brand.HighContrast;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = _large ? Space.S : Space.XS, HorizontalAlignment = HorizontalAlignment.Center };
        var isTight = !_large && _caps.Count > 2;
        var corners = new CornerRadius(_large ? Radius.Overlay : Radius.Keycap);
        foreach (var cap in _caps)
        {
            var label = new TextBlock
            {
                Text = cap,
                FontSize = _large ? 17 : 12, // token-exempt: keycap glyph
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            // A heading's face and weight: SemiBold, and in Chinese, Japanese and Korean Bold in that language's face, so
            // "右 Alt" is one weight.
            Ui.StyleFont(label, TextRole.Headline);
            var face = new Border
            {
                MinWidth = _large ? 44 : isTight ? 20 : 24,
                MinHeight = _large ? 38 : 24,
                Padding = new Thickness(_large ? 14 : isTight ? 4 : 7, 0, _large ? 14 : isTight ? 4 : 7, 0),
                CornerRadius = corners,
                Background = highContrast ? Palette.Theme("ControlFillColorDefaultBrush") : Brand.Brush(KeyCapColors.Face, theme),
                BorderBrush = highContrast ? Palette.Theme("ControlStrongStrokeColorDefaultBrush") : KeyCapColors.Brush(KeyCapColors.Border, theme),
                BorderThickness = new Thickness(1),
                // The hairline lies on the face, as on macOS. Inside the border (WinUI's default) it fell on the lip, and the
                // two together drew a hard dark outline all round the key in Light (4.10) and none at all in Dark.
                BackgroundSizing = highContrast
                    ? Microsoft.UI.Xaml.Controls.BackgroundSizing.InnerBorderEdge
                    : Microsoft.UI.Xaml.Controls.BackgroundSizing.OuterBorderEdge,
                Child = label,
            };
            // The lip: the key's own shape 1.5 px lower, showing under the face's bottom edge.
            row.Children.Add(new Border
            {
                CornerRadius = corners,
                Padding = new Thickness(0, 0, 0, 1.5),
                Background = highContrast ? null : KeyCapColors.Brush(KeyCapColors.Lip, theme),
                Child = face,
            });
        }
        Content = row;
    }
}

/// <summary>
/// An inline banner for warnings and hints, flat (round 11 §1): no fill, a 1 px hairline box in the state's colour, with
/// the filled icon carrying the state's colour (a warning in the Brand warning colour, not orange, so it can't be taken
/// for the voice's amber).
/// </summary>
[ContentProperty(Name = nameof(Trailing))]
public sealed class Banner : UserControl
{
    private readonly FontIcon _icon = Ui.Icon("", IconSize.Medium);
    private string _glyph = "";
    private readonly TextBlock _text = Ui.Text("", TextRole.Body, wrap: true);
    private readonly ContentPresenter _trailing = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _border = new() { CornerRadius = new CornerRadius(Radius.Overlay), Padding = new Thickness(12, 9, 12, 9), BorderThickness = new Thickness(1) };
    private Tint _tint = Tint.Orange;

    public Banner()
    {
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _text.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(_trailing, 2);
        grid.Children.Add(_icon);
        grid.Children.Add(_text);
        grid.Children.Add(_trailing);
        _border.Child = grid;
        Content = _border;
        Update();
    }

    public Banner(string glyph, Tint tint, string text, UIElement? trailing = null) : this()
    {
        Glyph = glyph;
        Tint = tint;
        Text = text;
        Trailing = trailing;
    }

    public string Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value;
            Ui.SetGlyph(_icon, value, filled: true);
        }
    }

    public string Text { get => _text.Text; set => _text.Text = value; }
    public Tint Tint { get => _tint; set { _tint = value; Update(); } }
    public object? Trailing { get => _trailing.Content; set => _trailing.Content = value; }

    private void Update()
    {
        var tint = _tint == Tint.Orange ? Brand.WarningBrush : Palette.Brush(_tint);
        _icon.Foreground = tint;
        _border.Background = null;
        // The state's colour, faded to a hairline's weight.
        _border.BorderBrush = tint is SolidColorBrush solid ? new SolidColorBrush(solid.Color) { Opacity = 0.45 } : Sheet.HairlineBrush;
    }
}

/// <summary>
/// A message for what needs noticing now: the system's InfoBar, its severity from the tint (orange a warning, red an
/// error, green a success, anything else information), with the app's icon where it says more than the severity's own.
/// A button at the end becomes the InfoBar's action.
/// </summary>
public sealed class NoticeBar : UserControl
{
    private readonly InfoBar _bar = new() { IsOpen = true, IsClosable = false };
    private string _glyph = "";
    private Tint _tint = Tint.Orange;

    public NoticeBar()
    {
        Content = _bar;
        Update();
    }

    public NoticeBar(string glyph, Tint tint, string text, UIElement? trailing = null) : this()
    {
        Glyph = glyph;
        Tint = tint;
        Text = text;
        Trailing = trailing;
    }

    public string Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value;
            Update();
        }
    }

    public string Text { get => _bar.Message; set => _bar.Message = value; }
    public Tint Tint { get => _tint; set { _tint = value; Update(); } }

    public object? Trailing
    {
        get => (object?)_bar.ActionButton ?? _bar.Content;
        set
        {
            if (value is ButtonBase button)
            {
                _bar.ActionButton = button;
                _bar.Content = null;
            }
            else
            {
                _bar.ActionButton = null;
                _bar.Content = value;
            }
        }
    }

    private void Update()
    {
        _bar.Severity = _tint switch
        {
            Tint.Orange => InfoBarSeverity.Warning,
            Tint.Red => InfoBarSeverity.Error,
            Tint.Green => InfoBarSeverity.Success,
            _ => InfoBarSeverity.Informational,
        };
        // The severity's own icon for the usual cases; the app's for a key, a download, a retry…
        // In ink for a notice that is news and no state (Tint.Gray): the severity's blue is no colour of the window's.
        var inInk = _tint == Tint.Gray;
        var ownIcon = !string.IsNullOrEmpty(_glyph)
            && (inInk || _glyph != Glyphs.Warning && _glyph != Glyphs.Info && _glyph != Glyphs.ErrorBadge && _glyph != Glyphs.Completed);
        _bar.IconSource = ownIcon
            ? new FontIconSource { Glyph = Icons.Glyph(_glyph, IconSize.Medium, filled: true), FontFamily = Icons.Font, FontSize = IconSize.Medium }
            : null;
        if (inInk && _bar.IconSource is { } icon) icon.Foreground = Sheet.PrimaryBrush;
    }
}

public static class Formatting
{
    /// <summary>
    /// The culture dates and times are written in: the user's own regional format when it's in the app's language (so
    /// an English UI in the UK still writes 26/09 and 24-hour time), otherwise the usual one for the app's language.
    /// </summary>
    public static CultureInfo DateCulture
    {
        get
        {
            var language = TypelessCore.Localization.Resolved;
            return TypelessCore.Localization.Matching(CultureInfo.CurrentCulture.Name) == language
                ? CultureInfo.CurrentCulture
                : language.Culture();
        }
    }

    /// <summary>"14:32" today, "Yesterday 09:10", otherwise "9/26 18:02" (in the app's language: "26.09 18:02" in German).</summary>
    public static string ShortStamp(DateTimeOffset date)
    {
        var culture = DateCulture;
        var local = date.ToLocalTime();
        var time = local.ToString("t", culture);
        var today = DateTime.Today;
        if (local.Date == today) return time;
        if (local.Date == today.AddDays(-1)) return L("昨天", "Yesterday") + " " + time;
        return local.ToString(MonthDayPattern(culture.DateTimeFormat), culture) + " " + time;
    }

    /// <summary>The culture's numeric short date without the year: "M/d" (en-US), "dd.MM" (de-DE), "M/d" (zh-CN).</summary>
    private static string MonthDayPattern(DateTimeFormatInfo dates)
    {
        var pattern = Regex.Replace(dates.ShortDatePattern, @"^y+[^dM]*|[^dM]*y+[^dM]*$", "").Trim();
        return pattern.Contains('d') && pattern.Contains('M') ? pattern : "M/d";
    }

    public static string DurationLabel(double seconds)
    {
        var s = (int)Math.Round(seconds, MidpointRounding.AwayFromZero);
        return s >= 60 ? $"{s / 60}:{s % 60:00}" : $"{s}s";
    }

    /// <summary>"820 KB", "12.4 MB", "1.3 GB" (decimal units, like File Explorer's size column but 1000-based as on macOS).</summary>
    public static string Bytes(long bytes)
    {
        if (bytes < 1000) return $"{bytes} B";
        string[] units = ["KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = -1;
        do
        {
            value /= 1000;
            unit++;
        } while (value >= 1000 && unit < units.Length - 1);
        return value.ToString(value < 10 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture) + " " + units[unit];
    }
}

/// <summary>
/// The microphone's level as the app draws a voice everywhere (4.10): a row of thin bars that light up from the left in the
/// voice's amber as it gets louder, the loudest few in the caret's crimson, where a recording clips; the bar at the loudest
/// moment stays half lit. Unlit at rest. It was a flat grey track with a sliver of green in it. As macOS' LevelMeter.
/// </summary>
public sealed class LevelMeter : UserControl
{
    private const int Count = 20;
    private const int Loud = 17;
    private const double BarWidth = 3;
    private const double BarHeight = 14;
    private readonly Border[] _bars = new Border[Count];
    private int _lit = -1, _mark = -1;

    public LevelMeter()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < Count; i++)
        {
            row.Children.Add(_bars[i] = new Border { Width = BarWidth, Height = BarHeight, CornerRadius = new CornerRadius(BarWidth / 2) });
        }
        Content = row;
        Set(0, 0);
        ActualThemeChanged += (_, _) => Paint();
    }

    public void Set(float level, float peak)
    {
        var lit = (int)Math.Round(Math.Clamp(level, 0, 1) * Count);
        var mark = peak > 0.02 ? Math.Max(lit, (int)Math.Round(Math.Clamp(peak, 0, 1) * Count)) - 1 : -1;
        if (lit == _lit && mark == _mark) return;
        (_lit, _mark) = (lit, mark);
        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < Count; i++)
        {
            var on = i < _lit;
            _bars[i].Background = on || i == _mark ? (i >= Loud ? Brand.CaretBrush : Brand.VoiceFillBrush) : Sheet.SwitchOffBrush;
            _bars[i].Opacity = on || i != _mark ? 1 : 0.5;
        }
    }
}
