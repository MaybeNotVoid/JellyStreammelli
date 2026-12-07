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

    function readAccessToken(client) {
        if (!client) {
            return '';
        }
        if (typeof client.accessToken === 'function') {
            const t = client.accessToken();
            if (t) {
                return t;
            }
        }
        return (client._serverInfo && client._serverInfo.AccessToken) || '';
    }

    function buildAuthHeaders(extra) {
        const headers = Object.assign({ Accept: 'application/json' }, extra || {});
        const client = getApiClient();
        const token = readAccessToken(client);
        if (token) {
            headers['X-Emby-Token'] = token;
            headers['Authorization'] = 'MediaBrowser Token="' + token + '"';
        }
        return headers;
    }

    async function requestJson(method, relativePath, body, signal) {
        const client = getApiClient();
        const url = buildUrl(relativePath);

        // Prefer Jellyfin's native ApiClient.ajax when no AbortSignal is needed, or fetch with full auth headers
        if (client && typeof client.ajax === 'function' && !signal) {
            try {
                const opts = {
                    url: url,
                    type: method,
                    dataType: 'json',
                    cache: false
                };
                if (body !== undefined) {
                    opts.contentType = 'application/json';
                    opts.data = JSON.stringify(body);
                }
                return await client.ajax(opts);
            } catch (ajaxErr) {
                // Fall through to structured error handling
                let msg = 'HTTP ' + ((ajaxErr && ajaxErr.status) || 'error');
                if (ajaxErr && typeof ajaxErr.json === 'function') {
                    try {
                        const parsed = await ajaxErr.json();
                        if (parsed && (parsed.error || parsed.message || parsed.Message)) {
                            msg = parsed.error || parsed.message || parsed.Message;
                        }
                    } catch (_) {}
                } else if (ajaxErr && ajaxErr.message) {
                    msg = ajaxErr.message;
                }
                const err = new Error(msg);
                err.status = ajaxErr && ajaxErr.status;
                throw err;
            }
        }

        const init = {
            method: method,
            headers: buildAuthHeaders(body !== undefined ? { 'Content-Type': 'application/json' } : null),
            signal: signal,
            credentials: 'same-origin'
        };
        if (body !== undefined) {
            init.body = JSON.stringify(body);
        }

        const resp = await fetch(url, init);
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
            const err = new Error((data && (data.error || data.message || data.Message)) || ('HTTP ' + resp.status));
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
        isReady: function () {
            const client = getApiClient();
            return !!(client && (typeof client.ajax === 'function' || readAccessToken(client)));
        },

        getClientConfig: function (signal) {
            return requestJson('GET', 'DirectStream/client-config', undefined, signal);
        },

        search: function (query, signal, site) {
            let path = 'DirectStream/search?query=' + encodeURIComponent(String(query || '').trim());
            if (site && site !== 'all') {
                path += '&site=' + encodeURIComponent(site);
            }
            return requestJson('GET', path, undefined, signal);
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
                keepalive: true,
                credentials: 'same-origin'
            }).catch(function () {});
        },

        getCastSessions: function (signal) {
            return requestJson('GET', 'DirectStream/cast/sessions', undefined, signal);
        },

        castPlay: function (payload, signal) {
            return requestJson('POST', 'DirectStream/cast/play', payload, signal);
        }
    };
})(window);
