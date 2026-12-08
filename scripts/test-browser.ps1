$ErrorActionPreference='Stop'
. "$PSScriptRoot/env.ps1"
$qaDirectory=Join-Path $taskRoot ('tmp/qa-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $qaDirectory | Out-Null
$qaBuild=Join-Path $qaDirectory 'build'
dotnet build "$taskRoot/src/PaperTrail/PaperTrail.csproj" --no-restore --output $qaBuild
if ($LASTEXITCODE -ne 0) { throw '瀏覽器測試版建置失敗。' }
$env:ConnectionStrings__PaperTrail="Data Source=$qaDirectory/ui-qa.db;Pooling=False"
$env:Demo__CredentialsDirectory=Join-Path $qaDirectory 'ui-credentials'
$env:ASPNETCORE_ENVIRONMENT='Production'
$env:PAPERTRAIL_QA_DIR=$qaDirectory
$bundledModules='C:\Users\acer\.cache\codex-runtimes\codex-primary-runtime\dependencies\node\node_modules'
if (Test-Path -LiteralPath $bundledModules) { $env:NODE_PATH=$bundledModules }
$arguments=@(('"{0}"' -f (Join-Path $qaBuild 'PaperTrail.dll')),'--urls','http://127.0.0.1:5081','--contentRoot',('"{0}"' -f (Join-Path $taskRoot 'src/PaperTrail')))
$qaProcess=Start-Process -FilePath "$env:DOTNET_ROOT/dotnet.exe" -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $qaDirectory 'server.log') -RedirectStandardError (Join-Path $qaDirectory 'server-error.log')
try {
    $ready=$false
    for($attempt=0;$attempt -lt 40;$attempt++) {
        if ($qaProcess.HasExited) { throw '測試服務啟動失敗，請查看 tmp/qa-*/server-error.log。' }
        try { Invoke-WebRequest -Uri 'http://127.0.0.1:5081/Account/Login' -TimeoutSec 2 | Out-Null; $ready=$true; break } catch { Start-Sleep -Milliseconds 500 }
    }
    if (-not $ready) { throw '測試服務未就緒。' }
    node "$PSScriptRoot/browser-qa.cjs"
    if ($LASTEXITCODE -ne 0) { throw '瀏覽器測試未通過。' }
} finally {
    if (-not $qaProcess.HasExited) { Stop-Process -Id $qaProcess.Id }
    Remove-Item Env:ConnectionStrings__PaperTrail,Env:Demo__CredentialsDirectory,Env:PAPERTRAIL_QA_DIR -ErrorAction SilentlyContinue
}
