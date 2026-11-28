# RemoteAdaptive HLS for Jellyfin Web

RemoteAdaptive prefers the existing authenticated Direct Play path. If the remote server supplies an eligible video HLS plan and the additional HLS option is enabled, Skylan can return a player-facing redirect to the stock remote transcoder. The remote Jellyfin server serves every playlist and media byte. The central plugin never opens the authenticated master URL itself.

Enable **Allow remote account token delivery to web clients** and **Allow experimental remote HLS for Jellyfin Web** for a single source using an authorized, dedicated non-admin account. Both options default off. The remote server must already permit the Web origin's HLS requests. The Web client and Skylan API must share an origin and Skylan must see HTTPS, except for isolated loopback fixtures. The existing RemoteAdaptive STRM placeholders remain inert and native fallback stays blocked.

## Playback and lifecycle

1. The established local identity, visibility and playback checks run before the plugin calls remote PlaybackInfo. The device profile, bitrate, audio and subtitle choices, and start position are sent upstream. The authenticated remote identity is verified through `/Users/Me`. A failed or incompatible response produces an error.
2. The plugin accepts a negotiated original-file video HLS plan for the requested item. The plan must use the stock relative master route and the issued account token, media source, remote session and connector device ID. Absolute, foreign, traversing and mismatched inputs are rejected. The validated relative path is joined to the configured HTTPS origin, including its base path. The plugin does not reconstruct codec or bitrate decisions.
3. Stock Web prefixes `TranscodingUrl` with its API origin. The plugin supplies a genuinely relative local URL and flags the source as HLS transcode, even when remote FFmpeg just remuxes. This retains stock MIME selection, hls.js loading and local transcode reporting. PlaybackInfo also sets a random HttpOnly, same-site, route-scoped cookie. Neither the local URL nor the cookie carries a Jellyfin account token.
4. The browser requests the local master URL. The controller requires the cookie and rechecks the local item, user and current mapping and opt-ins. It sends an empty HTTP 307 with private no-store and no-referrer headers. The destination goes only in Location. hls.js uses the final remote response URL to resolve relative variants; the remote stock main playlist generator appends the query to init and media fragment URLs.
5. The local reporting session ID is independent of the remote encoding ID. Native local start, progress and stop are preserved. On a native stop or a Web stop-encoding call, the owning user can retire its redirect and the plugin issues an authenticated DELETE for the matching remote device/session pair. Unclaimed redirects expire after two minutes, active entries after eight hours, and the plugin caps concurrent entries at 128. Remote idle cleanup is the fallback when a browser disappears, an encoding-stop request fails, or the plugin restarts.

## Compatibility

| Path | Scope |
| --- | --- |
| Existing web Direct Play | Preferred when the remote source and browser are compatible. |
| Jellyfin Web 12.4 Chromium HLS | Video HLS redirect transport and fMP4 playback tested with Chromium and hls.js 1.6.16. The isolated plugin test uses a controlled HTTPS remote fixture. |
| Remote encoding and remux | Eligible stock HLS plans preserve encoder/stream-copy and bitrate settings. The fixture validates negotiation and transport, not a real remote encoder. |
| Seeking and bitrate | The remote receives StartTimeTicks and the bitrate request during negotiation. Stock VOD HLS uses the complete timeline and Web applies the start position in the player. Changes requiring a different encoding plan renegotiate. Full stock Web UI behavior for repeated seeks and quality changes requires device validation. |
| Audio and subtitles | Video HLS preserves negotiated audio selection. A requested subtitle requires a remote burn-in plan. External HLS subtitle delivery, audio-only HLS and live TV are outside this implementation. |
| Safari and mobile | Native HLS redirect, cookies, CORS and seek behavior need device validation. The browser fixture does not establish their compatibility. |
| Reporting | Native local session endpoints are preserved. Tracearr interpretation and the full Jellyfin Web UI remain separate checks. |
| Other modes | Proxy, Protected Direct and native local playback retain their paths. |

## Security and rollback

The reusable remote token becomes visible in the 307 Location and in remote HLS requests. It retains account-wide permissions. Keep browser network exports and query strings private. The plugin avoids logging the token or authenticated media URL. Remote access logging and browser developer tools are separate trust surfaces. A configured remote origin and its stock manifests must be trusted; Skylan does not inspect, rewrite or proxy manifests or fragments. Browser CORS enforcement remains in effect.

Disabling HLS prevents new redirects and leaves Direct Play available. Disabling the token opt-in prevents issuing new authenticated media URLs. Revoke the dedicated remote device session if an already issued token needs to stop working. Restore the prior DLL and backed-up configuration to roll back the plugin. Follow [testing and deployment](TESTING_AND_DEPLOYMENT.md) and the [web network verification procedure](REMOTE_ADAPTIVE_WEB.md#browser-network-verification), adding checks for the single empty Skylan 307, remote-only variants/init/segments, local stop reporting, and absence of central FFmpeg jobs.

Run `python3 tools/hls-browser-check.py /path/to/hls.min.js` with Python Playwright, Chromium, FFmpeg and hls.js 1.6.16. The test uses generated media, checks that Chromium actually decodes it, and asserts that fragments never hit the central fixture. It does not contact production.

[Jellyfin Web v12.4](https://github.com/jellyfin/jellyfin-web/tree/v12.4) · [Jellyfin Server v12.4](https://github.com/jellyfin/jellyfin/tree/v12.4)

## Verification results

The Release build completed with zero warnings and errors. All 307 tests passed, including the 294-test baseline. ConfigCheck, configuration page lint, the redirect contract check, the Chromium HLS transport check and Git whitespace validation passed.

A separate isolated Jellyfin 12.4.0 smoke test loaded the Release DLL and negotiated against a controlled HTTPS remote. Chromium with hls.js 1.6.16 decoded the generated fMP4 after a cookie-authorized plugin 307. The remote received master, variant, init and media fragment requests, and Skylan received no fragment requests. The fixture recorded the requested bitrate and start position, authenticated remote cleanup on local stop, denial of the redirect without its cookie, and preservation of native local reporting and local HTTP Range playback. Chromium's standard loopback-network permission was granted for the loopback fixture. Its CORS enforcement remained enabled.
