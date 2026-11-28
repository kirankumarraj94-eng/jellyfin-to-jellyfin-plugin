"""Exercise Chromium and stock Web's hls.js version against two loopback origins."""
import argparse
import http.server
import pathlib
import subprocess
import tempfile
import threading
import urllib.parse

from playwright.sync_api import sync_playwright

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("hls_js", type=pathlib.Path, help="hls.min.js from hls.js 1.6.16")
args = parser.parse_args()
player = args.hls_js.read_bytes()
with tempfile.TemporaryDirectory() as directory:
    assets = pathlib.Path(directory)
    subprocess.run([
        "ffmpeg", "-v", "error", "-f", "lavfi", "-i", "color=blue:size=160x90:rate=24",
        "-t", "4", "-c:v", "libx264", "-g", "24", "-sc_threshold", "0",
        "-f", "hls", "-hls_time", "1", "-hls_segment_type", "fmp4", str(assets / "main.m3u8")
    ], check=True)
    seen = []

    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def send(self, status, data=b"", **headers):
            self.send_response(status)
            for key, value in headers.items():
                self.send_header(key.replace("_", "-"), value)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def do_GET(self):
            url = urllib.parse.urlsplit(self.path)
            seen.append((self.server.role, url.path, self.headers.get("Cookie")))
            if self.server.role == "central":
                if url.path == "/":
                    self.send(200, b"""<!doctype html><body>WAIT<video muted></video>
<script src="/hls.js"></script><script>
const video=document.querySelector('video'), hls=new Hls({xhrSetup(x){x.withCredentials=false;}});
hls.loadSource('/redirect'); hls.attachMedia(video);
hls.on(Hls.Events.MANIFEST_PARSED,()=>video.play());
video.addEventListener('timeupdate',()=>{if(video.currentTime>0)document.body.dataset.result='PASS';});
hls.on(Hls.Events.ERROR,(_,e)=>{if(e.fatal) document.body.dataset.result='FAIL:'+e.details;});
</script>""", Content_Type="text/html", Set_Cookie="fixture=proof; Path=/redirect; HttpOnly; SameSite=Strict")
                elif url.path == "/hls.js":
                    self.send(200, player, Content_Type="application/javascript")
                elif url.path == "/redirect" and self.headers.get("Cookie") == "fixture=proof":
                    self.send(307, Location=remote_origin + "/master.m3u8?ApiKey=fixture",
                              Cache_Control="no-store", Referrer_Policy="no-referrer")
                else:
                    self.send(403)
                return

            if urllib.parse.parse_qs(url.query).get("ApiKey") != ["fixture"] or self.headers.get("Cookie"):
                self.send(403)
                return
            cors = {"Access_Control_Allow_Origin": "*"}
            path = url.path.removeprefix("/")
            if path == "master.m3u8":
                self.send(200, b'#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=200000,CODECS="avc1.64000a"\nmain.m3u8?ApiKey=fixture\n',
                          Content_Type="application/vnd.apple.mpegurl", **cors)
            elif path == "main.m3u8":
                playlist = (assets / path).read_text().replace('init.mp4"', 'init.mp4?ApiKey=fixture"')
                self.send(200, playlist.replace(".m4s", ".m4s?ApiKey=fixture").encode(),
                          Content_Type="application/vnd.apple.mpegurl", **cors)
            elif path in {"init.mp4", "main0.m4s", "main1.m4s", "main2.m4s", "main3.m4s"}:
                self.send(200, (assets / path).read_bytes(), Content_Type="video/mp4", **cors)
            else:
                self.send(404)

    with http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler) as remote, \
         http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler) as central:
        remote.role, central.role = "remote", "central"
        remote_origin = f"http://127.0.0.1:{remote.server_port}"
        for server in (remote, central):
            threading.Thread(target=server.serve_forever, daemon=True).start()
        with sync_playwright() as playwright:
            browser = playwright.chromium.launch(executable_path="/usr/bin/chromium",
                args=["--no-sandbox", "--autoplay-policy=no-user-gesture-required"])
            page = browser.new_page()
            page.goto(f"http://127.0.0.1:{central.server_port}/")
            page.wait_for_function("document.body.dataset.result", timeout=15000)
            assert page.locator("body").get_attribute("data-result") == "PASS", seen
            browser.close()
        assert {"master.m3u8", "main.m3u8", "init.mp4", "main0.m4s"} <= {
            path.removeprefix("/") for role, path, _ in seen if role == "remote"
        }, seen
        assert {path for role, path, _ in seen if role == "central"} <= {"/", "/hls.js", "/redirect", "/favicon.ico"}, seen
        print("Chromium decoded HLS after a cookie-authorized 307. Manifest, variant, init and segments stayed remote.")
