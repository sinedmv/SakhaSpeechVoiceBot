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

    public bool Handles(ChatType chatType) => chatType is ChatType.Private or ChatType.Group or ChatType.Supergroup;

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
            return ("Telegram позволяет боту скачать голосовое сообщение размером до 20 МБ.", "FileTooLarge", null);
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
                ? ("В голосовом сообщении не удалось распознать речь.", "NoSpeech", null)
                : (transcript, "Recognized", null);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsRecognitionError(error))
        {
            return ("Не удалось расшифровать голосовое сообщение. Попробуйте отправить его ещё раз.", failureOutcome, error);
        }
    }

    private static bool IsRecognitionError(Exception error) =>
        error is RequestException or HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException;
}
