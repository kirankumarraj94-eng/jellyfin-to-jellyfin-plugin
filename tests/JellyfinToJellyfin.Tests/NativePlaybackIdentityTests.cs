using System.Security.Claims;
using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class NativePlaybackIdentityTests
{
    private static readonly Guid UserId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid OtherUserId =
        Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static ClaimsPrincipal CreatePrincipal(
        bool authenticated,
        params Claim[] claims)
    {
        return new ClaimsPrincipal(
            new ClaimsIdentity(
                claims,
                authenticated ? "TestAuth" : null));
    }

    [Fact]
    public void AcceptsAuthenticatedUser()
    {
        var principal = CreatePrincipal(
            true,
            new Claim(
                NativePlaybackIdentity.UserIdClaim,
                UserId.ToString()));

        Assert.True(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void RejectsUnauthenticatedUser()
    {
        var principal = CreatePrincipal(
            false,
            new Claim(
                NativePlaybackIdentity.UserIdClaim,
                UserId.ToString()));

        Assert.False(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out _));
    }

    [Fact]
    public void RejectsMissingClaim()
    {
        Assert.False(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                CreatePrincipal(true), out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void RejectsInvalidClaim(string value)
    {
        var principal = CreatePrincipal(
            true,
            new Claim(
                NativePlaybackIdentity.UserIdClaim, value));

        Assert.False(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out _));
    }

    [Fact]
    public void AcceptsCaseInsensitiveClaimType()
    {
        var principal = CreatePrincipal(
            true,
            new Claim(
                "jellyfin-userid", UserId.ToString()));

        Assert.True(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void RejectsDuplicateIdentityClaims()
    {
        var principal = CreatePrincipal(
            true,
            new Claim(
                NativePlaybackIdentity.UserIdClaim,
                UserId.ToString()),
            new Claim(
                NativePlaybackIdentity.UserIdClaim,
                OtherUserId.ToString()));

        Assert.False(
            NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out _));
    }

    [Fact]
    public void DefaultsToAuthenticatedUser()
    {
        Assert.True(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, null, null, false, out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void AcceptsExplicitSameUser()
    {
        Assert.True(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, UserId, null, false, out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void RejectsAnotherUserInQuery()
    {
        Assert.False(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, OtherUserId, null, false, out _));
    }

    [Fact]
    public void RejectsAnotherUserInBody()
    {
        Assert.False(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, null, OtherUserId, false, out _));
    }

    [Fact]
    public void AdministratorCanRequestAnotherUser()
    {
        Assert.True(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, OtherUserId, null, true,
                out var result));

        Assert.Equal(OtherUserId, result);
    }

    [Fact]
    public void QueryTakesPrecedenceOverBody()
    {
        Assert.True(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, UserId, OtherUserId, false,
                out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void UnauthorizedQueryCannotBeOverriddenByBody()
    {
        Assert.False(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, OtherUserId, UserId, false, out _));
    }

    [Fact]
    public void EmptyRequestedUserDefaultsToAuthenticatedUser()
    {
        Assert.True(
            NativePlaybackIdentity.TryResolveRequestedUser(
                UserId, Guid.Empty, null, false,
                out var result));

        Assert.Equal(UserId, result);
    }

    [Fact]
    public void RejectsEmptyAuthenticatedUser()
    {
        Assert.False(
            NativePlaybackIdentity.TryResolveRequestedUser(
                Guid.Empty, OtherUserId, null, true, out _));
    }
}
