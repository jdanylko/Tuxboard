#!/bin/bash
# Counts, in the repository's tracked production C# and Razor files (tests and build output excluded), the patterns ENG-STD-PERF-001's rules are about.
# A COUNT IS A LEAD, NOT A FINDING: read the code at each hit. Run from anywhere inside the repository: bash tools/scan.sh [extra-excluded-pathspec ...]
cd "$(git rev-parse --show-toplevel)" || exit 1

# Extra git pathspecs to exclude can be passed as arguments, e.g.: bash tools/scan.sh ':!MyApp.Database/**' ':!samples/**'
EXTRA=()
for x in "$@"; do EXTRA+=("$x"); done
CS=(-- '*.cs' ':!*Tests*/**' ':!templates/**' ':!**/Migrations/**' "${EXTRA[@]}")
CSHTML=(-- '*.cshtml' ':!*Tests*/**' ':!templates/**' "${EXTRA[@]}")

count() { # label, pattern, pathspec...
    local label="$1" pattern="$2"; shift 2
    local total files
    total=$(git grep -hEc "$pattern" "$@" 2>/dev/null | awk '{s+=$1} END {print s+0}')
    files=$(git grep -lE "$pattern" "$@" 2>/dev/null | wc -l)
    printf '%-58s %6s hits in %3s files\n' "$label" "$total" "$files"
}

top() { # pattern, how many, pathspec...
    local pattern="$1" n="$2"; shift 2
    git grep -cE "$pattern" "$@" 2>/dev/null | sort -t: -k2 -nr | head -"$n" | sed 's/^/      /'
}

echo "== ASYNC"
count 'ASYNC-001  .Result / .Wait( / GetResult( / WaitAll(' '\.Result\b|\.Wait\(|\.GetAwaiter\(\)\.GetResult\(\)|WaitAll\(' "${CS[@]}"
top '\.Result\b|\.Wait\(|\.GetAwaiter\(\)\.GetResult\(\)|WaitAll\(' 8 "${CS[@]}"
count 'ASYNC-003  async void' 'async void' "${CS[@]}"
count 'ASYNC-004  Task.Run' 'Task\.Run\(' "${CS[@]}"
count 'ASYNC-002  methods taking a CancellationToken' 'CancellationToken' "${CS[@]}"
count '           async methods (approx.)' '\basync (Task|ValueTask)' "${CS[@]}"

echo "== DATA"
count 'DATA-001  AsNoTracking' 'AsNoTracking' "${CS[@]}"
count '          ToListAsync / ToList' '\.ToListAsync\(|\.ToList\(\)' "${CS[@]}"
count 'DATA-004  Take( (a bound)' '\.Take\(' "${CS[@]}"
count 'DATA-005  Skip( (offset paging)' '\.Skip\(' "${CS[@]}"
count 'DATA-006  Include / ThenInclude' '\.Include\(|\.ThenInclude\(' "${CS[@]}"
count '          AsSplitQuery' 'AsSplitQuery' "${CS[@]}"
count 'DATA-007  AddDbContext / Pool / Factory' 'AddDbContext\(|AddDbContextPool|AddDbContextFactory|AddScoped<I?[A-Za-z]*Context' "${CS[@]}"
count 'DATA-008  ExecuteUpdate / ExecuteDelete' 'ExecuteUpdate|ExecuteDelete' "${CS[@]}"
count '          UseQueryTrackingBehavior' 'UseQueryTrackingBehavior' "${CS[@]}"

echo "== CACHE"
count 'CACHE      IMemoryCache / AddMemoryCache' 'IMemoryCache|AddMemoryCache' "${CS[@]}"
count '           OutputCache / ResponseCache / HybridCache' 'OutputCache|ResponseCache|HybridCache|IDistributedCache' "${CS[@]}"
count '           ResponseCache attribute in Razor' 'ResponseCache|OutputCache' "${CSHTML[@]}"

