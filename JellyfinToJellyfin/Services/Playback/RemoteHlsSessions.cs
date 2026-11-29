using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.Extensions.Hosting;

namespace JellyfinToJellyfin.Services.Playback;

public sealed class RemoteHlsSessions : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, Entry> _sessions = new();
    private readonly object _allocation = new();
    private readonly TimeProvider _timeProvider;
    private readonly Func<RemoteHlsDelivery, CancellationToken, Task> _stopEncoding;

    public RemoteHlsSessions() : this(TimeProvider.System, StopEncodingAsync)
    {
    }

    internal RemoteHlsSessions(TimeProvider timeProvider, Func<RemoteHlsDelivery, CancellationToken, Task> stopEncoding)
    {
        _timeProvider = timeProvider;
        _stopEncoding = stopEncoding;
    }

    internal sealed record Entry(Guid Id, Guid UserId, Guid ItemId, string InstanceId,
        string Cookie, RemoteHlsDelivery Delivery, DateTimeOffset Expires, LanHlsPeer? LanPeer, bool Activated = false)
    {
        internal bool CanRedeem(bool isHttps, LanHlsPeer? peer)
            => LanPeer is null ? isHttps : !isHttps && LanPeer == peer;

        public override string ToString() => $"HLS session {Id:N}";
    }

    internal Entry? Create(Guid userId, Guid itemId, string instanceId, RemoteHlsDelivery delivery, LanHlsPeer? lanPeer = null)
    {
        lock (_allocation)
        {
            var now = _timeProvider.GetUtcNow();
            foreach (var expired in _sessions.Values.Where(entry => !entry.Activated && entry.Expires <= now))
            {
                _sessions.TryRemove(new KeyValuePair<Guid, Entry>(expired.Id, expired));
            }

            if (_sessions.Count >= 128)
            {
                return null;
            }

            var entry = new Entry(Guid.NewGuid(), userId, itemId, instanceId,
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), delivery, now.AddMinutes(2), lanPeer);
            return _sessions.TryAdd(entry.Id, entry) ? entry : null;
        }
    }

    internal Entry? Find(Guid id, string? cookie)
        => _sessions.TryGetValue(id, out var entry) && entry.Expires > _timeProvider.GetUtcNow()
            && cookie is { Length: 64 }
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(entry.Cookie), Encoding.ASCII.GetBytes(cookie))
            ? entry : null;

    internal bool Activate(Entry entry)
    {
        var now = _timeProvider.GetUtcNow();
        while (_sessions.TryGetValue(entry.Id, out var current) && current.Expires > now)
        {
            if (current.Activated || _sessions.TryUpdate(entry.Id,
                current with { Activated = true, Expires = current.LanPeer is null ? now.AddHours(8) : now.AddMinutes(15) }, current))
            {
                return true;
            }
        }

        return false;
    }

    internal Task StopAsync(Guid id, Guid userId, Guid? itemId = null)
    {
        if (!_sessions.TryGetValue(id, out var entry) || entry.UserId != userId
            || (itemId is not null && entry.ItemId != itemId))
        {
            return Task.CompletedTask;
        }

        // The immutable owner/item survive activation; remove the current snapshot, not the pre-activation one.
        return _sessions.TryRemove(id, out var removed) ? CleanupAsync(removed) : Task.CompletedTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            foreach (var entry in _sessions.Values.Where(entry => entry.Expires <= _timeProvider.GetUtcNow()))
            {
                await RemoveAsync(entry).ConfigureAwait(false);
            }
        }
    }

    private async Task RemoveAsync(Entry entry)
    {
        if (_sessions.TryRemove(new KeyValuePair<Guid, Entry>(entry.Id, entry)))
        {
            await CleanupAsync(entry).ConfigureAwait(false);
        }
    }

    private async Task CleanupAsync(Entry entry)
    {
        if (!entry.Activated)
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _stopEncoding(entry.Delivery, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException)
        {
            // The remote server's idle transcoding cleanup remains available on failure.
        }
    }
    private static async Task StopEncodingAsync(RemoteHlsDelivery delivery, CancellationToken cancellationToken)
    {
        using var client = new RemoteJellyfinClient(delivery.BaseUrl, "", "");
        await client.StopRemoteEncodingAsync(delivery.Token, delivery.DeviceId,
            delivery.RemoteSessionId, cancellationToken).ConfigureAwait(false);
    }
}
