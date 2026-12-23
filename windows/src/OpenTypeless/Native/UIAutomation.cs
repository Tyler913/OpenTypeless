using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using TypelessCore;

namespace OpenTypeless.Native;

/// <summary>
/// The slice of the UI Automation client API the edit watcher, the paste, command mode and the capsule's placement need:
/// the focused element, whether it's still the same element, its text, the text around its cursor, the text selected in
/// it, and where that is on the screen. Calls go into
/// the other app's process, so make them off the UI thread.
/// </summary>
internal static class UIAutomation
{
    private const int UIA_IsPasswordPropertyId = 30019;
    private const int UIA_IsTextPatternAvailablePropertyId = 30040;
    private const int UIA_IsValuePatternAvailablePropertyId = 30043;
    private const int UIA_ValueValuePropertyId = 30045;
    private const int UIA_TextPatternId = 10014;

    private static readonly Lazy<IUIAutomation?> Automation = new(() =>
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e"));
            return type == null ? null : (IUIAutomation?)Activator.CreateInstance(type);
        }
        catch (COMException)
        {
            return null;
        }
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    public static IUIAutomationElement? FocusedElement()
    {
        try
        {
            return Automation.Value is { } automation && automation.GetFocusedElement(out var element) == 0 ? element : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    public static bool SameElement(IUIAutomationElement a, IUIAutomationElement b)
    {
        try
        {
            return Automation.Value is { } automation && automation.CompareElements(a, b, out var same) == 0 && same != 0;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return false;
        }
    }

    public static bool IsPassword(IUIAutomationElement element) =>
        element.GetCurrentPropertyValue(UIA_IsPasswordPropertyId, out var value) == 0 && value is true;

    /// <summary>
    /// The text selected in the element (<c>TextPattern.GetSelection</c>, its ranges joined): <see cref="SelectionProbe.Empty"/>
    /// when it has a text pattern and nothing is selected, <see cref="SelectionProbe.Unavailable"/> when it has none (or
    /// didn't answer). Up to <paramref name="maxLength"/> characters a range.
    /// </summary>
    public static SelectionProbe SelectedText(IUIAutomationElement element, int maxLength)
    {
        try
        {
            if (element.GetCurrentPropertyValue(UIA_IsTextPatternAvailablePropertyId, out var hasText) != 0 || hasText is not true
                || element.GetCurrentPattern(UIA_TextPatternId, out var pattern) != 0 || pattern is not IUIAutomationTextPattern textPattern
                || textPattern.GetSelection(out var ranges) != 0 || ranges == null || ranges.GetLength(out var count) != 0)
            {
                return new SelectionProbe.Unavailable();
            }
            var parts = new List<string>();
            for (var i = 0; i < count; i++)
            {
                if (ranges.GetElement(i, out var range) != 0 || range == null) return new SelectionProbe.Unavailable();
                if (range.GetText(maxLength, out var text) != 0) return new SelectionProbe.Unavailable();
                if (!string.IsNullOrEmpty(text)) parts.Add(text);
            }
            return parts.Count == 0 ? new SelectionProbe.Empty() : new SelectionProbe.Text(string.Join("\n", parts));
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return new SelectionProbe.Unavailable();
        }
    }

    /// <summary>The element's text: its value, or for documents (Word, rich editors) the whole text range. Null if unreadable.</summary>
    public static string? Text(IUIAutomationElement element, int maxLength)
    {
        try
        {
            if (element.GetCurrentPropertyValue(UIA_IsValuePatternAvailablePropertyId, out var hasValue) == 0 && hasValue is true
                && element.GetCurrentPropertyValue(UIA_ValueValuePropertyId, out var value) == 0 && value is string text)
            {
                return text;
            }
            if (element.GetCurrentPropertyValue(UIA_IsTextPatternAvailablePropertyId, out var hasText) == 0 && hasText is true
                && element.GetCurrentPattern(UIA_TextPatternId, out var pattern) == 0 && pattern is IUIAutomationTextPattern textPattern
                && textPattern.GetDocumentRange(out var range) == 0 && range != null
                && range.GetText(maxLength, out var document) == 0)
            {
                return document;
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
        }
        return null;
    }

    private const int TextPatternRangeEndpoint_Start = 0, TextPatternRangeEndpoint_End = 1, TextUnit_Character = 0;
    /// <summary>A read around the cursor this long or longer returned more than was asked for.</summary>
    private const int ReadLimit = 64;

    /// <summary>The text either side of the cursor in a field, and the element and selection it was read at.</summary>
    public sealed record CursorContext(string Before, string After, IUIAutomationElement Element, IUIAutomationTextRange Selection);

    /// <summary>
    /// What's just before and after the cursor (or the selection) in the focused element, from its Text pattern: up to
    /// <paramref name="before"/> and <paramref name="after"/> characters, "" at the start or end of the field. Null
    /// unless the element says it isn't a password field and has one selection, and both reads add up.
    /// </summary>
    public static CursorContext? TextAroundCursor(int before, int after)
    {
        try
        {
            if (FocusedElement() is not { } element || IsPasswordField(element) != false || Selection(element) is not { } selection) return null;
            if (selection.Clone(out var head) != 0 || head == null
                || head.MoveEndpointByRange(TextPatternRangeEndpoint_End, selection, TextPatternRangeEndpoint_Start) != 0
                || head.MoveEndpointByUnit(TextPatternRangeEndpoint_Start, TextUnit_Character, -before, out var back) != 0
                || head.GetText(ReadLimit, out var beforeText) != 0 || !Plausible(beforeText, back, before))
            {
                return null;
            }
            if (selection.Clone(out var tail) != 0 || tail == null
                || tail.MoveEndpointByRange(TextPatternRangeEndpoint_Start, selection, TextPatternRangeEndpoint_End) != 0
                || tail.MoveEndpointByUnit(TextPatternRangeEndpoint_End, TextUnit_Character, after, out var onward) != 0
                || tail.GetText(ReadLimit, out var afterText) != 0 || !Plausible(afterText, onward, after))
            {
                return null;
            }
            return new CursorContext(beforeText, afterText, element, selection);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>
    /// Up to <paramref name="count"/> characters just before the cursor (or the selection) in the focused element, for
    /// telling whether text that went in is still the last thing there (see <c>InsertionUndo</c>). Null unless the element
    /// says it isn't a password field and has one selection, and the read adds up.
    /// </summary>
    public static string? TextBeforeCursor(int count)
    {
        var limit = count * 2 + 8;
        try
        {
            if (FocusedElement() is not { } element || IsPasswordField(element) != false || Selection(element) is not { } selection) return null;
            if (selection.Clone(out var head) != 0 || head == null
                || head.MoveEndpointByRange(TextPatternRangeEndpoint_End, selection, TextPatternRangeEndpoint_Start) != 0
                || head.MoveEndpointByUnit(TextPatternRangeEndpoint_Start, TextUnit_Character, -count, out var back) != 0
                || head.GetText(limit, out var text) != 0 || !Plausible(text, back, count, limit))
            {
                return null;
            }
            return text;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>Whether the cursor is still where <paramref name="context"/> was read: the same focused element, with the same selection.</summary>
    public static bool CursorStillAt(CursorContext context)
    {
        try
        {
            return FocusedElement() is { } element && SameElement(element, context.Element)
                && Selection(element) is { } selection && selection.Compare(context.Selection, out var same) == 0 && same != 0;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return false;
        }
    }

    /// <summary>Whether the element is a password field; null when it didn't say.</summary>
    private static bool? IsPasswordField(IUIAutomationElement element) =>
        element.GetCurrentPropertyValue(UIA_IsPasswordPropertyId, out var value) == 0 && value is bool password ? password : null;

    /// <summary>The element's one selection (or degenerate range at the cursor), from its Text pattern.</summary>
    private static IUIAutomationTextRange? Selection(IUIAutomationElement element) =>
        element.GetCurrentPropertyValue(UIA_IsTextPatternAvailablePropertyId, out var hasText) == 0 && hasText is true
        && element.GetCurrentPattern(UIA_TextPatternId, out var pattern) == 0 && pattern is IUIAutomationTextPattern textPattern
        && textPattern.GetSelection(out var ranges) == 0 && ranges != null
        && ranges.GetLength(out var count) == 0 && count == 1
        && ranges.GetElement(0, out var selection) == 0
            ? selection
            : null;

    /// <summary>
    /// Whether a read next to the cursor is what was asked for: the endpoint moved no further than asked, the text isn't
    /// cut off by the read limit, and it's as many characters as the endpoint moved (counted as UTF-16 units or as
    /// graphemes). A provider without a character unit moves by words or lines instead, which this rejects.
    /// </summary>
    private static bool Plausible([NotNullWhen(true)] string? text, int moved, int asked, int limit = ReadLimit)
    {
        if (text == null || text.Length >= limit) return false;
        var count = Math.Abs(moved);
        if (count > asked) return false;
        return count == 0 ? text.Length == 0 : new StringInfo(text).LengthInTextElements <= count && count <= text.Length;
    }

    private const int UIA_ProcessIdPropertyId = 30002, UIA_ControlTypePropertyId = 30003, UIA_HasKeyboardFocusPropertyId = 30008,
                      UIA_AutomationIdPropertyId = 30011, UIA_ClassNamePropertyId = 30012;
    private const int UIA_EditControlTypeId = 50004, UIA_DocumentControlTypeId = 50030;

    /// <summary>
    /// The address of the page in front in <paramref name="window"/>, a browser's (WO-209, only for <c>SiteReader</c>): the
    /// value of the outermost document around the focused element, or, where the page gives none, what the browser's
    /// address field shows, unless the cursor is in it (what's half typed there is nobody's address). Nothing of the page
    /// itself is read. <paramref name="allowed"/> is asked before each step: false once there's no time left.
    /// </summary>
    public static string? PageAddress(nint window, uint process, Func<bool> allowed)
    {
        try
        {
            if (Automation.Value is not { } automation || automation.GetControlViewWalker(out var walker) != 0 || walker == null) return null;
            string? page = null;
            var element = allowed() ? FocusedElement() : null;
            // Another app's by now.
            if (element != null && Property<int>(element, UIA_ProcessIdPropertyId) != (int)process) return null;
            for (var depth = 0; element != null && depth < 100; depth++)
            {
                if (!allowed()) return null;
                if (Property<int>(element, UIA_ControlTypePropertyId) == UIA_DocumentControlTypeId
                    && Value(element) is { Length: > 0 } address) page = address;
                if (walker.GetParentElement(element, out element) != 0) break;
            }
            return page ?? AddressField(automation, walker, window, allowed);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the address field of the browser's <paramref name="window"/> shows: Chromium's and Firefox's by the names they
    /// give it. Looked for among the window's own controls, never inside a page.
    /// </summary>
    private static string? AddressField(IUIAutomation automation, IUIAutomationTreeWalker walker, nint window, Func<bool> allowed)
    {
        if (!allowed() || automation.ElementFromHandle(window, out var root) != 0 || root == null) return null;
        var waiting = new Queue<IUIAutomationElement>([root]);
        while (waiting.TryDequeue(out var parent))
        {
            if (!allowed() || walker.GetFirstChildElement(parent, out var child) != 0) return null;
            while (child != null)
            {
                if (!allowed()) return null;
                var type = Property<int>(child, UIA_ControlTypePropertyId);
                if (type == UIA_EditControlTypeId
                    && (Text(child, UIA_ClassNamePropertyId) == "OmniboxViewViews" || Text(child, UIA_AutomationIdPropertyId) == "urlbar-input"))
                {
                    return Property<bool>(child, UIA_HasKeyboardFocusPropertyId) ? null : Value(child);
                }
                if (type != UIA_DocumentControlTypeId) waiting.Enqueue(child);
                if (walker.GetNextSiblingElement(child, out child) != 0) break;
            }
        }
        return null;

        static string? Text(IUIAutomationElement element, int property) =>
            element.GetCurrentPropertyValue(property, out var value) == 0 ? value as string : null;
    }

    private static string? Value(IUIAutomationElement element) =>
        element.GetCurrentPropertyValue(UIA_ValueValuePropertyId, out var value) == 0 ? value as string : null;

    private static T Property<T>(IUIAutomationElement element, int property) where T : struct =>
        element.GetCurrentPropertyValue(property, out var value) == 0 && value is T found ? found : default;

    // Only the vtable slots before the methods we call need to exist; they are never invoked.
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomation
    {
        [PreserveSig] int CompareElements(IUIAutomationElement first, IUIAutomationElement second, out int areSame);
        void CompareRuntimeIds();
        void GetRootElement();
        [PreserveSig] int ElementFromHandle(nint window, out IUIAutomationElement? element);
        void ElementFromPoint();
        [PreserveSig] int GetFocusedElement(out IUIAutomationElement? element);
        void GetRootElementBuildCache();
        void ElementFromHandleBuildCache();
        void ElementFromPointBuildCache();
        void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        [PreserveSig] int GetControlViewWalker(out IUIAutomationTreeWalker? walker);
    }

    [ComImport, Guid("4042c624-389c-4afc-a630-9df854a541fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTreeWalker
    {
        [PreserveSig] int GetParentElement(IUIAutomationElement element, out IUIAutomationElement? parent);
        [PreserveSig] int GetFirstChildElement(IUIAutomationElement element, out IUIAutomationElement? first);
        void GetLastChildElement();
        [PreserveSig] int GetNextSiblingElement(IUIAutomationElement element, out IUIAutomationElement? next);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        void FindFirst();
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? value);
        // ignoreDefaultValue nonzero: a property the element doesn't give comes back as UI Automation's "not supported"
        // value, not as its default (false for IsPassword), so an answer can be told from a silence.
        [PreserveSig] int GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, [MarshalAs(UnmanagedType.Struct)] out object? value);
        void GetCachedPropertyValue();
        void GetCachedPropertyValueEx();
        void GetCurrentPatternAs();
        void GetCachedPatternAs();
        [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? pattern);
    }

    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTextPattern
    {
        void RangeFromPoint();
        void RangeFromChild();
        [PreserveSig] int GetSelection(out IUIAutomationTextRangeArray? ranges);
        void GetVisibleRanges();
        [PreserveSig] int GetDocumentRange(out IUIAutomationTextRange? range);
    }

    [ComImport, Guid("ce4ae76a-e717-4c98-81ea-47371d028eb6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTextRangeArray
    {
        [PreserveSig] int GetLength(out int length);
        [PreserveSig] int GetElement(int index, out IUIAutomationTextRange? element);
    }

    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTextRange
    {
        [PreserveSig] int Clone(out IUIAutomationTextRange? clone);
        [PreserveSig] int Compare(IUIAutomationTextRange range, out int areSame);
        void CompareEndpoints();
        [PreserveSig] int ExpandToEnclosingUnit(int textUnit);
        void FindAttribute();
        void FindText();
        [PreserveSig] int GetAttributeValue(int attributeId, [MarshalAs(UnmanagedType.Struct)] out object? value);
        // Left, top, width and height of each line the range is on, one after the other, in screen pixels.
        [PreserveSig] int GetBoundingRectangles([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_R8)] out double[]? rectangles);
        void GetEnclosingElement();
        [PreserveSig] int GetText(int maxLength, [MarshalAs(UnmanagedType.BStr)] out string? text);
        void Move();
        [PreserveSig] int MoveEndpointByUnit(int endpoint, int unit, int count, out int moved);
        [PreserveSig] int MoveEndpointByRange(int sourceEndpoint, IUIAutomationTextRange range, int targetEndpoint);
    }
}

/// <summary>
/// The Windows spell checker (the one behind every text box's red squiggles), used to tell ordinary English
/// words from names and terms. UI thread only.
/// </summary>
internal static class SpellChecker
{
    private static readonly Lazy<ISpellChecker?> English = new(() =>
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("7ab36653-1796-484b-bdfa-e74f1db7c1dc"));
            if (type == null || Activator.CreateInstance(type) is not ISpellCheckerFactory factory) return null;
            foreach (var language in new[] { "en-US", "en-GB" })
            {
                if (factory.IsSupported(language, out var supported) == 0 && supported != 0
                    && factory.CreateSpellChecker(language, out var checker) == 0)
                {
                    return checker;
                }
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
        }
        return null;
    });

    /// <summary>An everyday English word, per the system spelling dictionary. False when there's no English dictionary.</summary>
    public static bool IsCommonWord(string word)
    {
        try
        {
            if (English.Value is not { } checker || checker.Check(word.ToLowerInvariant(), out var errors) != 0 || errors == null) return false;
            // S_FALSE: no spelling errors in the word.
            var hr = errors.Next(out var error);
            if (error != 0) Marshal.Release(error);
            return hr == 1;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return false;
        }
    }

    [ComImport, Guid("8e018a9d-2415-4677-bf08-794ea61f94bb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        void GetSupportedLanguages();
        [PreserveSig] int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag, out int value);
        [PreserveSig] int CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag, out ISpellChecker? value);
    }

    [ComImport, Guid("b6fd0b71-e2bc-4653-8d05-f197e412770b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        void GetLanguageTag();
        [PreserveSig] int Check([MarshalAs(UnmanagedType.LPWStr)] string text, out IEnumSpellingError? value);
    }

    [ComImport, Guid("803e3bd4-2828-4410-8290-418d1d73c762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        [PreserveSig] int Next(out nint value);
    }
}
