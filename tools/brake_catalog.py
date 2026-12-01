# Adds the wheel brake forms the function catalog lacked to DB/Functions/DCS.tsv (owner list 2026-11-28, item 13):
#   wheelbrakesanalog      one axis for both wheel brakes ("Wheel brake", "Wheel brakes Both (analog)", "Wheel brake axis")
#   wheelbrakeleft_button  the left wheel brake as a button ("Wheel brake left", "Wheel brake left on/off")
#   wheelbrakeright_button the right wheel brake as a button
# read from the DCS command lists (DB/DCS/<aircraft>.html: axis ids start with "a", buttons with "d"). A command the
# catalog already files under a brake slot keeps it. Idempotent: rows it wrote earlier are not written twice.
# python tools/brake_catalog.py <repo root>
import glob, json, os, re, sys

ROOT = sys.argv[1]
DB = os.path.join(ROOT, 'EngineOnly_Runtime', 'DB')
TSV = os.path.join(DB, 'Functions', 'DCS.tsv')
aircraft = json.load(open(os.path.join(DB, 'Functions', 'aircraft.json'), encoding='utf-8'))
ROW = re.compile(r'<tr>\s*<td>(.*?)</td>\s*<td>(.*?)</td>\s*<td>(.*?)</td>\s*<td>(.*?)</td>\s*</tr>', re.S | re.I)
BOTH_AXIS = re.compile(r'^wheel ?brakes?( both)?( \((analog|both)\))?$|^wheel brakes? axis$|^wheel brakes - axis$', re.I)
SIDE_BUTTON = re.compile(r'^wheel ?brake (left|right)( on/off| on| - on/off)?$', re.I)

lines = open(TSV, encoding='utf-8').read().splitlines()
have = set()
brake_actions = set()
for line in lines:
    p = line.split('\t')
    if len(p) >= 3 and not line.startswith('#'):
        have.add((p[0], p[1], p[2]))
        if p[1].startswith('wheelbrake'):
            brake_actions.add((p[0], p[2]))
added = []
for f in sorted(glob.glob(os.path.join(DB, 'DCS', '*.html'))):
    plane = os.path.basename(f)[:-5]
    if plane not in aircraft:
        continue
    text = open(f, encoding='utf-8', errors='replace').read()
    for m in ROW.finditer(text):
        title = re.sub(r'\s+', ' ', m.group(2)).strip()
        action = m.group(4).strip()
        if not action or (plane, action) in brake_actions:
            continue
        slot = None
        if action.startswith('a') and BOTH_AXIS.match(title):
            slot, hotas, control = 'wheelbrakesanalog', 'pedals', 'both wheel brakes on one axis ("%s")' % title
        else:
            side = SIDE_BUTTON.match(title)
            if side and action.startswith('d'):
                slot = 'wheelbrake%s_button' % side.group(1).lower()
                hotas, control = 'stick', '%s wheel brake while held ("%s"): differential braking without toe brakes' % (side.group(1).lower(), title)
        if slot and (plane, slot, action) not in have:
            have.add((plane, slot, action))
            brake_actions.add((plane, action))
            added.append('\t'.join([plane, slot, action, 'new', hotas, 'frequent', control]))
if added:
    with open(TSV, 'a', encoding='utf-8', newline='\n') as h:
        h.write('\n'.join(added) + '\n')
print('added %d rows' % len(added))
for a in added[:200]:
    print(a[:150])
