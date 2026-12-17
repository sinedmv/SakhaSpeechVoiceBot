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

internal sealed class TelegramMediaTranscriber(
    ITelegramBotClient bot,
    TranscribeVoice transcribeVoice,
    TelegramReplySender replies,
    VoiceLimits limits,
    IVoiceQuotaStore quota,
    ILogger<TelegramMediaTranscriber> logger)
{
    public async Task TranscribeAsync(Message message, MessageType mediaType, string fileId, int duration, long? fileSize,
        CancellationToken cancellationToken, Func<Stream, Stream, CancellationToken, Task>? extractAudio = null)
    {
        var startedAt = Stopwatch.GetTimestamp();
        logger.LogInformation("Получено сообщение {MediaType}. Тип чата {ChatType}, длительность {DurationSeconds} с, размер {FileSizeBytes} байт.",
            mediaType, message.Chat.Type, duration, fileSize);

        var subject = message.SenderChat is null && message.From is { } sender
            ? new VoiceQuotaSubject(sender.Id)
            : new VoiceQuotaSubject(message.Chat.Id, IsChat: true);
        var reply = await PrepareReplyAsync(fileId, duration, fileSize, mediaType == MessageType.VideoNote, subject, extractAudio, cancellationToken);
        var elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        var errorCode = (int?)(reply.Error as HttpRequestException)?.StatusCode ?? (reply.Error as ApiRequestException)?.ErrorCode;
        logger.Log(reply.Error is null ? LogLevel.Information : LogLevel.Warning,
            "Обработка сообщения {MediaType} завершена. Итог {Outcome}, тип чата {ChatType}, длительность {DurationSeconds} с, размер {FileSizeBytes} байт, " +
            "время обработки {ElapsedMilliseconds} мс, тип ошибки {ErrorType}, код {ErrorCode}.",
            mediaType, reply.Outcome, message.Chat.Type, duration, fileSize, elapsedMilliseconds, reply.Error?.GetType().Name, errorCode);

        if (!reply.IsLimit || message.Chat.Type == ChatType.Private || await quota.TryNotifyChatAsync(message.Chat.Id, cancellationToken))
        {
            await replies.SendAsync(message, reply.Text, cancellationToken);
        }
    }

    private async Task<VoiceReply> PrepareReplyAsync(string fileId, int duration, long? fileSize, bool isVideoNote,
        VoiceQuotaSubject subject, Func<Stream, Stream, CancellationToken, Task>? extractAudio, CancellationToken cancellationToken)
    {
        var maxDownloadBytes = isVideoNote ? VoiceLimits.TelegramMaxFileBytes : limits.MaxVoiceBytes;
        if (fileSize > maxDownloadBytes)
        {
            return FileTooLargeReply(maxDownloadBytes, isVideoNote);
        }

        if (duration < 0 || duration > limits.MaxVoiceSeconds)
        {
            return new($"Куолас {limits.MaxVoiceSeconds} сөкүүндэттэн уһун буолуо суохтаах.", "DurationLimit", IsLimit: true);
        }

        var seconds = Math.Max(1, duration);
        var decision = await quota.TryStartAsync(subject, seconds, cancellationToken);
        if (decision != VoiceQuotaDecision.Allowed)
        {
            return QuotaReply(decision);
        }

        var failureOutcome = "DownloadFailed";
        using var download = new VoiceDownloadStream(maxDownloadBytes);
        using var extractedAudio = extractAudio is null ? null : new VoiceDownloadStream(limits.MaxVoiceBytes);
        try
        {
            var file = await bot.GetFile(fileId, cancellationToken);
            if (file.FileSize > maxDownloadBytes)
            {
                return FileTooLargeReply(maxDownloadBytes, isVideoNote);
            }

            await bot.DownloadFile(file, download, cancellationToken);
            if (extractAudio is not null && extractedAudio is not null)
            {
                failureOutcome = "AudioExtractionFailed";
                download.Position = 0;
                await extractAudio(download, extractedAudio, cancellationToken);
            }

            decision = await quota.TryChargeAsync(subject, seconds, cancellationToken);
            if (decision != VoiceQuotaDecision.Allowed)
            {
                return QuotaReply(decision);
            }

            failureOutcome = "RecognitionFailed";
            var transcript = await transcribeVoice.ExecuteAsync((extractedAudio ?? download).ToArray(), duration, cancellationToken);
            return transcript is null
                ? new("Этиллибит тыллары араарар сатаммата.", "NoSpeech")
                : new(transcript, "Recognized");
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsRecognitionError(error))
        {
            if (download.LimitExceeded)
            {
                return FileTooLargeReply(maxDownloadBytes, isVideoNote);
            }

            return extractedAudio?.LimitExceeded == true
                ? FileTooLargeReply(limits.MaxVoiceBytes, isVideoNote: false)
                : new("Куолаһы тиэкискэ көһөрөр сатаммата. Иккистээн ыытан көрүҥ.", failureOutcome, error);
        }
    }

    private static VoiceReply FileTooLargeReply(int maxFileBytes, bool isVideoNote)
    {
        var maxBytes = maxFileBytes.ToString("N0", CultureInfo.GetCultureInfo("ru-RU"));
        var media = isVideoNote ? "Видео" : "Куолас";
        return new($"{media} {maxBytes} баайттан улахан буолуо суохтаах.", "FileTooLarge", IsLimit: true);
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
