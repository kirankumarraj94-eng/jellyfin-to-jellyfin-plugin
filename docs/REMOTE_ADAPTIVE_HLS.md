# RemoteAdaptive HLS for Jellyfin Web

RemoteAdaptive prefers the existing authenticated Direct Play path. If the remote server supplies an eligible video HLS plan and the additional HLS option is enabled, the local Jellyfin server can return a player-facing redirect to the stock remote transcoder. The remote Jellyfin server serves every playlist and media byte. The central plugin never opens the authenticated master URL itself.

Enable **Allow remote access token delivery to web clients** and **Enable remote HLS playback for Jellyfin Web** for a single source using an authorized, dedicated non-admin account. Both options default off. The remote server must already permit the Web origin's HLS requests. The Web client and the local Jellyfin server API must share an origin and the local Jellyfin server normally requires effective HTTPS, including when TLS terminates at a trusted reverse proxy. Direct LAN HTTP has a separate per-instance opt-in and network requirements below. The existing RemoteAdaptive STRM placeholders remain inert and native fallback stays blocked.

## Playback and lifecycle

1. The established local identity, visibility and playback checks run before the plugin calls remote PlaybackInfo. The device profile, bitrate, audio and subtitle choices, and start position are sent upstream. The authenticated remote identity is verified through `/Users/Me`. A failed or incompatible response produces an error.
2. The plugin accepts a negotiated original-file video HLS plan for the requested item. The plan must use the stock relative master route and the issued account token, media source, remote session and connector device ID. Absolute, foreign, traversing and mismatched inputs are rejected. The validated relative path is joined to the configured HTTPS origin, including its base path. The plugin does not reconstruct codec or bitrate decisions.
3. Stock Web prefixes `TranscodingUrl` with its API origin. The plugin supplies a genuinely relative local URL and flags the source as HLS transcode, even when remote FFmpeg just remuxes. This retains stock MIME selection, hls.js loading and local transcode reporting. PlaybackInfo also sets a random HttpOnly, same-site, route-scoped cookie. Neither the local URL nor the cookie carries a Jellyfin account token.
4. The browser requests the local master URL. The controller requires the cookie and rechecks the local item, user and current mapping and opt-ins. It sends an empty HTTP 307 with private no-store and no-referrer headers. The destination goes only in Location. hls.js uses the final remote response URL to resolve relative variants; the remote stock main playlist generator appends the query to init and media fragment URLs.
5. The local reporting session ID is independent of the remote encoding ID. Native local start, progress and stop are preserved. After the native stop action runs, even if it returns a non-success result, the owning user can retire its redirect and the plugin issues an authenticated DELETE for the matching remote device/session pair. Unclaimed redirects expire after two minutes, active entries after eight hours, and the plugin caps concurrent entries at 128. Remote idle cleanup is the fallback when a browser disappears, an encoding-stop request fails, or the plugin restarts.

## Cloudflare Tunnel and Jellyfin trusted proxies

1. Keep the public the local Jellyfin server URL HTTPS. Configure the tunnel service to reach Jellyfin over a private HTTP connection, for example `http://jellyfin:8096` on an isolated container network.
2. In Jellyfin **Dashboard → Networking → Known proxies**, enter the IP of the immediate HTTP peer as Jellyfin sees it. For colocated connector and Jellyfin processes that may be `127.0.0.1`. For separate containers it is usually the connector's private container IP, or the immediate reverse proxy or NAT peer if present. Use a stable address. Save and restart Jellyfin. The corresponding setting is `KnownProxies` in `network.xml`, for example `<KnownProxies><string>172.20.0.5</string></KnownProxies>`. Substitute the verified peer address.
3. The trusted ingress must set or sanitize `X-Forwarded-Proto: https` for public HTTPS requests and preserve the public host. If another proxy sits between the tunnel and Jellyfin, configure that proxy to forward the effective public protocol from its trusted upstream. Restrict direct network access to Jellyfin's HTTP origin port, including access from untrusted containers. Limit Known proxies to your own forwarding hops. Cloudflare's public edge ranges do not identify the local connector peer.
4. Jellyfin's forwarded-headers middleware processes the trusted scheme before MVC. The plugin uses only `Request.IsHttps` for both issuance and redemption and always issues a Secure cookie. A missing or ignored forwarded scheme leaves HLS unavailable. The plugin does not read `X-Forwarded-Proto` or `CF-Visitor` itself.

