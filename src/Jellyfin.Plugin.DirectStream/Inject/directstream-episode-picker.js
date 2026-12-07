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
                    season: seasonObj.number,
                    episode: ep.number,
                    episodeName: ep.name
                });
            });
            listEl.appendChild(btn);
        });
    }

    async function openForSeries(item) {
        close();

        modalEl = document.createElement('div');
        modalEl.className = 'ds-ep-backdrop';
        modalEl.innerHTML =
            '<div class="ds-ep-dialog" role="dialog" aria-modal="true">' +
                '<div class="ds-ep-header">' +
                    '<div class="ds-ep-title"></div>' +
                    '<button type="button" class="ds-ep-close" aria-label="Chiudi">&times;</button>' +
                '</div>' +
                '<div class="ds-ep-seasons"></div>' +
                '<div class="ds-ep-list"><div class="ds-ep-empty">Caricamento stagioni (le serie lunghe possono richiedere 20–40s la prima volta)...</div></div>' +
            '</div>';

        modalEl.querySelector('.ds-ep-title').textContent = (item.title || 'Serie TV') + ' (' + item.site + ')';
        modalEl.querySelector('.ds-ep-close').addEventListener('click', close);
        modalEl.addEventListener('click', function (e) {
            if (e.target === modalEl) {
                close();
            }
        });
        document.body.appendChild(modalEl);

        activeAbort = new AbortController();
        const seasonsEl = modalEl.querySelector('.ds-ep-seasons');
        const listEl = modalEl.querySelector('.ds-ep-list');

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

    ns.episodePicker = {
        close: close,
        openForSeries: openForSeries,

        playItem: function (item) {
            if (!item) {
                return;
            }
            if (item.isMovie === false || item.mediaType === 'tv') {
                openForSeries(item);
            } else {
                ns.player.openAndResolve({
                    site: item.site,
                    payload: item.payload,
                    title: item.title,
                    year: item.year
                });
            }
        }
    };
})(window);
