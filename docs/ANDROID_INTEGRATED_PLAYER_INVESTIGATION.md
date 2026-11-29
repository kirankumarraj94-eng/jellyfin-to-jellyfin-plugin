# Official Android Integrated-player compatibility investigation

Status: **working release candidate**, confirmed by the operator on Jellyfin Android 2.7.3 Integrated player over public HTTPS and trusted LAN HTTP (29 November 2026). The implementation is in PR #7 and is not yet a tagged release. The original investigation began from main commit `a4149249b655559695508620eabf4167685be0a4`.

## Confirmed compatibility resolution

Jellyfin Android 2.7.3's `QueueManager.createVideoMediaSource` forces `MimeTypes.APPLICATION_M3U8` for `MediaProtocol.HTTP` Direct Play. The old plugin supplied a progressive MP4/MKV stream, leading to `Input does not start with the #EXTM3U header`. PR #7, guarded by `RemoteAdaptive`, `EnableRemoteHls` and `AllowRemoteAccountTokenDelivery`, instead selects a validated **actual remote HLS playlist** for device profile name `Jellyfin for Android`, with no local media-byte relay. Real-device server log: `Negotiated transport=android-remote-hls; sourceCount=1; action=GetPostedPlaybackInfo`.

Validated by operator: Chrome desktop, official Android Integrated player, Moonfin Android, official Android TV and Moonfin Android TV on public HTTPS and local HTTP; track switching also works. 351/351 automated tests passed before release version bump. Seeking is not explicitly verified. Remote transcoder cleanup is not controlled or verified because source Jellyfin is not administered by the operator; it was explicitly scoped out as a release blocker. **Do not claim automatic remote cleanup.** This transport delivers a bearer account token in the remote playlist URL: only opt in for trusted clients; do not publish raw player logs, full media URLs, or credentials. See `PUBLIC_RELEASE_0.3.2.0.md`.


## Production observations (operator-reported)

- Jellyfin Web: working over public HTTPS and trusted LAN HTTP.
- Android Chrome: working over both.
- Official Jellyfin Android app: **Web player works over both**, Integrated player fails with "Source error" over both.
- Moonfin ExoPlayer: working on Android phone and Android TV over both.
- Jellyfin Android TV: working on both.
- RemoteAdaptive: original `.strm` contains an inert local URL, the plugin intercepts PlaybackInfo and advertises remote Direct Play or remote HLS. Local media relay fallback is intentionally blocked.
- These results do **not** prove that all clients use the same playback method or that Integrated player reached a media endpoint.

## Strong upstream lead; not confirmed for this installation

The upstream Jellyfin Android issue [#2264](https://github.com/jellyfin/jellyfin-android/issues/2264) documents `.strm` "Source error" on the Integrated player for versions 2.7.0–2.7.3 after the Media3 migration. It reports that a `Protocol: Http`, `SupportsDirectPlay: true` source is treated as HLS even when `Path` is actually a progressive stream. It reports PlaybackInfo 200 with no subsequent media request. **The issue is not evidence that our plugin has the same root cause.** Verify against the user's actual client version and sanitized PlaybackInfo.

Potential differentiators: native player builds its own URL, uses `Protocol: Http` as a hint for HLS, does not carry browser cookies into its Media3 data source, does not preserve 307 redirects or remote auth query, or supplies a different DeviceProfile/audio/subtitle plan. Do not choose a fix without a decisive request/exception trace.

## Fast triage: one movie, one device

1. Record exact official Android app version, integrated player selection, and one already-working test item. Do not copy credentials, tokens, or complete media URL query strings.
2. On the same device/account, play once with Web player (control), then Integrated player (failure). Capture Android `adb logcat` filtered to `ExoPlayer|Media3|PlaybackException|HttpDataSource|PlayerViewModel|Jellyfin` and the corresponding local Jellyfin API endpoint/status log (no authorization headers, token query, cookies).
3. Compare sanitized PlaybackInfo fields: `Protocol`, `Path` scheme/host/path only, `Container`, `SupportsDirectPlay`, `SupportsDirectStream`, `SupportsTranscoding`, `TranscodingUrl` path only, `RequiredHttpHeaders` presence (not values), source ID presence, MIME and stream indexes. Check whether the Integrated player performs any follow-on GET at all.
4. Distinguish:
   - **No GET after PlaybackInfo** → media-source selection / URI / MIME construction.
   - **GET to inert local `adaptive-unavailable` or fallback path** → native URI reconstruction; block remains correct, fix compatible source selection without relaying.
   - **GET `/remote-hls/.../master.m3u8` with 401/404/422** → cookie/identity/transport mismatch; do not weaken redirect grants.
   - **GET reaches remote, then 4xx/5xx** → redirect/auth/CORS/remote session.
   - **Remote segments arrive, then decode error** → Media3 extractor/codec/playlist.
5. Check upstream Android client implementations around `QueueManager.createVideoMediaSource`, `MediaProtocol.HTTP`, `MimeTypes.APPLICATION_M3U8`, `Media3`, and the app version corresponding to issue #2264. If the bug is client-side, propose an upstream Android PR or a safe plugin-only alternative; do not misrepresent server-side changes as sufficient.

## Fix acceptance criteria

- Same item plays via official Integrated player over public HTTPS **and** trusted LAN HTTP.
- Stock Jellyfin Web, Android Chrome, Moonfin ExoPlayer and Jellyfin Android TV regressions pass.
- Remote original-file/HLS bytes go directly to the client; no local FFmpeg, local video relay, anonymous proxy or weakened account-token/cookie checks.
- Normal local media playback, seek, stop; remote HLS seek, audio selection, stop/encoder cleanup; per-user permission controls intact.
- Distinguish app version/format support from the plugin's capabilities.
- Isolated Jellyfin 12.4 tests and, if code changed, plugin Release build, unit tests, ConfigCheck, UI lint, browser regression.
- No production credentials or remote contact in automated fixtures. Keep PR draft until real Integrated-player evidence and acceptance pass.

## Release policy

No automatic deployment or merge; retain the working `main` production branch. This investigation can be closed without plugin changes if the root cause requires an upstream Android client fix.
