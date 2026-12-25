import { api, base, el } from './app.js?v=1.16.1';

const root = document.getElementById('reader');
const colors = { hell: ['#ffffff', '#1c1c1c'], sepia: ['#f5ecd9', '#3c2f20'], dunkel: ['#151515', '#cfcfcf'] };

function script(name) {
    return new Promise((ok, no) => document.head.append(el('script', { src: `${base}Buecher/Datei/${name}?v=1.16.1`, onload: ok, onerror: no })));
}

// Das Buch auf dem Server öffnen und die passende Bibliothek laden.
let warm = null;
function prepare(book) {
    const open = api('Buecher/Oeffnen/' + book.id + (book.version ? '?version=' + encodeURIComponent(book.version) : '')).then(r => r.json());
    open.then(o => {
        if (o.Kind === 'epub' || o.Kind === 'html') { window.ePub || library(); fetch(`${base}Buecher/Inhalt/${o.Ticket}/META-INF/container.xml`).catch(() => {}); }
        else if (o.Kind === 'pdf') pdfLibrary();
    }).catch(() => {});
    warm = { id: book.id, open, time: Date.now() };
    return open;
}
let loading = null;
const library = () => loading ??= script('epub.min.js').catch(e => { loading = null; throw e; });
const pdfLibrary = () => import(`${base}Buecher/Datei/pdf.min.mjs`);
const address = (ticket, name) => `${base}Buecher/Inhalt/${ticket}/${name.split('/').map(encodeURIComponent).join('/')}`;

