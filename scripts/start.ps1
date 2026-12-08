param([int]$Port = 5080, [switch]$Development)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
if (-not (Test-Path "$env:DOTNET_ROOT/dotnet.exe")) { throw '缺少 .NET SDK，請先執行 scripts/setup.ps1。' }
$env:ASPNETCORE_ENVIRONMENT = if ($Development) { 'Development' } else { 'Production' }
dotnet run --project "$taskRoot/src/PaperTrail/PaperTrail.csproj" --no-restore --no-launch-profile --urls "http://127.0.0.1:$Port"
