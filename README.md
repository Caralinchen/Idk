# Deutsche Bücher für Jellyfin

Ein Plugin für Jellyfin 12.4 oder neuer. Es bringt eine eigene Bücherseite mit Reader mit, erkennt Buchreihen und lädt deutsche Metadaten aus dem Katalog der Deutschen Nationalbibliothek (DNB).

> **KI-Hinweis:** Dieses Plugin wurde mit KI erstellt. Code, Tests und Texte stammen von Claude (Anthropic). Details stehen unter [KI-Hinweis](#ki-hinweis).

<p>
  <img src="docs/uebersicht.png" width="280" alt="Übersicht mit Weiterlesen und allen Büchern">
  <img src="docs/reader.png" width="280" alt="Reader in der Farbe Sepia">
</p>

Die Bücher auf den Bildern sind erfunden.

## Funktionen

- **Reader** für EPUB, PDF und CBZ mit Inhaltsverzeichnis, einstellbarer Größe und den Farben Hell, Sepia und Dunkel
- **Weiterlesen** auf jedem Gerät, der Lesestand liegt je Benutzer auf deinem Server
- **Übersicht** nach Autoren, Reihen und Genres, mit Suche
- **Buchreihen** werden erkannt und in Bandreihenfolge sortiert
- **Deutsche Metadaten** wie Klappentext, Autor, Verlag und Jahr, soweit die DNB sie hat

## Installation

1. In Jellyfin unter Dashboard > Plugins die Repositories öffnen und diese Adresse hinzufügen:

   ```
   https://raw.githubusercontent.com/Caralinchen/Idk/main/manifest.json
   ```

2. Im Katalog "Deutsche Bücher" installieren und Jellyfin neu starten.
3. In der Bücher-Bibliothek "Deutsche Nationalbibliothek" als Metadaten-Downloader anhaken.
4. Erst bei einem einzelnen Buch die Metadaten aktualisieren, dann bei der ganzen Bibliothek.

**Vorsicht:** "Alle Metadaten ersetzen" überschreibt eigene Änderungen. Gesperrte Bücher bleiben unverändert. Mach vorher ein Backup.

<details>
<summary>Installation von Hand</summary>

1. Die ZIP-Datei der neuesten Version unter [Releases](../../releases) herunterladen.
2. Jellyfin stoppen und im Ordner `plugins` einen Ordner `DeutscheBuecher` anlegen. Bei Docker liegt `plugins` im Ordner, der als `/config` eingebunden ist.
3. Den Inhalt der ZIP-Datei dort hinein entpacken und Jellyfin starten.

</details>

## Bücherseite öffnen

Häng `/Buecher` an deine Jellyfin-Adresse an, zum Beispiel `http://192.168.1.10:8096/Buecher`. Du meldest dich mit deinem normalen Jellyfin-Konto an.

## Erkannte Dateinamen

- `Autor/Reihe/03 - Titel.epub`
- `Autor/Reihe/Band 3 - Titel/Titel.epub`
- `Autor/Titel (Reihe, Band 3).epub`
- `Autor/Reihe - Band 3 - Titel.epub`
- `Autor/Reihe 03 - Titel.epub`

Reihenangaben im EPUB (Calibre und EPUB 3) haben Vorrang.

## Datenschutz

Bücher und Lesestand bleiben auf deinem Server. Für die Metadaten schickt das Plugin ISBN oder Titel und Autor an `services.dnb.de`, höchstens eine Anfrage pro Sekunde. Wer das nicht möchte, hakt den Downloader nicht an.

## Grenzen

- MOBI, AZW, CBR und Bücher mit Kopierschutz öffnet der Reader nicht.
- Zum Lesen muss der Server erreichbar sein.
- Cover kommen aus dem EPUB oder von anderen Anbietern, nicht von der DNB.
- Ohne ISBN braucht die automatische Suche einen Autor im EPUB. Andere Bücher lassen sich über "Identifizieren" zuordnen.
- Der Reader wurde bisher nur in Chrome getestet, nicht in Safari oder Firefox.

## KI-Hinweis

Dieses Projekt wurde mit Claude, einer KI von Anthropic, nach den Wünschen von Caralinchen erstellt. Das betrifft Code, Tests und diese Beschreibung.

- **Geprüft:** Jede Änderung durchläuft automatische Tests, auch in einem echten Jellyfin 12.4.
- **Nicht geprüft:** Eine unabhängige Prüfung des Codes, etwa auf Sicherheitslücken, gab es nicht.
- **Eigene Verantwortung:** Auch getesteter KI-Code kann Fehler enthalten. Die Nutzung erfolgt auf eigenes Risiko und ohne Gewähr. Mach vorher ein Backup, und stell den Server nicht ungeschützt ins Internet.

Fehler gefunden? Dann eröffne gern ein [Issue](../../issues).

## Selbst bauen

Mit dem .NET SDK 10:

```
dotnet build Jellyfin.Plugin.Buecher -c Release
dotnet run --project Tests -c Release
```

## Verwendete Projekte

- [epub.js](https://github.com/futurepress/epub.js) (BSD-2-Clause)
- [JSZip](https://github.com/Stuk/jszip) (MIT)
- [PDF.js](https://github.com/mozilla/pdf.js) (Apache 2.0)

Die Lizenztexte liegen in [LIZENZEN.txt](Jellyfin.Plugin.Buecher/Web/lib/LIZENZEN.txt). Die Metadaten stammen von der [Deutschen Nationalbibliothek](https://www.dnb.de).

Dies ist ein privates Projekt. Es gehört weder zu Jellyfin noch zur Deutschen Nationalbibliothek oder zu Anthropic.
