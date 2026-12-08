'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.seerrFinBridge) {
        return;
    }

    const PROCESSED_ATTR = 'data-ds-seerrfin-bound';

    let enabled = false;
    let observer = null;
    let activeAbort = null;

    /**
     * Extracts TMDB ID, media type, title, and year from a rendered SeerrFin modal (.bst-popout-wrapper).
     * Pure helper exported for automated DOM tests.
     */
    function extractModalMetadata(modalRoot) {
        if (!modalRoot) {
            return null;
        }

        let tmdbId = '';
        let mediaType = 'movie';

        const tmdbLink = modalRoot.querySelector('a.bst-external-link.tmdb[href*="themoviedb.org"]');
        if (tmdbLink) {
            const match = tmdbLink.getAttribute('href').match(/themoviedb\.org\/(movie|tv)\/(\d+)/i);
            if (match) {
                mediaType = match[1].toLowerCase();
                tmdbId = match[2];
            }
        }

        const titleEl = modalRoot.querySelector('.bst-title-text, .bst-modal-title, h1, h2');
        let title = titleEl ? titleEl.textContent.trim() : '';
        if (!title) {
            const logoImg = modalRoot.querySelector('.bst-logo-img[alt]');
            if (logoImg) {
                title = (logoImg.getAttribute('alt') || '').trim();
            }
        }

        let year = '';
        const metaText = (modalRoot.querySelector('.bst-meta-row, .bst-meta-line, .bst-header-info') || modalRoot).textContent || '';
        const yearMatch = metaText.match(/\b(19\d{2}|20\d{2})\b/);
        if (yearMatch) {
            year = yearMatch[1];
        }

        if (!title && !tmdbId) {
            return null;
        }

        return {
            tmdbId: tmdbId || null,
            mediaType: mediaType,
            title: title,
            year: year || null
        };
    }

    async function enhanceModal(modalRoot) {
        try {
            if (!modalRoot || modalRoot.getAttribute(PROCESSED_ATTR) === 'true') {
                return;
            }

            const actionsLeft = modalRoot.querySelector('.bst-actions-left');
            if (!actionsLeft) {
                return;
            }

            const metadata = extractModalMetadata(modalRoot);
            if (!metadata || !metadata.title) {
                return;
            }

            modalRoot.setAttribute(PROCESSED_ATTR, 'true');

            if (activeAbort) {
                activeAbort.abort();
            }
            activeAbort = new AbortController();

            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'ds-seerrfin-play-btn';
            btn.setAttribute('data-action', 'directstream-play');
            btn.disabled = true;
            btn.innerHTML = '<span class="material-icons" aria-hidden="true">play_arrow</span><span>Verifica streaming...</span>';
            actionsLeft.appendChild(btn);

            const result = await ns.api.match(metadata, activeAbort.signal);
            if (!document.body.contains(btn)) {
                return;
            }

            if (!result || !result.available || !result.bestMatch) {
                btn.remove();
                return;
            }

            const matched = result.bestMatch;
            const alternatives = Array.isArray(result.alternatives) ? result.alternatives : [];
            const langSuffix = matched.audioLabel ? (' (' + matched.audioLabel + ')') : '';
            btn.disabled = false;
            btn.title = 'Riproduci via ' + (matched.site || 'VibraVid') + langSuffix;
            btn.innerHTML = '<span class="material-icons" aria-hidden="true">play_arrow</span><span>Guarda in Streaming' + langSuffix + '</span>';
            btn.addEventListener('click', function (e) {
                e.preventDefault();
                e.stopPropagation();
                if (global.seerrFinModal && typeof global.seerrFinModal.close === 'function') {
                    try {
                        global.seerrFinModal.close();
                    } catch (_) {
                        // Ignore close errors
                    }
                }
                ns.episodePicker.playItem(matched, alternatives);
            });
        } catch (err) {
            if (err && err.name === 'AbortError') {
                return;
            }
            const orphanBtn = modalRoot && modalRoot.querySelector('[data-action="directstream-play"]');
            if (orphanBtn) {
                orphanBtn.remove();
            }
        }
    }

    function scanForSeerrFinModal() {
        if (!enabled) {
            return;
        }
        const modals = document.querySelectorAll('.bst-popout-wrapper');
        for (let i = 0; i < modals.length; i++) {
            enhanceModal(modals[i]);
        }
    }

    ns.seerrFinBridge = {
        extractModalMetadata: extractModalMetadata,
        enhanceModal: enhanceModal,

        start: function () {
            if (enabled) {
                return;
            }
            enabled = true;
            scanForSeerrFinModal();
            observer = new MutationObserver(function (mutations) {
                for (let i = 0; i < mutations.length; i++) {
                    if (mutations[i].addedNodes && mutations[i].addedNodes.length > 0) {
                        scanForSeerrFinModal();
                        return;
                    }
                }
            });
            observer.observe(document.body, { childList: true, subtree: true });
        },

        stop: function () {
            enabled = false;
            if (activeAbort) {
                activeAbort.abort();
                activeAbort = null;
            }
            if (observer) {
                observer.disconnect();
                observer = null;
            }
        }
    };
})(window);
