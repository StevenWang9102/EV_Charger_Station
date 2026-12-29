param([switch]$Lan, [switch]$OpenBrowser)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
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
    $log = Join-Path $directory "bin\Debug\net9.0\demo"
    $process = Start-Process -FilePath dotnet -ArgumentList $arguments -WorkingDirectory $directory -WindowStyle Hidden -RedirectStandardOutput "$log.stdout.log" -RedirectStandardError "$log.stderr.log" -PassThru
    $processes.Add($process)
    return $process
}
function Wait-DemoService([System.Diagnostics.Process]$process, [string]$project, [string]$url) {
    $log = Join-Path $root "$project/bin/Debug/net9.0/demo"
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.UseProxy = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(1)
    try {
        for ($i = 0; $i -lt 30; $i++) {
            if ($process.HasExited) {
                $detail = Get-Content -LiteralPath "$log.stderr.log" -TotalCount 8
                throw "$project exited with code $($process.ExitCode). See $log.stderr.log. $detail"
            }
            try {
                $response = $client.GetAsync($url).GetAwaiter().GetResult()
                try { if ($response.IsSuccessStatusCode) { return } }
                finally { $response.Dispose() }
            } catch { }
            Start-Sleep -Milliseconds 300
        }
        throw "$project did not respond at $url. See $log.stdout.log and $log.stderr.log."
    } finally {
        $client.Dispose()
    }
}

try {
    foreach ($port in 5080, 5081) {
        $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $port)
        try { $listener.Start() }
        catch { throw "Cannot bind demo port ${port}. Stop the process using it and retry. $($_.Exception.Message)" }
        finally { $listener.Stop() }
    }
    $api = Start-DemoService 'Fleet.Api' 'http://127.0.0.1:5081'
    Wait-DemoService $api 'Fleet.Api' 'http://127.0.0.1:5081/health'
    $web = Start-DemoService 'Fleet.Web' "http://${webHost}:5080"
    Wait-DemoService $web 'Fleet.Web' 'http://127.0.0.1:5080/'
    $null = Start-DemoService 'Fleet.Simulator' ''
    if ($OpenBrowser) {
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
