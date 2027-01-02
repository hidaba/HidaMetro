# Metronomo per Windows

[![Release](https://img.shields.io/github/v/release/hidaba/HidaMetro?label=release&color=2DD4BF)](https://github.com/hidaba/HidaMetro/releases/latest)
[![Licenza](https://img.shields.io/github/license/hidaba/HidaMetro?color=F5A623)](LICENSE)
[![Test](https://img.shields.io/badge/test-84%2F84%20superati-3DDC84)](REPORT.md)
[![Piattaforma](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-512BD4)](https://github.com/hidaba/HidaMetro/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)

Metronomo desktop per Windows, sample-accurate, con interfaccia WPF a schermata unica e tema scuro.
Motore audio su WASAPI (NAudio 3), clock musicale a indice campione assoluto (nessun drift),
cinque timbri sintetizzati, accenti indipendenti per battito, preset e persistenza JSON.

- Runtime: **.NET 10 LTS** (`net10.0-windows`), WPF + MVVM (CommunityToolkit.Mvvm)
- Audio: **NAudio 3.x**, `WasapiPlayer`/`WasapiPlayerBuilder` (WASAPI shared, event-driven), `ISampleProvider`/`IWaveProvider` custom
- Nessun asset audio esterno: tutti i suoni sono sintetizzati offline in codice (deterministici)

![Finestra principale](docs/mainwindow-idle.png)
![In riproduzione](docs/mainwindow-playing.png)

---

## Versione

La versione è mostrata nella barra del titolo (`METRONOME — ver. X.Y`). La fonte unica è la proprietà
`<Version>` in `src/Metronome.App/Metronome.App.csproj` (da cui derivano anche i metadati dell'eseguibile);
`AppInfo.Version` la legge a runtime. **Regola: la seconda cifra avanza a ogni modifica** (1.0 → 1.1 → 1.2 …).

## Prerequisiti

| Scenario | Requisiti |
|---|---|
| Eseguire il pacchetto pubblicato | Windows 10/11 x64, nessun prerequisito (self-contained) |
| Compilare da sorgente | Windows x64, .NET SDK 10.0 o superiore |

## Struttura del repository

```
Metronome.sln
publish.ps1                  # script di pubblicazione win-x64 self-contained
docs/                        # screenshot dell'interfaccia
src/
  Metronome.Core/            # modello di stato, matematica del tempo, scheduler, pattern, tap tempo (puro, testabile)
  Metronome.Audio/           # sintesi timbri, sample provider, engine WASAPI
  Metronome.Storage/         # persistenza JSON in %APPDATA%\Metronome
  Metronome.App/             # applicazione WPF (MVVM, schermata unica, tema scuro)
tests/
  Metronome.Core.Tests/      # 58 test xUnit
  Metronome.Audio.Tests/     # 26 test xUnit (rendering offline del provider)
```

## Compilare, testare, avviare

```powershell
# compilazione Release
dotnet build Metronome.sln -c Release

# test automatici (84 test)
dotnet test Metronome.sln -c Release

# avvio in sviluppo
dotnet run --project src/Metronome.App -c Release
```

## Pacchetto di distribuzione (Windows x64)

```powershell
powershell -ExecutionPolicy Bypass -File publish.ps1
```

Output: `publish\Metronome.exe` — **single-file self-contained** (~62 MB): contiene runtime .NET
e tutte le dipendenze, non richiede installazioni. Avvio con doppio clic sull'eseguibile.

Lo script aggiorna anche la copia di distribuzione in `Z:\hidametro\Metronome.exe`:
quella cartella deve sempre contenere l'ultima versione del programma (regola permanente,
vedi `AGENTS.md`). Se l'unità Z: non è raggiungibile lo script lo segnala.

## Uso immediato

1. Avvia `Metronome.exe` (o `dotnet run`).
2. Premi **START** (o **Barra spaziatrice**): il clic parte dallo slot 1.
3. Regola il BPM con il campo numerico (Invio per confermare), i pulsanti −/+, lo slider o **TAP**.
4. Scegli la misura (TEMPO) e l'unità musicale (UNITÀ): per 6/8, 9/8 e 12/8 l'unità suggerita è il quarto puntato.
5. Nella griglia dei battiti ogni slot ha due interruttori indipendenti: **ON** (suona/muto) e **★** (accentato).
   Gli slot muti avanzano comunque: il tempo non si ferma.
6. I pulsanti **Tutti / Dispari / Pari / Solo 1** applicano pattern rapidi senza toccare gli accenti memorizzati.
7. Scegli timbro, volume master (con MUTO), modalità accento (None/Volume/Timbre/Entrambi), gain accento (0…+12 dB) e timbro accentato.
   Il **suono accento segue automaticamente il suono normale** finché non scegli esplicitamente un timbro
   diverso per gli accenti: cambiando SUONO cambiano quindi tutti i battiti, accentati compresi.
   La combo «Suono accento» è attiva solo con modalità *Timbro diverso* o *Piu forte + timbro*.
8. Salva la configurazione corrente come preset direttamente nella finestra (campo nome + **SALVA PRESET**);
   i preset integrati e quelli utente si caricano dal menu PRESET.

Tutte le modifiche durante la riproduzione (BPM, pattern, misura, volume, timbri) vengono applicate
dal prossimo battito o dalla prossima battuta, senza restart del dispositivo audio e senza perdere la fase.

### Scorciatoie da tastiera

| Tasto | Effetto |
|---|---|
| `Spazio` | Start / Stop (ignorato se il focus è in un campo di testo o su un pulsante) |
| `↑` / `↓` | BPM ±1 |
| `Shift + ↑` / `Shift + ↓` | BPM ±5 |
| `Invio` (nel campo BPM) | conferma il valore digitato |
| `Esc` (nel campo BPM) | annulla e ripristina il valore corrente |

Stop e successivo Start ripartono sempre dallo slot 1, senza clic fantasma residui.

### Configurazioni tipiche 1/3 e 2/4

- **Battiti 1 e 3 in 4/4** (senso "1/3"): misura 4/4 → pulsante **Dispari (1, 3…)**.
- **Battiti 2 e 4 in 4/4** (senso "2/4"): misura 4/4 → pulsante **Pari (2, 4…)**.
- **Valzer 3/4**: misura 3/4 → **Solo 1** (accento sullo slot 1).
- **6/8 composto**: misura 6/8, unità *quarto puntato*, ON sugli slot 1 e 4 (suggerito automaticamente).

## Persistenza

Impostazioni e preset sono salvati in `%APPDATA%\Metronome\` (`settings.json`, `presets.json`)
con versione dello schema. Un file corrotto o illeggibile non fa crashare l'app: viene messo in
quarantena (rinominato con suffisso `.corrupt-<timestamp>`) e si riparte dai valori predefiniti.

## Note tecniche

- **Clock sample-accurate**: la posizione degli slot è calcolata come `anchor + n * framesPerSlot`
  con `framesPerSlot` frazionario; l'arrotondamento non è cumulativo, quindi non c'è drift progressivo
  (verificato offline su 10 minuti di audio simulato, anche con BPM frazionari).
- **Nessun timer di sistema come clock musicale**: niente `DispatcherTimer`, `Task.Delay` o `Thread.Sleep`
  nel percorso ritmico; il dispositivo WASAPI "tira" il provider sul proprio thread.
- **Callback audio senza allocazioni né I/O**: buffer PCM dei timbri precomputati alla partenza,
  code a cavallo dei chunk gestite con buffer di carry, volume master applicato per campione.
- **Limiter morbido** (soft-clip con knee) dopo il gain dell'accento: i clic sovrapposti ad alto BPM non saturano.
- **Latenza**: WASAPI shared event-driven con buffer da 50 ms (volutamente conservativo).
  La latenza percepita su cuffie **Bluetooth dipende dal dispositivo** e dal suo profilo: il clock audio
  non viene mai falsato per compensarla automaticamente.

## Prestazioni misurate sul PC di test

Windows 11 Pro (build 26300), AMD Ryzen 7 7735HS (16 core logici), 13.7 GB RAM:

| Fase | CPU | RAM |
|---|---|---|
| Avvio (idle) | 0.00% | ~213 MB |
| Riproduzione 120 BPM | ~5.2% di un core (~0.3% del totale) | ~235 MB |
| Dopo lo Stop | 0.00% | ~236 MB |

Dettagli e metodologia in [`REPORT.md`](REPORT.md).

## Migliorie post-MVP (non incluse, per scelta)

Scelta del dispositivo di output e WASAPI exclusive, suddivisioni ritmiche/swing/poliritmi,
count-in e allenamento graduale, import/export preset, modalità grande formato per leggio.