export async function openReader(book, saved, save, onClose) {
    const settings = { theme: colors[book.view.Theme] ? book.view.Theme : 'hell', size: book.view.Size || 110, scroll: book.view.Mode === 'scrollen' };
    // Nacheinander speichern, damit bei schnellen Klicks der letzte gilt, und sofort, falls das Buch gleich geschlossen wird.
    const keep = () => { latest = { Mode: settings.scroll ? 'scrollen' : 'blaettern', Theme: settings.theme, Size: settings.size }; if (!busy) send(); };
    let latest = null, busy = false;
    async function send() { busy = true; while (latest) { const view = latest; latest = null; await book.keepView(view); } busy = false; }
    // TESTVERSION: je Serie auf dem Gerät, später im Konto.
    const seriesKey = 'buecher_serie_' + (book.series || book.id);
    try { Object.assign(settings, JSON.parse(localStorage.getItem(seriesKey) || '{}')); } catch { /* egal */ }
    const keepSeries = () => { try { localStorage.setItem(seriesKey, JSON.stringify({ rtl: !!settings.rtl, double: !!settings.double, crop: !!settings.crop })); } catch { /* egal */ } };
    let engine = null, closed = false, timer = null, pending = null, percent = saved?.Percent || 0, position = saved?.Position, jump = saved && !saved.Position ? saved.Percent : 0, run = 0;

    const stage = el('div', { className: 'stage' }, el('p', { className: 'hint' }, 'Buch wird geöffnet …'));
    const frame = el('div', { className: 'frame' }, stage);
    const slider = el('input', { type: 'range', min: 0, max: 100, step: 0.1, value: percent, disabled: true, 'aria-label': 'Stelle im Buch', onchange: e => engine?.seek(Number(e.target.value)) });
    const output = el('output', {}, Math.round(percent) + ' %');
    const note = el('span', { role: 'status' });
    const button = (label, text, onclick) => el('button', { 'aria-label': label, title: label, onclick }, text);
    root.replaceChildren(
        el('div', { className: 'rbar' }, button('Buch schließen', '✕', () => history.back()), button('Inhalt', '☰', toc), el('span', { className: 'title' }, book.title), button('Darstellung', 'Aa', look)),
        frame,
        el('div', { className: 'rbar foot' }, button('Zurückblättern', '‹', () => engine?.prev()), slider, output, note, button('Weiterblättern', '›', () => engine?.next())));
    root.className = settings.theme; root.hidden = false;
    document.body.style.overflow = 'hidden';
    // Die Zurück-Taste des Handys schließt das Buch.
    history.pushState({ buch: book.id }, '');

    const flush = async last => {
        clearTimeout(timer);
        if (!pending) return;
        const p = pending; pending = null;
        try { await save(p[0], p[1], last); note.textContent = ''; } catch { pending ??= p; note.textContent = 'Nicht gespeichert'; }
    };
    const moved = (where, value) => {
        if (closed) return;
        position = where; percent = value; slider.value = value; output.textContent = Math.round(value) + ' %';
        pending = [where, value]; clearTimeout(timer); timer = setTimeout(flush, 1200);
        offer(value >= 99);
    };
    // Am Ende eines Teils geht es direkt mit dem nächsten weiter.
    let follow = null;
    function offer(show) {
        const old = root.querySelector('.weiter');
        if (!show || !book.next) return old?.remove();
        if (!old) frame.append(el('div', { className: 'weiter' }, el('button', { onclick: () => { follow = book.next.Id; history.back(); } }, 'Nächster Teil: ' + book.next.Name + ' ›')));
    }
    const hide = () => { if (document.visibilityState === 'hidden') flush(true); };
    const keys = e => {
        if (e.key === 'PageDown' || e.key === (settings.rtl ? 'ArrowLeft' : 'ArrowRight')) engine?.next();
        else if (e.key === 'PageUp' || e.key === (settings.rtl ? 'ArrowRight' : 'ArrowLeft')) engine?.prev();
        else if (e.key === 'Escape') { const s = root.querySelector('.sheet'); s ? s.remove() : history.back(); }
    };
    const close = async () => {
        if (closed) return;
        closed = true; reading = 0; window.speechSynthesis?.cancel();
        document.removeEventListener('visibilitychange', hide); document.removeEventListener('keydown', keys); window.removeEventListener('popstate', close);
        root.hidden = true; document.body.style.overflow = '';
        await flush(true);
        try { engine?.destroy(); } catch { /* egal */ }
        root.replaceChildren();
        onClose(percent >= 99, follow);
    };
    document.addEventListener('visibilitychange', hide); document.addEventListener('keydown', keys); window.addEventListener('popstate', close);

    function sheet(...content) {
        const open = root.querySelector('.sheet'); open?.remove();
        frame.append(el('div', { className: 'sheet' }, el('button', { onclick: e => e.target.closest('.sheet').remove() }, '✕ Schließen'), ...content));
    }
    const jumpTo = mark => { root.querySelector('.sheet')?.remove(); position = mark.Position; percent = mark.Percent; start(); };
    const keepMarks = async list => { book.marks = await book.keepMarks(list); toc(); };
    async function toc() {
        const entries = await engine?.toc() || [];
        sheet(el('h2', {}, 'Lesezeichen'), el('button', { className: 'neu', onclick: () => keepMarks([...book.marks, { Position: String(position), Percent: percent, Version: book.version, Created: new Date().toISOString() }]) }, '＋ Diese Stelle merken'),
            ...book.marks.map(m => el('div', { className: 'marke' }, el('button', { onclick: () => jumpTo(m) }, Math.round(m.Percent) + ' %  ·  ' + new Date(m.Created).toLocaleDateString('de')), el('button', { 'aria-label': 'Lesezeichen löschen', onclick: () => keepMarks(book.marks.filter(x => x !== m)) }, '✕'))),
            el('h2', {}, 'Inhalt'), ...(entries.length ? entries.map(t => { const b = el('button', { onclick: () => { root.querySelector('.sheet')?.remove(); t.go(); } }, t.label); b.style.paddingLeft = t.depth + 0.3 + 'rem'; return b; }) : [el('p', {}, 'Dieses Buch hat kein Inhaltsverzeichnis.')]));
    }
    // TESTVERSION: liest ab der sichtbaren Stelle bis zum Kapitelende, mit den Stimmen des Geräts.
    let reading = 0;
    function aloud() {
        const mine = reading = Date.now(), view = stage.getBoundingClientRect();
        for (const f of stage.querySelectorAll('iframe')) {
            const doc = f.contentDocument, at = f.getBoundingClientRect();
            const all = [...doc?.querySelectorAll('h1,h2,h3,h4,p,li,blockquote') || []].filter(p => p.textContent.trim() && !p.querySelector('p,li'));
            const first = all.findIndex(p => { const r = p.getBoundingClientRect(); return r.right + at.left > view.left + 4 && r.bottom + at.top > view.top + 4 && r.left + at.left < view.right; });
            if (first < 0) continue;
            const say = i => {
                if (closed || reading !== mine || i >= all.length) return;
                const p = all[i], words = new SpeechSynthesisUtterance(p.textContent.trim());
                words.lang = doc.documentElement.lang || 'de';
                p.style.outline = '2px solid #c5871a';
                words.onend = () => { p.style.outline = ''; say(i + 1); };
                speechSynthesis.speak(words);
            };
            return say(first);
        }
    }
    function look() {
        const apply = () => { keep(); root.className = settings.theme; engine?.style(settings); look(); };
        sheet(el('h2', {}, 'Darstellung'), el('p', {}, 'Farbe'),
            el('div', { className: 'set' }, Object.keys(colors).map(c => el('button', { 'aria-pressed': String(c === settings.theme), onclick: () => { settings.theme = c; apply(); } }, c[0].toUpperCase() + c.slice(1)))),
            el('p', {}, 'Lesen durch'),
            el('div', { className: 'set' }, [['Blättern', false], ['Scrollen', true]].map(([label, scroll]) => el('button', { 'aria-pressed': String(scroll === settings.scroll), onclick: () => {
                if (scroll === settings.scroll) return;
                settings.scroll = scroll; keep();
                root.querySelector('.sheet')?.remove(); start();
            } }, label))),
            ...(engine?.comic ? [el('p', {}, 'Leserichtung dieser Serie'), el('div', { className: 'set' }, [['Links nach rechts', false], ['Manga: rechts nach links', true]].map(([label, rtl]) => el('button', { 'aria-pressed': String(rtl === !!settings.rtl), onclick: () => { settings.rtl = rtl; keepSeries(); engine.style(settings); look(); } }, label))),
                el('p', {}, 'Seiten im Querformat'), el('div', { className: 'set' }, [['Einzeln', false], ['Doppelseite', true]].map(([label, double]) => el('button', { 'aria-pressed': String(double === !!settings.double), onclick: () => { settings.double = double; keepSeries(); engine.style(settings); look(); } }, label))),
                el('p', {}, 'Ränder'), el('div', { className: 'set' }, [['Zeigen', false], ['Abschneiden', true]].map(([label, crop]) => el('button', { 'aria-pressed': String(crop === !!settings.crop), onclick: () => { settings.crop = crop; keepSeries(); engine.style(settings); look(); } }, label)))] : []),
            ...(stage.querySelector('iframe') && 'speechSynthesis' in window ? [el('p', {}, 'Vorlesen'), el('div', { className: 'set' }, el('button', { onclick: () => { root.querySelector('.sheet')?.remove(); aloud(); } }, 'Ab hier vorlesen'), el('button', { onclick: () => { reading = 0; speechSynthesis.cancel(); } }, 'Stopp'))] : []),
            el('p', {}, `Größe: ${settings.size} %`),
            el('div', { className: 'set' }, button('Kleiner', 'A−', () => { settings.size = Math.max(70, settings.size - 10); apply(); }), button('Größer', 'A+', () => { settings.size = Math.min(250, settings.size + 10); apply(); })));
    }

    // Baut den Reader auf. Beim Wechsel zwischen Blättern und Scrollen geht es an derselben Stelle weiter.
    async function start() {
        const mine = ++run, old = engine;
        const stale = () => closed || mine !== run;
        engine = null; slider.disabled = true;
        try { old?.destroy(); } catch { /* egal */ }
        stage.className = 'stage';
        stage.replaceChildren(el('p', { className: 'hint' }, 'Buch wird geöffnet …'));
        try {
            const ready = warm?.id === book.id && Date.now() - warm.time < 600000 ? warm.open : prepare(book);
            const info = await ready.catch(() => prepare(book));
            if (stale()) return;
            if (info.Kind === 'unknown') throw new Error('format');
            const context = { stage, settings, saved: position, moved: (w, v) => { if (!stale()) moved(w, v); }, keys, slider, isClosed: stale };
            let made;
            if (info.Kind === 'epub' || info.Kind === 'html') made = await epub(info, context);
            else {
                const source = info.Kind === 'pdf' ? await pdf(info) : comic(info);
                if (stale()) return source.destroy();
                made = await (settings.scroll ? strip : pages)(source, context);
            }
            if (stale()) return made.destroy();
            engine = made;
            // Andere Fassung als zuletzt: ungefähr an derselben Stelle weiterlesen.
            if (jump > 0) { const to = jump; jump = 0; await engine.seek(to); }
        } catch (e) {
            if (stale()) return;
            console.error(e);
            stage.replaceChildren(el('p', { className: 'hint' }, e.message === 'format'
                ? 'Dieses Format kann der Reader nicht anzeigen. Er liest EPUB, HTML, PDF, CBZ und CBR.' : 'Das Buch konnte nicht geöffnet werden.'));
        }
    }
    await start();
}

