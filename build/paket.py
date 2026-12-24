"""Packt das Plugin und trägt die Version in manifest.json ein."""
import datetime, hashlib, json, os, pathlib, sys, zipfile

version, repo = sys.argv[1], os.environ["GITHUB_REPOSITORY"]
changelog = pathlib.Path("CHANGELOG.md").read_text("utf-8").split("\n## ")[1].split("\n", 1)[1].strip()
info = {
    "guid": "3f0c7c52-6a0e-4b0f-9a53-5d1f2b8e7a14",
    "name": "Bücherregal",
    "overview": "Besserer Reader für Bücher und Comics, Buchreihen und Metadaten",
    "description": "Ersetzt die eingebauten Reader für EPUB, HTML, PDF, CBZ und CBR. Erkennt Buchreihen und lädt deutsche und englische Metadaten.",
    "owner": repo.split("/")[0],
    "category": "Books",
}
target = "12.4.0.0"
now = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
meta = {**info, "version": version, "targetAbi": target, "changelog": changelog, "timestamp": now, "status": "Active", "autoUpdate": True, "assemblies": []}

out = pathlib.Path(os.environ.get("AUSGABE", "."))
(out / "dist").mkdir(parents=True, exist_ok=True)
name = f"buecherregal_{version}.zip"
package = out / "dist" / name
with zipfile.ZipFile(package, "w", zipfile.ZIP_DEFLATED) as z:
    z.write("Jellyfin.Plugin.Buecher/bin/Release/net10.0/Jellyfin.Plugin.Buecher.dll", "Jellyfin.Plugin.Buecher.dll")
    z.writestr("meta.json", json.dumps(meta, ensure_ascii=False, indent=2))

path = pathlib.Path("manifest.json")
old = json.loads(path.read_text("utf-8"))[0]["versions"] if path.exists() else []
entry = {
    "version": version, "changelog": changelog, "targetAbi": target,
    "sourceUrl": f"https://github.com/{repo}/releases/download/v{version}/{name}",
    "checksum": hashlib.md5(package.read_bytes()).hexdigest(), "timestamp": now,
}
(out / "manifest.json").write_text(json.dumps([{**info, "versions": [entry] + [v for v in old if v["version"] != version]}], ensure_ascii=False, indent=2) + "\n", "utf-8")
