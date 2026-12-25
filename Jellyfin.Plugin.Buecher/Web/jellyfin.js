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

// Versionsmenü auf der Buchseite, an derselben Stelle und im selben Stil wie bei Filmen.
document.addEventListener('viewshow', async e => {
    const page = e.target;
    if (page?.id !== 'itemDetailPage') return;
    page.querySelector('.buecherVersionen')?.remove();
    const id = new URLSearchParams(location.hash.split('?')[1]).get('id'), api = window.ApiClient;
    if (!id || !api?.getCurrentUserId()) return;
    const mark = page.buecherAnfrage = {};
    try {
        const item = await api.getItem(api.getCurrentUserId(), id);
        if (item.Type !== 'Book') return;
        const list = await api.getJSON(api.getUrl('Buecher/Versionen/' + id));
        if (page.buecherAnfrage !== mark || list.Versions.length < 2) return;
        const form = document.createElement('form'), box = document.createElement('div'), select = document.createElement('select', { is: 'emby-select' });
        form.className = 'trackSelections focuscontainer-x buecherVersionen';
        form.addEventListener('submit', x => x.preventDefault());
        box.className = 'selectContainer trackSelectionFieldContainer flex-shrink-zero';
        select.setAttribute('is', 'emby-select');
        select.setAttribute('label', 'Version');
        select.className = 'detailTrackSelect';
        for (const v of list.Versions) select.add(new Option(v.Name, v.Id));
        select.value = chosen.get(id) ?? list.Selected;
        select.addEventListener('change', () => chosen.set(id, select.value));
        box.append(select);
        form.append(box);
        const place = page.querySelector('.trackSelections');
        place ? place.after(form) : page.querySelector('.mainDetailButtons')?.after(form);
    } catch (error) {
        console.warn('Bücherregal: Versionen nicht geladen', error);
    }
}, true);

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
