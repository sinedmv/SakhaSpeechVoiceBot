namespace SakhaSpeechVoiceBot.Application;

public sealed class VoiceLimits
{
    public const int TelegramMaxFileBytes = 20 * 1024 * 1024;

    public int MaxVoiceSeconds { get; init; } = 180;
    public int MaxVoiceBytes { get; init; } = 1_000_000;
    public int MaxRequestsPerMinute { get; init; } = 3;
    public int UserDailySeconds { get; init; } = 10 * 60;
    public int GlobalDailySeconds { get; init; } = 10 * 60 * 60;
}
