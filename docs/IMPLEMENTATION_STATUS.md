# RemoteAdaptive implementation status

This document records an earlier development stage. See [current playback modes](../README.md#playback-modes) and [current HLS validation](REMOTE_ADAPTIVE_HLS.md).

Development base is `skylan/direct-remote-playback` at `3f1eb42`. The repository identifies plugin version 0.3.1.1, target `net9.0`, Jellyfin package references 10.11.6 and a .NET 10 CI SDK. The reported production value 12.4.0 could not be verified from the repository. Confirm the actual Jellyfin API version in the Dashboard or server startup log and check the container image tag separately. Production was untouched.

| Phase | Status |
| --- | --- |
| 10A and 10F | Configuration, administration validation, mirror generation and UI expose a fail-closed RemoteAdaptive mode with delivery explicitly unavailable. |
| 10B | Authorized negotiation with a normal configured remote account. GET/POST translation, profile fallback, timeout, cancellation and sanitized errors are wired into the native PlaybackInfo path. Local media-source selections are never sent as remote IDs. |
| 10C | Stock Jellyfin 10.11.6 account-token and client routing limitations prevent secure delivery. Original, remux, HLS, tracks and seeking remain unavailable. |
| 10D | Native delivery filter for inspected 10.11.6 actions, disabled Proxy endpoint for RemoteAdaptive and an inert mirror URL. Legacy mirror regeneration is required. Runtime route compatibility still needs an isolated Jellyfin host. |
| 10E | No remote player or transcoder lifecycle. Local reporting endpoints retain native handling. |
| 10G | Source-level review below. |
| 10H | See [Testing and deployment](TESTING_AND_DEPLOYMENT.md). |

## Security and compatibility findings

- RemoteAdaptive is server-to-server only. The playback response never contains a remote username, token, media URL, source ID, or filesystem path. Redirects are disabled for its negotiation and sync. Administrator-configured remote hosts can still resolve to internal destinations by design. Other administrative probes and existing Proxy/Direct network behavior retain their original trust model.
- Configuration JSON accepts password updates without serializing passwords back to clients, including through Jellyfin’s generic plugin endpoint. Existing XML passwords are preserved. The admin page reuses a saved credential only for the same source ID, URL and account.
- Existing Proxy URLs are anonymous bearerless links that use the configured source account on the caller's behalf. Keep the Proxy endpoint within the intended network boundary. Existing Direct templates rely on independent authorization at the media origin. Avoid credentials in templates, including credentials embedded in paths.
- A sidecar is validated against the configured instance and library, but remains a filesystem trust boundary. An actor with write access to a mirror can alter an item ID. Existing STRM, artwork, NFO and cleanup code is not hardened against concurrent symlink replacement or untrusted writers. Keep mirror roots writable only by the Jellyfin process and trusted administrators.
- Native guard coverage relies on the 10.11.6 MVC controller/action names and item-bound routes. It is not a general interceptor for Jellyfin background probes, arbitrary external STRMs, previously cached URLs, or extensions that bypass those actions. A fresh scan of regenerated mirrors is needed when moving from Direct. Avoid using the same directory for multiple mappings or merging a remote mirror as an alternate version of an unrelated native item before compatibility testing.
- The existing external HLS experiment remains environment-gated and cannot replace a RemoteAdaptive playback response. Leave its environment flags disabled in deployment.
- No ABI or client-runtime compatibility claim is made for versions other than the inspected source tag. Tracearr behavior could not be verified without a running host and successful remote playback.
