"""Prüft das Plugin in einem frisch gestarteten Jellyfin (http://localhost:8096, Bücher unter /buecher)."""
import json, sys, time, urllib.error, urllib.parse, urllib.request

URL, token = "http://localhost:8096/", None

def call(path, method="GET", body=None):
    auth = 'MediaBrowser Client="Test", Device="CI", DeviceId="ci", Version="1"' + (f', Token="{token}"' if token else "")
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(URL + path, data, {"Authorization": auth, "Content-Type": "application/json"}, method=method)
    with urllib.request.urlopen(request, timeout=30) as r:
        raw = r.read()
        return json.loads(raw) if "json" in r.headers.get("Content-Type", "") else raw

def wait(what, check, seconds=180):
    end = time.time() + seconds
    while time.time() < end:
        try:
            if result := check():
                return result
        except (urllib.error.URLError, ConnectionError, TimeoutError):
            pass
        time.sleep(2)
    sys.exit(f"Zeit abgelaufen: {what}")

wait("Serverstart", lambda: call("Startup/Configuration"))
call("Startup/Configuration", "POST", {"UICulture": "de", "MetadataCountryCode": "DE", "PreferredMetadataLanguage": "de"})
call("Startup/User")
call("Startup/User", "POST", {"Name": "test", "Password": "test-nur-ci"})
call("Startup/Complete", "POST")
login = call("Users/AuthenticateByName", "POST", {"Username": "test", "Pw": "test-nur-ci"})
token = login["AccessToken"]

plugin = next(p for p in call("Plugins") if p["Name"] == "Bücherregal")
print("Plugin:", plugin["Version"], plugin["Status"])
assert plugin["Status"] == "Active"
assert call("Buecher/Lesestand") == {}
assert b"app.js" in call("Buecher/Leser")
try:
    call("Buecher"); sys.exit("/Buecher gibt es noch")
except urllib.error.HTTPError as e:
    assert e.code == 404
assert len(call("Buecher/Datei/epub.min.js")) > 100000

call("Library/VirtualFolders?name=Buecher&collectionType=books&refreshLibrary=true", "POST", {"LibraryOptions": {"PathInfos": [{"Path": "/buecher"}], "PreferredMetadataLanguage": "de"}})
query = f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Book&fields=People,Genres,Overview,SortName,ProviderIds"
last_scan = time.time()
def ready():
    global last_scan
    items = call(query)["Items"]
    if not items and time.time() - last_scan > 25:
        # Kurz nach dem Serverstart geht der erste Scan manchmal verloren.
        call("Library/Refresh", "POST")
        last_scan = time.time()
    found = {(i.get("SeriesName"), i.get("IndexNumber")) for i in items}
    # Auch auf die Antworten der Kataloge warten. Fehlen sie, zählt nur der Teil ohne Internet.
    done = sum(bool(i.get("ProviderIds")) for i in items) >= 4 or time.time() > deadline
    return items if len(items) == 22 and {("Harry Potter", 1), ("Testreihe", 3)} <= found and done else None
deadline = time.time() + 120
try:
    books = wait("Bücher mit Reihe", ready, 240)
finally:
    print(json.dumps([{k: i.get(k) for k in ("Name", "SeriesName", "IndexNumber", "SortName", "ProviderIds", "Genres", "ProductionYear")} | {"Cover": "Primary" in i.get("ImageTags", {}), "Klappentext": len(i.get("Overview") or ""), "Autoren": [p["Name"] for p in i.get("People", [])]} for i in call(query)["Items"]], ensure_ascii=False, indent=1))
comics = [b for b in books if b.get("SeriesName") == "Heftreihe"]
assert sorted(b.get("IndexNumber") for b in comics) == [1, 2]
for comic in comics:
    opened = call(f"Buecher/Oeffnen/{comic['Id']}")
    assert opened["Kind"] == "comic" and len(opened["Files"]) == 3, opened["Kind"]
    for page in opened["Files"]:
        assert call(f"Buecher/Inhalt/{opened['Ticket']}/{urllib.parse.quote(page['Name'])}") == open(f"dist/rar/{page['Name']}", "rb").read()
