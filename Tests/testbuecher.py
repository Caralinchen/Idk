"""Erzeugt zwei kleine EPUB-Dateien für den Servertest."""
import pathlib, sys, zipfile

def epub(path, title, author, extra=""):
    path = pathlib.Path(sys.argv[1]) / path
    path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(path, "w") as z:
        z.writestr("mimetype", "application/epub+zip")
        z.writestr("META-INF/container.xml", '<?xml version="1.0"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="c.opf" media-type="application/oebps-package+xml"/></rootfiles></container>')
        z.writestr("c.opf", f'<?xml version="1.0"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="u"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf"><dc:title>{title}</dc:title><dc:creator>{author}</dc:creator><dc:language>de</dc:language>{extra}</metadata><manifest><item id="a" href="a.xhtml" media-type="application/xhtml+xml"/></manifest><spine><itemref idref="a"/></spine></package>')
        z.writestr("a.xhtml", '<html xmlns="http://www.w3.org/1999/xhtml"><head><title>a</title></head><body><p>Testseite</p></body></html>')

epub("J. K. Rowling/Band 1/hp1.epub", "Harry Potter und der Stein der Weisen", "J. K. Rowling",
     '<dc:identifier id="u">urn:isbn:9783551551672</dc:identifier><meta property="belongs-to-collection" id="c">Harry Potter</meta><meta refines="#c" property="collection-type">series</meta><meta refines="#c" property="group-position">1</meta>')
epub("Testautor/Testreihe/Band 3 - Ein erfundenes Testbuch/buch.epub", "Ein erfundenes Testbuch", "Testautor")
