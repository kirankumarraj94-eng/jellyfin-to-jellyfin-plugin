# Public release checklist — Jellyfin to Jellyfin 0.3.2.0

Status: **release candidate**, not published. Based on the community fork of [Lowitle/jellyfin-to-jellyfin-plugin](https://github.com/Lowitle/jellyfin-to-jellyfin-plugin); preserve upstream attribution. The plugin GUID is unchanged, so this is an alternative feed for the same plugin, **not** a second co-installable plugin.

## Confirmed by operator (29 November 2026)

- Local Jellyfin 12.4 loads PR #7 DLL; remote source is a separate Jellyfin server accessed as a non-administrator.
- Release build: 0 warnings, 0 errors; 351/351 tests passed; ConfigCheck passed.
- Chrome desktop, official Android Integrated player, Moonfin Android, official Android TV, Moonfin Android TV all play mirrored media on public HTTPS and local HTTP.
- Android Integrated-player log: `Negotiated transport=android-remote-hls; sourceCount=1; action=GetPostedPlaybackInfo`.
- Operator confirms track switching. Explicit seek outcome is not yet recorded.
- Remote transcoder lifecycle is not verified, and this has been explicitly accepted as out of scope because the destination administrator cannot administer the remote server. **Do not claim remote cleanup works.**

## Security boundary and candid limitations

- RemoteAdaptive on Android works by returning a *genuine remote Jellyfin HLS URL* for `Jellyfin for Android` devices, rather than sending progressive video bytes in an HTTP source (which Android 2.7.3 forces into an HLS parser).
- Android mode only activates with `RemoteAdaptive`, `EnableRemoteHls`, `AllowRemoteAccountTokenDelivery`, and an appropriately negotiated/validated HLS source. No local media-byte proxy is added.
- **A remote account access token is embedded in the HLS playback URL.** The client and its logging/network environment can see or retain it. Media-client user identities do **not** become independent remote Jellyfin account identities. Enable only on trusted clients and origins; HTTPS protects transit, but not client compromise or token disclosure. Public logs must redact access tokens, cookies, credentials and the query portion of media URLs.
- HTTP on a trusted LAN is supported but transports bearer credentials without TLS; warn users clearly rather than promising end-to-end secrecy.
- A remote transcoder may keep running after a local stop until the remote server's own idle timeout. No remote administrative or remote-stop guarantee is provided.
- Test rollback, configured permissions, and *at least one seek* if practical before final publication. Check that the plugin does not log full URLs containing credentials.
- Review original upstream license, attribution and bundled dependencies; do not claim endorsement or official Jellyfin affiliation.

## Publish in safe order

1. Add `assets/jellyfin-to-jellyfin-logo.png` (the user-supplied logo) to the PR branch; the README and manifest URL expect this path. Confirm the image loads in the branch preview, then after merge on `main`.
2. Run `git diff --check`, `node tools/page-lint.js`, and the Release build/test/ConfigCheck suite in a clean .NET SDK 10 container. Verify `<Version>0.3.2.0</Version>` is still the declared project version.
3. Review the PR diff and permissions. Merge PR #7 to `main` only after review. Verify `main` has the logo, workflow, updated owner and docs.
4. **Create tag `v0.3.2.0` from merged `main`**, never from an older commit. Tag push triggers `.github/workflows/release.yml`, which tests, packages DLL into `jellyfin-to-jellyfin-plugin_0.3.2.0.zip`, computes actual archive MD5 and publishes a GitHub release.
5. Confirm that the workflow's manifest update commit landed on `main` and that `versions[0]` has version `0.3.2.0`, `targetAbi` matching the tested Jellyfin API, a valid GitHub Release `sourceUrl`, and the actual 32-hex MD5 `checksum`. It is intentionally impossible to precompute a reliable checksum before the release ZIP exists.
6. Confirm both the GitHub release ZIP and logo URL are anonymously retrievable, and Jellyfin Catalog can see the entry using `https://raw.githubusercontent.com/kirankumarraj94-eng/jellyfin-to-jellyfin-plugin/main/manifest.json`.
7. Rollout to a fresh test server before inviting public users. Document source-side RemoteAdaptive opt-ins and bearer-token delivery trade-offs prominently.

## Rollback

Keep the original plugin DLL and instance configuration. Restore the original DLL and config with Jellyfin stopped, then restart. Do not change mirror layout or instance IDs during the upgrade. Source server transcoder behavior is outside this rollback.