// Wischen und Tippen: linkes Drittel zurück, rechtes Drittel weiter.
function gestures(target, engine, offset = () => 0) {
    let x0 = null, y0 = 0, swiped = 0;
    target.addEventListener('touchstart', e => { x0 = e.touches.length === 1 ? e.touches[0].screenX : null; y0 = e.touches[0].screenY; }, { passive: true });
    target.addEventListener('touchend', e => {
        if (x0 === null) return;
        const dx = e.changedTouches[0].screenX - x0, dy = e.changedTouches[0].screenY - y0; x0 = null;
        if (Math.abs(dx) > 45 && Math.abs(dx) > 1.5 * Math.abs(dy) && engine.canSwipe()) { swiped = Date.now(); dx < 0 ? engine.next() : engine.prev(); }
    }, { passive: true });
    target.addEventListener('click', e => {
        if (Date.now() - swiped < 500 || e.target.closest?.('a,button,.sheet') || String(target.getSelection?.() ?? '')) return;
        const x = (e.clientX + offset()) / innerWidth;
        if (x < 0.33) engine.prev(); else if (x > 0.67) engine.next();
    });
}

async function epub(info, c) {
    window.ePub || await library();
    // Nur die Kapitel laden, die gebraucht werden. Der Server holt sie einzeln aus der Datei.
    const b = window.ePub(`${location.origin}${base}Buecher/Inhalt/${info.Ticket}/`, { openAs: 'directory' });
    let failed;
    const broken = new Promise((_, no) => { failed = no; });
    b.on('openFailed', e => failed(e || new Error('epub')));
    // Skripte aus Büchern entfernen, zusätzlich sperrt sie die Sicherheitsregel der Seite.
    b.spine.hooks.content.register(doc => { doc.querySelectorAll('script,iframe,object,embed').forEach(n => n.remove()); });
    await Promise.race([b.ready, broken]);
    if (c.isClosed()) { b.destroy(); return { destroy() {} }; }

    // Der Anteil am Buch ergibt sich aus der Größe der Kapitel. Dafür muss nichts nachgeladen werden.
    const sizes = new Map(info.Files.map(f => [f.Name, f.Size]));
    const sections = []; b.spine.each(s => sections.push(s));
    const nameOf = s => { try { return decodeURIComponent(new URL(s.url, location.href).pathname.split(`/Inhalt/${info.Ticket}/`)[1] || ''); } catch { return ''; } };
    const weights = sections.map(s => Math.max(1, sizes.get(nameOf(s)) || 1));
    const total = weights.reduce((x, y) => x + y, 0);
    const before = weights.map((_, i) => weights.slice(0, i).reduce((x, y) => x + y, 0));

    const loadSection = async s => { await s.load(b.load.bind(b)); return s.document; };
    // Die Textstelle suchen, die einem Anteil am Kapitel entspricht.
    const spot = async goal => {
        goal = Math.min(total - 1, goal);
        let i = before.length - 1; while (i > 0 && before[i] > goal) i--;
        return { index: i, part: (goal - before[i]) / weights[i] };
    };
    const toc = async show => {
        const out = [];
        const walk = (list, depth) => list.forEach(t => { out.push({ label: t.label.trim(), depth, go: () => show(t.href) }); walk(t.subitems || [], depth + 1); });
        walk(b.navigation?.toc || [], 0);
        if (out.length) return out;
        // HTML hat kein eigenes Verzeichnis, daher die Überschriften nehmen.
        for (const s of sections.slice(0, 40)) {
            const doc = await loadSection(s);
            for (const h of doc.querySelectorAll('h1,h2,h3')) {
                const label = h.textContent.replace(/\s+/g, ' ').trim(), cfi = s.cfiFromElement(h);
                if (label && out.length < 500) out.push({ label: label.slice(0, 120), depth: Number(h.localName[1]) - 1, go: () => show(cfi) });
            }
        }
        return out;
    };
    const shared = { b, sections, weights, before, total, spot, toc, loadSection };
    return c.settings.scroll ? flowing(shared, c) : paged(shared, c, broken);
}

