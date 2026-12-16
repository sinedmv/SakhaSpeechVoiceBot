using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SakhaSpeechVoiceBot.Application;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class VoiceMessageHandler(
    ITelegramBotClient bot,
    TranscribeVoice transcribeVoice,
    TelegramReplySender replies,
    VoiceLimits limits,
    IVoiceQuotaStore quota,
    ILogger<VoiceMessageHandler> logger) : IChatMessageHandler
{
    public bool Handles(Message message) =>
        message.Voice is not null && message.Chat.Type is ChatType.Private or ChatType.Group or ChatType.Supergroup;

    public async Task HandleAsync(Message message, CancellationToken cancellationToken)
    {
        if (message.Voice is not { } voice)
        {
            return;
        }

        var startedAt = Stopwatch.GetTimestamp();
        logger.LogInformation("Получено голосовое сообщение. Тип чата {ChatType}, длительность {AudioDurationSeconds} с, размер {AudioSizeBytes} байт.",
            message.Chat.Type, voice.Duration, voice.FileSize);

        var subject = message.SenderChat is null && message.From is { } sender
            ? new VoiceQuotaSubject(sender.Id)
            : new VoiceQuotaSubject(message.Chat.Id, IsChat: true);
        var reply = await PrepareReplyAsync(voice, subject, cancellationToken);
        var elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        var errorCode = (int?)(reply.Error as HttpRequestException)?.StatusCode ?? (reply.Error as ApiRequestException)?.ErrorCode;
        logger.Log(reply.Error is null ? LogLevel.Information : LogLevel.Warning,
            "Обработка голосового завершена. Итог {Outcome}, тип чата {ChatType}, длительность {AudioDurationSeconds} с, размер {AudioSizeBytes} байт, " +
            "время обработки {ElapsedMilliseconds} мс, тип ошибки {ErrorType}, код {ErrorCode}.",
            reply.Outcome, message.Chat.Type, voice.Duration, voice.FileSize, elapsedMilliseconds, reply.Error?.GetType().Name, errorCode);

        if (!reply.IsLimit || message.Chat.Type == ChatType.Private || await quota.TryNotifyChatAsync(message.Chat.Id, cancellationToken))
        {
            await replies.SendAsync(message, reply.Text, cancellationToken);
        }
    }

    private async Task<VoiceReply> PrepareReplyAsync(Voice voice, VoiceQuotaSubject subject, CancellationToken cancellationToken)
    {
        if (voice.FileSize > limits.MaxVoiceBytes)
        {
            return FileTooLargeReply();
        }

        if (voice.Duration < 0 || voice.Duration > limits.MaxVoiceSeconds)
        {
            return new($"Куолас {limits.MaxVoiceSeconds} сөкүүндэттэн уһун буолуо суохтаах.", "DurationLimit", IsLimit: true);
        }

        var seconds = Math.Max(1, voice.Duration);
        var decision = await quota.TryStartAsync(subject, seconds, cancellationToken);
        if (decision != VoiceQuotaDecision.Allowed)
        {
            return QuotaReply(decision);
        }

        var failureOutcome = "DownloadFailed";
        using var audio = new VoiceDownloadStream(limits.MaxVoiceBytes);
        try
        {
            var file = await bot.GetFile(voice.FileId, cancellationToken);
            if (file.FileSize > limits.MaxVoiceBytes)
            {
                return FileTooLargeReply();
            }

            await bot.DownloadFile(file, audio, cancellationToken);

            decision = await quota.TryChargeAsync(subject, seconds, cancellationToken);
            if (decision != VoiceQuotaDecision.Allowed)
            {
                return QuotaReply(decision);
            }

            failureOutcome = "RecognitionFailed";
            var transcript = await transcribeVoice.ExecuteAsync(audio.ToArray(), voice.Duration, cancellationToken);
            return transcript is null
                ? new("Этиллибит тыллары араарар сатаммата.", "NoSpeech")
                : new(transcript, "Recognized");
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsRecognitionError(error))
        {
            return audio.LimitExceeded
                ? FileTooLargeReply()
                : new("Куолаһы тиэкискэ көһөрөр сатаммата. Иккистээн ыытан көрүҥ.", failureOutcome, error);
        }
    }

    private VoiceReply FileTooLargeReply()
    {
        var maxBytes = limits.MaxVoiceBytes.ToString("N0", CultureInfo.GetCultureInfo("ru-RU"));
        return new($"Куолас {maxBytes} баайттан улахан буолуо суохтаах.", "FileTooLarge", IsLimit: true);
    }

    private static VoiceReply QuotaReply(VoiceQuotaDecision decision) => new(decision switch
    {
        VoiceQuotaDecision.RateLimited => "Биир мүнүүтэ кэтэһэн баран иккистээн ыытан көрүҥ.",
        VoiceQuotaDecision.UserDailyLimit => "Бүгүн эйиэхэ бэриллибит бириэмэ боту туттарга бүттэ. Сарсын иккистээн ыытан көрүҥ.",
        VoiceQuotaDecision.GlobalDailyLimit => "Бүгүн бот үлэлиир бириэмэтэ бүттэ. Сарсын иккистээн ыытан көрүҥ.",
        _ => throw new ArgumentOutOfRangeException(nameof(decision))
    }, decision.ToString(), IsLimit: true);

    private static bool IsRecognitionError(Exception error) =>
        error is RequestException or HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException;

    private sealed record VoiceReply(string Text, string Outcome, Exception? Error = null, bool IsLimit = false);
}
