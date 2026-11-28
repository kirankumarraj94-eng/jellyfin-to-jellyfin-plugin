using JellyfinToJellyfin.Configuration;

namespace JellyfinToJellyfin.Services.Playback;

/// <summary>
/// Resolves mirrored STRM files to configured remote media sources.
/// Does not initiate playback or remote network requests.
/// </summary>
public sealed class RemoteItemResolver
{
    private readonly RemoteItemMappingStore _mappingStore;

    public RemoteItemResolver(
        RemoteItemMappingStore mappingStore)
    {
        _mappingStore = mappingStore;
    }

    public async Task<RemoteItemResolution> ResolveAsync(
        string? itemPath,
        PluginConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(itemPath)
            || !Path.IsPathFullyQualified(itemPath)
            || !string.Equals(
                Path.GetExtension(itemPath),
                ".strm",
                StringComparison.OrdinalIgnoreCase))
        {
            return RemoteItemResolution.NotManaged();
        }

        try
        {
            var fullPath = Path.GetFullPath(itemPath);

            var candidates = new List<(
                SourceInstance Instance,
                LibraryMapping Library,
                string Directory)>();

            foreach (var instance in configuration.Instances)
            {
                foreach (var library in instance.Libraries)
                {
                    var directory = GetLibraryDirectory(
                        configuration,
                        instance,
                        library);

                    if (IsWithinDirectory(fullPath, directory))
                    {
                        candidates.Add(
                            (instance, library, directory));
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return RemoteItemResolution.NotManaged();
            }

            if (candidates.Count != 1)
            {
                return RemoteItemResolution.Rejected(
                    "Ambiguous remote library directory.");
            }

            var candidate = candidates[0];

            if (!candidate.Instance.Enabled)
            {
                return RemoteItemResolution.Rejected(
                    "Remote instance is disabled.");
            }

            if (!candidate.Library.Enabled)
            {
                return RemoteItemResolution.Rejected(
                    "Remote library is disabled.");
            }

            var mappingPath =
                RemoteItemMappingStore.GetMappingPath(fullPath);

            if (ContainsSymbolicLink(fullPath)
                || ContainsSymbolicLink(mappingPath))
            {
                return RemoteItemResolution.Rejected(
                    "Symbolic links are not permitted.");
            }

            if (!File.Exists(fullPath))
            {
                return RemoteItemResolution.Rejected(
                    "Managed STRM file is missing.");
            }

            var mapping = await _mappingStore
                .ReadAsync(fullPath, cancellationToken)
                .ConfigureAwait(false);

            if (mapping is null)
            {
                return RemoteItemResolution.Rejected(
                    "Remote item mapping is missing or invalid.");
            }

            if (!string.Equals(
                mapping.InstanceId,
                candidate.Instance.Id,
                StringComparison.OrdinalIgnoreCase))
            {
                return RemoteItemResolution.Rejected(
                    "Remote instance identifier mismatch.");
            }

            if (!Guid.TryParse(
                    mapping.RemoteLibraryId,
                    out var mappedLibraryId)
                || !Guid.TryParse(
                    candidate.Library.RemoteLibraryId,
                    out var configuredLibraryId)
                || mappedLibraryId != configuredLibraryId)
            {
                return RemoteItemResolution.Rejected(
                    "Remote library identifier mismatch.");
            }

            var instanceCount = configuration.Instances.Count(
                instance => string.Equals(
                    instance.Id,
                    mapping.InstanceId,
                    StringComparison.OrdinalIgnoreCase));

            if (instanceCount != 1)
            {
                return RemoteItemResolution.Rejected(
                    "Duplicate remote instance identifier.");
            }

            return RemoteItemResolution.Resolved(
                mapping,
                candidate.Instance,
                candidate.Library);
        }
        catch (IOException)
        {
            return RemoteItemResolution.Rejected(
                "Remote mapping filesystem error.");
        }
        catch (UnauthorizedAccessException)
        {
            return RemoteItemResolution.Rejected(
                "Remote mapping access denied.");
        }
        catch (ArgumentException)
        {
            return RemoteItemResolution.Rejected(
                "Invalid remote library path.");
        }
    }

    internal static bool IsAdaptiveMirror(string? itemPath, PluginConfiguration configuration, bool includeProtectedDirect = false)
    {
        if (string.IsNullOrEmpty(itemPath)
            || !Path.IsPathFullyQualified(itemPath)
            || !string.Equals(Path.GetExtension(itemPath), ".strm", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fullPath = Path.GetFullPath(itemPath);
        return configuration.Instances.Any(instance => (instance.PlaybackMode == "RemoteAdaptive"
                || (includeProtectedDirect && instance.PlaybackMode == "Direct" && instance.ProtectDirectBandwidth))
            && instance.Libraries.Any(library => IsWithinDirectory(
                fullPath, GetLibraryDirectory(configuration, instance, library))));
    }

    private static string GetLibraryDirectory(
        PluginConfiguration configuration,
        SourceInstance instance,
        LibraryMapping library)
    {
        var root = !string.IsNullOrWhiteSpace(instance.BasePath)
            ? instance.BasePath!
            : Path.Combine(
                configuration.DefaultBasePath,
                "JellyfinToJellyfin",
                instance.Id);

        var folder = !string.IsNullOrWhiteSpace(library.FolderName)
            ? library.FolderName
            : (!string.IsNullOrWhiteSpace(library.RemoteLibraryName)
                ? library.RemoteLibraryName
                : "Library");

        return Path.GetFullPath(
            Path.Combine(
                root,
                PathSanitizer.Sanitize(folder, "Library")));
    }

    private static bool IsWithinDirectory(
        string path,
        string directory)
    {
        var relative = Path.GetRelativePath(directory, path);

        return relative != "."
            && relative != ".."
            && !Path.IsPathRooted(relative)
            && !relative.StartsWith(
                ".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal)
            && !relative.StartsWith(
                ".." + Path.AltDirectorySeparatorChar,
                StringComparison.Ordinal);
    }

    internal static bool ContainsSymbolicLink(string path)
    {
        var current = Path.GetFullPath(path);

        while (!string.IsNullOrEmpty(current))
        {
            FileSystemInfo entry = Directory.Exists(current)
                ? new DirectoryInfo(current)
                : new FileInfo(current);

            if (entry.LinkTarget is not null)
            {
                return true;
            }

            if (entry.Exists
                && (entry.Attributes & FileAttributes.ReparsePoint)
                    != 0)
            {
                return true;
            }

            var parent = Path.GetDirectoryName(current);

            if (string.IsNullOrEmpty(parent)
                || parent == current)
            {
                break;
            }

            current = parent;
        }

        return false;
    }
}
