using System.Net.Sockets;
using System.Text;
using System.Buffers.Binary;

namespace backend.Services;

public sealed class AttachmentScanner(IConfiguration configuration)
{
    public async Task<bool?> IsCleanAsync(byte[] bytes, CancellationToken ct)
    {
        var host = configuration["Attachments:ClamAvHost"];
        if (string.IsNullOrWhiteSpace(host)) return null;
        var port = int.TryParse(configuration["Attachments:ClamAvPort"], out var configured) ? configured : 3310;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var scanToken = timeout.Token;
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, scanToken);
            await using var stream = client.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes("zINSTREAM\0"), scanToken);
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            await stream.WriteAsync(length, scanToken);
            await stream.WriteAsync(bytes, scanToken);
            await stream.WriteAsync(new byte[4], scanToken);
            var answer = new byte[512];
            var count = await stream.ReadAsync(answer, scanToken);
            var result = Encoding.UTF8.GetString(answer, 0, count);
            if (result.Contains(" FOUND", StringComparison.Ordinal)) return false;
            return result.Contains(" OK", StringComparison.Ordinal) ? true : null;
        }
        catch (Exception error) when (error is IOException or SocketException or TimeoutException or OperationCanceledException) { return null; }
    }

    public static string? Mime(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) return "image/jpeg";
        if (bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a })) return "image/png";
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        if (bytes.AsSpan().StartsWith("%PDF-"u8) &&
            !Encoding.Latin1.GetString(bytes).Contains("/Encrypt", StringComparison.Ordinal)) return "application/pdf";
        return null;
    }
}
