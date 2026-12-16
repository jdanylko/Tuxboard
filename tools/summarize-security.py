"""Summarizes a security-analyzer build log (see analyzers.security.props): how many of each ENG-STD-SEC-001 diagnostic, per project and in production code or tests, and where.

    python tools/summarize-security.py security.log [--files RULE ...]

Prints one table by rule (production code, tests), one by project (production code), and for the rules named after --files the files that hold them.
"""
import collections
import os
import re
import sys

# The rule each diagnostic belongs to in ENG-STD-SEC-001 (section 6.1). A diagnostic not listed is shown with an empty description: add it when it first appears.
RULES = {
    'CA2100': 'INJ-001   review SQL queries for security vulnerabilities',
    'CA3001': 'INJ-001   SQL injection from request data',
    'CA3002': 'INJ-002   cross-site scripting from request data',
    'CA3003': 'ACC-007   file path injection',
    'CA3004': 'EXC-001   information disclosure through an exception',
    'CA3006': 'INJ-006   process command injection',
    'CA3007': 'ACC-005   open redirect',
    'CA3008': 'INJ       XPath injection',
    'CA3009': 'INJ       XML injection',
    'CA3011': 'INT       DLL injection',
    'CA3012': 'INJ       regex injection',
    'CA3061': 'INJ-008   do not add a schema by URL',
    'CA3075': 'INJ-008   insecure DTD processing',
    'CA3076': 'INJ-008   insecure XSLT settings',
    'CA3077': 'INJ-008   insecure processing in API design',
    'CA3147': 'ACC-004   verb handler without anti-forgery',
    'EF1002': 'INJ-001   risk of SQL injection in raw EF queries',
    'CA5350': 'CRY-003   weak cryptographic algorithm',
    'CA5351': 'CRY-003   broken cryptographic algorithm',
    'CA5358': 'CRY-003   unsafe cipher mode',
    'CA5359': 'CRY-005   certificate validation disabled',
    'CA5364': 'CRY       deprecated security protocol',
    'CA5373': 'CRY       obsolete key derivation',
    'CA5379': 'CRY       weak key derivation algorithm',
    'CA5382': 'CFG-004   cookie not secure',
    'CA5383': 'CFG-004   cookie not secure with HTTPS',
    'CA5385': 'CRY       RSA key size too small',
    'CA5386': 'CRY       hard-coded protocol',
    'CA5387': 'CRY       weak iteration count',
    'CA5388': 'CRY       unsafe iteration count',
    'CA5390': 'CRY       hard-coded encryption key',
    'CA5391': 'ACC-004   MVC action without anti-forgery',
    'CA5394': 'CRY-006   insecure randomness',
    'CA5397': 'CRY       deprecated SslProtocols',
    'CA5398': 'CRY       hard-coded SslProtocols',
    'CA5399': 'CRY-005   HttpClient certificate revocation',
    'CA5400': 'CRY-005   HttpClient certificate revocation',
    'CA5401': 'CRY       CreateEncryptor with non-default IV',
    'CA5402': 'CRY       CreateEncryptor with default IV',
    'CA5403': 'CRY       hard-coded certificate',
    'SYSLIB0011': 'INT-001   BinaryFormatter is obsolete',
    'CA1031': 'EXC-003   do not catch general exception types',
}


def rule_description(rule):
    if rule in RULES:
        return RULES[rule]
    if re.fullmatch(r'CA23\d\d', rule):
        return 'INT-001   unsafe deserialization'
    return ''


args = sys.argv[1:]
files_for = []
if '--files' in args:
    at = args.index('--files')
    files_for = args[at + 1:]
    args = args[:at]
log_path = args[0] if args else 'security.log'

seen = set()
production = collections.Counter()
tests = collections.Counter()
by_project = collections.defaultdict(collections.Counter)
files = collections.defaultdict(collections.Counter)

for line in open(log_path, encoding='utf-8', errors='replace'):
    m = re.search(r'(.+?)\((\d+),(\d+)\): warning ((?:CA|EF|SYSLIB)\d+): .*\[(.+?\.csproj)\]', line)
    if not m:
        continue
    key = (m.group(1), m.group(2), m.group(3), m.group(4))
    if key in seen:
        continue  # the same warning is printed once for every build of the project
    seen.add(key)

    rule = m.group(4)
    project = m.group(5).split('\\')[-1]
    if '.Tests' in project:
        tests[rule] += 1
        continue
    production[rule] += 1
    by_project[project][rule] += 1
    files[rule][os.path.relpath(m.group(1))] += 1

print(f'{"rule":11} {"prod":>5} {"tests":>6}  standard rule and what it says')
for rule in sorted(set(production) | set(tests), key=lambda r: -(production[r] + tests[r])):
    print(f'{rule:11} {production[rule]:5} {tests[rule]:6}  {rule_description(rule)}')
print(f'{"total":11} {sum(production.values()):5} {sum(tests.values()):6}')

print('\nproduction code by project:')
for project, counter in sorted(by_project.items(), key=lambda kv: -sum(kv[1].values())):
    top = ', '.join(f'{r} x{n}' for r, n in counter.most_common(4))
    print(f'{project:40} {sum(counter.values()):5}  {top}')

for rule in files_for:
    if files[rule]:
        print(f'\n{rule} in production code (top files):')
        for name, count in files[rule].most_common(15):
            print(f'  {count:4}  {name}')
