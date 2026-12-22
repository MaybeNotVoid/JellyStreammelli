'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.player) {
        return;
    }

    let overlayEl = null;
    let videoEl = null;
    let controlsApi = null;
    let hlsInstance = null;
    let currentSessionId = null;
    let currentStreamUrl = null;
    let currentMeta = null;
    let keepSessionAlive = false;
    let preferSubItaAppliedAudio = false;
    let preferSubItaAppliedSub = false;
    let activeAbort = null;
    let hideControlsTimer = null;
    let keydownHandler = null;
    let hashChangeHandler = null;
    let beforeUnloadHandler = null;
    let fullscreenChangeHandler = null;

    function escapeText(value) {
        return String(value || '');
    }

    function populateSelect(selectEl, items, currentVal) {
        selectEl.innerHTML = '';
        if (!items || items.length <= 1) {
            selectEl.hidden = true;
            return;
        }
        items.forEach(function (item) {
            const opt = document.createElement('option');
            opt.value = String(item.value);
            opt.textContent = item.label;
            if (String(item.value) === String(currentVal)) {
                opt.selected = true;
            }
            selectEl.appendChild(opt);
        });
        selectEl.hidden = false;
    }

    function showStatus(message, isError) {
        if (!overlayEl) {
            return;
        }
        const statusEl = overlayEl.querySelector('.ds-player-status');
        const spinnerEl = overlayEl.querySelector('.ds-player-spinner');
        const msgEl = overlayEl.querySelector('.ds-player-status-msg');
        statusEl.hidden = false;
        spinnerEl.hidden = !!isError;
        msgEl.textContent = message;
        msgEl.className = isError ? 'ds-player-status-msg ds-player-error-text' : 'ds-player-status-msg';
    }

    function hideStatus() {
        if (!overlayEl) {
            return;
        }
        overlayEl.querySelector('.ds-player-status').hidden = true;
    }

    function scheduleHideControls() {
        clearTimeout(hideControlsTimer);
        if (!overlayEl) {
            return;
        }
        overlayEl.classList.remove('ds-controls-hidden');
        if (videoEl && !videoEl.paused) {
            hideControlsTimer = setTimeout(function () {
                if (overlayEl && videoEl && !videoEl.paused) {
                    overlayEl.classList.add('ds-controls-hidden');
                }
            }, 3500);
        }
    }

    function isDocumentFullscreen() {
        return !!(document.fullscreenElement || document.webkitFullscreenElement);
    }

    function updateFullscreenButtonLabel() {
        if (!overlayEl) {
            return;
        }
        const btn = overlayEl.querySelector('.ds-btn-fs');
        if (!btn) {
            return;
        }
        const active = isDocumentFullscreen() || overlayEl.classList.contains('ds-immersive-fill');
        btn.innerHTML = active
            ? '<span class="material-icons" aria-hidden="true">fullscreen_exit</span><span>Esci</span>'
            : '<span class="material-icons" aria-hidden="true">fullscreen</span><span>Schermo intero</span>';
        if (controlsApi && typeof controlsApi.syncFullscreenIcon === 'function') {
            controlsApi.syncFullscreenIcon(active);
        }
    }

    async function toggleFullscreen() {
        if (!overlayEl) {
            return;
        }

        if (isDocumentFullscreen()) {
            try {
                if (document.exitFullscreen) {
                    await document.exitFullscreen();
                } else if (document.webkitExitFullscreen) {
                    document.webkitExitFullscreen();
                }
            } catch (_) {}
            try {
                if (screen.orientation && screen.orientation.unlock) {
                    screen.orientation.unlock();
                }
            } catch (_) {}
            overlayEl.classList.remove('ds-immersive-fill');
            updateFullscreenButtonLabel();
            return;
        }

        // 1. Try native fullscreen on overlay container
        let entered = false;
        try {
            if (overlayEl.requestFullscreen) {
                await overlayEl.requestFullscreen({ navigationUI: 'hide' });
                entered = true;
            } else if (overlayEl.webkitRequestFullscreen) {
                overlayEl.webkitRequestFullscreen();
                entered = true;
            }
        } catch (_) {
            entered = false;
        }

        // 2. Try native fullscreen directly on <video> (required by many Android WebViews & iOS Safari)
        if (!entered && videoEl) {
            try {
                if (videoEl.requestFullscreen) {
                    await videoEl.requestFullscreen();
                    entered = true;
                } else if (videoEl.webkitEnterFullscreen) {
                    videoEl.webkitEnterFullscreen();
                    entered = true;
                } else if (videoEl.webkitRequestFullscreen) {
                    videoEl.webkitRequestFullscreen();
                    entered = true;
                }
            } catch (_) {
                entered = false;
            }
        }

        // Try landscape lock on mobile once fullscreen is requested
        try {
            if (screen.orientation && screen.orientation.lock) {
                await screen.orientation.lock('landscape');
            }
        } catch (_) {}

        // 3. Fallback: immersive fill-screen theater mode (always works in Android WebViews!)
        if (!entered) {
            overlayEl.classList.toggle('ds-immersive-fill');
            if (overlayEl.classList.contains('ds-immersive-fill')) {
                overlayEl.classList.add('ds-controls-hidden');
            }
        }

        updateFullscreenButtonLabel();
    }

    function teardown(preserveRemoteSession) {
        clearTimeout(hideControlsTimer);
        if (activeAbort) {
            activeAbort.abort();
            activeAbort = null;
        }

        if (isDocumentFullscreen()) {
            try {
                if (document.exitFullscreen) {
                    document.exitFullscreen().catch(function () {});
                } else if (document.webkitExitFullscreen) {
                    document.webkitExitFullscreen();
                }
            } catch (_) {}
        }

        try {
            if (screen.orientation && screen.orientation.unlock) {
                screen.orientation.unlock();
            }
        } catch (_) {}

        if (controlsApi) {
            try {
                controlsApi.destroy();
            } catch (_) {}
            controlsApi = null;
        }

        if (hlsInstance) {
            try {
                hlsInstance.destroy();
            } catch (_) {}
            hlsInstance = null;
        }

        if (videoEl) {
            try {
                videoEl.pause();
                videoEl.removeAttribute('src');
                videoEl.load();
            } catch (_) {}
            videoEl = null;
        }

        if (currentSessionId) {
            const sid = currentSessionId;
            const shouldKeep = preserveRemoteSession === true || keepSessionAlive;
            currentSessionId = null;
            currentStreamUrl = null;
            currentMeta = null;
            keepSessionAlive = false;
            if (!shouldKeep) {
                ns.api.closeSession(sid);
            }
        }

        if (keydownHandler) {
            document.removeEventListener('keydown', keydownHandler, true);
            keydownHandler = null;
        }
        if (hashChangeHandler) {
            global.removeEventListener('hashchange', hashChangeHandler);
            hashChangeHandler = null;
        }
        if (beforeUnloadHandler) {
            global.removeEventListener('beforeunload', beforeUnloadHandler);
            beforeUnloadHandler = null;
        }
        if (fullscreenChangeHandler) {
            document.removeEventListener('fullscreenchange', fullscreenChangeHandler);
            document.removeEventListener('webkitfullscreenchange', fullscreenChangeHandler);
            fullscreenChangeHandler = null;
        }

        if (overlayEl && overlayEl.parentNode) {
            overlayEl.parentNode.removeChild(overlayEl);
        }
        overlayEl = null;
    }

    function createOverlay(title, subtitle) {
        teardown(false);

        overlayEl = document.createElement('div');
        overlayEl.className = 'ds-player-overlay';
        overlayEl.setAttribute('role', 'dialog');
        overlayEl.setAttribute('aria-modal', 'true');

        overlayEl.innerHTML =
            '<div class="ds-player-topbar">' +
                '<div class="ds-player-header-row">' +
                    '<div class="ds-player-title-wrap">' +
                        '<div class="ds-player-title"></div>' +
                        '<div class="ds-player-subtitle"></div>' +
                    '</div>' +
                    '<button type="button" class="ds-player-btn ds-player-btn-close ds-btn-close" title="Chiudi (Esc)">' +
                        '<span class="material-icons" aria-hidden="true">close</span><span>Chiudi</span>' +
                    '</button>' +
                '</div>' +
                '<div class="ds-player-controls-bar">' +
                    '<select class="ds-player-select ds-select-quality" title="Qualità" hidden></select>' +
                    '<select class="ds-player-select ds-select-audio" title="Audio" hidden></select>' +
                    '<select class="ds-player-select ds-select-sub" title="Sottotitoli" hidden></select>' +
                    '<button type="button" class="ds-player-btn ds-btn-cast" title="Trasmetti su TV / Dispositivi">' +
                        '<span class="material-icons" aria-hidden="true">cast</span><span>Trasmetti</span>' +
                    '</button>' +
                    '<button type="button" class="ds-player-btn ds-btn-fs" title="Schermo intero">' +
                        '<span class="material-icons" aria-hidden="true">fullscreen</span><span>Schermo intero</span>' +
                    '</button>' +
                '</div>' +
            '</div>' +
            '<div class="ds-player-stage">' +
                '<video class="ds-player-video" playsinline autoplay></video>' +
                '<div class="ds-player-status">' +
                    '<div class="ds-player-spinner"></div>' +
                    '<div class="ds-player-status-msg">Risoluzione stream in corso...</div>' +
                '</div>' +
            '</div>';

        overlayEl.querySelector('.ds-player-title').textContent = escapeText(title);
        overlayEl.querySelector('.ds-player-subtitle').textContent = escapeText(subtitle);
        videoEl = overlayEl.querySelector('.ds-player-video');

        overlayEl.querySelector('.ds-btn-close').addEventListener('click', function () { teardown(false); });
        overlayEl.querySelector('.ds-btn-fs').addEventListener('click', toggleFullscreen);
        overlayEl.querySelector('.ds-btn-cast').addEventListener('click', function () {
            if (!currentSessionId || !currentStreamUrl || !ns.cast) {
                return;
            }
            ns.cast.open({
                sessionId: currentSessionId,
                streamUrl: currentStreamUrl,
                title: (currentMeta && currentMeta.title) || title,
                posterUrl: (currentMeta && currentMeta.posterUrl) || null,
                videoEl: videoEl,
                onKeepAlive: function () {
                    keepSessionAlive = true;
                }
            });
        });

        // Mount custom controls bar (seek bar, play/pause, -10s/+10s, volume, speed, fullscreen)
        if (ns.playerControls && typeof ns.playerControls.mount === 'function') {
            controlsApi = ns.playerControls.mount(overlayEl, videoEl, {
                onToggleFullscreen: toggleFullscreen,
                onActivity: scheduleHideControls,
                onToggleControls: function () {
                    if (!overlayEl) {
                        return;
                    }
                    if (overlayEl.classList.contains('ds-controls-hidden')) {
                        scheduleHideControls();
                    } else if (videoEl && !videoEl.paused) {
                        clearTimeout(hideControlsTimer);
                        overlayEl.classList.add('ds-controls-hidden');
                    }
                }
            });
        }

        // Show topbar & bottom controls on interaction and auto-hide cleanly during playback
        overlayEl.addEventListener('mousemove', scheduleHideControls);
        videoEl.addEventListener('play', scheduleHideControls);
        videoEl.addEventListener('pause', function () {
            clearTimeout(hideControlsTimer);
            if (overlayEl) {
                overlayEl.classList.remove('ds-controls-hidden');
            }
        });

        keydownHandler = function (e) {
            if (!overlayEl) {
                return;
            }
            scheduleHideControls();
            if (e.key === 'Escape') {
                e.preventDefault();
                teardown(false);
            } else if (e.key === 'f' || e.key === 'F') {
                e.preventDefault();
                toggleFullscreen();
            } else if (e.key === ' ' && videoEl && document.activeElement !== videoEl) {
                e.preventDefault();
                if (videoEl.paused) {
                    videoEl.play().catch(function () {});
                } else {
                    videoEl.pause();
                }
            } else if (e.key === 'ArrowRight' && videoEl) {
                videoEl.currentTime = Math.min(videoEl.duration || Infinity, videoEl.currentTime + 10);
            } else if (e.key === 'ArrowLeft' && videoEl) {
                videoEl.currentTime = Math.max(0, videoEl.currentTime - 10);
            }
        };

        hashChangeHandler = function () {
            teardown(false);
        };

        beforeUnloadHandler = function () {
            if (currentSessionId && !keepSessionAlive) {
                ns.api.closeSession(currentSessionId);
            }
        };

        fullscreenChangeHandler = updateFullscreenButtonLabel;

        document.addEventListener('keydown', keydownHandler, true);
        global.addEventListener('hashchange', hashChangeHandler);
        global.addEventListener('beforeunload', beforeUnloadHandler);
        document.addEventListener('fullscreenchange', fullscreenChangeHandler);
        document.addEventListener('webkitfullscreenchange', fullscreenChangeHandler);
        document.body.appendChild(overlayEl);
    }

    function isJapaneseTrack(tr) {
        const hay = ((tr && tr.lang) || '') + ' ' + ((tr && tr.name) || '');
        return /\b(ja|jpn|jap|japanese|giapponese|original)\b/i.test(hay);
    }

    function isItalianTrack(tr) {
        const hay = ((tr && tr.lang) || '') + ' ' + ((tr && tr.name) || '');
        return /\b(it|ita|italian|italiano)\b/i.test(hay);
    }

    function applyPreferredAnimeTracks(hls) {
        if (!hls || (ns.config && ns.config.preferAnimeSubIta === false)) {
            return;
        }
        if (currentMeta && currentMeta.isDub === true) {
            return;
        }

        const audioTracks = hls.audioTracks || [];
        const jaIdx = audioTracks.findIndex(isJapaneseTrack);
        const shouldPreferSubIta = (currentMeta && currentMeta.isAnime === true) || jaIdx >= 0;
        if (!shouldPreferSubIta) {
            return;
        }

        if (!preferSubItaAppliedAudio && jaIdx >= 0) {
            preferSubItaAppliedAudio = true;
            if (hls.audioTrack !== jaIdx) {
                hls.audioTrack = jaIdx;
            }
        }

        const subTracks = hls.subtitleTracks || [];
        const itSubIdx = subTracks.findIndex(isItalianTrack);
        if (!preferSubItaAppliedSub && itSubIdx >= 0) {
            preferSubItaAppliedSub = true;
            hls.subtitleTrack = itSubIdx;
            hls.subtitleDisplay = true;
        }
    }

    function wireTrackSelectors(hls) {
        if (!overlayEl || !hls) {
            return;
        }
        applyPreferredAnimeTracks(hls);

        const qualitySel = overlayEl.querySelector('.ds-select-quality');
        const audioSel = overlayEl.querySelector('.ds-select-audio');
        const subSel = overlayEl.querySelector('.ds-select-sub');

        const levels = (hls.levels || []).map(function (lvl, idx) {
            const label = lvl.height ? (lvl.height + 'p') : ('Livello ' + (idx + 1));
            return { value: idx, label: label };
        });
        if (levels.length > 0) {
            populateSelect(qualitySel, [{ value: -1, label: 'Auto' }].concat(levels), hls.currentLevel);
            qualitySel.onchange = function () {
                hls.currentLevel = parseInt(qualitySel.value, 10);
            };
        }

        const audioTracks = (hls.audioTracks || []).map(function (tr, idx) {
            return { value: idx, label: tr.name || tr.lang || ('Audio ' + (idx + 1)) };
        });
        populateSelect(audioSel, audioTracks, hls.audioTrack);
        audioSel.onchange = function () {
            hls.audioTrack = parseInt(audioSel.value, 10);
        };

        const subs = (hls.subtitleTracks || []).map(function (tr, idx) {
            return { value: idx, label: tr.name || tr.lang || ('Sub ' + (idx + 1)) };
        });
        if (subs.length > 0) {
            populateSelect(subSel, [{ value: -1, label: 'Sub: Off' }].concat(subs), hls.subtitleTrack);
            subSel.onchange = function () {
                hls.subtitleTrack = parseInt(subSel.value, 10);
            };
        }
    }

    function attachStream(streamUrl, kind) {
        if (!videoEl) {
            return;
        }

        if (kind === 'mp4') {
            videoEl.src = streamUrl;
            videoEl.addEventListener('canplay', hideStatus, { once: true });
            videoEl.addEventListener('error', function () {
                showStatus('Impossibile riprodurre lo stream MP4.', true);
            });
            videoEl.play().catch(function () {
                hideStatus();
            });
            return;
        }

        const HlsCtor = global.Hls;
        if (HlsCtor && typeof HlsCtor.isSupported === 'function' && HlsCtor.isSupported()) {
            const hls = new HlsCtor({
                enableWorker: true,
                lowLatencyMode: false,
                maxBufferLength: 30,
                maxMaxBufferLength: 60,
                manifestLoadingTimeOut: 20000,
                fragLoadingTimeOut: 25000
            });
            hlsInstance = hls;

            hls.on(HlsCtor.Events.MANIFEST_PARSED, function () {
                hideStatus();
                wireTrackSelectors(hls);
                videoEl.play().catch(function () {});
            });

            hls.on(HlsCtor.Events.AUDIO_TRACKS_UPDATED, function () {
                wireTrackSelectors(hls);
            });

            hls.on(HlsCtor.Events.SUBTITLE_TRACKS_UPDATED, function () {
                wireTrackSelectors(hls);
            });

            hls.on(HlsCtor.Events.ERROR, function (_, data) {
                if (!data || !data.fatal) {
                    return;
                }
                if (data.type === HlsCtor.ErrorTypes.NETWORK_ERROR) {
                    hls.startLoad();
                } else if (data.type === HlsCtor.ErrorTypes.MEDIA_ERROR) {
                    hls.recoverMediaError();
                } else {
                    showStatus('Errore fatale durante la riproduzione HLS (' + (data.details || 'sconosciuto') + ').', true);
                }
            });

            hls.loadSource(streamUrl);
            hls.attachMedia(videoEl);
        } else if (videoEl.canPlayType('application/vnd.apple.mpegurl')) {
            videoEl.src = streamUrl;
            videoEl.addEventListener('loadedmetadata', function () {
                hideStatus();
                videoEl.play().catch(function () {});
            }, { once: true });
            videoEl.addEventListener('error', function () {
                showStatus('Errore riproduzione HLS nativa.', true);
            });
        } else {
            showStatus('Il browser non supporta HLS.', true);
        }
    }

    ns.player = {
        close: teardown,

        openAndResolve: async function (options) {
            const title = options.title || 'DirectStream';
            const subtitleParts = [];
            if (options.site) {
                subtitleParts.push(options.site);
            }
            if (options.season && options.episode) {
                subtitleParts.push('S' + options.season + 'E' + options.episode + (options.episodeName ? ' • ' + options.episodeName : ''));
            } else if (options.year) {
                subtitleParts.push(String(options.year));
            }

            createOverlay(title, subtitleParts.join(' — '));
            showStatus('Connessione a VibraVid e risoluzione stream...', false);

            activeAbort = new AbortController();
            try {
                const resolved = await ns.api.resolve(
                    options.site,
                    options.payload,
                    options.season || null,
                    options.episode || null,
                    activeAbort.signal
                );

                if (!overlayEl) {
                    ns.api.closeSession(resolved.sessionId);
                    return;
                }

                currentSessionId = resolved.sessionId;
                currentStreamUrl = ns.api.buildUrl(resolved.playlistUrl);
                currentMeta = {
                    title: resolved.title || title,
                    posterUrl: resolved.posterUrl || null,
                    isAnime: options.isAnime === true,
                    isDub: options.isDub === true
                };
                preferSubItaAppliedAudio = false;
                preferSubItaAppliedSub = false;
                keepSessionAlive = false;
                attachStream(currentStreamUrl, resolved.kind || 'hls');
            } catch (err) {
                if (err && err.name === 'AbortError') {
                    return;
                }
                showStatus((err && err.message) || 'Errore durante la risoluzione dello stream.', true);
            }
        }
    };
})(window);
