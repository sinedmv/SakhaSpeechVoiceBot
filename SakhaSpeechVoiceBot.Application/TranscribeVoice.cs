namespace SakhaSpeechVoiceBot.Application;

public sealed class TranscribeVoice(ISpeechRecognizer recognizer)
{
    public async Task<string?> ExecuteAsync(byte[] audio, int durationSeconds, CancellationToken cancellationToken)
    {
        var transcript = await recognizer.RecognizeAsync(audio, durationSeconds, cancellationToken);
        return string.IsNullOrWhiteSpace(transcript) ? null : transcript.Trim();
    }
}
