# Stock remote Jellyfin delivery

This document records an earlier development stage. See [current playback modes](../README.md#playback-modes) and [current HLS validation](REMOTE_ADAPTIVE_HLS.md).

The local Jellyfin server can negotiate playback with an ordinary account on an unmodified Jellyfin server. Under the project constraints, it cannot authorize an independent client to fetch the negotiated media directly. RemoteAdaptive retains server-side negotiation and fails closed. The fallback guard also covers universal audio and the effective item ID in both native subtitle stream routes.

## Server contracts

Reviewed Jellyfin v10.11.6 (`10662e7`).

| Surface | Source observation and consequence |
| --- | --- |
| Account sessions | `UserController.AuthenticateUserByName` and `SessionManager.GetAuthorizationToken` create a device access token for the user. Logging in with the same user and device ID invalidates existing tokens for that pair. A distinct permitted device ID allows separate revocation through `POST /Sessions/Logout`. `AuthorizationContext` resolves the token to the user and runs the same account policies. The token has no item, route, playback session or media-only scope. The normal login flow issues no media-specific expiry. |
| PlaybackInfo | GET probes media sources. POST uses profile, track, timing, bitrate and stream-copy preferences for remote selection. `MediaInfoHelper` passes the principal token to `StreamInfo.ToUrl`, which emits it as `ApiKey`. PlaybackInfo's `PlaySessionId` correlates playback and transcoding; it grants no access. The local Jellyfin server keeps the negotiation response and remote credentials server-side. |
| Static media and seeking | Video and audio stream requests use native authorization. The static video route supports Range via `PhysicalFileResult` and requires authorization again on subsequent range requests. A request to the central stream route for a remote HTTP media path takes `GetStaticRemoteStreamResult`: Jellyfin's server-side HTTP client follows redirects under its default handler and returns the upstream body through the local Jellyfin server. |
| HLS and remux | `DynamicHlsController` accepts Jellyfin authentication on masters, variants and dynamic segments. `DynamicHlsHelper` builds variant URLs with the incoming query, and the main playlist generator receives the request query to build segment links. This can propagate the reusable credential across HLS requests, rather than converting it to a scoped grant. Bare relative segment URLs do not inherit a parent manifest's query. Legacy segment paths are outside the proposed delivery flow. |
| Time, bitrate and tracks | Web uses native player seeking where supported. Otherwise it requests new PlaybackInfo with the position and desired bitrate, audio or subtitle preferences and reloads the resulting URL. Dynamic HLS can encode or resume at segment boundaries, with explicit start ticks rejected on the segment action. A new negotiated URL still needs remote authentication. Remote active encoding cleanup requires a remote authenticated request and the matching session/device context. |
| Subtitles | Stock subtitle routes select the item, source and track and can generate separate HLS subtitle playlists. `GetSubtitlePlaylist` includes the account credential in its segment URL. Separate URL authorization is still needed even if a player can load an absolute external subtitle URL. Burn-in can be requested through transcode negotiation. |

[Server source](https://github.com/jellyfin/jellyfin/tree/v10.11.6)

## Client URL and reporting contracts

| Client and source inspected | Behavior |
| --- | --- |
| Jellyfin Web v10.11.6 (`ea2abad`) | `playbackmanager.js` uses the source `Path` only when its direct-play rules permit it, including the RemoteVideo app feature, supported HTTP source and header restrictions. Otherwise it builds a central static stream URL or calls `apiClient.getUrl(TranscodingUrl)`. The pinned `jellyfin-apiclient` 1.11.0 implementation concatenates the server address and supplied path, so an absolute transcode URL becomes a malformed central path. External subtitle URLs have a separate `IsExternalUrl` branch. Web derives stream session IDs from the URL and reports to the active local API client. |
| Jellyfin Android (`fcf4b8a`) | The app uses Jellyfin Web in a WebView, and its integrated Media3 path consumes a URL as a media item. The Web address-building decision still matters where Web supplies the URL. A valid transport URL proves neither HLS compatibility nor authentication on a particular device. |
| Jellyfin Android TV (`8e59e81`) | `PlaybackManager` uses a remote source Path in its direct-play branch, and the active API client's URL builder for direct-stream and transcode paths. It reads the playback session ID from PlaybackInfo and calls the active server's stop-encoding endpoint when changing a remotely reported transcode stream. Absolute URL behavior in the SDK and player redirect behavior remain runtime verification items. |

Web source supports sending local start/progress/stop reporting to the local Jellyfin server even when a media URL points elsewhere, but native route selection, session attribution and Tracearr integration require successful playback in a real isolated host. No RemoteAdaptive stream or encoding job is opened by the current negotiation-only implementation.

[Web player](https://github.com/jellyfin/jellyfin-web/blob/v10.11.6/src/components/playback/playbackmanager.js) · [Pinned API client package](https://www.npmjs.com/package/jellyfin-apiclient/v/1.11.0) · [Android source](https://github.com/jellyfin/jellyfin-android/tree/fcf4b8a) · [Android TV source](https://github.com/jellyfin/jellyfin-androidtv/tree/8e59e81)

## Redirect proof

Run `node tools/redirect-contract-check.mjs`. Two loopback origins model a central authenticated endpoint and a token-protected upstream. The fixture verifies empty 307 responses, central authorization, cross-origin Authorization stripping by Node Fetch, Range forwarding, direct upstream 206 with synthetic credentials, and query loss on a bare relative HLS segment link. This checks HTTP transport and URL resolution with a mock upstream. It does not run Jellyfin or any device player.

A 307 returned **to the player** can avoid media bytes passing through the local Jellyfin server when the player follows it and the destination already independently authorizes it. That can work with an externally authorized URL in Direct mode. Putting the same redirect **behind a STRM or central native static stream** can instead cause Jellyfin to follow it as an HTTP client and relay the body. An uncredentialed redirect to stock authenticated remote media is insufficient. Adding a reusable token to Location would expose it to the client and intermediaries. A separate login and logout only change token lifetime and revocation, while the token retains normal account scope throughout its validity. A URL signed by the local server is enforceable only at that server.

The maximum verified central-only behavior is bounded server-side authentication and negotiation with fail-closed handling. Remote re-encoding without a relay would need both a remote media-scoped authorization contract and a client path that uses it. Neither dependency is introduced here. No credential-bearing redirect, remote change, new proxy, or production playback switch is included.
