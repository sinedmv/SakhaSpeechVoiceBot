using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal interface IChatMessageHandler
{
    bool Handles(ChatType chatType);
    Task HandleAsync(Message message, CancellationToken cancellationToken);
}
