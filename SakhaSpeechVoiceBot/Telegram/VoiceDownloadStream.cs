namespace SakhaSpeechVoiceBot.Telegram;

internal sealed class VoiceDownloadStream(int maxBytes) : MemoryStream
{
    public bool LimitExceeded { get; private set; }

    public override void Write(byte[] buffer, int offset, int count)
    {
        CheckSize(count);
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        CheckSize(buffer.Length);
        base.Write(buffer);
    }

    public override void WriteByte(byte value)
    {
        CheckSize(1);
        base.WriteByte(value);
    }

    private void CheckSize(int count)
    {
        if (count > maxBytes - Position)
        {
            LimitExceeded = true;
            throw new IOException("Голосовое превышает допустимый размер.");
        }
    }
}
