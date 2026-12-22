'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.hub) {
        return;
    }

    const ROUTE_HASH = '#/directstream';
    const PLAY_ICON_SVG =
        '<svg class="ds-nav-play-svg" viewBox="0 0 24 24" aria-hidden="true">' +
        '<path d="M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm-2 14.5v-9l6 4.5-6 4.5z"/>' +
        '</svg>';

    let enabled = false;
    let hubEl = null;
    let navObserver = null;
    let activeAbort = null;
    let debounceTimer = null;
    let selectedSite = 'all';
    let selectedType = 'all';
    let lastItems = [];

    function isDirectStreamRoute() {
        return (global.location.hash || '').toLowerCase().indexOf(ROUTE_HASH) === 0;
    }

    function readRouteQuery() {
        const hash = global.location.hash || '';
        const qIdx = hash.indexOf('?');
        if (qIdx < 0) {
            return '';
        }
        return (new URLSearchParams(hash.slice(qIdx + 1)).get('q') || '').trim();
    }

    function closeMobileDrawer() {
        const backdrop = document.querySelector('.MuiModal-backdrop, .MuiBackdrop-root');
        if (backdrop && typeof backdrop.click === 'function') {
            backdrop.click();
        }
    }

    function buildCard(item) {
        const card = document.createElement('div');
        card.className = 'ds-card';
        card.setAttribute('role', 'button');
        card.setAttribute('tabindex', '0');

        const poster = document.createElement('div');
        poster.className = 'ds-card-poster';

        if (item.posterUrl) {
            const img = document.createElement('img');
            img.loading = 'lazy';
            img.src = item.posterUrl;
            img.alt = item.title || '';
            poster.appendChild(img);
        } else {
            const icon = document.createElement('span');
            icon.className = 'material-icons';
            icon.style.fontSize = '42px';
            icon.style.opacity = '0.45';
            icon.textContent = item.isMovie === false ? 'tv' : 'movie';
            poster.appendChild(icon);
        }

        const badge = document.createElement('span');
        badge.className = 'ds-card-badge';
        badge.textContent = item.site || 'stream';
        poster.appendChild(badge);

        if (item.audioLabel) {
            const audioBadge = document.createElement('span');
            audioBadge.className = 'ds-card-audio-badge ' + (item.isDub ? 'ita' : 'sub-ita');
            audioBadge.textContent = item.audioLabel;
            poster.appendChild(audioBadge);
        }

        const overlay = document.createElement('div');
        overlay.className = 'ds-card-play-badge';
        overlay.innerHTML = '<span class="ds-card-play-circle"><span class="material-icons">play_arrow</span></span>';
        poster.appendChild(overlay);

        const titleEl = document.createElement('div');
        titleEl.className = 'ds-card-title';
        titleEl.title = item.title || '';
        titleEl.textContent = item.title || 'Sconosciuto';

        const metaEl = document.createElement('div');
        metaEl.className = 'ds-card-meta';
        metaEl.textContent = [item.year, item.isMovie === false ? 'Serie TV' : 'Film'].filter(Boolean).join(' • ');

        card.appendChild(poster);
        card.appendChild(titleEl);
        card.appendChild(metaEl);

        const activate = function () {
            const siblings = ns.episodePicker.findSiblings ? ns.episodePicker.findSiblings(item, lastItems) : [];
            ns.episodePicker.playItem(item, siblings);
        };
        card.addEventListener('click', activate);
        card.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                activate();
            }
        });
        return card;
    }

    function renderGrid() {
        if (!hubEl) {
            return;
        }
        const gridEl = hubEl.querySelector('.ds-hub-grid');
        const statusEl = hubEl.querySelector('.ds-hub-status');
        gridEl.innerHTML = '';

        const filtered = lastItems.filter(function (item) {
            if (selectedType === 'movie' && item.isMovie === false) {
                return false;
            }
            if (selectedType === 'tv' && item.isMovie !== false) {
                return false;
            }
            return true;
        });

        if (!filtered.length) {
            const input = hubEl.querySelector('.ds-hub-input');
            const q = input ? input.value.trim() : '';
            statusEl.textContent = q ? ('Nessun risultato trovato per "' + q + '".') : 'Cerca un film, una serie TV o un anime da riprodurre in streaming.';
            return;
        }

        statusEl.textContent = filtered.length + ' risultat' + (filtered.length === 1 ? 'o' : 'i') + ' disponibili in streaming';
        filtered.forEach(function (item) {
            gridEl.appendChild(buildCard(item));
        });
    }

    async function runHubSearch(query) {
        if (!hubEl) {
            return;
        }
        const cleaned = (query || '').trim();
        const statusEl = hubEl.querySelector('.ds-hub-status');
        const warningsEl = hubEl.querySelector('.ds-hub-warnings');
        const gridEl = hubEl.querySelector('.ds-hub-grid');

        if (cleaned.length < 2) {
            lastItems = [];
            gridEl.innerHTML = '';
            warningsEl.textContent = '';
            statusEl.textContent = 'Digita almeno 2 caratteri per cercare sui servizi VibraVid.';
            return;
        }

        if (activeAbort) {
            activeAbort.abort();
        }
        activeAbort = new AbortController();
        warningsEl.textContent = '';
        statusEl.textContent = 'Ricerca su VibraVid in corso...';

        try {
            const data = await ns.api.search(cleaned, activeAbort.signal, selectedSite);
            if (!hubEl) {
                return;
            }
            lastItems = (data && data.items) || [];
            const warnings = (data && data.warnings) || [];
            warningsEl.textContent = warnings.length ? ('Avvisi provider: ' + warnings.join(' | ')) : '';
            renderGrid();
        } catch (err) {
            if (err && err.name === 'AbortError') {
                return;
            }
            lastItems = [];
            gridEl.innerHTML = '';
            statusEl.textContent = 'Errore ricerca VibraVid: ' + ((err && err.message) || 'servizio non raggiungibile');
        }
    }

    function updateSegmentedSlide() {
        if (!hubEl) {
            return;
        }
        const types = ['all', 'movie', 'tv'];
        const idx = Math.max(0, types.indexOf(selectedType));
        const thumb = hubEl.querySelector('.ds-hub-segmented-thumb');
        if (thumb) {
            thumb.style.transform = 'translateX(' + (idx * 100) + '%)';
        }
        hubEl.querySelectorAll('.ds-hub-seg-btn').forEach(function (btn) {
            btn.classList.toggle('active', btn.getAttribute('data-type') === selectedType);
        });
    }

    function renderServiceSlider() {
        if (!hubEl) {
            return;
        }
        const slider = hubEl.querySelector('.ds-hub-services-slider');
        slider.innerHTML = '';

        const sites = ['all'].concat((ns.config && ns.config.enabledSites) || []);
        sites.forEach(function (site) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'ds-hub-chip' + (selectedSite === site ? ' active' : '');
            btn.textContent = site === 'all' ? 'Tutti i servizi' : site;
            btn.addEventListener('click', function () {
                selectedSite = site;
                slider.querySelectorAll('.ds-hub-chip').forEach(function (c) {
                    c.classList.toggle('active', c === btn);
                });
                if (typeof btn.scrollIntoView === 'function') {
                    btn.scrollIntoView({ behavior: 'smooth', inline: 'center', block: 'nearest' });
                }
                const input = hubEl && hubEl.querySelector('.ds-hub-input');
                if (input && input.value.trim().length >= 2) {
                    runHubSearch(input.value.trim());
                }
            });
            slider.appendChild(btn);
        });
    }

    function closeHub(navigateHome) {
        clearTimeout(debounceTimer);
        if (activeAbort) {
            activeAbort.abort();
            activeAbort = null;
        }
        if (hubEl && hubEl.parentNode) {
            hubEl.parentNode.removeChild(hubEl);
        }
        hubEl = null;

        if (navigateHome && isDirectStreamRoute()) {
            global.location.hash = '#/home';
        }
    }

    function openHub(initialQuery) {
        closeMobileDrawer();

        if (!hubEl) {
            hubEl = document.createElement('div');
            hubEl.className = 'ds-hub-root';
            hubEl.innerHTML =
                '<div class="ds-hub-header">' +
                    '<div class="ds-hub-brand">' +
                        '<span class="ds-hub-brand-icon">' + PLAY_ICON_SVG + '</span>' +
                        '<span>Streaming</span>' +
                    '</div>' +
                    '<button type="button" class="ds-hub-back-btn">' +
                        '<span class="material-icons" aria-hidden="true">arrow_back</span>' +
                        '<span>Torna a Jellyfin</span>' +
                    '</button>' +
                '</div>' +
                '<div class="ds-hub-body">' +
                    '<form class="ds-hub-searchbar">' +
                        '<input type="search" class="ds-hub-input" placeholder="Cerca film, serie TV o anime su VibraVid..." autocomplete="off" />' +
                        '<button type="submit" class="ds-hub-search-btn">' +
                            '<span class="material-icons" aria-hidden="true">search</span>' +
                            '<span>Cerca</span>' +
                        '</button>' +
                    '</form>' +
                    '<div class="ds-hub-segmented-wrap">' +
                        '<div class="ds-hub-segmented">' +
                            '<div class="ds-hub-segmented-thumb"></div>' +
                            '<button type="button" class="ds-hub-seg-btn active" data-type="all">Tutti</button>' +
                            '<button type="button" class="ds-hub-seg-btn" data-type="movie">Film</button>' +
                            '<button type="button" class="ds-hub-seg-btn" data-type="tv">Serie TV</button>' +
                        '</div>' +
                    '</div>' +
                    '<div class="ds-hub-services-slider"></div>' +
                    '<div class="ds-hub-status">Cerca un film, una serie TV o un anime da riprodurre in streaming.</div>' +
                    '<div class="ds-hub-warnings"></div>' +
                    '<div class="ds-hub-grid"></div>' +
                '</div>';

            hubEl.querySelector('.ds-hub-back-btn').addEventListener('click', function () {
                closeHub(true);
            });

            hubEl.querySelectorAll('.ds-hub-seg-btn').forEach(function (btn) {
                btn.addEventListener('click', function () {
                    selectedType = btn.getAttribute('data-type') || 'all';
                    updateSegmentedSlide();
                    renderGrid();
                });
            });

            const form = hubEl.querySelector('.ds-hub-searchbar');
            const input = hubEl.querySelector('.ds-hub-input');
            form.addEventListener('submit', function (e) {
                e.preventDefault();
                clearTimeout(debounceTimer);
                runHubSearch(input.value);
            });
            input.addEventListener('input', function () {
                clearTimeout(debounceTimer);
                debounceTimer = setTimeout(function () {
                    if (input.value.trim().length >= 3) {
                        runHubSearch(input.value);
                    }
                }, 550);
            });

            document.body.appendChild(hubEl);
            updateSegmentedSlide();
            renderServiceSlider();
        }

        const inputEl = hubEl.querySelector('.ds-hub-input');
        const q = (initialQuery !== undefined ? initialQuery : readRouteQuery()).trim();
        if (q) {
            inputEl.value = q;
            runHubSearch(q);
        }
        setTimeout(function () {
            if (inputEl) {
                inputEl.focus();
            }
        }, 50);
    }

    /**
     * Ensures every "Streaming" link in Jellyfin 12's sidebar drawer and top bar
     * displays a crisp Play SVG icon (never a fallback letter "S" avatar).
     */
    function upgradeExistingNavIcons() {
        document.querySelectorAll('a[href^="#/directstream"]').forEach(function (anchor) {
            if (anchor.querySelector('.ds-nav-play-svg')) {
                return;
            }
            const iconBox = anchor.querySelector('.MuiListItemIcon-root, .MuiAvatar-root, .material-icons, svg');
            if (iconBox) {
                if (iconBox.classList && iconBox.classList.contains('MuiListItemIcon-root')) {
                    iconBox.innerHTML = PLAY_ICON_SVG;
                } else {
                    const wrap = document.createElement('span');
                    wrap.style.display = 'inline-flex';
                    wrap.style.alignItems = 'center';
                    wrap.innerHTML = PLAY_ICON_SVG;
                    iconBox.replaceWith(wrap);
                }
            }
        });
    }

    /**
     * Hides the virtual DirectStreamChannel library entry from Jellyfin's top bar,
     * overflow menu, and user sidebar while preserving TV casting, Dashboard plugin settings,
     * and our dedicated "Streaming" (#/directstream) entry.
     */
    function hideVirtualChannelNavLinks() {
        const selectors = [
            'header.MuiAppBar-root a',
            'header.MuiAppBar-root button',
            '#user-view-overflow-menu a',
            '#user-view-overflow-menu li',
            '.MuiDrawer-paper a'
        ].join(', ');

        document.querySelectorAll(selectors).forEach(function (el) {
            if (el.getAttribute('data-ds-nav') === 'true') {
                return;
            }
            const href = (el.getAttribute('href') || '').toLowerCase();
            if (href.indexOf('#/directstream') === 0
                || href.indexOf('configurationpage') >= 0
                || href.indexOf('dashboard') >= 0
                || href.indexOf('plugins') >= 0) {
                return;
            }

            const label = (el.textContent || '').trim();
            if (label !== 'DirectStream') {
                return;
            }

            // Do not hide inside admin dashboard drawer
            if (el.closest && el.closest('#dashboardPage, .dashboardDocument')) {
                return;
            }

            const drawerLi = el.closest ? el.closest('.MuiDrawer-paper li, #user-view-overflow-menu li') : null;
            const target = drawerLi || el;
            if (target.style.display !== 'none') {
                target.style.setProperty('display', 'none', 'important');
                target.setAttribute('data-ds-hidden-channel', 'true');
            }
        });
    }

    function ensureNavLinks() {
        if (!enabled) {
            return;
        }

        hideVirtualChannelNavLinks();
        upgradeExistingNavIcons();

        const drawerLists = document.querySelectorAll('.MuiDrawer-paper ul.MuiList-root');
        drawerLists.forEach(function (ul) {
            if (ul.querySelector('a[href^="#/directstream"]')) {
                return;
            }
            const refLink = ul.querySelector('a[href="#/home"], a[href*="favorites"], a[href*="seerrfinTab"]');
            if (!refLink || !refLink.parentElement) {
                return;
            }

            const liClone = refLink.parentElement.cloneNode(true);
            const anchor = liClone.querySelector('a');
            if (!anchor) {
                return;
            }
            anchor.setAttribute('href', ROUTE_HASH);
            anchor.setAttribute('data-ds-nav', 'true');
            anchor.classList.remove('Mui-selected');

            const iconSlot = anchor.querySelector('.MuiListItemIcon-root, .material-icons, svg');
            if (iconSlot) {
                if (iconSlot.classList && iconSlot.classList.contains('MuiListItemIcon-root')) {
                    iconSlot.innerHTML = PLAY_ICON_SVG;
                } else {
                    const wrap = document.createElement('span');
                    wrap.innerHTML = PLAY_ICON_SVG;
                    iconSlot.replaceWith(wrap);
                }
            }
            const textEl = anchor.querySelector('.MuiListItemText-primary, .MuiTypography-root, span:last-child');
            if (textEl) {
                textEl.textContent = 'Streaming';
            }

            refLink.parentElement.parentNode.insertBefore(liClone, refLink.parentElement.nextSibling);
        });

        const toolbars = document.querySelectorAll('header.MuiAppBar-root .MuiToolbar-root > .MuiStack-root');
        toolbars.forEach(function (stack) {
            if (stack.querySelector('a[href^="#/directstream"]')) {
                return;
            }
            const refLink = stack.querySelector('a[href*="favorites"], a[href*="seerrfinTab"], a[href="#/home"]');
            if (!refLink) {
                return;
            }

            const linkClone = refLink.cloneNode(true);
            linkClone.setAttribute('href', ROUTE_HASH);
            linkClone.setAttribute('data-ds-nav', 'true');
            const iconSlot = linkClone.querySelector('.material-icons, svg, .MuiAvatar-root');
            if (iconSlot) {
                const wrap = document.createElement('span');
                wrap.style.display = 'inline-flex';
                wrap.innerHTML = PLAY_ICON_SVG;
                iconSlot.replaceWith(wrap);
            }
            const labelEl = linkClone.querySelector('span:last-child, p');
            if (labelEl) {
                labelEl.textContent = 'Streaming';
            }
            refLink.parentNode.insertBefore(linkClone, refLink.nextSibling);
        });
    }

    function handleClick(e) {
        const link = e.target && e.target.closest ? e.target.closest('a[href^="#/directstream"]') : null;
        if (!link) {
            return;
        }
        e.preventDefault();
        e.stopPropagation();
        if (!isDirectStreamRoute()) {
            global.location.hash = ROUTE_HASH;
        }
        openHub();
    }

    function handleRouteChange() {
        if (!enabled) {
            return;
        }
        if (isDirectStreamRoute()) {
            openHub(readRouteQuery());
        } else if (hubEl) {
            closeHub(false);
        }
    }

    ns.hub = {
        open: function (query) {
            const targetHash = query ? (ROUTE_HASH + '?q=' + encodeURIComponent(query)) : ROUTE_HASH;
            if (global.location.hash !== targetHash) {
                global.location.hash = targetHash;
            }
            openHub(query || '');
        },

        close: function () {
            closeHub(true);
        },

        start: function () {
            if (enabled) {
                return;
            }
            enabled = true;
            ensureNavLinks();
            document.addEventListener('click', handleClick, true);
            global.addEventListener('hashchange', handleRouteChange);
            navObserver = new MutationObserver(ensureNavLinks);
            navObserver.observe(document.body, { childList: true, subtree: true });
            handleRouteChange();
        },

        stop: function () {
            enabled = false;
            document.removeEventListener('click', handleClick, true);
            global.removeEventListener('hashchange', handleRouteChange);
            if (navObserver) {
                navObserver.disconnect();
                navObserver = null;
            }
            closeHub(false);
        }
    };
})(window);
