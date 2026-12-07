'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.api) {
        return;
    }

    const matchCache = new Map();
    const MAX_CLIENT_CACHE = 80;

    function getApiClient() {
        return global.ApiClient || null;
    }

    function buildUrl(relativePath) {
        const client = getApiClient();
        if (client && typeof client.getUrl === 'function') {
            return client.getUrl(relativePath);
        }
        return '/' + String(relativePath || '').replace(/^\/+/, '');
    }

    function buildAuthHeaders(extra) {
        const headers = Object.assign({ Accept: 'application/json' }, extra || {});
        const client = getApiClient();
        if (client && typeof client.accessToken === 'function') {
            const token = client.accessToken();
            if (token) {
                headers['X-Emby-Token'] = token;
            }
        }
        return headers;
    }

    async function requestJson(method, relativePath, body, signal) {
        const init = {
            method: method,
            headers: buildAuthHeaders(body !== undefined ? { 'Content-Type': 'application/json' } : null),
            signal: signal
        };
        if (body !== undefined) {
            init.body = JSON.stringify(body);
        }

        const resp = await fetch(buildUrl(relativePath), init);
        const text = await resp.text();
        let data = null;
        if (text) {
            try {
                data = JSON.parse(text);
            } catch (_) {
                data = { error: text };
            }
        }

        if (!resp.ok) {
            const err = new Error((data && data.error) || ('HTTP ' + resp.status));
            err.status = resp.status;
            err.code = data && data.code;
            throw err;
        }

        return data;
    }

    function cacheKeyForMatch(req) {
        return [
            req.mediaType || 'movie',
            req.tmdbId || '',
            (req.title || '').trim().toLowerCase(),
            req.year || ''
        ].join('|');
    }

    ns.api = {
        buildUrl: buildUrl,

        getClientConfig: function (signal) {
            return requestJson('GET', 'DirectStream/client-config', undefined, signal);
        },

        search: function (query, signal) {
            const encoded = encodeURIComponent(String(query || '').trim());
            return requestJson('GET', 'DirectStream/search?query=' + encoded, undefined, signal);
        },

        match: async function (matchRequest, signal) {
            const key = cacheKeyForMatch(matchRequest);
            if (matchCache.has(key)) {
                return matchCache.get(key);
            }

            const result = await requestJson('POST', 'DirectStream/match', matchRequest, signal);
            if (matchCache.size >= MAX_CLIENT_CACHE) {
                matchCache.delete(matchCache.keys().next().value);
            }
            matchCache.set(key, result);
            return result;
        },

        getSeasons: function (site, payload, signal) {
            return requestJson('POST', 'DirectStream/seasons', { site: site, payload: payload }, signal);
        },

        resolve: function (site, payload, season, episode, signal) {
            const body = { site: site, payload: payload };
            if (season) {
                body.season = season;
            }
            if (episode) {
                body.episode = episode;
            }
            return requestJson('POST', 'DirectStream/resolve', body, signal);
        },

        closeSession: function (sessionId) {
            if (!sessionId) {
                return Promise.resolve();
            }
            const url = buildUrl('DirectStream/session/' + encodeURIComponent(sessionId));
            return fetch(url, {
                method: 'DELETE',
                headers: buildAuthHeaders(),
                keepalive: true
            }).catch(function () {
                // Best-effort cleanup
            });
        }
    };
})(window);
