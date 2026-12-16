# What one request costs the database: SQL statements run, rows they returned, and logical page reads (SQL Server's query statistics, as a delta around the request).
# Usage: pwsh tools/dbcost.ps1 -Database MyAppDb -Pages ([ordered]@{ Home='/'; Search='/Search?q=test' })
param(
    [string]$Base = 'https://localhost:5001',
    [Parameter(Mandatory)][string]$Database,
    [string]$SqlServer = 'localhost',
    [Parameter(Mandatory)][System.Collections.Specialized.OrderedDictionary]$Pages
)

$ErrorActionPreference = 'Stop'
[System.Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
$ua = 'Mozilla/5.0 (Windows NT 10.0) Chrome/120 dbcost'

$query = @"
SET NOCOUNT ON;
SELECT CAST(ISNULL(SUM(qs.execution_count),0) AS BIGINT), CAST(ISNULL(SUM(qs.total_rows),0) AS BIGINT), CAST(ISNULL(SUM(qs.total_logical_reads),0) AS BIGINT)
FROM sys.dm_exec_query_stats qs
CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) t
CROSS APPLY sys.dm_exec_plan_attributes(qs.plan_handle) pa
WHERE pa.attribute = 'dbid' AND CAST(pa.value AS INT) = DB_ID() AND t.text NOT LIKE '%dm_exec_query_stats%' AND t.text NOT LIKE '%dm_exec_plan_attributes%';
"@

function Snapshot {
    $line = sqlcmd -S $SqlServer -d $Database -E -C -h -1 -W -s ',' -Q $query | Where-Object { $_ -match '^\d' } | Select-Object -First 1
    $p = $line.Split(',')
    [pscustomobject]@{ Statements = [long]$p[0]; Rows = [long]$p[1]; Reads = [long]$p[2] }
}

# warm the plans first, so a statement's first compile is not counted
foreach ($url in $Pages.Values) { [void](Invoke-WebRequest -Uri ($Base + $url) -UserAgent $ua -SkipCertificateCheck -UseBasicParsing) }

"{0,-14} {1,11} {2,12} {3,14}" -f 'page', 'statements', 'rows read', 'logical reads'
foreach ($name in $Pages.Keys) {
    $a = Snapshot
    [void](Invoke-WebRequest -Uri ($Base + $Pages[$name]) -UserAgent $ua -SkipCertificateCheck -UseBasicParsing)
    $b = Snapshot
    "{0,-14} {1,11:N0} {2,12:N0} {3,14:N0}" -f $name, ($b.Statements - $a.Statements), ($b.Rows - $a.Rows), ($b.Reads - $a.Reads)
}
