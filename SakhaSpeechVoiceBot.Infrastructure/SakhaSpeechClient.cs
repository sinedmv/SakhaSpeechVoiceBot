using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SakhaSpeechVoiceBot.Application;

namespace SakhaSpeechVoiceBot.Infrastructure;

public sealed class SakhaSpeechClient(HttpClient http, string apiKey) : ISpeechRecognizer
{
    private const int SynchronousMaxSeconds = 60;
    private const int SynchronousMaxBytes = 1_000_000;
    private readonly AuthenticationHeaderValue authorization = new("Api-Key", apiKey);

    public Task<string> RecognizeAsync(byte[] audio, int durationSeconds, CancellationToken cancellationToken)
    {
        return durationSeconds <= SynchronousMaxSeconds && audio.Length <= SynchronousMaxBytes &&
            audio.AsSpan().StartsWith("OggS"u8)
            ? RecognizeShortAsync(audio, cancellationToken)
            : RecognizeFileAsync(audio, cancellationToken);
    }

    private async Task<string> RecognizeShortAsync(byte[] audio, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "speech/v1/stt:recognize?format=oggopus&lang=sah-RU");
        request.Content = new ByteArrayContent(audio);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("audio/ogg");

        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ShortRecognition>(cancellationToken);
        return result?.Result ?? throw new InvalidDataException("Sakha Speech не вернул поле result.");
    }

    private async Task<string> RecognizeFileAsync(byte[] audio, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var recognitionToken = timeout.Token;

        var operation = await StartOperationAsync(audio, recognitionToken);
        if (string.IsNullOrWhiteSpace(operation.Id))
        {
            throw new InvalidDataException("Sakha Speech не вернул идентификатор операции.");
        }

        var operationId = Uri.EscapeDataString(operation.Id);
        await WaitForCompletionAsync(operation, operationId, recognitionToken);

        using var request = CreateRequest(HttpMethod.Get, $"stt/v3/getRecognition?operationId={operationId}");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, recognitionToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(recognitionToken);
        return await RecognitionStreamReader.ReadAsync(stream, recognitionToken);
    }

    private async Task<Operation> StartOperationAsync(byte[] audio, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "stt/v3/recognizeFileAsync");
        request.Content = JsonContent.Create(new { content = audio });
        return await ReadOperationAsync(request, cancellationToken);
    }

    private async Task WaitForCompletionAsync(Operation operation, string operationId, CancellationToken cancellationToken)
    {
        while (!operation.Done && operation.Error is null)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            using var status = CreateRequest(HttpMethod.Get, $"operations/{operationId}");
            operation = await ReadOperationAsync(status, cancellationToken);
        }

        if (operation.Error is not null)
        {
            throw new InvalidDataException("Sakha Speech завершил операцию с ошибкой.");
        }
    }

    private async Task<Operation> ReadOperationAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Operation>(cancellationToken)
            ?? throw new InvalidDataException("Sakha Speech вернул пустой ответ операции.");
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path) => new(method, path)
    {
        Headers = { Authorization = authorization }
    };

    private sealed record ShortRecognition(string? Result);
    private sealed record Operation(string? Id, bool Done, JsonElement? Error);
}