## Optional trusted LAN HTTP

For a source with RemoteAdaptive HLS already enabled, turn on **Allow remote HLS over trusted LAN HTTP** (`AllowRemoteHlsOnTrustedLanHttp`) and set **Trusted LAN HTTP client subnets** (`TrustedLanHttpSubnets`) to the smallest private IPv4 CIDRs required. The HTTP setting defaults off and an empty subnet list grants no access. For `http://192.168.50.10:8096`, use the actual CIDR for that listener and the approved clients, for example `192.168.50.0/24` if that is the isolated client subnet.

The plugin captures the original TCP peer before Jellyfin processes forwarding headers. LAN issuance and redemption require an unchanged peer, a literal private IPv4 authority, and no forwarding headers. The peer and authority must share an approved client CIDR. Jellyfin's configured proxy IPs and CIDRs are excluded. Hostname-based Known proxies entries fail closed for LAN HTTP. HTTPS continues to use Jellyfin's effective HTTPS scheme.

Leave **Trusted LAN HTTP origins** empty for direct listeners and host networking when the browser URL matches the listener address and port. For Docker bridge port publishing that preserves the client IP, configure each exact browser origin, including its published port, for example `http://192.168.50.10:8096`. Bind the published port to that LAN address. An approved origin can differ from the container listener only when Jellyfin can identify the receiving interface subnet and the original TCP peer is outside it. A request's Host value only selects an approved origin. The TCP peer must independently pass all client and ingress checks.

At the Docker host, restrict the published port to approved clients arriving from the trusted LAN interface. Enforce this before DNAT or in the host firewall path that filters Docker-published connections. Check the effective firewall rules from both approved and unapproved networks. Keep public port forwarding, tunnel ingress, other containers, reverse proxies and gateways outside the approved client CIDRs. A header-free intermediary with an approved source address is indistinguishable from an approved client. Rootless port publishing, hairpin NAT and other source-rewriting paths can present a gateway or bridge address as the peer. Those paths fail closed and require HTTPS if source-preserving publishing is unavailable. The same applies when the original listener or its interface network cannot be identified.

HTTP authentication traffic and session cookies are unencrypted. Use this opt-in only on an isolated LAN where operators accept interception and impersonation risk. The setting keeps the existing route scope, HttpOnly, SameSite Strict, ownership and expiry checks. HTTP cookies cannot carry the Secure attribute.

An HTTP redirect cookie is deliberately missing Secure so browsers can send it on that HTTP origin. It remains HttpOnly, SameSite Strict, scoped to its individual redirect path, and expires after at most 15 minutes. The server binds the session to the issuing peer and host/port and rechecks authorization on redemption. A TLS-issued cookie cannot redeem over HTTP. HTTP exposes local credentials, cookies and the authenticated redirect Location to network observers or on-path tampering. The remote token can be reused directly even after the local cookie expires. Use HTTPS whenever possible and revoke the dedicated remote device token after suspected exposure.

The remote master, variant, init and segment URLs still use HTTPS. The media server must allow the actual LAN HTTP page origin in its existing CORS policy. This option adds no media relay, transcoding on the local Jellyfin server, or change to the remote server.

## Mirror collision and cleanup behavior

Duplicate mirror warnings summarize renamed folders and skipped file claims in addition to the bounded per-path warnings. A collision can make the inventory incomplete, so stale deletion is skipped for that run. Cleanup also aborts on inaccessible enumeration and rechecks links before deleting. These changes apply within the mapped mirror root and do not change library selection or deduplicate across libraries.

## Stop actions and track behavior

Jellyfin 12.4's `Playstate.ReportPlaybackStopped` binds body argument `playbackStopInfo` and ordinarily returns 204. `HlsSegment.StopEncodingProcess` binds required query arguments `deviceId` and `playSessionId` and ordinarily returns 204. The plugin captures the authenticated owner and reporting ID before the native action, then performs remote cleanup independently of its result or exception. Authentication or model binding can still reject a request before the action filter is reached. The reporting body also has to match the stored local item. The caller's local device ID is never used for the remote DELETE.

External subtitles are not projected for HLS. They use a separate authenticated delivery path and a timing/rendering contract with the encoded stream that this redirect path does not verify. Negotiated remote burn-in travels in the video itself. Alternate audio is selected through a fresh remote plan. It is not an audio rendition switch inside the current playlist.

