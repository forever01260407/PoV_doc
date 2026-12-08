$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
dotnet test "$taskRoot/PaperTrail.sln" --no-restore --logger 'console;verbosity=normal'
if ($LASTEXITCODE -ne 0) { throw '驗證未通過。' }
