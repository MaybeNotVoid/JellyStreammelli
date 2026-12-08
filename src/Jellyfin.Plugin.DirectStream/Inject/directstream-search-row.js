'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.searchRow) {
        return;
    }

    const DEBOUNCE_MS = 450;
    const MIN_QUERY_LEN = 3;

    let enabled = false;
    let observer = null;
    let debounceTimer = null;
    let observerThrottleTimer = null;
    let activeAbort = null;
    let activeSearchId = 0;
    let pendingQueryNorm = '';
    let lastQueryNorm = '';
    let lastQueryDisplay = '';
    let lastState = null; // { status: 'loading'|'ready'|'empty'|'error', items: [], note: '' }

    function isVisible(el) {
        if (!el || !el.isConnected) {
            return false;
        }
        if (el.classList && el.classList.contains('hide')) {
            return false;
        }
        if (el.closest && el.closest('.hide')) {
            return false;
        }
        const style = global.getComputedStyle ? global.getComputedStyle(el) : null;
        return !style || (style.display !== 'none' && style.visibility !== 'hidden');
    }

    function findSearchPage() {
        const pages = document.querySelectorAll('#searchPage, .searchPage, [data-type="search"]');
        for (let i = pages.length - 1; i >= 0; i--) {
            if (isVisible(pages[i])) {
                return pages[i];
            }
        }
        return null;
    }

    function findSearchInput(searchPage) {
        const root = searchPage || document;
        const candidates = root.querySelectorAll('#searchTextInput, input[type="search"]:not(.ds-hub-input), input.searchfields-txt');
        for (let i = candidates.length - 1; i >= 0; i--) {
            if (isVisible(candidates[i])) {
                return candidates[i];
            }
        }
        return candidates[candidates.length - 1] || null;
    }

    function readActiveQuery(input) {
        const fromInput = input && input.value ? input.value.trim() : '';
        if (fromInput) {
            return fromInput;
        }
        const hash = global.location.hash || '';
        const qIdx = hash.indexOf('?');
        if (qIdx >= 0 && hash.toLowerCase().indexOf('search') >= 0) {
            return (new URLSearchParams(hash.slice(qIdx + 1)).get('query') || '').trim();
        }
        return '';
    }

    function findResultsContainer(searchPage) {
        if (!searchPage) {
            return null;
        }
        return searchPage.querySelector('.searchResults.padded-top.padded-bottom-page')
            || searchPage.querySelector('.searchResults')
            || searchPage.querySelector('[class*="searchResults"]');
    }

    function removeRow(searchPage) {
        const root = searchPage || document;
        root.querySelectorAll('.ds-search-section').forEach(function (el) {
            el.remove();
        });
    }

    function insertSearchSection(searchPage, section) {
        const seerrSection = searchPage.querySelector('.seerrfin-search-section');
        if (seerrSection && seerrSection.parentNode) {
            seerrSection.parentNode.insertBefore(section, seerrSection.nextSibling);
            return true;
        }
        const container = findResultsContainer(searchPage);
        if (container) {
            container.appendChild(section);
            return true;
        }
        const noResults = searchPage.querySelector('.noItemsMessage');
        if (noResults && noResults.parentNode) {
            noResults.parentNode.insertBefore(section, noResults.nextSibling);
            return true;
        }
        searchPage.appendChild(section);
        return true;
    }

    function createCard(item) {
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
            const pool = (lastState && lastState.items) || [];
            const siblings = ns.episodePicker.findSiblings ? ns.episodePicker.findSiblings(item, pool) : [];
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

    function renderCurrentState(searchPage, queryNorm, queryDisplay) {
        if (!searchPage || !lastState) {
            return;
        }
        removeRow(searchPage);

        const section = document.createElement('div');
        section.className = 'verticalSection ds-search-section';
        section.setAttribute('data-ds-query', queryNorm);

        const titleBar = document.createElement('div');
        titleBar.className = 'sectionTitleContainer sectionTitleContainer-cards padded-left ds-search-header-row';

        const heading = document.createElement('h2');
        heading.className = 'sectionTitle sectionTitle-cards';
        heading.textContent = lastState.status === 'loading'
            ? 'Streaming (ricerca...)'
            : ('Streaming' + (lastState.items && lastState.items.length ? (' (' + lastState.items.length + ')') : ''));
        titleBar.appendChild(heading);

        if (ns.hub && lastState.status === 'ready' && lastState.items.length > 0) {
            const openBtn = document.createElement('button');
            openBtn.type = 'button';
            openBtn.className = 'ds-search-open-hub';
            openBtn.textContent = 'Vedi tutto →';
            openBtn.addEventListener('click', function () {
                ns.hub.open(queryDisplay);
            });
            titleBar.appendChild(openBtn);
        }

        section.appendChild(titleBar);

        if (lastState.items && lastState.items.length > 0) {
            const strip = document.createElement('div');
            strip.className = 'ds-search-cards';
            lastState.items.forEach(function (item) {
                strip.appendChild(createCard(item));
            });
            section.appendChild(strip);
        } else if (lastState.note) {
            const noteEl = document.createElement('div');
            noteEl.className = 'ds-search-note';
            noteEl.textContent = lastState.note;
            section.appendChild(noteEl);
        }

        insertSearchSection(searchPage, section);
    }

    async function executeSearch(queryDisplay) {
        const searchPage = findSearchPage();
        if (!searchPage || !enabled) {
            return;
        }

        const queryNorm = queryDisplay.toLowerCase();
        const mySearchId = ++activeSearchId;

        if (activeAbort) {
            activeAbort.abort();
        }
        activeAbort = new AbortController();
        lastQueryNorm = queryNorm;
        lastQueryDisplay = queryDisplay;
        pendingQueryNorm = '';
        lastState = { status: 'loading', items: [], note: '' };
        renderCurrentState(searchPage, queryNorm, queryDisplay);

        try {
            const data = await ns.api.search(queryDisplay, activeAbort.signal);
            // Only discard if a newer search started or user navigated away from search page
            if (mySearchId !== activeSearchId) {
                return;
            }
            const currentPage = findSearchPage();
            if (!currentPage) {
                return;
            }

            const items = (data && (data.items || data.Items)) || [];
            const warnings = (data && (data.warnings || data.Warnings)) || [];

            if (!items.length) {
                const warn = warnings.length ? (' (' + warnings[0] + ')') : '';
                lastState = {
                    status: 'empty',
                    items: [],
                    note: 'Nessun risultato su VibraVid per "' + queryDisplay + '"' + warn
                };
            } else {
                lastState = { status: 'ready', items: items, note: '' };
            }
            renderCurrentState(currentPage, queryNorm, queryDisplay);
        } catch (err) {
            if (err && err.name === 'AbortError') {
                return;
            }
            if (mySearchId !== activeSearchId) {
                return;
            }
            const currentPage = findSearchPage();
            lastState = {
                status: 'error',
                items: [],
                note: 'Errore VibraVid: ' + ((err && err.message) || 'servizio non raggiungibile')
            };
            renderCurrentState(currentPage, queryNorm, queryDisplay);
        }
    }

    function scheduleForQuery(queryDisplay, fromUserInput) {
        const searchPage = findSearchPage();
        if (!searchPage) {
            return;
        }

        const queryNorm = queryDisplay.toLowerCase();

        if (queryDisplay.length < MIN_QUERY_LEN) {
            if (fromUserInput) {
                activeSearchId++;
                pendingQueryNorm = '';
                lastQueryNorm = '';
                lastQueryDisplay = '';
                lastState = null;
                clearTimeout(debounceTimer);
                if (activeAbort) {
                    activeAbort.abort();
                }
                removeRow(searchPage);
            } else if (lastQueryNorm && lastState && !searchPage.querySelector('.ds-search-section')) {
                // Keep already-resolved results mounted even if search input is hidden/scrolled on mobile
                renderCurrentState(searchPage, lastQueryNorm, lastQueryDisplay);
            }
            return;
        }

        if (queryNorm === lastQueryNorm && lastState) {
            const existing = searchPage.querySelector('.ds-search-section');
            if (!existing || existing.getAttribute('data-ds-query') !== queryNorm) {
                renderCurrentState(searchPage, queryNorm, lastQueryDisplay || queryDisplay);
            }
            return;
        }

        if (!fromUserInput && queryNorm === pendingQueryNorm) {
            return;
        }

        pendingQueryNorm = queryNorm;
        clearTimeout(debounceTimer);
        debounceTimer = setTimeout(function () {
            executeSearch(queryDisplay);
        }, DEBOUNCE_MS);
    }

    function onUserInputEvent(e) {
        if (!enabled || !e || !e.target) {
            return;
        }
        const target = e.target;
        if (target.classList && target.classList.contains('ds-hub-input')) {
            return;
        }
        if (target.matches && target.matches('#searchTextInput, input[type="search"], input.searchfields-txt')) {
            scheduleForQuery((target.value || '').trim(), true);
        }
    }

    function onDomOrRouteCheck() {
        if (!enabled) {
            return;
        }
        const searchPage = findSearchPage();
        if (!searchPage) {
            return;
        }
        const input = findSearchInput(searchPage);
        const query = readActiveQuery(input);
        scheduleForQuery(query, false);
    }

    function onMutations() {
        if (!enabled || observerThrottleTimer) {
            return;
        }
        observerThrottleTimer = setTimeout(function () {
            observerThrottleTimer = null;
            onDomOrRouteCheck();
        }, 180);
    }

    ns.searchRow = {
        start: function () {
            if (enabled) {
                return;
            }
            enabled = true;
            document.addEventListener('input', onUserInputEvent, true);
            document.addEventListener('keyup', onUserInputEvent, true);
            document.addEventListener('viewshow', onDomOrRouteCheck);
            global.addEventListener('hashchange', onDomOrRouteCheck);
            observer = new MutationObserver(onMutations);
            observer.observe(document.body, { childList: true, subtree: true });
            onDomOrRouteCheck();
        },

        stop: function () {
            enabled = false;
            activeSearchId++;
            clearTimeout(debounceTimer);
            clearTimeout(observerThrottleTimer);
            observerThrottleTimer = null;
            if (activeAbort) {
                activeAbort.abort();
                activeAbort = null;
            }
            if (observer) {
                observer.disconnect();
                observer = null;
            }
            document.removeEventListener('input', onUserInputEvent, true);
            document.removeEventListener('keyup', onUserInputEvent, true);
            document.removeEventListener('viewshow', onDomOrRouteCheck);
            global.removeEventListener('hashchange', onDomOrRouteCheck);
            removeRow(document);
        }
    };
})(window);
