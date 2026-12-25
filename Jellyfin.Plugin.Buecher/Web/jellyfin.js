// Meldet das Bücherregal in der Jellyfin-Oberfläche als Abspieler für Bücher an.
// Jellyfin nimmt den Abspieler mit der kleinsten Priorität, die eingebauten haben 1.
// Browser halten oft eine alte config.json fest, in der dieser Abspieler noch fehlt.
// Jellyfin lädt sie genau einmal per XMLHttpRequest. Eine eigene Adresse umgeht den alten Stand.
{
    const open = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function (method, url, ...rest) {
        if (/(^|\/)config\.json$/.test(String(url))) {
            XMLHttpRequest.prototype.open = open;
            url = url + '?buecherregal=' + Date.now();
        }
        return open.call(this, method, url, ...rest);
    };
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
        frame.src = '../Buecher/Leser?lesen=' + encodeURIComponent(this.item.Id) + (restart ? '&anfang=1' : '');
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
