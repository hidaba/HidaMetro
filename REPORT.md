# Report finale — Metronomo Windows

Data: 29/12/2026 — Tutti i valori riportati sono stati **misurati realmente** in questa sessione di lavoro;
nulla è stimato o inventato. I test hardware non eseguibili sono dichiarati esplicitamente in fondo.

## Ambiente di test

| Voce | Valore |
|---|---|
| OS | Windows 11 Pro, build 10.0.26300 (x64) |
| CPU | AMD Ryzen 7 7735HS with Radeon Graphics (16 core logici) |
| RAM | 13.7 GB |
| SDK | .NET SDK 10.0.405 (`net10.0` / `net10.0-windows`) |
| Dipendenze | NAudio 3.4.0, CommunityToolkit.Mvvm 8.4.0, xUnit 2.9.2 |
| Dispositivo audio | Output predefinito di sistema, WASAPI shared event-driven (buffer 50 ms) |

## 1. Build

- `dotnet build Metronome.sln -c Release`: **0 errori, 0 warning** su tutti e sei i progetti
  (Core, Audio, Storage, App, Core.Tests, Audio.Tests).
- `publish.ps1` → `publish\Metronome.exe`: single-file self-contained win-x64, **62.4 MB**,
  avviabile con doppio clic su macchina senza .NET installato.

## 2. Test automatici (eseguiti realmente)

`dotnet test Metronome.sln -c Release`:

| Progetto | Superati | Falliti | Totale |
|---|---|---|---|
| Metronome.Core.Tests | 58 | 0 | 58 |
| Metronome.Audio.Tests | 26 | 0 | 26 |
| **Totale** | **84** | **0** | **84** |

### Mappatura sui 15 criteri di accettazione della specifica (§8)

| # | Criterio | Test che lo dimostrano |
|---|---|---|
| 1 | 4/4 120 BPM: slot a 0 / 0.5 / 1.0 / 1.5 s (±1 campione offline) | `SlotSchedulerTests.Four4_120_SlotStarts_MatchExactTimes`, `MetronomeSampleProviderTests.Render_44_120_AllOn_ClicksOnTheHalfSecondGrid` |
| 2 | Pattern Dispari: clic solo su slot 1 e 3 | `SlotSchedulerTests.OddPattern_AudibleOnlyOnSlots1And3`, `Render_44_OddPattern_ClicksOnlyOnSlots1And3` |
| 3 | Pattern Pari: primo clic slot 2, mai slot 1 | `SlotSchedulerTests.EvenPattern_FirstAudibleIsSlot2_NeverSlot1`, `Render_44_EvenPattern_FirstClickOnSlot2_NeverSlot1` |
| 4 | 3/4 Solo 1: un clic ogni tre slot | `SlotSchedulerTests.Three4_FirstOnly_OneClickEveryThreeSlots`, `Render_34_FirstOnly_OneClickPerBar` |
| 5 | 6/8 60 BPM quarto puntato, ON 1 e 4: clic a 0 e 1 s, battuta 2 s | `SlotSchedulerTests.Compound_68_60_DottedQuarter_ClicksAt0And1s_Bar2s`, `Render_68_60_DottedQuarter_ClicksAt0And1s`, `TempoMathTests.BarDuration_68_DottedQuarter_60bpm_IsTwoSeconds` |
| 6 | Accento cambia volume/timbro solo sui clic udibili accentati | `Render_AccentVolume_BoostsOnlyAccentedSlot`, `Render_AccentTimbre_ChangesOnlyAccentedSlot`, `AccentFlagOnMutedBeat_ProducesNoAudio` |
| 7 | I pattern rapidi non cancellano gli accenti | `QuickPatternTests.Apply_PreservesAccentFlags` (+ Detect/ManualEdit) |
| 8 | Cambi BPM/pattern durante Play: niente duplicati né perdita dell'indice | `SlotSchedulerTests.BpmChange_AppliesFromNextSlot_PreservesPhase_NoDuplicates`, `PatternChange_AppliesFromNextSlot_NoDuplicateNoSkip`, `Render…SettingsChangeDuringRender_AppliesAtSlotBoundary` |
| 9 | Nessun drift progressivo dopo 10 minuti (BPM frazionari) | `SlotSchedulerTests.NoProgressiveDrift_TenMinutes_FractionalFramesPerSlot` (127 BPM, 10 min simulati: errore < 1 campione) |
| 10 | L'audio prosegue anche con thread UI rallentato | `Render_OnWorkerThread_WhileCallerBlocked_GridStaysExact` (rendering su worker con chiamante bloccato 300 ms), `Rendering_IsIndependentFromChunkSizes`; confermato dallo smoke test hardware (il thread audio WASAPI è indipendente dalla UI) |
| 11 | Cambio 4/4 → 7/8: esattamente 7 slot dalla nuova misura | `SlotSchedulerTests.MeterChange_AppliedAtNextBar_ExactlySevenSlots`, `PendingMeterChange_InsideBar_IsDeferred` |
| 12 | Preset JSON: round-trip e file corrotto senza crash | `StorageTests.Settings_RoundTrip`, `Presets_SaveLoadDelete_RoundTrip`, `CorruptSettingsFile_FallsBackToDefaults_WithoutCrash`, `CorruptPresetsFile_ReturnsEmptyList` |
| 13 | Stop/Start: ripartenza dallo slot 1, nessun evento residuo | `SlotSchedulerTests.Reset_RestartsFromSlotOne`, `MetronomeSampleProviderTests.ResetAfterStop_RestartsIdenticallyFromSlot1` (output bit-identico) |
| 14 | Volume 0: silenzio ma timeline e stato visuale attivi | `VolumeZero_Silent_ButTimelineAdvances`, `Mute_Silent_ButTimelineAdvances`, `AllSlotsMuted_GridStillAdvances` |
| 15 | Latenza Bluetooth dipendente dal dispositivo, clock non falsato | Nessuna compensazione automatica nel codice (scelta di progetto documentata); vedi "Test non eseguiti" |

