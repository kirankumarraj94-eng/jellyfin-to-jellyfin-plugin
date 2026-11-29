# Release candidate

This document records an earlier development stage. See [current playback modes](../README.md#playback-modes) and [current HLS validation](REMOTE_ADAPTIVE_HLS.md).

The branch includes PR #1's negotiation and safeguards and PR #2's stock-server investigation. The plugin retains its `net9.0` target and Jellyfin 10.11.6 compile-time API references.

## Jellyfin 12.4

The server tag is `v12.4` at `83d0d0e`, and the Web tag is `v12.4` at `0a580ce`. Neither repository published a matching `v12.4.0` tag when checked. The server target moved to .NET 10. Source inspection found compatible signatures for the plugin registrator, device profile lookup, library visibility and play access, and the MediaSourceInfo members used here. The native GET/POST PlaybackInfo signatures and inspected audio, video, HLS, subtitle and reporting routes remain available. The authentication device token and user claim, HLS token use and MVC controller structure still follow the contracts described in the [stock delivery investigation](STOCK_REMOTE_DELIVERY.md).

Web 12.4 still uses the pinned API client 1.11.0 and feeds TranscodingUrl to its central address builder. Its direct-play branch can still select the external Path. Subtitles use the existing external-URL branch, and playback reporting uses the active API client. These contracts justify keeping the existing references until an actual incompatibility is identified. Source comparisons alone do not establish complete ABI or client-runtime compatibility.

[Server tag](https://github.com/jellyfin/jellyfin/tree/v12.4) · [Web tag](https://github.com/jellyfin/jellyfin-web/tree/v12.4)

## Playback support

| Mode | Behavior |
| --- | --- |
| Proxy | The local Jellyfin server relays original media. An optional signed mirror link limits the otherwise-anonymous route to a specific source, remote item and stream kind. Valid legacy GUID URLs still work when the setting is disabled. |
| Direct | Existing template playback is preserved by default. Opt-in bandwidth protection makes PlaybackInfo return an independently authorized HTTPS Path with no local stream or transcoding capability. A resync replaces the STRM payload with a local unavailable endpoint, so regular library probing cannot fetch bulk media from the external URL. |
| RemoteAdaptive | Experimental negotiation-only. It remains unavailable for delivery. Stock remote Jellyfin's account token is not a media grant. |

Protected Direct requires a file extension supported by the plugin and an origin that independently authorizes the player. It never probes the external URL during PlaybackInfo, invents a credential, alters the origin's HLS manifest or returns a redirect. A player-facing redirect offers no advantage when that same independently authorized URL can be returned as Path. A redirect reached via a native streaming route could be followed on the local Jellyfin server and relay the body.

Clients must support direct playback of the chosen asset, including native Range seeking or HLS seeking if available. The local Jellyfin server does not negotiate a new bitrate or prepare tracks for this mode. Explicit audio or subtitle indices, subtitle burn-in, and a request to disable direct play receive HTTP 422. Protected Direct does not enforce a bandwidth ceiling at the media origin. The native guarded routes fail closed if a client requests local streaming or transcoding. Play-state reporting is still via the native local endpoint where the client supports it. Exact position and reporting continuity need device validation.

## Security and migration

- Source URL validation rejects embedded credentials and ambiguous query or fragment components. Existing HTTP LAN sources remain supported. Use the final remote URL because credentialed connector and Proxy calls no longer follow redirects. Administrator-configured origins can still point at trusted internal hosts.
- Proxy accepts only Jellyfin GUID item IDs and serves private, non-cacheable responses. Signed links are optional bearer capabilities. They keep the remote login private and prevent URL scope changes, but anyone who obtains a valid signed link can replay it. They do not convey a local user identity. Protect generated URLs and corresponding logs. Changing the source URL or user rotates its signing key. Turning protection off and saving before turning it back on also rotates the key.
- Configurable playback still checks local identity, visibility and permission before issuing a Protected Direct response. Legacy anonymous Proxy retains its compatibility behavior when signed links are disabled. Keep those endpoints within the intended network boundary.
- The remote token cache distinguishes password changes and a late 401 only removes the token actually rejected. Cached tokens remain process-local and several requests can share a remote login. Old cached entries are not an upstream revocation mechanism.
- Mirror generation refuses existing symlinks and reparse points on directory, STRM, sidecar and file writes. Cleanup skips linked subtrees. Sidecar fields are validated, but trustworthy mirror ownership is still required. Concurrent filesystem replacement by an untrusted writer is outside these checks.

Enable protected Direct or signed Proxy links first in an isolated host. Keep the instance ID and mirror paths stable, resync to rewrite STRMs, then rescan Jellyfin and retest clients. An old unsigned Proxy URL fails immediately after its source enables signatures. Changing modes back also requires a sync and rescan.

## Validation and rollback

Follow the [testing and deployment checklist](TESTING_AND_DEPLOYMENT.md), including backups and restore of the config, prior DLL and mirror tree as a set. On the intended Web, Android and Android TV builds, verify native and mixed-library playback, authorized and unauthorized requests, direct-origin media traffic, Range/HLS seeking, audio and subtitle handling, local session reports, and no central FFmpeg fallback for protected mirrors. Production stays untouched until approved separately.

A Release build writes `JellyfinToJellyfin/bin/Release/net9.0/JellyfinToJellyfin.dll`. The pull-request Build workflow uploads the DLL as `JellyfinToJellyfin`.

The Release build completed with zero warnings and errors. All 281 tests passed, including the 265-test baseline. ConfigCheck, the configuration page lint, the redirect contract check and Git whitespace validation passed.

An isolated, loopback-only instance from the official Linux archive reported API version `12.4.0`. It loaded the Release DLL, served the authenticated plugin configuration API, returned the configured external Path through native PlaybackInfo for a fixture STRM, and returned HTTP 503 from its central native static stream route. A separate local MP4 in the same test library retained native PlaybackInfo and returned HTTP 206 for a Range request. The smoke test used synthetic media and no production credentials or live playback devices. These checks validate plugin loading, service registration and the exercised MVC routes on the official build. They do not cover all ABI surfaces or the production container distribution.

[JellyfinToJellyfin.dll](https://github.com/kirankumarraj94-eng/jellyfin-to-jellyfin-plugin/blob/db28e1c57af8989f548841f8c5dd69dd80528203/JellyfinToJellyfin.dll) was built from `45903cd` and published separately from source. Its SHA-256 is `5c24d23ec1e876f09fb18f878beebde2664c92517c0cf0e99688c597be5ca79f`.
