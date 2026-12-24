using System.IO.Compression; using System.Net; using System.Text; using System.Xml.Linq;
using Jellyfin.Plugin.Buecher; using Jellyfin.Plugin.Buecher.Dnb; using Jellyfin.Plugin.Buecher.Epub; using Jellyfin.Plugin.Buecher.OpenLibrary; using Jellyfin.Plugin.Buecher.Html; using Jellyfin.Plugin.Buecher.Reading; using Jellyfin.Plugin.Buecher.Series; using Jellyfin.Plugin.Buecher.Configuration;
using MediaBrowser.Controller.Entities; using MediaBrowser.Controller.Providers; using MediaBrowser.Model.Entities;
int ok=0, bad=0;
void Eq(string what, object? got, object? want){ if(Equals(got,want)) ok++; else {bad++; Console.WriteLine($"FEHLER {what}: '{got}' statt '{want}'");} }
void S(string path, bool own, string? want, params string[] authors){ var r=SeriesParser.Parse(path,own,authors); Eq(path, r is null?null:FormattableString.Invariant($"{r.Series}|{r.Volume}|{r.Title}"), want); }
S("Markus Heitz/Die Zwerge/03 - Die Rache der Zwerge.epub",false,"Die Zwerge|3|Die Rache der Zwerge");
S("Markus Heitz/Die Zwerge/Band 3 - Die Rache der Zwerge/buch.epub",true,"Die Zwerge|3|Die Rache der Zwerge");
S("Markus Heitz/Die Zwerge/Die Zwerge Band 3.epub",false,"Die Zwerge|3|");
S("Markus Heitz/Die Rache der Zwerge (Die Zwerge, Band 3).epub",false,"Die Zwerge|3|Die Rache der Zwerge");
S("Markus Heitz/Die Rache der Zwerge (Die Zwerge 3).epub",false,null);
S("Markus Heitz/Die Zwerge - Bd. 3 - Die Rache der Zwerge.epub",false,"Die Zwerge|3|Die Rache der Zwerge");
S("Heitz, Markus/Heitz, Markus - Die Zwerge 03 - Die Rache der Zwerge.epub",false,"Die Zwerge|3|Die Rache der Zwerge");
S("Harry Potter/01. Der Stein der Weisen.epub",false,"Harry Potter|1|Der Stein der Weisen");
S("Markus Heitz/01 - Die Zwerge.epub",false,null,"Markus Heitz");
S("Heitz, Markus/01 - Die Zwerge.epub",false,null,"Markus Heitz");
S("Autor/Reihe/02,5 - Zwischenband.epub",false,"Reihe|2.5|Zwischenband");
S("George Orwell/1984.epub",false,null); S("George Orwell/1984/1984.epub",true,null);
S("Ray Bradbury/Fahrenheit 451.epub",false,null); S("Ray Bradbury/Fahrenheit 451 - Roman.epub",false,null);
S("Bernhard Aichner/13 Stufen.epub",false,null); S("X/Das Dschungelbuch 2 - Neu.epub",false,null);
S("X/Der erste Teil (1998).epub",false,null); S("X/Handbuch 3 - Technik.epub",false,null);
S("X/Reihe/04 - Titel (2019).epub",false,"Reihe|4|Titel"); S("X/Titel (Reihe #7).epub",false,"Reihe|7|Titel");
S("X/Reihe/Titel (Band 2).epub",false,"Reihe|2|Titel"); S("X/Das Buch der Wunder.epub",false,null);
S("X/Reihe/Reihe - 05 - Titel.epub",false,"Reihe|5|Titel"); S("X/Reihe/Reihe #5.epub",false,"Reihe|5|");
S("X/Buch 7 Geheimnisse.epub",false,null); S("X/Der 100-Jährige.epub",false,null);
Eq("isbn",IsbnTools.Normalize("urn:isbn:978-3-551-55167-2"),"9783551551672"); Eq("isbn bad",IsbnTools.Normalize("9783551551673"),null); Eq("isbn10",IsbnTools.Normalize("3551551677"),"3551551677"); Eq("uuid",IsbnTools.Normalize("urn:uuid:12345"),null);

