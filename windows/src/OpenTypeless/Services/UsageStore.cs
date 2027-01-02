using Microsoft.UI.Dispatching;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The Home page's numbers: words, speaking time and spend per day, in <c>usage.json</c> next to the settings. The
/// ledger outlives History (which drops old dictations), so totals keep growing from the day the app was installed.
/// UI-thread only, like the history store; the file is written by <see cref="AppDataWrites"/>.
/// </summary>
public sealed class UsageStore
{
    public static UsageStore Shared { get; } = new();

    public event Action? Changed;

    private static string FilePath => Path.Combine(AppPaths.Support, "usage.json");

    public UsageLedger Ledger { get; }

    private UsageStore()
    {
        UsageLedger? loaded;
        using (AppLog.During("usage.load")) loaded = UsageLedger.Load(FilePath);
        if (loaded is { } ledger)
        {
            Ledger = ledger;
        }
        else
        {
            // First run of a version with the Home page: start from the dictations History still has, once it has read
            // them all (the oldest are read off the UI thread, see HistoryStore.Load). Not saved before then, so a quit in
            // between starts over next time.
            Ledger = new UsageLedger();
            HistoryStore.Shared.WhenLoaded(() =>
            {
                foreach (var record in HistoryStore.Shared.Records.ToList())
                {
                    if (CountIfFinished(record)) HistoryStore.Shared.Update(record);
                }
                using (AppLog.During("usage.save")) Ledger.Save(FilePath, AppDataWrites.Queue);
                Changed?.Invoke();
            });
        }
    }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>
    /// Adds a finished dictation's words, speaking time and busy time (the recording plus the wait from release to the
    /// text being handed over, which time saved is measured against) once. Returns whether it was counted now, so the
    /// caller saves the record's <see cref="DictationRecord.Counted"/> flag and a retry doesn't count it again. A
    /// transcribed file isn't counted: its words weren't dictated, and an hour-long meeting would swamp the words and the
    /// time saved over typing. What it cost is counted all the same (<see cref="Record"/>).
    /// </summary>
    public bool CountIfFinished(DictationRecord record)
    {
        if (record.IsFile || record.Counted == true || record.Status is not (DictationStatus.Done or DictationStatus.PolishFailed)) return false;
        var words = WordCount.Count(record.FinalText);
        if (words == 0) return false;
        var busy = record.Duration + Math.Max(0, record.Timing?.Delivered ?? 0);
        Ledger.AddDictation(DateOnly.FromDateTime(record.Date.LocalDateTime), words, record.Duration, busy);
        record.Counted = true;
        return true;
    }

    /// <summary>
    /// Records one dictation's processing: its cost today, and its words if it just finished. Returns the spending
    /// reminder that cost brings due, if any (see <see cref="SpendLimit"/>); it's saved as shown, so it comes once a month.
    /// </summary>
    public SpendReminder? Record(DictationRecord record, double transcriptionCost, double cleanupCost, int unpriced)
    {
        CountIfFinished(record);
        var today = Today;
        var before = Ledger.Month(today).Cost;
        Ledger.AddCost(today, transcriptionCost, cleanupCost, unpriced);
        using (AppLog.During("usage.save")) Ledger.Save(FilePath, AppDataWrites.Queue);
        var reminder = SpendReminderFor(today, before);
        Changed?.Invoke();
        return reminder;
    }

    /// <summary>
    /// Adds what a clean-up model request made outside any dictation cost (learning the writing style, see StyleLearner)
    /// to today's spend. Returns the spending reminder that brings due, if any.
    /// </summary>
    public SpendReminder? RecordCleanUp(double cost, int unpriced)
    {
        var today = Today;
        var before = Ledger.Month(today).Cost;
        Ledger.AddCost(today, 0, cost, unpriced);
        using (AppLog.During("usage.save")) Ledger.Save(FilePath, AppDataWrites.Queue);
        var reminder = SpendReminderFor(today, before);
        Changed?.Invoke();
        return reminder;
    }

    /// <summary>This calendar month's spend (what Home shows as "this month") against the monthly limit, while one is set.</summary>
    public (double Spent, double Limit)? MonthlySpend =>
        AppSettings.Shared.ActiveSpendLimit is { } limit ? (Ledger.Month(Today).Cost, limit) : null;

    private SpendReminder? SpendReminderFor(DateOnly today, double spentBefore)
    {
        var settings = AppSettings.Shared;
        if (settings.ActiveSpendLimit is not { } limit) return null;
        var spent = Ledger.Month(today).Cost;
        var saved = settings.SpendReminderState;
        var outcome = SpendLimit.Check(spentBefore, spent, limit, SpendLimit.MonthKey(today), saved);
        if (outcome.State != saved) settings.SpendReminderState = outcome.State;
        return outcome.Reminder is { } level ? new SpendReminder(level, spent, limit) : null;
    }
}

