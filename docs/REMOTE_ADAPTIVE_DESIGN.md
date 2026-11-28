# RemoteAdaptive design

An administrator can choose a playback mode for each source instance. Proxy remains the default and relays original media. Direct writes the administrator's independently authorized HTTPS media URL. RemoteAdaptive mirrors content and negotiates against the remote Jellyfin API. Delivery is unavailable and attempts fail closed.

## Request flow

1. The MVC filter recognizes the native GET and POST PlaybackInfo actions and locates the local item by GUID. Unmanaged playback follows the native action in normal operation.
2. For managed playback, the filter validates the authenticated Jellyfin user, query/body user selection, visibility and play access. A managed STRM must have an unambiguous configured mirror directory plus a valid sidecar for its instance and library. Disabled mappings and symlinks are rejected.
3. RemoteAdaptive sends GET upstream for a GET probe. For POST it forwards allowlisted playback preferences, gives bound query parameters precedence and uses the registered device profile when the body omits one. Local user IDs, local media source IDs, and live-stream IDs stay local. Auto-opening live streams is disabled. The remote server uses the authenticated configured account as its effective user.
4. HTTPS requests use that instance's existing normal user authentication, reject redirects and share a 15-second timeout for login and negotiation. Request cancellation propagates. The parser and selector classify original playback, remux/direct stream or transcode. Only a sanitized error is returned. The action never calls the native fallback for a resolved RemoteAdaptive item.
5. The MVC guard covers the inspected 10.11.6 audio/video stream, HLS, file, download and subtitle actions with local item IDs. It also checks an explicitly selected GUID media source ID, including the legacy compact streaming parameters. Mirrored STRMs point at a fixed endpoint returning HTTP 503 for GET and HEAD. Existing Proxy URLs are denied by the Proxy endpoint while the instance is in RemoteAdaptive mode.

## Stock Jellyfin delivery blocker

| Contract inspected at v10.11.6 | Consequence |
| --- | --- |
| Jellyfin.Api/Helpers/MediaInfoHelper.cs and MediaBrowser.Model/Dlna/StreamInfo.cs use the authenticated principal token to create the transcoding URL and append it as ApiKey. | Publishing the original response hands the client a reusable remote account credential. |
| AudioController and VideosController require playback authorization. DynamicHlsController is authenticated and SubtitleController constructs authenticated subtitle playlist links. Some legacy segment handlers serve cached output by segment ID. | The master playlist, variants, segments and subtitles need a coherent authorization contract. Legacy segment access supplies no safe authorization mechanism for a complete session. |
| PlaybackInfo provides a PlaySessionId for correlating playback. The API does not exchange that ID for media-scoped authorization. | A session ID cannot authorize static Range requests, manifests, segments, or seeks and quality changes that issue new requests. |
| Jellyfin Web's playbackmanager.js uses Path when its own direct-play check enables it. Otherwise the direct-play/direct-stream branch constructs a central Videos or Audio URL. Its transcode branch passes TranscodingUrl through the active API client. | Advertising an external source cannot guarantee remote delivery across negotiation branches or other clients. Absolute transcoding URL handling needs client-specific verification. |
| The server applies configured CORS rules. Cloudflare Tunnel routing and access policy are environment-specific. | Browser manifest, segment and subtitle fetches need remote-origin CORS and reachable HTTPS. CORS cannot grant Jellyfin media authorization. |

[Server source at v10.11.6](https://github.com/jellyfin/jellyfin/tree/v10.11.6) · [Jellyfin Web playback manager at v10.11.6](https://github.com/jellyfin/jellyfin-web/blob/v10.11.6/src/components/playback/playbackmanager.js)

An optional remote-side Jellyfin plugin could expose a media endpoint that validates a short-lived grant for an authorized item, account and playback session. That endpoint would need to apply the same scope to byte ranges, HLS variants and segments, and subtitles, while using the remote server's own playback engine. It would also need expiry, revocation or stop handling, and a way to renew grants for seeks and quality changes. Verify client behavior first. Clients that only construct local stream URLs would also need explicit external playback support. No such integration or infrastructure was added.

## Playback reporting and cleanup

The negotiated response's remote PlaySessionId stays server-side and is discarded. Negotiation alone opens no live stream or transcoder. There is no active RemoteAdaptive playback to report or clean up. If delivery becomes feasible, key session state by local identity, local play session and remote instance, keep remote session and media IDs server-side, and bound lifetime. Keep local Jellyfin/Tracearr events keyed to the local item and user and test start, progress, pause, seek, concurrent use, stop, retries and remote encoder cleanup.
