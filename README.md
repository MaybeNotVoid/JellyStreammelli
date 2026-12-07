![DirectStream Banner](assets/banner.png)

# DirectStream — Plugin Jellyfin 12.4 (VibraVid + SeerrFin)

Plugin modulare per **Jellyfin 12.4** (`.NET 10`) che permette di cercare e riprodurre in streaming diretto **Film e Serie TV** usando i servizi della **[VibraVid Remote API](https://github.com/AstraeLabs/VibraVid)** (es. `streamingcommunity`, `animeunity`, `guardoseries`), integrandosi sia come **riga dedicata "Streaming"** nella pagina di ricerca di Jellyfin sia come pulsante **"Guarda in Streaming"** dentro il modale di **[SeerrFin](https://github.com/varunaditya-plus/SeerrFin)**.

## Caratteristiche Principali
- **Architettura ibrida disaccoppiata**:
  - **Modale SeerrFin** (`directstream-seerrfin-bridge.js`): verifica on-demand la disponibilità su VibraVid all'apertura del modale SeerrFin e aggiunge il pulsante *Guarda in Streaming*.
  - **Riga "Streaming" in Ricerca** (`directstream-search-row.js`): riga indipendente nella lente di ingrandimento (`#searchPage`) collegata direttamente a VibraVid, funzionante anche senza SeerrFin.
  - Entrambi i moduli sono attivabili/disattivabili in modo indipendente dalle impostazioni del plugin.
- **Film + Serie TV**: riproduzione immediata per i film e selettore Stagione/Episodio (`directstream-episode-picker.js`) per le serie TV.
- **Stabilità e sicurezza infrastrutturale**:
  - Processo VibraVid isolato (via HTTP Remote API, zero scraper Python nel processo Jellyfin).
  - Proxy HLS/MP4 a memoria costante (`ResponseHeadersRead` + `CopyToAsync`) con riscrittura manifest RFC 8216 e firme HMAC-SHA256 anti-SSRF.
  - `CircuitBreaker`, `BoundedLruCache`, request coalescing e limiti di concorrenza (`SemaphoreSlim`) su ricerche e stream.
  - Teardown deterministico delle sessioni inattive (`SessionCleanupHostedService`) e chiusura della sessione remota VibraVid alla chiusura del player.
  - Copia locale vendored di `hls.min.js` (nessuna dipendenza da CDN esterne).

## Prerequisiti su Jellyfin 12.4
1. **Jellyfin Server 12.4** (`.NET 10`).
2. Plugin **File Transformation** (già presente se utilizzi SeerrFin) per l'iniezione automatica degli script in Jellyfin Web.
3. Un'istanza attiva di **VibraVid** con **Remote API** abilitata (`remote_serve`).

## Compilazione e Installazione
```powershell
dotnet build DirectStream.sln -c Release
dotnet publish src/Jellyfin.Plugin.DirectStream/Jellyfin.Plugin.DirectStream.csproj -c Release -o publish/DirectStream
```

Copia `Jellyfin.Plugin.DirectStream.dll` e `meta.json` da `publish/DirectStream/` nella cartella plugin di Jellyfin (es. `<jellyfin-config>/plugins/DirectStream/`), riavvia Jellyfin e configura **URL VibraVid**, **API Key (`X-VibraVid-Key`)** e **Servizi Abilitati** da **Dashboard -> Plugin -> DirectStream**.

## Esecuzione Test (Opzionale)
```powershell
dotnet test DirectStream.sln -c Release
node --test tests/frontend/*.test.mjs
```
