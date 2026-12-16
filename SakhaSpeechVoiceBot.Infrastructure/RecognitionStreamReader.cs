using System.Text.Json;

namespace SakhaSpeechVoiceBot.Infrastructure;

internal static class RecognitionStreamReader
{
    public static async Task<string> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var segments = new SortedDictionary<long, string>();
        long nextIndex = 0;
        await foreach (var item in JsonSerializer.DeserializeAsyncEnumerable<RecognitionEvent>(
            stream, topLevelValues: true, options: JsonSerializerOptions.Web, cancellationToken: cancellationToken))
        {
            var recognition = item?.Result ?? item;
            if (item?.Error is not null || recognition?.Error is not null)
            {
                throw new InvalidDataException("Ошибка в потоке результатов Sakha Speech.");
            }

            if (recognition?.Final?.Text is { Length: > 0 } text)
            {
                var index = recognition.AudioCursors?.FinalIndex ?? nextIndex;
                segments[index] = text;
                nextIndex = Math.Max(nextIndex, index + 1);
            }

            var refinement = recognition?.FinalRefinement;
            if (refinement?.FinalIndex is long refinedIndex && refinement.NormalizedText?.Text is { Length: > 0 } refinedText)
            {
                segments[refinedIndex] = refinedText;
            }
        }

        return string.Join(' ', segments.Values);
    }

    private sealed record RecognitionEvent(
        RecognitionEvent? Result, AlternativeUpdate? Final, AudioCursors? AudioCursors,
        Refinement? FinalRefinement, JsonElement? Error);

    private sealed record AudioCursors(long? FinalIndex);
    private sealed record Refinement(long? FinalIndex, AlternativeUpdate? NormalizedText);

    private sealed record AlternativeUpdate(Alternative[]? Alternatives)
    {
        public string? Text => Alternatives?.FirstOrDefault()?.Text?.Trim();
    }

    private sealed record Alternative(string? Text);
}
