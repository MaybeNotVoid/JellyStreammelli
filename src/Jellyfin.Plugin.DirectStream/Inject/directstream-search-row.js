'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.searchRow) {
        return;
    }

    const DEBOUNCE_MS = 600;
    const MIN_QUERY_LEN = 3;

    let enabled = false;
    let observer = null;
    let debounceTimer = null;
    let activeAbort = null;
    let lastQuery = '';
    let boundInput = null;

    function findSearchPage() {
        const pages = document.querySelectorAll('#searchPage');
        for (let i = pages.length - 1; i >= 0; i--) {
            if (!pages[i].classList.contains('hide') && pages[i].offsetParent !== null) {
                return pages[i];
            }
        }
        for (let i = pages.length - 1; i >= 0; i--) {
            if (!pages[i].classList.contains('hide')) {
                return pages[i];
            }
        }
        return pages[0] || null;
    }

    function findSearchInput(searchPage) {
        if (!searchPage) {
            return null;
        }
        return searchPage.querySelector('#searchTextInput, input[type="search"], input.searchfields-txt');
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
        const existing = root.querySelector('.ds-search-section');
        if (existing && existing.parentNode) {
            existing.parentNode.removeChild(existing);
        }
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
            ns.episodePicker.playItem(item);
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

    function insertSearchSection(searchPage, section) {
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
        return false;
    }

    function renderRow(searchPage, statusText, items) {
        removeRow(searchPage);

        const section = document.createElement('div');
        section.className = 'verticalSection ds-search-section';

        const titleBar = document.createElement('div');
        titleBar.className = 'sectionTitleContainer sectionTitleContainer-cards padded-left';
        const heading = document.createElement('h2');
        heading.className = 'sectionTitle sectionTitle-cards';
        heading.textContent = statusText ? ('Streaming (' + statusText + ')') : 'Streaming';
        titleBar.appendChild(heading);
        section.appendChild(titleBar);

        if (items && items.length > 0) {
            const strip = document.createElement('div');
            strip.className = 'ds-search-cards';
            items.forEach(function (item) {
                strip.appendChild(createCard(item));
            });
            section.appendChild(strip);
        }

        insertSearchSection(searchPage, section);
    }

    async function executeSearch(query) {
        const searchPage = findSearchPage();
        if (!searchPage || !enabled) {
            return;
        }

        if (activeAbort) {
            activeAbort.abort();
        }
        activeAbort = new AbortController();
        renderRow(searchPage, 'ricerca...', []);

        try {
            const data = await ns.api.search(query, activeAbort.signal);
            const currentPage = findSearchPage();
            const currentInput = findSearchInput(currentPage);
            if (!currentPage || !currentInput || currentInput.value.trim() !== query) {
                return;
            }

            const items = (data && data.items) || [];
            if (!items.length) {
                removeRow(currentPage);
                return;
            }
            renderRow(currentPage, '', items);
        } catch (err) {
            if (err && err.name === 'AbortError') {
                return;
            }
            removeRow(findSearchPage());
        }
    }

    function scheduleSearch() {
        const searchPage = findSearchPage();
        const input = findSearchInput(searchPage);
        if (!searchPage || !input) {
            return;
        }

        const query = input.value.trim();
        if (query.length < MIN_QUERY_LEN) {
            lastQuery = '';
            if (activeAbort) {
                activeAbort.abort();
            }
            removeRow(searchPage);
            return;
        }

        if (query === lastQuery && searchPage.querySelector('.ds-search-section')) {
            return;
        }

        clearTimeout(debounceTimer);
        debounceTimer = setTimeout(function () {
            lastQuery = query;
            executeSearch(query);
        }, DEBOUNCE_MS);
    }

    function attachIfOnSearchPage() {
        if (!enabled) {
            return;
        }
        const searchPage = findSearchPage();
        const input = findSearchInput(searchPage);
        if (!searchPage || !input) {
            return;
        }
        if (boundInput !== input) {
            boundInput = input;
            input.addEventListener('input', scheduleSearch);
        }
        if (input.value.trim().length >= MIN_QUERY_LEN) {
            scheduleSearch();
        }
    }

    ns.searchRow = {
        start: function () {
            if (enabled) {
                return;
            }
            enabled = true;
            attachIfOnSearchPage();
            global.addEventListener('hashchange', attachIfOnSearchPage);
            observer = new MutationObserver(attachIfOnSearchPage);
            observer.observe(document.body, { childList: true, subtree: true });
        },

        stop: function () {
            enabled = false;
            clearTimeout(debounceTimer);
            if (activeAbort) {
                activeAbort.abort();
                activeAbort = null;
            }
            if (observer) {
                observer.disconnect();
                observer = null;
            }
            global.removeEventListener('hashchange', attachIfOnSearchPage);
            removeRow(document);
        }
    };
})(window);
