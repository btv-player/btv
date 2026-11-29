# Aspetta che GitHub pubblichi il sito dopo un push (usato da publish-release.ps1 e publish-win.ps1).
# A volte la pubblicazione fallisce per un problema temporaneo di GitHub ("No artifacts named github-pages"):
# in quel caso si rilancia da sola, fino a 3 tentativi; alla fine si controlla che version.json indichi la versione attesa.
#   -Expect 1.2.3        versione attesa per TV e Fire TV ("version")
#   -Expect 1.2.3 -Win   versione attesa per Windows ("win.version")
param([Parameter(Mandatory = $true)][string]$Expect, [switch]$Win)
$ErrorActionPreference = 'Stop'
$gh = "C:\Program Files\GitHub CLI\gh.exe"
$repo = 'btv-player/btv'

Write-Host "Aspetto che GitHub aggiorni il sito..." -ForegroundColor Cyan
$commit = (git rev-parse HEAD).Trim()
$runId = $null
for ($i = 0; $i -lt 40 -and -not $runId; $i++) {
  Start-Sleep -Seconds 5
  $runId = & $gh run list --repo $repo --workflow pages.yml --commit $commit --limit 1 --json databaseId --jq '.[0].databaseId'
}
$siteOk = $false
for ($attempt = 1; $attempt -le 3 -and $runId; $attempt++) {
  & $gh run watch $runId --repo $repo --exit-status --interval 10 | Out-Null
  if ($LASTEXITCODE -eq 0) { $siteOk = $true; break }
  if ($attempt -eq 3) { break }
  Write-Host "GitHub non ha pubblicato il sito (tentativo $attempt): riprovo..." -ForegroundColor Yellow
  Start-Sleep -Seconds 20
  $prev = & $gh run list --repo $repo --workflow pages.yml --limit 1 --json databaseId --jq '.[0].databaseId'
  & $gh workflow run pages.yml --repo $repo --ref main | Out-Null
  $runId = $null
  for ($i = 0; $i -lt 40; $i++) {
    Start-Sleep -Seconds 5
    $id = & $gh run list --repo $repo --workflow pages.yml --limit 1 --json databaseId --jq '.[0].databaseId'
    if ($id -and $id -ne $prev) { $runId = $id; break }
  }
}
$online = ''
if ($siteOk) {
  for ($i = 0; $i -lt 12; $i++) {
    try {
      $j = Invoke-RestMethod "https://btv-player.github.io/btv/version.json?x=$([DateTime]::Now.Ticks)" -UseBasicParsing
      if ($Win) { $online = [string]$j.win.version } else { $online = [string]$j.version }
    } catch { $online = '' }
    if ($online -eq $Expect) { break }
    Start-Sleep -Seconds 10
  }
}
if ($online -ne $Expect) {
  throw "Il sito non si e' aggiornato (indica '$online', atteso ${Expect}): le app non lo vedono ancora. Riprova piu' tardi con 'gh workflow run pages.yml --repo $repo'."
}
Write-Host "Sito aggiornato: indica la versione $Expect." -ForegroundColor Green