Coperti inoltre: validazione input (BPM 20–300, misure, gain), tap tempo (mediana, outlier, reset per inattività),
sintesi timbri (peak sicuro, deterministica, code corte), soft-clip con clic sovrapposti ad alto BPM,
indipendenza del rendering dalla dimensione dei chunk, code dei clic a cavallo dei confini di buffer.

## 3. Test su hardware audio (eseguiti realmente)

Smoke test WASAPI con l'engine reale (4/4 @ 120 BPM, output predefinito):

- Transizioni slot osservate (polling a 5 ms, include latenza di osservazione):
  slot 1 @ 0.009 s, 2 @ 0.448, 3 @ 0.948, 4 @ 1.448, 1 @ 1.948, 2 @ 2.448, 3 @ 2.946, 4 @ 3.447, 1 @ 3.944
  → passo medio 0.499 s contro 0.500 s attesi.
- Cambi live durante Play (60 BPM + pattern Pari, poi misura 3/4): riproduzione prosegue senza errori né restart udibile del device.
- Stop → Start: ripartenza dallo slot 1, nessun clic fantasma; nessun errore di re-init WASAPI
  (il player viene ricostruito a ogni Start: `WasapiPlayer` non è ri-inizializzabile).
- GUI: Start/Stop con Barra spaziatrice verificati con keypress sintetici; evidenziamento del battito
  corrente visibile anche in riproduzione (screenshot `docs/mainwindow-playing.png`, slot 1 attivo).

## 4. Consumo risorse misurato (eseguibile pubblicato)

Metodologia: `Process.WorkingSet64` e `Process.TotalProcessorTime` campionati sull'eseguibile pubblicato.

| Fase | CPU | RAM |
|---|---|---|
| Avvio, idle | 0.000 s in 5 s (0.00%) | 212.8 MB |
| Riproduzione 120 BPM | 0.516 s in 10 s = **5.16% di un core** (0.32% dei 16 core) | 235.3 MB |
| Dopo lo Stop | 0.000 s in 5 s (0.00%) | 235.6 MB |

Thread a regime: 14. La RAM include runtime .NET self-contained + WPF; stabile tra idle e riproduzione
(nessuna crescita durante i 10 s di playback osservati).

## 5. Comportamento audio riscontrato

- WASAPI shared event-driven con buffer 50 ms: avvio/stop puliti, nessun click di bordo sui buffer
  (fade in/out di 0.5–1 ms su ogni timbro sintetizzato).
- Latenza percepita sul dispositivo di test: coerente con il buffer da 50 ms; il highlight visuale
  è allineato al campione in uscita dal provider.
