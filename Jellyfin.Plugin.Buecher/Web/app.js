import { openReader, prepare } from './reader.js?v=1.7.0';

export const base = location.pathname.replace(/\/Buecher\/?$/i, '') + '/';
const app = document.getElementById('app');
const collator = new Intl.Collator('de', { numeric: true, sensitivity: 'base' });
const state = { token: null, user: null, books: [], progress: {}, query: '', sort: read('buecher_sort') || 'titel', grouped: read('buecher_gruppiert') !== 'nein' };

export function read(key) { try { return localStorage.getItem(key); } catch { return null; } }
export function write(key, value) { try { localStorage.setItem(key, value); } catch { /* privater Modus */ } }

export function el(tag, props = {}, ...children) {
    const node = document.createElement(tag);
    // src zuletzt setzen: Sonst lädt der Browser Bilder sofort, bevor er loading="lazy" kennt.
    for (const [k, v] of Object.entries(props).sort((a, b) => (a[0] === 'src') - (b[0] === 'src'))) {
        if (v === undefined || v === null || v === false) continue;
        if (k.startsWith('on')) node.addEventListener(k.slice(2), v);
        else if (k in node && k !== 'list') node[k] = v;
        else node.setAttribute(k, v === true ? '' : v);
    }
    node.append(...children.flat().filter(c => c !== null && c !== undefined && c !== false));
    return node;
}

function deviceId() {
    let id = read('buecher_device');
    if (!id) { id = 'buecher-' + Math.random().toString(36).slice(2); write('buecher_device', id); }
    return id;
}

export const authorization = () => `MediaBrowser Client="Buecher", Device="Browser", DeviceId="${deviceId()}", Version="1.7.0"` + (state.token ? `, Token="${state.token}"` : '');

export async function api(path, options = {}) {
    const headers = { Authorization: authorization() };
    if (options.json !== undefined) { headers['Content-Type'] = 'application/json'; options.body = JSON.stringify(options.json); }
    const response = await fetch(base + path, { ...options, headers });
    if (!response.ok) throw Object.assign(new Error('HTTP ' + response.status), { status: response.status });
    return response;
}

// Anmeldung: vorhandene Jellyfin-Anmeldung im selben Browser übernehmen, sonst nachfragen.
const embedded = window.parent !== window ? new URLSearchParams(location.search).get('lesen') : null;

async function start() {
    const tokens = [];
    // In Jellyfin eingebettet zählt das Konto, das dort gerade angemeldet ist.
    if (embedded) { try { tokens.push(window.parent.ApiClient?.accessToken()); } catch { /* andere Herkunft */ } }
    try { tokens.push(...(JSON.parse(read('jellyfin_credentials') || '{}').Servers || []).map(s => s.AccessToken)); } catch { /* egal */ }
    tokens.push(read('buecher_token'));
    for (const token of tokens.filter(Boolean)) {
        state.token = token;
        try { state.user = await (await api('Users/Me')).json(); return embedded ? single(embedded) : load(); } catch (e) {
            if (e.status !== 401 && e.status !== 403) return fail('Der Jellyfin-Server antwortet nicht.');
        }
    }
    state.token = null;
    login();
}

function login(message) {
    const name = el('input', { name: 'user', autocomplete: 'username', autocapitalize: 'none', required: true });
    const password = el('input', { name: 'password', type: 'password', autocomplete: 'current-password' });
    app.replaceChildren(el('form', {
        className: 'login',
        onsubmit: async e => {
            e.preventDefault();
            try {
                const r = await (await api('Users/AuthenticateByName', { method: 'POST', json: { Username: name.value, Pw: password.value } })).json();
                state.token = r.AccessToken; state.user = r.User; write('buecher_token', r.AccessToken);
                load();
            } catch (err) { login(err.status === 401 ? 'Name oder Passwort stimmt nicht.' : 'Anmelden hat nicht geklappt. Läuft der Server?'); }
        }
    }, el('h1', {}, 'Bücher'), el('label', {}, 'Jellyfin-Name', name), el('label', {}, 'Passwort', password),
    message && el('p', { className: 'err', role: 'alert' }, message), el('button', { className: 'btn main' }, 'Anmelden')));
    name.focus();
}

function fail(text) {
    app.replaceChildren(el('div', { className: 'hint' }, el('p', {}, text), el('button', { className: 'btn', onclick: () => location.reload() }, 'Neu laden')));
}

