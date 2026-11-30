# Getting started on Windows

Tested on Windows 11 with Podman (Docker Desktop also works).

## 1. Install the tools
```powershell
winget install Microsoft.DotNet.SDK.10
winget install OpenJS.NodeJS.LTS
winget install RedHat.Podman        # or Podman Desktop; Docker Desktop also works
```
Check: `dotnet --version` (10+), `node --version` (22+). Start Podman once: `podman machine init; podman machine start`.

## 2. Setup and run
```powershell
.\scripts\setup.ps1      # once
.\scripts\dev.ps1        # API in a new window + web dev server here
```
Open **http://localhost:5173** and sign in as `owner@sunrise.test`.

`setup.ps1` uses your Postgres container `postgres-17-6` if running, otherwise starts the bundled `easytutoring-postgres`.
Your own container: `.\scripts\setup.ps1 -DbContainer my-postgres`. Postgres not in a container: run
`create-database.sql` with `psql`, then `.\scripts\setup.ps1 -SkipCreateDb`.

## If PowerShell blocks the scripts
"... is not digitally signed" means the execution policy forbids unsigned scripts. Either run for one session with
`powershell -ExecutionPolicy Bypass -File .\scripts\setup.ps1` (your call; some company policies forbid it), or run the steps by hand:
```powershell
Get-Content deploy/postgres/create-database.sql -Raw | podman exec -i postgres-17-6 psql -U postgres -d postgres -v ON_ERROR_STOP=1
dotnet run --project src/EasyTutoring.Migrator -- --seed
cd web; npm ci; cd ..
dotnet watch run --project src/EasyTutoring.Api      # terminal 1 (API on :5080)
cd web; npm run dev                                   # terminal 2 (UI on :5173)
```

## Corporate networks
- **NuGet:** `nuget.config` in this repo uses nuget.org only (a machine-wide corporate feed that is unreachable would otherwise break restore).
- **TLS inspection:** pulling images may fail with `x509: certificate signed by unknown authority`; the Podman VM needs your company CA. Mailpit is optional meanwhile.
- **npm release-age policies** can reject very new package versions; `web/package-lock.json` pins versions that resolved.

## Phone on the same Wi-Fi
`ipconfig` for the PC's address, open `http://<ip>:5173`, allow the Windows Firewall prompt. PWA install needs HTTPS (use a tunnel or `mkcert`).

## Tests, reset
```powershell
dotnet test
.\scripts\reset-db.ps1        # drop/recreate only the easytutoring database and re-seed
```

Problems? See [troubleshooting.md](troubleshooting.md). Using a Mac? See [getting-started-macos.md](getting-started-macos.md).
