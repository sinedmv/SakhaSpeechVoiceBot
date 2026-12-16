using Telegram.Bot.Types;

namespace SakhaSpeechVoiceBot.Telegram;

internal interface IChatMessageHandler
{
    bool Handles(Message message);
    Task HandleAsync(Message message, CancellationToken cancellationToken);
}
