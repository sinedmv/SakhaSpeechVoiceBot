using System.Diagnostics;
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
    ILogger<VoiceMessageHandler> logger) : IChatMessageHandler
{
    private const int MaxFileBytes = 20 * 1024 * 1024;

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

        var (text, outcome, error) = await PrepareReplyAsync(voice, cancellationToken);
        var elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        var errorCode = (int?)(error as HttpRequestException)?.StatusCode ?? (error as ApiRequestException)?.ErrorCode;
        logger.Log(error is null ? LogLevel.Information : LogLevel.Warning,
            "Обработка голосового завершена. Итог {Outcome}, тип чата {ChatType}, длительность {AudioDurationSeconds} с, размер {AudioSizeBytes} байт, " +
            "время обработки {ElapsedMilliseconds} мс, тип ошибки {ErrorType}, код {ErrorCode}.",
            outcome, message.Chat.Type, voice.Duration, voice.FileSize, elapsedMilliseconds, error?.GetType().Name, errorCode);

        await replies.SendAsync(message, text, cancellationToken);
    }

    private async Task<(string Text, string Outcome, Exception? Error)> PrepareReplyAsync(Voice voice, CancellationToken cancellationToken)
    {
        if (voice.FileSize > MaxFileBytes)
        {
            return ("Бот 20 МБ-тан улахан файлы хачайдаан ылан кыайбат.", "FileTooLarge", null);
        }

        var failureOutcome = "DownloadFailed";
        try
        {
            var file = await bot.GetFile(voice.FileId, cancellationToken);
            using var audio = new MemoryStream();
            await bot.DownloadFile(file, audio, cancellationToken);

            failureOutcome = "RecognitionFailed";
            var transcript = await transcribeVoice.ExecuteAsync(audio.ToArray(), voice.Duration, cancellationToken);
            return transcript is null
                ? ("Этиллибит тыллары араарар сатаммата.", "NoSpeech", null)
                : (transcript, "Recognized", null);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsRecognitionError(error))
        {
            return ("Куолаһы тиэкискэ көһөрөр сатаммата. Иккистээн ыытан көрүҥ.", failureOutcome, error);
        }
    }

    private static bool IsRecognitionError(Exception error) =>
        error is RequestException or HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException;
}