## Compatibility

| Path | Scope |
| --- | --- |
| Existing web Direct Play | Preferred when the remote source and browser are compatible. |
| Jellyfin Web 12.4 Chromium HLS redirect | Unmodified stock Web passed with an isolated stock Jellyfin 12.4 remote. Existing remote CORS compatibility is still required. |
| Remote encoding and remux | A real Jellyfin 12.4 server transcoded generated MPEG-4/AAC media to fMP4 HLS with FFmpeg. Chromium decoded it in stock Web after the plugin redirect. Remux was not separately exercised. |
| Seeking and bitrate | The real remote honored the bitrate cap in its negotiated plan. Chromium decoded and sought beyond 9 seconds in stock Web after the redirect. Mid-playback quality changes remain unverified. |
| Audio and subtitles | Stock Web switched to the second audio track, negotiated a new remote HLS session, and requested cleanup of the old one. A requested subtitle requires a remote burn-in plan. The 12.4 API applies track indexes only when the request identifies the matching remote media source. For explicit choices, the plugin binds that field to the verified remote item mapping and checks the returned audio index. Jellyfin Web requests new PlaybackInfo when switching audio during transcoding. Each returned HLS plan has its own local and remote session IDs. External HLS subtitle delivery, audio-only HLS and live TV are outside this implementation. |
| Safari | Native HLS redirect, cookies, CORS and seek behavior remain unverified. See the production matrix below for Android Chrome and native Jellyfin clients. |
| Reporting | Native local session endpoints are preserved. Stock Web emitted native start, progress and stop reports and a stop-encoding request on audio switch. Tracearr interpretation remains unverified. |
| Other modes | Proxy, Protected Direct and native local playback retain their paths. |

## Security and rollback

The reusable remote token becomes visible in the 307 Location and in remote HLS requests. It retains account-wide permissions. Keep browser network exports and query strings private. The plugin avoids logging the token or authenticated media URL. Remote access logging and browser developer tools are separate trust surfaces. A configured remote origin and its stock manifests must be trusted; the local Jellyfin server does not inspect, rewrite or proxy manifests or fragments. Browser CORS enforcement remains in effect.

