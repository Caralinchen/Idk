"""Öffnet Bücher in der echten Jellyfin-Weboberfläche und prüft, dass dieser Reader erscheint."""
import json, os, sys, urllib.error, urllib.request
from playwright.sync_api import sync_playwright

URL = "http://localhost:8096"
os.makedirs("dist/bilder", exist_ok=True)

def call(path, body=None, token=None, method=None):
    auth = 'MediaBrowser Client="Test", Device="CI", DeviceId="ci2", Version="1"' + (f', Token="{token}"' if token else "")
    request = urllib.request.Request(f"{URL}/{path}", None if body is None else json.dumps(body).encode(), {"Authorization": auth, "Content-Type": "application/json"}, method=method)
    raw = urllib.request.urlopen(request).read()
    return json.loads(raw) if raw else None

# Gelesen wird mit einem Konto, das nicht herunterladen darf.
admin = call("Users/AuthenticateByName", {"Username": "test", "Pw": "test-nur-ci"})["AccessToken"]
reader_user = call("Users/New", {"Name": "leser", "Password": "leser-nur-ci"}, admin)
policy = {**reader_user["Policy"], "EnableContentDownloading": False}
post = urllib.request.Request(f"{URL}/Users/{reader_user['Id']}/Policy", json.dumps(policy).encode(), {"Authorization": f'MediaBrowser Token="{admin}"', "Content-Type": "application/json"})
urllib.request.urlopen(post)
login = call("Users/AuthenticateByName", {"Username": "leser", "Pw": "leser-nur-ci"})
assert login["User"]["Policy"]["EnableContentDownloading"] is False
assert not login["User"]["Policy"]["IsAdministrator"]
token, server = login["AccessToken"], login["ServerId"]
books = call(f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Book", token=token)["Items"]
try:
    urllib.request.urlopen(urllib.request.Request(f"{URL}/Items/{books[0]['Id']}/Download", headers={"Authorization": f'MediaBrowser Token="{token}"'}))
    sys.exit("Herunterladen ist trotzdem erlaubt")
except urllib.error.HTTPError as e:
    assert e.code == 403
wanted = {"Ein erfundenes Testbuch": "Testseite", "Erfundenes Moor": "Grüße", "erste nacht": "Archive of Our Own", "Heftreihe 001": None, "Moorkarte": None}

with sync_playwright() as p:
    page = p.chromium.launch().new_page(viewport={"width": 1100, "height": 800})
    log = []
    page.on("console", lambda m: log.append(m.text[:200]) if m.type in ("error", "warning") else None)
    # Wie ein Browser, der noch die alte config.json ohne diesen Reader gespeichert hat.
    old = json.loads(urllib.request.urlopen(f"{URL}/web/config.json").read())
    assert "buecherregalPlayer" in old["plugins"]
    old["plugins"].remove("buecherregalPlayer")
    page.route("**/web/config.json", lambda route: route.fulfill(json=old))
    page.goto(f"{URL}/web/")
    page.wait_for_selector("input[type=password]", state="attached", timeout=60000)
    if not page.locator("#txtManualName").is_visible():
        page.locator(".btnManual").click()
    page.fill("#txtManualName", "leser")
    page.fill("#txtManualPassword", "leser-nur-ci")
    page.keyboard.press("Enter")
    page.wait_for_function("location.hash.includes('home')", timeout=60000)
    page.wait_for_timeout(4000)
    try:
        for name, text in wanted.items():
            item = next(b["Id"] for b in books if b["Name"] == name)
            page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
            page.locator("#itemDetailPage:not(.hide) .itemName", has_text=name).first.wait_for(timeout=30000)
            page.wait_for_timeout(1000)
            page.locator("#itemDetailPage:not(.hide) .mainDetailButtons .btnPlay:visible").first.click(timeout=10000)
            page.wait_for_selector("#buecherregalReader", timeout=15000)
            reader = page.frame_locator("#buecherregalReader")
            if text:
                reader.frame_locator(".stage iframe").locator(f"text={text}").first.wait_for(timeout=20000)
            else:
                reader.locator(".stage img, .stage canvas").first.wait_for(timeout=20000)
                reader.locator('[aria-label="Weiterblättern"]').click()
                page.wait_for_timeout(800)
                assert reader.locator("output").inner_text() == "50 %"
            page.wait_for_timeout(500)
            page.screenshot(path=f"dist/bilder/{name}-reader.png")
            page.frame_locator("#buecherregalReader").locator('[aria-label="Buch schließen"]').click()
            page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
            assert f"id={item}" in page.url, page.url
            if text is None:
                # Weiterlesen an derselben Stelle, danach von vorn.
                for button, expected in ((".btnPlay", "50 %"), (".btnReplay", "0 %")):
                    page.reload()
                    page.locator("#itemDetailPage:not(.hide) .itemName", has_text=name).first.wait_for(timeout=30000)
                    page.wait_for_timeout(1500)
                    page.locator(f"#itemDetailPage:not(.hide) .mainDetailButtons {button}:visible").first.click(timeout=10000)
                    reader.locator(".stage img, .stage canvas").first.wait_for(timeout=20000)
                    page.wait_for_timeout(500)
                    assert reader.locator("output").inner_text() == expected, (button, reader.locator("output").inner_text())
                    reader.locator('[aria-label="Buch schließen"]').click()
                    page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
            print("Geöffnet und geschlossen:", name)
        # Versionsmenü wie bei Filmen
        item = next(b["Id"] for b in books if b["Name"] == "Mondweg")
        def details():
            page.evaluate("h => { location.hash = h; }", "#/home")
            page.wait_for_timeout(1500)
            page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
            page.locator("#itemDetailPage:not(.hide) .itemName", has_text="Mondweg").first.wait_for(timeout=30000)
            menu = page.locator("#itemDetailPage:not(.hide) .buecherVersionen select")
            menu.wait_for(timeout=10000)
            return menu
        def read(check):
            page.locator("#itemDetailPage:not(.hide) .mainDetailButtons .btnPlay:visible").first.click(timeout=10000)
            check(page.frame_locator("#buecherregalReader"))
            page.wait_for_timeout(1800)
            percent = page.frame_locator("#buecherregalReader").locator("output").inner_text()
            page.frame_locator("#buecherregalReader").locator('[aria-label="Buch schließen"]').click()
            page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
            return percent
        menu = details()
        assert menu.locator("option").all_inner_texts() == ["EPUB", "HTML", "PDF (ohne Cover)"], menu.locator("option").all_inner_texts()
        page.screenshot(path="dist/bilder/versionen.png")
        menu.select_option(label="PDF (ohne Cover)")
        def turn(reader):
            reader.locator(".stage canvas").wait_for(timeout=20000)
            reader.locator('[aria-label="Weiterblättern"]').click()
        assert read(turn) == "50 %"
        menu = details()
        assert menu.evaluate("s => s.selectedOptions[0].text") == "PDF (ohne Cover)"
        menu.select_option(label="HTML")
        percent = read(lambda reader: reader.frame_locator(".stage iframe").locator("text=Mondweg als HTML").first.wait_for(state="attached", timeout=20000))
        assert 40 <= int(percent.split()[0]) <= 60, percent
        page.reload()
        menu = details()
        assert menu.evaluate("s => s.selectedOptions[0].text") == "HTML"
        print("Versionen gewechselt")
        # Kasten mit den Tags bei EPUB, HTML und PDF
        for name, people in (("Mondweg", "Luna, Sol"), ("erste nacht", "Luna"), ("Sternweg", "Luna, Stella"), ("Moorkarte", None)):
            other = next(b["Id"] for b in books if b["Name"] == name)
            page.evaluate("h => { location.hash = h; }", f"#/details?id={other}&serverId={server}")
            page.locator("#itemDetailPage:not(.hide) .itemName", has_text=name).first.wait_for(timeout=30000)
            box = page.locator("#itemDetailPage:not(.hide) .buecherTags")
            if people is None:
                page.wait_for_timeout(3000)
                assert box.count() == 0
                continue
            box.first.wait_for(timeout=15000)
            rows = box.evaluate_all("b => Object.fromEntries(b.map(t => [t.dataset.angabe, t.querySelector('.detailsGroupItem > div').textContent]))")
            assert rows["Characters"] == people and rows["Stats"] == "Words: 1,234, Chapters: 1/1, Reading time: about 6 min", rows
            assert rows["Additional Tags"].startswith("Slow Burn, Hurt/Comfort, happy ending <3, Tom | Vol, Erfundener Tag Nummer 0, ") and rows["Additional Tags"].endswith("Nummer 11"), rows
            assert rows["Series"] == "Nachtreihe (Part 2)", rows
            if name != "Sternweg":
                linked = box.evaluate_all("b => b.filter(t => t.querySelector('a[href]')).map(t => t.dataset.angabe)")
                assert {"Language", "Series", "Collections", "Characters"} <= set(linked) and "Stats" not in linked, linked
            page.wait_for_timeout(1500)
            assert box.count() == len(rows)
            assert page.locator("#itemDetailPage:not(.hide) .itemDetailsGroup > .buecherTags").count() == len(rows)
            assert not page.locator("#itemDetailPage:not(.hide) .itemTags").is_visible()
            assert page.locator("#itemDetailPage:not(.hide) .itemDetailsGroup a[href*=genreId]", has_text="Fanfiction").is_visible()
            page.wait_for_timeout(500)
            page.screenshot(path=f"dist/bilder/tags-{name}.png", full_page=True)
            print("Kasten:", name)
        page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
        page.locator("#itemDetailPage:not(.hide) .buecherTags a", has_text="Slow Burn").first.click()
        page.wait_for_function("location.hash.includes('type=tag')")
        page.locator(".page:not(.hide) .card", has_text="erste nacht").first.wait_for(timeout=20000)
        print("Tag geöffnet")
        page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
        page.locator("#itemDetailPage:not(.hide) .buecherTags[data-angabe=Series] a").first.click()
        page.locator(".page:not(.hide) .card", has_text="erste nacht").first.wait_for(timeout=20000)
        page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
        page.locator("#itemDetailPage:not(.hide) .buecherTags a", has_text="Tom | Vol").first.click()
        page.wait_for_function("location.hash.includes('Vol')")
        page.locator(".page:not(.hide) .card", has_text="erste nacht").first.wait_for(timeout=20000)
        print("Serie geöffnet")
        # Bevorzugte Ansicht: über die echte Einstellungsseite speichern, dann im Reader prüfen
        boss = p.chromium.launch().new_page(viewport={"width": 1100, "height": 1000})
        boss.goto(f"{URL}/web/")
        boss.wait_for_selector("input[type=password]", state="attached", timeout=60000)
        if not boss.locator("#txtManualName").is_visible():
            boss.locator(".btnManual").click()
        boss.fill("#txtManualName", "test")
        boss.fill("#txtManualPassword", "test-nur-ci")
        boss.keyboard.press("Enter")
        boss.wait_for_function("location.hash.includes('home')", timeout=60000)
        boss.wait_for_timeout(3000)
        def prefer(**values):
            boss.evaluate("h => { location.hash = h; }", "#/home")
            boss.wait_for_timeout(1500)
            boss.evaluate("h => { location.hash = h; }", "#/configurationpage?name=" + config_page)
            boss.locator("#ReaderMode").wait_for(timeout=20000)
            boss.wait_for_timeout(1500)
            before = {k: boss.locator("#" + k).input_value() for k in ("ReaderMode", "ReaderTheme", "ReaderSize")}
            for key, value in values.items():
                boss.locator("#" + key).select_option(value)
            boss.locator("#BuecherregalForm button[type=submit]").click()
            boss.wait_for_timeout(2000)
            return before
        config_page = next(c["Name"] for c in call("web/ConfigurationPages", token=admin) if "cher" in c["Name"])
        def look(page=page):
            page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
            page.locator("#itemDetailPage:not(.hide) .itemName", has_text="Mondweg").first.wait_for(timeout=30000)
            page.wait_for_timeout(1500)
            page.locator("#itemDetailPage:not(.hide) .mainDetailButtons .btnPlay:visible").first.click(timeout=10000)
            reader = page.frame_locator("#buecherregalReader")
            reader.locator(".stage iframe").first.wait_for(state="attached", timeout=20000)
            page.wait_for_timeout(1000)
            reader.locator("button", has_text="Aa").click()
            pressed = reader.locator('.set [aria-pressed="true"]').all_inner_texts()
            return reader, pressed, reader.locator("p", has_text="Größe").inner_text()
        def leave(reader, page=page):
            page.keyboard.press("Escape")
            if page.locator("#buecherregalReader").count():
                reader.locator('[aria-label="Buch schließen"]').click(timeout=5000, force=True)
            page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        assert prefer(ReaderMode="scrollen", ReaderTheme="dunkel", ReaderSize="140") == {"ReaderMode": "blaettern", "ReaderTheme": "hell", "ReaderSize": "110"}
        reader, pressed, size = look()
        assert {"Dunkel", "Scrollen"} <= set(pressed) and "140" in size, (pressed, size)
        page.screenshot(path="dist/bilder/ansicht.png")
        # Am Gerät umgestellt, bleibt so, bis die Einstellung sich ändert.
        reader.locator("button", has_text="Sepia").click()
        leave(reader)
        reader, pressed, size = look()
        assert {"Sepia", "Scrollen"} <= set(pressed), pressed
        leave(reader)
        # Die eigene Wahl bleibt, auch wenn der Admin den Standard ändert.
        assert prefer(ReaderMode="blaettern")["ReaderTheme"] == "dunkel"
        reader, pressed, size = look()
        assert {"Sepia", "Scrollen"} <= set(pressed), pressed
        leave(reader)
        # Einstellungen eines Benutzers ohne Adminrechte
        page.evaluate("h => { location.hash = h; }", "#/mypreferencesmenu")
        page.locator(".buecherAnsicht a").click(timeout=20000)
        page.wait_for_timeout(1500)
        assert page.locator(".buecherAnsicht select[name=Theme]").input_value() == "sepia" and page.locator(".buecherAnsicht select[name=Mode]").input_value() == "scrollen"
        page.screenshot(path="dist/bilder/einstellungen.png")
        page.locator(".buecherAnsicht select[name=Theme]").select_option("dunkel")
        page.locator(".buecherAnsicht select[name=Size]").select_option("160")
        page.locator(".buecherAnsicht [role=status]", has_text="Gespeichert").wait_for(timeout=10000)
        page.wait_for_timeout(500)
        assert call("Buecher/Ansicht", token=token) == {"Mode": "scrollen", "Theme": "dunkel", "Size": 160, "Own": True}
        assert call("Buecher/Ansicht", token=admin)["Own"] is False
        print("Bevorzugte Ansicht übernommen")
        # Kommentare: Admin schreibt, Leser sieht sie, antwortet und darf Fremdes nicht ändern
        def fails(*args, **kw):
            try:
                call(*args, **kw)
            except urllib.error.HTTPError as e:
                return e.code
        path = f"Buecher/Kommentare/{item}"
        call(path, {"Text": "Tolles Buch <b>fett</b>"}, admin)
        call(path, {"Text": "Am Ende stirbt niemand", "Percent": 99, "Position": "x"}, admin)
        assert fails(path, {"Text": "   "}, admin) == 400 and fails(path, {"Text": "x" * 2001}, admin) == 400
        call(f"Buecher/Lesestand/{item}", {"Position": "0", "Percent": 1}, token, "PUT")
        page.evaluate("h => { location.hash = h; }", "#/home")
        page.wait_for_timeout(1500)
        page.evaluate("h => { location.hash = h; }", f"#/details?id={item}&serverId={server}")
        area = page.locator("#itemDetailPage:not(.hide) .buecherKommentare")
        area.locator(".buecherKommentar").first.wait_for(timeout=20000)
        assert "Tolles Buch <b>fett</b>" in area.inner_text() and "stirbt" not in area.inner_text(), area.inner_text()
        assert area.locator("button", has_text="Delete").count() == 0
        area.locator("button", has_text="From later").click()
        assert "Am Ende stirbt niemand" in area.inner_text()
        area.locator("textarea").first.fill("Finde ich auch")
        area.locator("button[type=submit]").click()
        area.locator(".buecherKommentar", has_text="Finde ich auch").wait_for(timeout=10000)
        mine = next(c for c in call(path, token=token) if c["Own"])
        other = next(c for c in call(path, token=token) if not c["Own"])
        assert fails(f"{path}/{other['Id']}", {"Text": "gefälscht"}, token, "PUT") == 403 and fails(f"{path}/{other['Id']}", None, token, "DELETE") == 403
        assert fails(f"{path}/{mine['Id']}", {"Text": "gefälscht"}, admin, "PUT") == 403
        area.locator("button", has_text="Edit").click()
        area.locator(".buecherKommentar textarea").fill("Finde ich auch, sehr sogar")
        area.locator("button", has_text="Save").click()
        area.locator(".buecherKommentar", has_text="sehr sogar").wait_for(timeout=10000)
        page.screenshot(path="dist/bilder/kommentare.png", full_page=True)
        page.locator("#itemDetailPage:not(.hide) .mainDetailButtons .btnPlay:visible").first.click(timeout=10000)
        reader = page.frame_locator("#buecherregalReader")
        reader.locator(".stage iframe").first.wait_for(state="attached", timeout=20000)
        page.wait_for_timeout(1500)
        reader.locator('[aria-label="Kommentare"]').click()
        reader.locator(".kommentar").first.wait_for(timeout=10000)
        assert reader.locator(".kommentar").count() == 3
        reader.locator(".sheet textarea").fill("Schöne Stelle")
        reader.locator(".sheet textarea").press("ArrowRight")
        reader.locator("button", has_text="Veröffentlichen").click()
        reader.locator(".kommentar", has_text="Schöne Stelle").wait_for(timeout=10000)
        made = next(c for c in call(path, token=admin) if c["Text"] == "Schöne Stelle")
        assert made["User"] == "leser" and made["Percent"] is not None and made["CanDelete"] and not made["Own"], made
        reader.locator(".kommentar", has_text="Schöne Stelle").locator("button", has_text="Zur Stelle").click()
        page.wait_for_timeout(1500)
        reader.locator(".stage iframe").first.wait_for(state="attached", timeout=20000)
        reader.locator('[aria-label="Kommentare"]').click()
        gone = reader.locator(".kommentar", has_text="Schöne Stelle").locator("button", has_text="Löschen")
        gone.click()
        reader.locator("button", has_text="Wirklich löschen?").click()
        page.wait_for_timeout(1500)
        assert len(call(path, token=admin)) == 3
        reader.locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        # Abschalten blendet nur aus
        plugin = next(x["Id"] for x in call("Plugins", token=admin) if x["Name"] == "Bücherregal")
        for on in (False, True):
            call(f"Plugins/{plugin}/Configuration", {**call(f"Plugins/{plugin}/Configuration", token=admin), "Comments": on}, admin)
            assert (len(call(path, token=token)) == 3) if on else fails(path, token=token) == 404
        print("Kommentare: geschrieben, verdeckt, geändert, gelöscht")
        # Nächster Teil, Lesezeichen, Manga und Doppelseite
        def open_book(name):
            found = next(b["Id"] for b in books if b["Name"] == name)
            page.evaluate("h => { location.hash = h; }", f"#/details?id={found}&serverId={server}")
            page.locator("#itemDetailPage:not(.hide) .itemName", has_text=name).first.wait_for(timeout=30000)
            page.wait_for_timeout(1500)
            page.locator("#itemDetailPage:not(.hide) .mainDetailButtons .btnPlay:visible").first.click(timeout=10000)
            return found, page.frame_locator("#buecherregalReader")
        comic, reader = open_book("Heftreihe 001")
        reader.locator(".stage img").first.wait_for(timeout=20000)
        def where():
            page.wait_for_timeout(700)
            return reader.locator("output").inner_text(), reader.locator(".stage img").evaluate_all("i => i.map(x => x.alt)")
        page.evaluate("document.querySelector('#buecherregalReader').contentWindow.focus()")
        reader.locator("button", has_text="Aa").click()
        reader.locator(".set button", has_text="Blättern").click()
        page.wait_for_timeout(1500)
        reader.locator("button", has_text="Aa").click()
        reader.locator("button", has_text="Manga: rechts nach links").click()
        reader.locator("button", has_text="Doppelseite").click()
        reader.locator("button", has_text="Schließen").first.click()
        while where()[0] != "0 %":
            reader.locator('[aria-label="Zurückblättern"]').click()
        assert where()[1] == ["Seite 1"], where()
        reader.locator(".stage").click(position={"x": 60, "y": 300})
        print("Manga-Doppelseite:", where())
        assert where() == ("100 %", ["Seite 3", "Seite 2"]), where()
        page.screenshot(path="dist/bilder/idee-manga.png")
        assert call(f"Buecher/Versionen/{comic}", token=token)["Comic"] == {"Rtl": True, "Double": True, "Crop": False} and not call(f"Buecher/Versionen/{comic}", token=admin).get("Comic")
        reader.locator('[aria-label="Inhalt"]').click()
        reader.locator("button", has_text="Diese Stelle merken").click()
        reader.locator(".marke").first.wait_for(timeout=5000)
        page.screenshot(path="dist/bilder/idee-lesezeichen.png")
        assert len(call(f"Buecher/Lesezeichen/{comic}", token=token)) == 1 and call(f"Buecher/Lesezeichen/{comic}", token=admin) == []
        reader.locator("button", has_text="Schließen").first.click()
        reader.locator(".stage").click(position={"x": 1040, "y": 300})
        assert where()[1] == ["Seite 1"], where()
        reader.locator('[aria-label="Inhalt"]').click()
        reader.locator(".marke button").first.click()
        assert where()[1] == ["Seite 3", "Seite 2"], where()
        print("Lesezeichen angesprungen")
        reader.locator(".weiter button").wait_for(timeout=5000)
        page.screenshot(path="dist/bilder/idee-weiter.png")
        print("Angebot:", reader.locator(".weiter button").inner_text())
        reader.locator(".weiter button").click()
        page.wait_for_function("id => !location.hash.includes(id)", arg=comic, timeout=10000)
        reader.locator(".title", has_text="Heftreihe 002").wait_for(timeout=15000)
        reader.locator(".stage img").first.wait_for(timeout=15000)
        done = call(f"Users/{login['User']['Id']}/Items/{comic}", token=token)["UserData"]
        assert done["Played"], done
        near = call(f"Buecher/Nachbarn/{next(b['Id'] for b in books if b['Name'] == 'Heftreihe 002')}", token=token)
        assert near["Previous"]["Id"] == comic and near.get("Next") is None and near["Count"] == 2, near
        page.frame_locator("#buecherregalReader").locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        assert "Heftreihe 002" in page.locator("#itemDetailPage:not(.hide) .itemName").first.inner_text()
        print("Nächster Teil geöffnet, voriger als gelesen markiert")
        row = page.locator("#itemDetailPage:not(.hide) .buecherNachbarn")
        row.wait_for(timeout=10000)
        assert "Part 2 of 2" in row.inner_text(), row.inner_text()
        page.screenshot(path="dist/bilder/idee-buchseite.png")
        row.locator("a", has_text="Previous").click()
        page.locator("#itemDetailPage:not(.hide) .itemName", has_text="Heftreihe 001").first.wait_for(timeout=15000)
        print("Buchseite: Vor und Zurück geht")
        # Ränder abschneiden
        _, reader = open_book("Heftreihe 001")
        reader.locator(".stage img").first.wait_for(timeout=20000)
        size = lambda: reader.locator(".stage img").first.evaluate("i => [i.getBoundingClientRect().width, i.closest('.schnitt')?.getBoundingClientRect().width ?? null]")
        page.wait_for_timeout(800)
        whole = size()
        reader.locator("button", has_text="Aa").click()
        reader.locator("button", has_text="Abschneiden").click()
        page.wait_for_timeout(800)
        print("Ränder:", whole, "->", size())
        assert size()[1] is not None
        reader.locator(".set button", has_text="Scrollen").click()
        page.wait_for_timeout(1000)
        reader.locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        # Vorlesen mit nachgebauter Stimme, im Testbrowser gibt es keine echte
        _, reader = open_book("erste nacht")
        reader.frame_locator(".stage iframe").first.locator("text=Archive of Our Own").first.wait_for(timeout=20000)
        page.wait_for_timeout(800)
        page.evaluate("""() => { const w = document.querySelector('#buecherregalReader').contentWindow; w.gesagt = [];
            Object.defineProperty(w, 'speechSynthesis', { configurable: true, value: { getVoices: () => [{}], speak(u) { w.gesagt.push(u.text); setTimeout(() => u.onend?.(), 20); }, cancel() {} } });
            w.SpeechSynthesisUtterance = function (text) { this.text = text; }; }""")
        reader.locator("button", has_text="Aa").click()
        reader.locator("button", has_text="Ab hier vorlesen").click()
        page.wait_for_timeout(1500)
        said = page.evaluate("document.querySelector('#buecherregalReader').contentWindow.gesagt")
        print("Vorgelesen:", len(said), "Absätze, zuerst:", said[0][:50])
        assert len(said) > 1 and "Archive of Our Own" in said[0], said[:3]
        reader.locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        # Suche, Markierung mit Notiz und Statistik
        fic, reader = open_book("erste nacht")
        text = reader.frame_locator(".stage iframe").first
        text.locator("text=Archive of Our Own").first.wait_for(timeout=20000)
        page.wait_for_timeout(800)
        reader.locator('[aria-label="Inhalt"]').click()
        reader.locator(".suche input").fill("archive of")
        reader.locator(".suche button").click()
        reader.locator(".sheet [role=status]", has_text="Treffer").first.wait_for(timeout=10000)
        page.wait_for_timeout(500)
        found = reader.locator(".treffer button").count()
        assert found >= 1
        page.screenshot(path="dist/bilder/suche.png")
        reader.locator(".treffer button").first.click()
        page.wait_for_timeout(1500)
        inside = page.locator("#buecherregalReader").element_handle().content_frame()
        colored = "c => [...document.querySelectorAll('.stage iframe')].flatMap(f => [...(f.contentWindow.CSS.highlights.get(c) || [])].map(r => r.toString()))"
        assert "archive of" in inside.evaluate(colored, "suche")[0].lower()
        inside.evaluate("""() => { const d = document.querySelector('.stage iframe').contentDocument, p = [...d.querySelectorAll('p,dd,h1')].find(p => p.textContent.trim().length > 5), r = d.createRange();
            r.selectNodeContents(p); d.getSelection().removeAllRanges(); d.getSelection().addRange(r); }""")
        reader.locator(".auswahl .text:not(.alle)").click(timeout=5000)
        reader.locator(".sheet textarea").fill("Merken!")
        page.screenshot(path="dist/bilder/notiz.png")
        reader.locator(".sheet button", has_text="Speichern").click()
        page.wait_for_timeout(1000)
        mark = call(f"Buecher/Lesezeichen/{fic}", token=token)
        assert len(mark) == 1 and mark[0]["Note"] == "Merken!" and mark[0]["Color"] == "gelb" and mark[0]["Text"], mark
        assert call(f"Buecher/Lesezeichen/{fic}", token=admin) == []
        assert len(inside.evaluate(colored, "gelb")) == 1, (mark, inside.evaluate("() => [...document.querySelectorAll('.stage iframe')].map(f => [...f.contentWindow.CSS.highlights.keys()])"))
        reader.locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        print("Suche und Markierung:", found, "Treffer, markiert:", mark[0]["Text"][:40])
        page.evaluate("h => { location.hash = h; }", "#/mypreferencesmenu")
        page.locator(".buecherAnsicht a").click(timeout=20000)
        page.locator(".buecherStatistik strong", has_text="Insgesamt").wait_for(timeout=10000)
        page.screenshot(path="dist/bilder/statistik.png")
        print(page.locator(".buecherStatistik").inner_text())
        assert "4 Bücher beendet" in page.locator(".buecherStatistik").inner_text()
        # Textstelle für alle kommentieren, zweiter Benutzer antwortet
        pick = """() => { const d = document.querySelector('.stage iframe').contentDocument, p = [...d.querySelectorAll('p,dd,h1')].find(p => p.textContent.trim().length > 14 && d.body.textContent.split(p.textContent.trim()).length === 2), r = d.createRange();
            r.selectNodeContents(p); d.getSelection().removeAllRanges(); d.getSelection().addRange(r); }"""
        _, reader = open_book("erste nacht")
        reader.frame_locator(".stage iframe").first.locator("text=Archive of Our Own").first.wait_for(timeout=20000)
        page.wait_for_timeout(1000)
        inside = page.locator("#buecherregalReader").element_handle().content_frame()
        inside.evaluate(pick)
        reader.locator(".auswahl .alle").click(timeout=5000)
        reader.locator(".sheet textarea").fill("Genau hier!")
        reader.locator(".sheet .senden").click()
        reader.locator(".sheet .kommentar", has_text="Genau hier!").wait_for(timeout=10000)
        page.screenshot(path="dist/bilder/textstelle.png")
        said = call(f"Buecher/Kommentare/{fic}", token=admin)
        assert len(said) == 1 and len(said[0]["Quote"]) > 14 and said[0]["User"] == "leser" and not said[0]["Own"], said
        assert len(inside.evaluate(colored, "kommentar")) == 1
        call(f"Buecher/Kommentare/{fic}", {"Text": "Sehe ich auch so", **{k: said[0][k] for k in ("Percent", "Position", "Quote")}, "Version": "andere"}, admin)
        reader.locator('[aria-label="Buch schließen"]').click(force=True)
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        page.evaluate("h => { location.hash = h; }", "#/home")
        page.wait_for_timeout(1500)
        _, reader = open_book("erste nacht")
        page.wait_for_timeout(2000)
        inside = page.locator("#buecherregalReader").element_handle().content_frame()
        # Der zweite Kommentar stammt aus einer anderen Fassung und wird am Wortlaut erkannt.
        assert len(inside.evaluate(colored, "kommentar")) == 2, inside.evaluate(colored, "kommentar")
        spot = inside.evaluate("""() => { for (const f of document.querySelectorAll('.stage iframe')) for (const r of f.contentWindow.CSS.highlights.get('kommentar') || []) { const q = r.getClientRects()[0], a = f.getBoundingClientRect(); return [q.left + a.left + 8, q.top + a.top + 5]; } }""")
        page.mouse.click(*spot)
        reader.locator(".sheet .kommentar", has_text="Sehe ich auch so").wait_for(timeout=5000)
        assert reader.locator(".sheet .kommentar").count() == 2
        reader.locator('[aria-label="Buch schließen"]').click(force=True)
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        assert page.locator("#itemDetailPage:not(.hide) .buecherKommentare blockquote").count() >= 1
        print("Textstelle kommentiert:", said[0]["Quote"][:40])
        # Alle Schalter auf der Einstellungsseite aus: Danach ist davon nichts mehr zu sehen
        switches = ["Comments", "PassageComments", "NextPart", "Bookmarks", "Highlights", "SearchInBook", "ReadAloud", "ComicView", "ReadingTime", "Statistics"]
        def switch(on):
            boss.evaluate("h => { location.hash = h; }", "#/home")
            boss.wait_for_timeout(1500)
            boss.evaluate("h => { location.hash = h; }", "#/configurationpage?name=" + config_page)
            boss.locator("#ReaderMode").wait_for(timeout=20000)
            boss.wait_for_timeout(1500)
            for name in switches:
                assert boss.locator("#" + name).is_checked() != on, name
                boss.locator("#" + name).evaluate("x => x.click()")
            boss.locator("#NextPart").scroll_into_view_if_needed()
            boss.screenshot(path="dist/bilder/schalter.png")
            boss.locator("#BuecherregalForm button[type=submit]").click()
            boss.wait_for_timeout(2000)
        switch(False)
        saved = call(f"Plugins/{plugin}/Configuration", token=admin)
        assert not any(saved[n] for n in switches) and saved["LengthTags"] and not saved["MissingNumbers"], saved
        page.evaluate("h => { location.hash = h; }", "#/home")
        page.wait_for_timeout(1500)
        _, reader = open_book("erste nacht")
        reader.frame_locator(".stage iframe").first.locator("text=Archive of Our Own").first.wait_for(timeout=20000)
        page.wait_for_timeout(800)
        area = page.locator("#itemDetailPage:not(.hide)")
        assert area.locator(".buecherNachbarn, .buecherKommentare").count() == 0 and "Reading time" not in area.locator(".buecherTags").last.inner_text()
        assert reader.locator('[aria-label="Kommentare"]').count() == 0
        reader.locator('[aria-label="Inhalt"]').click()
        reader.locator(".sheet h2").first.wait_for(timeout=5000)
        assert reader.locator(".sheet h2").all_inner_texts() == ["Inhalt"]
        reader.locator('[aria-label="Buch schließen"]').click(force=True)
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        _, reader = open_book("Heftreihe 001")
        reader.locator(".stage img").first.wait_for(timeout=20000)
        reader.locator("button", has_text="Aa").click()
        assert reader.locator("button", has_text="Manga").count() == 0
        reader.locator('[aria-label="Buch schließen"]').click()
        page.wait_for_selector("#buecherregalReader", state="detached", timeout=10000)
        switch(True)
        assert len(call(f"Buecher/Lesezeichen/{fic}", token=token)) == 1
        print("Alle Schalter geprüft")
        # Übersicht: Titel oben, Serie darunter, am PC und am Handy
        fan = next(f["Id"] for f in call(f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Folder", token=token)["Items"] if f["Name"] == "Fanfiction")
        phone = p.chromium.launch().new_context(**p.devices["Pixel 7"]).new_page()
        phone.goto(f"{URL}/web/")
        phone.wait_for_selector("input[type=password]", state="attached", timeout=60000)
        if not phone.locator("#txtManualName").is_visible():
            phone.locator(".btnManual").click()
        phone.fill("#txtManualName", "leser")
        phone.fill("#txtManualPassword", "leser-nur-ci")
        phone.keyboard.press("Enter")
        phone.wait_for_function("location.hash.includes('home')", timeout=60000)
        phone.wait_for_timeout(3000)
        reader, pressed, size = look(phone)
        assert {"Dunkel", "Scrollen"} <= set(pressed) and "160" in size, (pressed, size)
        leave(reader, phone)
        print("Ansicht gilt auch am Handy")
        library = call(f"Users/{login['User']['Id']}/Views", token=token)["Items"][0]["Id"]
        for view, label in ((page, "pc"), (phone, "handy")):
            for target in (f"#/list?parentId={fan}&serverId={server}", f"#/books?topParentId={library}&collectionType=books&tab=1"):
                view.evaluate("h => { location.hash = h; }", target)
                view.wait_for_timeout(4000)
                if "books" in target and view.locator(".page:not(.hide) .card[data-type=Book]").count() < 5:
                    print("Karten", label, "Ansicht ohne Bücher", view.url)
                    continue
                texts = view.locator(".page:not(.hide) .card[data-type=Book]").evaluate_all("c => c.map(x => [...x.querySelectorAll('.cardText')].map(t => t.textContent.trim()))")
                pairs = {t[0]: t[1] for t in texts if len(t) > 1}
                assert "Neumond" in pairs and pairs["Neumond"] != "Neumond", (label, target, texts)
                assert not any(t[0].lower() in ("nachtreihe", "mondreihe", "stille naechte") for t in texts), (label, texts)
                view.screenshot(path=f"dist/bilder/karten-{label}.png")
                print("Karten", label, target[:7], list(pairs.items())[:3])
    except Exception:
        page.screenshot(path="dist/bilder/fehler.png")
        print(page.url)
        print("\n".join(log[-20:]))
        print(page.evaluate("[...document.querySelectorAll('.page:not(.hide) button')].map(b=>b.className+' | '+b.title).slice(0,30).join('\\n')"))
        raise
print("Browsertest bestanden")
