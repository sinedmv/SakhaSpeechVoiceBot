using SakhaSpeechVoiceBot.Application;

namespace SakhaSpeechVoiceBot.Infrastructure;

public sealed class InMemoryVoiceQuotaStore(VoiceLimits limits, TimeProvider timeProvider) : IVoiceQuotaStore
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly object gate = new();
    private readonly Dictionary<VoiceQuotaSubject, Queue<DateTimeOffset>> attempts = new();
    private readonly Dictionary<VoiceQuotaSubject, int> dailySeconds = new();
    private readonly Dictionary<long, DateTimeOffset> chatNotices = new();
    private DateTimeOffset nextCleanup;
    private DateOnly currentDay;
    private int totalDailySeconds;

    public ValueTask<VoiceQuotaDecision> TryStartAsync(VoiceQuotaSubject subject, int seconds, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            var dailyDecision = CheckDailyBudgets(subject, seconds, now);
            CleanupExpiredWindows(now);
            if (dailyDecision != VoiceQuotaDecision.Allowed)
            {
                return ValueTask.FromResult(dailyDecision);
            }

            if (!attempts.TryGetValue(subject, out var timestamps))
            {
                timestamps = new Queue<DateTimeOffset>();
                attempts.Add(subject, timestamps);
            }

            while (timestamps.TryPeek(out var oldest) && oldest <= now - Window)
            {
                timestamps.Dequeue();
            }

            if (timestamps.Count >= limits.MaxRequestsPerMinute)
            {
                return ValueTask.FromResult(VoiceQuotaDecision.RateLimited);
            }

            timestamps.Enqueue(now);
            return ValueTask.FromResult(VoiceQuotaDecision.Allowed);
        }
    }

    public ValueTask<VoiceQuotaDecision> TryChargeAsync(VoiceQuotaSubject subject, int seconds, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var decision = CheckDailyBudgets(subject, seconds, timeProvider.GetUtcNow());
            if (decision == VoiceQuotaDecision.Allowed)
            {
                dailySeconds[subject] = dailySeconds.GetValueOrDefault(subject) + seconds;
                totalDailySeconds += seconds;
            }

            return ValueTask.FromResult(decision);
        }
    }

    public ValueTask<bool> TryNotifyChatAsync(long chatId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            CleanupExpiredWindows(now);
            if (chatNotices.TryGetValue(chatId, out var lastNotice) && lastNotice > now - Window)
            {
                return ValueTask.FromResult(false);
            }

            chatNotices[chatId] = now;
            return ValueTask.FromResult(true);
        }
    }

    private VoiceQuotaDecision CheckDailyBudgets(VoiceQuotaSubject subject, int seconds, DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (day != currentDay)
        {
            currentDay = day;
            dailySeconds.Clear();
            totalDailySeconds = 0;
        }

        if (seconds > limits.GlobalDailySeconds - totalDailySeconds)
        {
            return VoiceQuotaDecision.GlobalDailyLimit;
        }

        return seconds > limits.UserDailySeconds - dailySeconds.GetValueOrDefault(subject)
            ? VoiceQuotaDecision.UserDailyLimit
            : VoiceQuotaDecision.Allowed;
    }

    private void CleanupExpiredWindows(DateTimeOffset now)
    {
        if (now < nextCleanup)
        {
            return;
        }

        var cutoff = now - Window;
        foreach (var (subject, timestamps) in attempts)
        {
            if (timestamps.Last() <= cutoff)
            {
                attempts.Remove(subject);
            }
        }

        foreach (var (chatId, lastNotice) in chatNotices)
        {
            if (lastNotice <= cutoff)
            {
                chatNotices.Remove(chatId);
            }
        }

        nextCleanup = now + Window;
    }
}