// Regeln für beide Lesearten. Die Farben setzt der Reader, nicht das Buch.
const rules = height => ({
    'p, li, blockquote, div, span, td, th, table, tr, h1, h2, h3, h4, h5, h6, font, pre': { color: 'inherit !important', 'background-color': 'transparent !important' },
    a: { color: 'inherit !important' }, p: { hyphens: 'auto', '-webkit-hyphens': 'auto' }, pre: { 'white-space': 'pre-wrap', 'overflow-wrap': 'anywhere' },
    'img, svg': { 'max-width': '100% !important', 'max-height': height + ' !important', 'object-fit': 'contain' }
});
const css = map => Object.entries(map).map(([k, v]) => `${k}{${Object.entries(v).map(p => p.join(':')).join(';')}}`).join('\n');
const language = (doc, b) => { if (!doc.documentElement.lang && !doc.documentElement.getAttribute('xml:lang')) doc.documentElement.lang = b.packaging?.metadata?.language || 'de'; };

async function paged(book, c, broken) {
    const { b, sections, weights, before, total, spot, loadSection } = book;
    c.stage.replaceChildren();
    const r = b.renderTo(c.stage, { width: '100%', height: '100%', flow: 'paginated', spread: 'auto', minSpreadWidth: 900, allowScriptedContent: true });
    const engine = {
        next: () => r.next(), prev: () => r.prev(), canSwipe: () => true,
        async seek(v) {
            const { index, part } = await spot(v / 100 * total), s = sections[index];
            if (part < 0.01) return r.display(s.href);
            const doc = await loadSection(s), walker = doc.createTreeWalker(doc.body || doc.documentElement, 4), texts = [];
            let length = 0; while (walker.nextNode()) { texts.push([walker.currentNode, length]); length += walker.currentNode.length; }
            const hit = texts.findLast(t => t[1] <= part * length && t[0].data.trim());
            if (!hit) return r.display(s.href);
            const range = doc.createRange(); range.setStart(hit[0], Math.min(hit[0].length, Math.floor(part * length - hit[1]))); range.collapse(true);
            return r.display(s.cfiFromRange(range));
        },
        toc: () => book.toc(target => r.display(target)),
        style: s => {
            const [bg, fg] = colors[s.theme];
            r.themes.override('background', bg, true); r.themes.override('color', fg, true); r.themes.fontSize(s.size + '%');
        },
        destroy: () => b.destroy()
    };
    r.hooks.content.register(contents => {
        const doc = contents.document;
        gestures(doc, engine, () => doc.defaultView.frameElement.getBoundingClientRect().left);
        doc.addEventListener('keydown', c.keys);
        language(doc, b);
        contents.addStylesheetRules(rules('95vh'));
    });
    engine.style(c.settings);

    // Das nächste Kapitel samt Bildern im Hintergrund in den Browserspeicher holen.
    const fetched = new Set();
    const ahead = async index => {
        const s = sections[index + 1];
        if (!s || fetched.has(s.url)) return;
        fetched.add(s.url);
        try {
            const doc = new DOMParser().parseFromString(await (await fetch(s.url)).text(), 'text/html');
            for (const img of [...doc.querySelectorAll('img[src]')].slice(0, 6)) {
                const url = new URL(img.getAttribute('src'), new URL(s.url, location.href));
                if (url.origin === location.origin && !c.isClosed()) await fetch(url);
            }
        } catch { fetched.delete(s.url); }
    };
    let timer;
    r.on('relocated', l => {
        const at = l.start, i = Math.max(0, sections.findIndex(s => s.index === at.index));
        const part = (before[i] + weights[i] * (at.displayed.page - 1) / Math.max(1, at.displayed.total)) / total * 100;
        c.moved(at.cfi, l.atEnd ? 100 : Math.min(98.9, Math.max(0, part || 0)));
        clearTimeout(timer); timer = setTimeout(() => ahead(i), 400);
    });
    try { await Promise.race([r.display(c.saved || undefined), broken]); } catch { await r.display(); }
    c.slider.disabled = false;
    return engine;
}

