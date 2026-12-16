using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class PrivateTextMessageHandler(TelegramReplySender replies) : IChatMessageHandler
{
    private const string VoiceOnlyReply =
        "Дорообо! Мин куолаһынан ыытыллыбыт сообщениялары эрэ ылабын. Сахалыы саҥаран ыытыҥ — тиэкискэ көһөрөүм.";

    public bool Handles(Message message) =>
        message is { Chat.Type: ChatType.Private, Text: not null, Voice: null };

    public Task HandleAsync(Message message, CancellationToken cancellationToken) =>
        replies.SendAsync(message, VoiceOnlyReply, cancellationToken);
}
