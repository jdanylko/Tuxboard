# What a static file costs to serve: the bytes sent, the time, and the server's own CPU time, for the static files you list.
# Usage: pwsh tools/static-files.ps1 -Base https://localhost:5001 -Files '/css/site.min.css','/js/site.min.js'
# The server must be running (dotnet run, or the preview). It asks for each file with Accept-Encoding: br, then gzip, N times, and reads the server process's CPU time before and after.
param(
    [string]$Base = 'https://localhost:5001',
    [int]$Times = 100,
    [Parameter(Mandatory)][string[]]$Files
)

$ErrorActionPreference = 'Stop'
$handler = [System.Net.Http.HttpClientHandler]::new()
# This script only talks to a development server on this machine (its self-signed certificate is not trusted).
$handler.ServerCertificateCustomValidationCallback = [System.Net.Http.HttpClientHandler]::DangerousAcceptAnyServerCertificateValidator
$handler.AutomaticDecompression = [System.Net.DecompressionMethods]::None
$client = [System.Net.Http.HttpClient]::new($handler)

$port = ([uri]$Base).Port
$owner = Get-NetTCPConnection -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -First 1
$server = if ($owner) { Get-Process -Id $owner.OwningProcess } else { $null }
if (-not $server) { throw "No process is listening for $Base" }

function Ask([string]$path, [string]$encoding) {
    $request = [System.Net.Http.HttpRequestMessage]::new('GET', $Base + $path)
    $request.Headers.TryAddWithoutValidation('Accept-Encoding', $encoding) | Out-Null
    $response = $client.SendAsync($request).GetAwaiter().GetResult()
    $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    [pscustomobject]@{
        Status   = [int]$response.StatusCode
        Encoding = ($response.Content.Headers.ContentEncoding -join ',')
        Bytes    = $bytes.Length
        Type     = "$($response.Content.Headers.ContentType)"
        Cache    = "$($response.Headers.CacheControl)"
    }
}

"{0,-52} {1,-5} {2,9} {3,9} {4,9} {5,10}  {6}" -f 'file', 'asks', 'sent B', 'ms/each', 'cpu ms/ea', 'encoding', 'content-type'
foreach ($file in $Files) {
    foreach ($encoding in 'br', 'gzip') {
        $first = Ask $file $encoding
        if ($first.Status -ne 200) { "{0,-52} {1,-5} status {2}" -f $file, $encoding, $first.Status; continue }

        $cpuBefore = $server.TotalProcessorTime.TotalMilliseconds
        $server.Refresh()
        $cpuBefore = $server.TotalProcessorTime.TotalMilliseconds
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        for ($i = 0; $i -lt $Times; $i++) { [void](Ask $file $encoding) }
        $clock.Stop()
        $server.Refresh()
        $cpu = ($server.TotalProcessorTime.TotalMilliseconds - $cpuBefore) / $Times

        "{0,-52} {1,-5} {2,9:N0} {3,9:N2} {4,9:N2} {5,10}  {6}" -f $file, $encoding, $first.Bytes, ($clock.Elapsed.TotalMilliseconds / $Times), $cpu, $first.Encoding, $first.Type
    }
}
