# Crea BTV per Windows: dist\BTV-Windows.exe (un solo file di pochi MB, nessuna installazione)
#   powershell -ExecutionPolicy Bypass -File .\tools\build-win.ps1
# L'exe (desktop\BTV.cs) usa il motore di Edge già presente in Windows (WebView2) e contiene la cartella www
# (la stessa app delle TV) e le librerie WebView2 di Microsoft. Si compila con il compilatore C# incluso in Windows.
#   -Out <file.exe>   per crearlo altrove (es. mentre BTV-Windows.exe è aperto)
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$desk = Join-Path $root 'desktop'
$obj = Join-Path $desk 'obj'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
# Libreria WebView2 di Microsoft (nuget.org), versione fissa e impronta controllata
$wvVer = '1.0.4314.35'
$wvSha = '90778deb1b77e36292828b4b5833c9255c27533f40e0ddd55891ae718944edc4'
$pkg = Join-Path $desk "lib\webview2-$wvVer"

if (-not (Test-Path $csc)) { throw "Compilatore C# di Windows non trovato ($csc)" }
if (-not (Test-Path (Join-Path $root 'www\vendor\hls.min.js'))) { throw "Manca www\vendor: esegui prima 'npm install' nella cartella del progetto" }

if (-not (Test-Path (Join-Path $pkg 'lib\net462\Microsoft.Web.WebView2.Core.dll'))) {
  Write-Host "Prima volta: scarico la libreria WebView2 di Microsoft ($wvVer)..." -ForegroundColor Cyan
  New-Item -ItemType Directory -Force (Join-Path $desk 'lib') | Out-Null
  $zip = Join-Path $desk "lib\webview2-$wvVer.zip"
  Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$wvVer/microsoft.web.webview2.$wvVer.nupkg" -OutFile $zip -UseBasicParsing
  if ((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower() -ne $wvSha) { Remove-Item $zip; throw "Impronta della libreria WebView2 non corrispondente: scaricamento annullato" }
  Expand-Archive $zip $pkg -Force
  Remove-Item $zip
}
$core = Join-Path $pkg 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $pkg 'lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$loader = Join-Path $pkg 'runtimes\win-x64\native\WebView2Loader.dll'
foreach ($f in @($core, $forms, $loader)) {
  $s = Get-AuthenticodeSignature $f
  if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "Firma Microsoft non valida su $f" }
}

if (Test-Path $obj) { Remove-Item -Recurse -Force $obj }
New-Item -ItemType Directory -Force $obj | Out-Null

# Versione (la stessa dell'app) e cartella dell'app compressa
$ver = ([regex]::Match((Get-Content (Join-Path $root 'www\js\app.js') -Raw), "APP_VERSION = '(\d+\.\d+\.\d+)'")).Groups[1].Value
if (-not $ver) { throw "APP_VERSION non trovata" }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$wwwZip = Join-Path $obj 'www.zip'
[IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'www'), $wwwZip, [IO.Compression.CompressionLevel]::Optimal, $false)
$id = $ver + '-' + (Get-FileHash $wwwZip -Algorithm SHA256).Hash.Substring(0, 8).ToLower()
[IO.File]::WriteAllText((Join-Path $obj 'BuildInfo.cs'),
  "static class BuildInfo { public const string Version = `"$ver`"; public const string Id = `"$id`"; public const string WebView2 = `"$wvVer`"; }`n")

# Icona: PNG 256x256 dentro un file .ico
Add-Type -AssemblyName System.Drawing
$src = [Drawing.Image]::FromFile((Join-Path $root 'assets\icon-512.png'))
$bmp = New-Object Drawing.Bitmap 256, 256
$g = [Drawing.Graphics]::FromImage($bmp)
$g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($src, 0, 0, 256, 256)
$g.Dispose(); $src.Dispose()
$ms = New-Object IO.MemoryStream
$bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
$png = $ms.ToArray()
$ico = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $ico
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]1)
$w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0)
$w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$png.Length); $w.Write([UInt32]22)
$w.Write($png); $w.Flush()
[IO.File]::WriteAllBytes((Join-Path $obj 'btv.ico'), $ico.ToArray())

New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
$out = if ($Out) { $Out } else { Join-Path $root 'dist\BTV-Windows.exe' }
Write-Host "Compilo BTV $ver per Windows..." -ForegroundColor Cyan
& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$out" "/win32icon:$(Join-Path $obj 'btv.ico')" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.Security.dll `
  "/reference:$core" "/reference:$forms" `
  "/resource:$wwwZip,www.zip" "/resource:$core,Microsoft.Web.WebView2.Core.dll" "/resource:$forms,Microsoft.Web.WebView2.WinForms.dll" `
  "/resource:$loader,WebView2Loader.native" `
  (Join-Path $desk 'BTV.cs') (Join-Path $obj 'BuildInfo.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilazione non riuscita" }
# Disinstallazione (cancella programma e dati), accanto all'exe
$un = Join-Path (Split-Path $out -Parent) 'Disinstalla-BTV.exe'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /utf8output "/out:$un" "/win32icon:$(Join-Path $obj 'btv.ico')" `
  /reference:System.Windows.Forms.dll (Join-Path $desk 'Uninstall.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilazione della disinstallazione non riuscita" }
$mb = [math]::Round((Get-Item $out).Length / 1MB, 1)
Write-Host "Pronto: $out ($mb MB, versione $ver)" -ForegroundColor Green
