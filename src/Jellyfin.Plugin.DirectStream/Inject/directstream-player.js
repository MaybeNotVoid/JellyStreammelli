'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.player) {
        return;
    }

    let overlayEl = null;
    let videoEl = null;
    let hlsInstance = null;
    let currentSessionId = null;
    let currentStreamUrl = null;
    let currentMeta = null;
    let keepSessionAlive = false;
    let activeAbort = null;
    let keydownHandler = null;
    let hashChangeHandler = null;
    let beforeUnloadHandler = null;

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

    function teardown(preserveRemoteSession) {
        if (activeAbort) {
            activeAbort.abort();
            activeAbort = null;
        }

        if (hlsInstance) {
            try {
                hlsInstance.destroy();
            } catch (_) {
                // Ignore destroy errors
            }
            hlsInstance = null;
        }

        if (videoEl) {
            try {
                videoEl.pause();
                videoEl.removeAttribute('src');
                videoEl.load();
            } catch (_) {
                // Ignore media reset errors
            }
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

        if (overlayEl && overlayEl.parentNode) {
            overlayEl.parentNode.removeChild(overlayEl);
        }
        overlayEl = null;
    }

    function createOverlay(title, subtitle) {
        teardown();

        overlayEl = document.createElement('div');
        overlayEl.className = 'ds-player-overlay';
        overlayEl.setAttribute('role', 'dialog');
        overlayEl.setAttribute('aria-modal', 'true');

        overlayEl.innerHTML =
            '<div class="ds-player-topbar">' +
                '<div class="ds-player-title-wrap">' +
                    '<div class="ds-player-title"></div>' +
                    '<div class="ds-player-subtitle"></div>' +
                '</div>' +
                '<div class="ds-player-controls-top">' +
                    '<select class="ds-player-select ds-select-quality" title="Qualità" hidden></select>' +
                    '<select class="ds-player-select ds-select-audio" title="Audio" hidden></select>' +
                    '<select class="ds-player-select ds-select-sub" title="Sottotitoli" hidden></select>' +
                    '<button type="button" class="ds-player-btn ds-btn-cast" title="Trasmetti su TV / Dispositivi esterni"><span class="material-icons" aria-hidden="true" style="font-size:18px;">cast</span><span>Trasmetti</span></button>' +
                    '<button type="button" class="ds-player-btn ds-btn-fs" title="Schermo intero">Fullscreen</button>' +
                    '<button type="button" class="ds-player-btn ds-player-btn-close ds-btn-close" title="Chiudi (Esc)">Chiudi</button>' +
                '</div>' +
            '</div>' +
            '<div class="ds-player-stage">' +
                '<video class="ds-player-video" controls playsinline autoplay></video>' +
                '<div class="ds-player-status">' +
                    '<div class="ds-player-spinner"></div>' +
                    '<div class="ds-player-status-msg">Risoluzione stream in corso...</div>' +
                '</div>' +
            '</div>';

        overlayEl.querySelector('.ds-player-title').textContent = escapeText(title);
        overlayEl.querySelector('.ds-player-subtitle').textContent = escapeText(subtitle);
        videoEl = overlayEl.querySelector('.ds-player-video');

        overlayEl.querySelector('.ds-btn-close').addEventListener('click', function () { teardown(false); });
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
        overlayEl.querySelector('.ds-btn-fs').addEventListener('click', function () {
            if (!document.fullscreenElement && overlayEl && overlayEl.requestFullscreen) {
                overlayEl.requestFullscreen().catch(function () {});
            } else if (document.fullscreenElement && document.exitFullscreen) {
                document.exitFullscreen().catch(function () {});
            }
        });

        keydownHandler = function (e) {
            if (!overlayEl) {
                return;
            }
            if (e.key === 'Escape') {
                e.preventDefault();
                teardown();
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
            teardown();
        };

        beforeUnloadHandler = function () {
            if (currentSessionId) {
                ns.api.closeSession(currentSessionId);
            }
        };

        document.addEventListener('keydown', keydownHandler, true);
        global.addEventListener('hashchange', hashChangeHandler);
        global.addEventListener('beforeunload', beforeUnloadHandler);
        document.body.appendChild(overlayEl);
    }

    function wireTrackSelectors(hls) {
        if (!overlayEl || !hls) {
            return;
        }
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
                    posterUrl: resolved.posterUrl || null
                };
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