string F(string tag,params string[] sf)=>$"<datafield tag=\"{tag}\" ind1=\" \" ind2=\" \">"+string.Concat(sf.Select(x=>$"<subfield code=\"{x[0]}\">{WebUtility.HtmlEncode(x[1..])}</subfield>"))+"</datafield>";
string R(string id,params string[] f)=>$"<record xmlns=\"http://www.loc.gov/zing/srw/\"><recordData><record xmlns=\"http://www.loc.gov/MARC21/slim\" type=\"Bibliographic\"><controlfield tag=\"001\">{id}</controlfield>{string.Concat(f)}</record></recordData></record>";
string W(params string[] r)=>$"<searchRetrieveResponse xmlns=\"http://www.loc.gov/zing/srw/\"><records>{string.Concat(r)}</records></searchRetrieveResponse>";
var hoer=R("1264423144",F("041","ager"),F("100","aHeitz, Markus","4aut"),F("245","a\u0098Die\u009c Rache der Zwerge","cMarkus Heitz ; gelesen von Johannes Steck"),F("300","a1 Online-Ressource (4 CDs, 1497 min)"),F("655","aHörbuch"),F("800","aHeitz, Markus","tZwerge","vBand 3"));
var hoer2=R("1185137319",F("020","a9783844918892"),F("041","ager"),F("100","aHeitz, Markus","4aut"),F("245","a\u0098Die\u009c Rache der Zwerge"),F("264","aHamburg","bTIDE exklusiv","c2019"),F("300","aOnline-Ressource"),F("490","aDie Zwerge","v3"),F("830","aDie Zwerge","v3"),F("856","uhttps://services.dnb.de/plus/idn/1185137319/blurb/"),F("856","uhttp://www.hoerbuch-hamburg.de"));
var comic=R("1248146530",F("020","a9783868695441"),F("041","ager"),F("100","aKrehl, Yann","4aut"),F("245","a\u0098Die\u009c Feuerklinge","bnach dem Bestseller von Markus Heitz"),F("264","bSplitter","c10/2022"),F("300","a73 Seiten"),F("490","aDie Zwerge","vBand 4"),F("655","aComic"),F("700","aRossié, Che","4art"),F("800","aKrehl, Yann","t\u0098Die\u009c Zwerge","vBand 4"),F("926","aXQM","xGraphic Novel / Comic / Manga: Fantasy, Esoterik"));
var potter=R("958577617",F("020","a9783551551672"),F("020","a3551551677"),F("041","ager","heng"),F("100","aRowling, J. K.","4aut"),F("245","aHarry Potter und der Stein der Weisen","cJoanne K. Rowling. Aus dem Engl. von Klaus Fritz"),F("264","aHamburg","bCarlsen","c1998"),F("700","aRowling, J. K.","tHarry Potter and the philosopher's stone"),F("856","uhttps://services.dnb.de/plus/idn/958577617/blurb/"));
var buch=R("1",F("041","ager"),F("100","aHeitz, Markus","4aut"),F("245","a\u0098Die\u009c Rache der Zwerge","bRoman"),F("264","bPiper","c2005"),F("300","a650 S."),F("490","aPiper Taschenbuch","v8000"),F("926","aFMB","xEpische Fantasy (High Fantasy) / Heroische Fantasy"),F("926","a5AL","xempfohlenes Alter"));
var recs=DnbRecord.ParseResponse(XDocument.Parse(W(hoer,hoer2,comic,potter,buch)));
Eq("anzahl",recs.Count,5); Eq("titel",recs[0].Title,"Die Rache der Zwerge"); Eq("audio",recs[0].IsAudio,true); Eq("audio2",recs[1].IsAudio,true); Eq("comic",recs[2].IsComic&&!recs[2].IsAudio,true);
Eq("reihe",recs[2].Series+recs[2].Volume,"Die Zwerge4"); Eq("jahr",recs[2].Year,2022); Eq("isbn",recs[3].Isbn,"9783551551672"); Eq("verlagsreihe",recs[4].Series,null); Eq("genres",string.Join(",",recs[4].Genres),"Epische Fantasy (High Fantasy),Heroische Fantasy"); Eq("personen",string.Join(",",recs[3].People.Select(p=>p.Name)),"J. K. Rowling");
Eq("pick",DnbProvider.Pick(recs,"Die Rache der Zwerge","Markus Heitz","x.epub")?.Id,"1"); Eq("pick falsch",DnbProvider.Pick(recs,"Die Rache der Zwerge","Anna Muster","x.epub"),null);
Eq("blurb",DnbRecord.CleanBlurb("<html><head><title>T</title></head><body><p>Ein erster Absatz &amp; mehr dar&uuml;ber.</p><p>Und hier folgt der zweite.</p>Quelle/Source: <a href='x'>buchhandel.de</a></body></html>"),"Ein erster Absatz & mehr darüber.\n\nUnd hier folgt der zweite.");

