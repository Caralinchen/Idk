# Änderungen

## 1.19.0.0
- Textstellen für alle kommentieren: Text im Reader auswählen, "Kommentieren" antippen. Die Stelle ist im Buch unterstrichen, ein Tippen darauf zeigt die Kommentare, und andere können antworten (abschaltbar)
- Eigene Kommentare lassen sich auch im Reader bearbeiten

## 1.18.0.0
Alle neuen Funktionen haben einen eigenen Schalter in den Plugin-Einstellungen.
- Nächster Teil: "Teil 2 von 75" mit Vor und Zurück auf der Buchseite, am Ende eines Buchs geht es direkt weiter
- Lesezeichen und farbige Markierungen mit Notiz, nur für das eigene Konto sichtbar
- Suche im Buch bei EPUB, HTML und PDF
- Vorlesen mit den Stimmen des Geräts
- Comics und Manga: Leserichtung, Doppelseite und Ränder abschneiden, je Serie gemerkt
- Fanfiction: geschätzte Lesezeit und Tags nach Länge
- Lesestatistik je Benutzer unter Einstellungen → Bücher lesen
- Fehlende Heft- und Bandnummern nachtragen (ab Werk aus)

## 1.17.0.0
- Kommentare zu Büchern, sichtbar für alle Benutzer: auf der Buchseite und im Reader zu einer bestimmten Stelle
- Kommentare zu Stellen, die man noch nicht gelesen hat, sind verdeckt

## 1.16.1.0
- Auch Fanfiction als EPUB oder PDF wird nicht mehr bei Buchkatalogen gesucht, bisher galt das nur für HTML
- Reste wie `&lt;3` verschwinden aus den Genres

## 1.16.0.0
- Jeder Benutzer hat seine eigene Ansicht beim Lesen, auf allen Geräten gleich: unter Einstellungen → Bücher lesen oder mit "Aa" im Reader
- Die Plugin-Einstellung ist nur noch der Standard für neue Benutzer

## 1.15.0.0
- Übersicht: Der Buchtitel steht oben, die Serie darunter
- Teile einer Fanfiction-Serie erscheinen einzeln im Ordner "Fanfiction" und bleiben über den Sortiernamen zusammen (abschaltbar)
- Fassungen wie "Titel - Autor (12345678) (ohne Cover)" stehen im Versionsmenü und nicht mehr als doppelte Bücher da

## 1.14.0.0
- Fanfiction bekommt automatisch das Genre "Fanfiction". Tags, die bei EPUB doppelt als Genre standen, entfallen dort

## 1.13.2.0
- Tags mit senkrechtem Strich wie "Tom Riddle | Voldemort" werden nicht mehr in zwei Hälften zerlegt

## 1.13.1.0
- Buchseite und Scan sind bei Ordnern mit vielen HTML-Büchern viel schneller

## 1.13.0.0
- Bevorzugte Ansicht in den Plugin-Einstellungen: Blättern oder Scrollen, Farben und Schriftgröße

## 1.12.0.0
- Sprache, Serie und Sammlungen bei Fanfiction sind anklickbar und filterbar

## 1.11.0.0
- Neue Ordnerregeln: Unterordner eines einzelnen Buchs sind Versionen und erscheinen nicht mehr als Ordner
- Bei Serien bleibt jeder Band ein eigenes Buch, passende Dateien aus Unterordnern werden Versionen des Bands
- Gleicher Dateiname in mehreren Formaten ergibt ein Buch mit Versionsmenü
- "Weitere Versionen" ohne Hauptbuch darüber: Die Bücher rücken eine Ebene nach oben
- Fanfiction-Tags sehen aus wie Autor und Studio in Jellyfin
- `.ignore`-Dateien sind für Versionsordner nicht mehr nötig

## 1.10.0.0
- Fanfiction von Archive of Our Own zeigt auf der Buchseite einen Kasten mit Rating, Fandoms, Figuren, Tags und Statistik, bei EPUB, HTML und PDF
- Ein Klick auf einen Tag zeigt alle Bücher mit diesem Tag

## 1.9.0.0
- Versionsmenü auf der Buchseite wie bei Filmen, zum Beispiel EPUB, HTML und PDF aus dem Ordner "Weitere Versionen"
- Beim Wechsel der Version geht es ungefähr an derselben Stelle weiter

## 1.8.1.0
- Behoben: Der Reader fehlte, wenn der Browser noch eine alte config.json von Jellyfin gespeichert hatte

## 1.8.0.0
- Die eigene Bücherseite unter /Buecher ist entfernt, gelesen wird direkt in Jellyfin
- Angefangene Bücher stehen in Jellyfin unter "Weiterlesen"
- "Von vorn beginnen" funktioniert

## 1.7.0.0
- "Lesen" in der Jellyfin-Oberfläche öffnet jetzt diesen Reader, auch für HTML und CBR. Abschaltbar in den Plugin-Einstellungen

## 1.6.1.0
- Fanfiction von Archive of Our Own: Titel, Autor und Zusammenfassung kommen aus der HTML-Datei
- Ordner wie "Weitere Versionen" gelten nicht als Reihe, es zählt der Ordner darüber

## 1.6.0.0
- Behoben: Bei großen Bibliotheken wurden alle Cover auf einmal geladen, dadurch öffneten sich Bücher nicht
- CBR und CB7 lesen
- Übersicht fasst Reihen zu einer Kachel zusammen, abschaltbar
- Wartet kurz, wenn ein Katalog um eine Pause bittet
- Heftnummern wie "Batman 046" werden als Band erkannt

## 1.5.0.0
- HTML-Bücher: einzelne Dateien oder Ordner mit index.html und Kapiteln
- Im Reader zwischen Blättern und Scrollen wechseln, für EPUB, PDF und CBZ

## 1.4.0.0
- Bücher öffnen viel schneller: Es wird nur geladen, was gerade gelesen wird
- Nächstes Kapitel und nächste Seiten werden im Hintergrund vorgeladen
- Der Regler für die Stelle im Buch funktioniert sofort

## 1.3.0.0
- Neuer Name: Bücherregal. Die alte Version "Deutsche Bücher" bitte vorher deinstallieren, der Lesestand bleibt erhalten

## 1.2.0.0
- Metadaten und Cover für englische Bücher von Open Library
- Sprache wird erkannt: Deutsche Bücher fragen die Nationalbibliothek, englische Open Library
- Sammelordner wie "Englisch" gelten nicht mehr als Reihe
- Reihen mit "Book 3" und "Part 3" werden erkannt

## 1.1.0.0
- Bücherseite unter /Buecher mit Übersicht, Suche, Autoren, Reihen und Genres
- Reader für EPUB, PDF und CBZ mit Lesestand auf dem Server

## 1.0.0.0
- Buchreihen erkennen und sortieren
- Metadaten der Deutschen Nationalbibliothek
