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
    public static string Heading => L("关于我", "About me");

    /// <summary>Where it's used, under the card and as the link's tooltip once there's a name.</summary>
    public static string Caption => L("你的模式和「提问」会用到这些，整理不会。", "Your modes and Ask use this. Clean-up doesn't.");

    public static string Title(AboutMeField field) => field switch
    {
        AboutMeField.Name => L("你的名字", "Your name"),
        AboutMeField.SignOff => L("你的落款", "How you sign off"),
        _ => L("你的工作", "What you do"),
    };

    /// <summary>An example in the empty field; the name needs none.</summary>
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
            var title = signs ? Heading : L("填写你的名字", "Add your name");
            ((TextBlock)link.Content).Text = title + " ›";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, title);
            ToolTipService.SetToolTip(link, signs ? Caption
                : L("落款需要你的名字。你的模式和「提问」会用到，整理不会。",
                    "A sign-off needs your name. Your modes and Ask use it, clean-up doesn't."));
        }
        Say();
        // Back from the card, where the name may have been typed.
        link.Loaded += (_, _) => Say();
        return link;
    }

    /// <summary>Where the card is, for the mode editor's link.</summary>
    public static SettingsAnchor Anchor => new(SettingsPage.Style, Heading);
}

/// <summary>
/// Style's About me: the speaker's name, how they sign off (one line or two) and what they do, each optional and kept as it's
/// typed (<see cref="AboutMe.Typed"/>: no control characters, cut at the field's limit), a counter from three quarters of it.
/// The three fields are as wide as each other, so the card reads as a form. As macOS' <c>AboutMeCard</c>.
/// </summary>
internal sealed class AboutMeCard
{
    private const double FieldWidth = 320;
    /// <summary>A line of the box's 14 px text, as WinUI sets it.</summary>
    private const double LineDips = 20;
    /// <summary>The sign-off's box is as tall as its text, from two lines to four, with its padding and its 1 px edges, then scrolls.</summary>
    private const double SignOffMin = 2 * LineDips + 2 * Space.S + 2;
    private const double SignOffMax = 4 * LineDips + 2 * Space.S + 2;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly Dictionary<AboutMeField, TextBox> _boxes = [];

    /// <summary>The section, for the page.</summary>
    public CardSection Section { get; } = new() { Title = AboutMeText.Heading, Footer = AboutMeText.Caption };

    public AboutMeCard()
    {
        foreach (var field in Enum.GetValues<AboutMeField>()) Section.Body.Add(Row(field));
        Section.Loaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnSettingsChanged;
            _settings.PropertyChanged += OnSettingsChanged;
            foreach (var field in Enum.GetValues<AboutMeField>()) Follow(field);
        };
        Section.Unloaded += (_, _) => _settings.PropertyChanged -= OnSettingsChanged;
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

    private CardRow Row(AboutMeField field)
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
            PlaceholderText = AboutMeText.Example(field),
            Width = FieldWidth,
        };
        _boxes[field] = box;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, title);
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
        return new CardRow
        {
            Title = title,
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { counter, place } },
        };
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
        if (field is { } changed) Section.DispatcherQueue.TryEnqueue(() => Follow(changed));
    }
}
