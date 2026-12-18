from pathlib import Path
import re, sys
root = Path(__file__).resolve().parent
out = root / 'il'
for name in sys.argv[1:]:
    src = (out / f'{name}.il').read_text(encoding='utf-8-sig')
    def dec(m):
        raw = re.sub(r'//[^\n]*', '', m.group(1))
        toks = re.findall(r'\b[0-9A-Fa-f]{2}\b', raw)
        b = bytes(int(t, 16) for t in toks)
        try:
            s = b.decode('utf-16-le')
        except Exception as e:
            return 'ldstr <UNDECODABLE ' + str(e) + '>'
        esc = s.replace('\\', '\\\\').replace('"', '\\"').replace('\r', '\\r').replace('\n', '\\n').replace('\t', '\\t')
        return 'ldstr "' + esc + '"'
    annotated = re.sub(r'ldstr\s+bytearray\s*\(([^)]*)\)', dec, src, flags=re.S)
    (out / f'{name}.annotated.il').write_text(annotated, encoding='utf-8')
    lines = annotated.splitlines()
    outline = []
    for i, line in enumerate(lines, 1):
        if re.match(r'^\s*\.(class|method|field)\b', line) or re.match(r'^\s*(instance|static|private|public|protected|virtual|end of method|end of class)\b', line) and False:
            if line.strip().startswith('.class') or line.strip().startswith('.method'):
                outline.append(f'{i:6d}: {line.strip()[:220]}')
                if line.strip().startswith('.method') and i < len(lines):
                    outline.append(f'         {lines[i].strip()[:220]}')
    (out / f'{name}.outline.txt').write_text('\n'.join(outline), encoding='utf-8')
    print(name, 'lines', len(lines), 'outline entries', len(outline), 'remaining_bytearray', annotated.count('bytearray'))