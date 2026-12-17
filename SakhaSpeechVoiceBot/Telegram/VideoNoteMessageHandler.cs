using SakhaSpeechVoiceBot.Infrastructure;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class VideoNoteMessageHandler(TelegramMediaTranscriber transcriber) : IChatMessageHandler
{
    public bool Handles(Message message) =>
        message.VideoNote is not null && message.Chat.Type is ChatType.Private or ChatType.Group or ChatType.Supergroup;

    public Task HandleAsync(Message message, CancellationToken cancellationToken) =>
        message.VideoNote is { FileId: not null } videoNote
            ? transcriber.TranscribeAsync(message, MessageType.VideoNote, videoNote.FileId, videoNote.Duration, videoNote.FileSize,
                cancellationToken, VideoAudioExtractor.ExtractAsync)
            : Task.CompletedTask;
}
