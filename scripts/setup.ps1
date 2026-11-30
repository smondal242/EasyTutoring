# One-time (and safe to re-run) local setup on Windows. Works with Podman or Docker.
#   .\scripts\setup.ps1                                  # uses container 'postgres-17-6' (override below)
#   .\scripts\setup.ps1 -DbContainer my-postgres         # your Postgres container name
#   .\scripts\setup.ps1 -SkipCreateDb                    # database/roles already exist (or Postgres is not in a container)
param(
    [string]$DbContainer = $(if ($env:EASYTUTORING_DB_CONTAINER) { $env:EASYTUTORING_DB_CONTAINER } else { 'postgres-17-6' }),
    [string]$DbSuperuser = 'postgres',
    [switch]$SkipCreateDb
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

function Require($cmd, $hint) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "'$cmd' not found. $hint" }
}
Require dotnet 'Install the .NET 10 SDK (or newer): https://dotnet.microsoft.com/download'
Require node   'Install Node.js 22 LTS or newer: https://nodejs.org'

# Prefer Podman; fall back to Docker.
$engine = if (Get-Command podman -ErrorAction SilentlyContinue) { 'podman' }
          elseif (Get-Command docker -ErrorAction SilentlyContinue) { 'docker' }
          else { throw 'Neither podman nor docker found. Install Podman Desktop or Docker Desktop.' }
Write-Host "==> Using container engine: $engine" -ForegroundColor Cyan

& $engine info *> $null
if ($LASTEXITCODE -ne 0) { throw "$engine is installed but not running. Podman: 'podman machine start'. Docker: start Docker Desktop." }

if (-not $SkipCreateDb) {
    $running = & $engine ps --format '{{.Names}}'
    if ($running -notcontains $DbContainer) {
        if ($env:EASYTUTORING_DB_CONTAINER -or $PSBoundParameters.ContainsKey('DbContainer')) { throw "Container '$DbContainer' is not running (see: $engine ps)." }
        Write-Host "==> No running '$DbContainer' container: starting the bundled PostgreSQL (easytutoring-postgres, port 5432)" -ForegroundColor Cyan
        & $engine compose --profile db up -d postgres
        if ($LASTEXITCODE -ne 0) { throw 'Could not start the bundled Postgres (is port 5432 already in use?)' }
        $DbContainer = 'easytutoring-postgres'; $DbSuperuser = 'postgres'
        for ($i = 0; $i -lt 60; $i++) {
            & $engine exec $DbContainer pg_isready -U postgres *> $null
            if ($LASTEXITCODE -eq 0) { break }
            Start-Sleep -Seconds 1
        }
    }
    Write-Host "==> Creating database 'easytutoring' inside container '$DbContainer' (idempotent)" -ForegroundColor Cyan
    Get-Content deploy/postgres/create-database.sql -Raw |
        & $engine exec -i $DbContainer psql -U $DbSuperuser -d postgres -v ON_ERROR_STOP=1 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Could not create the database. Is container '$DbContainer' running? (try: $engine ps)" }
}

Write-Host '==> Starting Mailpit (local inbox for sign-in emails)' -ForegroundColor Cyan
& $engine compose up -d mailpit
if ($LASTEXITCODE -ne 0) { throw "'$engine compose' failed. Is the container engine running?" }

Write-Host '==> Applying database migrations and seed data' -ForegroundColor Cyan
dotnet run --project src/EasyTutoring.Migrator -- --seed
if ($LASTEXITCODE -ne 0) { throw 'Migration failed (is Postgres reachable on localhost:5432?)' }

Write-Host '==> Installing web dependencies' -ForegroundColor Cyan
Push-Location web
npm ci
Pop-Location

Write-Host ''
Write-Host 'Setup complete. Start the app with:  .\scripts\dev.ps1' -ForegroundColor Green
