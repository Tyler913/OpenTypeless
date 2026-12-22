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
/// Translate's options, the fold under its row in Keys &amp; modes' Modes (WO-105; WO-100 had them as a section): the
/// language translations go into (one typed in for Other…), the key pressed with the dictation key, then what the mode
/// does. As macOS' <c>translationOptions</c>. Kept across the page's renders, so its pickers and the language's field keep
/// their state while it's typed in; the page that shows <see cref="Fold"/> calls <see cref="Close"/> as it goes.
/// </summary>
internal sealed class TranslationSection
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly List<UIElement> _otherLanguage = [];

    /// <summary>The fold's rows, set in to where the mode's name starts, to put under Translate's row.</summary>
    public StackPanel Fold { get; } = ShortcutPage.ModeFold();

    public TranslationSection()
    {
        // A pop-up (as macOS' SheetPopUp): closed, the language in the app's language, as the chord, Links and the panel
        // name it (WO-111: "Anglais", "Englisch"); its list, each language in its own name, as system language menus show
        // them. Filled as it opens, with the setting as it is then.
        _language.HorizontalContentAlignment = HorizontalAlignment.Left;
        Ui.Label(_language, L("翻译成", "Translate into"));
        var languages = new MenuFlyout();
        languages.Opening += (_, _) =>
        {
            languages.Items.Clear();
            string[] codes = [.. TranslationLanguages.All.Select(l => l.Code()), AppSettings.OtherTranslationLanguage];
            string[] names = [.. TranslationLanguages.All.Select(l => l.NativeName()), L("其他…", "Other…")];
            for (var index = 0; index < codes.Length; index++)
            {
                var code = codes[index];
                var item = new ToggleMenuFlyoutItem { Text = names[index], IsChecked = code == _settings.TranslationLanguage };
                item.Click += (_, _) =>
                {
                    _settings.TranslationLanguage = code;
                    ShowLanguage();
                };
                languages.Items.Add(item);
            }
        };
        _language.Flyout = languages;
        ShowLanguage();
        Fold.Children.Add(new CardDivider { Inset = 0 });
        Fold.Children.Add(new CardRow { Glyph = Glyphs.Globe, Title = L("翻译成", "Translate into"), Trailing = _language });

        // The language's name, only for another language.
        var otherName = StylePage.SheetBox(new TextBox { Text = _settings.TranslationOtherLanguage, Width = 180, PlaceholderText = L("语言", "Language") });
        otherName.TextChanged += (_, _) => _settings.TranslationOtherLanguage = otherName.Text;
        _otherLanguage.Add(new CardDivider { Inset = 0 });
        var otherRow = new CardRow
        {
            Glyph = Glyphs.Language, Title = L("语言", "Language"),
            Help = L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt", "By its name: Italiano, 繁體中文, Tiếng Việt…"),
            Trailing = otherName,
        };
        // 180 where there's room, down to 140 in a narrow row, so the title keeps 200 beside the row's padding and gaps
        // (WO-11 R8, as on macOS). Only the field changes width, not the row.
        otherRow.SizeChanged += (_, e) => otherName.Width = Math.Clamp(e.NewSize.Width - 284, 140, 180);
        _otherLanguage.Add(otherRow);
        foreach (var element in _otherLanguage) Fold.Children.Add(element);

        var chords = TranslationChords.All;
        var chord = new ComboBox { Width = ShortPickerWidth };
        foreach (var option in chords) chord.Items.Add(option.Label());
        chord.SelectedIndex = Math.Max(0, Array.IndexOf(chords, _settings.TranslationChord));
        chord.SelectionChanged += (_, _) => _settings.TranslationChord = chords[Math.Max(0, chord.SelectedIndex)];
        Fold.Children.Add(new CardDivider { Inset = 0 });
        Fold.Children.Add(new CardRow
        {
            Glyph = Glyphs.Shift, Title = L("切换键", "Switch key"),
            Help = L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)"),
            Trailing = chord,
        });
        Fold.Children.Add(new CardDivider { Inset = 0 });
        Fold.Children.Add(ShortcutPage.ModeHelp(
            L("说什么语言都可以，插入的是翻译。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
              "Speak in any language; what goes in is the translation. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead.")));
        Update();
        _settings.PropertyChanged += OnSettingsChanged;
    }

    /// <summary>The page is going: the rows stop following the settings.</summary>
    public void Close() => _settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.TranslationLanguage)) _dispatcher.TryEnqueue(Update);
    }

    /// <summary>Shows the language's name row only for another language, and the pop-up's closed value.</summary>
    public void Update()
    {
        var other = _settings.TranslationLanguage == AppSettings.OtherTranslationLanguage;
        foreach (var element in _otherLanguage) element.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
        ShowLanguage();
    }

    /// <summary>Translate into's pop-up.</summary>
    private readonly DropDownButton _language = new() { Width = ShortPickerWidth };

    /// <summary>
    /// The pop-up's closed value: the chosen language in the app's language, with a capital as it stands alone
    /// ("Anglais"; WO-111); Other… for one typed in. The same on macOS (<c>chosenLanguage</c>).
    /// </summary>
    private void ShowLanguage()
    {
        var code = _settings.TranslationLanguage;
        string shown;
        if (code == AppSettings.OtherTranslationLanguage)
        {
            shown = L("其他…", "Other…");
        }
        else if (TranslationLanguages.All.Where(l => l.Code() == code).Select(l => (TranslationLanguage?)l).FirstOrDefault() is { } chosen)
        {
            var name = chosen.LocalizedName();
            shown = name.Length > 0 ? char.ToUpper(name[0], Localization.Resolved.Culture()) + name[1..] : name;
        }
        else
        {
            shown = code;
        }
        if (!Equals(_language.Content, shown)) _language.Content = shown;
    }

    /// <summary>
    /// The language translations go into, in the app's language (WO-111: "→ Englisch", as the panel and Links say it);
    /// another language by the name typed for it.
    /// </summary>
    public string Target
    {
        get
        {
            var code = _settings.TranslationLanguage;
            if (code == AppSettings.OtherTranslationLanguage)
            {
                var name = _settings.TranslationOtherLanguage.Trim();
                return name.Length > 0 ? name : L("其他…", "Other…");
            }
            foreach (var language in TranslationLanguages.All)
            {
                if (language.Code() == code) return language.LocalizedName();
            }
            return code;
        }
    }

    /// <summary>The fold's pickers' width (round 9 §4.0: short choices).</summary>
    private const double ShortPickerWidth = 160;
}
