$ErrorActionPreference='Stop'
. "$PSScriptRoot/env.ps1"
dotnet run --project "$taskRoot/src/PaperTrail/PaperTrail.csproj" --no-launch-profile -- --Demo:ResetPasswords=true
if ($LASTEXITCODE -ne 0) { throw '展示帳號密碼重設失敗。' }
Write-Host '所有展示帳號已改為帳號即密碼，不需更改密碼。既有公文與交接紀錄保留。'
