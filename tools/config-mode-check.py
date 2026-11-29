"""Exercise the embedded configuration page with a disposable API stub."""
from pathlib import Path

from playwright.sync_api import sync_playwright

html = Path("JellyfinToJellyfin/Configuration/configPage.html").read_text()
stub = """<script>
    var config = {
        Instances: [{
            Id: 'existing',
            PlaybackMode: 'Proxy',
            RequireProxyLink: true,
            DirectMediaUrlTemplate: 'https://media.example.com/{itemId}',
            ProtectDirectBandwidth: true,
            AllowRemoteAccountTokenDelivery: true,
            EnableRemoteHls: true,
            AllowRemoteHlsOnTrustedLanHttp: true,
            TrustedLanHttpSubnets: '192.168.50.0/24',
            TrustedLanHttpOrigins: 'http://192.168.50.10:8096'
        }, {Id: 'legacy'}]
    };
    var lastSaved;
    var ApiClient = {
        getUrl: path => path,
        getJSON: url => Promise.resolve(url.endsWith('/config') ? config : []),
        ajax: options => {
            lastSaved = JSON.parse(options.data);
            return Promise.resolve(lastSaved);
        }
    };
</script>"""

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(executable_path="/usr/bin/chromium", args=["--no-sandbox"])
    page = browser.new_page()
    page.set_content(stub + html)
    card = page.locator('[data-instance-id="existing"]')
    legacy = page.locator('[data-instance-id="legacy"]')
    select = card.locator('[data-field="PlaybackMode"]')

    def section(mode):
        return card.locator(f'[data-playback-mode="{mode}"]')

    def visible_mode(mode):
        assert select.input_value() == mode
        assert section(mode).is_visible()
        assert card.locator('[data-playback-mode]:visible').count() == 1

    visible_mode("Proxy")
    assert legacy.locator('[data-field="PlaybackMode"]').input_value() == "Proxy"
    assert "Proxy (server relay)" in select.inner_text()
    assert "Direct URL (advanced)" in select.inner_text()
    assert "Remote Adaptive (Direct Play + HLS)" in select.inner_text()

    select.select_option("Direct")
    visible_mode("Direct")
    assert section("Direct").get_by_text("Prevent local media relay for Direct URL playback").is_visible()
    template = card.locator('[data-field="DirectMediaUrlTemplate"]')
    template.fill("https://media.example.com/authorized/{itemId}")
    card.locator('[data-field="ProtectDirectBandwidth"]').uncheck()
    select.select_option("RemoteAdaptive")
    visible_mode("RemoteAdaptive")
    assert section("RemoteAdaptive").get_by_text("Allow remote access token delivery to web clients").is_visible()
    assert legacy.locator('[data-playback-mode="Proxy"]').is_visible()

    lan = card.locator('[data-field="AllowRemoteHlsOnTrustedLanHttp"]')
    origins = card.locator('[data-field="TrustedLanHttpOrigins"]')
    assert origins.is_visible()
    lan.uncheck()
    assert not origins.is_visible()
    lan.check()
    assert origins.is_visible()
    assert origins.input_value() == "http://192.168.50.10:8096"

    select.select_option("Proxy")
    visible_mode("Proxy")
    page.get_by_role("button", name="Save", exact=True).click()
    page.wait_for_function("window.lastSaved !== undefined")
    saved = page.evaluate("lastSaved.Instances")
    assert saved[0]["PlaybackMode"] == "Proxy"
    assert saved[0]["DirectMediaUrlTemplate"] == "https://media.example.com/authorized/{itemId}"
    assert saved[0]["ProtectDirectBandwidth"] is False
    assert saved[0]["TrustedLanHttpSubnets"] == "192.168.50.0/24"
    assert saved[0]["TrustedLanHttpOrigins"] == "http://192.168.50.10:8096"
    for key in ("RequireProxyLink", "AllowRemoteAccountTokenDelivery", "EnableRemoteHls",
                "AllowRemoteHlsOnTrustedLanHttp"):
        assert saved[0][key] is True
    assert saved[1]["PlaybackMode"] == "Proxy"
    assert saved[1]["RequireProxyLink"] is False
    assert saved[1]["AllowRemoteAccountTokenDelivery"] is False

    select.select_option("Direct")
    visible_mode("Direct")
    assert template.input_value() == "https://media.example.com/authorized/{itemId}"
    assert not card.locator('[data-field="ProtectDirectBandwidth"]').is_checked()
    select.select_option("RemoteAdaptive")
    visible_mode("RemoteAdaptive")
    assert card.locator('[data-field="EnableRemoteHls"]').is_checked()
    print("Configuration mode visibility, legacy defaults, public labels, and hidden-value persistence passed.")
    browser.close()
