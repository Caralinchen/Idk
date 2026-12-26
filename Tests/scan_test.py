"""Trägt der Scan fehlende Heftnummern bei vielen Comics nach, ohne eigene Angaben zu ändern?"""
import json, pathlib, sys, time, urllib.request, zipfile
URL = "http://localhost:8096/"
def call(path, method="GET", body=None, token=None):
    auth = 'MediaBrowser Client="Test", Device="CI", DeviceId="ci3", Version="1"' + (f', Token="{token}"' if token else "")
    r = urllib.request.Request(URL + path, None if body is None else json.dumps(body).encode(), {"Authorization": auth, "Content-Type": "application/json"}, method=method)
    with urllib.request.urlopen(r, timeout=60) as x:
        raw = x.read(); return json.loads(raw) if "json" in x.headers.get("Content-Type", "") else raw
login = call("Users/AuthenticateByName", "POST", {"Username": "test", "Pw": "test-nur-ci"}); token, uid = login["AccessToken"], login["User"]["Id"]
go = lambda path, method="GET", body=None: call(path, method, body, token)
plugin = next(p["Id"] for p in go("Plugins") if p["Name"] == "Bücherregal"); config = f"Plugins/{plugin}/Configuration"
def comics(): return [b for b in go(f"Items?userId={uid}&recursive=true&includeItemTypes=Book&fields=Path,SortName&limit=5000")["Items"] if "/Massentest/" in b["Path"]]
def scan(done):
    # Zeit bis zum Ende des Scans, nicht nur bis zum Ergebnis
    start = time.time(); go("Library/Refresh", "POST"); time.sleep(2)
    while time.time() - start < 400:
        idle = all(t["State"] == "Idle" for t in go("ScheduledTasks") if t["Key"] == "RefreshLibrary")
        if idle and done(comics()): return time.time() - start
        time.sleep(2)
    sys.exit("Scan nicht fertig")
def png(w, h):
    import struct, zlib
    part = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
    return b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + part(b"IDAT", zlib.compress((b"\0" + b"\x80\x40\x20" * w) * h)) + part(b"IEND", b"")
page = png(200, 300)
base = pathlib.Path(sys.argv[1]) / "Massentest"
names = [f"Fledermaus/Fledermaus {n:03}.cbz" for n in range(1, 701)] + [f"Superkind/Superkind {y}-{n:02}.cbz" for y in (1980, 1981) for n in range(1, 13)]
for n in names:
    (base / n).parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(base / n, "w") as z: z.writestr("1.png", page)
go(config, "POST", {**go(config), "DetectSeries": False})
print(f"Einlesen ohne Erkennung: {scan(lambda c: len(c) == len(names)):.0f} s")
before = {c["Id"]: c for c in comics()}
print("Ohne Nummer:", sum(c.get("IndexNumber") is None for c in before.values()), "von", len(before))
own = go(f"Users/{uid}/Items/" + next(i for i, c in before.items() if c["Path"].endswith("Fledermaus 010.cbz")))
own["Name"] = "Mein eigener Titel"; go(f"Items/{own['Id']}", "POST", own)
go(config, "POST", {**go(config), "DetectSeries": True})
print(f"Scan mit ausgeschaltetem Nachtragen: {scan(lambda c: True):.0f} s")
assert all(c.get("IndexNumber") is None for c in comics())
go(config, "POST", {**go(config), "MissingNumbers": True})
print(f"Nummern nachtragen: {scan(lambda c: all(x.get('IndexNumber') is not None for x in c)):.0f} s")
after = {c["Id"]: c for c in comics()}
assert set(after) == set(before)
bat = sorted((c for c in after.values() if c["SeriesName"] == "Fledermaus"), key=lambda c: c["IndexNumber"])
assert [c["IndexNumber"] for c in bat] == list(range(1, 701)), len(bat)
print("Serien:", sorted({c["SeriesName"] for c in after.values()}), "| eigener Titel:", after[own["Id"]]["Name"], "| Sortiername:", bat[8]["SortName"])
near = go(f"Buecher/Nachbarn/{bat[8]['Id']}"); assert near["Next"]["Number"] == 10 and near["Count"] == 700
print(f"Zweiter Scan ohne Änderung: {scan(lambda c: True):.0f} s")
