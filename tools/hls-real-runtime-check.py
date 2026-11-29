"""Check two disposable Jellyfin 12.4 instances with an authorized, generated video."""
import argparse
import os
import pathlib
import urllib.parse

from playwright.sync_api import sync_playwright

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("origin", help="Loopback HTTPS local server fixture")
parser.add_argument("item", help="Local ID of a mapped test movie")
parser.add_argument("hls_js", type=pathlib.Path)
parser.add_argument("--direct-diagnostic", action="store_true",
                    help="Start hls.js at the verified remote URL to isolate redirect CORS failures")
args = parser.parse_args()

def is_loopback_https(value):
    url = urllib.parse.urlsplit(value)
    return url.scheme == "https" and url.hostname in {"127.0.0.1", "localhost", "::1"}

assert is_loopback_https(args.origin), "Use disposable loopback instances only."
origin = args.origin.rstrip("/")
headers = {"Authorization": os.environ["J2J_FIXTURE_AUTH"]}
profile = {
    "Name": "Chromium fixture",
    "MaxStreamingBitrate": 900000,
    "TranscodingProfiles": [{
        "Container": "mp4", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
        "Protocol": "hls", "Context": "Streaming", "MaxAudioChannels": "2", "MinSegments": 1
    }]
}

def field(item, name):
    return item.get(name) if name in item else item[name[0].upper() + name[1:]]

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path="/usr/bin/chromium",
        args=["--no-sandbox", "--autoplay-policy=no-user-gesture-required"])
    context = browser.new_context(ignore_https_errors=True)
    cdp = browser.new_browser_cdp_session()
    context_id, = cdp.send("Target.getBrowserContexts")["browserContextIds"]
    for permission in ("local-network-access", "loopback-network"):
        cdp.send("Browser.setPermission", {"permission": {"name": permission}, "setting": "granted",
                "origin": origin, "browserContextId": context_id})
    playback = context.request.post(f"{origin}/Items/{args.item}/PlaybackInfo", headers=headers,
        data={"DeviceProfile": profile, "MaxStreamingBitrate": 600000,
              "StartTimeTicks": 10000000, "AudioStreamIndex": 2})
    assert playback.status == 200, playback.status
    payload = playback.json()
    session_id = field(payload, "playSessionId")
    source = field(payload, "mediaSources")[0]
    assert field(source, "defaultAudioStreamIndex") == 2
    route = field(source, "transcodingUrl")
    assert route.startswith("/JellyfinToJellyfin/remote-hls/")
    anonymous = playwright.request.new_context(ignore_https_errors=True)
    try:
        assert anonymous.get(origin + route, max_redirects=0).status == 404
    finally:
        anonymous.dispose()

    probe = context.request.get(origin + route, max_redirects=0)
    assert probe.status == 307 and not probe.body()
    remote = probe.headers["location"]
    assert is_loopback_https(remote), "The fixture redirected outside loopback HTTPS."
    assert urllib.parse.parse_qs(urllib.parse.urlsplit(remote).query).get("AudioStreamIndex") == ["2"]
    manifest = context.request.get(remote, headers={"Origin": origin}, max_redirects=0)
    assert manifest.ok and "#EXTM3U" in manifest.text()
    assert manifest.headers.get("access-control-allow-origin") in {"*", origin}

    page = context.new_page()
    # A real response keeps Chromium on its normal redirect path. Playwright routing
    # can suppress the Origin header on a redirected cross-origin request.
    media_paths = []
    page.on("request", lambda request: media_paths.append(request.url.split("?")[0]))
    page.goto(origin + "/System/Info/Public")
    page.evaluate("""() => {
        const video = document.createElement('video');
        video.muted = true;
        document.body.replaceChildren(video);
    }""")
    page.add_script_tag(content=args.hls_js.read_text())
    page.evaluate("""url => {
        const video = document.querySelector('video');
        const hls = new Hls({startPosition: 1});
        hls.loadSource(url); hls.attachMedia(video);
        hls.on(Hls.Events.MANIFEST_PARSED, () => video.play());
        hls.on(Hls.Events.ERROR, (_, event) => {
            if (event.fatal) document.body.dataset.result = 'HLS error: ' + event.details;
        });
        video.addEventListener('timeupdate', () => {
            if (video.currentTime > 1.1) document.body.dataset.result = 'played';
        });
    }""", remote if args.direct_diagnostic else origin + route)
    page.wait_for_function("document.body.dataset.result", timeout=15000)
    assert page.locator("body").get_attribute("data-result") == "played", page.locator("body").get_attribute("data-result")
    assert not any(path.startswith(origin + "/Videos/") for path in media_paths)
    assert any("/hls1/" in path for path in media_paths), media_paths
    page.evaluate("document.querySelector('video').currentTime = 9")
    page.wait_for_function("document.querySelector('video').currentTime >= 9.1", timeout=15000)
    for action in ("Playing", "Playing/Progress", "Playing/Stopped"):
        result = context.request.post(f"{origin}/Sessions/{action}", headers=headers,
            data={"ItemId": args.item, "MediaSourceId": args.item, "PlaySessionId": session_id,
                  "PlayMethod": "Transcode", "PositionTicks": 91000000})
        assert result.status == 204, (action, result.status)
    assert context.request.get(origin + route, max_redirects=0).status == 404
    print("Decoded and sought real Jellyfin HLS, preserved native session events and rejected stopped-cookie replay.")
    browser.close()
