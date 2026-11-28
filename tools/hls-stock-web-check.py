"""Exercise unmodified Jellyfin Web against two disposable Jellyfin 12.4 servers."""
import argparse
import os
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import sync_playwright

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("origin", help="HTTPS origin serving the stock Web UI")
parser.add_argument("item", help="Local mapped item ID for the generated two-track video")
parser.add_argument("remote", help="Expected HTTPS remote media origin")
args = parser.parse_args()
origin = args.origin.rstrip("/")
remote = args.remote.rstrip("/")
for address in (origin, remote):
    parsed = urlsplit(address)
    assert parsed.scheme == "https" and parsed.hostname in {"127.0.0.1", "::1", "localhost"}

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path="/usr/bin/chromium",
        args=["--no-sandbox", "--autoplay-policy=no-user-gesture-required"])
    context = browser.new_context(ignore_https_errors=True)
    cdp = browser.new_browser_cdp_session()
    context_id, = cdp.send("Target.getBrowserContexts")["browserContextIds"]
    for permission in ("local-network-access", "loopback-network"):
        cdp.send("Browser.setPermission", {"permission": {"name": permission}, "setting": "granted",
                 "origin": origin, "browserContextId": context_id})
    page = context.new_page()
    responses = []
    page.on("response", lambda response: responses.append(response))
    # Observe traffic without Playwright routing or CDP Fetch request interception.
    page.goto(origin + "/web/", wait_until="domcontentloaded")
    if not page.locator("#txtManualName").is_visible():
        manual = page.get_by_text("Manual Login", exact=True)
        if manual.count():
            manual.first.click()
    page.locator("#txtManualName").fill(os.environ.get("J2J_WEB_FIXTURE_USER", "testadmin"), timeout=12000)
    page.locator("#txtManualPassword").fill(os.environ["J2J_WEB_FIXTURE_PASSWORD"])
    with page.expect_response(lambda response: "/users/authenticatebyname" in response.url.lower()) as login:
        page.locator("#txtManualPassword").press("Enter")
    assert login.value.ok
    page.locator("#txtManualName").wait_for(state="hidden", timeout=12000)
    page.goto(origin + "/web/#/details?id=" + args.item, wait_until="domcontentloaded")
    page.locator(".btnPlayOrResume:visible, .btnPlay:visible, .btnReplay:visible").first.click(timeout=15000)
    page.wait_for_function("document.querySelector('video')?.currentTime > 1", timeout=25000)
    page.evaluate("document.querySelector('video').currentTime = 9")
    page.wait_for_function("document.querySelector('video')?.currentTime > 9.15", timeout=15000)

    page.mouse.move(320, 260)
    page.locator(".btnAudio:visible").click(timeout=8000)
    with page.expect_response(lambda response: "/playbackinfo" in response.url.lower()
                              and response.request.method == "POST" and response.ok) as switched:
        page.locator(".actionSheetMenuItem[data-id='2']").click()
    assert switched.value.request.post_data_json.get("AudioStreamIndex") == 2
    page.wait_for_function("document.querySelector('video')?.currentTime > 9.2", timeout=20000)
    page.wait_for_timeout(750)
    with page.expect_response(lambda response: response.url.lower().startswith(origin.lower() + "/sessions/playing/stopped")
                              and response.status == 204, timeout=15000):
        page.evaluate("""document.dispatchEvent(new KeyboardEvent('keydown',
            {key: 'MediaStop', bubbles: true, cancelable: true}))""")
        page.wait_for_timeout(500)
        if page.locator("video").count() and page.evaluate("!document.querySelector('video').paused"):
            page.go_back(wait_until="commit")

    successful = [response for response in responses if 200 <= response.status < 400]
    assert any(response.status == 307 and response.url.startswith(origin + "/JellyfinToJellyfin/remote-hls/")
               for response in successful)
    assert any(response.url.lower().startswith(origin.lower() + "/sessions/playing/progress") for response in successful)
    assert any(response.url.lower().startswith(origin.lower() + "/videos/activeencodings") for response in successful)
    masters = [response for response in successful
               if response.url.startswith(remote + "/") and urlsplit(response.url).path.endswith("/master.m3u8")]
    assert len({parse_qs(urlsplit(response.url).query)["PlaySessionId"][0] for response in masters}) >= 2
    assert any(parse_qs(urlsplit(response.url).query).get("AudioStreamIndex") == ["2"] for response in masters)
    assert all(response.request.all_headers().get("origin") == origin for response in masters)

    hls = [response for response in successful if "/hls1/" in urlsplit(response.url).path]
    assert hls and all(response.url.startswith(remote + "/") for response in hls)
    assert any(urlsplit(response.url).path.endswith("/-1.mp4") for response in hls)
    assert any(not urlsplit(response.url).path.endswith("/-1.mp4") for response in hls)
    assert any(response.url.startswith(remote + "/") and urlsplit(response.url).path.endswith("/main.m3u8")
               for response in successful)
    assert not any(response.url.startswith(origin + "/") and "/stream" in urlsplit(response.url).path
                   and urlsplit(response.url).path.startswith(("/Videos/", "/Audio/"))
                   for response in successful)
    print("Stock Web played, sought, switched audio and stopped using remote-only HLS. Native reports and stop requests passed.")
    browser.close()
