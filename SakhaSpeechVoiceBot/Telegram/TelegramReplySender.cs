using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class TelegramReplySender(ITelegramBotClient bot)
{
    private const int MaxMessageLength = 4096;
    private const int GeneralTopicId = 1;

    public async Task SendAsync(Message message, string text, CancellationToken cancellationToken)
    {
        var threadId = message.MessageThreadId;
        if (message.Chat.Type == ChatType.Supergroup &&
            (message.IsTopicMessage != true || threadId == GeneralTopicId))
        {
            threadId = null;
        }

        for (var start = 0; start < text.Length;)
        {
            var length = Math.Min(MaxMessageLength, text.Length - start);
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
            {
                length--;
            }

            await bot.SendMessage(message.Chat.Id, text.Substring(start, length), messageThreadId: threadId,
                replyParameters: new ReplyParameters { MessageId = message.Id, AllowSendingWithoutReply = true },
                linkPreviewOptions: new LinkPreviewOptions { IsDisabled = true }, cancellationToken: cancellationToken);
            start += length;
        }
    }
}
