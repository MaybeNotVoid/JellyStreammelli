const DirectStreamPluginId = 'd3f1a8c4-5e2b-4a91-9c7e-2b8a4f6d1e90';

export default function (view) {
    function readNumber(selector, fallback) {
        const val = parseInt(view.querySelector(selector).value, 10);
        return Number.isFinite(val) ? val : fallback;
    }

    function loadConfig() {
        const bannerEl = view.querySelector('#dsBannerImage');
        if (bannerEl && window.ApiClient && typeof ApiClient.getUrl === 'function') {
            bannerEl.src = ApiClient.getUrl('DirectStream/assets/banner.png');
        }
        Dashboard.showLoadingMsg();
        ApiClient.getPluginConfiguration(DirectStreamPluginId).then(function (config) {
            view.querySelector('#dsVibraVidBaseUrl').value = config.VibraVidBaseUrl || 'http://127.0.0.1:8786';
            view.querySelector('#dsVibraVidApiKey').value = config.VibraVidApiKey || '';
            view.querySelector('#dsEnabledSitesCsv').value = config.EnabledSitesCsv || 'streamingcommunity,animeunity,animeworld,raiplay,la7,plutotv';
            view.querySelector('#dsEnableSeerrFinModalButton').checked = config.EnableSeerrFinModalButton !== false;
            view.querySelector('#dsEnableSidebarStreamingSection').checked = config.EnableSidebarStreamingSection !== false;
            view.querySelector('#dsEnableSearchStreamingRow').checked = config.EnableSearchStreamingRow !== false;
            view.querySelector('#dsEnableTvSeriesSupport').checked = config.EnableTvSeriesSupport !== false;
            view.querySelector('#dsPreferAnimeSubIta').checked = config.PreferAnimeSubIta !== false;
            view.querySelector('#dsSearchTimeoutSeconds').value = config.SearchTimeoutSeconds || 12;
            view.querySelector('#dsResolveTimeoutSeconds').value = config.ResolveTimeoutSeconds || 35;
            view.querySelector('#dsMaxConcurrentSearches').value = config.MaxConcurrentSearches || 4;
            view.querySelector('#dsMaxConcurrentStreams').value = config.MaxConcurrentStreams || 8;
            view.querySelector('#dsMaxActiveSessions').value = config.MaxActiveSessions || 32;
            view.querySelector('#dsSessionIdleTimeoutMinutes').value = config.SessionIdleTimeoutMinutes || 90;
            view.querySelector('#dsCacheTtlSeconds').value = config.CacheTtlSeconds || 600;
            view.querySelector('#dsDeveloperMode').checked = config.DeveloperMode === true;
            Dashboard.hideLoadingMsg();
        }).catch(function () {
            Dashboard.hideLoadingMsg();
        });
    }

    function saveConfig(e) {
        e.preventDefault();
        Dashboard.showLoadingMsg();
        ApiClient.getPluginConfiguration(DirectStreamPluginId).then(function (config) {
            config.VibraVidBaseUrl = view.querySelector('#dsVibraVidBaseUrl').value.trim();
            config.VibraVidApiKey = view.querySelector('#dsVibraVidApiKey').value.trim();
            config.EnabledSitesCsv = view.querySelector('#dsEnabledSitesCsv').value.trim();
            config.EnableSeerrFinModalButton = view.querySelector('#dsEnableSeerrFinModalButton').checked;
            config.EnableSidebarStreamingSection = view.querySelector('#dsEnableSidebarStreamingSection').checked;
            config.EnableSearchStreamingRow = view.querySelector('#dsEnableSearchStreamingRow').checked;
            config.EnableTvSeriesSupport = view.querySelector('#dsEnableTvSeriesSupport').checked;
            config.PreferAnimeSubIta = view.querySelector('#dsPreferAnimeSubIta').checked;
            config.SearchTimeoutSeconds = readNumber('#dsSearchTimeoutSeconds', 12);
            config.ResolveTimeoutSeconds = readNumber('#dsResolveTimeoutSeconds', 35);
            config.MaxConcurrentSearches = readNumber('#dsMaxConcurrentSearches', 4);
            config.MaxConcurrentStreams = readNumber('#dsMaxConcurrentStreams', 8);
            config.MaxActiveSessions = readNumber('#dsMaxActiveSessions', 32);
            config.SessionIdleTimeoutMinutes = readNumber('#dsSessionIdleTimeoutMinutes', 90);
            config.CacheTtlSeconds = readNumber('#dsCacheTtlSeconds', 600);
            config.DeveloperMode = view.querySelector('#dsDeveloperMode').checked;

            return ApiClient.updatePluginConfiguration(DirectStreamPluginId, config);
        }).then(function (result) {
            Dashboard.processPluginConfigurationUpdateResult(result);
        }).catch(function () {
            Dashboard.hideLoadingMsg();
        });
    }

    function testConnection() {
        const statusEl = view.querySelector('#dsHealthStatus');
        statusEl.textContent = 'Verifica in corso...';
        statusEl.style.color = '';

        const payload = {
            baseUrl: view.querySelector('#dsVibraVidBaseUrl').value.trim(),
            apiKey: view.querySelector('#dsVibraVidApiKey').value.trim()
        };

        ApiClient.ajax({
            url: ApiClient.getUrl('DirectStream/admin/health'),
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload),
            dataType: 'json'
        }).then(function (data) {
            const healthy = data && (data.healthy === true || data.Healthy === true);
            const sitesRaw = data && (data.availableSites || data.AvailableSites);
            const errText = data && (data.error || data.Error);
            const uiReg = data && (data.uiRegistered === true || data.UiRegistered === true);
            const uiStatus = data && (data.uiStatus || data.UiStatus || '');

            if (healthy) {
                const sites = Array.isArray(sitesRaw) ? sitesRaw.join(', ') : '';
                const uiNote = uiReg ? ' • UI Web: attiva' : (' • UI Web: ' + (uiStatus || 'non registrata'));
                statusEl.textContent = 'Connesso! Siti: ' + (sites || 'nessuno') + uiNote;
                statusEl.style.color = '#4caf50';
            } else {
                statusEl.textContent = 'Errore: ' + (errText || 'VibraVid non raggiungibile');
                statusEl.style.color = '#f44336';
            }
        }).catch(function (err) {
            statusEl.textContent = 'Errore chiamata API (' + (err && err.status ? err.status : 'rete') + ').';
            statusEl.style.color = '#f44336';
        });
    }

    view.addEventListener('viewshow', loadConfig);
    view.querySelector('#DirectStreamConfigForm').addEventListener('submit', saveConfig);
    view.querySelector('#dsTestConnectionBtn').addEventListener('click', testConnection);
}
