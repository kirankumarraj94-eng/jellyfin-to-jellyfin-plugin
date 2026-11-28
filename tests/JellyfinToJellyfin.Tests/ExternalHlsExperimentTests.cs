using JellyfinToJellyfin.Services.Playback;
using MediaBrowser.Model.MediaInfo;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class ExternalHlsExperimentTests
{
    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static bool Matches(
        bool enabled = true,
        string? configuredItem = null,
        string? configuredUser = null,
        Guid? item = null,
        Guid? authenticatedUser = null,
        Guid? effectiveUser = null)
    {
        return ExternalHlsExperiment.MatchesTarget(
            enabled,
            configuredItem ?? ItemId.ToString(),
            configuredUser ?? UserId.ToString(),
            item ?? ItemId,
            authenticatedUser ?? UserId,
            effectiveUser ?? UserId);
    }

    [Fact]
    public void MatchesAuthorizedTestItem()
    {
        Assert.True(Matches());
    }

    [Fact]
    public void DisabledExperimentDoesNotMatch()
    {
        Assert.False(Matches(enabled: false));
    }

    [Fact]
    public void RejectsDifferentItem()
    {
        Assert.False(Matches(item: Guid.NewGuid()));
    }

    [Fact]
    public void RejectsDifferentAuthenticatedUser()
    {
        Assert.False(
            Matches(authenticatedUser: Guid.NewGuid()));
    }

    [Fact]
    public void RejectsDifferentEffectiveUser()
    {
        Assert.False(
            Matches(effectiveUser: Guid.NewGuid()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void RejectsInvalidConfiguredItem(string value)
    {
        Assert.False(Matches(configuredItem: value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void RejectsInvalidConfiguredUser(string value)
    {
        Assert.False(Matches(configuredUser: value));
    }

    [Fact]
    public void RejectsMissingConfiguration()
    {
        Assert.False(
            ExternalHlsExperiment.MatchesTarget(
                true, null, null,
                ItemId, UserId, UserId));
    }

    [Fact]
    public void BuildsSingleExternalMediaSource()
    {
        var response = ExternalHlsExperiment.Build(ItemId);

        var source = Assert.Single(response.MediaSources);

        Assert.Equal(ItemId.ToString("N"), source.Id);
        Assert.Equal(
            ExternalHlsExperiment.TestUrl,
            source.Path);

        Assert.Equal(MediaProtocol.Http, source.Protocol);
        Assert.Equal("m3u8", source.Container);
        Assert.True(source.IsRemote);
        Assert.True(source.SupportsDirectPlay);
        Assert.Null(response.ErrorCode);
    }

    [Fact]
    public void DoesNotAdvertiseLocalProcessing()
    {
        var response = ExternalHlsExperiment.Build(ItemId);
        var source = Assert.Single(response.MediaSources);

        Assert.False(source.SupportsDirectStream);
        Assert.False(source.SupportsTranscoding);
        Assert.False(source.SupportsProbing);
        Assert.False(source.RequiresOpening);
        Assert.False(source.RequiresClosing);
    }

    [Fact]
    public void DoesNotRequireRemoteCredentials()
    {
        var response = ExternalHlsExperiment.Build(ItemId);
        var source = Assert.Single(response.MediaSources);

        Assert.Empty(source.RequiredHttpHeaders);

        var uri = new Uri(source.Path);

        Assert.Equal("https", uri.Scheme);
        Assert.Empty(uri.UserInfo);
        Assert.Empty(uri.Query);
        Assert.Empty(uri.Fragment);
    }

    [Fact]
    public void CreatesUniquePlaybackSessions()
    {
        var first = ExternalHlsExperiment.Build(ItemId);
        var second = ExternalHlsExperiment.Build(ItemId);

        Assert.False(
            string.IsNullOrWhiteSpace(first.PlaySessionId));

        Assert.NotEqual(
            first.PlaySessionId,
            second.PlaySessionId);
    }

    [Fact]
    public void RejectsEmptyItemIdentifier()
    {
        Assert.Throws<ArgumentException>(
            () => ExternalHlsExperiment.Build(Guid.Empty));
    }
}
