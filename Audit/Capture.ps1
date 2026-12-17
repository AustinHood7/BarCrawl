# Run from Windows PowerShell or pwsh with BarCrawl open in Unity in Edit Mode.
param([switch]$Existing)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $report = 'Logs/CityPreview.txt'
    $trigger = 'Temp/BarCrawl.run'
    if (!$Existing) {
        if (!(Test-Path Temp/UnityLockfile)) { throw 'Open BarCrawl in Unity first.' }
        $start = [DateTime]::UtcNow
        New-Item -ItemType File -Path $trigger -Value 'BarCrawl/City/Preview Cities' | Out-Null
        do {
            Start-Sleep -Milliseconds 500
            if ([DateTime]::UtcNow -gt $start.AddSeconds(90)) { throw 'No fresh report. Check Unity Console and Temp/BarCrawl.run before retrying.' }
        } until ((Test-Path $report) -and (Get-Item $report).LastWriteTimeUtc -ge $start -and !(Test-Path $trigger))
    }
    if (Select-String -Path $report -Pattern 'FAILED:' -Quiet) { throw 'Read Logs/CityPreview.txt for preview errors.' }
    $cities = @('brooklyn','midtown','thevillage')
    $views = @('street','bar','meeting')
    $dir = "Audit/$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
    New-Item -ItemType Directory $dir | Out-Null
    Copy-Item $report $dir
    Add-Type -AssemblyName System.Drawing
    $sheet = [Drawing.Bitmap]::new(1440,810)
    $graphics = [Drawing.Graphics]::FromImage($sheet)
    try {
        foreach ($city in $cities) {
            if (!(Select-String -Path $report -Pattern ("City '" + $city.Replace("thevillage","The Village") + "'") -Quiet)) { throw "Missing $city" }
            foreach ($view in $views + @('menu','top','aerial','windows','up')) {
                $file = Get-Item "Logs/city_${city}_$view.png"
                if (!$Existing -and $file.LastWriteTimeUtc -lt $start) { throw "Stale $file" }
                Copy-Item $file.FullName $dir
                if ($view -in $views) {
                    $img = [Drawing.Image]::FromFile($file.FullName)
                    try { $graphics.DrawImage($img,480*$views.IndexOf($view),270*$cities.IndexOf($city),480,270) }
                    finally { $img.Dispose() }
                }
            }
        }
        $sheet.Save("$pwd/$dir/views.jpg",[Drawing.Imaging.ImageFormat]::Jpeg)
    } finally { $graphics.Dispose(); $sheet.Dispose() }
    git rev-parse HEAD | Set-Content "$dir/revision.txt"
    git status --short -- Assets ArtSource Packages ProjectSettings | Add-Content "$dir/revision.txt"
    Get-ChildItem Assets,Packages,ProjectSettings,ArtSource -Recurse -File | Get-FileHash | ForEach-Object { "$($_.Hash)  $($_.Path.Substring($pwd.Path.Length+1))" } | Set-Content "$dir/inputs.sha256"
    Write-Output "$dir/views.jpg"
} finally { Pop-Location }