/// <summary>A spending reminder that came due (see <see cref="SpendLimit"/>), shown in the capsule once the dictation is done.</summary>
public sealed record SpendReminder(SpendLimit.Level Level, double Spent, double Limit)
{
    public string Message
    {
        get
        {
            var amount = UsageFormat.Money(Spent);
            var cap = UsageFormat.Money(Limit);
            if (Level == SpendLimit.Level.Reached)
            {
                return L($"本月花费已达上限：{amount} / {cap}。听写不受影响",
                         $"You've reached this month's spending limit: {amount} of {cap}. Dictation keeps working");
            }
            var percent = (int)Math.Round(SpendLimit.WarningFraction * 100);
            return L($"本月已花费 {amount}，达到上限 {cap} 的 {percent}%",
                     $"This month's spend is {amount}, {percent}% of your {cap} limit");
        }
    }
}

/// <summary>
/// OpenRouter's price list, kept fresh: loaded from the cached <c>openrouter-prices.json</c> at launch, downloaded
/// again when it's more than six hours old (checked hourly and whenever the Home or Models page opens).
/// </summary>
public sealed class PriceStore
{
    public static PriceStore Shared { get; } = new();

    public event Action? Changed;

    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);
    private static string FilePath => Path.Combine(AppPaths.Support, "openrouter-prices.json");

    private readonly DispatcherQueue? _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly DispatcherQueueTimer? _timer;
    private bool _refreshing;
    /// <summary>The models going soon that the log has named in this run.</summary>
    private readonly HashSet<string> _namedRetiring = [];

    public PriceCatalog Catalog { get; private set; } = PriceCatalog.Empty;

    private PriceStore()
    {
        try
        {
            if (File.Exists(FilePath) && PriceCatalog.FromJson(File.ReadAllText(FilePath)) is { } cached) Catalog = cached;
        }
        catch (IOException) { }
        _timer = _dispatcher?.CreateTimer();
        if (_timer != null)
        {
            _timer.Interval = TimeSpan.FromHours(1);
            _timer.Tick += (_, _) => RefreshIfStale();
            _timer.Start();
        }
    }

    /// <summary>What a model costs: OpenRouter's live price, or the price the user entered for any other provider.</summary>
    public ModelPrice? Price(ProviderId provider, string model) =>
        provider == ProviderId.OpenRouter ? Catalog.Price(model) : AppSettings.Shared.CustomPrice(provider, model);

    /// <summary>OpenRouter's models in use, main and backup, that its list says are shut down soon (see <see cref="ModelRetirement"/>).</summary>
    public IReadOnlyList<ModelRetirement.Notice> RetiringModels()
    {
        var settings = AppSettings.Shared;
        if (!settings.IsConfigured(ProviderId.OpenRouter)) return [];
        var models = new List<string>();
        if (settings.SpeechEngine == SpeechEngine.Provider)
        {
            if (settings.SttProvider == ProviderId.OpenRouter) models.Add(settings.SttModel);
            if (settings.SttBackupEnabled && settings.SttBackupProvider == ProviderId.OpenRouter) models.Add(settings.SttBackupModel);
        }
        // With clean-up off too: modes, questions and edits still ask it.
        if (settings.PolishProvider == ProviderId.OpenRouter)
        {
            models.Add(settings.PolishModel);
            foreach (var mode in settings.CustomModes)
            {
                if (CustomModes.Model(mode, ProviderId.OpenRouter) is { } own) models.Add(own);
            }
        }
        if (settings.PolishBackupEnabled && settings.PolishBackupProvider == ProviderId.OpenRouter) models.Add(settings.PolishBackupModel);
        return ModelRetirement.Notices(models, Catalog.Expirations, UsageLedger.Key(DateOnly.FromDateTime(DateTime.UtcNow)));
    }

    /// <summary>Names them in the log, each once per run.</summary>
    private void LogRetiringModels()
    {
        foreach (var notice in RetiringModels())
        {
            if (_namedRetiring.Add(notice.Model)) AppLog.Info("models", "in use and going soon: " + notice.Text);
        }
    }

    public void RefreshIfStale(TimeSpan? maxAge = null)
    {
        LogRetiringModels();
        if (_refreshing || !Catalog.IsOlderThan(maxAge ?? MaxAge, DateTimeOffset.UtcNow)) return;
        _refreshing = true;
        _ = Refresh();

        async Task Refresh()
        {
            try
            {
                var endpoint = AppSettings.Shared.Endpoint(ProviderId.OpenRouter);
                var catalog = await PriceCatalog.Fetch(endpoint?.BaseUrl);
                await File.WriteAllTextAsync(FilePath, catalog.ToJson());
                Catalog = catalog;
                LogRetiringModels();
                Changed?.Invoke();
            }
            catch (Exception error)
            {
                AppLog.Debug("prices", "refresh failed: " + error.Message);
            }
            finally
            {
                _refreshing = false;
            }
        }
    }
}
