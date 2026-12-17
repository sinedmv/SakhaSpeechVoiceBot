using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class VoiceMessageHandler(TelegramMediaTranscriber transcriber) : IChatMessageHandler
{
    public bool Handles(Message message) =>
        message.Voice is not null && message.Chat.Type is ChatType.Private or ChatType.Group or ChatType.Supergroup;

    public Task HandleAsync(Message message, CancellationToken cancellationToken) =>
        message.Voice is { FileId: not null } voice
            ? transcriber.TranscribeAsync(message, MessageType.Voice, voice.FileId, voice.Duration, voice.FileSize, cancellationToken)
            : Task.CompletedTask;
}
