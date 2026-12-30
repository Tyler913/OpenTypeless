// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The words of Style's About me (WO-186), which the mode editor's link and the sync folder's kept versions say too. As
/// macOS' <c>AboutMeText</c>.
/// </summary>
internal static class AboutMeText
{
    public static string Heading => L("个人信息", "Personal info");

    /// <summary>Where it's used, under the card and as the link's tooltip once there's a name.</summary>
    public static string Caption => L("自定义模式和「提问」会用到，整理不会。", "Used by custom modes and Ask, not by clean-up.");

    public static string Title(AboutMeField field) => field switch
    {
        AboutMeField.Name => L("名字", "Your name"),
        AboutMeField.SignOff => L("落款", "Sign-off"),
        _ => L("工作", "What you do"),
    };

    /// <summary>An example of the field, as its tooltip (4.6.1: was the empty field's prompt; Words keeps one "e.g." a screen).</summary>
    public static string Example(AboutMeField field) => field switch
    {
        AboutMeField.SignOff => L("例如：祝好，小林", "For example: Best, Sam"),
        AboutMeField.Work => L("例如：产品设计", "For example: product design"),
        _ => "",
    };

    /// <summary>
    /// The mode editor's link to the card: "About me ›", or "Add your name ›" while there's neither a name nor a sign-off
    /// (WO-203), which its tooltip gives the reason for.
    /// </summary>
    public static Button Link(AppSettings settings, Action<SettingsAnchor> land)
    {
        var link = Sheet.Link("", () => land(Anchor));
        void Say()
        {
            var signs = settings.AboutMe.Signs;
            var title = signs ? Heading : L("填写名字", "Add a name");
            ((TextBlock)link.Content).Text = title + " ›";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, title);
            ToolTipService.SetToolTip(link, signs ? Caption
                : L("落款需要名字。自定义模式和「提问」会用到，整理不会。",
                    "A sign-off needs a name. Used by custom modes and Ask, not by clean-up."));
        }
        Say();
        // Back from the card, where the name may have been typed.
        link.Loaded += (_, _) => Say();
        return link;
    }

    /// <summary>Where the card is, for the mode editor's link.</summary>
    public static SettingsAnchor Anchor => new(SettingsPage.You, Heading);
}

/// <summary>
/// Style's About me: the speaker's name, how they sign off (one line or two) and what they do, each optional and kept as it's
/// typed (<see cref="AboutMe.Typed"/>: no control characters, cut at the field's limit), a counter from three quarters of it.
/// The three fields are as wide as each other, so it reads as a form. A part of You's card (4.0). As macOS' <c>AboutMeCard</c>.
/// </summary>
internal sealed class AboutMeCard
{
    /// <summary>The least room for a field beside its name: an example whole in it.</summary>
    private const double FieldLeast = 200;
    /// <summary>A line of the box's 14 px text, as WinUI sets it.</summary>
    private const double LineDips = 20;
    /// <summary>The sign-off's box is as tall as its text, from two lines to four, with its padding and its 1 px edges, then scrolls.</summary>
    private const double SignOffMin = 2 * LineDips + 2 * Space.S + 2;
    private const double SignOffMax = 4 * LineDips + 2 * Space.S + 2;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly Dictionary<AboutMeField, TextBox> _boxes = [];

    /// <summary>The part, for You's card.</summary>
    public CardPart Part { get; }

    public AboutMeCard()
    {
        var form = new FormRows(FieldLeast);
        // The work before the sign-off, whose field is the tallest.
        foreach (var field in new[] { AboutMeField.Name, AboutMeField.Work, AboutMeField.SignOff }) AddRow(form, field);
        var caption = Ui.Text(AboutMeText.Caption, TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        // 4.4: no "Personal info" over the fields: the section over the card says Personal.
        Part = new CardPart(AboutMeText.Heading, new StackPanel { Spacing = Space.S, Children = { form, caption } }, headless: true);
        Part.Loaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnSettingsChanged;
            _settings.PropertyChanged += OnSettingsChanged;
            foreach (var field in Enum.GetValues<AboutMeField>()) Follow(field);
        };
        Part.Unloaded += (_, _) => _settings.PropertyChanged -= OnSettingsChanged;
    }

    private string Kept(AboutMeField field) => field switch
    {
        AboutMeField.Name => _settings.AboutMeName,
        AboutMeField.SignOff => _settings.AboutMeSignOff,
        _ => _settings.AboutMeWork,
    };

    private void Keep(AboutMeField field, string text)
    {
        if (Kept(field) == text) return;
        switch (field)
        {
            case AboutMeField.Name: _settings.AboutMeName = text; break;
            case AboutMeField.SignOff: _settings.AboutMeSignOff = text; break;
            default: _settings.AboutMeWork = text; break;
        }
    }

    private static string Typed(TextBox box) => box.Text.Replace("\r\n", "\n").Replace('\r', '\n');

    private void AddRow(FormRows form, AboutMeField field)
    {
        var title = AboutMeText.Title(field);
        var signOff = field == AboutMeField.SignOff;
        var box = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = signOff,
            TextWrapping = signOff ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Text = Kept(field),
        };
        if (AboutMeText.Example(field) is { Length: > 0 } example) ToolTipService.SetToolTip(box, example);
        _boxes[field] = box;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, title);
        LandingRow.Set(box, title);
        FrameworkElement place = box;
        if (signOff)
        {
            box.CornerRadius = new CornerRadius(Sheet.ControlRadius);
            box.Padding = new Thickness(Space.S);
            box.MinHeight = SignOffMin;
            box.MaxHeight = SignOffMax;
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            place = EditorFade.Around(box);
        }
        else
        {
            StylePage.SheetBox(box);
        }
        var limit = AboutMe.Limit(field);
        var counter = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
        counter.VerticalAlignment = VerticalAlignment.Center;
        void Count()
        {
            counter.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(box.Text), limit, limit * 3 / 4) ?? "";
            counter.Visibility = counter.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        box.TextChanged += (_, _) =>
        {
            var typed = Typed(box);
            var kept = AboutMe.Typed(typed, field);
            if (kept != typed)
            {
                // Raises this again, with the text as it's kept, the caret where it was.
                var caret = box.SelectionStart;
                box.Text = kept;
                box.SelectionStart = Math.Min(caret, box.Text.Length);
                return;
            }
            // The box's own first TextChanged, as it loads, carries the kept text back: nothing is written then.
            Keep(field, kept);
            Count();
        };
        Count();
        // The counter comes after the field, at its end, only near the limit.
        Grid.SetColumn(counter, 1);
        counter.Margin = new Thickness(Space.S, 0, 0, 0);
        form.Children.Add(Ui.Text(title, TextRole.RowTitle, Sheet.PrimaryBrush));
        form.Children.Add(new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { place, counter },
        });
    }

    /// <summary>A settings file or the sync folder brought another text: shown, unless it's being typed in.</summary>
    private void Follow(AboutMeField field)
    {
        var box = _boxes[field];
        var kept = Kept(field);
        if (box.FocusState == FocusState.Unfocused && Typed(box) != kept) box.Text = kept;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        AboutMeField? field = e.PropertyName switch
        {
            nameof(AppSettings.AboutMeName) => AboutMeField.Name,
            nameof(AppSettings.AboutMeSignOff) => AboutMeField.SignOff,
            nameof(AppSettings.AboutMeWork) => AboutMeField.Work,
            _ => null,
        };
        if (field is { } changed) Part.DispatcherQueue.TryEnqueue(() => Follow(changed));
    }
}