echo "== RAZOR"
count 'RAZOR-001  runtime compilation' 'RuntimeCompilation' "${CS[@]}"
count 'RAZOR-002  @inject of a context / data type in a view' '@inject .*(Context|Service|Repository)' "${CSHTML[@]}"
count 'RAZOR-005  Html.Partial / PartialAsync' 'Html\.Partial(Async)?\(' "${CSHTML[@]}"
count '           <partial> tag helper' '<partial ' "${CSHTML[@]}"
count 'RAZOR-006  Component.InvokeAsync in views' 'Component\.InvokeAsync' "${CSHTML[@]}"
echo "RAZOR-003  page models and admin models that reference a DbContext directly:"
git grep -lE "(DbContext|I[A-Za-z]*Context)" -- 'Pages/*.cs' 'Pages/**/*.cs' '**/Pages/*.cs' '**/Pages/**/*.cs' '**/Areas/**/*.cs' ':!*Tests*' 2>/dev/null | sed 's/^/      /'

echo "== WEB"
count 'WEB-001  UseStaticFiles' 'UseStaticFiles' "${CS[@]}"
count '         MapStaticAssets' 'MapStaticAssets' "${CS[@]}"
count 'WEB-002  response compression' 'AddResponseCompression|UseResponseCompression' "${CS[@]}"
count 'WEB-004  Http3 / HTTP/2 config' 'Http3|Http2|HttpProtocols' "${CS[@]}"
count '         UseHttpsRedirection / UseHsts' 'UseHttpsRedirection|UseHsts' "${CS[@]}"
count '         UseOutputCache / UseResponseCaching' 'UseOutputCache|UseResponseCaching' "${CS[@]}"
count 'WEB-005  asp-append-version in views' 'asp-append-version' "${CSHTML[@]}"

echo "== IO"
count 'IO-001  new HttpClient(' 'new HttpClient\(' "${CS[@]}"
count '        IHttpClientFactory' 'IHttpClientFactory' "${CS[@]}"
count 'IO-002  new JsonSerializerOptions' 'new JsonSerializerOptions' "${CS[@]}"
count 'IO-003  JsonSerializerContext (source generation)' 'JsonSerializerContext|JsonSerializable\(' "${CS[@]}"
count 'IO-005  ReadAllBytes / ReadAllText (whole-file reads)' 'ReadAllBytes|ReadAllText|ReadToEnd\(' "${CS[@]}"
count '        MemoryStream' 'new MemoryStream' "${CS[@]}"

echo "== MEM"
count 'MEM-004  GC.Collect' 'GC\.Collect' "${CS[@]}"
count 'MEM-005  finalizers' '^\s*~[A-Z][A-Za-z0-9_]*\(\)' "${CS[@]}"
count 'MEM-001  IDisposable implementations' ':.*\bIDisposable\b|IAsyncDisposable' "${CS[@]}"
count 'MEM-003  ArrayPool' 'ArrayPool' "${CS[@]}"
count 'MEM-009  FrozenDictionary / FrozenSet' 'FrozenDictionary|FrozenSet' "${CS[@]}"
count '         static mutable collections (leak candidates)' 'static (readonly )?(Dictionary|List|HashSet|ConcurrentDictionary)<' "${CS[@]}"
count '         LINQ chains (approx.)' '\.(Select|Where|OrderBy|GroupBy|ToList|ToArray|Any|First|Single)\(' "${CS[@]}"

echo "== OBS"
count 'OBS-001  [LoggerMessage]' 'LoggerMessage' "${CS[@]}"
count '         logger calls (approx.)' '[Ll]og(ger)?\.Log(Information|Warning|Error|Debug|Critical|Trace)\(' "${CS[@]}"
count '         ...with an interpolated string' '[Ll]og(ger)?\.Log(Information|Warning|Error|Debug|Critical|Trace)\(\$"' "${CS[@]}"
count 'OBS-002  EnableSensitiveDataLogging / EnableDetailedErrors' 'EnableSensitiveDataLogging|EnableDetailedErrors' "${CS[@]}"
