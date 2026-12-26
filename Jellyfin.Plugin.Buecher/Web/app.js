// Der Reader läuft in einem Rahmen über der Jellyfin-Oberfläche (siehe jellyfin.js) und zeigt genau ein Buch.
import { openReader } from './reader.js?v=1.18.0';

export const base = location.pathname.replace(/\/Buecher\/Leser\/?$/i, '') + '/';
const app = document.getElementById('app');
const query = new URLSearchParams(location.search);
let token = null;

export function read(key) { try { return localStorage.getItem(key); } catch { return null; } }
export function write(key, value) { try { localStorage.setItem(key, value); } catch { /* privater Modus */ } }

export function el(tag, props = {}, ...children) {
    const node = document.createElement(tag);
    for (const [k, v] of Object.entries(props)) {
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

export const authorization = () => `MediaBrowser Client="Buecherregal", Device="Browser", DeviceId="${deviceId()}", Version="1.18.0"` + (token ? `, Token="${token}"` : '');

export async function api(path, options = {}) {
    const headers = { Authorization: authorization() };
    if (options.json !== undefined) { headers['Content-Type'] = 'application/json'; options.body = JSON.stringify(options.json); }
    const response = await fetch(base + path, { ...options, headers });
    if (!response.ok) throw Object.assign(new Error('HTTP ' + response.status), { status: response.status });
    return response;
}

// Die Ansicht gehört zum Konto und gilt auf allen Geräten.
const keepView = view => api('Buecher/Ansicht', { method: 'PUT', json: view, keepalive: true }).catch(e => console.warn('Ansicht nicht gespeichert', e));

// Vor 1.16 merkte sich jedes Gerät seine Ansicht selbst. Die eigene Wahl einmal ins Konto übernehmen.
function viewOf(view) {
    if (view.Own || read('buecher_konto')) return view;
    write('buecher_konto', '1');
    const old = { Mode: read('buecher_modus') || 'blaettern', Theme: read('buecher_farbe') || 'hell', Size: Number(read('buecher_schrift')) || 110 };
    const now = `${old.Mode}|${old.Theme}|${old.Size}`;
    if (now === 'blaettern|hell|110' || now === read('buecher_vorgabe')) return view;
    keepView(old);
    return old;
}

const tell = percent => window.parent.postMessage({ buecherregal: 'zu', prozent: percent }, location.origin);

async function start() {
    const id = query.get('lesen');
    if (window.parent === window || !id) return location.replace(base + 'web/');
    // Es zählt das Konto, das gerade in Jellyfin angemeldet ist.
    try { token = window.parent.ApiClient?.accessToken(); } catch { /* andere Herkunft */ }
    try {
        const user = await (await api('Users/Me')).json();
        const [item, all, list] = await Promise.all([api(`Items/${encodeURIComponent(id)}?userId=${user.Id}`).then(r => r.json()), api('Buecher/Lesestand').then(r => r.json()), api('Buecher/Versionen/' + encodeURIComponent(id)).then(r => r.json())]);
        const wanted = query.get('version') ?? list.Selected;
        const version = list.Versions.some(v => v.Id === wanted) ? wanted : '';
        // Von vorn, wenn es gewünscht ist oder das Buch in Jellyfin als gelesen markiert wurde.
        const fresh = query.has('anfang') || (item.UserData?.Played && !item.UserData.PlaybackPositionTicks);
        let last = fresh ? null : all[item.Id];
        // Eine Stelle gilt nur in ihrer Fassung, der Anteil am Buch in allen.
        if (last && (last.Version || '') !== version) last = { Position: null, Percent: last.Percent };
        const save = (position, percent, final) => {
            last = { Position: position, Percent: percent, Version: version };
            return api('Buecher/Lesestand/' + item.Id, { method: 'PUT', json: last, keepalive: !!final });
        };
        const on = list.Features;
        const notes = (path = '', options) => api('Buecher/Kommentare/' + item.Id + path, options).then(r => r.json());
        // Lesezeichen und Markierungen des eigenen Kontos.
        const marks = (path = '', options) => api('Buecher/Lesezeichen/' + item.Id + path, options).then(r => r.json());
        const keepComic = view => api('Buecher/Ansicht/Serie/' + item.Id, { method: 'PUT', json: view, keepalive: true }).catch(e => console.warn('Ansicht nicht gespeichert', e));
        // Der nächste Teil wird erst am Ende gebraucht, darauf wartet das Öffnen nicht.
        const next = on.NextPart ? api('Buecher/Nachbarn/' + item.Id).then(r => r.json()).then(n => n.Next).catch(() => null) : Promise.resolve(null);
        openReader({ id: item.Id, title: item.Name, version, view: viewOf(list.View), keepView, notes, on, next, marks, comic: list.Comic, keepComic }, last, save, async (finished, follow) => {
            if (finished) {
                try {
                    await api('Buecher/Lesestand/' + item.Id + '?gelesen=true', { method: 'DELETE' });
                    await api(`UserPlayedItems/${item.Id}?userId=${user.Id}`, { method: 'POST' });
                } catch { /* bleibt ungelesen */ }
            }
            if (follow) return window.parent.postMessage({ buecherregal: 'weiter', prozent: 100, id: follow }, location.origin);
            tell(finished ? 100 : last?.Percent || 0);
        });
    } catch (e) {
        console.error(e);
        app.replaceChildren(el('div', { className: 'hint' }, el('p', {}, 'Das Buch konnte nicht geladen werden.'), el('button', { className: 'btn', onclick: () => tell(0) }, 'Schließen')));
    }
}

start();
