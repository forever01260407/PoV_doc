param()
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
$releaseName = 'PaperTrail-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,6)
$releaseRoot = Join-Path $taskRoot 'output/deploy'
$releaseDirectory = Join-Path $releaseRoot $releaseName
New-Item -ItemType Directory -Force -Path $releaseDirectory | Out-Null
dotnet publish "$taskRoot/src/PaperTrail/PaperTrail.csproj" --configuration Release --no-restore --self-contained false -p:UseAppHost=false --output $releaseDirectory
if ($LASTEXITCODE -ne 0) { throw 'Release publish failed. Run scripts/setup.ps1 if packages are missing.' }
$unwantedFiles = @(Get-ChildItem -LiteralPath $releaseDirectory -File -Recurse | Where-Object {
    $_.FullName -match '[\\/]App_Data[\\/]' -or $_.Name -match '\.db(-shm|-wal)?$' -or $_.Name -eq 'demo-login.txt'
})
if ($unwantedFiles.Count -gt 0) { throw 'Publish contains local data. No deployment archive was created.' }
Copy-Item -LiteralPath "$taskRoot/docs/NET部署說明.md" -Destination (Join-Path $releaseDirectory 'DEPLOYMENT.md')
$archive = Join-Path $releaseRoot ($releaseName + '.zip')
Compress-Archive -Path (Join-Path $releaseDirectory '*') -DestinationPath $archive
Write-Output ('PUBLISH_DIRECTORY=' + $releaseDirectory)
Write-Output ('DEPLOYMENT_ARCHIVE=' + $archive)
