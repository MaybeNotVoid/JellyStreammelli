'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.episodePicker) {
        return;
    }

    let modalEl = null;
    let activeAbort = null;

    function close() {
        if (activeAbort) {
            activeAbort.abort();
            activeAbort = null;
        }
        if (modalEl && modalEl.parentNode) {
            modalEl.parentNode.removeChild(modalEl);
        }
        modalEl = null;
    }

    function normalizeBaseTitle(title) {
        return String(title || '')
            .replace(/\s*[\(\[]\s*(sub[\s\-]?ita|ita|dub[\s\-]?ita|jap|jpn|eng)\s*[\)\]]\s*$/i, '')
            .toLowerCase()
            .replace(/[^a-z0-9]+/g, ' ')
            .trim();
    }

    function formatVersionLabel(item) {
        const tag = item.audioLabel ? (item.audioLabel + ' • ') : '';
        return tag + (item.site || 'stream');
    }

    function dedupeVariants(primary, alternatives) {
        const list = [];
        const seen = new Set();
        [primary].concat(Array.isArray(alternatives) ? alternatives : []).forEach(function (it) {
            if (!it) {
                return;
            }
            const key = (it.site || '') + ':' + (it.id || it.title || '');
            if (!seen.has(key)) {
                seen.add(key);
                list.push(it);
            }
        });
        return list;
    }

    function renderEpisodes(listEl, item, seasonObj) {
        listEl.innerHTML = '';
        const episodes = (seasonObj && seasonObj.episodes) || [];
        if (!episodes.length) {
            listEl.innerHTML = '<div class="ds-ep-empty">Nessun episodio disponibile per questa stagione.</div>';
            return;
        }

        episodes.forEach(function (ep) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'ds-ep-row';
            btn.innerHTML =
                '<span><strong>E' + ep.number + '</strong> — <span class="ds-ep-name"></span></span>' +
                '<span class="material-icons" aria-hidden="true">play_arrow</span>';
            btn.querySelector('.ds-ep-name').textContent = ep.name || ('Episodio ' + ep.number);
            btn.addEventListener('click', function () {
                close();
                ns.player.openAndResolve({
                    site: item.site,
                    payload: item.payload,
                    title: item.title,
                    year: item.year,
                    isAnime: item.isAnime === true,
                    isDub: item.isDub === true,
                    audioLabel: item.audioLabel || null,
                    season: seasonObj.number,
                    episode: ep.number,
                    episodeName: ep.name
                });
            });
            listEl.appendChild(btn);
        });
    }

    async function loadSeasonsIntoModal(item) {
        if (!modalEl) {
            return;
        }
        if (activeAbort) {
            activeAbort.abort();
        }
        activeAbort = new AbortController();

        const titleEl = modalEl.querySelector('.ds-ep-title');
        const seasonsEl = modalEl.querySelector('.ds-ep-seasons');
        const listEl = modalEl.querySelector('.ds-ep-list');

        titleEl.textContent = (item.title || 'Serie TV') + ' (' + formatVersionLabel(item) + ')';
        seasonsEl.innerHTML = '';
        listEl.innerHTML = '<div class="ds-ep-empty">Caricamento stagioni (le serie lunghe possono richiedere 20–40s la prima volta)...</div>';

        try {
            const data = await ns.api.getSeasons(item.site, item.payload, activeAbort.signal);
            if (!modalEl) {
                return;
            }
            const seasons = (data && data.seasons) || [];
            if (!seasons.length) {
                listEl.innerHTML = '<div class="ds-ep-empty">Nessuna stagione trovata su ' + item.site + '.</div>';
                return;
            }

            seasons.forEach(function (season, idx) {
                const tab = document.createElement('button');
                tab.type = 'button';
                tab.className = 'ds-ep-season-btn' + (idx === 0 ? ' active' : '');
                tab.textContent = season.name || ('Stagione ' + season.number);
                tab.addEventListener('click', function () {
                    seasonsEl.querySelectorAll('.ds-ep-season-btn').forEach(function (b) {
                        b.classList.remove('active');
                    });
                    tab.classList.add('active');
                    renderEpisodes(listEl, item, season);
                });
                seasonsEl.appendChild(tab);
            });

            renderEpisodes(listEl, item, seasons[0]);
        } catch (err) {
            if (err && err.name === 'AbortError') {
                return;
            }
            listEl.innerHTML = '<div class="ds-ep-empty">Errore caricamento stagioni: ' +
                ((err && err.message) || 'servizio non disponibile') + '</div>';
        }
    }

    function openForSeries(item, alternatives) {
        close();
        const variants = dedupeVariants(item, alternatives);
        let currentVariant = variants[0];

        modalEl = document.createElement('div');
        modalEl.className = 'ds-ep-backdrop';
        modalEl.innerHTML =
            '<div class="ds-ep-dialog" role="dialog" aria-modal="true">' +
                '<div class="ds-ep-header">' +
                    '<div class="ds-ep-title"></div>' +
                    '<button type="button" class="ds-ep-close" aria-label="Chiudi">&times;</button>' +
                '</div>' +
                '<div class="ds-ep-versions" hidden></div>' +
                '<div class="ds-ep-seasons"></div>' +
                '<div class="ds-ep-list"></div>' +
            '</div>';

        modalEl.querySelector('.ds-ep-close').addEventListener('click', close);
        modalEl.addEventListener('click', function (e) {
            if (e.target === modalEl) {
                close();
            }
        });

        const versionsEl = modalEl.querySelector('.ds-ep-versions');
        if (variants.length > 1) {
            versionsEl.hidden = false;
            variants.forEach(function (variant, idx) {
                const vBtn = document.createElement('button');
                vBtn.type = 'button';
                vBtn.className = 'ds-ep-version-btn' + (idx === 0 ? ' active' : '') + (variant.isDub ? ' is-dub' : '');
                vBtn.textContent = formatVersionLabel(variant);
                vBtn.addEventListener('click', function () {
                    if (currentVariant === variant) {
                        return;
                    }
                    currentVariant = variant;
                    versionsEl.querySelectorAll('.ds-ep-version-btn').forEach(function (b) {
                        b.classList.remove('active');
                    });
                    vBtn.classList.add('active');
                    loadSeasonsIntoModal(variant);
                });
                versionsEl.appendChild(vBtn);
            });
        }

        document.body.appendChild(modalEl);
        loadSeasonsIntoModal(currentVariant);
    }

    ns.episodePicker = {
        close: close,
        openForSeries: openForSeries,

        findSiblings: function (item, pool) {
            if (!item || !Array.isArray(pool) || pool.length <= 1) {
                return [];
            }
            const base = normalizeBaseTitle(item.title);
            if (!base) {
                return [];
            }
            return pool.filter(function (cand) {
                if (!cand || cand === item) {
                    return false;
                }
                if ((cand.isMovie === false) !== (item.isMovie === false)) {
                    return false;
                }
                return normalizeBaseTitle(cand.title) === base;
            });
        },

        playItem: function (item, alternatives) {
            if (!item) {
                return;
            }
            if (item.isMovie === false || item.mediaType === 'tv') {
                openForSeries(item, alternatives);
            } else {
                ns.player.openAndResolve({
                    site: item.site,
                    payload: item.payload,
                    title: item.title,
                    year: item.year,
                    isAnime: item.isAnime === true,
                    isDub: item.isDub === true,
                    audioLabel: item.audioLabel || null
                });
            }
        }
    };
})(window);
