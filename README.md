# Bücherregal für Jellyfin

Ein Plugin für Jellyfin 12.4 oder neuer. Es ersetzt die eingebauten Reader der Jellyfin-Weboberfläche durch einen besseren, erkennt Buchreihen und lädt Metadaten: für deutsche Bücher von der Deutschen Nationalbibliothek (DNB), für englische von Open Library.

> **KI-Hinweis:** Dieses Plugin wurde mit KI erstellt. Code, Tests und Texte stammen von Claude (Anthropic). Details stehen unter [KI-Hinweis](#ki-hinweis).

<p>
  <img src="docs/reader.png" width="280" alt="Reader in der Farbe Sepia">
</p>

Das Buch auf dem Bild ist erfunden.

## Funktionen

- **Reader** für EPUB, HTML, PDF, CBZ und CBR mit Inhaltsverzeichnis, einstellbarer Größe und den Farben Hell, Sepia und Dunkel
- **Blättern oder Scrollen**, umschaltbar im Reader unter "Aa"
- **Schnelles Öffnen**, weil nur das Kapitel oder die Seite geladen wird, die du liest
- **Weiterlesen** auf jedem Gerät und auf der Jellyfin-Startseite, der Lesestand liegt je Benutzer auf deinem Server
- **Buchreihen** werden erkannt und in Bandreihenfolge sortiert
- **Metadaten** wie Klappentext, Autor, Verlag und Jahr, deutsch von der DNB und englisch von Open Library, soweit vorhanden
- **Cover** für englische Bücher, wenn im EPUB keins steckt

## Installation

1. In Jellyfin unter Dashboard > Plugins die Repositories öffnen und diese Adresse hinzufügen:

   ```
   https://raw.githubusercontent.com/Caralinchen/Idk/main/manifest.json
   ```

2. Im Katalog "Bücherregal" installieren und Jellyfin neu starten. Eine ältere Version mit dem Namen "Deutsche Bücher" vorher deinstallieren.
3. In der Bücher-Bibliothek bei den Metadaten-Downloadern "Deutsche Nationalbibliothek" und "Open Library (englische Bücher)" anhaken. Für Cover "Open Library (englische Bücher)" auch bei den Bild-Downloadern anhaken.
4. Erst bei einem einzelnen Buch die Metadaten aktualisieren, dann bei der ganzen Bibliothek.

**Vorsicht:** "Alle Metadaten ersetzen" überschreibt eigene Änderungen. Gesperrte Bücher bleiben unverändert. Mach vorher ein Backup.

<details>
<summary>Installation von Hand</summary>

1. Die ZIP-Datei der neuesten Version unter [Releases](../../releases) herunterladen.
2. Jellyfin stoppen und im Ordner `plugins` einen Ordner `Buecherregal` anlegen. Bei Docker liegt `plugins` im Ordner, der als `/config` eingebunden ist.
3. Den Inhalt der ZIP-Datei dort hinein entpacken und Jellyfin starten.

</details>

## In Jellyfin lesen

Ein Klick auf Abspielen bei einem Buch öffnet ihn direkt. In den Plugin-Einstellungen lässt sich das abschalten. Das Recht zum Herunterladen brauchen Benutzer dafür nicht. Apps, die nicht die Weboberfläche nutzen, behalten ihren eigenen Reader.

Dafür ergänzt das Plugin `index.html` und `config.json` beim Ausliefern. Die Dateien auf dem Server bleiben unverändert.

## Bevorzugte Ansicht

Jeder Benutzer stellt seine Ansicht selbst ein, dafür braucht es keine Adminrechte:

- Benutzermenü → Einstellungen → Bücher lesen
- oder im Reader mit "Aa"

Blättern oder Scrollen, Farben und Schriftgröße gehören zum Konto und gelten auf allen Geräten. Unter Dashboard → Plugins → Bücherregal legt der Admin nur den Standard für Benutzer fest, die noch nichts gewählt haben.

## Zusatzfunktionen

Jede hat einen eigenen Schalter unter Dashboard → Plugins → Bücherregal. Ausgeschaltet verschwindet nur die Funktion, gespeicherte Lesezeichen und Kommentare bleiben erhalten.

- **Nächster Teil:** Vor und Zurück in der Serie auf der Buchseite, am Ende eines Buchs der Knopf zum nächsten Teil.
- **Lesezeichen** und **Suche im Buch:** im Reader unter ☰. Gesucht wird in EPUB, HTML und PDF.
- **Text markieren und Notizen:** Text auswählen und eine Farbe antippen, bei EPUB und HTML. Ein Tippen auf die Markierung öffnet die Notiz. Nur das eigene Konto sieht sie.
- **Vorlesen:** im Reader unter "Aa", mit den Stimmen des Geräts. Kennt der Browser oder die App keine Stimmen, fehlt der Punkt.
- **Comic- und Manga-Ansicht:** Leserichtung, Doppelseite im Querformat und Ränder abschneiden, unter "Aa" je Serie und Benutzer. Manga mit passender Angabe in `ComicInfo.xml` (CBZ) beginnen von rechts. Gilt beim Blättern, nicht beim Scrollen.
- **Lesezeit** und **Tags nach Länge** bei Fanfiction, geschätzt aus der Wortzahl mit 220 Wörtern pro Minute. Die Tags setzt und entfernt der Bibliotheks-Scan.
- **Lesestatistik:** Lesezeit und ausgelesene Bücher je Monat unter Einstellungen → Bücher lesen, nur für einen selbst sichtbar. Pausen über fünf Minuten zählen nicht.
- **Fehlende Heft- und Bandnummern nachtragen:** ab Werk aus. Der nächste Scan ergänzt Nummer und Serie bei allen Büchern ohne Nummer. Eigene Angaben bleiben. Bei großen Sammlungen vorher ein Backup machen.

## Kommentare

Alle Benutzer können Bücher kommentieren und die Kommentare der anderen lesen.

- Auf der Buchseite zum ganzen Buch, im Reader mit 💬 auch zu einer bestimmten Stelle.
- Eine Textstelle auswählen und "Kommentieren" antippen: Der Kommentar gehört dann genau zu diesem Text. Alle sehen die Stelle unterstrichen und können darauf antworten. Das geht bei EPUB und HTML, auch wenn die anderen eine andere Fassung lesen, solange der Wortlaut gleich und eindeutig ist.
- Was weiter hinten im Buch steht als der eigene Lesestand, ist verdeckt, ebenso als Spoiler markierte Kommentare.
- Ändern kann man nur eigene Kommentare, löschen auch der Admin. Wer ein Buch nicht sehen darf, sieht auch dessen Kommentare nicht.
- Alles liegt nur auf dem eigenen Server. In den Plugin-Einstellungen lassen sich Kommentare abschalten.

## Mehrere Versionen eines Buchs

Gibt es ein Buch in mehreren Fassungen, erscheint auf der Buchseite ein Menü "Version" wie bei Filmen.

```
Titel/Titel.epub
Titel/Weitere Versionen/Titel.html
Titel/Weitere Versionen/Titel (ohne Cover).pdf
```

- **Genau ein Buch im Ordner:** Alles in den Unterordnern sind Versionen davon. Die Unterordner erscheinen nicht in Jellyfin.
- **Mehrere Bücher im Ordner (Serie):** Jeder Band bleibt ein eigenes Buch. Eine Datei im Unterordner wird nur zur Version, wenn Titel oder Bandnummer passt.
- **Kein Buch im Ordner:** Er bleibt ein normaler Ordner. Ein Zwischenordner wie "Weitere Versionen" wird übersprungen.
- Gleicher Name und anderes Format im selben Ordner zählt auch als Version.
- Nummerierte Dateien wie `01 - Titel.html` sind Teile einer Serie. Im Zweifel bleibt eine Datei ein eigenes Buch.
- Unterordner namens "Extras" übergeht Jellyfin selbst, dort liegende Bücher erscheinen nur als Version.
- Eine `.ignore`-Datei blendet einen Ordner in Jellyfin aus. Liegt ein Buch nur dort, ist es unsichtbar, also dann löschen und neu scannen.

## Tags bei Fanfiction

Downloads von Archive of Our Own zeigen auf der Buchseite ihre Angaben als eigene Zeilen unter Autor und Studio: Rating, Warnungen, Fandoms, Beziehungen, Figuren, Tags, Sprache und Statistik.

- Das geht bei EPUB, HTML und PDF. Es wird nur die eigene Datei gelesen, nichts aus dem Internet.
- Bei EPUB und HTML übernimmt der nächste Scan die Tags nach Jellyfin. Danach führt ein Klick auf einen Tag zu allen Büchern mit diesem Tag.
- Fanfiction wird nicht bei der Deutschen Nationalbibliothek oder Open Library gesucht. Andere Metadaten-Plugins entscheiden das selbst.
- Jede Fanfiction bekommt das Genre "Fanfiction". Erkannt wird sie an den Angaben von Archive of Our Own oder an einem Ordner namens "Fanfiction".
- Teile einer Serie stehen einzeln im Ordner "Fanfiction", nach Serie sortiert. Ein Klick auf die Serie zeigt alle Teile. Wer lieber einen Ordner je Serie hat, stellt das in den Plugin-Einstellungen um.
- Schon vorhandene Tags bleiben unverändert.

## HTML-Bücher

- Eine einzelne Datei wie `Autor/Titel.html` ist ein Buch. Titel und Autor kommen aus dem Kopf der Datei.
- Ein Ordner mit `index.html` ist ebenfalls ein Buch. Die Kapitel sind die HTML-Dateien, auf die `index.html` verweist, in dieser Reihenfolge.
- Bilder und Stile müssen im selben Ordner liegen. Skripte und Inhalte aus dem Internet werden nicht geladen.
- Bei Fanfiction von Archive of Our Own kommen Titel, Autor und Zusammenfassung aus der Datei. Solche Titel werden nicht an Buchkataloge geschickt.
- Neue HTML-Bücher erscheinen nach dem nächsten Bibliotheks-Scan.

## Erkannte Dateinamen

- `Autor/Reihe/03 - Titel.epub`
- `Autor/Reihe/Band 3 - Titel/Titel.epub`
- `Autor/Titel (Reihe, Band 3).epub`
- `Autor/Reihe - Band 3 - Titel.epub`
- `Autor/Reihe 03 - Titel.epub`

Reihenangaben im EPUB (Calibre und EPUB 3) haben Vorrang.

## Deutsch oder Englisch

Das Plugin entscheidet nach ISBN und der Sprachangabe im EPUB. Eine ISBN mit 978-3 gilt immer als deutsch. Ist die Sprache unklar, wird zuerst die DNB gefragt und dann Open Library. Titel und Autor müssen passen, sonst wird nichts übernommen.

## Datenschutz

Bücher, Lesestand, Notizen und Statistik bleiben auf deinem Server. Beim Vorlesen spricht der Browser, manche Browser nutzen dafür Stimmen aus dem Internet. Für die Metadaten schickt das Plugin ISBN oder Titel und Autor an `services.dnb.de` oder `openlibrary.org`, höchstens eine Anfrage pro Sekunde. Cover kommen von `covers.openlibrary.org`. Wer das nicht möchte, hakt die Downloader nicht an.

## Grenzen

- MOBI, AZW und Bücher mit Kopierschutz öffnet der Reader nicht.
- Zum Lesen muss der Server erreichbar sein.
- Für deutsche Bücher lädt das Plugin keine Cover. Sie kommen aus dem EPUB oder von anderen Anbietern.
- Ohne ISBN braucht die automatische Suche einen Autor im EPUB. Andere Bücher lassen sich über "Identifizieren" zuordnen.
- Weicht der Titel im Katalog ab, etwa "Nineteen Eighty-Four" statt "1984", hilft nur die ISBN im EPUB oder "Identifizieren".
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
- [PDF.js](https://github.com/mozilla/pdf.js) (Apache 2.0)

Die Lizenztexte liegen in [LIZENZEN.txt](Jellyfin.Plugin.Buecher/Web/lib/LIZENZEN.txt). Die Metadaten stammen von der [Deutschen Nationalbibliothek](https://www.dnb.de) und von [Open Library](https://openlibrary.org).

Dies ist ein privates Projekt. Es gehört weder zu Jellyfin noch zur Deutschen Nationalbibliothek, zu Open Library oder zu Anthropic.