Disabling HLS prevents new redirects and leaves Direct Play available. Disabling the token opt-in prevents issuing new authenticated media URLs. Revoke the dedicated remote device session if an already issued token needs to stop working. Restore the prior DLL and backed-up configuration to roll back the plugin. Follow [testing and deployment](TESTING_AND_DEPLOYMENT.md) and the [web network verification procedure](REMOTE_ADAPTIVE_WEB.md#browser-network-verification), adding checks for the single empty the local Jellyfin server 307, remote-only variants/init/segments, local stop reporting, and absence of central FFmpeg jobs.

Run `python3 tools/hls-browser-check.py /path/to/hls.min.js` with Python Playwright, Chromium, FFmpeg and hls.js 1.6.16. The test uses generated media, checks that Chromium actually decodes it, and asserts that fragments never hit the central fixture. It does not contact production.

[Jellyfin Web v12.4](https://github.com/jellyfin/jellyfin-web/tree/v12.4) · [Jellyfin Server v12.4](https://github.com/jellyfin/jellyfin/tree/v12.4)

## Verification results

The Release build completed with zero warnings and errors. All 313 tests passed, including the 307-test PR #5 baseline. The additional tests cover stop response preservation, concurrent cookie and cleanup isolation across local users and remote instances, expiry, and audio/codec option validation. ConfigCheck, configuration page lint, the redirect contract check, the Chromium HLS transport check and Git whitespace validation passed.

The original PR #5 isolated Jellyfin 12.4.0 smoke test loaded the Release DLL and negotiated against a controlled HTTPS remote. Chromium with hls.js 1.6.16 decoded the generated fMP4 after a cookie-authorized plugin 307. The remote received master, variant, init and media fragment requests, and the local Jellyfin server received no fragment requests. The fixture recorded the requested bitrate and start position, authenticated remote cleanup on local stop, denial of the redirect without its cookie, and preservation of native local reporting and local HTTP Range playback. Chromium's standard loopback-network permission was granted for the loopback fixture. Its CORS enforcement remained enabled.

## Stock remote encoder and production gate

The hardening run used two disposable Jellyfin 12.4.0 servers, FFmpeg 7.1.5 and an 18-second generated movie with two synthetic audio tracks. With the real master URL supplied to hls.js 1.6.16 as a diagnostic, Chromium sent Origin, received CORS headers, decoded the variant and authenticated fMP4 init and segments, and sought to 9 seconds. The selected remote audio index was 2. Local playback start, progress and stop returned 204, the stopped cookie could no longer redeem its redirect, and the remote removed its transcode output. Native local Range playback remained available.

The original missing-Origin trace came from Playwright request interception. Its `page.route()` injector stayed registered after delivering the synthetic document, placing browser traffic on Chromium's DevTools interception path. In a matched Chromium 156.0.8078.79 comparison, passive XHR and Fetch both sent Origin after each of 301, 302, 303, 307 and 308. Keeping a route registered caused both APIs to omit it and fail CORS, even when the intercepted document was merely passed through. Removing the route after navigation restored Origin. This held with both no-referrer and strict-origin policies. Chromium's normal CORS loader generates the header when a redirect turns the request cross-origin. DevTools' interceptor separately replays the redirect and suppresses Origin as a client-supplied header modification, relying on network-layer recomputation. In the intercepted fixture that assumption did not hold. This evidence isolates the harness-specific failure and does not identify a stock Web or hls.js defect.

Stock Web itself was tested with no request routing, no header rewriting and no CORS flags. Its existing relative `TranscodingUrl` selected the HLS transcode path. The same-origin cookie-authorized 307 redirected to the stock remote, and normal Chromium redirect handling supplied Origin. The remote then provided its own CORS headers. The master, variants, fMP4 initialization and media segments were fetched directly from the remote. None were fetched from the local Jellyfin server. Chromium decoded, sought, and switched tracks through the stock UI. Web sent an ActiveEncodings request for the replaced session and a native playback stop for the final session. The remote logged removal of both transcode outputs. The existing 307 and no-referrer behavior were retained.

An absolute `TranscodingUrl` is prefixed by the Web API client, as documented earlier. The experimental external `Path` route can fetch HLS directly but marks the source as Direct Play, altering reporting and client track behavior. It is excluded from this release. The plugin configuration page exposes settings only and does not install a Web player extension. No redirect variant or plugin-supplied player code is needed for the validated path.

[Chromium 156 CORS loader](https://chromium.googlesource.com/chromium/src/+/refs/tags/156.0.8078.79/services/network/cors/cors_url_loader.cc) · [Chromium 156 DevTools interceptor](https://chromium.googlesource.com/chromium/src/+/refs/tags/156.0.8078.79/content/browser/devtools/devtools_url_loader_interceptor.cc)

The isolated local server accepted HTTPS forwarded by its configured immediate proxy and issued a Secure/HttpOnly cookie. Plain HTTP and a forwarded HTTPS header sent by an untrusted peer returned 422. Browser redemption also requires the effective HTTPS scheme. Previously issued cookies returned 404 after disabling the source or removing the viewer's library access. This checks Jellyfin's proxy middleware, rather than a live Cloudflare tunnel.

To repeat the API-level browser diagnostic against an isolated local Jellyfin server over HTTPS and a loopback HTTPS real remote, set `J2J_FIXTURE_AUTH` to the disposable local Authorization header value. Map a generated movie with at least two audio tracks and run `python3 tools/hls-real-runtime-check.py https://127.0.0.1:18444 <local-item-id> /path/to/hls.min.js`. Add `--direct-diagnostic` to separate remote encoder behavior from redirect CORS behavior. Browser fixture permissions are limited to the loopback test origin.

For the full release gate, include the stock Web assets when starting the isolated local server. Set `J2J_WEB_FIXTURE_PASSWORD` to the disposable local user's password and, if needed, set `J2J_WEB_FIXTURE_USER` to its username. Run `python3 tools/hls-stock-web-check.py https://127.0.0.1:18444 <local-item-id> https://localhost:18443`. Use a mapped generated movie with two audio tracks, automatic selection of the first, and enough duration to seek to 9 seconds. The runner logs in, opens the item in stock Web, plays it, seeks, switches tracks, and waits for native stop reporting. The local and remote servers are both loopback fixtures.

The production opt-ins remain off by default. Verify the intended browser and origin through your ingress before enabling HLS. The automated browser fixture covers desktop Chromium. It does not cover Safari, native mobile clients, Tracearr, external HLS subtitles, remux, or live or audio-only HLS.

## Separate local library mapping

Create or select a separate local Jellyfin **Movies** library. In the existing JellyfinToJellyfin mapping, choose the remote movie library and set its target to that local library. Run the existing instance sync and standard library scan in the intended environment. This uses the normal mapping and sidecar path and introduces no language classification or cross-library deduplication.

### LAN HTTP verification

The LAN follow-up passed 333 tests, including the existing 313-test baseline. The Release build completed with zero warnings and errors. ConfigCheck, page lint, the redirect contract and Chromium transport fixture passed. An isolated Jellyfin 12.4.0 server accepted an opted-in private IPv4 client over its direct HTTP listener, issued a route-scoped HttpOnly/SameSite Strict cookie, and returned an empty 307 to a real HTTPS Jellyfin remote. The remote returned its master and CORS header for the LAN origin. Disabled HTTP, spoofed forwarding, a mismatched host, missing cookies and stopped-cookie replay were rejected. Trusted-forwarded HTTPS and native local Range playback still passed. This follow-up did not exercise the production LAN, Cloudflare Tunnel, or full stock-Web decoding from a LAN HTTP page.

## PR #6 production acceptance

The operator verified playback on Jellyfin 12.4.0 in a standard rootful Docker bridge deployment. The published port preserved the original LAN client IP. Local HTTP used the trusted LAN opt-in and public HTTPS used a tunnel. These are production observations for source commit `fb41458ac5f32f2347577bdd3cf5f8998fe4110e`.

| Client | Trusted LAN HTTP | Public HTTPS |
| --- | --- | --- |
| Desktop browser | Pass | Pass |
| Android Chrome | Pass | Pass |
| Jellyfin Android TV | Pass | Pass |
| Official Jellyfin Android app | Fail — Source error | Fail — Source error |

The operator reported HTTP 200 from PlaybackInfo on both connections and a route-scoped HttpOnly, SameSite Strict LAN HTTP session cookie with an approximately 15-minute expiry. The official Android app source error is a known limitation on both connections. Its cause and alternate app player settings were not established. Android Chrome is a separately validated client. The matrix records observed playback on the tested setup. It does not establish codec, player setting or device coverage beyond those observations.

The production build passed 348 tests and ConfigCheck with zero build warnings or errors. The operator-built deployed DLL had SHA-256 `55f34d2862eacb8bad5dacf43bd69a4d58600ea21cd2b7350e7972aeb57bea35`.

### Isolated verification

PR #6 also passed 348 tests, Release build, ConfigCheck, page lint, configuration UI and redirect contract checks in development. Stock Jellyfin 12.4 Web in Chromium verified remote-only HTTPS HLS decoding, seeking, audio switching, remote encoder cleanup, local playback reporting and native local Range playback. The native LAN HTTP fixture verified PlaybackInfo, cookie issuance, redirect and remote CORS, plus rejection of spoofed forwarding, untrusted HTTP and stopped-cookie replay.

A separate rootless Docker published-port probe saw the bridge gateway as the TCP peer. That topology fails closed. The source-preserving rootful Docker playback result came from production observation. The automated suite did not reproduce that published-port browser path.

### Remaining production release checks

- **Firewall isolation.** From outside the approved LAN, confirm the published HTTP port is unreachable, including through public ingress and reverse proxies. Retain explicit origins and CIDRs, source-preserving port publishing, and the network isolation described above.
- **Session cleanup.** Confirm playback stop and audio switching clean up the correct remote encoder session. Verify stopped LAN grants cannot be replayed and expire as configured. The isolated tests cover cleanup and stopped-cookie replay.
- **Native local playback.** Smoke-test a locally stored movie on the deployed server, including seeking and stopping. The isolated runtime passed native PlaybackInfo and Range playback.
- **Remote media delivery.** Confirm the browser retrieves playlists, initialization files and media segments from the remote server, that the local Jellyfin server returns an empty redirect, and that local logs show no media relay or local FFmpeg for the mapped item. Record the result without authenticated URLs or network exports containing tokens. The isolated HTTPS browser verified remote-only HLS.

The supplied production report establishes playback for the passing clients. It does not include separate results for the four checks above. Record those results before merge approval. Leave trusted LAN HTTP off wherever its network boundary cannot be established.
