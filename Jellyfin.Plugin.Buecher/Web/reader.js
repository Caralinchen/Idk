import { api, authorization, base, el, read, write } from './app.js?v=1.4.0';

const root = document.getElementById('reader');
const colors = { hell: ['#ffffff', '#1c1c1c'], sepia: ['#f5ecd9', '#3c2f20'], dunkel: ['#151515', '#cfcfcf'] };

function script(name) {
    return new Promise((ok, no) => document.head.append(el('script', { src: `${base}Buecher/Datei/${name}?v=1.4.0`, onload: ok, onerror: no })));
}

// Buch schon beim Antippen vorbereiten, damit "Lesen" sofort reagiert.
let warm = null;
export function prepare(book) {
    const open = api('Buecher/Oeffnen/' + book.id).then(r => r.json());
    open.then(o => {
        if (o.Kind === 'epub') { window.ePub || library(); fetch(`${base}Buecher/Inhalt/${o.Ticket}/META-INF/container.xml`).catch(() => {}); }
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
    const settings = { theme: read('buecher_farbe') || 'hell', size: Number(read('buecher_schrift')) || 110 };
    let engine = null, closed = false, timer = null, pending = null, percent = saved?.Percent || 0;

    const stage = el('div', { className: 'stage' }, el('p', { className: 'hint' }, 'Buch wird geöffnet …'));
    const slider = el('input', { type: 'range', min: 0, max: 100, step: 0.1, value: percent, disabled: true, 'aria-label': 'Stelle im Buch', onchange: e => engine?.seek(Number(e.target.value)) });
    const output = el('output', {}, Math.round(percent) + ' %');
    const note = el('span', { role: 'status' });
    const button = (label, text, onclick) => el('button', { 'aria-label': label, title: label, onclick }, text);
    root.replaceChildren(
        el('div', { className: 'rbar' }, button('Buch schließen', '✕', () => history.back()), button('Inhalt', '☰', toc), el('span', { className: 'title' }, book.title), button('Darstellung', 'Aa', look)),
        stage,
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
    const moved = (position, value) => {
        if (closed) return;
        percent = value; slider.value = value; output.textContent = Math.round(value) + ' %';
        pending = [position, value]; clearTimeout(timer); timer = setTimeout(flush, 1200);
    };
    const hide = () => { if (document.visibilityState === 'hidden') flush(true); };
    const keys = e => {
        if (e.key === 'ArrowRight' || e.key === 'PageDown') engine?.next();
        else if (e.key === 'ArrowLeft' || e.key === 'PageUp') engine?.prev();
        else if (e.key === 'Escape') { const s = root.querySelector('.sheet'); s ? s.remove() : history.back(); }
    };
    const close = async () => {
        if (closed) return;
        closed = true;
        document.removeEventListener('visibilitychange', hide); document.removeEventListener('keydown', keys); window.removeEventListener('popstate', close);
        root.hidden = true; document.body.style.overflow = '';
        await flush(true);
        try { engine?.destroy(); } catch { /* egal */ }
        root.replaceChildren();
        onClose(percent >= 99);
    };
    document.addEventListener('visibilitychange', hide); document.addEventListener('keydown', keys); window.addEventListener('popstate', close);

    function sheet(...content) {
        const open = root.querySelector('.sheet'); open?.remove();
        stage.append(el('div', { className: 'sheet' }, el('button', { onclick: e => e.target.closest('.sheet').remove() }, '✕ Schließen'), ...content));
    }
    function toc() {
        const entries = engine?.toc() || [];
        sheet(el('h2', {}, 'Inhalt'), ...(entries.length ? entries.map(t => { const b = el('button', { onclick: () => { root.querySelector('.sheet')?.remove(); t.go(); } }, t.label); b.style.paddingLeft = t.depth + 0.3 + 'rem'; return b; }) : [el('p', {}, 'Dieses Buch hat kein Inhaltsverzeichnis.')]));
    }
    function look() {
        const apply = () => { write('buecher_farbe', settings.theme); write('buecher_schrift', settings.size); root.className = settings.theme; engine?.style(settings); look(); };
        sheet(el('h2', {}, 'Darstellung'), el('p', {}, 'Farbe'),
            el('div', { className: 'set' }, Object.keys(colors).map(c => el('button', { 'aria-pressed': String(c === settings.theme), onclick: () => { settings.theme = c; apply(); } }, c[0].toUpperCase() + c.slice(1)))),
            el('p', {}, `Größe: ${settings.size} %`),
            el('div', { className: 'set' }, button('Kleiner', 'A−', () => { settings.size = Math.max(70, settings.size - 10); apply(); }), button('Größer', 'A+', () => { settings.size = Math.min(250, settings.size + 10); apply(); })));
    }

    try {
        const ready = warm?.id === book.id && Date.now() - warm.time < 600000 ? warm.open : prepare(book);
        const info = await ready.catch(() => prepare(book));
        if (closed) return;
        if (info.Kind === 'unknown') throw new Error('format');
        const context = { stage, settings, saved: saved?.Position, moved, keys, slider, isClosed: () => closed };
        engine = info.Kind === 'epub' ? await epub(info, context) : await pages(info.Kind === 'pdf' ? await pdf(book) : comic(info), context);
        if (closed) engine.destroy();
    } catch (e) {
        if (closed) return;
        console.error(e);
        stage.replaceChildren(el('p', { className: 'hint' }, e.message === 'format'
            ? 'Dieses Format kann der Reader nicht anzeigen. Er liest EPUB, PDF und CBZ.' : 'Das Buch konnte nicht geöffnet werden.'));
    }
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

    c.stage.replaceChildren();
    const r = b.renderTo(c.stage, { width: '100%', height: '100%', flow: 'paginated', spread: 'auto', minSpreadWidth: 900, allowScriptedContent: true });
    const loadSection = async s => { await s.load(b.load.bind(b)); return s.document; };
    const engine = {
        next: () => r.next(), prev: () => r.prev(), canSwipe: () => true,
        async seek(v) {
            const goal = Math.min(total - 1, v / 100 * total);
            let i = before.length - 1; while (i > 0 && before[i] > goal) i--;
            const part = (goal - before[i]) / weights[i], s = sections[i];
            if (part < 0.01) return r.display(s.href);
            // Die passende Textstelle im Kapitel suchen.
            const doc = await loadSection(s), walker = doc.createTreeWalker(doc.body || doc.documentElement, 4), texts = [];
            let length = 0; while (walker.nextNode()) { texts.push([walker.currentNode, length]); length += walker.currentNode.length; }
            const hit = texts.findLast(t => t[1] <= part * length && t[0].data.trim());
            if (!hit) return r.display(s.href);
            const range = doc.createRange(); range.setStart(hit[0], Math.min(hit[0].length, Math.floor(part * length - hit[1]))); range.collapse(true);
            return r.display(s.cfiFromRange(range));
        },
        toc: () => { const out = []; const walk = (list, depth) => list.forEach(t => { out.push({ label: t.label.trim(), depth, go: () => r.display(t.href) }); walk(t.subitems || [], depth + 1); }); walk(b.navigation?.toc || [], 0); return out; },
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
        if (!doc.documentElement.lang && !doc.documentElement.getAttribute('xml:lang')) doc.documentElement.lang = b.packaging?.metadata?.language || 'de';
        contents.addStylesheetRules({ 'p, li, blockquote, div, span, h1, h2, h3, h4': { color: 'inherit !important', 'background-color': 'transparent !important' }, 'a': { color: 'inherit !important' }, p: { hyphens: 'auto', '-webkit-hyphens': 'auto' }, 'img, svg': { 'max-width': '100% !important', 'max-height': '95vh !important', 'object-fit': 'contain' } });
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

async function pdf(book) {
    const lib = await pdfLibrary();
    lib.GlobalWorkerOptions.workerSrc = `${base}Buecher/Datei/pdf.worker.min.mjs`;
    // PDF.js holt nur die Abschnitte der Datei, die für die Seite nötig sind.
    const doc = await lib.getDocument({ url: `${location.origin}${base}Items/${book.id}/File`, httpHeaders: { Authorization: authorization() }, rangeChunkSize: 32768, disableAutoFetch: true, disableStream: true, isEvalSupported: false }).promise;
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
    const cache = new Map();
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
        ahead: number => { for (const n of [number + 1, number + 2]) if (n <= names.length) load(n).catch(() => {}); },
        async draw(number, box, zoom) {
            const img = (await load(number)).cloneNode();
            await img.decode();
            const scale = Math.min(box.width / img.naturalWidth, box.height / img.naturalHeight) * zoom;
            img.style.width = img.naturalWidth * scale + 'px'; img.style.maxWidth = 'none';
            return img;
        }
    };
}

async function pages(source, c) {
    let page = Math.min(source.count, Math.max(1, parseInt(c.saved, 10) || 1)), job = 0, timer;
    // Bei PDF und Comics ist 100 % die ganze Seite im Fenster.
    let zoom = 1;
    const sheet = el('div'); c.stage.replaceChildren(sheet); c.stage.classList.add('pages');
    sheet.append(el('p', { className: 'hint' }, 'Seite wird geladen …'));
    const show = async () => {
        const mine = ++job;
        const node = await source.draw(page, { width: c.stage.clientWidth, height: c.stage.clientHeight }, zoom);
        if (mine !== job || c.isClosed()) return;
        sheet.replaceChildren(node); c.stage.scrollTo(0, 0);
        c.moved(String(page), source.count === 1 ? 100 : (page - 1) / (source.count - 1) * 100);
        source.ahead?.(page);
    };
    const go = n => { n = Math.min(source.count, Math.max(1, n)); if (n !== page) { page = n; return show(); } };
    const resize = () => { clearTimeout(timer); timer = setTimeout(show, 200); };
    const engine = {
        next: () => go(page + 1), prev: () => go(page - 1), canSwipe: () => c.stage.scrollWidth <= c.stage.clientWidth + 2,
        seek: v => go(Math.round(v / 100 * (source.count - 1)) + 1),
        toc: () => source.outline.map(o => ({ ...o, go: () => go(o.page) })),
        style: s => { const z = base100(s.size); if (z !== zoom) { zoom = z; show(); } },
        destroy: () => { window.removeEventListener('resize', resize); source.destroy(); }
    };
    // Die Schriftgröße startet bei 110 %, das entspricht hier der ganzen Seite.
    function base100(size) { return size <= 110 ? 1 : 1 + (size - 110) / 70; }
    zoom = base100(c.settings.size);
    window.addEventListener('resize', resize);
    gestures(c.stage, engine);
    c.slider.disabled = false;
    await show();
    return engine;
}
