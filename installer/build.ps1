# Builds dist\PadMorph.exe and dist\PadMorph-Setup-<version>.exe.
# Downloads the official, signed driver installers from Nefarius' GitHub releases into installer\redist
# (they are not stored in the repo) and refuses to continue if a signature is not valid.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$redist = Join-Path $PSScriptRoot 'redist'
New-Item -ItemType Directory -Force $redist | Out-Null

$drivers = [ordered]@{
    'ViGEmBus_1.22.0_x64_x86_arm64.exe' = 'https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe'
    'HidHide_1.5.230_x64.exe'           = 'https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe'
}
foreach ($name in $drivers.Keys) {
    $file = Join-Path $redist $name
    if (-not (Test-Path $file)) { Invoke-WebRequest $drivers[$name] -OutFile $file -UseBasicParsing }
    $sig = Get-AuthenticodeSignature $file
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Nefarius Software Solutions') {
        throw "Invalid signature on $name"
    }
    Write-Host "OK  $name (signed by Nefarius)"
}

dotnet publish (Join-Path $root 'src\PadMorph') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o (Join-Path $root 'dist')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is missing (winget install JRSoftware.InnoSetup)' }
& $iscc (Join-Path $PSScriptRoot 'PadMorph.iss')
if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
