using JellyfinToJellyfin.Services;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace JellyfinToJellyfin.Tests;

public sealed class MirrorGeneratorTests : IDisposable
{
    private readonly string _root;
    private readonly RemoteJellyfinClient _client;

    public MirrorGeneratorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "j2j-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        // No network access happens while images are disabled, so an unroutable host is fine here.
        _client = new RemoteJellyfinClient("http://remote.invalid:8096", "test-user", "test-password");
    }

    public void Dispose()
    {
        _client.Dispose();
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp folder cleanup is best effort.
        }
    }

    [Fact]
    public async Task Movie_WritesStrmAndNfoInYearFolder()
    {
        var movie = new RemoteItem
        {
            Id = "movie1",
            Name = "Blade Runner 2049",
            Type = "Movie",
            ProductionYear = 2017,
            Overview = "A young blade runner unearths a long-buried secret.",
            PremiereDate = "2017-10-06T00:00:00.0000000Z",
            RunTimeTicks = 164L * 600000000
        };

        var generator = await Mirror(movie);

        var movieDir = Path.Combine(_root, "Blade Runner 2049 (2017)");
        Assert.True(Directory.Exists(movieDir));
        Assert.Equal(
            "http://local:8096/JellyfinToJellyfin/stream/inst1/movie1?k=video",
            await File.ReadAllTextAsync(Path.Combine(movieDir, "Blade Runner 2049 (2017).strm")));
        Assert.True(File.Exists(Path.Combine(movieDir, "Blade Runner 2049 (2017).nfo")));
        Assert.Equal(1, generator.StrmWritten);
        Assert.Equal(1, generator.NfoWritten);
        Assert.Empty(generator.Warnings);
    }

    [Fact]
    public async Task Series_WritesShowSeasonAndEpisodeLayout()
    {
        var series = new RemoteItem { Id = "series1", Name = "Stranger Things", Type = "Series", ProductionYear = 2016 };
        var season = new RemoteItem { Id = "season1", ParentId = "series1", Name = "Season 1", Type = "Season", IndexNumber = 1 };
        var episode = new RemoteItem
        {
            Id = "episode1",
            ParentId = "season1",
            Name = "Chapter One",
            Type = "Episode",
            SeriesName = "Stranger Things",
            ParentIndexNumber = 1,
            IndexNumber = 1
        };

        var generator = await Mirror(series, season, episode);

        var seriesDir = Path.Combine(_root, "Stranger Things (2016)");
        var seasonDir = Path.Combine(seriesDir, "Season 01");
        Assert.True(File.Exists(Path.Combine(seriesDir, "tvshow.nfo")));
        Assert.True(File.Exists(Path.Combine(seasonDir, "season.nfo")));
        Assert.True(File.Exists(Path.Combine(seasonDir, "Stranger Things S01E01 - Chapter One.strm")));
        Assert.Equal(1, generator.StrmWritten);
        Assert.Equal(3, generator.NfoWritten);
    }

    [Fact]
    public async Task Music_WritesArtistAlbumYearAndTrackNumbering()
    {
        var artist = new RemoteItem { Id = "artist1", Name = "ABBA", Type = "MusicArtist" };
        var album = new RemoteItem
        {
            Id = "album1",
            ParentId = "artist1",
            Name = "ABBA",
            Type = "MusicAlbum",
            ProductionYear = 1975,
            AlbumArtists = new[] { new RemoteItem.NameIdPair { Id = "artist1", Name = "ABBA" } }
        };
        var track = new RemoteItem
        {
            Id = "track1",
            ParentId = "album1",
            Name = "Mamma Mia",
            Type = "Audio",
            IndexNumber = 1,
            AlbumArtists = new[] { new RemoteItem.NameIdPair { Id = "artist1", Name = "ABBA" } }
        };

        var generator = await Mirror(artist, album, track);

        var albumDir = Path.Combine(_root, "ABBA", "ABBA (1975)");
        Assert.True(Directory.Exists(albumDir));
        var albumNfo = await File.ReadAllTextAsync(Path.Combine(albumDir, "album.nfo"));
        Assert.Contains("<artist>ABBA</artist>", albumNfo, StringComparison.Ordinal);
        Assert.Equal(
            "http://local:8096/JellyfinToJellyfin/stream/inst1/track1?k=audio",
            await File.ReadAllTextAsync(Path.Combine(albumDir, "01 - Mamma Mia.strm")));
        Assert.Equal(1, generator.StrmWritten);
        Assert.Equal(1, generator.NfoWritten);
    }

    [Fact]
    public async Task DuplicateFolderNames_GetIdSuffixInsteadOfBeingOverwritten()
    {
        var first = new RemoteItem { Id = "aaaaaaaa1111", Name = "Documental", Type = "Movie", ProductionYear = 2019 };
        var second = new RemoteItem { Id = "bbbbbbbb2222", Name = "Documental", Type = "Movie", ProductionYear = 2019 };

        var generator = await Mirror(first, second);

        Assert.True(Directory.Exists(Path.Combine(_root, "Documental (2019)")));
        Assert.True(Directory.Exists(Path.Combine(_root, "Documental (2019) [bbbbbbbb]")));
        Assert.Equal(2, generator.StrmWritten);
        Assert.Equal(2, generator.NfoWritten);
        Assert.Equal(0, generator.DuplicatesSkipped);
        Assert.Contains(generator.Warnings, w => w.Contains("Duplicate folder name 'Documental (2019)'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DuplicateFiles_KeepTheFirstItemAndAreCounted()
    {
        var artist = new RemoteItem { Id = "artist1", Name = "ABBA", Type = "MusicArtist" };
        var album = new RemoteItem { Id = "album1", ParentId = "artist1", Name = "ABBA", Type = "MusicAlbum", ProductionYear = 1975 };
        var first = new RemoteItem { Id = "track1", ParentId = "album1", Name = "Mamma Mia", Type = "Audio", IndexNumber = 1 };
        var second = new RemoteItem { Id = "track2", ParentId = "album1", Name = "Mamma Mia", Type = "Audio", IndexNumber = 1 };

        var generator = await Mirror(artist, album, first, second);

        var trackFile = Path.Combine(_root, "ABBA", "ABBA (1975)", "01 - Mamma Mia.strm");
        Assert.Equal(
            "http://local:8096/JellyfinToJellyfin/stream/inst1/track1?k=audio",
            await File.ReadAllTextAsync(trackFile));
        Assert.Equal(1, generator.StrmWritten);
        Assert.Equal(1, generator.DuplicatesSkipped);
        Assert.Contains(generator.Warnings, w => w.Contains("Duplicate mirror path", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SecondRun_DoesNotRewriteUnchangedFiles()
    {
        var movie = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };

        var first = await Mirror(movie);
        var second = await Mirror(movie);

        Assert.Equal(1, first.StrmWritten);
        Assert.Equal(1, first.NfoWritten);
        Assert.Equal(0, second.StrmWritten);
        Assert.Equal(0, second.NfoWritten);
    }

    [Fact]
    public async Task UnsupportedItemTypes_WriteNothing()
    {
        var boxSet = new RemoteItem { Id = "box1", Name = "Collection", Type = "BoxSet" };
        var playlist = new RemoteItem { Id = "playlist1", Name = "Road trip", Type = "Playlist" };
        var book = new RemoteItem { Id = "book1", Name = "A book", Type = "Book" };

        var generator = await Mirror(boxSet, playlist, book);

        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
        Assert.Equal(0, generator.StrmWritten);
        Assert.Equal(0, generator.NfoWritten);
        Assert.Empty(generator.Warnings);
    }

    [Fact]
    public async Task StaleFiles_AreRemoved_WhenEnabled()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };
        var alien = new RemoteItem { Id = "movie2", Name = "Alien", Type = "Movie", ProductionYear = 1979 };

        await Mirror(heat, alien);
        var staleDir = Path.Combine(_root, "Alien (1979)");
        Assert.True(File.Exists(Path.Combine(staleDir, "Alien (1979).strm")));

        // Second pass: the remote no longer lists Alien, so its mirror files must go away.
        var generator = await Mirror(downloadImages: false, removeStaleFiles: true, heat);

        Assert.False(Directory.Exists(staleDir));
        Assert.True(File.Exists(Path.Combine(_root, "Heat (1995)", "Heat (1995).strm")));
        Assert.Equal(2, generator.StaleRemoved);
        Assert.Empty(generator.Warnings);
    }

    [Fact]
    public async Task StaleCleanupKeepsExistingInventoryWhenMirrorPathsCollide()
    {
        var stale = new RemoteItem { Id = "oldmovie", Name = "Old Movie", Type = "Movie" };
        await Mirror(stale);
        var first = new RemoteItem { Id = "aaaaaaaa", Name = "Duplicate", Type = "Movie" };
        var second = new RemoteItem { Id = "bbbbbbbb", Name = "Duplicate", Type = "Movie" };
        var result = await Mirror(downloadImages: false, removeStaleFiles: true, first, second);

        Assert.True(File.Exists(Path.Combine(_root, "Old Movie", "Old Movie.strm")));
        Assert.Equal(0, result.StaleRemoved);
        Assert.Contains(result.Warnings, warning => warning.Contains("1 folder(s) renamed", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, warning => warning.Contains("generated inventory ambiguous", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StaleCleanupNeverTraversesLinkedFolders()
    {
        var outside = Directory.CreateTempSubdirectory();
        try
        {
            var unrelated = Path.Combine(outside.FullName, "Other.strm");
            await File.WriteAllTextAsync(unrelated, "untouched");
            Directory.CreateSymbolicLink(Path.Combine(_root, "Linked"), outside.FullName);
            var item = new RemoteItem { Id = "movie1", Name = "Keep", Type = "Movie" };

            var result = await Mirror(downloadImages: false, removeStaleFiles: true, item);
            Assert.Equal("untouched", await File.ReadAllTextAsync(unrelated));
            Assert.Equal(0, result.StaleRemoved);
        }
        finally
        {
            outside.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task StaleFiles_AreKept_WhenDisabled()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };
        var alien = new RemoteItem { Id = "movie2", Name = "Alien", Type = "Movie", ProductionYear = 1979 };

        await Mirror(heat, alien);
        var generator = await Mirror(heat);

        Assert.True(File.Exists(Path.Combine(_root, "Alien (1979)", "Alien (1979).strm")));
        Assert.True(File.Exists(Path.Combine(_root, "Alien (1979)", "Alien (1979).nfo")));
        Assert.Equal(0, generator.StaleRemoved);
    }

    [Fact]
    public async Task StaleCleanup_LeavesUnknownFilesAndTheirFolderInPlace()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };
        var alien = new RemoteItem { Id = "movie2", Name = "Alien", Type = "Movie", ProductionYear = 1979 };

        await Mirror(heat, alien);
        var staleDir = Path.Combine(_root, "Alien (1979)");
        var keep = Path.Combine(staleDir, "notes.txt");
        await File.WriteAllTextAsync(keep, "kept by the user");

        var generator = await Mirror(downloadImages: false, removeStaleFiles: true, heat);

        Assert.True(File.Exists(keep));
        Assert.True(Directory.Exists(staleDir));
        Assert.False(File.Exists(Path.Combine(staleDir, "Alien (1979).strm")));
        Assert.Equal(2, generator.StaleRemoved);
    }

    [Fact]
    public async Task StaleArtwork_IsKeptWhenImageDownloadIsDisabled()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };
        var alien = new RemoteItem { Id = "movie2", Name = "Alien", Type = "Movie", ProductionYear = 1979 };

        await Mirror(heat, alien);
        var staleDir = Path.Combine(_root, "Alien (1979)");
        var poster = Path.Combine(staleDir, "poster.jpg");
        await File.WriteAllBytesAsync(poster, new byte[] { 1, 2, 3 });

        var generator = await Mirror(downloadImages: false, removeStaleFiles: true, heat);

        // The plugin did not own artwork in this run, so a leftover poster is left for the operator.
        Assert.True(File.Exists(poster));
        Assert.Equal(2, generator.StaleRemoved);
    }

    [Fact]
    public async Task StaleCleanup_IsSkippedWhenTheSyncProducesNoMirrorPaths()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };

        await Mirror(heat);
        var generator = await Mirror(downloadImages: false, removeStaleFiles: true);

        Assert.True(File.Exists(Path.Combine(_root, "Heat (1995)", "Heat (1995).strm")));
        Assert.Equal(0, generator.StaleRemoved);
        Assert.Contains(generator.Warnings, w => w.Contains("cleanup skipped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StaleCleanup_DoesNotTouchSiblingLibraryFolders()
    {
        var heat = new RemoteItem { Id = "movie1", Name = "Heat", Type = "Movie", ProductionYear = 1995 };
        var libraryA = Path.Combine(_root, "libA");
        var libraryB = Path.Combine(_root, "libB");
        Directory.CreateDirectory(libraryB);
        var sibling = Path.Combine(libraryB, "Other (2001).strm");
        await File.WriteAllTextAsync(sibling, "http://local:8096/elsewhere");

        var generator = new MirrorGenerator(_client, "inst1", "http://local:8096/", downloadImages: false, removeStaleFiles: true, NullLogger.Instance);
        await generator.GenerateAsync(new[] { heat }, libraryA, CancellationToken.None);

        Assert.True(File.Exists(sibling));
        Assert.Equal(0, generator.StaleRemoved);
    }


    private const string MappingMovieId =
        "af4f63fa7397c7a484f34706be604a27";

    private const string MappingLibraryId =
        "11111111111111111111111111111111";

    private RemoteItem CreateMappingMovie()
    {
        return new RemoteItem
        {
            Id = MappingMovieId,
            Name = "Mapping Test Movie",
            Type = "Movie",
            ProductionYear = 2025
        };
    }

    private MirrorGenerator CreateMappingGenerator(
        bool removeStaleFiles = false)
    {
        return new MirrorGenerator(
            _client,
            "remote-fixture",
            "http://local:8096/",
            false,
            removeStaleFiles,
            NullLogger.Instance,
            remoteLibraryId: MappingLibraryId);
    }

    [Fact]
    public async Task GeneratesRemoteItemMapping()
    {
        var generator = CreateMappingGenerator();

        await generator.GenerateAsync(
            new[] { CreateMappingMovie() },
            _root,
            CancellationToken.None);

        var strm = Assert.Single(
            Directory.GetFiles(
                _root, "*.strm", SearchOption.AllDirectories));

        var store = new JellyfinToJellyfin.Services.Playback
            .RemoteItemMappingStore();

        var mapping = await store.ReadAsync(strm);

        Assert.NotNull(mapping);
        Assert.Equal("remote-fixture", mapping!.InstanceId);
        Assert.Equal(MappingMovieId, mapping.RemoteItemId);
        Assert.Equal(MappingLibraryId, mapping.RemoteLibraryId);
        Assert.Equal("video", mapping.MediaKind);
    }

    [Fact]
    public async Task BackfillsMissingMappingWithoutRewritingStrm()
    {
        var movie = CreateMappingMovie();

        var first = CreateMappingGenerator();

        await first.GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        var strm = Assert.Single(
            Directory.GetFiles(
                _root, "*.strm", SearchOption.AllDirectories));

        File.Delete(strm + ".j2j.json");

        var second = CreateMappingGenerator();

        await second.GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        Assert.True(File.Exists(strm + ".j2j.json"));
        Assert.Equal(0, second.StrmWritten);
    }

    [Fact]
    public async Task RepairsCorruptedMapping()
    {
        var movie = CreateMappingMovie();

        await CreateMappingGenerator().GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        var strm = Assert.Single(
            Directory.GetFiles(
                _root, "*.strm", SearchOption.AllDirectories));

        await File.WriteAllTextAsync(
            strm + ".j2j.json", "{invalid");

        await CreateMappingGenerator().GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        var store = new JellyfinToJellyfin.Services.Playback
            .RemoteItemMappingStore();

        var mapping = await store.ReadAsync(strm);

        Assert.NotNull(mapping);
        Assert.Equal(MappingMovieId, mapping!.RemoteItemId);
    }

    [Fact]
    public async Task RemovesStaleMappingWithRemovedMovie()
    {
        var movie = CreateMappingMovie();

        var removed = new RemoteItem
        {
            Id = "22222222222222222222222222222222",
            Name = "Removed Movie",
            Type = "Movie",
            ProductionYear = 2025
        };

        await CreateMappingGenerator().GenerateAsync(
            new[] { movie, removed },
            _root,
            CancellationToken.None);

        Assert.Equal(2, Directory.GetFiles(
            _root,
            "*.strm.j2j.json",
            SearchOption.AllDirectories).Length);

        await CreateMappingGenerator(
            removeStaleFiles: true).GenerateAsync(
                new[] { movie },
                _root,
                CancellationToken.None);

        Assert.Single(Directory.GetFiles(
            _root, "*.strm", SearchOption.AllDirectories));

        Assert.Single(Directory.GetFiles(
            _root,
            "*.strm.j2j.json",
            SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PreservesUnchangedMapping()
    {
        var movie = CreateMappingMovie();

        await CreateMappingGenerator().GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        var mapping = Assert.Single(
            Directory.GetFiles(
                _root,
                "*.strm.j2j.json",
                SearchOption.AllDirectories));

        File.SetLastWriteTimeUtc(
            mapping,
            new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var before = File.GetLastWriteTimeUtc(mapping);

        await CreateMappingGenerator().GenerateAsync(
            new[] { movie }, _root, CancellationToken.None);

        Assert.Equal(before, File.GetLastWriteTimeUtc(mapping));
    }

    private Task<MirrorGenerator> Mirror(params RemoteItem[] items)
        => Mirror(downloadImages: false, removeStaleFiles: false, items);

    private async Task<MirrorGenerator> Mirror(bool downloadImages, bool removeStaleFiles, params RemoteItem[] items)
    {
        var generator = new MirrorGenerator(_client, "inst1", "http://local:8096/", downloadImages, removeStaleFiles, NullLogger.Instance);
        await generator.GenerateAsync(items, _root, CancellationToken.None);
        return generator;
    }
}
