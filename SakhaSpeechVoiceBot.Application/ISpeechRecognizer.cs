namespace SakhaSpeechVoiceBot.Application;

public interface ISpeechRecognizer
{
    Task<string> RecognizeAsync(byte[] audio, int durationSeconds, CancellationToken cancellationToken);
}
