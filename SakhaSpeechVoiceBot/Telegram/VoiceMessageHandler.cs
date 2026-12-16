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

        if (voice.FileSize > MaxFileBytes)
        {
            await replies.SendAsync(message, "Telegram позволяет боту скачать голосовое сообщение размером до 20 МБ.", cancellationToken);
            return;
        }

        string? transcript;
        try
        {
            var file = await bot.GetFile(voice.FileId, cancellationToken);
            using var audio = new MemoryStream();
            await bot.DownloadFile(file, audio, cancellationToken);
            transcript = await transcribeVoice.ExecuteAsync(audio.ToArray(), voice.Duration, cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsRecognitionError(error))
        {
            logger.LogWarning("Ошибка расшифровки. Тип {ErrorType}, код {ErrorCode}.", error.GetType().Name,
                (int?)(error as HttpRequestException)?.StatusCode ?? (error as ApiRequestException)?.ErrorCode);
            await replies.SendAsync(message, "Не удалось расшифровать голосовое сообщение. Попробуйте отправить его ещё раз.", cancellationToken);
            return;
        }

        await replies.SendAsync(message, transcript ?? "В голосовом сообщении не удалось распознать речь.", cancellationToken);
    }

    private static bool IsRecognitionError(Exception error) =>
        error is RequestException or HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException;
}
