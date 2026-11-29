# Testing and deployment

## Developer checks

Run from the repository root with the .NET 10 SDK and Node.js.

```sh
dotnet restore JellyfinToJellyfin.sln
dotnet build JellyfinToJellyfin.sln -c Release --no-restore
dotnet test JellyfinToJellyfin.sln -c Release --no-build
dotnet run --project tools/ConfigCheck/ConfigCheck.csproj -c Release
node tools/page-lint.js
git diff --check
```

With SDK 10.0.404, the clean base passed 237 tests. This branch passed 260 tests with zero failures and skips. Restore, the Release build, ConfigCheck, the configuration page lint and the Git whitespace check passed. The Release build emitted zero warnings and errors.

The Release assembly is `JellyfinToJellyfin/bin/Release/net9.0/JellyfinToJellyfin.dll`.

## Legacy mirrors

Back up the plugin configuration and generated mirror tree. Keep the same instance ID and library paths when changing modes. Run a successful source sync to repair missing sidecars and replace old STRM URLs, then rescan the affected Jellyfin libraries. Check for stale mirrors left after failed or partial syncs and devices with cached playback URLs. Missing or invalid mappings are blocked by PlaybackInfo. Regenerated RemoteAdaptive STRMs carry an inert URL even when the sidecar is missing. Switching back to Proxy or Direct requires another successful sync and rescan to restore the appropriate STRM URLs.

## Future isolated-host and client testing

- Confirm the actual server version in Jellyfin and the LinuxServer.io image tag separately. Test plugin loading and MVC interception on the same version in a disposable container with copies of configuration and mirror files.
- Check merged local and mirrored movies and TV, library visibility, playback policy restrictions, and independent mappings for two sources. Verify local, Proxy and Direct playback, existing reporting and normal unrelated endpoints.
- With its playback opt-ins disabled, expect Remote Adaptive playback to fail explicitly. Confirm static GET/HEAD and Range, native HLS master/variant/segment, download, subtitles and legacy mirror paths cannot cause bulk relay. Monitor local Jellyfin ingress and egress and active FFmpeg processes.
- Once scoped delivery exists, exercise Jellyfin Web, mobile, Android TV and any other deployed clients over both LAN and Cloudflare Tunnel. Verify the player uses the remote host for original media, remux, audio/video transcodes, HLS and subtitles. Check origin/CORS, auth expiry, seeking, quality switches, track switches, pauses, disconnects, retries, concurrent users and remote transcoder cleanup. Inspect responses and logs for reusable secrets. Confirm local Jellyfin and Tracearr attribute session events correctly.

## Later installation and rollback

Use an approved release artifact built for the verified host. The current branch is suitable for isolated validation of fail-closed behavior. Keep production instances on the existing mode until the client and scoped-delivery checklist passes.

1. Record the running image digest, plugin version and volume paths. Back up the Jellyfin config volume, affected mirror trees and current plugin DLL. Pause scheduled mirror sync during the change.
2. Stop the Jellyfin container. Replace the plugin DLL in the configured plugin directory under the mounted `/config` volume. Preserve ownership and permissions, then start the existing container. Check startup logs, Dashboard plugin loading, native playback and the existing modes before running a manual mirror sync. Resume scheduled sync after verification.
3. To roll back, stop the container and restore the backed-up DLL, plugin configuration and mirror files as a set. Start the original image, rescan affected libraries, verify local and remote regressions, and resume scheduled sync.

## Stock-server follow-up

Run `node tools/redirect-contract-check.mjs` for the loopback HTTP proof. It uses synthetic credentials and covers redirect, Range and relative playlist URL behavior without a Jellyfin host. See [Stock remote delivery](STOCK_REMOTE_DELIVERY.md) for version-specific findings and remaining client checks.

## RemoteAdaptive web Direct Play

The experimental per-source opt-in, browser network procedure, credential exposure trade-off and rollback are in [RemoteAdaptive web Direct Play](REMOTE_ADAPTIVE_WEB.md).

## RemoteAdaptive HLS

See the [HLS compatibility matrix, production observations and remaining release checks](REMOTE_ADAPTIVE_HLS.md#pr-6-production-acceptance). Leave the separate HLS opt-in disabled until an isolated browser confirms the remote origin already permits its requests.

## Playback settings page

Run `python3 tools/config-mode-check.py` from the repository root with Python Playwright and Chromium installed. It exercises the embedded page with an in-memory configuration API. It verifies the public mode labels, per-instance section visibility, legacy Proxy defaults, and preservation of inactive settings after switching modes and saving.
