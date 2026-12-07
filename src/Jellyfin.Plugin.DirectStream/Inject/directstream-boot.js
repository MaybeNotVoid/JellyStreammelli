'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.booted) {
        return;
    }
    ns.booted = true;

    let started = false;

    async function init() {
        if (started) {
            return;
        }
        if (!global.ApiClient || typeof global.ApiClient.accessToken !== 'function' || !global.ApiClient.accessToken()) {
            return;
        }
        started = true;

        try {
            const config = await ns.api.getClientConfig();
            ns.config = config || {};

            if (ns.config.enableSearchStreamingRow !== false && ns.searchRow) {
                ns.searchRow.start();
            }
            if (ns.config.enableSeerrFinModalButton !== false && ns.seerrFinBridge) {
                ns.seerrFinBridge.start();
            }
        } catch (err) {
            started = false;
            console.warn('DirectStream: initialization deferred:', err && err.message ? err.message : err);
        }
    }

    function scheduleBootstrap() {
        let attempts = 0;
        const timer = setInterval(function () {
            attempts++;
            if (started || attempts > 60) {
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
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', scheduleBootstrap);
    } else {
        scheduleBootstrap();
    }
})(window);
