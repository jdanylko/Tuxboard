# Usage: pwsh tools/measure.ps1 -ProcessName MyApp -Base https://localhost:5001 -Pages ([ordered]@{ Home='/'; Search='/Search?q=test' })
# Times the pages of the running dev site (cold = first request, then 5 warm ones), and reads the site process's memory before and after.
# Development environment, Debug build, EF command logging on: the numbers show SHAPE (which page does the most work), not production speed.
param(
    [string]$Base = 'https://localhost:5001',
    [Parameter(Mandatory)][string]$ProcessName,
    [Parameter(Mandatory)][System.Collections.Specialized.OrderedDictionary]$Pages
)

$ErrorActionPreference = 'Stop'
[System.Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }

$proc = Get-Process $ProcessName | Select-Object -First 1
function Mem { $proc.Refresh(); [math]::Round($proc.WorkingSet64 / 1MB, 0) }

$ua = 'Mozilla/5.0 (Windows NT 10.0) Chrome/120 measure'

"{0,-14} {1,9} {2,12} {3,10}" -f 'page', 'cold ms', 'warm avg ms', 'bytes'
foreach ($name in $Pages.Keys) {
    $url = $Base + $Pages[$name]
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-WebRequest -Uri $url -UserAgent $ua -SkipCertificateCheck -UseBasicParsing
    $cold = $sw.ElapsedMilliseconds
    $times = 1..5 | ForEach-Object { $sw.Restart(); [void](Invoke-WebRequest -Uri $url -UserAgent $ua -SkipCertificateCheck -UseBasicParsing); $sw.ElapsedMilliseconds }
    "{0,-14} {1,9} {2,12:N0} {3,10:N0}" -f $name, $cold, ($times | Measure-Object -Average).Average, $r.RawContentLength
}

$before = Mem
1..40 | ForEach-Object { [void](Invoke-WebRequest -Uri "$Base/" -UserAgent $ua -SkipCertificateCheck -UseBasicParsing) }
"working set: {0} MB before 40 more home-page requests, {1} MB after" -f $before, (Mem)
