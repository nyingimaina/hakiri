# Installs the `hakiri` sidecar and puts it on the user PATH.
#
#   .\install\install.ps1
#   .\install\install.ps1 -Prefix D:\tools\hakiri
#   .\install\install.ps1 -Binary .\dist\hakiri.exe
#
# A self-contained single file is published for this machine's architecture, copied to
# <Prefix>\bin, and <Prefix>\bin is added to the user PATH (new terminals pick it up).
[CmdletBinding()]
param(
    [string]$Prefix = (Join-Path $env:LOCALAPPDATA 'Hakiri'),
    [string]$Runtime = '',
    [string]$Binary = '',
    [switch]$NoPath,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$binDir = Join-Path $Prefix 'bin'
$hakiri = Join-Path $binDir 'hakiri.exe'

if (-not $Runtime) {
    $arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    $Runtime = "win-$arch"
}

New-Item -ItemType Directory -Force -Path $binDir | Out-Null

if ($Binary) {
    Copy-Item -LiteralPath $Binary -Destination $hakiri -Force
}
elseif (-not $SkipPublish) {
    $out = Join-Path $Prefix 'publish'
    $project = Join-Path $root 'src/Hakiri.Sidecar/Hakiri.Sidecar.csproj'
    Write-Host "Publishing $Runtime to $out ..."
    dotnet publish $project -c Release -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
    Copy-Item -LiteralPath (Join-Path $out 'hakiri.exe') -Destination $hakiri -Force
}

if (-not (Test-Path $hakiri)) { throw "No hakiri.exe at $hakiri. Publish it or pass -Binary." }

if (-not $NoPath) {
    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $parts = @($userPath -split ';' | Where-Object { $_ })
    if ($parts -notcontains $binDir) {
        [Environment]::SetEnvironmentVariable('Path', (($parts + $binDir) -join ';'), 'User')
        Write-Host "Added $binDir to your user PATH."
    }
    if (($env:Path -split ';') -notcontains $binDir) { $env:Path = "$env:Path;$binDir" }
}

$version = & $hakiri --version
if ($LASTEXITCODE -ne 0) { throw "The installed binary did not answer --version." }

Write-Host ""
Write-Host "Installed $version"
Write-Host "Binary: $hakiri"
Write-Host "Open a new terminal and run: hakiri --help"
