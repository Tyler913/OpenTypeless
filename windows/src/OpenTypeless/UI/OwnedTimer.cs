using Microsoft.UI.Dispatching;

namespace OpenTypeless.UI;

/// <summary>
/// A DispatcherQueueTimer whose tick holds its owner weakly. A timer kept in a page's field and ticking into the page
/// is a cycle the GC can't see through: the page holds the timer's wrapper, the native timer holds the handler, and a
/// handler held from native code is a root for as long as the timer lives. So a page, a window or a model that kept
/// such a timer was never freed, with nothing managed holding it (CI's --measure-ui: every Home, History and Modes
/// page made, still alive after full collections). Here the handler reaches the owner through a weak reference, so
/// the owner goes when nothing else holds it, and its timer with it.
/// </summary>
internal static class OwnedTimer
{
    /// <summary>
    /// A timer on <paramref name="queue"/> that calls <paramref name="tick"/> with <paramref name="owner"/>. The tick
    /// must be a static lambda: one that captured the owner would hold it strongly again.
    /// </summary>
    public static DispatcherQueueTimer Create<T>(DispatcherQueue queue, T owner, Action<T, DispatcherQueueTimer> tick) where T : class
    {
        var timer = queue.CreateTimer();
        var weak = new WeakReference<T>(owner);
        timer.Tick += (sender, _) =>
        {
            if (weak.TryGetTarget(out var target)) tick(target, sender);
            else sender.Stop();
        };
        return timer;
    }
}
