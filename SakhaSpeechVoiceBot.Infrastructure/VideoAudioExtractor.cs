using System.ComponentModel;
using System.Diagnostics;

namespace SakhaSpeechVoiceBot.Infrastructure;

public static class VideoAudioExtractor
{
    public static async Task ExtractAsync(Stream video, Stream audio, CancellationToken cancellationToken)
    {
        // MP4 metadata can follow the media data, so FFmpeg needs seekable input.
        var videoPath = Path.GetTempFileName();
        try
        {
            await using (var file = File.OpenWrite(videoPath))
            {
                await video.CopyToAsync(file, cancellationToken);
            }

            var startInfo = new ProcessStartInfo("ffmpeg")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            string[] arguments =
            [
                "-nostdin", "-loglevel", "error", "-xerror",
                "-protocol_whitelist", "file", "-f", "mov", "-i", videoPath,
                "-map", "0:a:0", "-map_metadata", "-1", "-map_chapters", "-1",
                "-c:a", "libopus", "-ac", "1", "-b:a", "48k", "-vbr", "off", "-f", "ogg", "pipe:1"
            ];
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var process = StartFfmpeg(startInfo);
            var drainErrors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try
            {
                await process.StandardOutput.BaseStream.CopyToAsync(audio, timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode != 0 || audio.Length == 0)
                {
                    throw new InvalidDataException("FFmpeg не смог извлечь звуковую дорожку.");
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    await process.WaitForExitAsync();
                }

                await drainErrors;
            }
        }
        finally
        {
            File.Delete(videoPath);
        }
    }

    private static Process StartFfmpeg(ProcessStartInfo startInfo)
    {
        try
        {
            return Process.Start(startInfo) ?? throw new IOException("Не удалось запустить FFmpeg.");
        }
        catch (Win32Exception error)
        {
            throw new IOException("Не удалось запустить FFmpeg.", error);
        }
    }
}
