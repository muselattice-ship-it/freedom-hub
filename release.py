"""Prepare release files locally. No network or Git writes."""
import argparse
import re
from pathlib import Path

root = Path(__file__).resolve().parent
version, desktop, log = [root / p for p in ('VERSION', 'Desktop.cs', 'CHANGELOG.md')]
parser = argparse.ArgumentParser()
parser.add_argument('mode', choices=['check', 'patch', 'minor', 'major'])
parser.add_argument('notes', nargs='*')
args = parser.parse_args()
v = version.read_text().strip()
src = desktop.read_text(encoding='utf-8')
history = log.read_text(encoding='utf-8')
if not re.fullmatch(r'(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){2}', v):
    parser.error('Invalid VERSION')
markers = ['AssemblyFileVersion("' + v + '.0")', 'AssemblyInformationalVersion("' + v + '")', 'v' + v + '"']
if any(src.count(m) != 1 for m in markers) or not history.startswith('# 更新日志\n\n## v' + v + '\n'):
    parser.error('Check Desktop.cs and CHANGELOG.md against VERSION')
if args.mode != 'check':
    if not args.notes or any(not s.strip() or '\n' in s for s in args.notes):
        parser.error('Provide each change as a separate non-empty argument')
    i = ['major','minor','patch'].index(args.mode)
    parts = list(map(int,v.split('.')))
    new = '.'.join(map(str, parts[:i] + [parts[i]+1] + [0]*(2-i)))
    for m in markers:
        src = src.replace(m, m.replace(v,new))
    desktop.write_text(src, encoding='utf-8', newline='\n')
    history = history.replace('## v', '## v' + new + '\n\n' + ''.join('- ' + s.strip() + '\n' for s in args.notes) + '\n## v', 1)
    log.write_text(history, encoding='utf-8', newline='\n')
    version.write_text(new + '\n', encoding='ascii')
    print('release v' + new)
