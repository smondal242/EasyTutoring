# Starts API (hot reload) in a new window and the web dev server in this one. Works with Podman or Docker.
#   .\scripts\dev.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

$engine = if (Get-Command podman -ErrorAction SilentlyContinue) { 'podman' } else { 'docker' }
& $engine compose up -d mailpit | Out-Null

Start-Process powershell -ArgumentList '-NoExit', '-Command', "Set-Location '$root'; dotnet watch run --project src/EasyTutoring.Api"

Write-Host 'API:     http://localhost:5080  (OpenAPI: /openapi/v1.json)'
Write-Host 'Web:     http://localhost:5173  (open this one)'
Write-Host 'Mailpit: http://localhost:8025  (sign-in emails)'
Write-Host 'Phone:   http://<this-pc-ip>:5173 on the same Wi-Fi (allow the Windows Firewall prompt)'
Set-Location web
npm run dev