async function load() {
    app.replaceChildren(el('p', { className: 'hint' }, 'Bücher werden geladen …'));
    try {
        const query = `Items?userId=${state.user.Id}&recursive=true&includeItemTypes=Book&fields=People,Genres,Overview,SortName,DateCreated&enableTotalRecordCount=false`;
        const [items, progress] = await Promise.all([api(query).then(r => r.json()), api('Buecher/Lesestand').then(r => r.json())]);
        state.progress = progress;
        state.books = items.Items.map(i => {
            const authors = (i.People || []).filter(p => p.Type === 'Author').map(p => p.Name);
            // Jellyfin trägt manchmal den Autorenordner als Reihe ein.
            const series = i.SeriesName && !authors.some(a => collator.compare(a, i.SeriesName) === 0) ? i.SeriesName : null;
            return { id: i.Id, title: i.Name, authors, series, volume: i.IndexNumber ?? null, genres: i.Genres || [], text: i.Overview, year: i.ProductionYear,
                sort: i.SortName || i.Name, added: i.DateCreated || '', cover: i.ImageTags?.Primary, played: !!i.UserData?.Played,
                find: [i.Name, i.SeriesName, ...authors, ...(i.Genres || [])].join(' ').toLocaleLowerCase('de') };
        });
        shell();
    } catch { fail('Die Bücher konnten nicht geladen werden.'); }
}

const views = [['', 'Übersicht'], ['autoren', 'Autoren'], ['reihen', 'Reihen'], ['genres', 'Genres']];
let main, nav;

// Nur ein Buch zeigen, wenn es aus der Jellyfin-Oberfläche geöffnet wurde.
async function single(id) {
    const tell = (what, percent) => window.parent.postMessage({ buecherregal: what, prozent: percent }, location.origin);
    app.replaceChildren();
    try {
        const [item, progress] = await Promise.all([api(`Items/${encodeURIComponent(id)}?userId=${state.user.Id}`).then(r => r.json()), api('Buecher/Lesestand').then(r => r.json())]);
        state.progress = progress;
        const b = { id: item.Id, title: item.Name, played: !!item.UserData?.Played };
        main = null;
        openReader(b, progress[b.id], saver(b), async finished => {
            if (finished && !b.played) { try { await api(`UserPlayedItems/${b.id}?userId=${state.user.Id}`, { method: 'POST' }); await api('Buecher/Lesestand/' + b.id, { method: 'DELETE' }); } catch { /* bleibt ungelesen */ } }
            tell('zu', finished ? 100 : state.progress[b.id]?.Percent || 0);
        });
    } catch {
        app.replaceChildren(el('div', { className: 'hint' }, el('p', {}, 'Das Buch konnte nicht geladen werden.'), el('button', { className: 'btn', onclick: () => tell('zu', 0) }, 'Schließen')));
    }
}

function shell() {
    main = el('main'); nav = el('nav', { 'aria-label': 'Ansichten' });
    const search = el('input', { type: 'search', placeholder: 'Titel, Autor, Reihe', 'aria-label': 'Bücher suchen', value: state.query,
        oninput: e => { state.query = e.target.value; render(); } });
    app.replaceChildren(el('header', {}, el('div', { className: 'bar' }, el('h1', {}, 'Bücher'), search), nav), main);
    render();
}

const byVolume = (a, b) => (a.volume ?? 1e9) - (b.volume ?? 1e9) || collator.compare(a.title, b.title);
const surname = n => n.trim().split(/\s+/).pop();
const sorts = {
    titel: ['Titel', (a, b) => collator.compare(a.sort, b.sort)],
    autor: ['Autor', (a, b) => collator.compare(surname(a.authors[0] || 'zzz'), surname(b.authors[0] || 'zzz')) || collator.compare(a.sort, b.sort)],
    neu: ['Neu hinzugefügt', (a, b) => b.added.localeCompare(a.added)]
};

