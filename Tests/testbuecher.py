"""Erzeugt zwei kleine EPUB-Dateien für den Servertest."""
import pathlib, sys, zipfile

def box(characters, rating="Teen And Up Audiences"):
    row = lambda label, values: f'<dt>{label}:</dt><dd>' + ", ".join(f'<a href="http://archiveofourown.org/tags/x">{v}</a>' for v in values) + "</dd>"
    return ('<p>Posted originally on the <a href="http://archiveofourown.org/">Archive of Our Own</a>.</p><dl class="tags">' + row("Rating", [rating]) + row("Characters", characters)
            + row("Additional Tags", ["Slow Burn", "Hurt/Comfort", "happy ending &lt;3", "Tom | Vol"] + [f"Erfundener Tag Nummer {i}" for i in range(12)]) + "<dt>Language:</dt><dd>Deutsch</dd><dt>Series:</dt><dd>Part 2 of <a href='x'>Nachtreihe</a></dd><dt>Collections:</dt><dd><a href='x'>Sammelband</a></dd><dt>Stats:</dt><dd>Words: 1,234 Chapters: 1/1</dd></dl>")

def epub(path, title, author, extra="", language="de", body="<p>Testseite</p>"):
    path = pathlib.Path(sys.argv[1]) / path
    path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(path, "w") as z:
        z.writestr("mimetype", "application/epub+zip")
        z.writestr("META-INF/container.xml", '<?xml version="1.0"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="c.opf" media-type="application/oebps-package+xml"/></rootfiles></container>')
        z.writestr("c.opf", f'<?xml version="1.0"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="u"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf"><dc:title>{title}</dc:title><dc:creator>{author}</dc:creator><dc:language>{language}</dc:language>{extra}</metadata><manifest><item id="a" href="a.xhtml" media-type="application/xhtml+xml"/></manifest><spine><itemref idref="a"/></spine></package>')
        z.writestr("a.xhtml", '<html xmlns="http://www.w3.org/1999/xhtml"><head><title>a</title></head><body>' + body + '</body></html>')

epub("J. K. Rowling/Band 1/hp1.epub", "Harry Potter und der Stein der Weisen", "J. K. Rowling",
     '<dc:identifier id="u">urn:isbn:9783551551672</dc:identifier><meta property="belongs-to-collection" id="c">Harry Potter</meta><meta refines="#c" property="collection-type">series</meta><meta refines="#c" property="group-position">1</meta>')
epub("Testautor/Testreihe/Band 3 - Ein erfundenes Testbuch/buch.epub", "Ein erfundenes Testbuch", "Testautor")
epub("English/potter.epub", "Harry Potter and the Philosopher's Stone", "J. K. Rowling", '<dc:identifier id="u">9780747532699</dc:identifier>', "en")
epub("English/equal.epub", "Equal Rites", "Terry Pratchett", language="en")
epub("English/1984.epub", "Nineteen Eighty-Four", "George Orwell", language="en")

folder = pathlib.Path(sys.argv[1]) / "HTML"
(folder / "Moorbuch").mkdir(parents=True, exist_ok=True)
(folder / "einzeln.html").write_bytes('<html lang="de"><head><title>Erfundenes Moor</title><meta name="author" content="Testautor"><meta charset="windows-1252"></head><body>Gr\u00fc\u00dfe</body></html>'.encode("cp1252"))
(folder / "Moorbuch/index.html").write_text('<a href="k1.html">Kapitel</a>', "utf-8")
(folder / "Moorbuch/k1.html").write_text("<p>Kapiteltext</p>", "utf-8")

for number, name in ((1, "erste nacht"), (2, "zweite nacht")):
    path = pathlib.Path(sys.argv[1]) / f"Fanfiction/stille_naechte/Weitere Versionen/0{number} - {name} - Anonym ({53112060 + number}).html"
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(f'<html><body><p><a href="http://archiveofourown.org/">Archive of Our Own</a></p>{box(["Luna"])}<h1>{name}</h1><div class="byline">by <a rel="author" href="x">Anonym</a></div><p>Summary</p><blockquote class="userstuff"><p>Kurz.</p></blockquote></body></html>', "utf-8")

epub("Fanfiction/Mondweg/Mondweg.epub", "Mondweg", "Anonym", "".join(f"<dc:subject>{s}</dc:subject>" for s in ("Fanworks", "Luna", "Slow Burn", "Mein Genre")), body="<p>Testseite</p>" + box(["Luna", "Sol"]))
side = pathlib.Path(sys.argv[1]) / "Fanfiction/Mondweg/Weitere Versionen"
side.mkdir(parents=True, exist_ok=True)
(side / ".ignore").write_text("")
(side / "Mondweg.html").write_text("<html><body><h1>Mondweg als HTML</h1>" + "<p>Der Mond stand hell.</p>" * 400 + "</body></html>", "utf-8")
(pathlib.Path(sys.argv[1]).parent / "sternweg.html").write_text(f'<html><style>dl{{display:grid;grid-template-columns:130px 1fr}}dd{{margin:0}}</style><body><h1>Sternweg</h1>{box(["Luna", "Stella"])}<p>Text</p></body></html>', "utf-8")

# Ordnerregeln: Einzelbuch nur in "Weitere Versionen", Serie mit Versionen, zwei Formate nebeneinander, HTML als Hauptdatei
base = pathlib.Path(sys.argv[1])
def page(path, text="Text"):
    (base / path).parent.mkdir(parents=True, exist_ok=True)
    (base / path).write_text(f"<html><body><h1>{text}</h1><p>{text}</p></body></html>", "utf-8")
page("Fanfiction/Einzelstern/Weitere Versionen/Einzelstern - Anonym (53112070).html")
for path, title in (("01 - Anfang", "Anfang"), ("02 - Ende", "Ende"), ("Kurzgeschichten/Bonus", "Bonus")):
    epub(f"Reihen/Meine Serie/{path}.epub", title, "Testautorin")
epub("Reihen/Zwei Formate/Zwei Formate.epub", "Zwei Formate", "Testautorin")
page("Reihen/Zwei Formate/Zwei Formate.html")
page("Reihen/Nurhtml/Nurhtml.html")
# Serie mit EPUB als Hauptdatei und Fassungen, deren Zusatz hinter der Archivnummer steht
for number, title in (("01", "Neumond"), ("02", "Vollmond")):
    name = f"{number} - {title} - Anonym (5311208{number[1]})"
    epub(f"Fanfiction/Mondreihe/{name}.epub", title, "Anonym", body=box(["Luna"]))
    epub(f"Fanfiction/Mondreihe/Weitere Versionen/{name} (ohne Cover).epub", title, "Anonym", body=box(["Luna"]))
    page(f"Fanfiction/Mondreihe/Weitere Versionen/{name}.html")
