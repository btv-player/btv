# Crea BTV per Windows (un solo file, nessuna installazione): dist\BTV-Windows.exe
#   powershell -ExecutionPolicy Bypass -File .\tools\build-win.ps1
# Copia la cartella www (la stessa app delle TV) dentro desktop\ e la impacchetta con Electron (desktop\main.js).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$desk = Join-Path $root 'desktop'

Push-Location $desk
try {
  if (-not (Test-Path (Join-Path $root 'www\vendor\hls.min.js'))) { throw "Manca www\vendor: esegui prima 'npm install' nella cartella del progetto" }
  if (Test-Path www) { Remove-Item -Recurse -Force www }
  Copy-Item -Recurse (Join-Path $root 'www') www
  Copy-Item -Force (Join-Path $root 'assets\icon-512.png') icon.png
  if (-not (Test-Path node_modules\electron-builder)) {
    Write-Host "Prima volta: scarico Electron (qualche minuto)..." -ForegroundColor Cyan
    npm install --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "Installazione di Electron non riuscita" }
  }
  if (Test-Path out) { Remove-Item -Recurse -Force out }
  Write-Host "Creo BTV-Windows.exe..." -ForegroundColor Cyan
  npx electron-builder --win portable --x64 --publish never
  if ($LASTEXITCODE -ne 0) { throw "Creazione dell'exe non riuscita" }
  New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
  Copy-Item -Force out\BTV-Windows.exe (Join-Path $root 'dist\BTV-Windows.exe')
  $mb = [math]::Round((Get-Item (Join-Path $root 'dist\BTV-Windows.exe')).Length / 1MB, 1)
  Write-Host "Pronto: dist\BTV-Windows.exe ($mb MB)" -ForegroundColor Green
} finally {
  Pop-Location
}
