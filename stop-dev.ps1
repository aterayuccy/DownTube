$ErrorActionPreference = 'Stop'
$processFile = Join-Path $PSScriptRoot '.tools/dev-processes.json'
if (!(Test-Path $processFile)) { Write-Output 'No script-managed processes found.'; return }
$records = @(Get-Content $processFile -Raw | ConvertFrom-Json)
foreach ($record in ($records | Sort-Object { if ($_.name -eq 'mysql') { 1 } else { 0 } })) {
    $process = Get-Process -Id $record.id -ErrorAction SilentlyContinue
    if (!$process) { continue }
    if ([IO.Path]::GetFullPath($process.Path) -ne [IO.Path]::GetFullPath($record.executable) -or
        $process.StartTime.ToUniversalTime().Ticks -ne ([DateTime]$record.started).ToUniversalTime().Ticks) {
        Write-Warning "Skipped reused process ID $($record.id)."
        continue
    }
    if ($record.name -eq 'mysql') {
        $admin = Get-Content (Join-Path $PSScriptRoot '.tools/mysql-admin.json') -Raw | ConvertFrom-Json
        $clientFile = Join-Path $PSScriptRoot '.tools/mysql-shutdown.cnf'
        try {
            "[client]`nuser=root`npassword=$($admin.password)`nhost=127.0.0.1`nport=3307" | Set-Content -LiteralPath $clientFile
            & "$PSScriptRoot/.tools/mysql-8.4.13-winx64/bin/mysqladmin.exe" "--defaults-extra-file=$clientFile" shutdown
            if ($LASTEXITCODE -ne 0) { throw 'MySQL graceful shutdown failed' }
        } finally { if (Test-Path $clientFile) { Remove-Item -LiteralPath $clientFile } }
    } else { Stop-Process -Id $record.id }
    Write-Output "Stopped $($record.name)"
}
Remove-Item -LiteralPath $processFile
