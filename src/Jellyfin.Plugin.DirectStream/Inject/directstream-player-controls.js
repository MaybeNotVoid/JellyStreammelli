'use strict';

(function (global) {
    const ns = (global.DirectStream = global.DirectStream || {});
    if (ns.playerControls) {
        return;
    }

    const SPEEDS = [0.75, 1, 1.25, 1.5, 2];

    function formatTime(seconds) {
        if (!Number.isFinite(seconds) || seconds < 0) {
            return '0:00';
        }
        const total = Math.floor(seconds);
        const h = Math.floor(total / 3600);
        const m = Math.floor((total % 3600) / 60);
        const s = total % 60;
        const pad = function (n) { return n < 10 ? ('0' + n) : String(n); };
        return h > 0 ? (h + ':' + pad(m) + ':' + pad(s)) : (m + ':' + pad(s));
    }

    function mount(overlayEl, videoEl, callbacks) {
        const stageEl = overlayEl.querySelector('.ds-player-stage');
        if (!stageEl || !videoEl) {
            return { destroy: function () {} };
        }

        const cb = callbacks || {};
        let isScrubbing = false;
        let lastTapTime = 0;
        let lastTapSide = '';
        let singleTapTimer = null;
        let speedIndex = 1; // 1x

        // Center quick overlay (Rewind 10s / Play-Pause / Forward 10s)
        const centerEl = document.createElement('div');
        centerEl.className = 'ds-player-center-controls';
        centerEl.innerHTML =
            '<button type="button" class="ds-center-btn ds-ctrl-rew" aria-label="Indietro 10 secondi" title="-10s">' +
                '<span class="material-icons" aria-hidden="true">replay_10</span>' +
            '</button>' +
            '<button type="button" class="ds-center-btn ds-center-play ds-ctrl-play" aria-label="Play / Pausa" title="Play / Pausa">' +
                '<span class="material-icons" aria-hidden="true">play_arrow</span>' +
            '</button>' +
            '<button type="button" class="ds-center-btn ds-ctrl-fwd" aria-label="Avanti 10 secondi" title="+10s">' +
                '<span class="material-icons" aria-hidden="true">forward_10</span>' +
            '</button>';

        // Bottom control bar (Seek slider + time + play/pause + skip + volume + speed + fullscreen)
        const bottomEl = document.createElement('div');
        bottomEl.className = 'ds-player-bottombar';
        bottomEl.innerHTML =
            '<div class="ds-seek-row">' +
                '<div class="ds-seek-track-wrap">' +
                    '<div class="ds-seek-buffered"></div>' +
                    '<div class="ds-seek-played"></div>' +
                    '<input type="range" class="ds-seek-slider" min="0" max="1000" value="0" step="1" aria-label="Posizione video" />' +
                '</div>' +
            '</div>' +
            '<div class="ds-bottom-actions">' +
                '<div class="ds-bottom-left">' +
                    '<button type="button" class="ds-ctrl-icon-btn ds-ctrl-play-small" aria-label="Play / Pausa" title="Play / Pausa">' +
                        '<span class="material-icons" aria-hidden="true">play_arrow</span>' +
                    '</button>' +
                    '<button type="button" class="ds-ctrl-icon-btn ds-ctrl-rew-small" aria-label="Indietro 10s" title="-10s">' +
                        '<span class="material-icons" aria-hidden="true">replay_10</span>' +
                    '</button>' +
                    '<button type="button" class="ds-ctrl-icon-btn ds-ctrl-fwd-small" aria-label="Avanti 10s" title="+10s">' +
                        '<span class="material-icons" aria-hidden="true">forward_10</span>' +
                    '</button>' +
                    '<span class="ds-time-label">0:00 / 0:00</span>' +
                '</div>' +
                '<div class="ds-bottom-right">' +
                    '<button type="button" class="ds-ctrl-icon-btn ds-ctrl-mute" aria-label="Muto" title="Muto">' +
                        '<span class="material-icons" aria-hidden="true">volume_up</span>' +
                    '</button>' +
                    '<input type="range" class="ds-volume-slider" min="0" max="1" step="0.05" value="1" aria-label="Volume" />' +
                    '<button type="button" class="ds-ctrl-text-btn ds-ctrl-speed" title="Velocità riproduzione">1x</button>' +
                    '<button type="button" class="ds-ctrl-icon-btn ds-ctrl-fs-bottom" aria-label="Schermo intero" title="Schermo intero">' +
                        '<span class="material-icons" aria-hidden="true">fullscreen</span>' +
                    '</button>' +
                '</div>' +
            '</div>';

        stageEl.appendChild(centerEl);
        overlayEl.appendChild(bottomEl);

        const bigPlayIcon = centerEl.querySelector('.ds-ctrl-play .material-icons');
        const smallPlayIcon = bottomEl.querySelector('.ds-ctrl-play-small .material-icons');
        const seekSlider = bottomEl.querySelector('.ds-seek-slider');
        const seekPlayed = bottomEl.querySelector('.ds-seek-played');
        const seekBuffered = bottomEl.querySelector('.ds-seek-buffered');
        const timeLabel = bottomEl.querySelector('.ds-time-label');
        const muteIcon = bottomEl.querySelector('.ds-ctrl-mute .material-icons');
        const volumeSlider = bottomEl.querySelector('.ds-volume-slider');
        const speedBtn = bottomEl.querySelector('.ds-ctrl-speed');
        const bottomFsBtn = bottomEl.querySelector('.ds-ctrl-fs-bottom');

        function notifyActivity() {
            if (typeof cb.onActivity === 'function') {
                cb.onActivity();
            }
        }

        function togglePlay() {
            notifyActivity();
            if (videoEl.paused) {
                videoEl.play().catch(function () {});
            } else {
                videoEl.pause();
            }
        }

        function seekBy(deltaSeconds) {
            notifyActivity();
            const dur = Number.isFinite(videoEl.duration) ? videoEl.duration : Infinity;
            videoEl.currentTime = Math.max(0, Math.min(dur, (videoEl.currentTime || 0) + deltaSeconds));
            syncTimeUi();
        }

        function syncPlayState() {
            const icon = videoEl.paused ? 'play_arrow' : 'pause';
            bigPlayIcon.textContent = icon;
            smallPlayIcon.textContent = icon;
        }

        function syncVolumeUi() {
            const muted = videoEl.muted || videoEl.volume === 0;
            muteIcon.textContent = muted ? 'volume_off' : (videoEl.volume < 0.5 ? 'volume_down' : 'volume_up');
            volumeSlider.value = muted ? '0' : String(videoEl.volume);
        }

        function syncBufferedUi() {
            const dur = videoEl.duration;
            if (!Number.isFinite(dur) || dur <= 0 || !videoEl.buffered || videoEl.buffered.length === 0) {
                seekBuffered.style.width = '0%';
                return;
            }
            const end = videoEl.buffered.end(videoEl.buffered.length - 1);
            const pct = Math.max(0, Math.min(100, (end / dur) * 100));
            seekBuffered.style.width = pct.toFixed(2) + '%';
        }

        function syncTimeUi() {
            const dur = videoEl.duration;
            const cur = videoEl.currentTime || 0;
            if (Number.isFinite(dur) && dur > 0) {
                if (!isScrubbing) {
                    const ratio = Math.max(0, Math.min(1, cur / dur));
                    seekSlider.value = String(Math.round(ratio * 1000));
                    seekPlayed.style.width = (ratio * 100).toFixed(2) + '%';
                }
                timeLabel.textContent = formatTime(cur) + ' / ' + formatTime(dur);
            } else {
                timeLabel.textContent = formatTime(cur) + ' / --:--';
            }
            syncBufferedUi();
        }

        // Button bindings
        centerEl.querySelector('.ds-ctrl-play').addEventListener('click', function (e) {
            e.stopPropagation();
            togglePlay();
        });
        centerEl.querySelector('.ds-ctrl-rew').addEventListener('click', function (e) {
            e.stopPropagation();
            seekBy(-10);
        });
        centerEl.querySelector('.ds-ctrl-fwd').addEventListener('click', function (e) {
            e.stopPropagation();
            seekBy(10);
        });

        bottomEl.querySelector('.ds-ctrl-play-small').addEventListener('click', function (e) {
            e.stopPropagation();
            togglePlay();
        });
        bottomEl.querySelector('.ds-ctrl-rew-small').addEventListener('click', function (e) {
            e.stopPropagation();
            seekBy(-10);
        });
        bottomEl.querySelector('.ds-ctrl-fwd-small').addEventListener('click', function (e) {
            e.stopPropagation();
            seekBy(10);
        });

        bottomEl.querySelector('.ds-ctrl-mute').addEventListener('click', function (e) {
            e.stopPropagation();
            notifyActivity();
            videoEl.muted = !videoEl.muted;
            syncVolumeUi();
        });

        volumeSlider.addEventListener('input', function (e) {
            e.stopPropagation();
            notifyActivity();
            const val = parseFloat(volumeSlider.value);
            videoEl.volume = Number.isFinite(val) ? val : 1;
            videoEl.muted = videoEl.volume === 0;
            syncVolumeUi();
        });

        speedBtn.addEventListener('click', function (e) {
            e.stopPropagation();
            notifyActivity();
            speedIndex = (speedIndex + 1) % SPEEDS.length;
            const rate = SPEEDS[speedIndex];
            videoEl.playbackRate = rate;
            speedBtn.textContent = rate + 'x';
        });

        bottomFsBtn.addEventListener('click', function (e) {
            e.stopPropagation();
            notifyActivity();
            if (typeof cb.onToggleFullscreen === 'function') {
                cb.onToggleFullscreen();
            }
        });

        // Seek bar scrubbing (mouse + touch)
        seekSlider.addEventListener('input', function (e) {
            e.stopPropagation();
            isScrubbing = true;
            notifyActivity();
            const pct = (parseInt(seekSlider.value, 10) || 0) / 1000;
            seekPlayed.style.width = (pct * 100).toFixed(2) + '%';
            if (Number.isFinite(videoEl.duration) && videoEl.duration > 0) {
                timeLabel.textContent = formatTime(pct * videoEl.duration) + ' / ' + formatTime(videoEl.duration);
            }
        });

        function commitSeek(e) {
            if (e) {
                e.stopPropagation();
            }
            const pct = (parseInt(seekSlider.value, 10) || 0) / 1000;
            if (Number.isFinite(videoEl.duration) && videoEl.duration > 0) {
                videoEl.currentTime = pct * videoEl.duration;
            }
            isScrubbing = false;
            notifyActivity();
            syncTimeUi();
        }

        seekSlider.addEventListener('change', commitSeek);
        seekSlider.addEventListener('pointerup', commitSeek);
        seekSlider.addEventListener('touchend', commitSeek);

        // Stop propagation inside bottom bar so taps don't hide controls
        bottomEl.addEventListener('click', function (e) { e.stopPropagation(); notifyActivity(); });
        bottomEl.addEventListener('touchstart', function (e) { e.stopPropagation(); notifyActivity(); }, { passive: true });

        // Tap video stage to toggle controls; double-tap left/right to skip ±10s
        function onVideoClick(e) {
            const rect = videoEl.getBoundingClientRect();
            const relX = rect.width > 0 ? (e.clientX - rect.left) / rect.width : 0.5;
            const side = relX < 0.35 ? 'left' : (relX > 0.65 ? 'right' : 'center');
            const now = Date.now();

            if (now - lastTapTime < 280 && side === lastTapSide && side !== 'center') {
                clearTimeout(singleTapTimer);
                lastTapTime = 0;
                seekBy(side === 'left' ? -10 : 10);
                return;
            }

            lastTapTime = now;
            lastTapSide = side;
            clearTimeout(singleTapTimer);
            singleTapTimer = setTimeout(function () {
                if (typeof cb.onToggleControls === 'function') {
                    cb.onToggleControls();
                } else {
                    notifyActivity();
                }
            }, 220);
        }

        videoEl.addEventListener('click', onVideoClick);
        videoEl.addEventListener('play', syncPlayState);
        videoEl.addEventListener('pause', syncPlayState);
        videoEl.addEventListener('timeupdate', syncTimeUi);
        videoEl.addEventListener('durationchange', syncTimeUi);
        videoEl.addEventListener('loadedmetadata', syncTimeUi);
        videoEl.addEventListener('progress', syncBufferedUi);
        videoEl.addEventListener('volumechange', syncVolumeUi);

        syncPlayState();
        syncVolumeUi();
        syncTimeUi();

        return {
            syncFullscreenIcon: function (isFs) {
                const ic = bottomFsBtn.querySelector('.material-icons');
                if (ic) {
                    ic.textContent = isFs ? 'fullscreen_exit' : 'fullscreen';
                }
            },
            destroy: function () {
                clearTimeout(singleTapTimer);
                videoEl.removeEventListener('click', onVideoClick);
                videoEl.removeEventListener('play', syncPlayState);
                videoEl.removeEventListener('pause', syncPlayState);
                videoEl.removeEventListener('timeupdate', syncTimeUi);
                videoEl.removeEventListener('durationchange', syncTimeUi);
                videoEl.removeEventListener('loadedmetadata', syncTimeUi);
                videoEl.removeEventListener('progress', syncBufferedUi);
                videoEl.removeEventListener('volumechange', syncVolumeUi);
                if (centerEl.parentNode) { centerEl.parentNode.removeChild(centerEl); }
                if (bottomEl.parentNode) { bottomEl.parentNode.removeChild(bottomEl); }
            }
        };
    }

    ns.playerControls = {
        mount: mount
    };
})(window);
