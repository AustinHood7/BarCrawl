# Run after BarCrawl / Test / Build Four Player Check. Only uses loopback.
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path "$PSScriptRoot/../Logs/SpawnCheck").Path
$exe = Join-Path $folder 'Check.exe'
$run = Join-Path $folder (Get-Date -Format 'yyyyMMdd-HHmmss')
New-Item -ItemType Directory -Path $run | Out-Null
Write-Output "Logs in $run"
$processes = @()
foreach ($i in 0..3) {
    $role = if ($i -eq 0) {'-spawnHost'} else {'-spawnClient'}
    $log = Join-Path $run "peer$i.log"
    $processes += Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -WorkingDirectory $folder -ArgumentList "-batchmode -nographics -job-worker-count 3 -logFile `"$log`" $role"
    if ($i -eq 0) {
        $deadline = (Get-Date).AddSeconds(50)
        while (!(Test-Path $log) -or !(Select-String -Path $log -Pattern 'SpawnCheck started=True' -Quiet)) {
            if ($processes[0].HasExited -or (Get-Date) -gt $deadline) { throw "Host failed, inspect $log" }
            Start-Sleep -Milliseconds 500
        }
    }
    Start-Sleep -Seconds 2
}
foreach ($process in $processes) {
    if (!$process.WaitForExit(165000)) { throw "Timed out, inspect $run" }
}
$failed = $false
foreach ($i in 0..3) {
    $log = Join-Path $run "peer$i.log"
    $rounds = @(Select-String -Path $log -Pattern 'SpawnCheck round=' | ForEach-Object Line)
    $rounds
    if ($processes[$i].ExitCode -ne 0 -or $rounds.Count -ne 4 -or !(Select-String -Path $log -Pattern 'SpawnCheck PASS' -Quiet)) { $failed = $true }
}
if ($failed) { throw "Spawn check failed, inspect $run" }
