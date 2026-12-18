from pathlib import Path
import re, sys
p = Path(sys.argv[1])
lines = p.read_text(encoding='utf-8').splitlines()
start, end = (int(sys.argv[2]), int(sys.argv[3])) if len(sys.argv) > 3 else (1, len(lines))
for i in range(start, end+1):
    s = lines[i-1].strip()
    if re.search(r'\bldstr\b', s):
        print(f'{i:5d}: {s}')
    elif s.startswith('.method') or (i>start and lines[i-2].strip().startswith('.method')) or s.startswith('.class'):
        print(f'--- {i}: {s}')