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

function Get-DemoPort([int]$preferred, [System.Net.IPAddress]$address, [int]$reserved = 0) {
    foreach ($port in $preferred, 0) {
        do {
            $listener = [System.Net.Sockets.TcpListener]::new($address, $port)
            try {
                $listener.Start()
                $actualPort = $listener.LocalEndpoint.Port
                if ($actualPort -ne $reserved) { return $actualPort }
            } catch [System.Net.Sockets.SocketException] {
                if ($port -eq 0) { throw }
                break
            } finally {
                $listener.Stop()
            }
        } while ($port -eq 0)
    }
}

$originalApi = $env:FleetApi
$apiPort = Get-DemoPort 5081 ([System.Net.IPAddress]::Loopback)
$webAddress = if ($Lan) { [System.Net.IPAddress]::Any } else { [System.Net.IPAddress]::Loopback }
$webPort = Get-DemoPort 5080 $webAddress $apiPort
$apiUrl = "http://127.0.0.1:$apiPort"
$webUrl = "http://localhost:$webPort"
try {
    $env:FleetApi = $apiUrl
    $api = Start-DemoService 'Fleet.Api' $apiUrl
    Wait-DemoService $api 'Fleet.Api' "$apiUrl/health"
    $web = Start-DemoService 'Fleet.Web' "http://${webHost}:$webPort"
    $null = Start-DemoService 'Fleet.Simulator' ''
    Wait-DemoService $web 'Fleet.Web' "http://127.0.0.1:$webPort/"
    Write-Host "API: $apiUrl"
    Write-Host "Web: $webUrl. Press Ctrl+C to stop."
    if ($OpenBrowser) {
        try {
            Start-Process $webUrl -ErrorAction Stop
        } catch {
            # Some Windows sessions cannot launch the registered URL handler.
            $opened = $false
            $browserPaths = @(
                "${env:ProgramFiles}\Google\Chrome\Application\chrome.exe"
                "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
            )
            foreach ($browserPath in $browserPaths) {
                if (Test-Path -LiteralPath $browserPath) {
                    try {
                        Start-Process -FilePath $browserPath -ArgumentList $webUrl -ErrorAction Stop
                        $opened = $true
                        break
                    } catch { }
                }
            }
            if (!$opened) { Write-Warning "Windows could not open a browser. Open $webUrl manually." }
        }
    }
    if ($Lan) {
        [System.Net.Dns]::GetHostAddresses([System.Net.Dns]::GetHostName()) |
            Where-Object { $_.AddressFamily -eq 'InterNetwork' } |
            ForEach-Object { Write-Host "Phone on the same network: http://${_}:$webPort" }
    }
    while ($true) {
        Start-Sleep -Seconds 1
        if ($processes | Where-Object HasExited) { throw 'A demo service exited.' }
    }
} finally {
    $env:FleetApi = $originalApi
    foreach ($process in $processes) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id }
    }
}
