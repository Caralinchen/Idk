using System.IO.Compression; using System.Net; using System.Text; using System.Xml.Linq;
using Jellyfin.Plugin.Buecher; using Jellyfin.Plugin.Buecher.Dnb; using Jellyfin.Plugin.Buecher.Epub; using Jellyfin.Plugin.Buecher.Series; using Jellyfin.Plugin.Buecher.Configuration;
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
var asm=typeof(Plugin).Assembly; Eq("configseite",asm.GetManifestResourceNames().Contains("Jellyfin.Plugin.Buecher.Configuration.configPage.html"),true);
foreach(var t in asm.GetTypes()) _=t.GetInterfaces();
Console.WriteLine($"{ok} ok, {bad} Fehler"); Console.WriteLine(string.Join("\n",asm.GetReferencedAssemblies().Where(a=>a.Name!.StartsWith("Media")||a.Name.StartsWith("Jelly")))); Directory.Delete(root,true);
return bad == 0 ? 0 : 1;
class Fake(Func<string,string> f):HttpMessageHandler,IHttpClientFactory{public HttpClient CreateClient(string n)=>new(this,false);protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken c)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(f(r.RequestUri!.AbsoluteUri),Encoding.UTF8)});}
