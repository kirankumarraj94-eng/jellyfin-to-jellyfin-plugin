using System.Text.Json;

namespace JellyfinToJellyfin.Services.Playback;

/// <summary>
/// Reads and writes remote item identity sidecar files.
/// </summary>
public sealed class RemoteItemMappingStore
{
    private const int MaxMappingSize = 16 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string GetMappingPath(string strmPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(strmPath);

        if (!string.Equals(
            Path.GetExtension(strmPath),
            ".strm",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "A STRM file path is required.",
                nameof(strmPath));
        }

        return strmPath + ".j2j.json";
    }

    public async Task WriteAsync(
        string strmPath,
        RemoteItemMapping mapping,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        if (!mapping.IsValid())
        {
            throw new ArgumentException(
                "Invalid remote item mapping.",
                nameof(mapping));
        }

        var mappingPath = GetMappingPath(strmPath);

        var temporaryPath = mappingPath
            + "."
            + Guid.NewGuid().ToString("N")
            + ".tmp";

        try
        {
            var json = JsonSerializer.Serialize(
                mapping,
                JsonOptions);

            await File.WriteAllTextAsync(
                temporaryPath,
                json,
                cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            File.Move(
                temporaryPath,
                mappingPath,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<RemoteItemMapping?> ReadAsync(
        string strmPath,
        CancellationToken cancellationToken = default)
    {
        var mappingPath = GetMappingPath(strmPath);

        try
        {
            await using var stream = new FileStream(
                mappingPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete,
                4096,
                FileOptions.Asynchronous);

            if (stream.Length == 0
                || stream.Length > MaxMappingSize)
            {
                return null;
            }

            var buffer = new byte[MaxMappingSize + 1];
            var total = 0;

            while (total < buffer.Length)
            {
                var count = await stream.ReadAsync(
                    buffer.AsMemory(total),
                    cancellationToken).ConfigureAwait(false);

                if (count == 0)
                {
                    break;
                }

                total += count;
            }

            if (total == 0 || total > MaxMappingSize)
            {
                return null;
            }

            var mapping =
                JsonSerializer.Deserialize<RemoteItemMapping>(
                    buffer.AsSpan(0, total),
                    JsonOptions);

            return mapping?.IsValid() == true
                ? mapping
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
