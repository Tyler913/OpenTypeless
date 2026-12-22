// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Translation, a mode beside the others on Keys &amp; modes (WO-100; it was on Vocabulary &amp; Style): the chord and the
/// language it gives, the switch, the language, and the switch key. As macOS' <c>TranslationSection</c>. The page that
/// shows <see cref="Section"/> calls <see cref="Close"/> as it goes.
/// </summary>
internal sealed class TranslationSection
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();

    /// <summary>
    /// Translation mode: on or off, the language dictations are translated into, and the key that switches a recording to
    /// translation while the dictation shortcut is held.
    /// </summary>
    private readonly CardSection _translation = new()
    {
        Title = L("翻译", "Translation"),
        Help = L("说什么语言都可以，插入的是翻译。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                 "Speak in any language; what goes in is the translation. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead."),
    };
    private readonly CardRow _translationMode;
    private readonly List<UIElement> _translationDetails = [];
    private readonly List<UIElement> _otherLanguage = [];

    /// <summary>The section, to put on the page.</summary>
    public CardSection Section => _translation;

    public TranslationSection()
    {
        // Translation: the rows past the switch show while it's on, the language's name only for another language.
        var enabled = new ToggleSwitch { IsOn = _settings.TranslationEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        enabled.Toggled += (_, _) => _settings.TranslationEnabled = enabled.IsOn;
        _translationMode = new CardRow { Glyph = Glyphs.Translate, Title = L("翻译模式", "Translation mode"), Trailing = enabled };
        // What the mode does, in keys (round 9 §4.6): the dictation key and the switch key, and the language it gives.
        _translation.Body.Add(_translationHeader);
        _translation.Body.Add(new CardDivider());
        _translation.Body.Add(_translationMode);

        string[] codes = [.. TranslationLanguages.All.Select(l => l.Code()), AppSettings.OtherTranslationLanguage];
        var language = new ComboBox { Width = ShortPickerWidth };
        foreach (var option in TranslationLanguages.All) language.Items.Add(option.NativeName());
        language.Items.Add(L("其他…", "Other…"));
        language.SelectedIndex = Math.Max(0, Array.IndexOf(codes, _settings.TranslationLanguage));
        language.SelectionChanged += (_, _) => _settings.TranslationLanguage = codes[Math.Max(0, language.SelectedIndex)];
        AddTranslationDetail(new CardDivider());
        AddTranslationDetail(new CardRow { Glyph = Glyphs.Globe, Title = L("翻译成", "Translate into"), Trailing = language });

        var otherName = StylePage.SheetBox(new TextBox { Text = _settings.TranslationOtherLanguage, Width = 180, PlaceholderText = L("语言", "Language") });
        otherName.TextChanged += (_, _) => _settings.TranslationOtherLanguage = otherName.Text;
        _otherLanguage.Add(new CardDivider());
        var otherRow = new CardRow
        {
            Glyph = Glyphs.Language, Title = L("语言", "Language"),
            Help = L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt", "By its name: Italiano, 繁體中文, Tiếng Việt…"),
            Trailing = otherName,
        };
        // 180 where there's room, down to 140 in a narrow row, so the title keeps 200 beside the row's padding, icon and
        // gaps (about 84) (WO-11 R8, as on macOS). Only the field changes width, not the row.
        otherRow.SizeChanged += (_, e) => otherName.Width = Math.Clamp(e.NewSize.Width - 284, 140, 180);
        _otherLanguage.Add(otherRow);
        foreach (var element in _otherLanguage) _translation.Body.Add(element);

        var chords = TranslationChords.All;
        var chord = new ComboBox { Width = ShortPickerWidth };
        foreach (var option in chords) chord.Items.Add(option.Label());
        chord.SelectedIndex = Math.Max(0, Array.IndexOf(chords, _settings.TranslationChord));
        chord.SelectionChanged += (_, _) => _settings.TranslationChord = chords[Math.Max(0, chord.SelectedIndex)];
        AddTranslationDetail(new CardDivider());
        AddTranslationDetail(new CardRow
        {
            Glyph = Glyphs.Shift, Title = L("切换键", "Switch key"),
            Help = L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)"),
            Trailing = chord,
        });
        UpdateTranslation();
        _settings.PropertyChanged += OnSettingsChanged;
    }

    /// <summary>The page is going: the section stops following the settings.</summary>
    public void Close() => _settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.TranslationEnabled) or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationChord)
            or nameof(AppSettings.TranslationOtherLanguage) or nameof(AppSettings.Hotkey))
        {
            _dispatcher.TryEnqueue(UpdateTranslation);
        }
    }

    /// <summary>A row shown while translation mode is on.</summary>
    private void AddTranslationDetail(UIElement element)
    {
        _translationDetails.Add(element);
        _translation.Body.Add(element);
    }

    /// <summary>Shows the translation rows that apply, and names the switch key in the first row.</summary>
    private void UpdateTranslation()
    {
        var enabled = _settings.TranslationEnabled;
        var key = _settings.TranslationChord.Label();
        _translationMode.Subtitle = L($"按住听写快捷键时再按一下 {key}，这次听写会翻译后再插入",
                                      $"Hold the dictation shortcut and press {key} too to translate that dictation");
        // The keys, then the language they give in the headline (the chord's own result is a caption, too small beside the
        // keys); faded while the mode is off (round-9b judge). As on macOS.
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Secondary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        var target = Ui.Text(TranslationTarget(), TextRole.Headline);
        target.VerticalAlignment = VerticalAlignment.Center;
        target.TextTrimming = TextTrimming.CharacterEllipsis;
        target.MaxLines = 1;
        string[] keys = [.. _settings.Hotkey.KeyCaps, _settings.TranslationChord.KeyCap()];
        var chordKeys = new Chord(keys) { VerticalAlignment = VerticalAlignment.Center };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { chordKeys, arrow, target } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(header, string.Join(" + ", keys) + ", " + TranslationTarget());
        _translationHeader.Content = header;
        _translationHeader.Opacity = enabled ? 1 : 0.5;
        foreach (var element in _translationDetails) element.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        var other = enabled && _settings.TranslationLanguage == AppSettings.OtherTranslationLanguage;
        foreach (var element in _otherLanguage) element.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The translation card's first line: the chord and what it gives (<see cref="UpdateTranslation"/>).</summary>
    private readonly ContentControl _translationHeader = new()
    {
        IsTabStop = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        // On the column's edge, as every row on a sheet (round 11).
        Padding = new Thickness(0, Space.M, 0, Space.M),
    };

    /// <summary>The language translations go into, by its own name; another language by the name typed for it.</summary>
    private string TranslationTarget()
    {
        var code = _settings.TranslationLanguage;
        if (code == AppSettings.OtherTranslationLanguage)
        {
            var name = _settings.TranslationOtherLanguage.Trim();
            return name.Length > 0 ? name : L("其他…", "Other…");
        }
        foreach (var language in TranslationLanguages.All)
        {
            if (language.Code() == code) return language.NativeName();
        }
        return code;
    }

    /// <summary>The section's pickers' width (round 9 §4.0: short choices).</summary>
    private const double ShortPickerWidth = 160;
}