async function pdf(info) {
    const lib = await pdfLibrary();
    lib.GlobalWorkerOptions.workerSrc = `${base}Buecher/Datei/pdf.worker.min.mjs`;
    // PDF.js holt nur die Abschnitte der Datei, die für die Seite nötig sind.
    const doc = await lib.getDocument({ url: `${location.origin}${base}Buecher/Pdf/${info.Ticket}`, rangeChunkSize: 32768, disableAutoFetch: true, disableStream: true, isEvalSupported: false }).promise;
    const outline = [];
    const walk = async (list, depth) => {
        for (const o of list || []) {
            try {
                const dest = typeof o.dest === 'string' ? await doc.getDestination(o.dest) : o.dest;
                if (dest) outline.push({ label: o.title, depth, page: typeof dest[0] === 'object' ? await doc.getPageIndex(dest[0]) + 1 : dest[0] + 1 });
            } catch { /* defekter Eintrag */ }
            await walk(o.items, depth + 1);
        }
    };
    doc.getOutline().then(o => walk(o, 0)).catch(() => {});
    return {
        count: doc.numPages, outline, destroy: () => doc.destroy(),
        ahead: number => { if (number < doc.numPages) doc.getPage(number + 1).then(p => p.getOperatorList()).catch(() => {}); },
        async draw(number, box, zoom) {
            const page = await doc.getPage(number), one = page.getViewport({ scale: 1 });
            const scale = Math.min(box.width / one.width, box.height / one.height) * zoom, ratio = Math.min(devicePixelRatio || 1, 2);
            const view = page.getViewport({ scale: scale * ratio });
            const canvas = el('canvas', { width: Math.floor(view.width), height: Math.floor(view.height), role: 'img', 'aria-label': `Seite ${number}` });
            canvas.style.width = view.width / ratio + 'px';
            await page.render({ canvasContext: canvas.getContext('2d'), viewport: view }).promise;
            return canvas;
        }
    };
}

function comic(info) {
    const names = info.Files.map(f => f.Name).sort((a, b) => a.localeCompare(b, 'de', { numeric: true }));
    const cache = new Map(), cuts = new Map();
    // Einfarbige Ränder suchen, höchstens ein Viertel je Seite.
    const margins = (number, img) => {
        if (cuts.has(number)) return cuts.get(number);
        const w = 240, h = Math.max(1, Math.round(240 * img.naturalHeight / img.naturalWidth));
        const canvas = el('canvas', { width: w, height: h }), pen = canvas.getContext('2d', { willReadFrequently: true });
        pen.drawImage(img, 0, 0, w, h);
        const d = pen.getImageData(0, 0, w, h).data, light = (x, y) => { const p = (y * w + x) * 4; return (d[p] + d[p + 1] + d[p + 2]) / 3; };
        const plain = (count, at) => { let sum = 0, off = 0; for (let i = 0; i < count; i++) sum += at(i); sum /= count; for (let i = 0; i < count; i++) if (Math.abs(at(i) - sum) > 28) off++; return off < count * 0.02; };
        const row = y => plain(w, x => light(x, y)), col = x => plain(h, y => light(x, y));
        let t = 0, b = h - 1, l = 0, r = w - 1;
        while (t < h / 4 && row(t)) t++; while (b > h * 3 / 4 && row(b)) b--; while (l < w / 4 && col(l)) l++; while (r > w * 3 / 4 && col(r)) r--;
        // Leere Seiten bleiben, wie sie sind.
        const result = t >= h / 4 && l >= w / 4 ? { l: 0, t: 0, w: 1, h: 1 } : { l: l / w, t: t / h, w: (r - l + 1) / w, h: (b - t + 1) / h };
        cuts.set(number, result);
        return result;
    };
    const load = number => {
        if (!cache.has(number)) {
            const img = el('img', { alt: `Seite ${number}`, src: address(info.Ticket, names[number - 1]) });
            const done = img.decode().then(() => img);
            done.catch(() => cache.delete(number));
            cache.set(number, done);
            // Nur wenige Seiten im Speicher behalten.
            for (const key of cache.keys()) if (cache.size > 6 && Math.abs(key - number) > 2) cache.delete(key);
        }
        return cache.get(number);
    };
    return {
        count: names.length, outline: [], destroy: () => cache.clear(),
        wide: async number => { const img = await load(number); return img.naturalWidth > img.naturalHeight; },
        ahead: number => { for (const n of [number + 1, number + 2]) if (n <= names.length) load(n).catch(() => {}); },
        async draw(number, box, zoom) {
            const img = (await load(number)).cloneNode();
            await img.decode();
            if (box.crop) {
                const r = await margins(number, img), w = img.naturalWidth * r.w, h = img.naturalHeight * r.h;
                const scale = Math.min(box.width / w, box.height / h) * zoom;
                img.style.cssText = `width:${img.naturalWidth * scale}px;max-width:none;display:block;margin:${-r.t * img.naturalHeight * scale}px 0 0 ${-r.l * img.naturalWidth * scale}px`;
                const cut = el('div', { className: 'schnitt' }, img);
                cut.style.cssText = `width:${w * scale}px;height:${h * scale}px;overflow:hidden`;
                return cut;
            }
            const scale = Math.min(box.width / img.naturalWidth, box.height / img.naturalHeight) * zoom;
            img.style.width = img.naturalWidth * scale + 'px'; img.style.maxWidth = 'none';
            return img;
        }
    };
}