print("CBR gelesen")
nights = sorted((b.get("SeriesName"), b.get("IndexNumber"), b["Name"], b.get("Overview"), b["People"][0]["Name"]) for b in books if "nacht" in b["Name"])
assert nights == [("stille naechte", 1, "erste nacht", "Kurz.", "Anonym"), ("stille naechte", 2, "zweite nacht", "Kurz.", "Anonym")], nights
html = {b["Name"]: b for b in books}
# Tags aus dem Kasten. Ein Scan ergänzt fehlende Tags und lässt eigene Änderungen stehen.
full = lambda id: call(f"Users/{login['User']['Id']}/Items/{id}")
tags = full(html["zweite nacht"]["Id"])["Tags"]
assert "Luna" in tags and "happy ending <3" in tags and "Tom ¦ Vol" in tags and {"Deutsch", "Nachtreihe", "Sammelband"} <= set(tags), tags
assert "Slow Burn" in full(html["Mondweg"]["Id"])["Tags"]
own = full(html["zweite nacht"]["Id"])
own["Name"], own["Tags"] = "Mein eigener Titel", []
call(f"Items/{own['Id']}", "POST", own)
assert full(own["Id"])["Tags"] == []
call("Library/Refresh", "POST")
wait("Tags nach dem Scan", lambda: full(own["Id"])["Tags"] or None, 90)
assert full(own["Id"])["Name"] == "Mein eigener Titel"
# Bücher mit den Tags der Vorversion bekommen Sprache, Serie und Sammlung dazu.
own = full(own["Id"])
own["Tags"] = [t for t in own["Tags"] if t not in ("Deutsch", "Nachtreihe", "Sammelband", "Tom ¦ Vol")] + ["Mein Tag", "Tom | Vol"]
call(f"Items/{own['Id']}", "POST", own)
call("Library/Refresh", "POST")
wait("ergänzte Tags", lambda: {"Deutsch", "Nachtreihe", "Sammelband", "Mein Tag", "Tom ¦ Vol"} <= set(full(own["Id"])["Tags"]) or None, 90)
details = call(f"Buecher/Versionen/{html['Mondweg']['Id']}")["Details"]
assert [d["Label"] for d in details] == ["Rating", "Characters", "Additional Tags", "Language", "Series", "Collections", "Stats"], details
assert not {"Tom ", " Vol", "Tom", "Vol"} & set(full(own["Id"])["Tags"]), full(own["Id"])["Tags"]
genres = {n: sorted(full(html[n]["Id"])["Genres"]) for n in ("erste nacht", "Mondweg", "Sternweg", "Moorkarte")}
assert genres == {"erste nacht": ["Fanfiction"], "Mondweg": ["Fanfiction", "Mein Genre"], "Sternweg": ["Fanfiction"], "Moorkarte": []}, genres
assert "Kurz (unter 30 min)" in full(own["Id"])["Tags"], full(own["Id"])["Tags"]
print("Fanfiction-Tags übernommen")
# Ordnerregeln, auch nach dem zweiten Scan
time.sleep(5)
again = call(f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Book")["Items"]
assert {b["Id"] for b in again} == {b["Id"] for b in books}, [b["Name"] for b in again]
folders = [f["Name"] for f in call(f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Folder")["Items"]]
assert not {"Weitere Versionen", "PDF", "Kurzgeschichten", "Einzelstern", "Zwei Formate", "Nurhtml", "stille_naechte", "Mondreihe"} & set(folders) and "Meine Serie" in folders, folders
menu = lambda text: next([v["Name"] for v in call(f"Buecher/Versionen/{b['Id']}")["Versions"]] for b in books if text in b["Name"])
assert [menu(n) for n in ("Anfang", "Ende", "Bonus", "Einzelstern", "Zwei Formate", "Nurhtml", "erste nacht", "Neumond", "Vollmond")] == [["EPUB", "PDF"], ["EPUB"], ["EPUB"], ["HTML"], ["EPUB", "HTML", "PDF"], ["HTML", "PDF"], ["HTML"], ["EPUB", "EPUB (ohne Cover)", "HTML"], ["EPUB", "EPUB (ohne Cover)", "HTML"]]
# Serienordner lassen sich zurückholen und wieder auflösen, ohne dass ein Buch verloren geht.
config_path = f"Plugins/{plugin['Id']}/Configuration"
names = lambda kind: {f["Name"]: f["Id"] for f in call(f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes={kind}")["Items"]}
ids = {b["Id"] for b in books}
for flat in (False, True):
    call(config_path, "POST", {**call(config_path), "FlattenFanfiction": flat})
    call("Library/Refresh", "POST")
    wait(f"Umbau {flat}", lambda: ("Mondreihe" in names("Folder")) != flat and set(names("Book").values()) == ids or None, 120)
    time.sleep(5)
    assert set(names("Book").values()) == ids and ({"Mondreihe", "stille_naechte"} <= set(names("Folder"))) != flat
# Neu angelegte Bücher heißen wie die Datei, bis der Scan ihre Angaben gelesen hat.
wait("Titel nach dem Umbau", lambda: {"Neumond", "Vollmond", "erste nacht", "zweite nacht"} <= set(names("Book")) or None, 60)
time.sleep(3)
fan = call(f"Items?userId={login['User']['Id']}&parentId={names('Folder')['Fanfiction']}&sortBy=SortName")["Items"]
order = [b["Name"] for b in fan]
assert "erste nacht" in order and order.index("Vollmond") == order.index("Neumond") + 1 and len(order) == 7, order
print("Serien aufgelöst", order)
print("Ordnerregeln stimmen", folders)
assert [p["Name"] for p in html["Erfundenes Moor"]["People"]] == ["Testautor"]
opened = call(f"Buecher/Oeffnen/{html['Erfundenes Moor']['Id']}")
assert opened["Kind"] == "html" and "Grüße" in call(f"Buecher/Inhalt/{opened['Ticket']}/einzeln.html").decode("utf-8")
opened = call(f"Buecher/Oeffnen/{html['Moorbuch']['Id']}")
assert [f["Name"] for f in opened["Files"]] == ["index.html", "k1.html"]
book = next(b["Id"] for b in books if b.get("SeriesName") == "Testreihe")
opened = call(f"Buecher/Oeffnen/{book}")
assert opened["Kind"] == "epub" and any(f["Name"] == "a.xhtml" for f in opened["Files"])
assert b"Testseite" in call(f"Buecher/Inhalt/{opened['Ticket']}/a.xhtml")
call(f"Buecher/Lesestand/{book}", "PUT", {"Position": "epubcfi(/6/2)", "Percent": 42.5})
assert call("Buecher/Lesestand")[book]["Percent"] == 42.5
resume = f"UserItems/Resume?userId={login['User']['Id']}&mediaTypes=Book"
assert [i["Id"] for i in call(resume)["Items"]] == [book]
time.sleep(2)
call(f"Buecher/Lesestand/{book}", "PUT", {"Position": "epubcfi(/6/2)", "Percent": 43})
call(f"Buecher/Lesestand/{book}?gelesen=true", "DELETE")
month = call("Buecher/Statistik")[0]
assert 1 < month["Seconds"] < 60 and len(month["Finished"]) == 1, month
# Jeder Schalter wirkt auch auf dem Server.
def status(path, method="GET", body=None):
    try:
        call(path, method, body); return 200
    except urllib.error.HTTPError as e:
        return e.code
switches = {"NextPart": (f"Buecher/Nachbarn/{book}",), "Statistics": ("Buecher/Statistik",), "Comments": (f"Buecher/Kommentare/{book}",), "ComicView": (f"Buecher/Ansicht/Serie/{book}", "PUT", {"Rtl": True, "Double": False, "Crop": False})}
assert all(status(*c) == 200 for c in switches.values()) and call(config_path)["MissingNumbers"] is False
for name, request in switches.items():
    call(config_path, "POST", {**call(config_path), name: False})
    assert status(*request) == 404, name
    if name != "Comments":
        assert call(f"Buecher/Versionen/{book}")["Features"][name] is False, name
    call(config_path, "POST", {**call(config_path), name: True})
marks = f"Buecher/Lesezeichen/{book}"
passage = {"Text": "Hier", "Percent": 5, "Position": "x", "Quote": "Ein Zitat"}
call(config_path, "POST", {**call(config_path), "PassageComments": False})
assert status(f"Buecher/Kommentare/{book}", "POST", passage) == 404
call(config_path, "POST", {**call(config_path), "PassageComments": True})
made = call(f"Buecher/Kommentare/{book}", "POST", passage)
assert made[0]["Quote"] == "Ein Zitat" and call(f"Buecher/Kommentare/{book}/{made[0]['Id']}", "PUT", {"Text": "Anders"})[0]["Quote"] == "Ein Zitat"
assert call(f"Buecher/Kommentare/{book}/{made[0]['Id']}", "DELETE") == []
assert status(marks, "POST", {"Percent": 5, "Color": "lila"}) == 400 and status(marks, "POST", {"Percent": 500}) == 400
item = full(own["Id"])
item["Tags"] += ["Mein Tag"]
call(f"Items/{item['Id']}", "POST", item)
assert {"Kurz (unter 30 min)", "Mein Tag"} <= set(full(own["Id"])["Tags"])
call(config_path, "POST", {**call(config_path), "Bookmarks": False, "Highlights": False, "LengthTags": False})
assert status(marks) == 404
call("Library/Refresh", "POST")
wait("Tags nach Länge entfernt", lambda: "Kurz (unter 30 min)" not in full(own["Id"])["Tags"] or None, 90)
assert {"Deutsch", "Mein Tag"} <= set(full(own["Id"])["Tags"])
call(config_path, "POST", {**call(config_path), "Bookmarks": True, "Highlights": True, "LengthTags": True})
assert call(marks) == []
made = call(marks, "POST", {"Position": "x", "Percent": 5, "Text": "Zitat", "Color": "blau"})[0]
assert call(f"{marks}/{made['Id']}", "PUT", {"Note": "Hm"})[0]["Note"] == "Hm" and status(f"{marks}/{made['Id']}", "PUT", {"Note": "x" * 2001}) == 400
assert call(f"{marks}/{made['Id']}", "DELETE") == []
print("Schalter wirken")
assert call("Buecher/Lesestand") == {}
assert call(resume)["Items"] == []
token = None
try:
    call("Buecher/Lesestand"); sys.exit("Lesestand ist ohne Anmeldung lesbar")
except urllib.error.HTTPError as e:
    assert e.code == 401
print("Servertest bestanden")
