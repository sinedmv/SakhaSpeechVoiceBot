using DotNetEnv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SakhaSpeechVoiceBot;
using SakhaSpeechVoiceBot.Application;
using SakhaSpeechVoiceBot.Infrastructure;
using SakhaSpeechVoiceBot.Telegram;
using Telegram.Bot;

var envPath = Path.GetFullPath(".env");
if (!File.Exists(envPath))
{
    envPath = Path.Combine(AppContext.BaseDirectory, ".env");
}

Env.NoClobber().TraversePath().Load(envPath);

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddOptions<BotOptions>()
    .BindConfiguration("Bot")
    .Validate(options => !string.IsNullOrWhiteSpace(options.TelegramToken), "Укажите Bot__TelegramToken в .env.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.SpeechApiKey), "Укажите Bot__SpeechApiKey в .env.")
    .ValidateOnStart();
builder.Services.AddOptions<VoiceLimits>()
    .BindConfiguration("VoiceLimits")
    .Validate(limits => limits.MaxVoiceSeconds > 0 && limits.MaxVoiceBytes is > 0 and <= VoiceLimits.TelegramMaxFileBytes &&
        limits.MaxRequestsPerMinute > 0 && limits.UserDailySeconds > 0 && limits.GlobalDailySeconds > 0,
        "Задайте положительные значения VoiceLimits. MaxVoiceBytes не должен превышать 20 МБ.")
    .ValidateOnStart();
builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<VoiceLimits>>().Value);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IVoiceQuotaStore, InMemoryVoiceQuotaStore>();

builder.Services.AddSingleton<ITelegramBotClient>(services =>
    new TelegramBotClient(services.GetRequiredService<IOptions<BotOptions>>().Value.TelegramToken));
builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri("https://speech.ctai.dev/") });
builder.Services.AddSingleton<ISpeechRecognizer>(services => new SakhaSpeechClient(
    services.GetRequiredService<HttpClient>(),
    services.GetRequiredService<IOptions<BotOptions>>().Value.SpeechApiKey));
builder.Services.AddSingleton<TranscribeVoice>();

builder.Services.AddSingleton<TelegramReplySender>();
builder.Services.AddSingleton<TelegramMediaTranscriber>();
builder.Services.AddSingleton<IChatMessageHandler, VoiceMessageHandler>();
builder.Services.AddSingleton<IChatMessageHandler, VideoNoteMessageHandler>();
builder.Services.AddSingleton<IChatMessageHandler, PrivateTextMessageHandler>();
builder.Services.AddHostedService<TelegramUpdateWorker>();

using var host = builder.Build();
await host.RunAsync();