async function pages(source, c) {
    let page = Math.min(source.count, Math.max(1, parseInt(c.saved, 10) || 1)), job = 0, timer;
    // Bei PDF und Comics ist 100 % die ganze Seite im Fenster.
    let zoom = 1, shown = 1;
    const sheet = el('div'); c.stage.replaceChildren(sheet); c.stage.classList.add('pages');
    sheet.append(el('p', { className: 'hint' }, 'Seite wird geladen …'));
    const show = async () => {
        const mine = ++job;
        const box = { width: c.stage.clientWidth, height: c.stage.clientHeight, crop: c.settings.crop };
        let node, two = false;
        // Das Titelbild steht allein, danach gehören 2 und 3, 4 und 5 zusammen. Breite Bilder sind schon Doppelseiten.
        if (c.settings.double && source.wide && box.width > box.height && page > 1) {
            page -= page % 2;
            if (page < source.count && !await source.wide(page) && !await source.wide(page + 1)) {
                const half = { ...box, width: box.width / 2 };
                const both = await Promise.all([source.draw(page, half, zoom), source.draw(page + 1, half, zoom)]);
                node = el('div', { className: 'doppelt' }, c.settings.rtl ? both.reverse() : both);
                two = true;
            }
        }
        node ??= await source.draw(page, box, zoom);
        if (mine !== job || c.isClosed()) return;
        shown = two ? 2 : 1;
        sheet.replaceChildren(node); c.stage.scrollTo(0, 0);
        c.moved(String(page), source.count === 1 || page + shown > source.count ? 100 : (page - 1) / (source.count - 1) * 100);
        source.ahead?.(page);
    };
    const go = n => { n = Math.min(source.count, Math.max(1, n)); if (n !== page) { page = n; return show(); } };
    const resize = () => { clearTimeout(timer); timer = setTimeout(show, 200); };
    const engine = {
        comic: !!source.wide, next: () => go(page + shown), prev: () => go(page - 1), canSwipe: () => c.stage.scrollWidth <= c.stage.clientWidth + 2,
        seek: v => go(Math.round(v / 100 * (source.count - 1)) + 1),
        toc: () => source.outline.map(o => ({ ...o, go: () => go(o.page) })),
        style: s => { const z = zoomOf(s.size); zoom = z; show(); },
        destroy: () => { window.removeEventListener('resize', resize); source.destroy(); }
    };
    zoom = zoomOf(c.settings.size);
    window.addEventListener('resize', resize);
    // Beim Manga liegt die nächste Seite links.
    gestures(c.stage, { canSwipe: engine.canSwipe, next: () => c.settings.rtl ? engine.prev() : engine.next(), prev: () => c.settings.rtl ? engine.next() : engine.prev() });
    c.slider.disabled = false;
    await show();
    return engine;
}

