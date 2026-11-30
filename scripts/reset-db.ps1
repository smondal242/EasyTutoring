# Drops and recreates ONLY the 'easytutoring' database (other databases and the roles are untouched), then re-migrates and re-seeds.
#   .\scripts\reset-db.ps1          # asks for confirmation
#   .\scripts\reset-db.ps1 -Yes     # no prompt
param([switch]$Yes, [string]$DbContainer = $(if ($env:EASYTUTORING_DB_CONTAINER) { $env:EASYTUTORING_DB_CONTAINER } else { 'postgres-17-6' }))
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$engine = if (Get-Command podman -ErrorAction SilentlyContinue) { 'podman' } else { 'docker' }
$running = & $engine ps --format '{{.Names}}'
if ($running -notcontains $DbContainer) { $DbContainer = 'easytutoring-postgres' }
if ($running -notcontains $DbContainer) { throw "No Postgres container found running (see: $engine ps)" }
if (-not $Yes) {
    $a = Read-Host "Delete ALL data in database 'easytutoring' in container '$DbContainer'? [y/N]"
    if ($a -ne 'y') { Write-Host 'Cancelled.'; return }
}
& $engine exec -i $DbContainer psql -U postgres -d postgres -v ON_ERROR_STOP=1 -c 'DROP DATABASE IF EXISTS easytutoring WITH (FORCE)'
Get-Content deploy/postgres/create-database.sql -Raw | & $engine exec -i $DbContainer psql -U postgres -d postgres -v ON_ERROR_STOP=1 | Out-Host
dotnet run --project src/EasyTutoring.Migrator -- --seed
Write-Host 'Database reset and re-seeded.' -ForegroundColor Green
