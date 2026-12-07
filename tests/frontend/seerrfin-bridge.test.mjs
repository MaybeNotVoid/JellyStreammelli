import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';
import path from 'node:path';

function loadBridgeScript() {
    const scriptPath = path.resolve(
        'src/Jellyfin.Plugin.DirectStream/Inject/directstream-seerrfin-bridge.js'
    );
    const code = fs.readFileSync(scriptPath, 'utf8');
    const sandbox = {
        window: {},
        document: {
            body: { contains: () => true },
            querySelectorAll: () => []
        },
        MutationObserver: class {
            observe() {}
            disconnect() {}
        }
    };
    vm.runInNewContext(code, sandbox);
    return sandbox.window.DirectStream.seerrFinBridge;
}

test('extractModalMetadata parses TMDB link, title, and year from SeerrFin modal structure', () => {
    const bridge = loadBridgeScript();
    const fakeModal = {
        querySelector(sel) {
            if (sel.includes('themoviedb.org')) {
                return { getAttribute: () => 'https://www.themoviedb.org/movie/157336' };
            }
            if (sel.includes('bst-title-text')) {
                return { textContent: '  Interstellar  ' };
            }
            if (sel.includes('bst-meta-row')) {
                return { textContent: '2014 • 2h 49m • PG-13' };
            }
            return null;
        }
    };

    const meta = bridge.extractModalMetadata(fakeModal);
    assert.deepEqual(meta, {
        tmdbId: '157336',
        mediaType: 'movie',
        title: 'Interstellar',
        year: '2014'
    });
});

test('extractModalMetadata returns null safely when SeerrFin DOM changes', () => {
    const bridge = loadBridgeScript();
    const emptyModal = { querySelector: () => null, textContent: '' };
    assert.equal(bridge.extractModalMetadata(emptyModal), null);
});