// EPUB und HTML zum Scrollen: Kapitel untereinander, geladen sind nur das aktuelle und seine Nachbarn.
async function flowing(book, c) {
    const { b, sections, weights, before, total, spot } = book;
    const stage = c.stage, boxes = sections.map(() => el('div', { className: 'chapter' }));
    const live = new Map(), heights = new Map();
    let perByte = 0.35, ticking = false, timer, held = null, holdUntil = 0;
    stage.replaceChildren(el('div', { className: 'flow' }, boxes)); stage.classList.add('scroll');

    const look = () => {
        const [bg, fg] = colors[c.settings.theme];
        return css({ html: { height: 'auto !important', overflow: 'hidden !important' },
            body: { height: 'auto !important', 'min-height': '0 !important', width: 'auto !important', margin: '0 !important', padding: '16px max(18px, calc(50vw - 380px)) !important', 'box-sizing': 'border-box !important', overflow: 'hidden !important', background: bg + ' !important', color: fg + ' !important', 'font-size': c.settings.size + '% !important', 'overflow-wrap': 'break-word' },
            ...rules(Math.round(stage.clientHeight * 0.95) + 'px') });
    };
    const estimate = () => boxes.forEach((box, i) => { if (!live.has(i)) box.style.height = Math.max(200, heights.get(i) || weights[i] * perByte) + 'px'; });
    // Ändert sich oberhalb der Leseposition eine Höhe, darf der Text nicht springen.
    const setHeight = (i, height) => {
        const box = boxes[i], old = box.offsetHeight, above = box.offsetTop + old <= stage.scrollTop + 1;
        if (Math.abs(old - height) < 1) return;
        box.style.height = height + 'px';
        if (above) stage.scrollTop += height - old;
    };
    const load = i => {
        if (i < 0 || i >= sections.length) return Promise.resolve();
        if (live.has(i)) return live.get(i).ready;
        const entry = { frame: null, observer: null, style: null }; live.set(i, entry);
        entry.ready = (async () => {
            const html = await sections[i].render(b.load.bind(b));
            if (live.get(i) !== entry || c.isClosed()) return;
            const frame = el('iframe', { title: `Abschnitt ${i + 1}`, scrolling: 'no' });
            entry.frame = frame;
            const loaded = new Promise(ok => { frame.onload = ok; });
            frame.srcdoc = html; boxes[i].replaceChildren(frame);
            // Auf den Text warten, aber nicht auf langsame Bilder.
            await Promise.race([loaded, (async () => { while (!c.isClosed() && !(frame.contentDocument?.body?.childNodes.length && frame.contentDocument.readyState !== 'loading' && frame.contentDocument.URL === 'about:srcdoc')) await new Promise(ok => setTimeout(ok, 15)); })()]);
            const doc = frame.contentDocument;
            if (live.get(i) !== entry || !doc?.body) return;
            language(doc, b);
            entry.style = doc.createElement('style'); entry.style.textContent = look(); doc.head.append(entry.style);
            doc.addEventListener('keydown', c.keys);
            doc.addEventListener('click', e => {
                const a = e.target.closest?.('a[href]'); if (!a) return;
                e.preventDefault();
                const url = new URL(a.getAttribute('href'), new URL(sections[i].url, location.href));
                const to = sections.findIndex(s => new URL(s.url, location.href).pathname === url.pathname);
                if (to >= 0) show(sections[to].href + url.hash);
                else if (/^https?:$/.test(url.protocol) && url.origin !== location.origin) window.open(url.href, '_blank', 'noopener,noreferrer');
            });
            const measure = () => {
                if (live.get(i) !== entry || !doc.body) return;
                const height = Math.ceil(doc.body.getBoundingClientRect().height); if (height < 1) return;
                heights.set(i, height); setHeight(i, height);
                if (held && Date.now() < holdUntil) held();
            };
            measure();
            entry.observer = new frame.contentWindow.ResizeObserver(measure); entry.observer.observe(doc.body);
        })().catch(e => { live.delete(i); console.error(e); });
        return entry.ready;
    };
    const drop = i => { const e = live.get(i); live.delete(i); e.observer?.disconnect(); boxes[i].style.height = boxes[i].offsetHeight + 'px'; boxes[i].replaceChildren(); };
    const at = () => {
        const line = stage.scrollTop + 8; let low = 0, high = boxes.length - 1;
        while (low < high) { const m = (low + high + 1) >> 1; if (boxes[m].offsetTop <= line) low = m; else high = m - 1; }
        return low;
    };
    // Das oberste sichtbare Textstück merken.
    const place = i => {
        const doc = live.get(i)?.frame?.contentDocument; if (!doc?.body) return null;
        const line = stage.scrollTop - boxes[i].offsetTop + 8;
        let hit = null;
        for (const e of doc.body.querySelectorAll('p,h1,h2,h3,h4,h5,h6,li,blockquote,pre,td,img,div')) {
            if (e.localName === 'div' && e.children.length) continue;
            const q = e.getBoundingClientRect();
            if (q.height && q.bottom > line) { hit = e; break; }
        }
        return sections[i].cfiFromElement(hit || doc.body);
    };
    const report = () => {
        if (c.isClosed()) return;
        const i = at(), box = boxes[i], end = stage.scrollTop + stage.clientHeight >= stage.scrollHeight - 4 && live.has(sections.length - 1);
        const cfi = place(i); if (!cfi) return;
        const part = Math.min(1, Math.max(0, (stage.scrollTop - box.offsetTop) / box.offsetHeight));
        c.moved(cfi, end ? 100 : Math.min(98.9, (before[i] + weights[i] * part) / total * 100));
    };
    let settle;
    const update = () => {
        ticking = false; if (c.isClosed()) return;
        const i = at();
        for (const k of [...live.keys()]) if (Math.abs(k - i) > 2) drop(k);
        load(i).then(() => { if (!c.isClosed()) { load(i + 1); if (stage.scrollTop - boxes[i].offsetTop < stage.clientHeight * 2) load(i - 1); clearTimeout(settle); settle = setTimeout(report, 150); } });
        // Kurze Kapitel: laden, bis der Bildschirm gefüllt ist.
        for (let k = i + 1; k < boxes.length && k <= i + 2 && boxes[k].offsetTop < stage.scrollTop + stage.clientHeight * 1.5; k++) load(k);
    };
    const scrolled = () => { if (!ticking) { ticking = true; requestAnimationFrame(update); } };
    const release = () => { held = null; };

    // Zu einer Stelle springen und sie festhalten, solange Bilder nachladen.
    const jump = async (i, offset) => {
        held = null; stage.scrollTop = boxes[i].offsetTop;
        await load(i); if (c.isClosed()) return;
        held = () => { stage.scrollTop = boxes[i].offsetTop + Math.max(0, offset()); }; holdUntil = Date.now() + 3000;
        held(); update();
    };
    async function show(target) {
        if (String(target).startsWith('epubcfi(')) {
            const cfi = new window.ePub.CFI(target), i = sections.findIndex(s => s.index === cfi.spinePos);
            if (i < 0) return jump(0, () => 0);
            return jump(i, () => {
                try {
                    const range = cfi.toRange(live.get(i).frame.contentDocument), n = range.startContainer;
                    let q = range.getBoundingClientRect();
                    if (!q.height) q = (n.nodeType === 1 ? n.childNodes[range.startOffset]?.getBoundingClientRect?.() || n.getBoundingClientRect() : n.parentElement.getBoundingClientRect());
                    return q.top - 6;
                } catch { return 0; }
            });
        }
        const s = b.spine.get(String(target).split('#')[0]) || b.spine.get(target), i = Math.max(0, sections.indexOf(s)), id = String(target).split('#')[1];
        return jump(i, () => { const doc = live.get(i)?.frame?.contentDocument, e = id && (doc?.getElementById(decodeURIComponent(id)) || doc?.getElementsByName(decodeURIComponent(id))[0]); return e ? e.getBoundingClientRect().top - 6 : 0; });
    }
    const step = way => { release(); stage.scrollBy({ top: way * stage.clientHeight * 0.88, behavior: 'smooth' }); };
    const restyle = () => { const i = at(), cfi = place(i); for (const e of live.values()) if (e.style) e.style.textContent = look(); heights.clear(); for (const k of live.keys()) { const d = live.get(k).frame?.contentDocument; if (d?.body) heights.set(k, d.body.getBoundingClientRect().height); } estimate(); if (cfi) show(cfi); };
    const resize = () => { clearTimeout(timer); timer = setTimeout(() => { if (!c.isClosed()) restyle(); }, 200); };

    estimate();
    for (const n of ['wheel', 'touchstart', 'pointerdown', 'keydown']) stage.addEventListener(n, release, { passive: true });
    stage.addEventListener('scroll', scrolled, { passive: true }); window.addEventListener('resize', resize);
    await show(c.saved || sections[0].href);
    // Mit dem ersten gemessenen Kapitel lassen sich die übrigen Höhen schätzen.
    const first = at(); if (heights.has(first)) { perByte = Math.min(3, Math.max(0.05, heights.get(first) / weights[first])); const cfi = held; estimate(); cfi?.(); }
    c.slider.disabled = false;
    return {
        next: () => step(1), prev: () => step(-1), canSwipe: () => false,
        async seek(v) { const { index, part } = await spot(v / 100 * total); return v >= 100 ? jump(index, () => boxes[index].offsetHeight) : jump(index, () => part < 0.01 ? 0 : part * boxes[index].offsetHeight); },
        toc: () => book.toc(show), style: restyle,
        destroy: () => { clearTimeout(timer); clearTimeout(settle); stage.removeEventListener('scroll', scrolled); for (const n of ['wheel', 'touchstart', 'pointerdown', 'keydown']) stage.removeEventListener(n, release); window.removeEventListener('resize', resize); for (const e of live.values()) e.observer?.disconnect(); live.clear(); b.destroy(); }
    };
}

