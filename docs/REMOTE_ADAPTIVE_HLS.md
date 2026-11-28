# RemoteAdaptive HLS for Jellyfin Web

RemoteAdaptive prefers the existing authenticated Direct Play path. If the remote server supplies an eligible video HLS plan and the additional HLS option is enabled, Skylan can return a player-facing redirect to the stock remote transcoder. The remote Jellyfin server serves every playlist and media byte. The central plugin never opens the authenticated master URL itself.

Enable **Allow remote account token delivery to web clients** and **Allow experimental remote HLS for Jellyfin Web** for a single source using an authorized, dedicated non-admin account. Both options default off. The remote server must already permit the Web origin's HLS requests. The Web client and Skylan API must share an origin and Skylan must see HTTPS, including when TLS terminates at a trusted reverse proxy. The existing RemoteAdaptive STRM placeholders remain inert and native fallback stays blocked.

## Playback and lifecycle

1. The established local identity, visibility and playback checks run before the plugin calls remote PlaybackInfo. The device profile, bitrate, audio and subtitle choices, and start position are sent upstream. The authenticated remote identity is verified through `/Users/Me`. A failed or incompatible response produces an error.
2. The plugin accepts a negotiated original-file video HLS plan for the requested item. The plan must use the stock relative master route and the issued account token, media source, remote session and connector device ID. Absolute, foreign, traversing and mismatched inputs are rejected. The validated relative path is joined to the configured HTTPS origin, including its base path. The plugin does not reconstruct codec or bitrate decisions.
3. Stock Web prefixes `TranscodingUrl` with its API origin. The plugin supplies a genuinely relative local URL and flags the source as HLS transcode, even when remote FFmpeg just remuxes. This retains stock MIME selection, hls.js loading and local transcode reporting. PlaybackInfo also sets a random HttpOnly, same-site, route-scoped cookie. Neither the local URL nor the cookie carries a Jellyfin account token.
4. The browser requests the local master URL. The controller requires the cookie and rechecks the local item, user and current mapping and opt-ins. It sends an empty HTTP 307 with private no-store and no-referrer headers. The destination goes only in Location. hls.js uses the final remote response URL to resolve relative variants; the remote stock main playlist generator appends the query to init and media fragment URLs.
5. The local reporting session ID is independent of the remote encoding ID. Native local start, progress and stop are preserved. After the native stop action runs, even if it returns a non-success result, the owning user can retire its redirect and the plugin issues an authenticated DELETE for the matching remote device/session pair. Unclaimed redirects expire after two minutes, active entries after eight hours, and the plugin caps concurrent entries at 128. Remote idle cleanup is the fallback when a browser disappears, an encoding-stop request fails, or the plugin restarts.

## Cloudflare Tunnel and Jellyfin trusted proxies

1. Keep the public Skylan URL HTTPS. Configure the tunnel service to reach Jellyfin over a private HTTP connection, for example `http://jellyfin:8096` on an isolated container network.
2. In Jellyfin **Dashboard → Networking → Known proxies**, enter the IP of the immediate HTTP peer as Jellyfin sees it. For colocated connector and Jellyfin processes that may be `127.0.0.1`. For separate containers it is usually the connector's private container IP, or the immediate reverse proxy or NAT peer if present. Use a stable address. Save and restart Jellyfin. The corresponding setting is `KnownProxies` in `network.xml`, for example `<KnownProxies><string>172.20.0.5</string></KnownProxies>`. Substitute the verified peer address.
3. The trusted ingress must set or sanitize `X-Forwarded-Proto: https` for public HTTPS requests and preserve the public host. If another proxy sits between the tunnel and Jellyfin, configure that proxy to forward the effective public protocol from its trusted upstream. Restrict direct network access to Jellyfin's HTTP origin port, including access from untrusted containers. Limit Known proxies to your own forwarding hops. Cloudflare's public edge ranges do not identify the local connector peer.
4. Jellyfin's forwarded-headers middleware processes the trusted scheme before MVC. The plugin uses only `Request.IsHttps` for both issuance and redemption and always issues a Secure cookie. A missing or ignored forwarded scheme leaves HLS unavailable. The plugin does not read `X-Forwarded-Proto` or `CF-Visitor` itself.

## Stop actions and track behavior

Jellyfin 12.4's `Playstate.ReportPlaybackStopped` binds body argument `playbackStopInfo` and ordinarily returns 204. `HlsSegment.StopEncodingProcess` binds required query arguments `deviceId` and `playSessionId` and ordinarily returns 204. The plugin captures the authenticated owner and reporting ID before the native action, then performs remote cleanup independently of its result or exception. Authentication or model binding can still reject a request before the action filter is reached. The reporting body also has to match the stored local item. The caller's local device ID is never used for the remote DELETE.

External subtitles are not projected for HLS. They use a separate authenticated delivery path and a timing/rendering contract with the encoded stream that this redirect path does not verify. Negotiated remote burn-in travels in the video itself. Alternate audio is selected through a fresh remote plan. It is not an audio rendition switch inside the current playlist.

## Compatibility

