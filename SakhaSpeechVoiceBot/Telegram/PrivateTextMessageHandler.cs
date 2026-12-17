using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class PrivateTextMessageHandler(TelegramReplySender replies) : IChatMessageHandler
{
    private const string MediaPrompt =
        "Дорообо! Сахалыы саҥаран куолас эбэтэр видео-кружок ыытыҥ — тиэкискэ көһөрүөм.";

    public bool Handles(Message message) =>
        message is { Chat.Type: ChatType.Private, Text: not null, Voice: null };

    public Task HandleAsync(Message message, CancellationToken cancellationToken) =>
        replies.SendAsync(message, MediaPrompt, cancellationToken);
}
