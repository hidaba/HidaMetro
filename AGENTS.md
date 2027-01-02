# Regole permanenti del workspace (letto automaticamente a ogni sessione)

## Deploy obbligatorio su Z:\hidametro
- **A ogni aggiornamento del programma** (nuova build rilasciata all'utente) la cartella
  `Z:\hidametro` deve ricevere l'ultima versione di `Metronome.exe`.
- `publish.ps1` lo fa automaticamente dopo il publish (copia `publish\Metronome.exe` → `Z:\hidametro\`).
- Se si pubblica senza usare `publish.ps1`, copiare manualmente l'eseguibile aggiornato in `Z:\hidametro`.
- Se l'unità Z: non è raggiungibile, dichiararlo esplicitamente all'utente invece di saltare in silenzio.

## Versionamento
- La versione dell'app vive in `<Version>` di `src/Metronome.App/Metronome.App.csproj`
  (mostrata in barra del titolo come `ver. X.Y` via `AppInfo.Version`).
- **A ogni modifica al codice dell'app avanza la seconda cifra** (1.0 → 1.1 → 1.2 …);
  con essa: tag git `v1.X.0`, release GitHub con asset `Metronome.exe`, deploy in `Z:\hidametro`.
- Modifiche solo documentali (README/REPORT/docs) non fanno avanzare la versione.

## Repository pubblico
- GitHub: `hidaba/HidaMetro` (public), branch `main`, release su tag `vX.Y.Z`.
- Dopo commit rilevanti: `git push origin main` (e tag quando creato).

## Convenzioni di progetto
- UI, README e REPORT in **italiano**; codice, commenti e commit in **inglese** (commit ammessi anche chiari).
- Memoria/regole permanenti: **solo in questo repository** (AGENTS.md, publish.ps1, README).
  L'utente ha scelto di NON attivare la memoria cloud Bailian: non proporla nuovamente e non caricare nulla.
- `dotnet` NON è nel PATH delle shell: usare `& "$env:ProgramFiles\dotnet\dotnet.exe"`.
- Percorso di lavoro UNC `\\192.168.1.4\massimo\Progetti\HidaMetro`: git richiede il
  `safe.directory` già configurato a livello global.
- Test: `dotnet test Metronome.sln -c Release` (84 test xUnit: 58 Core + 26 Audio).
- Non inventare mai risultati di test o misure: riportare solo valori realmente eseguiti/misurati.