- Su cuffie/altoparlanti **Bluetooth** la latenza aggiuntiva dipende dal dispositivo e dal profilo:
  per scelta di progetto il clock audio **non** viene mai modificato per compensarla (criterio 15).

## 6. Test NON eseguiti (dichiarazione esplicita)

- **Ascolto su cuffie Bluetooth**: nessun dispositivo Bluetooth associato al PC di test; la latenza BT
  resta dichiarata dipendente dal dispositivo (nessuna compensazione automatica implementata).
- **Drift di 10 minuti su hardware reale**: verificato solo offline (audio simulato campione-per-campione);
  su hardware il clock è derivato dal sample rate del device, che non accumula errore by design.
- **Altre versioni di Windows / scaling DPI diversi dal 100% / multi-monitor**: testati solo su
  Windows 11 build 26300, scaling 100%, monitor singolo.
- **Dispositivi audio non predefiniti / WASAPI exclusive**: selezione dispositivo non implementata (post-MVP).

## 7. Problemi residui noti

- La ComboBox dei preset mostra il campo vuoto finché non si seleziona o salva un preset (comportamento voluto, nessun placeholder).
- Con finestre molto strette (min 860 px) la barra del tempo satura lo spazio orizzontale: nessun overlap, ma margini ridotti.
- Nessuno dei due punti precedenti è bloccante per il rilascio.

## 8. Screenshot

- Idle: `docs/mainwindow-idle.png`
- In riproduzione (battito corrente evidenziato): `docs/mainwindow-playing.png`

## 9. Criteri di rilascio della specifica — esito

| Criterio | Esito |
|---|---|
| Build Release senza errori | ✔ 0 errori, 0 warning |
| Test unitari verdi | ✔ 84/84 |
| Nessun crash noto | ✔ (smoke test GUI + hardware senza errori; file corrotti gestiti) |
| Pattern 1/3 e 2/4 corretti | ✔ (test 2 e 3 + verifica visuale) |
| Controllo immediato dalla finestra principale | ✔ (single-screen, tutte le funzioni senza dialoghi) |
| Funzionamento offline | ✔ (nessuna dipendenza di rete a runtime) |
| App avviabile su Windows 11 x64 | ✔ (eseguibile pubblicato avviato e usato) |
| CPU/RAM misurati e dichiarati | ✔ (tabella §4) |

## 10. Rifiniture successive (stessa sessione, 29/12/2026)

- **Icona applicazione**: metronomo stilizzato (trapezio cyan, pendolo con peso ambra) generato come
  `src/Metronome.App/Assets/metronome.ico` (frame 256/48/32/16 px). Impostata come `ApplicationIcon`
  dell'eseguibile e come icona della finestra/taskbar (`Window.Icon`). Verificata: estratta dall'exe
  pubblicato e visibile negli screenshot aggiornati in `docs/`.
- **Suono accento che "segue" il suono normale**: con la modalità accento predefinita (*Piu forte + timbro*)
  il primo battito (accentato) continuava a suonare col timbro accento predefinito (Legno) anche dopo aver
  cambiato SUONO. Ora il timbro accento si aggiorna insieme al suono normale finché non viene differenziato
  esplicitamente dall'utente; la combo «Suono accento» è disabilitata quando la modalità accento non usa il
  timbro (None/Volume). Verificato sull'eseguibile pubblicato via UIAutomation:
  `normale=Beep → accento=Beep`; `accento=Campanella`; `normale=Click digitale → accento resta Campanella`.
- Effetto collaterale verificato durante la prova UIAutomation: le modifiche sono state **persistite** in
  `%APPDATA%\Metronome\settings.json` e ricaricate al run successivo (persistenza funzionante).
- Screenshot in `docs/` rigenerati con icona e impostazioni predefinite; test automatici rieseguiti: 84/84 verdi;
  ripubblicazione single-file completata.
- **Versione in barra del titolo**: `METRONOME — ver. 1.0`. Fonte unica: `<Version>1.0.0</Version>` in
  `Metronome.App.csproj` (da cui derivano AssemblyVersion/FileVersion dell'exe); `AppInfo.Version` la espone a
  runtime. Regola adottata: la seconda cifra avanza a ogni modifica (prossima modifica → ver. 1.1).
