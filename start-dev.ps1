$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$toolsDirectory = Join-Path $projectRoot '.tools'
$dotnetPath = Join-Path $toolsDirectory 'dotnet/dotnet.exe'
$mysqlDirectory = Join-Path $toolsDirectory 'mysql-8.4.13-winx64'
$nodePath = (Get-Command node -ErrorAction Stop).Source
$processFile = Join-Path $toolsDirectory 'dev-processes.json'
if (!(Test-Path "$projectRoot/backend/appsettings.Development.json")) {
    throw 'Local MySQL configuration is missing. Follow README.md or use Docker Compose.'
}
if (!(Test-Path $dotnetPath) -or !(Test-Path "$mysqlDirectory/bin/mysqld.exe")) {
    throw 'Portable .NET or MySQL is missing. Follow README.md for a standard installation.'
}
if (!(Test-Path "$projectRoot/frontend/node_modules/vite/bin/vite.js")) {
    throw 'Run npm ci in frontend first.'
}
$records = @()
if (Test-Path $processFile) { $records = @(Get-Content $processFile -Raw | ConvertFrom-Json) }
function Test-Port([int]$port) {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.Connect('127.0.0.1', $port); return $true } catch { return $false } finally { $client.Dispose() }
}
function Start-LocalService([string]$name, [string]$executable, [string[]]$arguments, [string]$directory, [int]$port) {
    if (Test-Port $port) { Write-Output "$name already listening on $port"; return }
    $process = Start-Process -FilePath $executable -ArgumentList $arguments -WorkingDirectory $directory -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput "$toolsDirectory/$name.stdout.log" -RedirectStandardError "$toolsDirectory/$name.stderr.log"
    $script:records += @{ name=$name; id=$process.Id; executable=$executable; started=$process.StartTime.ToUniversalTime().ToString('O') }
    $script:records | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $processFile
    for ($i=0; $i -lt 60; $i++) {
        if (Test-Port $port) { Write-Output "$name ready on $port"; return }
        if ($process.HasExited) { throw "$name exited. See .tools/$name.stderr.log" }
        Start-Sleep -Milliseconds 500
    }
    throw "$name did not start within 30 seconds. See .tools/$name.stderr.log"
}
Start-LocalService 'mysql' "$mysqlDirectory/bin/mysqld.exe" @('--no-defaults', "--basedir=`"$mysqlDirectory`"", "--datadir=`"$toolsDirectory/mysql-data`"", '--bind-address=127.0.0.1', '--port=3307', '--mysqlx=OFF', '--console') $projectRoot 3307
$env:DOTNET_CLI_HOME = "$toolsDirectory/dotnet-home"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Database__Initialize = 'true'
& $dotnetPath build "$projectRoot/backend/CaptionExtracter.csproj" --no-restore --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw 'Backend build failed' }
Start-LocalService 'api' $dotnetPath @("`"$projectRoot/backend/bin/Debug/net10.0/CaptionExtracter.dll`"", '--urls', 'http://127.0.0.1:5080') "$projectRoot/backend" 5080
Start-LocalService 'frontend' $nodePath @("`"$projectRoot/frontend/node_modules/vite/bin/vite.js`"", '--host', '127.0.0.1', '--port', '5173', '--strictPort') "$projectRoot/frontend" 5173
Write-Output 'Ready: http://127.0.0.1:5173'
Write-Output 'Stop with ./stop-dev.ps1. Logs are in .tools/.'
