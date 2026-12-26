(() => {
// Meldet das Bücherregal in der Jellyfin-Oberfläche als Abspieler für Bücher an.
// Jellyfin nimmt den Abspieler mit der kleinsten Priorität, die eingebauten haben 1.
// Browser halten oft eine alte config.json fest, in der dieser Abspieler noch fehlt.
// Jellyfin lädt sie mehrmals per XMLHttpRequest. Eine eigene Adresse umgeht jedes Mal den alten Stand.
{
    const open = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function (method, url, ...rest) {
        if (/(^|\/)config\.json$/.test(String(url))) {
            url = url + '?buecherregal=' + Date.now();
        }
        return open.call(this, method, url, ...rest);
    };
}

// Auf der Buchseite gewählte Fassungen, bis die Seite neu geladen wird.
const chosen = new Map();

document.addEventListener('viewshow', async e => {
    const page = e.target;
    if (page?.id !== 'itemDetailPage') return;
    page.querySelectorAll('.buecherVersionen, .buecherTags, .buecherKommentare, .buecherNachbarn').forEach(x => x.remove());
    page.classList.remove('buecherMitTags', 'buecherGenresDoppelt');
    page.buecherWaechter?.disconnect();
    const id = new URLSearchParams(location.hash.split('?')[1]).get('id'), api = window.ApiClient;
    if (!id || !api?.getCurrentUserId()) return;
    const mark = page.buecherAnfrage = {}, current = () => page.buecherAnfrage === mark;
    try {
        const item = await api.getItem(api.getCurrentUserId(), id);
        if (item.Type !== 'Book') return;
        const list = await api.getJSON(api.getUrl('Buecher/Versionen/' + id));
        if (!current()) return;
        if (list.Versions.length > 1) versionMenu(page, id, list);
        comments(page, api, item, current);
        if (list.Features.NextPart) neighbours(page, api, id, item, current);
        let details = list.Details;
        const pdf = list.Versions.find(v => v.Name.startsWith('PDF'));
        if (!details.length && pdf) details = await pdfDetails(api, id, pdf.Id);
        if (current() && details.length) tagRows(page, item, details, current, list.Features.ReadingTime);
    } catch (error) {
        console.warn('Bücherregal: Angaben nicht geladen', error);
    }
}, true);

// Kommentare aller Benutzer auf der Buchseite.
async function comments(page, api, item, current) {
    const de = (document.documentElement.lang || navigator.language || '').toLowerCase().startsWith('de');
    const t = de ? { title: 'Kommentare', hint: 'Dein Kommentar für alle Benutzer', send: 'Veröffentlichen', spoiler: 'Enthält Spoiler', show: 'Spoiler anzeigen', later: 'Liegt weiter hinten im Buch. Trotzdem anzeigen', none: 'Noch keine Kommentare.', edit: 'Bearbeiten', save: 'Speichern', cancel: 'Abbrechen', del: 'Löschen', sure: 'Wirklich löschen?', edited: 'geändert', failed: 'Das hat nicht geklappt. Bitte noch einmal versuchen.', at: 'bei' }
        : { title: 'Comments', hint: 'Your comment for all users', send: 'Post', spoiler: 'Contains spoilers', show: 'Show spoiler', later: 'From later in the book. Show anyway', none: 'No comments yet.', edit: 'Edit', save: 'Save', cancel: 'Cancel', del: 'Delete', sure: 'Really delete?', edited: 'edited', failed: 'That did not work. Please try again.', at: 'at' };
    const url = path => api.getUrl('Buecher/Kommentare/' + item.Id + (path || ''));
    const call = (type, path, body) => api.ajax({ type, url: url(path), dataType: 'json', ...(body ? { data: JSON.stringify(body), contentType: 'application/json' } : {}) });
    let list;
    // Abgeschaltet oder nicht erlaubt: dann erscheint hier nichts.
    try { list = await call('GET'); } catch { return; }
    if (!current()) return;
    const box = document.createElement('div');
    box.className = 'verticalSection buecherKommentare';
    box.style.cssText = 'max-width:60em;margin:1.5em 0';
    box.innerHTML = '<h2 class="sectionTitle"></h2><form><div class="inputContainer"><textarea is="emby-textarea" class="emby-textarea" rows="2" maxlength="2000"></textarea></div>'
        + '<div style="display:flex;gap:1em;align-items:center;flex-wrap:wrap"><button is="emby-button" type="submit" class="raised button-submit emby-button"><span></span></button>'
        + '<label style="display:flex;gap:.5em;align-items:center"><input type="checkbox" style="width:1.2em;height:1.2em"><span></span></label></div><p role="status"></p></form><div class="liste"></div>';
    const form = box.querySelector('form'), text = box.querySelector('textarea'), spoiler = box.querySelector('input'), status = box.querySelector('[role=status]'), all = box.querySelector('.liste');
    text.placeholder = t.hint;
    text.setAttribute('aria-label', t.hint);
    form.querySelector('button span').textContent = t.send;
    form.querySelector('label span').textContent = t.spoiler;
    const el = (tag, content, style) => { const n = document.createElement(tag); if (content) n.textContent = content; if (style) n.style.cssText = style; return n; };
    const link = (label, action) => {
        const b = el('button', label, 'background:none;border:0;padding:.5em .8em .5em 0;color:inherit;font:inherit;font-size:.9em;text-decoration:underline;cursor:pointer');
        b.type = 'button';
        b.addEventListener('click', () => action(b));
        return b;
    };
    const run = async (...what) => {
        try { list = await call(...what); status.textContent = ''; draw(); return true; } catch { status.textContent = t.failed; return false; }
    };
    const read = item.UserData?.Played ? 100 : (item.UserData?.PlaybackPositionTicks || 0) / 1e5;
    function draw() {
        box.querySelector('h2').textContent = t.title + (list.length ? ` (${list.length})` : '');
        all.replaceChildren(...(list.length ? list.map(c => {
            const row = el('div', '', 'padding:.8em 0;border-top:1px solid rgba(128,128,128,.35)'), body = el('div'), said = el('div', c.Text, 'white-space:pre-wrap;overflow-wrap:anywhere;margin:.3em 0');
            // Zitat der Textstelle, zu der der Kommentar gehört.
            if (c.Quote) body.append(el('blockquote', c.Quote, 'margin:.4em 0;padding-left:.7em;border-left:3px solid #c5871a;opacity:.85;overflow-wrap:anywhere;display:-webkit-box;-webkit-line-clamp:4;-webkit-box-orient:vertical;overflow:hidden'));
            body.append(said);
            const place = c.Percent == null ? '' : `, ${t.at} ${Math.round(c.Percent)} %`;
            row.className = 'buecherKommentar';
            row.append(el('strong', c.User), el('span', ` · ${new Date(c.Created).toLocaleDateString(de ? 'de' : undefined)}${place}${c.Edited ? ', ' + t.edited : ''}`, 'opacity:.75;font-size:.9em'));
            const covered = !c.Own && (c.Spoiler || (c.Percent ?? 0) > read + 0.5);
            const wrap = el('div');
            wrap.append(covered ? link(c.Spoiler ? t.show : t.later, () => wrap.replaceChildren(body)) : body);
            row.append(wrap);
            if (c.Own) row.append(link(t.edit, () => {
                const field = el('textarea', '', 'width:100%;box-sizing:border-box'), save = link(t.save, () => field.value.trim() && run('PUT', '/' + c.Id, { Text: field.value, Spoiler: c.Spoiler }));
                field.className = 'emby-textarea';
                field.rows = 3;
                field.maxLength = 2000;
                field.value = c.Text;
                field.setAttribute('aria-label', t.edit);
                wrap.replaceChildren(field, save, link(t.cancel, draw));
                field.focus();
            }));
            if (c.CanDelete) row.append(link(t.del, b => { if (b.dataset.sicher) return run('DELETE', '/' + c.Id); b.dataset.sicher = '1'; b.textContent = t.sure; }));
            return row;
        }) : [el('p', t.none, 'opacity:.75')]));
    }
    form.addEventListener('submit', async e => {
        e.preventDefault();
        if (!text.value.trim()) return text.focus();
        if (await run('POST', '', { Text: text.value, Spoiler: spoiler.checked })) { text.value = ''; spoiler.checked = false; }
    });
    draw();
    page.querySelector('.itemDetailsGroup').after(box);
}

// "Teil 2 von 75" mit Vor und Zurück auf der Buchseite.
async function neighbours(page, api, id, item, current) {
    const near = await api.getJSON(api.getUrl('Buecher/Nachbarn/' + id)).catch(() => null);
    if (!current() || !near || near.Count < 2) return;
    const de = (document.documentElement.lang || navigator.language || '').toLowerCase().startsWith('de');
    const row = document.createElement('div');
    row.className = 'buecherNachbarn';
    row.style.cssText = 'display:flex;gap:1em;align-items:center;flex-wrap:wrap;margin:.6em 0';
    const link = (to, text) => {
        if (!to) return;
        const a = document.createElement('a');
        a.className = 'emby-button button-link';
        a.style.color = 'inherit';
        a.href = '#/details?id=' + to.Id + '&serverId=' + item.ServerId;
        a.textContent = text;
        a.title = to.Name;
        row.append(a);
    };
    link(near.Previous, '‹ ' + (de ? 'Voriger' : 'Previous'));
    const middle = document.createElement('span');
    middle.textContent = de ? `Teil ${near.Position} von ${near.Count}` : `Part ${near.Position} of ${near.Count}`;
    row.append(middle);
    link(near.Next, (de ? 'Nächster' : 'Next') + ' ›');
    page.querySelector('.mainDetailButtons').after(row);
}

// Versionsmenü an derselben Stelle und im selben Stil wie bei Filmen.
function versionMenu(page, id, list) {
    const place = page.querySelector('.trackSelections') || page.querySelector('.mainDetailButtons');
    // Als HTML wie in Jellyfins eigener Vorlage, damit das Feld auch auf dem Fernseher funktioniert.
    place.insertAdjacentHTML('afterend', '<form class="trackSelections focuscontainer-x buecherVersionen">'
        + '<div class="selectContainer trackSelectionFieldContainer flex-shrink-zero">'
        + '<select is="emby-select" class="detailTrackSelect" label="Version"></select></div></form>');
    const form = page.querySelector('.buecherVersionen'), select = form.querySelector('select');
    form.addEventListener('submit', x => x.preventDefault());
    for (const v of list.Versions) select.add(new Option(v.Name, v.Id));
    select.value = chosen.get(id) ?? list.Selected;
    select.addEventListener('change', () => chosen.set(id, select.value));
}

const german = {
    Rating: 'Einstufung', 'Archive Warning': 'Warnung', 'Archive Warnings': 'Warnungen', Category: 'Kategorie', Categories: 'Kategorien', Fandom: 'Fandom', Fandoms: 'Fandoms',
    Relationship: 'Beziehung', Relationships: 'Beziehungen', Character: 'Figur', Characters: 'Figuren', 'Additional Tags': 'Tags', Language: 'Sprache', Series: 'Serie',
    Collection: 'Sammlung', Collections: 'Sammlungen', Stats: 'Umfang'
};
const germanStats = { Published: 'Veröffentlicht', Completed: 'Abgeschlossen', Updated: 'Aktualisiert', Words: 'Wörter', Chapters: 'Kapitel' };

// Die Angaben von Archive of Our Own als weitere Zeilen unter Autor und Studio.
// Aufbau und Klassen sind die von Jellyfin, damit jedes Design sie genauso gestaltet.
function tagRows(page, item, details, current, time) {
    if (!document.getElementById('buecherTagsStil')) {
        const style = document.createElement('style');
        style.id = 'buecherTagsStil';
        // Jellyfins ungeordnete Genres und Tags wären hier doppelt.
        style.textContent = '.buecherMitTags .itemTags,.buecherGenresDoppelt .itemDetailsGroup>div:not(.buecherTags):has(a[href*="genreId="]){display:none!important}';
        document.head.append(style);
    }
    const de = (document.documentElement.lang || navigator.language || '').toLowerCase().startsWith('de');
    const server = '&serverId=' + encodeURIComponent(item.ServerId);
    // Ein Klick führt zu allen Büchern mit diesem Tag. Vor dem ersten Scan gibt es bei EPUB nur Genres.
    const links = new Map((item.GenreItems || []).map(g => [g.Name.toLowerCase(), '#/list?genreId=' + g.Id + server]));
    for (const t of item.Tags || []) links.set(t.toLowerCase(), '#/list?type=tag&tag=' + encodeURIComponent(t) + server);
    const rows = details.map(d => {
        const row = document.createElement('div'), group = document.createElement('div'), label = document.createElement('p'), values = document.createElement('div');
        row.className = 'buecherTags';
        row.dataset.angabe = d.Label;
        group.className = 'detailsGroupItem MuiBox-root';
        label.className = 'MuiTypography-root MuiTypography-body1 label';
        values.className = 'focuscontainer-x MuiBox-root';
        label.textContent = de && german[d.Label] || d.Label;
        const list = d.Label === 'Stats' ? d.Values[0].split(/\s+(?=[A-Z][a-z]+: )/) : d.Values;
        // Ungefähre Lesezeit bei 220 Wörtern pro Minute.
        const words = time && d.Label === 'Stats' && Number((d.Values[0].match(/Words: ([\d,]+)/) || [])[1]?.replace(/,/g, ''));
        if (words) { const minutes = Math.max(1, Math.round(words / 220)); list.push((de ? 'Lesezeit: etwa ' : 'Reading time: about ') + (minutes < 90 ? minutes + ' min' : Math.round(minutes / 60) + (de ? ' Std.' : ' h'))); }
        list.forEach((value, i) => {
            const part = document.createElement('span'), link = document.createElement('a');
            // Bei "Part 1 of Serie" führt der Name der Serie zu allen Teilen.
            const [, number, series] = d.Label === 'Series' && value.match(/^Part (\d+) of (.+)$/) || [];
            const href = d.Label !== 'Stats' && links.get((series || value).replaceAll('|', '\u00A6').toLowerCase());
            if (i) part.append(', ');
            link.className = 'emby-button button-link';
            link.style.color = 'inherit';
            if (href) link.href = href;
            else link.style.cursor = 'default';
            link.textContent = series ? `${series} (${de ? 'Teil' : 'Part'} ${number})` : de && d.Label === 'Stats' ? value.replace(/^[A-Za-z]+/, w => germanStats[w] || w) : value;
            part.append(link);
            values.append(part);
        });
        group.append(label, values);
        row.append(group);
        return row;
    });
    const target = page.querySelector('.itemDetailsGroup');
    page.buecherWaechter?.disconnect();
    // Jellyfin baut den Bereich manchmal erst danach auf und leert ihn dabei.
    const place = () => {
        if (!current()) return watcher.disconnect();
        if (rows[0].parentElement !== target || (target.firstElementChild === rows[0] && target.children.length > rows.length)) target.append(...rows);
    };
    const watcher = page.buecherWaechter = new MutationObserver(place);
    page.classList.add('buecherMitTags');
    // Vor dem ersten Scan stehen bei EPUB alle Tags noch einmal als Genres da.
    const all = new Set(details.flatMap(d => d.Values.map(v => v.toLowerCase())));
    page.classList.toggle('buecherGenresDoppelt', (item.GenreItems || []).some(g => all.has(g.Name.toLowerCase())));
    target.append(...rows);
    watcher.observe(target, { childList: true });
}

// Gibt es ein Buch nur als PDF, liest PDF.js den Kasten von den ersten Seiten.
const pdfKnown = new Map();
async function pdfDetails(api, id, version) {
    if (pdfKnown.has(id)) return pdfKnown.get(id);
    const book = await api.getJSON(api.getUrl('Buecher/Oeffnen/' + id, version ? { version } : {}));
    const base = new URL('../Buecher/', location.href.split('#')[0]).href;
    const lib = await import(base + 'Datei/pdf.min.mjs');
    lib.GlobalWorkerOptions.workerSrc = base + 'Datei/pdf.worker.min.mjs';
    const doc = await lib.getDocument({ url: base + 'Pdf/' + book.Ticket, rangeChunkSize: 32768, disableAutoFetch: true, disableStream: true, isEvalSupported: false }).promise;
    const label = /^(Rating|Archive Warnings?|Category|Categories|Fandoms?|Relationships?|Characters?|Additional Tags|Language|Series|Collections?|Stats):$/;
    const rows = [];
    try {
        for (let n = 1; n <= Math.min(doc.numPages, 5); n++) {
            const { items } = await (await doc.getPage(n)).getTextContent();
            if (n === 1 && !/archive ?of ?our ?own/i.test(items.map(i => i.str).join(''))) break;
            for (const { str, hasEOL } of items) {
                const text = str.trim();
                // Erst "Rating:" beginnt den Kasten, davor stehen Titel und Adresse.
                if (label.test(text) && (rows.length || text === 'Rating:')) rows.push({ Label: text.slice(0, -1), text: '' });
                // Nach einem Schrägstrich oder Bindestrich im Wort geht es in der nächsten Zeile ohne Leerzeichen weiter.
                else if (rows.length) rows.at(-1).text += str + (hasEOL && !/\S[/-]$/.test(rows.at(-1).text + str) ? ' ' : '');
            }
            if (!rows.length || /Chapters: \d+\/(\d+|\?)/.test(rows.at(-1).text)) break;
        }
    } finally {
        doc.destroy();
    }
    const details = rows.map(r => {
        let text = r.text.replace(/\s+/g, ' ').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&').trim();
        if (r.Label === 'Stats') text = text.replace(/(Chapters: \d+\/(?:\d+|\?)).*$/, '$1');
        // In Tags selbst kommen bei Archive of Our Own keine Kommas vor.
        return { Label: r.Label, Values: r.Label === 'Series' ? text.split(/,\s*(?=Part \d+ of )/) : /^(Language|Stats)/.test(r.Label) ? [text] : text.split(/, ?/).filter(Boolean) };
    }).filter(r => r.Values[0]);
    pdfKnown.set(id, details);
    return details;
}

// Eintrag "Bücher lesen" in den Benutzereinstellungen, die auch ohne Adminrechte erreichbar sind.
function readingSettings() {
    const before = document.querySelector('#myPreferencesMenuPage .lnkDisplayPreferences'), api = window.ApiClient;
    if (!before || before.parentElement.querySelector('.buecherAnsicht') || !api?.getCurrentUserId()) return;
    // Ein Admin kann hier auch andere Benutzer öffnen, gespeichert wird aber immer für das eigene Konto.
    const user = new URLSearchParams(location.hash.split('?')[1]).get('userId');
    if (user && user !== api.getCurrentUserId()) return;
    const options = list => list.map(([value, name]) => `<option value="${value}">${name}</option>`).join('');
    const sizes = [70, 80, 90, 100, 110, 120, 130, 140, 150, 160, 180, 200, 220, 250];
    before.insertAdjacentHTML('afterend', '<div class="buecherAnsicht"><a href="#" class="listItem-border emby-button" style="display:block;margin:0;padding:0" aria-expanded="false"><div class="listItem">'
        + '<span class="material-icons listItemIcon listItemIcon-transparent menu_book" aria-hidden="true"></span><div class="listItemBody"><div class="listItemBodyText">Bücher lesen</div></div></div></a>'
        + '<form style="padding:1em 1em 0" hidden>'
        + `<div class="selectContainer"><select is="emby-select" name="Mode" label="Leseweise">${options([['blaettern', 'Blättern'], ['scrollen', 'Scrollen']])}</select></div>`
        + `<div class="selectContainer"><select is="emby-select" name="Theme" label="Farben">${options([['hell', 'Hell'], ['sepia', 'Sepia'], ['dunkel', 'Dunkel']])}</select></div>`
        + `<div class="selectContainer"><select is="emby-select" name="Size" label="Schriftgröße">${options(sizes.map(n => [n, n + ' %']))}</select>`
        + '<div class="fieldDescription" role="status">Gilt für dein Konto auf allen Geräten.</div></div><div class="buecherStatistik"></div></form></div>');
    const box = before.parentElement.querySelector('.buecherAnsicht'), link = box.querySelector('a'), form = box.querySelector('form'), status = box.querySelector('[role=status]');
    const url = api.getUrl('Buecher/Ansicht');
    link.addEventListener('click', async e => {
        e.preventDefault();
        e.stopPropagation();
        form.hidden = !form.hidden;
        link.setAttribute('aria-expanded', String(!form.hidden));
        if (form.hidden) return;
        const view = await api.getJSON(url);
        form.elements.Mode.value = view.Mode;
        form.elements.Theme.value = view.Theme;
        // Im Reader sind auch Zwischenschritte möglich.
        if (!sizes.includes(view.Size)) form.elements.Size.add(new Option(view.Size + ' %', view.Size));
        form.elements.Size.value = String(view.Size);
        statistics(api, form.querySelector('.buecherStatistik'));
    });
    form.addEventListener('submit', e => e.preventDefault());
    form.addEventListener('change', async () => {
        const data = JSON.stringify({ Mode: form.elements.Mode.value, Theme: form.elements.Theme.value, Size: Number(form.elements.Size.value) });
        try {
            await api.ajax({ type: 'PUT', url, data, contentType: 'application/json' });
            status.textContent = 'Gespeichert. Gilt für dein Konto auf allen Geräten.';
        } catch {
            status.textContent = 'Das Speichern hat nicht geklappt. Bitte noch einmal versuchen.';
        }
    });
}

// Lesezeit und ausgelesene Bücher je Monat, nur für das eigene Konto.
async function statistics(api, box) {
    let months;
    try { months = await api.getJSON(api.getUrl('Buecher/Statistik')); } catch { return box.replaceChildren(); }
    const time = seconds => { const m = Math.round(seconds / 60); return m < 60 ? m + ' min' : Math.floor(m / 60) + ' Std.' + (m % 60 ? ' ' + m % 60 + ' min' : ''); };
    const text = (seconds, books, words) => [time(seconds) + ' gelesen', books === 1 ? '1 Buch beendet' : books + ' Bücher beendet', words ? words.toLocaleString('de') + ' Wörter Fanfiction' : ''].filter(Boolean).join(', ');
    const line = (name, value) => { const p = document.createElement('p'), b = document.createElement('strong'); b.textContent = name + ': '; p.append(b, value); p.style.margin = '.4em 0'; return p; };
    const title = document.createElement('h3'), sum = f => months.reduce((x, m) => x + f(m), 0);
    title.textContent = 'Deine Lesestatistik';
    box.replaceChildren(title, ...(months.length ? [
        line('Insgesamt', text(sum(m => m.Seconds), new Set(months.flatMap(m => m.Finished)).size, sum(m => m.Words))),
        ...months.slice(0, 12).map(m => line(new Date(m.Month + '-15').toLocaleDateString('de', { month: 'long', year: 'numeric' }), text(m.Seconds, m.Finished.length, m.Words)))
    ] : [line('Noch leer', 'Ab jetzt wird gezählt, wenn du liest.')]));
}

// Jellyfin schreibt bei Büchern die Serie groß und den Titel klein darunter. Hier steht der Titel oben.
function titleFirst(card) {
    const first = card.querySelector('.cardText-first'), second = first?.nextElementSibling;
    if (!second?.classList.contains('cardText-secondary')) return;
    const top = first.textContent.trim(), below = second.textContent.trim();
    // Nur tauschen, wenn unten wirklich der Titel steht und nicht etwa das Jahr.
    if (top === below || ![...card.querySelectorAll('[aria-label]')].some(x => x.getAttribute('aria-label').trim() === below)) return;
    const title = [...second.childNodes];
    second.append(...first.childNodes);
    first.append(...title);
}
new MutationObserver(changes => {
    const cards = new Set();
    for (const { addedNodes } of changes) for (const node of addedNodes) {
        if (node.nodeType !== 1) continue;
        const card = node.closest('.card[data-type="Book"]');
        if (card) cards.add(card);
        else node.querySelectorAll('.card[data-type="Book"]').forEach(c => cards.add(c));
    }
    cards.forEach(titleFirst);
    if (location.hash.startsWith('#/mypreferencesmenu')) readingSettings();
}).observe(document.documentElement, { childList: true, subtree: true });

window.buecherregalPlayer = async () => class {
    constructor({ events, loading }) {
        this.name = 'Bücherregal';
        this.type = 'mediaplayer';
        this.id = 'buecherregal';
        this.priority = 0;
        this.isLocalPlayer = true;
        this.events = events;
        this.loading = loading;
        this.percent = 0;
        this.onMessage = this.onMessage.bind(this);
    }

    canPlayMediaType(type) { return (type || '').toLowerCase() === 'book'; }
    canPlayItem(item) { return item.Type === 'Book'; }

    play(options) {
        this.close();
        this.item = options.items[0];
        this.percent = 0;
        const frame = document.createElement('iframe');
        frame.id = 'buecherregalReader';
        frame.title = this.item.Name;
        frame.allow = 'fullscreen; screen-wake-lock';
        frame.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;border:0;z-index:999999;background:#fff';
        // Jellyfin übergibt 0, wenn ein angefangenes Buch von vorn beginnen soll.
        const restart = !options.startPositionTicks && this.item.UserData?.PlaybackPositionTicks > 0;
        frame.src = '../Buecher/Leser?lesen=' + encodeURIComponent(this.item.Id) + (restart ? '&anfang=1' : '')
            + (chosen.has(this.item.Id) ? '&version=' + encodeURIComponent(chosen.get(this.item.Id)) : '');
        this.frame = frame;
        this.focused = document.activeElement;
        this.overflow = document.body.style.overflow;
        document.body.style.overflow = 'hidden';
        window.addEventListener('message', this.onMessage);
        document.body.append(frame);
        frame.addEventListener('load', () => frame.contentWindow?.focus(), { once: true });
        this.loading?.hide();
        return Promise.resolve();
    }

    onMessage(e) {
        if (e.origin !== location.origin || e.source !== this.frame?.contentWindow || e.data?.buecherregal === undefined) return;
        this.percent = Number(e.data.prozent) || 0;
        if (e.data.buecherregal === 'zu') this.stop();
        if (e.data.buecherregal === 'weiter') this.follow(e.data.id);
    }

    // Der nächste Teil öffnet sich im selben Reader, dahinter wechselt die Buchseite mit.
    async follow(id) {
        const item = await ApiClient.getItem(ApiClient.getCurrentUserId(), id);
        location.replace('#/details?id=' + id + '&serverId=' + item.ServerId);
        return this.play({ items: [item], startPositionTicks: item.UserData?.PlaybackPositionTicks || 0 });
    }

    close() {
        window.removeEventListener('message', this.onMessage);
        if (!this.frame) return false;
        this.frame.remove();
        this.frame = null;
        document.body.style.overflow = this.overflow || '';
        this.focused?.focus?.();
        return true;
    }

    stop() {
        if (this.close()) this.events.trigger(this, 'stopped', [{ src: this.item }]);
        return Promise.resolve();
    }

    destroy() { this.close(); }
    currentItem() { return this.item; }
    currentTime() { return this.percent * 10; }
    duration() { return 1000; }
    volume() { return 100; }
    isMuted() { return false; }
    paused() { return false; }
    seekable() { return false; }
    getBufferedRanges() { return []; }
};
})();
