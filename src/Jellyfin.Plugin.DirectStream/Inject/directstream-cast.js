'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.cast) {
        return;
    }

    let modalEl = null;

    function close() {
        if (modalEl && modalEl.parentNode) {
            modalEl.parentNode.removeChild(modalEl);
        }
        modalEl = null;
    }

    function setStatus(message, isError) {
        if (!modalEl) {
            return;
        }
        const el = modalEl.querySelector('.ds-cast-status');
        el.hidden = !message;
        el.textContent = message || '';
        el.className = isError ? 'ds-cast-status error' : 'ds-cast-status';
    }

    function toAbsoluteUrl(rawUrl) {
        try {
            return new URL(rawUrl, global.location.href).href;
        } catch (_) {
            return rawUrl;
        }
    }

    function downloadM3u(streamUrl, title) {
        const safeName = String(title || 'DirectStream').replace(/[^\w\- ]+/g, '').trim() || 'DirectStream';
        const content = '#EXTM3U\n#EXTINF:-1,' + safeName + '\n' + streamUrl + '\n';
        const blob = new Blob([content], { type: 'audio/x-mpegurl' });
        const href = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = href;
        a.download = safeName + '.m3u';
        document.body.appendChild(a);
        a.click();
        a.remove();
        setTimeout(function () { URL.revokeObjectURL(href); }, 3000);
    }

    function openExternalUrl(url, onKeepAlive) {
        if (typeof onKeepAlive === 'function') {
            onKeepAlive();
        }
        global.location.href = url;
    }

    async function sendToJellyfinSession(ctx, targetSessionId, deviceLabel) {
        setStatus('Invio stream a ' + deviceLabel + '...', false);
        try {
            const res = await ns.api.castPlay({
                streamSessionId: ctx.sessionId,
                targetJellyfinSessionId: targetSessionId,
                title: ctx.title,
                posterUrl: ctx.posterUrl || null
            });

            if (res && res.success) {
                if (typeof ctx.onKeepAlive === 'function') {
                    ctx.onKeepAlive();
                }

                if (!targetSessionId && res.jellyfinItemId) {
                    setStatus('Avvio nel player nativo Jellyfin...', false);
                    if (global.playbackManager && typeof global.playbackManager.play === 'function') {
                        global.playbackManager.play({ ids: [res.jellyfinItemId] });
                    } else {
                        global.location.hash = '#/details?id=' + encodeURIComponent(res.jellyfinItemId);
                    }
                    close();
                    if (ns.player) {
                        ns.player.close(true);
                    }
                    return;
                }

                setStatus(res.message || ('Stream inviato a ' + deviceLabel + '!'), false);
                if (ctx.videoEl && !ctx.videoEl.paused) {
                    ctx.videoEl.pause();
                }
            } else {
                setStatus((res && res.message) || 'Impossibile trasmettere al dispositivo.', true);
            }
        } catch (err) {
            setStatus((err && err.message) || 'Errore trasmissione verso Jellyfin.', true);
        }
    }

    async function open(ctx) {
        close();
        const absUrl = toAbsoluteUrl(ctx.streamUrl);

        modalEl = document.createElement('div');
        modalEl.className = 'ds-cast-backdrop';
        modalEl.innerHTML =
            '<div class="ds-cast-sheet" role="dialog" aria-modal="true">' +
                '<div class="ds-cast-header">' +
                    '<div class="ds-cast-title"><span class="material-icons" aria-hidden="true">cast</span><span>Trasmetti / Dispositivi</span></div>' +
                    '<button type="button" class="ds-cast-close" aria-label="Chiudi">&times;</button>' +
                '</div>' +
                '<div class="ds-cast-body">' +
                    '<div class="ds-cast-status" hidden></div>' +
                    '<div>' +
                        '<div class="ds-cast-section-label">Sessioni Jellyfin aperte (TV / Altri dispositivi)</div>' +
                        '<div class="ds-cast-list ds-cast-sessions"><div class="ds-cast-item-sub">Ricerca dispositivi Jellyfin...</div></div>' +
                    '</div>' +
                    '<div>' +
                        '<div class="ds-cast-section-label">Player nativo Jellyfin</div>' +
                        '<button type="button" class="ds-cast-item ds-btn-native-jf">' +
                            '<div class="ds-cast-item-main">' +
                                '<span class="ds-cast-item-name">Apri nel Player Nativo Jellyfin</span>' +
                                '<span class="ds-cast-item-sub">Usa automaticamente il Cast/TV già collegato in Jellyfin</span>' +
                            '</div>' +
                            '<span class="material-icons" aria-hidden="true">play_circle</span>' +
                        '</button>' +
                    '</div>' +
                    '<div>' +
                        '<div class="ds-cast-section-label">Dispositivi esterni &amp; App</div>' +
                        '<div class="ds-cast-actions-grid">' +
                            '<button type="button" class="ds-cast-item ds-btn-airplay"><span class="ds-cast-item-name">Chromecast / AirPlay</span><span class="material-icons">cast_connected</span></button>' +
                            '<button type="button" class="ds-cast-item ds-btn-vlc"><span class="ds-cast-item-name">Apri in VLC</span><span class="material-icons">open_in_new</span></button>' +
                            '<button type="button" class="ds-cast-item ds-btn-infuse"><span class="ds-cast-item-name">Apri in Infuse</span><span class="material-icons">open_in_new</span></button>' +
                            '<button type="button" class="ds-cast-item ds-btn-android"><span class="ds-cast-item-name">Player Android</span><span class="material-icons">android</span></button>' +
                            '<button type="button" class="ds-cast-item ds-btn-m3u"><span class="ds-cast-item-name">Scarica .M3U</span><span class="material-icons">download</span></button>' +
                            '<button type="button" class="ds-cast-item ds-btn-copy"><span class="ds-cast-item-name">Copia URL</span><span class="material-icons">content_copy</span></button>' +
                        '</div>' +
                    '</div>' +
                '</div>' +
            '</div>';

        modalEl.querySelector('.ds-cast-close').addEventListener('click', close);
        modalEl.addEventListener('click', function (e) {
            if (e.target === modalEl) {
                close();
            }
        });

        modalEl.querySelector('.ds-btn-native-jf').addEventListener('click', function () {
            sendToJellyfinSession(ctx, null, 'Player Jellyfin');
        });

        modalEl.querySelector('.ds-btn-airplay').addEventListener('click', function () {
            const v = ctx.videoEl;
            if (v && typeof v.webkitShowPlaybackTargetPicker === 'function') {
                if (typeof ctx.onKeepAlive === 'function') { ctx.onKeepAlive(); }
                v.webkitShowPlaybackTargetPicker();
            } else if (v && v.remote && typeof v.remote.prompt === 'function') {
                if (typeof ctx.onKeepAlive === 'function') { ctx.onKeepAlive(); }
                v.remote.prompt().catch(function (err) {
                    setStatus('Cast browser non disponibile su questo dispositivo: ' + (err && err.message ? err.message : 'usa Sessioni Jellyfin sopra'), true);
                });
            } else {
                setStatus('AirPlay/Remote Playback non esposto da questo browser: usa le Sessioni Jellyfin sopra o VLC.', true);
            }
        });

        modalEl.querySelector('.ds-btn-vlc').addEventListener('click', function () {
            openExternalUrl('vlc://' + absUrl.replace(/^https?:\/\//i, ''), ctx.onKeepAlive);
        });
        modalEl.querySelector('.ds-btn-infuse').addEventListener('click', function () {
            openExternalUrl('infuse://x-callback-url/play?url=' + encodeURIComponent(absUrl), ctx.onKeepAlive);
        });
        modalEl.querySelector('.ds-btn-android').addEventListener('click', function () {
            const scheme = absUrl.startsWith('https://') ? 'https' : 'http';
            const clean = absUrl.replace(/^https?:\/\//i, '');
            openExternalUrl('intent://' + clean + '#Intent;scheme=' + scheme + ';type=application/x-mpegURL;end', ctx.onKeepAlive);
        });
        modalEl.querySelector('.ds-btn-m3u').addEventListener('click', function () {
            if (typeof ctx.onKeepAlive === 'function') { ctx.onKeepAlive(); }
            downloadM3u(absUrl, ctx.title);
            setStatus('Playlist .m3u scaricata (sessione mantenuta attiva).', false);
        });
        modalEl.querySelector('.ds-btn-copy').addEventListener('click', function () {
            if (typeof ctx.onKeepAlive === 'function') { ctx.onKeepAlive(); }
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(absUrl).then(function () {
                    setStatus('URL stream copiato negli appunti!', false);
                }).catch(function () {
                    setStatus(absUrl, false);
                });
            } else {
                setStatus(absUrl, false);
            }
        });

        document.body.appendChild(modalEl);

        const listEl = modalEl.querySelector('.ds-cast-sessions');
        try {
            const sessions = await ns.api.getCastSessions();
            if (!modalEl) {
                return;
            }
            listEl.innerHTML = '';
            if (!Array.isArray(sessions) || !sessions.length) {
                listEl.innerHTML = '<div class="ds-cast-item-sub">Nessuna altra sessione Jellyfin controllabile trovata. Apri Jellyfin sulla TV e riprova.</div>';
                return;
            }

            sessions.forEach(function (sess) {
                const btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'ds-cast-item';
                btn.innerHTML =
                    '<div class="ds-cast-item-main">' +
                        '<span class="ds-cast-item-name"></span>' +
                        '<span class="ds-cast-item-sub"></span>' +
                    '</div>' +
                    '<span class="material-icons" aria-hidden="true">tv</span>';
                btn.querySelector('.ds-cast-item-name').textContent = sess.deviceName || 'Dispositivo Jellyfin';
                btn.querySelector('.ds-cast-item-sub').textContent = [sess.client, sess.userName, sess.isPlaying ? ('In riproduzione: ' + sess.nowPlayingTitle) : 'Pronto'].filter(Boolean).join(' • ');
                btn.addEventListener('click', function () {
                    sendToJellyfinSession(ctx, sess.id, sess.deviceName || sess.client || 'TV');
                });
                listEl.appendChild(btn);
            });
        } catch (err) {
            listEl.innerHTML = '<div class="ds-cast-item-sub">Impossibile leggere le sessioni Jellyfin (' + ((err && err.message) || 'errore') + ').</div>';
        }
    }

    ns.cast = {
        open: open,
        close: close
    };
})(window);