| Path | Scope |
| --- | --- |
| Existing web Direct Play | Preferred when the remote source and browser are compatible. |
| Jellyfin Web 12.4 Chromium HLS redirect | Passed with the synthetic remote that supplied CORS headers on every response. A stock Jellyfin 12.4 remote hit the redirect CORS blocker below. Keep HLS disabled in production pending a passing test on the intended origin. |
| Remote encoding and remux | A real Jellyfin 12.4 server transcoded generated MPEG-4/AAC media to fMP4 HLS with FFmpeg. Chromium decoded it in the direct-URL diagnostic. Remux was not separately exercised. |
| Seeking and bitrate | The real remote honored the bitrate cap in its negotiated plan. Chromium started at 1 second and sought beyond 9 seconds in the direct-URL diagnostic. Full stock Web UI seeks and quality changes remain unverified. |
| Audio and subtitles | Video HLS preserves negotiated audio selection. A requested subtitle requires a remote burn-in plan. The 12.4 API applies track indexes only when the request identifies the matching remote media source. For explicit choices, the plugin binds that field to the verified remote item mapping and checks the returned audio index. Jellyfin Web requests new PlaybackInfo when switching audio during transcoding. Each returned HLS plan has its own local and remote session IDs. External HLS subtitle delivery, audio-only HLS and live TV are outside this implementation. |
| Safari and mobile | Native HLS redirect, cookies, CORS and seek behavior need device validation. The browser fixture does not establish their compatibility. |
| Reporting | Native local session endpoints are preserved. Tracearr interpretation and the full Jellyfin Web UI remain separate checks. |
| Other modes | Proxy, Protected Direct and native local playback retain their paths. |

## Security and rollback

The reusable remote token becomes visible in the 307 Location and in remote HLS requests. It retains account-wide permissions. Keep browser network exports and query strings private. The plugin avoids logging the token or authenticated media URL. Remote access logging and browser developer tools are separate trust surfaces. A configured remote origin and its stock manifests must be trusted; Skylan does not inspect, rewrite or proxy manifests or fragments. Browser CORS enforcement remains in effect.

Disabling HLS prevents new redirects and leaves Direct Play available. Disabling the token opt-in prevents issuing new authenticated media URLs. Revoke the dedicated remote device session if an already issued token needs to stop working. Restore the prior DLL and backed-up configuration to roll back the plugin. Follow [testing and deployment](TESTING_AND_DEPLOYMENT.md) and the [web network verification procedure](REMOTE_ADAPTIVE_WEB.md#browser-network-verification), adding checks for the single empty Skylan 307, remote-only variants/init/segments, local stop reporting, and absence of central FFmpeg jobs.

Run `python3 tools/hls-browser-check.py /path/to/hls.min.js` with Python Playwright, Chromium, FFmpeg and hls.js 1.6.16. The test uses generated media, checks that Chromium actually decodes it, and asserts that fragments never hit the central fixture. It does not contact production.

[Jellyfin Web v12.4](https://github.com/jellyfin/jellyfin-web/tree/v12.4) · [Jellyfin Server v12.4](https://github.com/jellyfin/jellyfin/tree/v12.4)

## Verification results

The Release build completed with zero warnings and errors. All 313 tests passed, including the 307-test PR #5 baseline. The additional tests cover stop response preservation, concurrent cookie and cleanup isolation across local users and remote instances, expiry, and audio/codec option validation. ConfigCheck, configuration page lint, the redirect contract check, the Chromium HLS transport check and Git whitespace validation passed.

The original PR #5 isolated Jellyfin 12.4.0 smoke test loaded the Release DLL and negotiated against a controlled HTTPS remote. Chromium with hls.js 1.6.16 decoded the generated fMP4 after a cookie-authorized plugin 307. The remote received master, variant, init and media fragment requests, and Skylan received no fragment requests. The fixture recorded the requested bitrate and start position, authenticated remote cleanup on local stop, denial of the redirect without its cookie, and preservation of native local reporting and local HTTP Range playback. Chromium's standard loopback-network permission was granted for the loopback fixture. Its CORS enforcement remained enabled.

## Stock remote encoder and production gate

The hardening run used two disposable Jellyfin 12.4.0 servers, FFmpeg 7.1.5 and an 18-second generated movie with two synthetic audio tracks. With the real master URL supplied to hls.js 1.6.16 as a diagnostic, Chromium sent Origin, received CORS headers, decoded the variant and authenticated fMP4 init and segments, and sought to 9 seconds. The selected remote audio index was 2. Local playback start, progress and stop returned 204, the stopped cookie could no longer redeem its redirect, and the remote removed its transcode output. Native local Range playback remained available.

The same Chromium build omitted Origin when following the plugin's same-origin 307 to the stock remote. The remote returned HTTP 200 without Access-Control-Allow-Origin, and Chromium refused the manifest. This happened with both same-host/different-port and different-host loopback origins. The synthetic fixture had supplied CORS headers even in the absence of Origin, so its earlier success did not establish stock-remote compatibility. Keep the HLS opt-in off for production until a browser confirms the complete redirect chain on the actual origin. The plugin retains its no-referrer policy and performs no CORS bypass or media relay. Authenticated Direct Play remains the working option while this gate is unresolved.

The isolated Skylan accepted HTTPS forwarded by its configured immediate proxy and issued a Secure/HttpOnly cookie. Plain HTTP and a forwarded HTTPS header sent by an untrusted peer returned 422. Browser redemption also requires the effective HTTPS scheme. Previously issued cookies returned 404 after disabling the source or removing the viewer's library access. This checks Jellyfin's proxy middleware, rather than a live Cloudflare tunnel.

To repeat the browser test against an isolated HTTPS Skylan and a loopback HTTPS real remote, set `J2J_FIXTURE_AUTH` to the disposable local Authorization header value. Map a generated movie with at least two audio tracks and run `python3 tools/hls-real-runtime-check.py https://127.0.0.1:18444 <local-item-id> /path/to/hls.min.js`. Add `--direct-diagnostic` to separate remote encoder behavior from redirect CORS behavior. Browser fixture permissions are limited to the loopback test origin.

## World Cinema library mapping

Create or select a separate Jellyfin **Movies** library named **World Cinema**. In the existing JellyfinToJellyfin mapping, choose the JellyFinOfHUOC movie source and set its target to that local library. Run the existing instance sync and standard library scan in the intended environment. This uses the normal mapping and sidecar path and introduces no language classification or cross-library deduplication.
