param([switch]$Lan, [switch]$OpenBrowser)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$webHost = if ($Lan) { '0.0.0.0' } else { '127.0.0.1' }
dotnet build (Join-Path $root 'EV.Charger.sln') -m:1 -p:NuGetAudit=false -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$processes = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
function Start-DemoService([string]$project, [string]$url) {
    $directory = Join-Path $root $project
    $dll = Join-Path $directory "bin\Debug\net9.0\$project.dll"
    $arguments = @('"{0}"' -f $dll)
    if ($url) { $arguments += @('--urls', $url) }
    $processes.Add((Start-Process -FilePath dotnet -ArgumentList $arguments -WorkingDirectory $directory -WindowStyle Hidden -PassThru))
}
try {
    foreach ($port in 5080, 5081) {
        $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $port)
        try { $listener.Start() } finally { $listener.Stop() }
    }
    Start-DemoService 'Fleet.Api' 'http://127.0.0.1:5081'
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        try {
            Invoke-RestMethod 'http://127.0.0.1:5081/health' -TimeoutSec 1 | Out-Null
            $ready = $true
            break
        } catch { Start-Sleep -Milliseconds 300 }
    }
    if (!$ready) { throw 'Fleet.Api did not start.' }
    Start-DemoService 'Fleet.Web' "http://${webHost}:5080"
    Start-DemoService 'Fleet.Simulator' ''
    if ($OpenBrowser) {
        $webReady = $false
        for ($i = 0; $i -lt 30; $i++) {
            if ($processes | Where-Object HasExited) { throw 'A demo service exited.' }
            try {
                Invoke-WebRequest 'http://localhost:5080/' -UseBasicParsing -TimeoutSec 1 | Out-Null
                $webReady = $true
                break
            } catch { Start-Sleep -Milliseconds 300 }
        }
        if (!$webReady) { throw 'Fleet.Web did not respond at http://localhost:5080.' }
        Start-Process 'http://localhost:5080' -ErrorAction Continue
    }
    Write-Host 'Open http://localhost:5080. Press Ctrl+C to stop.'
    if ($Lan) {
        [System.Net.Dns]::GetHostAddresses([System.Net.Dns]::GetHostName()) |
            Where-Object { $_.AddressFamily -eq 'InterNetwork' } |
            ForEach-Object { Write-Host "Phone on the same network: http://${_}:5080" }
    }
    while ($true) {
        Start-Sleep -Seconds 1
        if ($processes | Where-Object HasExited) { throw 'A demo service exited.' }
    }
} finally {
    foreach ($process in $processes) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id }
    }
}