function route() {
    const [view = '', name] = location.hash.replace(/^#\/?/, '').split('/');
    try { return { view, name: name && decodeURIComponent(name) }; } catch { return { view }; }
}

function group(key) {
    const map = new Map();
    for (const b of state.books) for (const k of [b[key]].flat()) if (k) map.set(k, [...(map.get(k) || []), b]);
    return map;
}

// Ganze Reihen als eine Kachel, damit einzelne Bücher zwischen vielen Heften nicht untergehen.
function collapse(books) {
    const map = new Map(), out = [];
    for (const b of books) { if (b.series) map.set(b.series, [...(map.get(b.series) || []), b]); else out.push(b); }
    for (const [name, list] of map) {
        if (list.length < 2) { out.push(...list); continue; }
        list.sort(byVolume);
        out.push({ ...list[0], group: name, count: list.length, title: name, sort: name, authors: [], played: list.every(b => b.played), added: list.reduce((x, b) => b.added > x ? b.added : x, '') });
    }
    return out;
}

// Beim Zurückkehren aus einem Buch bleibt die Seite an derselben Stelle.
function refresh() {
    const y = scrollY, shown = main.querySelector('.grid')?.childElementCount || 0;
    render(shown); scrollTo(0, y);
}

function render(shown) {
    const { view, name } = route();
    nav.replaceChildren(...views.map(([v, label]) => el('a', { href: '#/' + v, 'aria-current': v === view && 'page' }, label)));
    const words = state.query.toLocaleLowerCase('de').split(/\s+/).filter(Boolean);
    if (words.length) return section(`Suche: ${state.query.trim()}`, state.books.filter(b => words.every(w => b.find.includes(w))), 'Kein Buch passt zu dieser Suche.');

    const key = { autoren: 'authors', reihen: 'series', genres: 'genres' }[view];
    if (key) {
        const groups = group(key);
        if (name) return section(name, (groups.get(name) || []).sort(view === 'reihen' ? byVolume : sorts.titel[1]), 'Hier gibt es keine Bücher.', view === 'reihen');
        const names = [...groups.keys()].sort((a, b) => view === 'autoren' ? collator.compare(surname(a), surname(b)) || collator.compare(a, b) : collator.compare(a, b));
        return main.replaceChildren(names.length
            ? el('ul', { className: 'groups' }, names.map(n => el('li', {}, el('a', { href: `#/${view}/${encodeURIComponent(n)}` }, el('span', {}, n), el('span', {}, String(groups.get(n).length))))))
            : el('p', { className: 'hint' }, 'Noch nichts erkannt. Aktualisiere in Jellyfin die Metadaten deiner Bücher.'));
    }

    const reading = state.books.filter(b => { const p = state.progress[b.id]; return p && p.Percent < 99 && !b.played; })
        .sort((a, b) => state.progress[b.id].Updated.localeCompare(state.progress[a.id].Updated)).slice(0, 12);
    const select = el('select', { 'aria-label': 'Sortieren nach', onchange: e => { state.sort = e.target.value; write('buecher_sort', state.sort); render(); } },
        Object.entries(sorts).map(([v, [label]]) => el('option', { value: v, selected: v === state.sort }, label)));
    const order = (sorts[state.sort] || sorts.titel)[1];
    const toggle = el('label', { className: 'check' }, el('input', { type: 'checkbox', checked: state.grouped, onchange: e => { state.grouped = e.target.checked; write('buecher_gruppiert', state.grouped ? 'ja' : 'nein'); render(); } }), 'Reihen zusammenfassen');
    main.replaceChildren(...[
        reading.length && el('section', {}, el('div', { className: 'head' }, el('h2', {}, 'Weiterlesen')), el('div', { className: 'row' }, reading.map(b => card(b)))),
        el('section', {}, el('div', { className: 'head' }, el('h2', {}, `Alle Bücher (${state.books.length})`), el('div', { className: 'tools' }, toggle, select)),
            state.books.length ? grid((state.grouped ? collapse(state.books) : [...state.books]).sort(order), false, shown) : el('p', { className: 'hint' }, 'Jellyfin hat noch keine Bücher gefunden. Lege eine Bibliothek vom Typ „Bücher“ an.'))
    ].filter(Boolean));
}

function section(title, books, empty, volumes) {
    main.replaceChildren(el('div', { className: 'head' }, el('h2', {}, title)), books.length ? grid(books, volumes) : el('p', { className: 'hint' }, empty));
}

// Nur so viele Kacheln bauen, wie gebraucht werden. Der Rest folgt beim Scrollen.
let watcher = null;
function grid(books, volumes, shown = 0) {
    const box = el('div', { className: 'grid' }), end = el('div', { className: 'more', 'aria-hidden': 'true' });
    let done = 0;
    const add = count => { box.append(...books.slice(done, done + count).map(b => card(b, volumes))); done += count; if (done >= books.length) { watcher.disconnect(); end.remove(); } };
    watcher?.disconnect();
    watcher = new IntersectionObserver(e => { if (e.some(x => x.isIntersecting)) { add(60); if (done < books.length) { watcher.unobserve(end); watcher.observe(end); } } }, { rootMargin: '1200px' });
    add(Math.max(60, shown)); if (done < books.length) watcher.observe(end);
    return el('div', {}, box, done < books.length && end);
}

function cover(b) {
    let hue = 0; for (const c of b.title) hue = (hue * 31 + c.charCodeAt(0)) % 360;
    const p = b.group ? null : state.progress[b.id];
    const fake = el('span', { className: 'fake serif' }, el('span', {}, b.title), el('small', {}, b.authors[0] || ''));
    fake.style.background = `hsl(${hue} 32% 32%)`;
    return el('span', { className: 'cover' }, fake,
        b.cover && el('img', { src: `${base}Items/${b.id}/Images/Primary?maxHeight=400&quality=80&tag=${b.cover}`, alt: '', loading: 'lazy', onerror: e => e.target.remove() }),
        b.played ? el('span', { className: 'done' }, 'Gelesen') : p && p.Percent > 0 && el('progress', { max: 100, value: p.Percent, 'aria-label': `${Math.round(p.Percent)} Prozent gelesen` }));
}

function card(b, volumes) {
    if (b.group) return el('button', { className: 'book stack', onclick: () => { location.hash = '#/reihen/' + encodeURIComponent(b.group); } }, cover({ ...b, id: b.id }), el('span', { className: 't' }, b.group), el('span', { className: 's' }, `${b.count} Bände`));
    const sub = volumes && b.volume !== null ? `Band ${b.volume}` : b.authors.join(', ');
    return el('button', { className: 'book', onclick: () => detail(b) }, cover(b), el('span', { className: 't' }, b.title), el('span', { className: 's' }, sub));
}

function detail(b) {
    const dialog = el('dialog', { 'aria-label': b.title, onclose: () => dialog.remove(), onclick: e => { if (e.target === dialog || e.target.closest('a')) dialog.close(); } });
    const link = (view, name, label = name) => el('a', { href: `#/${view}/${encodeURIComponent(name)}`, onclick: () => { state.query = ''; document.querySelector('.bar input').value = ''; if (location.hash === `#/${view}/${encodeURIComponent(name)}`) render(); } }, label);
    const list = (view, names) => names.flatMap((n, i) => [i ? ', ' : null, link(view, n)]);
    const p = state.progress[b.id];
    const error = el('p', { className: 'err', role: 'alert' });
    dialog.append(el('div', { className: 'detail' }, cover(b),
        el('div', { className: 'meta' }, el('h2', {}, b.title),
            b.authors.length > 0 && el('p', {}, list('autoren', b.authors)),
            b.series && el('p', {}, link('reihen', b.series), b.volume !== null ? `, Band ${b.volume}` : ''),
            b.genres.length > 0 && el('p', {}, list('genres', b.genres)),
            b.year && el('p', {}, String(b.year))),
        el('div', { className: 'actions' },
            el('button', { className: 'btn main', onclick: () => { dialog.close(); readBook(b); } }, p && p.Percent > 0 ? `Weiterlesen (${Math.round(p.Percent)} %)` : 'Lesen'),
            el('button', { className: 'btn', onclick: async () => {
                try { await setPlayed(b, !b.played); dialog.close(); } catch { error.textContent = 'Das konnte nicht gespeichert werden.'; }
            } }, b.played ? 'Als ungelesen markieren' : 'Als gelesen markieren'),
            el('button', { className: 'btn', onclick: () => dialog.close() }, 'Schließen')),
        error, b.text && el('p', { className: 'text' }, plain(b.text))));
    document.body.append(dialog);
    prepare(b).catch(() => {});
    dialog.showModal();
}

const plain = html => new DOMParser().parseFromString(html.replace(/<br\s*\/?>|<\/p>/gi, '\n'), 'text/html').body.textContent.trim();

async function setPlayed(b, played) {
    await api(`UserPlayedItems/${b.id}?userId=${state.user.Id}`, { method: played ? 'POST' : 'DELETE' });
    b.played = played;
    if (state.progress[b.id]) { await api('Buecher/Lesestand/' + b.id, { method: 'DELETE' }); delete state.progress[b.id]; }
    refresh();
}

const saver = b => (position, percent, last) => {
    state.progress[b.id] = { Position: position, Percent: percent, Updated: new Date().toISOString() };
    return api('Buecher/Lesestand/' + b.id, { method: 'PUT', json: { Position: position, Percent: percent }, keepalive: !!last });
};

function readBook(b) {
    openReader(b, state.progress[b.id], saver(b), async finished => {
        if (finished && !b.played) { try { await setPlayed(b, true); } catch { /* bleibt ungelesen */ } }
        refresh();
    });
}

window.addEventListener('hashchange', () => { if (main) { state.query = ''; document.querySelector('.bar input').value = ''; render(); scrollTo(0, 0); } });
start();
