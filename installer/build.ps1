# Builds the Windows installer: publishes a self-contained single file, then runs Inno Setup.
#   .\installer\build.ps1
# Output: installer\Output\hakiri-<version>-setup.exe (also copied to dist\)
[CmdletBinding()]
param(
    [string]$Runtime = 'win-x64',
    [string]$InnoSetup = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$staging = Join-Path $PSScriptRoot 'staging'

if (-not (Test-Path $InnoSetup)) { throw "Inno Setup was not found at $InnoSetup." }

if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Force -Path $staging | Out-Null

Write-Host "Publishing the sidecar ($Runtime) ..."
dotnet publish (Join-Path $root 'src/Hakiri.Sidecar/Hakiri.Sidecar.csproj') `
    -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o $staging
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

Write-Host "Compiling the installer ..."
& $InnoSetup (Join-Path $PSScriptRoot 'hakiri.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)." }

$setup = Get-ChildItem (Join-Path $PSScriptRoot 'Output') -Filter '*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) { throw 'No installer was produced.' }

New-Item -ItemType Directory -Force -Path (Join-Path $root 'dist') | Out-Null
Copy-Item $setup.FullName (Join-Path $root 'dist') -Force

Write-Host ""
Write-Host "Installer: $($setup.FullName)"
Write-Host "Size:      $([math]::Round($setup.Length / 1MB, 1)) MB"
Write-Host "SHA256:    $((Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLower())"
