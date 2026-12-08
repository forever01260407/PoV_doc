$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
if (-not (Test-Path "$env:DOTNET_ROOT/dotnet.exe")) {
    New-Item -ItemType Directory -Force -Path "$taskRoot/.tools" | Out-Null
    Invoke-WebRequest -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile "$taskRoot/.tools/dotnet-install.ps1"
    & "$taskRoot/.tools/dotnet-install.ps1" -Channel '10.0' -InstallDir $env:DOTNET_ROOT -NoPath
}
dotnet restore "$taskRoot/PaperTrail.sln"
if ($LASTEXITCODE -ne 0) { throw '套件還原失敗。' }
