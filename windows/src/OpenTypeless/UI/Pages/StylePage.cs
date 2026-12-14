// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

public sealed class StylePage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    /// <summary>The vocabulary's terms as chips, then the field that adds more.</summary>
    private readonly ChipPanel _chips = new();
    private readonly TextBox _addTerm = new() { Width = 180, PlaceholderText = L("添加词条", "Add a term") };
    /// <summary>The hero's figure: how many terms the vocabulary holds ("5" in the stat size, "terms" beside it).</summary>
    private readonly ContentControl _termCount = new() { IsTabStop = false, VerticalAlignment = VerticalAlignment.Center };
    /// <summary>What a term typed in couldn't go in for (too long, the vocabulary full), under the chips.</summary>
    private readonly TextBlock _vocabularyMessage = Ui.Text("", TextRole.Caption, Ui.Secondary, wrap: true);
    private readonly DropDownButton _export = new();
    private readonly TextBlock _exportLabel = Ui.Text(L("导出", "Export"), TextRole.Body);
    private readonly FontIcon _exportIcon = Ui.Icon(Glyphs.Export, IconSize.Regular);
    private readonly CardSection _spelling = new() { Title = L("拼写", "Spelling") };
    private bool _showAllLearned;
    /// <summary>How many learned terms show before "Show all": the newest ones.</summary>
    private const int LearnedShown = 5;
    private readonly CardSection _snippets = new()
    {
        Title = L("快捷短语", "Snippets"),
        Help = L("说出触发词，插入时会换成你写好的内容，一字不改，句子中间说也行。触发词会作为词汇提示交给语音识别和整理，让它原样保留。最好选一个平时不会说的说法，免得误替换。",
                 "Say a trigger and the text you wrote goes in instead, word for word, even mid-sentence. Triggers go to speech-to-text and clean-up as vocabulary, so they come through intact. Pick a phrase you wouldn't otherwise say, so it isn't replaced by accident."),
    };
    /// <summary>The snippet open in the editor; a new one isn't in the list until it's saved.</summary>
    private Snippet? _editing;
    /// <summary>What the editor holds, kept apart from its text boxes so a redraw of the list doesn't lose it.</summary>
    private string _draftTrigger = "", _draftExpansion = "";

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

    /// <summary>
    /// Learning how the user writes: the switch, the note (learned, or edited by hand), and Learn now and Clear. Why a run
    /// gave no new note shows under the section until the next one.
    /// </summary>
    private readonly CardSection _style = new() { Title = L("写作风格", "Writing style") };
    private readonly TextBox _styleNote;
    /// <summary>The note and its buttons, under the switch and set in to its title, shown while learning is on.</summary>
    private readonly StackPanel _styleDetails;
    private readonly Button _learnNow = new() { Content = L("立即学习", "Learn Now") };
    private readonly Button _clearStyle = new() { Content = L("清除", "Clear") };
    private readonly ProgressRing _learning = new() { IsActive = true, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };

    public StylePage(SettingsWindow window) : base(SettingsPage.Style)
    {
        _window = window;
        MastheadSubtitle = PageHue.Subtitle(PageId);
        var vocabulary = new CardSection
        {
            Title = L("专有名词 / 词汇表", "Vocabulary"),
            Help = L("用逗号或换行分隔，比如人名、产品名、项目名。支持的语音模型会把它们当作拼写提示，整理时也会按这里的写法纠正识别错误。",
                     "Comma- or line-separated: names, products, projects. Speech-to-text models that take them get these as spelling hints, and clean-up uses these spellings to fix recognition errors."),
        };
        // The page's hero (round 9 §4.6): how many terms there are as a figure with Import and Export, and the terms as
        // chips under it, in a feature card's padding. As on macOS.
        var header = new Grid { ColumnSpacing = Space.M };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_termCount);
        var transfer = TransferButtons();
        transfer.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(transfer, 1);
        header.Children.Add(transfer);
        vocabulary.Body.Add(new StackPanel
        {
            Spacing = Space.L, Padding = new Thickness(Card.FeaturePadding),
            Children = { header, VocabularyEditor() },
        });
        Body.Children.Add(vocabulary);

        RenderLearning();
        Body.Children.Add(_spelling);

        var preferences = new CardSection { Title = L("整理偏好（可选）", "Clean-up preferences (optional)") };
        // The field as a sheet of paper (round 9 §4.6): the card is the page, the text in the reading size, set in by a
        // feature card's padding all round.
        var instructions = Editor(_settings.ExtraInstructions, 120,
                                  L("例如：「不要使用列表」「保留我的口语语气」「英文术语保持小写」。",
                                    "e.g. “Never use bullet lists”, “Keep my casual tone”, “Keep technical terms lowercase”."),
                                  text => _settings.ExtraInstructions = text, paper: true);
        instructions.Margin = new Thickness(Card.FeaturePadding);
        preferences.Body.Add(instructions);
        Body.Children.Add(preferences);

        // Writing style: the note and its buttons show while the switch is on.
        var learnStyle = new ToggleSwitch { IsOn = _settings.LearnStyle, OnContent = "", OffContent = "", MinWidth = 0 };
        learnStyle.Toggled += (_, _) =>
        {
            _settings.LearnStyle = learnStyle.IsOn;
            if (!learnStyle.IsOn) StyleLearner.Shared.SwitchedOff();
            UpdateStyle();
        };
        var learnRow = new CardRow
        {
            // A pen, not "Aa" (round-9 judge: the type metaphors read as font settings); macOS: pencil.and.scribble.
            Glyph = Glyphs.Edit, Title = L("学习我的写作风格", "Learn my writing style"),
            Help = L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                     "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
            Trailing = learnStyle,
        };
        _styleNote = Editor(_settings.StyleNote, 120, L("学到的写作习惯会显示在这里，你也可以自己修改。",
                                                        "What's learned about how you write shows here. You can edit it too."),
                            text => _settings.StyleNote = text);
        _learnNow.Click += (_, _) => StyleLearner.Shared.LearnNow();
        _clearStyle.Click += (_, _) => StyleLearner.Shared.Clear();
        // The note and its buttons belong to the switch above them: no line between, set in to its title (WO-34).
        _styleDetails = new StackPanel
        {
            Spacing = Space.S, Padding = new Thickness(CardRow.TextInsetWithIcon, 0, CardRow.Inset, Space.M),
            Children =
            {
                _styleNote,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _learnNow, _clearStyle, _learning } },
            },
        };
        _style.Body.Add(new StackPanel { Children = { learnRow, _styleDetails } });
        UpdateStyle();
        Body.Children.Add(_style);

        RenderSnippets();
        Body.Children.Add(_snippets);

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

        var otherName = new TextBox { Text = _settings.TranslationOtherLanguage, Width = 180, PlaceholderText = L("语言", "Language") };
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
        Body.Children.Add(_translation);

        _settings.PropertyChanged += OnSettingsChanged;
        StyleLearner.Shared.Changed += OnStyleChanged;
    }

    /// <summary>Shows the note and its buttons while learning is on, what's under way, and why the last run gave no note.</summary>
    private void UpdateStyle()
    {
        var on = _settings.LearnStyle;
        var learner = StyleLearner.Shared;
        _styleDetails.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _learnNow.IsEnabled = !learner.IsLearning;
        _clearStyle.IsEnabled = !learner.IsLearning && _settings.StyleNote.Length > 0;
        _learning.Visibility = learner.IsLearning ? Visibility.Visible : Visibility.Collapsed;
        _style.Footer = on ? learner.Problem : null;
    }

    private void OnStyleChanged() => DispatcherQueue.TryEnqueue(UpdateStyle);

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
                                      $"Hold the dictation shortcut and press {key} too: that dictation goes in translated");
        _translationHeader.Content = new Chord([.. _settings.Hotkey.KeyCaps, _settings.TranslationChord.KeyCap()], TranslationTarget());
        foreach (var element in _translationDetails) element.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        var other = enabled && _settings.TranslationLanguage == AppSettings.OtherTranslationLanguage;
        foreach (var element in _otherLanguage) element.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The translation card's first line: the chord and what it gives (<see cref="UpdateTranslation"/>).</summary>
    private readonly ContentControl _translationHeader = new()
    {
        IsTabStop = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        Padding = new Thickness(CardRow.Inset, Space.M, CardRow.Inset, Space.M),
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

    /// <summary>The page's pickers' width (round 9 §4.0: short choices).</summary>
    private const double ShortPickerWidth = 160;

    protected override void OnClosed()
    {
        _settings.PropertyChanged -= OnSettingsChanged;
        StyleLearner.Shared.Changed -= OnStyleChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.LearnedTerms):
                DispatcherQueue.TryEnqueue(RenderLearning);
                break;
            case nameof(AppSettings.TranslationEnabled) or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationChord)
                or nameof(AppSettings.TranslationOtherLanguage) or nameof(AppSettings.Hotkey):
                DispatcherQueue.TryEnqueue(UpdateTranslation);
                break;
            case nameof(AppSettings.StyleNote):
                // A note was learned (or cleared) while the page is open: show it, unless the user is typing.
                DispatcherQueue.TryEnqueue(() =>
                {
                    var note = _settings.StyleNote;
                    if (_styleNote.FocusState == FocusState.Unfocused && Normalize(_styleNote.Text) != note) _styleNote.Text = note;
                    UpdateStyle();
                });
                break;
            case nameof(AppSettings.Vocabulary):
                // A term was added, removed, learned or forgotten: show the chips again (the add field keeps its text).
                DispatcherQueue.TryEnqueue(RenderChips);
                break;
        }
    }

    // MARK: Vocabulary chips

    /// <summary>
    /// The vocabulary as chips, each with a ✕ to remove it, wrapping in rows, and a field at the end that adds what's typed
    /// on Enter or at a comma (a pasted list is split at commas, 、 and line breaks). The stored value stays the
    /// comma-separated string the prompts and VocabularyHints read; adding goes through ImportVocabulary, so duplicates
    /// and over-long terms are left out as an import leaves them out. The same as macOS' VocabularyChips.
    /// </summary>
    private StackPanel VocabularyEditor()
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_addTerm, L("添加词条", "Add a term"));
        _addTerm.VerticalAlignment = VerticalAlignment.Center;
        // The size and corners of a chip, so it reads as the next one.
        _addTerm.CornerRadius = new CornerRadius(ChipHeight / 2);
        _addTerm.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            AddTerms(_addTerm.Text);
        };
        // Typing a separator ends the term, as a chip field does.
        _addTerm.TextChanged += (_, _) =>
        {
            if (_addTerm.Text.IndexOfAny(TermSeparators) >= 0) AddTerms(_addTerm.Text);
        };
        // A one-line box would keep only a pasted list's first line: take the clipboard's text whole.
        _addTerm.Paste += async (_, e) =>
        {
            e.Handled = true;
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (!content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) return;
            var pasted = await content.GetTextAsync();
            var start = Math.Min(_addTerm.SelectionStart, _addTerm.Text.Length);
            var length = Math.Min(_addTerm.SelectionLength, _addTerm.Text.Length - start);
            var combined = _addTerm.Text.Remove(start, length).Insert(start, pasted);
            if (combined.IndexOfAny(TermSeparators) >= 0)
            {
                AddTerms(combined);
            }
            else
            {
                _addTerm.Text = combined;
                _addTerm.SelectionStart = start + pasted.Length;
            }
        };
        _vocabularyMessage.Visibility = Visibility.Collapsed;
        RenderChips();
        // Under the hero's figure, in the card's padding (round 9 §4.6).
        return new StackPanel { Spacing = Space.S, Children = { _chips, _vocabularyMessage } };
    }

    /// <summary>Where a typed or pasted list is split: the vocabulary's own separators plus the ideographic comma.</summary>
    private static readonly char[] TermSeparators = [',', '，', '、', '\n', '\r'];

    /// <summary>The terms in what was typed or pasted.</summary>
    private static List<string> TermsIn(string text) =>
        text.Split(TermSeparators).Select(term => term.Trim(' ', '\t')).Where(term => term.Length > 0).ToList();

    private void AddTerms(string text)
    {
        var terms = TermsIn(text);
        _addTerm.Text = "";
        if (terms.Count == 0) return;
        var plan = _settings.ImportVocabulary(terms);
        // What couldn't go in is said under the chips.
        var leftOut = plan with { Added = [], Known = 0 };
        _vocabularyMessage.Text = plan.TooLong + plan.OverLimit > 0 ? ImportSummary(leftOut) : "";
        _vocabularyMessage.Visibility = _vocabularyMessage.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderChips();
    }

    private void RemoveTerm(int index)
    {
        var list = _settings.VocabularyList;
        if (index < 0 || index >= list.Count) return;
        list.RemoveAt(index);
        _settings.Vocabulary = string.Join(", ", list);
        _vocabularyMessage.Visibility = Visibility.Collapsed;
        RenderChips();
    }

    /// <summary>
    /// The chips for the vocabulary as it is now, then the add field (kept, with whatever is typed in it), and the count
    /// and Export in the first row.
    /// </summary>
    private void RenderChips()
    {
        _termCount.Content = FigureRuns.Text(TermCount(_settings.VocabularyList.Count), TextRole.Stat);
        _export.IsEnabled = _settings.VocabularyList.Count > 0;
        var hadFocus = _addTerm.FocusState != FocusState.Unfocused;
        _chips.Children.Clear();
        var terms = _settings.VocabularyList;
        for (var i = 0; i < terms.Count; i++) _chips.Children.Add(VocabularyChip(terms[i], i));
        _chips.Children.Add(_addTerm);
        if (hadFocus) _addTerm.Focus(FocusState.Programmatic);
    }

    /// <summary>A chip's height: the add field's (a TextBox's own), so a row of chips and the field line up.</summary>
    private const double ChipHeight = 32;

    /// <summary>The hero's figure: how many terms the vocabulary holds.</summary>
    private static string TermCount(int count) => count switch
    {
        0 => L("还没有词", "No terms yet"),
        1 => L("1 个词", "1 term"),
        _ => L($"{count} 个词", $"{count} terms"),
    };

    /// <summary>
    /// A term on the rows' neutral tile fill (<see cref="Brand.Tile"/>, as a row's icon sits on), in a capsule, with a ✕
    /// that removes it (WO-34), as on macOS.
    /// </summary>
    private Border VocabularyChip(string term, int index)
    {
        var text = Ui.Text(term, TextRole.Body);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxWidth = 400; // a long term is cut with an ellipsis rather than running past the row
        var remove = new Button
        {
            Content = Ui.Icon(Glyphs.Cancel, IconSize.Small, Ui.Secondary),
            Padding = new Thickness(Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Ui.Label(remove, L($"移除 {term}", $"Remove {term}"));
        remove.Click += (_, _) => RemoveTerm(index);
        var chip = new Border
        {
            Background = Brand.TileBrush(Brand.ThemeOf(this)),
            CornerRadius = new CornerRadius(ChipHeight / 2),
            MinHeight = ChipHeight,
            Padding = new Thickness(Space.M, 0, Space.XS, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
                Children = { text, remove },
            },
        };
        chip.ActualThemeChanged += (_, _) => chip.Background = Brand.TileBrush(Brand.ThemeOf(chip));
        return chip;
    }

    // MARK: Import and export

    private StackPanel TransferButtons()
    {
        var import = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.Import, IconSize.Regular), Ui.Text(L("导入…", "Import…"), TextRole.Body) },
            },
        };
        ToolTipService.SetToolTip(import, L("从 CSV（第一列）或文本文件添加词汇，已有的词不会重复添加。导出的 CSV 里的误听写法仅供参考，不会导入。",
                                            "Add terms from a CSV (its first column) or text file; ones you already have aren't added twice. The misheard forms in an exported CSV are for reference and aren't imported."));
        import.Click += async (_, _) => await ImportVocabulary();

        var asCsv = new MenuFlyoutItem { Text = L("CSV（含学到的误听写法）…", "CSV (with how learned terms were misheard)…") };
        asCsv.Click += async (_, _) => await ExportVocabulary(csv: true);
        var asText = new MenuFlyoutItem { Text = L("纯文本（每行一个词）…", "Plain text (one term per line)…") };
        asText.Click += async (_, _) => await ExportVocabulary(csv: false);
        _export.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _exportIcon, _exportLabel } };
        _export.Flyout = new MenuFlyout { Items = { asCsv, asText } };
        _export.IsEnabled = _settings.VocabularyList.Count > 0;

        // At the end of the vocabulary's first row.
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { import, _export } };
    }

    /// <summary>Reads the file, then asks before adding what's new to the vocabulary.</summary>
    private async Task ImportVocabulary()
    {
        var path = await Exports.ChooseFile(this, _window.Hwnd, VocabularyTransfer.ImportExtensions);
        if (path == null) return;
        var (terms, failure) = await Exports.ReadVocabulary(path);
        if (terms == null)
        {
            await Exports.ShowDialog(XamlRoot, L("无法导入", "Couldn't import"), failure ?? "");
            return;
        }
        if (terms.Count == 0)
        {
            await Exports.ShowDialog(XamlRoot, L("文件里没有词", "No terms in this file"),
                                     L("每行一个词，或用逗号分隔；CSV 文件取第一列。",
                                       "Put one term per line or separate them with commas; from a CSV file, the first column is used."));
            return;
        }
        var plan = VocabularyTransfer.Plan(terms, _settings.VocabularyList);
        if (plan.Added.Count == 0)
        {
            // Nothing to add, but importing still means the user wants these terms (see AppSettings.ImportVocabulary).
            _settings.ImportVocabulary(terms);
            var message = plan.TooLong + plan.OverLimit > 0 ? ImportSummary(plan)
                : plan.Known == 1 ? L("文件里的词已经在词汇表里了。", "The term in the file is already in your vocabulary.")
                : L($"文件里的 {plan.Known} 个词都已经在词汇表里了。", $"All {plan.Known} terms in the file are already in your vocabulary.");
            await Exports.ShowDialog(XamlRoot, L("没有新词可导入", "Nothing new to import"), message);
            return;
        }
        var count = plan.Added.Count;
        var title = count == 1 ? L("导入 1 个新词？", "Import 1 new term?") : L($"导入 {count} 个新词？", $"Import {count} new terms?");
        if (await Exports.ShowDialog(XamlRoot, title, ImportSummary(plan), primary: L("导入", "Import"))) _settings.ImportVocabulary(terms);
    }

    /// <summary>The first few new terms, what's left out and why, and how many of the file's terms are already in the vocabulary.</summary>
    private static string ImportSummary(VocabularyTransfer.ImportPlan plan)
    {
        var parts = new List<string>();
        if (plan.Added.Count > 0) parts.Add(string.Join(L("、", ", "), plan.Added.Take(10)) + (plan.Added.Count > 10 ? "…" : ""));
        const int length = VocabularyTransfer.MaxTermLength, limit = VocabularyTransfer.MaxTerms;
        if (plan.TooLong == 1)
        {
            parts.Add(L($"有 1 个条目超过 {length} 个字符，没有导入。", $"1 entry longer than {length} characters is left out."));
        }
        else if (plan.TooLong > 1)
        {
            parts.Add(L($"有 {plan.TooLong} 个条目超过 {length} 个字符，没有导入。", $"{plan.TooLong} entries longer than {length} characters are left out."));
        }
        if (plan.OverLimit == 1)
        {
            parts.Add(L($"词汇表最多 {limit} 个词，另有 1 个没有导入。", $"The vocabulary holds up to {limit} terms, so 1 more is left out."));
        }
        else if (plan.OverLimit > 1)
        {
            parts.Add(L($"词汇表最多 {limit} 个词，另有 {plan.OverLimit} 个没有导入。", $"The vocabulary holds up to {limit} terms, so {plan.OverLimit} more are left out."));
        }
        if (plan.Known == 1)
        {
            parts.Add(L("另有 1 个已经在词汇表里。", "1 more is already in your vocabulary."));
        }
        else if (plan.Known > 1)
        {
            parts.Add(L($"另有 {plan.Known} 个已经在词汇表里。", $"{plan.Known} more are already in your vocabulary."));
        }
        return string.Join("\n\n", parts);
    }

    private async Task ExportVocabulary(bool csv)
    {
        var terms = _settings.VocabularyForExport;
        var saved = await Exports.Save(this, _window.Hwnd, L("OpenTypeless 词汇表", "OpenTypeless Vocabulary"),
                                       csv ? "CSV (UTF-8)" : L("纯文本", "Plain text"), csv ? "csv" : "txt",
                                       () => VocabularyTransfer.Data(terms, csv), L("导出失败", "Couldn't export"));
        if (!saved) return;
        _exportLabel.Text = L("已导出", "Exported");
        Ui.SetGlyph(_exportIcon, Glyphs.CheckMark);
        await Task.Delay(1500);
        _exportLabel.Text = L("导出", "Export");
        Ui.SetGlyph(_exportIcon, Glyphs.Export);
    }

    /// <summary>The two ways spelling is picked up, and the terms learned so far, newest first.</summary>
    private void RenderLearning()
    {
        _spelling.Body.Clear();
        var context = new ToggleSwitch { IsOn = _settings.UseCursorContext, OnContent = "", OffContent = "", MinWidth = 0 };
        context.Toggled += (_, _) => _settings.UseCursorContext = context.IsOn;
        _spelling.Body.Add(new CardRow
        {
            Glyph = Glyphs.ScanText, Title = L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"),
            Help = L("开始录音时，读取你正在输入的文本框里光标前后最多 1500 个字符，连同转写一起发给文字整理模型，只用来把你说到的名字和术语拼成那里的写法，不会把其中的内容抄进你的文字。密码框永远不会读取，这些文字也不会保存在历史记录里。",
                     "When recording starts, up to 1,500 characters around your cursor in the field you're dictating into are read and sent with the transcript to your clean-up models, only so that the names and terms you say are spelled the way they appear there. Nothing from it is copied into your text. Password fields are never read, and the text isn't kept in History."),
            Trailing = context,
        });
        _spelling.Body.Add(new CardDivider());
        var toggle = new ToggleSwitch { IsOn = _settings.LearnFromEdits, OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.Toggled += (_, _) => _settings.LearnFromEdits = toggle.IsOn;
        _spelling.Body.Add(new CardRow
        {
            Glyph = Glyphs.Lightbulb, Title = L("从我的修改中学习", "Learn from my corrections"),
            Help = L("粘贴后如果你改了某个识别错的词（比如把 TypeList 改成 Typeless），离开输入框或发送后会自动把它加进词汇表。能读取的输入框直接比较前后内容；读不到的会跟随你粘贴后的按键，但用中文、日文、韩文输入法打的字跟随不了。只学发音相近的改动，不学改写、改数字和普通词替换。一切都在本机完成。",
                     "If you fix a misrecognised word after pasting (say TypeList → Typeless), it's added to the vocabulary once you leave the field or send. Where the field can be read, its text is compared; where it can't, the keys you press after the paste are followed, though not text typed with a Chinese, Japanese or Korean input method. Only sound-alike fixes are learned, never rewrites, changed numbers or ordinary word swaps. All of it stays on this PC."),
            Trailing = toggle,
        });
        var learned = Enumerable.Reverse(_settings.LearnedTerms).ToList();
        foreach (var term in _showAllLearned ? learned : learned.Take(LearnedShown))
        {
            _spelling.Body.Add(new CardDivider());
            _spelling.Body.Add(LearnedRow(term));
        }
        if (_showAllLearned || learned.Count <= LearnedShown) return;
        _spelling.Body.Add(new CardDivider());
        var all = new Button { Content = L("显示全部", "Show all") };
        all.Click += (_, _) =>
        {
            _showAllLearned = true;
            RenderLearning();
        };
        _spelling.Body.Add(new CardRow
        {
            Glyph = Glyphs.List, Title = L($"还有 {learned.Count - LearnedShown} 个", $"{learned.Count - LearnedShown} more"),
            Trailing = all,
        });
    }

    /// <summary>A term learned from a correction, as a row: the term, how it was misheard under it, when, and a ✕ that forgets it.</summary>
    private CardRow LearnedRow(LearnedTerm learned)
    {
        var date = Ui.Text(learned.Date.ToLocalTime().ToString("d", Formatting.DateCulture), TextRole.Caption, Ui.Tertiary);
        date.VerticalAlignment = VerticalAlignment.Center;
        var forget = IconButton(Glyphs.Cancel, L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"));
        forget.Click += (_, _) => _settings.Forget(learned);
        return new CardRow
        {
            Glyph = Glyphs.Dictionary, Title = learned.Term,
            Subtitle = L("听成了 ", "heard as ") + string.Join(L("、", ", "), learned.HeardAs.Select(h => $"“{h}”")),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { date, forget } },
        };
    }

    // MARK: Snippets

    /// <summary>
    /// The snippets: a first row with how many there are and Add Snippet, then a row for each, opening into an editor in
    /// place, and a new one's editor at the end (WO-34), as on macOS.
    /// </summary>
    private void RenderSnippets()
    {
        _snippets.Body.Clear();
        var snippets = _settings.Snippets;
        var addingNew = _editing is { } open && snippets.All(s => s.Id != open.Id);
        var add = new Button { Content = L("添加快捷短语", "Add Snippet"), IsEnabled = !addingNew };
        add.Click += (_, _) => Edit(new Snippet());
        _snippets.Body.Add(new CardRow
        {
            Glyph = Glyphs.TextExpand, Title = SnippetCount(snippets.Count),
            Subtitle = snippets.Count == 0 ? L("例如：说「我的邮箱」，插入 name@example.com", "For example, say “my email” to insert name@example.com") : null,
            Trailing = add,
        });
        foreach (var snippet in snippets)
        {
            // An editor is a panel of its own, not a row: the section's line above it starts at the rows' inset.
            _snippets.Body.Add(_editing?.Id == snippet.Id ? SnippetEditor(snippet, snippets) : SnippetRow(snippet));
        }
        if (addingNew && _editing is { } editing) _snippets.Body.Add(SnippetEditor(editing, snippets));
    }

    /// <summary>The first row's title.</summary>
    private static string SnippetCount(int count) => count switch
    {
        0 => L("还没有快捷短语", "No snippets yet"),
        1 => L("1 个快捷短语", "1 snippet"),
        _ => L($"{count} 个快捷短语", $"{count} snippets"),
    };

    private void Edit(Snippet snippet)
    {
        _editing = snippet;
        _draftTrigger = snippet.Trigger;
        _draftExpansion = snippet.Expansion;
        RenderSnippets();
    }

    /// <summary>A snippet as a row: its trigger as the title, the start of what it inserts under it, and Edit and Delete.</summary>
    private CardRow SnippetRow(Snippet snippet)
    {
        var edit = IconButton(Glyphs.Edit, L("编辑快捷短语", "Edit snippet"));
        edit.Click += (_, _) => Edit(snippet);
        var delete = IconButton(Glyphs.Cancel, L("删除", "Delete"));
        delete.Click += (_, _) =>
        {
            if (_editing?.Id == snippet.Id) _editing = null;
            _settings.DeleteSnippet(snippet);
            RenderSnippets();
        };
        return new CardRow
        {
            Glyph = Glyphs.Page, Title = snippet.Trigger, Subtitle = Preview(snippet.Expansion),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { edit, delete } },
        };
    }

    /// <summary>The expansion on one line (its line breaks as ↵), cut after 60 characters, so a long one doesn't fill the row.</summary>
    private static string Preview(string expansion)
    {
        var line = string.Join(" ↵ ", expansion.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= 60) return line;
        // Not between the two halves of a surrogate pair.
        var cut = char.IsHighSurrogate(line[59]) ? 59 : 60;
        return line[..cut] + "…";
    }

    /// <summary>A snippet being written: its trigger, its expansion (several lines if need be), and why it can't be saved yet.</summary>
    private FrameworkElement SnippetEditor(Snippet original, List<Snippet> snippets)
    {
        var trigger = new TextBox
        {
            Text = _draftTrigger,
            PlaceholderText = L("触发词，比如：我的邮箱", "Trigger, e.g. my email"),
            MaxLength = SnippetExpander.MaxTriggerLength,
        };
        var expansion = new TextBox
        {
            Text = _draftExpansion,
            PlaceholderText = L("替换成的内容，可以多行", "What goes in instead (can be several lines)"),
            MaxLength = SnippetExpander.MaxExpansionLength,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 100,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(expansion, ScrollBarVisibility.Auto);
        var taken = Ui.Text(L("已经有这个触发词了", "That trigger is already in use"), TextRole.Caption, Palette.Brush(Tint.Orange));
        taken.VerticalAlignment = VerticalAlignment.Center;
        var cancel = new Button { Content = L("取消", "Cancel") };
        var save = new Button { Content = L("保存", "Save"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };

        // Another snippet already has this trigger (compared the way dictations are searched for it).
        void Update()
        {
            var key = SnippetExpander.Key(_draftTrigger);
            var isTaken = key.Length > 0 && snippets.Any(s => s.Id != original.Id && SnippetExpander.Key(s.Trigger) == key);
            taken.Visibility = isTaken ? Visibility.Visible : Visibility.Collapsed;
            save.IsEnabled = key.Length > 0 && _draftExpansion.Trim().Length > 0 && !isTaken;
        }
        trigger.TextChanged += (_, _) =>
        {
            _draftTrigger = trigger.Text;
            Update();
        };
        expansion.TextChanged += (_, _) =>
        {
            _draftExpansion = Normalize(expansion.Text);
            Update();
        };
        cancel.Click += (_, _) =>
        {
            _editing = null;
            RenderSnippets();
        };
        save.Click += (_, _) =>
        {
            _editing = null;
            // The expansion exactly as written, indentation and final line break included.
            _settings.SaveSnippet(original with { Trigger = _draftTrigger.Trim(), Expansion = _draftExpansion });
            RenderSnippets();
        };
        Update();

        var footer = new Grid { ColumnSpacing = 8 };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Children.Add(taken);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } };
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        return new StackPanel { Spacing = 8, Padding = new Thickness(Space.L, Space.M, Space.L, Space.M), Children = { trigger, expansion, footer } };
    }

    /// <summary>A borderless button showing only a glyph, named for Narrator.</summary>
    private static Button IconButton(string glyph, string label)
    {
        var button = new Button
        {
            Content = Ui.Icon(glyph, IconSize.Small, Ui.Secondary),
            Padding = new Thickness(Space.S),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Ui.Label(button, label);
        return button;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// A field of several lines in a card, in the TextBox's own look, as macOS' NoteEditor draws a field (WO-34). Its place
    /// in the card is the caller's: the rows' inset all round when it's alone in a card, the rows' text inset under the
    /// row it belongs to. As <paramref name="paper"/> (round 9 §4.6, the clean-up preferences), it has no field of its
    /// own: the card is the sheet, the text in the reading size, with no fill or edge; the caret shows the focus. As on
    /// macOS' NoteEditor.
    /// </summary>
    private static TextBox Editor(string text, double height, string placeholder, Action<string> save, bool paper = false)
    {
        var editor = new TextBox
        {
            Text = text,
            PlaceholderText = placeholder,
            Height = height,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
        };
        if (paper)
        {
            // A TextBox has no line height to set, so the reading role's size only (as Home's Try-it box).
            var sample = new TextBlock();
            Ui.Style(sample, TextRole.Reading);
            editor.FontSize = sample.FontSize;
            editor.Padding = new Thickness(0);
            editor.BorderThickness = new Thickness(0);
            var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            // The template's own states fill and edge the box; set before it's drawn, these keep it bare in each.
            foreach (var key in new[]
            {
                "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
            })
            {
                editor.Resources[key] = transparent;
            }
        }
        ScrollViewer.SetVerticalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        editor.TextChanged += (_, _) => save(Normalize(editor.Text));
        return editor;
    }
}
