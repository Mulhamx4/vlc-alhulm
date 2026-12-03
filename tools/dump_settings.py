"""Debug helper: print each Settings frame's rows as label | control summary."""
import json, glob, sys, os
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.join(os.path.dirname(__file__), '..', 'design', 'figma', 'nodes')
NAMES = json.load(open(os.path.join(ROOT, '..', 'top-level.json'), encoding='utf-8'))

def texts(n, out):
    if n.get('type') == 'TEXT' and n.get('visible', True):
        out.append(n['characters'])
    for c in n.get('children', []):
        if c.get('visible', True): texts(c, out)
    return out

def inst(n, out):
    if n.get('type') == 'INSTANCE': out.append(n['name'])
    for c in n.get('children', []):
        if c.get('visible', True): inst(c, out)
    return out

def find_content(n):
    # the 832-wide right pane
    for c in n.get('children', []):
        if abs(c.get('w', 0) - 832) < 2 and abs(c.get('h', 0) - 815) < 2: return c
        r = find_content(c)
        if r: return r

for path in sorted(glob.glob(os.path.join(ROOT, '*.json'))):
    d = json.load(open(path, encoding='utf-8'))
    if not d.get('name', '').startswith('Settings'): continue
    print(f"\n######## {d['name']} ({os.path.basename(path)})")
    c = find_content(d)
    def rows(n, dep):
        for ch in n.get('children', []):
            if not ch.get('visible', True): continue
            t = texts(ch, [])
            if ch.get('type') == 'TEXT' or (len(t) and ch.get('h', 0) <= 60) or dep > 4:
                print('  ' * dep + f"[{int(ch.get('w',0))}x{int(ch.get('h',0))}] " + ' | '.join(t) + '   {' + ','.join(sorted(set(inst(ch, [])) - {'Icon'})) + '}')
            else:
                print('  ' * dep + f"<{ch.get('name')} {int(ch.get('w',0))}x{int(ch.get('h',0))}>")
                rows(ch, dep + 1)
    rows(c, 0)
