using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class RemotePlaybackPolicyTests
{
    private static RemotePlaybackDecision Evaluate(
        bool authenticated = true,
        bool identityVerified = true,
        bool requestedUserAllowed = true,
        bool itemVisible = true,
        bool playbackAllowed = true,
        RemoteItemResolutionStatus status =
            RemoteItemResolutionStatus.Resolved,
        string? mode = "RemoteAdaptive")
    {
        return RemotePlaybackPolicy.Evaluate(
            authenticated,
            identityVerified,
            requestedUserAllowed,
            itemVisible,
            playbackAllowed,
            status,
            mode);
    }

    [Fact]
    public void RejectsUnauthenticatedUser()
    {
        Assert.Equal(
            RemotePlaybackDecision.Unauthorized,
            Evaluate(authenticated: false));
    }

    [Fact]
    public void RejectsUnverifiedIdentity()
    {
        Assert.Equal(
            RemotePlaybackDecision.Unauthorized,
            Evaluate(identityVerified: false));
    }

    [Fact]
    public void RejectsUnauthorizedRequestedUser()
    {
        Assert.Equal(
            RemotePlaybackDecision.Forbidden,
            Evaluate(requestedUserAllowed: false));
    }

    [Fact]
    public void RejectsInvisibleItem()
    {
        Assert.Equal(
            RemotePlaybackDecision.NotFound,
            Evaluate(itemVisible: false));
    }

    [Fact]
    public void RejectsDisabledPlaybackPermission()
    {
        Assert.Equal(
            RemotePlaybackDecision.Forbidden,
            Evaluate(playbackAllowed: false));
    }

    [Fact]
    public void PreservesNativeLocalPlayback()
    {
        Assert.Equal(
            RemotePlaybackDecision.ContinueNative,
            Evaluate(
                status: RemoteItemResolutionStatus.NotManaged,
                mode: null));
    }

    [Fact]
    public void RejectsInvalidRemoteMapping()
    {
        Assert.Equal(
            RemotePlaybackDecision.Forbidden,
            Evaluate(
                status: RemoteItemResolutionStatus.Rejected));
    }

    [Theory]
    [InlineData("Proxy")]
    [InlineData("Direct")]
    public void PreservesExistingPlaybackModes(string mode)
    {
        Assert.Equal(
            RemotePlaybackDecision.ContinueNative,
            Evaluate(mode: mode));
    }

    [Fact]
    public void AllowsRemoteAdaptiveNegotiation()
    {
        Assert.Equal(
            RemotePlaybackDecision.NegotiateRemote,
            Evaluate());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Unknown")]
    [InlineData("remoteadaptive")]
    public void RejectsInvalidPlaybackMode(string? mode)
    {
        Assert.Equal(
            RemotePlaybackDecision.InvalidConfiguration,
            Evaluate(mode: mode));
    }

    [Fact]
    public void RejectsUnknownResolutionStatus()
    {
        Assert.Equal(
            RemotePlaybackDecision.InvalidConfiguration,
            Evaluate(
                status: (RemoteItemResolutionStatus)999));
    }

    [Theory]
    [InlineData("Proxy")]
    [InlineData("Direct")]
    [InlineData("RemoteAdaptive")]
    public void AuthorizationCannotBeBypassedByPlaybackMode(
        string mode)
    {
        Assert.Equal(
            RemotePlaybackDecision.Forbidden,
            Evaluate(
                playbackAllowed: false,
                mode: mode));
    }

    [Theory]
    [InlineData("Proxy")]
    [InlineData("Direct")]
    [InlineData("RemoteAdaptive")]
    public void RejectedMappingNeverFallsBackToNative(
        string mode)
    {
        Assert.Equal(
            RemotePlaybackDecision.Forbidden,
            Evaluate(
                status: RemoteItemResolutionStatus.Rejected,
                mode: mode));
    }

    [Fact]
    public void LocalPlaybackStillRequiresAuthorization()
    {
        Assert.Equal(
            RemotePlaybackDecision.Unauthorized,
            Evaluate(
                authenticated: false,
                status: RemoteItemResolutionStatus.NotManaged));
    }
}
