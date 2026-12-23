"""Prüft das Plugin in einem frisch gestarteten Jellyfin (http://localhost:8096, Bücher unter /buecher)."""
import json, sys, time, urllib.error, urllib.request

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

plugin = next(p for p in call("Plugins") if p["Name"] == "Deutsche Bücher")
print("Plugin:", plugin["Version"], plugin["Status"])
assert plugin["Status"] == "Active"
assert b"app.js" in call("Buecher")
assert len(call("Buecher/Datei/epub.min.js")) > 100000

call("Library/VirtualFolders?name=Buecher&collectionType=books&refreshLibrary=true", "POST", {"LibraryOptions": {"PathInfos": [{"Path": "/buecher"}], "PreferredMetadataLanguage": "de"}})
query = f"Items?userId={login['User']['Id']}&recursive=true&includeItemTypes=Book&fields=People,Genres,Overview,SortName,ProviderIds"
def ready():
    items = call(query)["Items"]
    return items if len(items) == 2 and all(i.get("IndexNumber") and i.get("SeriesName") for i in items) else None
try:
    books = wait("Bücher mit Reihe", ready)
finally:
    print(json.dumps([{k: i.get(k) for k in ("Name", "SeriesName", "IndexNumber", "SortName", "ProviderIds", "Genres", "ProductionYear")} | {"Klappentext": len(i.get("Overview") or ""), "Autoren": [p["Name"] for p in i.get("People", [])]} for i in call(query)["Items"]], ensure_ascii=False, indent=1))
assert {(b["SeriesName"], b["IndexNumber"]) for b in books} == {("Harry Potter", 1), ("Testreihe", 3)}

book = books[0]["Id"]
assert call(f"Items/{book}/File")[:2] == b"PK"
call(f"Buecher/Lesestand/{book}", "PUT", {"Position": "epubcfi(/6/2)", "Percent": 42.5})
assert call("Buecher/Lesestand")[book]["Percent"] == 42.5
call(f"Buecher/Lesestand/{book}", "DELETE")
assert call("Buecher/Lesestand") == {}
token = None
try:
    call("Buecher/Lesestand"); sys.exit("Lesestand ist ohne Anmeldung lesbar")
except urllib.error.HTTPError as e:
    assert e.code == 401
print("Servertest bestanden")
