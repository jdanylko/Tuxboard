"""Summarizes an analyzer build log (see performance.globalconfig; a normal build log is enough: dotnet build <your>.sln --no-incremental > analyzers.log): how many of each ENG-STD-PERF-001 diagnostic, in production code and in tests, and where.

    python tools/summarize-analyzers.py analyzers.log
"""
import collections
import os
import re
import sys

RULES = {
    'CA1848': 'OBS-001   use LoggerMessage delegates',
    'CA2016': 'ASYNC-002  forward the CancellationToken',
    'CA1869': 'IO-002    cache and reuse JsonSerializerOptions',
    'CA2213': 'MEM-001   disposable fields should be disposed',
    'CA1001': 'MEM-001   type owns disposables but is not disposable',
    'CA1816': 'MEM-005   call GC.SuppressFinalize correctly',
    'CA2000': 'MEM-001   dispose objects before losing scope',
    'CA1851': 'DATA      possible multiple enumeration',
    'CA1835': '          prefer Memory-based Stream overloads',
    'CA1846': 'MEM-007   prefer AsSpan over Substring',
    'CA1829': '          use Length/Count instead of Count()',
    'CA1860': '          avoid Any() when Length/Count exists',
    'CA1861': '          avoid constant arrays as arguments',
    'CA1862': '          use StringComparison overloads',
    'CA1854': '          prefer TryGetValue',
    'CA1859': '          use concrete types when possible',
    'CA1870': '          use a cached SearchValues',
    'CA2014': 'MEM-015   do not stackalloc in loops',
    'CA2100': 'HP-602    review SQL for injection',
}

log_path = sys.argv[1] if len(sys.argv) > 1 else 'analyzers.log'

seen = set()
production = collections.Counter()
tests = collections.Counter()
files = collections.defaultdict(collections.Counter)

for line in open(log_path, encoding='utf-8', errors='replace'):
    m = re.search(r'(.+?)\((\d+),(\d+)\): warning (CA\d+): .*\[(.+?\.csproj)\]', line)
    if not m:
        continue
    key = (m.group(1), m.group(2), m.group(3), m.group(4))
    if key in seen:
        continue  # the same warning is printed once for every build of the project
    seen.add(key)

    rule = m.group(4)
    project = m.group(5).split('\\')[-1]
    (tests if '.Tests' in project else production)[rule] += 1
    if '.Tests' not in project:
        files[rule][os.path.relpath(m.group(1))] += 1

print(f'{"rule":8} {"prod":>5} {"tests":>6}  standard rule and what it says')
for rule in sorted(set(production) | set(tests), key=lambda r: -(production[r] + tests[r])):
    print(f'{rule:8} {production[rule]:5} {tests[rule]:6}  {RULES.get(rule, "")}')
print(f'{"total":8} {sum(production.values()):5} {sum(tests.values()):6}')

for rule in ('CA2016', 'CA1816', 'CA1001', 'CA2000', 'CA2100', 'CA1848'):
    if files[rule]:
        print(f'\n{rule} in production code (top files):')
        for path, count in files[rule].most_common(6):
            print(f'  {count:3}  {path}')
