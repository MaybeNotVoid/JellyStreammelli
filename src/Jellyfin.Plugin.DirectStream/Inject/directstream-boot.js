'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.booted) {
        return;
    }
    ns.booted = true;
    ns.version = '1.3.1.0';

    let started = false;
    let inFlight = false;

    async function init() {
        if (started || inFlight) {
            return;
        }
        if (!ns.api || !ns.api.isReady()) {
            return;
        }

        inFlight = true;
        try {
            const config = await ns.api.getClientConfig();
            ns.config = config || {};
            started = true;

            if (ns.config.enableSidebarStreamingSection !== false && ns.hub) {
                ns.hub.start();
            }
            if (ns.config.enableSearchStreamingRow !== false && ns.searchRow) {
                ns.searchRow.start();
            }
            if (ns.config.enableSeerrFinModalButton !== false && ns.seerrFinBridge) {
                ns.seerrFinBridge.start();
            }

            console.info('DirectStream • v' + ns.version + ' attivo', ns.config);
        } catch (err) {
            console.warn('DirectStream • init in attesa:', err && err.message ? err.message : err);
        } finally {
            inFlight = false;
        }
    }

    function scheduleBootstrap() {
        let attempts = 0;
        const timer = setInterval(function () {
            attempts++;
            if (started || attempts > 120) {
                clearInterval(timer);
                return;
            }
            init();
        }, 500);

        global.addEventListener('hashchange', function () {
            if (!started) {
                init();
            }
        });
        document.addEventListener('viewshow', function () {
            if (!started) {
                init();
            }
        });
        init();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', scheduleBootstrap);
    } else {
        scheduleBootstrap();
    }
})(window);