// PDF und Comics zum Scrollen: alle Seiten untereinander, gezeichnet werden nur die in der Nähe.
async function strip(source, c) {
    let zoom = zoomOf(c.settings.size), current = Math.min(source.count, Math.max(1, parseInt(c.saved, 10) || 1)), ratio = 1.41, timer, ticking = false;
    const width = () => Math.min(c.stage.clientWidth, 900) * zoom;
    const boxes = Array.from({ length: source.count }, (_, i) => el('div', { className: 'leaf', 'data-page': String(i + 1) }));
    const ratios = new Map(), drawn = new Map();
    c.stage.replaceChildren(el('div', { className: 'strip' }, boxes)); c.stage.classList.add('scroll');
    const shape = () => boxes.forEach((b, i) => { b.style.width = width() + 'px'; b.style.height = width() * (ratios.get(i + 1) || ratio) + 'px'; });

    const draw = async number => {
        if (drawn.has(number)) return;
        const mark = {}; drawn.set(number, mark);
        try {
            const node = await source.draw(number, { width: width(), height: Infinity }, 1);
            if (drawn.get(number) !== mark || c.isClosed()) return;
            const box = boxes[number - 1], before = box.offsetHeight, above = box.offsetTop < c.stage.scrollTop;
            box.replaceChildren(node);
            const own = node.offsetHeight / node.offsetWidth;
            if (own > 0 && Math.abs(own - (ratios.get(number) || ratio)) > 0.001) {
                ratios.set(number, own);
                box.style.height = width() * own + 'px';
                // Ändert sich oberhalb die Höhe, darf der Text nicht springen.
                if (above) c.stage.scrollTop += box.offsetHeight - before;
            }
        } catch { drawn.delete(number); }
    };
    const update = () => {
        ticking = false;
        if (c.isClosed()) return;
        const top = c.stage.scrollTop, height = c.stage.clientHeight, middle = top + height / 2;
        // Die Seite in der Bildschirmmitte suchen.
        let low = 0, high = boxes.length - 1;
        while (low < high) { const m = (low + high + 1) >> 1; if (boxes[m].offsetTop <= middle) low = m; else high = m - 1; }
        const end = top + height >= c.stage.scrollHeight - 4;
        current = end ? source.count : low + 1;
        for (const number of [...drawn.keys()]) if (Math.abs(number - current) > 5) { drawn.delete(number); boxes[number - 1].replaceChildren(); }
        for (const number of [current, current + 1, current - 1, current + 2]) if (number >= 1 && number <= source.count) draw(number);
        c.moved(String(current), end ? 100 : Math.min(98.9, source.count === 1 ? 0 : (current - 1) / (source.count - 1) * 100));
    };
    const scrolled = () => { if (!ticking) { ticking = true; requestAnimationFrame(update); } };
    const go = number => { c.stage.scrollTop = boxes[Math.min(source.count, Math.max(1, number)) - 1].offsetTop; update(); };
    const redo = () => {
        const box = boxes[current - 1], part = (c.stage.scrollTop - box.offsetTop) / box.offsetHeight;
        drawn.clear(); boxes.forEach(b => b.replaceChildren()); shape();
        c.stage.scrollTop = box.offsetTop + part * box.offsetHeight; update();
    };
    const resize = () => { clearTimeout(timer); timer = setTimeout(redo, 200); };
    const step = way => c.stage.scrollBy({ top: way * c.stage.clientHeight * 0.88, behavior: 'smooth' });

    // Die erste Seite gibt das Format für die Platzhalter vor.
    shape(); await draw(current); if (c.isClosed()) return { destroy: () => source.destroy() };
    ratio = ratios.get(current) || ratio; shape(); go(current);
    c.stage.addEventListener('scroll', scrolled, { passive: true }); window.addEventListener('resize', resize);
    c.slider.disabled = false;
    return {
        next: () => step(1), prev: () => step(-1), canSwipe: () => false,
        seek: v => go(Math.round(v / 100 * (source.count - 1)) + 1),
        toc: () => source.outline.map(o => ({ ...o, go: () => go(o.page) })),
        style: s => { const z = zoomOf(s.size); if (z !== zoom) { zoom = z; redo(); } },
        destroy: () => { clearTimeout(timer); c.stage.removeEventListener('scroll', scrolled); window.removeEventListener('resize', resize); source.destroy(); }
    };
}

// Bis 110 % füllt eine Seite das Fenster, darüber wird vergrößert.
function zoomOf(size) { return size <= 110 ? 1 : 1 + (size - 110) / 70; }