// EPUB + Provider, komplett mit nachgestelltem Netz
var root=Directory.CreateTempSubdirectory().FullName; 
string Epub(string rel,string meta){var p=Path.Combine(root,rel);Directory.CreateDirectory(Path.GetDirectoryName(p)!);using var z=ZipFile.Open(p,ZipArchiveMode.Create);using(var w=new StreamWriter(z.CreateEntry("META-INF/container.xml").Open()))w.Write("<container><rootfiles><rootfile full-path=\"OPS/c.opf\"/></rootfiles></container>");using(var w=new StreamWriter(z.CreateEntry("OPS/c.opf").Open()))w.Write($"<package xmlns=\"http://www.idpf.org/2007/opf\"><metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">{meta}</metadata></package>");return p;}
var hp=Epub("J. K. Rowling/Band 1/hp.epub","<dc:title>HP</dc:title><dc:creator>Rowling, J. K.</dc:creator><dc:identifier>urn:isbn:9783551551672</dc:identifier><meta property=\"belongs-to-collection\" id=\"c\">Harry Potter</meta><meta refines=\"#c\" property=\"collection-type\">series</meta><meta refines=\"#c\" property=\"group-position\">1</meta>");
var e=EpubInfo.TryRead(hp)!; Eq("epub",$"{e.Title}|{e.Authors[0]}|{e.Isbn}|{e.Series}|{e.Volume}","HP|J. K. Rowling|9783551551672|Harry Potter|1");
var net=new Fake(u=>u.Contains("blurb")?"<p>Ein Klappentext, der lang genug ist, um übernommen zu werden.</p>":u.Contains("9783551551672")?W(potter):u.Contains("tit%3D")?W(hoer,hoer2,buch):W());
var prov=new DnbProvider(new DnbClient(net),net);
var m=await prov.GetMetadata(new BookInfo{Path=hp,Name="hp"},default); Eq("isbn-treffer",$"{m.HasMetadata}|{m.Item?.Name}|{m.Item?.Overview?.Length>40}|{m.Item?.ProviderIds["DNB"]}|{m.People?.Count}","True|Harry Potter und der Stein der Weisen|True|958577617|1");
var z3=Epub("Markus Heitz/Die Zwerge/03 - Die Rache der Zwerge.epub","<dc:title>Die Rache der Zwerge</dc:title><dc:creator>Markus Heitz</dc:creator>"); Epub("Markus Heitz/Die Zwerge/01 - Die Zwerge.epub","");
m=await prov.GetMetadata(new BookInfo{Path=z3,Name="x"},default); Eq("titel-treffer",m.Item?.ProviderIds["DNB"],"1");
m=await prov.GetMetadata(new BookInfo{Path="/x/y.pdf",Name="Irgendwas"},default); Eq("ohne autor kein treffer",m.HasMetadata,false);
Eq("suche",(await prov.GetSearchResults(new BookInfo{Name="Die Rache der Zwerge"},default)).Count(),1);
var b=new Book{Path=z3,Name="Die Rache der Zwerge",SeriesName="Die Zwerge"}; Eq("apply",SeriesProvider.Apply(b,root,new PluginConfiguration()),true); Eq("sort",$"{b.SeriesName}|{b.IndexNumber}|{b.ForcedSortName}","Die Zwerge|3|Die Zwerge 003 Die Rache der Zwerge"); Eq("stabil",SeriesProvider.Apply(b,root,new PluginConfiguration()),false);
Epub("Markus Heitz/Oneiros.epub","<dc:creator>Markus Heitz</dc:creator>"); Epub("Markus Heitz/Exkarnation.epub","<dc:creator>Markus Heitz</dc:creator>");
b=new Book{Path=Path.Combine(root,"Markus Heitz/Oneiros.epub"),Name="Oneiros",SeriesName="Markus Heitz"}; SeriesProvider.Apply(b,root,new PluginConfiguration()); Eq("autor ist keine reihe",b.SeriesName,null);
// Englische Bücher
Eq("sprache isbn",BookLanguage.IsGerman("en","9783551551672"),true); Eq("sprache en",BookLanguage.IsGerman("en-GB",null),false); Eq("sprache de",BookLanguage.IsGerman("de",null),true); Eq("sprache isbn en",BookLanguage.IsGerman(null,"9780747532699"),false); Eq("sprache unklar",BookLanguage.IsGerman(null,null),null);
S("A/The Fifth Elephant (Discworld, Book 24).epub",false,"Discworld|24|The Fifth Elephant"); S("A/Discworld/Book 3 - Equal Rites.epub",false,"Discworld|3|Equal Rites"); S("A/The Notebook 2.epub",false,null);
Eq("reihe ol",OpenLibraryBook.ParseSeries("Harry Potter, #1"),((string?)"Harry Potter",(int?)1)); Eq("reihe ol2",OpenLibraryBook.ParseSeries("Discworld ; bk. 3"),((string?)"Discworld",(int?)3)); Eq("reihe ol3",OpenLibraryBook.ParseSeries("Penguin Classics no. 12"),((string?)null,(int?)null)); Eq("reihe ol4",OpenLibraryBook.ParseSeries("A Novel"),((string?)null,(int?)null));
Eq("beschreibung",OpenLibraryBook.CleanDescription("A **great** book about [whales](http://x) and the wide sea.\r\n\r\n([source][1])\r\n\r\n----------\r\nAlso contained in: X\r\n\r\n[1]: http://y"),"A great book about whales and the wide sea.");
const string edition="{\"key\":\"/books/OL25726767M\",\"title\":\"Harry Potter and the Philosopher's Stone\",\"publishers\":[\"Bloomsbury Publishing\"],\"series\":[\"Harry Potter, #1\"],\"covers\":[7355968,-1],\"isbn_13\":[\"9780747532699\"],\"languages\":[{\"key\":\"/languages/eng\"}],\"publish_date\":\"1997\",\"works\":[{\"key\":\"/works/OL82563W\"}],\"description\":{\"type\":\"/type/text\",\"value\":\"An invented description that is long enough to be used here.\"}}";
const string work="{\"title\":\"x\",\"authors\":[{\"author\":{\"key\":\"/authors/OL23919A\"}}],\"subjects\":[\"Fantasy\",\"Magic\",\"MAGIA\",\"Juvenile fiction\"]}";
const string search="{\"docs\":[{\"title\":\"Harry Potter Collection\",\"author_name\":[\"J. K. Rowling\"],\"cover_edition_key\":\"OL1M\"},{\"title\":\"Harry Potter and the Philosopher's Stone\",\"author_name\":[\"J. K. Rowling\"],\"first_publish_year\":1997,\"editions\":{\"docs\":[{\"key\":\"/books/OL25726767M\",\"title\":\"Harry Potter and the Sorcerer's Stone\"}]}}]}";
var calls=new List<string>(); var net2=new Fake(u=>{calls.Add(u);return u.Contains("search.json")?search:u.Contains("/authors/")?"{\"name\":\"J. K. Rowling\"}":u.Contains("/works/")?work:edition;});
var ol=new OpenLibraryProvider(new OpenLibraryClient(net2),net2,Microsoft.Extensions.Logging.Abstractions.NullLogger<OpenLibraryProvider>.Instance);
m=await ol.GetMetadata(new BookInfo{Path="/x/a.pdf",Name="x",ProviderIds={["ISBN"]="9780747532699"}},default);
Eq("ol isbn",$"{m.Item?.Name}|{m.Item?.SeriesName}|{m.Item?.IndexNumber}|{m.Item?.ProductionYear}|{string.Join(",",m.Item?.Genres??[])}|{m.People?[0].Name}|{m.Item?.Overview?.Length>40}","Harry Potter and the Philosopher's Stone|Harry Potter|1|1997|Fantasy,Children's Fiction|J. K. Rowling|True");
var en=Epub("J. K. Rowling/en.epub","<dc:title>Harry Potter and the Philosopher's Stone</dc:title><dc:creator>J. K. Rowling</dc:creator><dc:language>en</dc:language>");
m=await ol.GetMetadata(new BookInfo{Path=en,Name="x"},default); Eq("ol titel",m.Item?.ProviderIds["OpenLibraryEdition"],"OL25726767M"); Eq("ol titel ohne isbn",m.Item?.ProviderIds.ContainsKey("ISBN"),false);
var alt=new OpenLibraryHit("1984",null,"OL2M",["George Orwell"],1949,["Nineteen Eighty-Four"]); Eq("alternativtitel",OpenLibraryProvider.Pick([new("Nineteen Eighty-Four",null,"OL3M",["Jemand Anders"],2000,[]),alt],"Nineteen Eighty-Four","George Orwell")?.EditionId,"OL2M");
Epub("Englisch/a.epub",""); Epub("Englisch/b.epub",""); b=new Book{Path=Path.Combine(root,"Englisch/a.epub"),Name="a",SeriesName="Englisch"}; SeriesProvider.Apply(b,root,new PluginConfiguration()); Eq("sammelordner",b.SeriesName,null);
Epub("Autor/Reihe/a.epub",""); Epub("Autor/Reihe/b.epub",""); b=new Book{Path=Path.Combine(root,"Autor/Reihe/a.epub"),Name="a",SeriesName="Reihe"}; SeriesProvider.Apply(b,root,new PluginConfiguration()); Eq("reihe bleibt",b.SeriesName,"Reihe");
m=await prov.GetMetadata(new BookInfo{Path=en,Name="x"},default); Eq("dnb laesst englisch aus",m.HasMetadata,false);
calls.Clear(); m=await ol.GetMetadata(new BookInfo{Path=hp,Name="x"},default); Eq("ol laesst deutsch aus",$"{m.HasMetadata}{calls.Count}","False0");
b=new Book{Name="x"}; b.SetProviderId("OpenLibraryEdition","OL25726767M"); var im=(await new OpenLibraryImageProvider(new OpenLibraryClient(net2),net2).GetImages(b,default)).ToList(); Eq("cover",$"{im.Count}{im[0].Url}","1https://covers.openlibrary.org/b/id/7355968-L.jpg");
Directory.CreateDirectory(Path.Combine(root,"conf/DeutscheBuecher/Lesestand")); var uid=Guid.NewGuid(); var iid=Guid.NewGuid();
File.WriteAllText(Path.Combine(root,$"conf/DeutscheBuecher/Lesestand/{uid:N}.json"),"{\"abc\":{\"Position\":\"7\",\"Percent\":50}}");
var paths=System.Reflection.DispatchProxy.Create<MediaBrowser.Common.Configuration.IApplicationPaths,FakePaths>(); ((FakePaths)(object)paths).Folder=Path.Combine(root,"conf");
var store=new Jellyfin.Plugin.Buecher.Reading.ProgressStore(paths); Eq("lesestand umgezogen",store.Get(uid)["abc"].Position,"7"); store.Set(uid,iid,"9",60); Eq("lesestand neu",store.Get(uid).Count,2);
S("Comic/Batman/Batman 046.cbr",false,"Batman|46|"); S("Comic/Superman 1968/Superman 1968-17.cbr",false,"Superman 1968|17|"); S("Comic/Futurama/Futurama 047 (2012).cbr",false,"Futurama|47|"); S("Comic/Asterix und Obelix/Asterix 451.cbr",false,null);
// CBR
if(Environment.GetEnvironmentVariable("RARDIR") is { Length:>0 } rd){ var rb=new RarBook(Path.Combine(root,"rar")); foreach(var n in new[]{"normal.cbr","solid.cbr"}){ var p=Path.Combine(rd,n); var (kind,fs)=BookFiles.Inspect(p); Eq(n,$"{kind}{fs.Count}","comic3"); foreach(var x in fs) Eq(n+x.Name,rb.Read(p,n,x.Name)?.SequenceEqual(File.ReadAllBytes(Path.Combine(rd,x.Name))),true); Eq(n+" fehlt",rb.Read(p,n,"nix.jpg"),null);} Eq("solid zwischenspeicher",Directory.GetFiles(Path.Combine(root,"rar","solid.cbr")).Length,4); rb.Forget("solid.cbr"); Eq("aufgeraeumt",Directory.Exists(Path.Combine(root,"rar","solid.cbr")),false); File.WriteAllText(Path.Combine(root,"kaputt.cbr"),"Rar!kaputt"); Eq("kaputt",BookFiles.Inspect(Path.Combine(root,"kaputt.cbr")).Kind,"unknown"); } else Console.WriteLine("RAR-Tests ausgelassen");
// HTML-Bücher
string W2(string rel,string text,int cp=65001){var p=Path.Combine(root,"h",rel);Directory.CreateDirectory(Path.GetDirectoryName(p)!);Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);File.WriteAllBytes(p,Encoding.GetEncoding(cp).GetBytes(text));return p;}
var h1=W2("alt.html","<html lang=\"de\"><head><title>Über  Bäume &amp; Moor</title><meta name=\"author\" content=\"Lindqvist, Mara\"><meta http-equiv=\"Content-Type\" content=\"text/html; charset=windows-1252\"></head><body>Grüße „dir“</body></html>",1252);
e=EpubInfo.TryRead(h1)!; Eq("html kopf",$"{e.Title}|{e.Authors[0]}|{e.Language}","Über Bäume & Moor|Mara Lindqvist|de"); Eq("html umlaute",Encoding.UTF8.GetString(HtmlBook.Read(h1,"alt.html")!).Contains("Grüße „dir“"),true);
S("Fanfiction/yours_to_keep/Weitere Versionen/01 - aching for you - Anonymous (53112061).html",false,"yours to keep|1|aching for you"); S("Fanfiction/yours_to_keep/Weitere Versionen/02 - right into place (35 hours) - Anonymous (53458753).html",false,"yours to keep|2|right into place (35 hours)"); S("Fanfiction/After_Marriage/Weitere Versionen/After Marriage - HakuNiji (59019949).html",true,null);
var ao=W2("After Dusk - Jemand (59019949).html","<html><head><title>After Dusk - Jemand - Fandom</title></head><body><p>Posted originally on the <a href=\"http://archiveofourown.org/\">Archive of Our Own</a></p><dl class=\"tags\"><dt>Language:</dt><dd>English</dd></dl><h1>After &amp; Dusk</h1><div class=\"byline\">by <a rel=\"author\" href=\"x\">Jemand</a></div><p>Summary</p><blockquote class=\"userstuff\"><p>Erster <i>Absatz</i>.</p><p>Zweiter.</p></blockquote></body></html>");
e=EpubInfo.TryRead(ao)!; Eq("ao3",$"{e.Title}|{e.Authors[0]}|{e.Language}|{e.Overview}|{e.IsFanfiction}","After & Dusk|Jemand|en|Erster Absatz.\n\nZweiter.|True");
var ao2=W2("05 - come back (every time) - Anonymous (53813122).html","<html><body>archiveofourown.org</body></html>"); e=EpubInfo.TryRead(ao2)!; Eq("ao3 dateiname",$"{e.Title}|{e.Authors[0]}","come back (every time)|Anonymous");
Eq("ohne angabe",HtmlBook.Decode(Encoding.Latin1.GetBytes("<p>Käse</p> und noch viel mehr")),"<p>Käse</p> und noch viel mehr");
var ix=W2("Buch/index.html","<a href=\"k2.html#a\">2</a><a href='teil%201/k1.html'>1</a><a href=\"../alt.html\">x</a><a href=\"https://x.y/z.html\">y</a>"); W2("Buch/k2.html","zwei"); W2("Buch/teil 1/k1.html","eins"); W2("Buch/geheim.html","nein"); W2("Buch/bild.png","p"); W2("Seite_files/f.html","f");
Eq("kapitel",string.Join(",",HtmlBook.Chapters(ix).Select(k=>k.Name)),"index.html,k2.html,teil 1/k1.html"); Eq("bild",HtmlBook.Read(ix,"bild.png")?.Length,1); Eq("fremd",HtmlBook.Read(ix,"geheim.html"),null); Eq("ausbruch",HtmlBook.Read(ix,"../alt.html"),null); Eq("absolut",HtmlBook.Read(ix,"/etc/hostname"),null);
Eq("ist buch",string.Join(",",new[]{"alt.html","Buch/index.html","Buch/k2.html","Buch/teil 1/k1.html","Seite_files/f.html"}.Select(x=>HtmlBookResolver.IsBook(Path.Combine(root,"h",x)))),"True,True,False,False,False");
XDocument.Parse(Encoding.UTF8.GetString(HtmlBook.Read(ix,"buecherregal-inhalt.opf")!));
Eq("web skript",System.Text.RegularExpressions.Regex.IsMatch(WebClientFilter.AddScript("<!doctype html><html><head><title>x</title></head>"),"<head><script src=\"../Buecher/Datei/jellyfin.js"),true); Eq("web config",WebClientFilter.AddPlayer("{\"plugins\":[\"a/plugin\"],\"themes\":[{\"name\":\"Ü\"}]}").Contains("buecherregalPlayer"),true); var einmal=WebClientFilter.AddPlayer("{\"plugins\":[]}"); Eq("nur einmal",ReferenceEquals(WebClientFilter.AddPlayer(einmal),einmal),true);
Eq("ticks",$"{ReadingPosition.Ticks(0)} {ReadingPosition.Ticks(0.000001)} {ReadingPosition.Ticks(50)} {ReadingPosition.Ticks(100)}","0 1 5000000 10000000");
var bremse=new Slow(); Eq("pause bei 429",await new PoliteFetcher(bremse).GetAsync("https://x.invalid/",default),"ok"); Eq("versuche",bremse.N,2);
var asm=typeof(Plugin).Assembly; Eq("configseite",asm.GetManifestResourceNames().Contains("Jellyfin.Plugin.Buecher.Configuration.configPage.html"),true);
foreach(var t in asm.GetTypes()) _=t.GetInterfaces();
Console.WriteLine($"{ok} ok, {bad} Fehler"); Console.WriteLine(string.Join("\n",asm.GetReferencedAssemblies().Where(a=>a.Name!.StartsWith("Media")||a.Name.StartsWith("Jelly")))); Directory.Delete(root,true);
return bad == 0 ? 0 : 1;
class Fake(Func<string,string> f):HttpMessageHandler,IHttpClientFactory{public HttpClient CreateClient(string n)=>new(this,false);protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken c)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(f(r.RequestUri!.AbsoluteUri),Encoding.UTF8)});}

public class FakePaths:System.Reflection.DispatchProxy{public string Folder="";protected override object? Invoke(System.Reflection.MethodInfo? m,object?[]? a)=>Folder;}

class Slow:HttpMessageHandler,IHttpClientFactory{public int N;public HttpClient CreateClient(string n)=>new(this,false);protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken c){var m=new HttpResponseMessage(++N==1?HttpStatusCode.TooManyRequests:HttpStatusCode.OK){Content=new StringContent("ok")};if(N==1)m.Headers.RetryAfter=new(TimeSpan.FromSeconds(1));return Task.FromResult(m);}}
