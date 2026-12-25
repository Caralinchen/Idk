// Der Reader läuft in einem Rahmen über der Jellyfin-Oberfläche (siehe jellyfin.js) und zeigt genau ein Buch.
import { openReader } from './reader.js?v=1.13.1';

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

export const authorization = () => `MediaBrowser Client="Buecherregal", Device="Browser", DeviceId="${deviceId()}", Version="1.13.1"` + (token ? `, Token="${token}"` : '');

export async function api(path, options = {}) {
    const headers = { Authorization: authorization() };
    if (options.json !== undefined) { headers['Content-Type'] = 'application/json'; options.body = JSON.stringify(options.json); }
    const response = await fetch(base + path, { ...options, headers });
    if (!response.ok) throw Object.assign(new Error('HTTP ' + response.status), { status: response.status });
    return response;
}

// Die Ansicht aus den Plugin-Einstellungen gilt, sobald sie dort geändert wurde.
// Was danach im Reader unter "Aa" umgestellt wird, bleibt auf diesem Gerät, bis sich die Einstellung wieder ändert.
function prefer(view) {
    if (!view) return;
    const now = `${view.Mode}|${view.Theme}|${view.Size}`, known = read('buecher_vorgabe');
    if (known === now) return;
    // Beim ersten Mal soll die Werkseinstellung niemandem die eigene Ansicht wegnehmen.
    if (known !== null || now !== 'blaettern|hell|110') {
        write('buecher_modus', view.Mode); write('buecher_farbe', view.Theme); write('buecher_schrift', view.Size);
    }
    write('buecher_vorgabe', now);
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
        prefer(list.View);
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
        openReader({ id: item.Id, title: item.Name, version }, last, save, async finished => {
            if (finished) {
                try {
                    await api('Buecher/Lesestand/' + item.Id, { method: 'DELETE' });
                    await api(`UserPlayedItems/${item.Id}?userId=${user.Id}`, { method: 'POST' });
                } catch { /* bleibt ungelesen */ }
            }
            tell(finished ? 100 : last?.Percent || 0);
        });
    } catch (e) {
        console.error(e);
        app.replaceChildren(el('div', { className: 'hint' }, el('p', {}, 'Das Buch konnte nicht geladen werden.'), el('button', { className: 'btn', onclick: () => tell(0) }, 'Schließen')));
    }
}

start();
