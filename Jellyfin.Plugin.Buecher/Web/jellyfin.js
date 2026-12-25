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
    page.querySelectorAll('.buecherVersionen, .buecherTags').forEach(x => x.remove());
    page.classList.remove('buecherMitTags');
    const id = new URLSearchParams(location.hash.split('?')[1]).get('id'), api = window.ApiClient;
    if (!id || !api?.getCurrentUserId()) return;
    const mark = page.buecherAnfrage = {}, current = () => page.buecherAnfrage === mark;
    try {
        const item = await api.getItem(api.getCurrentUserId(), id);
        if (item.Type !== 'Book') return;
        const list = await api.getJSON(api.getUrl('Buecher/Versionen/' + id));
        if (!current()) return;
        if (list.Versions.length > 1) versionMenu(page, id, list);
        let details = list.Details;
        const pdf = list.Versions.find(v => v.Name.startsWith('PDF'));
        if (!details.length && pdf) details = await pdfDetails(api, id, pdf.Id);
        if (current() && details.length) tagBox(page, item, details);
    } catch (error) {
        console.warn('Bücherregal: Angaben nicht geladen', error);
    }
}, true);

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

// Kasten mit den Tags, gegliedert wie bei Archive of Our Own. Er ersetzt Jellyfins ungeordnete Genres und Tags.
function tagBox(page, item, details) {
    if (!document.getElementById('buecherTagsStil')) {
        const style = document.createElement('style');
        style.id = 'buecherTagsStil';
        style.textContent = '.buecherTags{box-sizing:border-box;max-width:44em;margin:1.5em 0;padding:1em 1.2em;border:1px solid rgba(128,128,128,.55);line-height:1.45}'
            + '.buecherTags dl{display:grid;grid-template-columns:minmax(6.5em,auto) minmax(0,1fr);gap:.3em 1.4em;margin:0}'
            + '.buecherTags dt,.buecherTags dd{margin:0;overflow-wrap:anywhere}.buecherTags dt{overflow-wrap:normal}'
            + '.buecherTags a{color:inherit;text-decoration:underline;text-underline-offset:.15em}'
            + '@media (max-width:40em){.buecherTags{padding:.9em}.buecherTags dl{grid-template-columns:7em minmax(0,1fr);column-gap:.8em}}'
            + '.buecherMitTags .itemTags,.buecherMitTags .itemDetailsGroup>div:last-child:not(:first-child){display:none!important}';
        document.head.append(style);
    }
    const box = document.createElement('div'), table = document.createElement('dl');
    box.className = 'buecherTags';
    // Tags, die Jellyfin kennt, führen zur Liste aller Bücher mit diesem Tag.
    const known = new Map((item.Tags || []).map(t => [t.toLowerCase(), t]));
    for (const d of details) {
        const label = document.createElement('dt'), values = document.createElement('dd');
        label.textContent = d.Label + ':';
        const plain = /^(Language|Series|Collection|Stats)/i.test(d.Label);
        d.Values.forEach((value, i) => {
            if (i) values.append(', ');
            const tag = !plain && known.get(value.toLowerCase());
            if (!tag) return values.append(value);
            const link = document.createElement('a');
            link.href = '#/list?type=tag&tag=' + encodeURIComponent(tag) + '&serverId=' + encodeURIComponent(item.ServerId);
            link.textContent = value;
            values.append(link);
        });
        table.append(label, values);
    }
    box.append(table);
    page.querySelector('.itemDetailsGroup').after(box);
    page.classList.add('buecherMitTags');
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
        return { Label: r.Label, Values: /^(Language|Series|Stats)/.test(r.Label) ? [text] : text.split(/, ?/).filter(Boolean) };
    }).filter(r => r.Values[0]);
    pdfKnown.set(id, details);
    return details;
}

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
