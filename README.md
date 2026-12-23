# Deutsche Bücher für Jellyfin 12.4

Erkennt Buchreihen, sortiert Bände in der richtigen Reihenfolge und lädt deutsche Metadaten aus dem offenen Katalog der Deutschen Nationalbibliothek (DNB).

## Installation über den Katalog

1. In Jellyfin unter Dashboard > Plugins die Repositories öffnen und diese Adresse hinzufügen:
   `https://raw.githubusercontent.com/Caralinchen/Idk/main/manifest.json`
2. Im Katalog "Deutsche Bücher" installieren und Jellyfin neu starten.

Dafür muss dieses Repo öffentlich sein.

## Installation von Hand

1. Backup der Jellyfin-Konfiguration machen und Jellyfin stoppen.
2. Den Ordner `DeutscheBuecher_1.1.0.0` in den Ordner `plugins` von Jellyfin kopieren:
   - Docker: `plugins` im Ordner, der als `/config` eingebunden ist
   - Linux-Paket: `/var/lib/jellyfin/plugins`
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins`
   Einen alten Ordner `DeutscheBuecher_1.0.0.0` vorher löschen.
   Jellyfin braucht dort Lese- und Schreibrechte.
3. Jellyfin starten. Unter Dashboard > Plugins muss "Deutsche Bücher" als aktiv erscheinen.
4. In der Bücher-Bibliothek unter den Metadaten-Downloadern "Deutsche Nationalbibliothek" anhaken und nach oben schieben.
5. Zuerst ein einzelnes Buch testen: Metadaten aktualisieren > "Alle Metadaten ersetzen". Danach die Bibliothek.

"Alle Metadaten ersetzen" überschreibt eigene Änderungen. Gesperrte Bücher bleiben unverändert.

## Bücherseite

Adresse: die Jellyfin-Adresse mit `/Buecher` am Ende, zum Beispiel `http://192.168.1.10:8096/Buecher`. Anmelden mit dem normalen Jellyfin-Konto.

- Übersicht mit Weiterlesen, Autoren, Reihen, Genres und Suche
- Reader für EPUB, PDF und CBZ mit Inhaltsverzeichnis, Schriftgröße und Hell, Sepia, Dunkel
- Der Lesestand liegt je Benutzer auf dem Server unter `plugins/configurations/DeutscheBuecher`
- MOBI, AZW, CBR und Bücher mit Kopierschutz kann der Reader nicht öffnen
- Zum Lesen muss der Server erreichbar sein

Verwendete Bibliotheken: epub.js (BSD), JSZip (MIT), PDF.js (Apache 2.0). Lizenzen in `Web/lib/LIZENZEN.txt`.

## Erkannte Namen

- `Autor/Reihe/03 - Titel.epub`
- `Autor/Reihe/Band 3 - Titel/Titel.epub`
- `Autor/Titel (Reihe, Band 3).epub`
- `Autor/Reihe - Band 3 - Titel.epub`
- `Autor/Reihe 03 - Titel.epub`

Reihenangaben im EPUB (Calibre und EPUB 3) haben Vorrang.

## Datenschutz

Das Plugin schickt ISBN oder Titel und Autor an `services.dnb.de`, höchstens eine Anfrage pro Sekunde. Sonst verlässt nichts den Server.

## Grenzen

- Die DNB liefert dem Plugin keine Cover. Cover kommen aus dem EPUB oder von anderen Anbietern.
- Nicht jedes Buch hat bei der DNB einen Klappentext.
- Ohne ISBN braucht die automatische Suche einen Autor im EPUB. Andere Bücher lassen sich über "Identifizieren" zuordnen.

## Selbst bauen

`dotnet build Jellyfin.Plugin.Buecher -c Release` mit dem .NET SDK 10.

## Entfernen

Jellyfin stoppen, den Plugin-Ordner löschen, Jellyfin starten. Bereits eingetragene Metadaten bleiben erhalten.
