using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class TelegramUpdateWorker(
    ITelegramBotClient bot,
    IEnumerable<IChatMessageHandler> handlers,
    ILogger<TelegramUpdateWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await PollAsync(stoppingToken);
        }
        catch (Exception error) when (stoppingToken.IsCancellationRequested &&
            error is OperationCanceledException or RequestException { InnerException: OperationCanceledException })
        {
            // Telegram.Bot can wrap cancellation while reading a response.
        }
    }

    private async Task PollAsync(CancellationToken stoppingToken)
    {
        var offset = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            Update[] updates;
            try
            {
                updates = await bot.GetUpdates(offset: offset, timeout: 30,
                    allowedUpdates: [UpdateType.Message], cancellationToken: stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested && IsServiceError(error))
            {
                var apiError = error as ApiRequestException;
                logger.LogWarning("Ошибка опроса Telegram. Тип {ErrorType}, код {ErrorCode}.",
                    error.GetType().Name, apiError?.ErrorCode);
                var delaySeconds = Math.Max(2, apiError?.Parameters?.RetryAfter ?? 0);
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);
                continue;
            }

            foreach (var update in updates)
            {
                try
                {
                    if (update.Message is { } message)
                    {
                        var handler = handlers.FirstOrDefault(handler => handler.Handles(message.Chat.Type));
                        if (handler is not null)
                        {
                            await handler.HandleAsync(message, stoppingToken);
                        }
                    }
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested && IsServiceError(error))
                {
                    logger.LogWarning("Не удалось обработать обновление {UpdateId}. Тип {ErrorType}, код {ErrorCode}.",
                        update.Id, error.GetType().Name, (error as ApiRequestException)?.ErrorCode);
                }

                offset = update.Id + 1;
            }
        }
    }

    private static bool IsServiceError(Exception error) =>
        error is RequestException or HttpRequestException or IOException or JsonException or OperationCanceledException;
}
