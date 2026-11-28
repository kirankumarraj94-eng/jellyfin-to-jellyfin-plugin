# RemoteAdaptive web Direct Play

The follow-up [RemoteAdaptive HLS](REMOTE_ADAPTIVE_HLS.md) adds a separately enabled video HLS redirect path. This document describes the existing static Direct Play path.

RemoteAdaptive can return authenticated original media to compatible Jellyfin Web 12.4 players when an administrator explicitly enables **Allow remote account token delivery to web clients** for a source. Use a dedicated non-administrator account authorized for onward sharing, with access limited to the intended remote libraries. The default remains off for new and existing sources.

An enabled source can expose a reusable **account-wide** device access token to any Skylan user authorized to play one of its mirrored items. The browser can inspect the token, and other APIs and media permitted by that account can accept it. The plugin sets a private, no-store policy on PlaybackInfo. Browser DevTools, client exports and remote infrastructure can still record URL query strings. Keep them private and revoke the remote device session if necessary. Disabling the opt-in stops new delivery but does not revoke a token already issued. A later playback request can reauthenticate while the opt-in remains enabled and the saved credentials are valid.

## Request and transfer

1. Skylan authenticates the local request, checks item visibility and playback access, and resolves the local STRM and validated sidecar to one configured source. Missing and disabled mappings fail closed. Site administrators can manage source credentials, which are write-only in JSON. Blank fields keep the saved account for the same source and URL. The password survives only when the saved account still matches.
2. A POST with a device profile goes to remote PlaybackInfo. The request forwards translated capabilities and selections, without local account IDs or a local media source ID. A remote 401 can trigger one reauthentication and retry. The plugin checks the remote token's current account via `/Users/Me`; the server must confirm an enabled non-administrator account before its token can be delivered.
3. The plugin accepts an ordinary file source marked Direct Play by the remote server. It builds the HTTPS `/Videos/{id}/stream` or `/Audio/{id}/stream` URL with `Static=true`, the remote media source and the verified account token. It copies container, runtime, bitrate, stream indexes, codec details, resolution and channels into a fresh DTO. Remote filesystem paths, raw delivery URLs, credentials other than the opted-in access token, and remote session IDs are omitted.
4. Jellyfin Web's eligible external direct-play branch uses `Path` verbatim. It requests media from the remote origin. Text tracks use constructed external WebVTT URLs at that origin. Both sides retain their existing HTTPS and cross-origin policies. The fixture validated HTTP delivery of VTT. Rendering a cross-origin track varies with browser and player behavior and still requires validation.
5. The source and reporting IDs are local. The plugin generates a new local play session ID on negotiation and includes it in the media URL for Jellyfin Web's reporting parser. Concurrent local sessions get distinct IDs while sharing the configured remote login. No remote playback session is registered or maintained for the static transfer. The browser's start, progress and stop submissions stay on Skylan's native endpoints. Plugin-specific reporting consumers such as Tracearr still need verification.
6. Native streaming and encoding routes remain guarded for these mirrors, and generated STRMs still point to the inert placeholder. An unsupported client or source fails closed. Proxy, Protected Direct and native local playback keep their own paths.

## Remaining limits

- The supported path is static Direct Play. Range seeking and resuming an original file depend on the remote server's media response and the browser. A remote token expiring midstream requires another PlaybackInfo call or reopening playback. The server cannot replace the URL inside an existing player session.
- Quality changes requiring an encode, remux and remote HLS are unavailable. Web 12.4 sends `TranscodingUrl` through jellyfin-apiclient 1.11.0's active server URL builder, which prefixes absolute values with Skylan's base. An external HLS Path is a separate hypothesis. Stock Web recognizes HLS by `TranscodingSubProtocol` or container `hls`, and using the direct-play branch changes the client's timing, track selection and transcoder-stop behavior. A player-facing redirect could carry the transfer to the remote origin, but the complete browser HLS path including final playlist URL resolution, CORS, init and segment requests, seeking and cleanup has not been validated. A redirect behind a native static stream can instead relay the media through Skylan. This implementation returns neither HLS nor remux URLs and creates no transcoder to clean up.
- Explicit alternate audio selection and image or burn-in subtitles require media processing and fail closed. Players may select an available in-container track locally. Native Android and Android TV are outside scope. GET PlaybackInfo does not deliver credentials because it lacks the required posted device profile.
- Full browser playback, encoder behavior, cross-origin track rendering and installed reporting add-ons remain runtime validation items.

[Server v12.4 source](https://github.com/jellyfin/jellyfin/tree/v12.4) · [Web v12.4 playback manager](https://github.com/jellyfin/jellyfin-web/blob/v12.4/src/components/playback/playbackmanager.js) · [Redirect and HLS contract investigation](STOCK_REMOTE_DELIVERY.md)

## Browser network verification

Use a separate Jellyfin 12.4 environment and a test account. Use a format the browser can play natively, such as H.264/AAC in MP4. In desktop and mobile Jellyfin Web:

1. Keep the opt-in disabled and verify no token or media URL is returned. Enable it only for the test source.
2. In the Network panel, start a mirrored item. Expect the PlaybackInfo POST on Skylan and media Range requests on the configured HTTPS remote origin. Confirm status 206 for byte ranges when the remote supports them. Keep URL query strings confidential when collecting evidence.
3. Seek, stop and reopen at the saved position. Select an available text track and verify direct remote WebVTT delivery and rendering. Check the local start, progress and stop requests, item identity and resume state.
4. Request a lower quality that requires transcoding or an alternate track the browser cannot select natively. Expect an explicit error or client incompatibility without a central stream or FFmpeg fallback. Verify a normal local item and existing Proxy and Protected Direct items still play.
5. Repeat with a local account lacking library access, and after revoking the test remote token. Verify the unauthorized local client receives no token. Reopen an authorized session to exercise reauthentication.

Follow the [deployment and rollback checklist](TESTING_AND_DEPLOYMENT.md). Reuse the existing RemoteAdaptive mirrors and sidecars. Keep the opt-in disabled until testing is complete. To roll back, disable it, revoke the remote device session if a token was issued, and restore the previous DLL and configuration backup as needed. No remote plugin or remote server configuration change is required by this implementation.

## Automated verification

The Release build completed with zero warnings and errors. All 294 tests passed, including the 281-test regression baseline with the login diagnostic assertion updated to require credential redaction. ConfigCheck, configuration page lint, the redirect fixture and Git whitespace validation passed. The official isolated Jellyfin 12.4.0 runtime was also exercised against a synthetic HTTPS remote fixture.
