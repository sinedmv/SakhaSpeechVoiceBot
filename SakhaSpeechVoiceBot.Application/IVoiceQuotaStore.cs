namespace SakhaSpeechVoiceBot.Application;

public interface IVoiceQuotaStore
{
    // Atomically checks the rolling request limit and remaining daily budgets, then records an allowed attempt.
    ValueTask<VoiceQuotaDecision> TryStartAsync(VoiceQuotaSubject subject, int seconds, CancellationToken cancellationToken);

    // Atomically rechecks and charges both daily budgets immediately before recognition.
    ValueTask<VoiceQuotaDecision> TryChargeAsync(VoiceQuotaSubject subject, int seconds, CancellationToken cancellationToken);

    ValueTask<bool> TryNotifyChatAsync(long chatId, CancellationToken cancellationToken);
}

public readonly record struct VoiceQuotaSubject(long Id, bool IsChat = false);

public enum VoiceQuotaDecision
{
    Allowed,
    RateLimited,
    UserDailyLimit,
    GlobalDailyLimit
}
