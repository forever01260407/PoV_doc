param([int]$Port=5080)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$tunnelBinary=Join-Path $taskRoot '.tools/cloudflared.exe'
if (-not (Test-Path -LiteralPath $tunnelBinary)) {
    New-Item -ItemType Directory -Force -Path (Join-Path $taskRoot '.tools') | Out-Null
    Invoke-WebRequest -Uri 'https://github.com/cloudflare/cloudflared/releases/download/2026.11.2/cloudflared-windows-amd64.exe' -OutFile $tunnelBinary
    $expectedHash='555B46C85582461D189CAC30D14AD05480D612613801BE9F110B8CE08C5B2113'
    if ((Get-FileHash -LiteralPath $tunnelBinary -Algorithm SHA256).Hash -ne $expectedHash) { throw 'Tunnel 檔案驗證失敗，請重新下載。' }
}
Invoke-WebRequest -Uri "http://127.0.0.1:$Port/Account/Login" -UseBasicParsing | Out-Null
Write-Host '請將稍後出現的 https://....trycloudflare.com 網址在兩支手機上開啟。'
Write-Host '電腦、網站與此視窗須保持開啟。關閉後網址即失效，重開會換網址。'
& $tunnelBinary tunnel --no-autoupdate --protocol http2 --url "http://127.0.0.1:$Port"
