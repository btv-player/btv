# Pubblica SOLO l'app per Windows, separata da TV e Fire TV:
#   powershell -ExecutionPolicy Bypass -File .\tools\publish-win.ps1
#  1. crea dist\BTV-Windows.exe (tools\build-win.ps1) con la versione scritta in www\js\app.js
#  2. la carica nella release fissa "windows" di GitHub (sostituisce la precedente; non diventa la "latest",
#     così il link dell'APK per Downloader resta quello delle release di Fire TV)
#  3. scrive in www\version.json solo la voce "win": le app per Windows vedono "È disponibile un aggiornamento",
#     TV e Fire TV no (guardano solo "version").
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$gh = "C:\Program Files\GitHub CLI\gh.exe"
$repo = 'btv-player/btv'
$tag = 'windows'

Push-Location $root
try {
  $ver = ([regex]::Match((Get-Content www\js\app.js -Raw), "APP_VERSION = '(\d+\.\d+\.\d+)'")).Groups[1].Value
  if (-not $ver) { throw "APP_VERSION non trovata in www\js\app.js" }
  if (git status --porcelain) { throw "Ci sono modifiche non salvate in git: prima salvale (commit) e pubblicale" }
  $cur = Get-Content www\version.json -Raw | ConvertFrom-Json
  if ($cur.win -and $cur.win.version -eq $ver) { throw "BTV $ver per Windows e' gia' pubblicata: aumenta APP_VERSION in www\js\app.js" }

  # Creato in una cartella a parte: dist\BTV-Windows.exe può essere aperto (in uso) mentre si pubblica.
  $pubDir = Join-Path $root 'dist\windows'
  New-Item -ItemType Directory -Force $pubDir | Out-Null
  $exe = Join-Path $pubDir 'BTV-Windows.exe'
  & powershell -ExecutionPolicy Bypass -File tools\build-win.ps1 -Out $exe
  if ($LASTEXITCODE -ne 0) { throw "Creazione dell'exe non riuscita" }
  $sha = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
  $notes = "BTV $ver per Windows: un solo file, non va installato (si apre e basta). Usa il motore di Edge gia' presente in Windows (WebView2). Per togliere BTV e tutti i suoi dati dal PC: Disinstalla-BTV.exe. SHA-256: $sha"

  Write-Host "Carico BTV-Windows.exe su GitHub..." -ForegroundColor Cyan
  cmd /c "`"$gh`" release view $tag --repo $repo >nul 2>&1"
  if ($LASTEXITCODE -eq 0) {
    & $gh release upload $tag $exe (Join-Path $pubDir 'Disinstalla-BTV.exe') --repo $repo --clobber
    if ($LASTEXITCODE -ne 0) { throw "Caricamento dell'exe non riuscito" }
    & $gh release edit $tag --repo $repo --title "BTV per Windows $ver" --notes $notes | Out-Null
  } else {
    & $gh release create $tag $exe (Join-Path $pubDir 'Disinstalla-BTV.exe') --repo $repo --title "BTV per Windows $ver" --notes $notes --latest=false
    if ($LASTEXITCODE -ne 0) { throw "Creazione della release per Windows non riuscita" }
  }

  $data = [ordered]@{}
  foreach ($p in $cur.PSObject.Properties) { if ($p.Name -ne 'win') { $data[$p.Name] = $p.Value } }
  $data.win = [ordered]@{ version = $ver; url = "https://github.com/$repo/releases/download/$tag/BTV-Windows.exe"; sha256 = $sha }
  [IO.File]::WriteAllText((Join-Path $root 'www\version.json'), ($data | ConvertTo-Json -Depth 5) + "`n")
  git add www/version.json
  git commit -q -m "BTV per Windows $ver pubblicata"
  git push -q

  & powershell -ExecutionPolicy Bypass -File tools\wait-pages.ps1 -Expect $ver -Win
  if ($LASTEXITCODE -ne 0) { throw "L'exe e' su GitHub, ma il sito non indica ancora ${ver} per Windows: riprova piu' tardi con 'gh workflow run pages.yml --repo $repo'." }

  Write-Host ""
  Write-Host "Fatto: BTV $ver per Windows pubblicata. Le app per Windows la segnaleranno al prossimo controllo." -ForegroundColor Green
  Write-Host "Link diretto: https://github.com/$repo/releases/download/$tag/BTV-Windows.exe" -ForegroundColor Green
} finally {
  Pop-Location
}
