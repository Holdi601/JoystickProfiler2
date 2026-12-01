# Builds DB/Functions/function-variants.json: every function that can be mapped several ways (one toggle, separate
# extend / retract or on / off buttons, a cycle next / previous, one button per position of a selector) as a family with
# its forms, from the function map (function-map.json: slot -> direction), the slot ids (X_on / X_off / X_toggle) and a
# short curated list. The Setup wizard's planner places exactly one form per family and aircraft
# (docs/setup-wizard.md#one-way-per-function). With --audit <file> it also writes the classification coverage per game.
#
# python tools/function_variants.py <repo root> [--audit <out.md>]
import json, os, re, sys
from collections import defaultdict

ROOT = sys.argv[1]
F = os.path.join(ROOT, 'EngineOnly_Runtime', 'DB', 'Functions')
slots = {s['id']: s for s in json.load(open(os.path.join(F, 'slots.json'), encoding='utf-8'))}
fmap = json.load(open(os.path.join(F, 'function-map.json'), encoding='utf-8'))
names = {}
for line in open(os.path.join(F, 'function-names.tsv'), encoding='utf-8'):
    if line.startswith('#') or '\t' not in line:
        continue
    k, v = line.rstrip('\n').split('\t')[:2]
    names[k] = v
groups = {}
for line in open(os.path.join(F, 'slot_controls.tsv'), encoding='utf-8'):
    if line.startswith('#'):
        continue
    p = line.rstrip('\n').split('\t')
    if len(p) > 7 and p[7].strip():
        groups[p[0]] = p[7].strip()

PAIRS = [('up', 'down'), ('extend', 'retract'), ('on', 'off'), ('open', 'close'), ('in', 'out'), ('arm', 'safe'),
         ('set', 'release'), ('fold', 'spread'), ('start', 'stop')]
CYCLE = ('next', 'prev')
# Slots the map lists next to a family that are no form of it: the F-16's LEFT HDPT power (radar_elint) and the EO sensor
# power are switches of their own, not radar modes - one form of the radar mode must never drop them.
NOT_A_FORM = {'radar_mode': ('radar_elint', 'radar_eo_on')}
STEP = ('increase', 'decrease', 'cw', 'ccw', 'fwd', 'aft')
# Families whose "positions" are a real multi-position selector (one button per position wastes inputs).
# Every function of the map that a game offers in several forms is one of these (the audit lists the rest as
# "unclassified" and must show none):
#   family    - one function, several ways to map it: the planner keeps one form per aircraft (this file's output)
#   set       - the positions of ONE physical multi-position switch or hat (TMS, DMS, CMS, boat, dogfight, castle,
#               China hat, Star Citizen's power triangle and shield faces): placed together on that switch or not at all
#   handled   - an axis and its button form (look axes / snap views, TDC axes / slew buttons, throttle axis / buttons,
#               toe brakes / brake button): the planner drops the button form where the axis is placed (RedundantBy) and
#               fits the wheel brake to the brake axes (SetupVariants)
#   distinct  - commands that only share a map entry but do different things (kneeboard show vs. next page, AI crew on
#               vs. its menu, a mode vs. its brightness, one jettison station vs. another)
CLASS = {
    'tms': 'set', 'dms': 'set', 'cms_switch': 'set', 'boat_switch': 'set', 'dogfight_switch': 'set', 'sensor_select': 'set',
    'china_hat': 'set', 'power_distribution': 'set', 'shields': 'set', 'comm_switch': 'set', 'ai_menu': 'set',
    'view_look': 'handled', 'tdc': 'handled', 'throttle': 'handled', 'wheel_brakes': 'handled', 'pitch': 'handled',
    'roll': 'handled', 'yaw': 'handled', 'trim_pitch': 'handled', 'trim_roll': 'handled',
    'kneeboard': 'distinct', 'engine_start': 'distinct', 'apu': 'distinct', 'trigger': 'distinct', 'jettison': 'distinct',
    'weapon_release': 'distinct', 'comm_ptt': 'distinct', 'target_hostile': 'distinct', 'target_subsystem': 'distinct',
    'target_cycle': 'distinct', 'mining': 'distinct', 'docking': 'distinct', 'cm_select': 'distinct', 'radar_elevation': 'distinct',
    'radar_azimuth': 'distinct', 'radar_range': 'distinct', 'gunsight': 'distinct', 'waypoint': 'distinct', 'lights_flood': 'distinct',
    'lights_instrument': 'distinct', 'prop_pitch': 'distinct', 'select_gun': 'distinct', 'select_srm': 'distinct', 'select_mrm': 'distinct',
    'crew_ai': 'distinct', 'speed_control': 'distinct', 'master_power': 'distinct', 'sas': 'distinct', 'tgp': 'distinct',
    'hmd': 'distinct', 'wing_sweep': 'distinct',
}
NOT_VARIANTS = {k for k, v in CLASS.items() if v != 'family'}
# Family names as the plan's notes show them (translated in the app).
NAMES = {'crew_position': 'Change seat', 'lights_exterior': 'Exterior lights'}
REASON = {
    'set': 'one physical multi-position switch / hat: placed together on it',
    'handled': 'an axis and its buttons: the button form only where no axis takes it',
    'distinct': 'different commands that share a map entry',
}
# Essential families first (owner 2026-11-28: gear never loses its place to flaps or speed brake forms).
RANK = {'gear': 1, 'flaps': 2, 'airbrake': 3, 'wheel_brakes': 4, 'master_arm': 5, 'tailhook': 6, 'canopy': 9}

# A family's name as a clause of the plan's notes: no "(toggle)", no "Electrics: " prefix.
def Plain(name):
    name = re.sub(r'\s*\(toggle\)$', '', name)
    return name.split(': ', 1)[-1][:1].upper() + name.split(': ', 1)[-1][1:]

families = {}
def fam(fid, name):
    if fid not in families:
        families[fid] = {'id': fid, 'name': name, 'toggle': [], 'separate': [], 'cycle': [], 'positions': [], 'source': ''}
    return families[fid]

for f in fmap['functions']:
    fid = f['id']
    if fid in NOT_VARIANTS:
        continue
    dirs = defaultdict(list)
    for slot, d in (f.get('slots') or {}).items():
        if '@' in d or slot not in slots or slots[slot].get('axis'):
            continue   # a weaker link is a related function, not a form of this one; axes are their own form
        if slot in NOT_A_FORM.get(fid, ()):
            continue   # a sensor's power switch next to a mode selector is a function of its own
        # a numbered second set (lights ..._on1 / _off1) is a family of its own
        m = re.search(r'(\d)$', slot)
        key = fid + ('_' + m.group(1) if m and d in sum(PAIRS, ()) else '')
        dirs[(key, d)].append(slot)
    keys = sorted(set(k for k, _ in dirs))
    for key in keys:
        mine = {d: v for (k, d), v in dirs.items() if k == key}
        toggle = sorted(mine.get('toggle', []))
        separate = []
        for a, b in PAIRS:
            if a in mine and b in mine:
                # (every game's slot of the pair: gearin / gearout and Star Citizen's space_gear_up / _down)
                separate = sorted(set(mine[a]) | set(mine[b]))
                break
        cycle = [mine[CYCLE[0]][0], mine[CYCLE[1]][0]] if CYCLE[0] in mine and CYCLE[1] in mine else []
        used = set(toggle) | set(separate) | set(cycle)
        positions = sorted(s for d, v in mine.items() for s in v if d not in ('toggle',) + CYCLE + STEP and d != '' and s not in used)
        if separate and positions:
            # flaps up / middle / down: the pair is part of the selector
            positions = sorted(set(positions) | set(separate))
        forms = sum(1 for x in (toggle, separate, cycle, positions) if x)
        if separate and not positions and (toggle or cycle):
            pass
        elif positions and (toggle or cycle or separate):
            pass
        elif len(positions) >= 3:
            pass
        else:
            continue
        # HOTAS sets on one hat or switch (TMS, the speed brake switch's three positions) stay a set when the
        # aircraft's real switch has them, but still are forms of one function.
        e = fam(key, NAMES.get(fid, f.get('name', key)))
        e['toggle'], e['separate'], e['cycle'], e['positions'], e['source'] = toggle, separate, cycle, positions, 'function-map'

# X_on / X_off (+ X / X_toggle) slots the map does not tie together
ids = set(slots)
in_family = set(s for e in families.values() for k in ('toggle', 'separate', 'cycle', 'positions') for s in e[k])
for s in sorted(ids):
    m = re.match(r'^(.+?)_?(on|off)(\d*)$', s)
    if not m or s in in_family or slots[s].get('axis'):
        continue
    stem, onoff, n = m.group(1).rstrip('_'), m.group(2), m.group(3)
    other = [x for x in ids if re.match('^' + re.escape(stem) + '_?' + ('off' if onoff == 'on' else 'on') + n + '$', x)]
    toggles = [x for x in ids if x in (stem, stem + '_toggle', stem + 'toggle') and not slots[x].get('axis')]
    if not other or not toggles or other[0] in in_family:
        continue
    on = s if onoff == 'on' else other[0]
    off = other[0] if onoff == 'on' else s
    e = fam('id:' + stem + n, Plain(names.get(toggles[0], stem)))
    e['toggle'], e['separate'], e['source'] = sorted(toggles), [on, off], 'slot ids'
    in_family |= {on, off} | set(toggles)

# open / close + toggle by id (canopy, bomb bay ...)
for s in sorted(ids):
    m = re.match(r'^(.+?)_(open|close|extend|retract|up|down|in|out)$', s)
    if not m or s in in_family:
        continue
    stem, d = m.group(1), m.group(2)
    opp = {'open': 'close', 'close': 'open', 'extend': 'retract', 'retract': 'extend', 'up': 'down', 'down': 'up', 'in': 'out', 'out': 'in'}[d]
    o = stem + '_' + opp
    t = [x for x in (stem + '_toggle', stem) if x in ids]
    if o in ids and t and o not in in_family:
        e = fam('id:' + stem, Plain(names.get(t[0], stem)))
        a, b = (s, o) if d in ('open', 'extend', 'up', 'in') else (o, s)
        e['toggle'], e['separate'], e['source'] = t, [a, b], 'slot ids'
        in_family |= {s, o} | set(t)

out = []
for e in families.values():
    base = e['id'].split('_')[0] if e['id'] not in RANK else e['id']
    e['rank'] = RANK.get(e['id'], RANK.get(e['id'].split(':')[-1], 50))
    e['single'] = bool(e['toggle'] or e['cycle'])
    out.append(e)
out.sort(key=lambda e: (e['rank'], e['id']))
doc = {
    'format': 'joypro-function-variants', 'version': 1,
    'note': 'Functions that can be mapped several ways (tools/function_variants.py, docs/setup-wizard.md#one-way-per-function). '
            'Per family: toggle (one input), separate (two inputs: extend / retract, on / off, up / down), cycle (next / previous), '
            'positions (one input per position of a selector). The planner places exactly one form per family and aircraft: '
            'the single-input form (toggle, else cycle) when inputs are short, separate / positions only when there is room or the '
            'user asks (--action-style, --action-style-for). rank: lower = more important (gear first).',
    'aliases': {'tdc_vertical_inv': 'tdc_vertical', 'wheelbrakeleftanaloginv': 'wheelbrakeleftanalog', 'wheelbrakerightanaloginv': 'wheelbrakerightanalog'},
    'families': [{k: e[k] for k in ('id', 'name', 'rank', 'single', 'toggle', 'separate', 'cycle', 'positions', 'source')} for e in out],
}
with open(os.path.join(F, 'function-variants.json'), 'w', encoding='utf-8', newline='\n') as h:
    h.write('{\n')
    h.write(' "format": "joypro-function-variants",\n "version": 1,\n')
    h.write(' "note": ' + json.dumps(doc['note']) + ',\n')
    h.write(' "aliases": ' + json.dumps(doc['aliases']) + ',\n')
    h.write(' "families": [\n' + ',\n'.join('  ' + json.dumps(f, ensure_ascii=False) for f in doc['families']) + '\n ]\n}\n')

if '--audit' in sys.argv:
    path = sys.argv[sys.argv.index('--audit') + 1]
    slot_family = {}
    for e in out:
        for k in ('toggle', 'separate', 'cycle', 'positions'):
            for s in e[k]:
                slot_family.setdefault(s, (e['id'], k))
    lines = ['# Function variants: classification coverage per game', '',
             'Families: %d (single-input form in %d). Commands per game: in a family with several forms / of them by form; '
             'families an aircraft has only as separate or position buttons (no single-input form there).' % (len(out), sum(1 for e in out if e['single'])), '',
             '| Game | Catalog commands | In a variant family | toggle | separate | cycle | positions | Aircraft-families without a single-input form |',
             '|---|---|---|---|---|---|---|---|']
    details = []
    for fn in sorted(os.listdir(F)):
        if not fn.endswith('.tsv') or fn.endswith('.rejected.tsv') or fn in ('slot_controls.tsv', 'function-names.tsv'):
            continue
        game = fn[:-4]
        total = 0
        byform = defaultdict(int)
        have = defaultdict(lambda: defaultdict(set))
        for line in open(os.path.join(F, fn), encoding='utf-8'):
            if line.startswith('#'):
                continue
            p = line.rstrip('\n').split('\t')
            if len(p) < 4:
                continue
            total += 1
            fam_form = slot_family.get(p[1])
            if fam_form:
                byform[fam_form[1]] += 1
                have[p[0]][fam_form[0]].add(fam_form[1])
        multi = sum(byform.values())
        nosingle = sorted('%s/%s' % (plane, f) for plane, fs in have.items() for f, forms in fs.items() if not (forms & {'toggle', 'cycle'}) and len(forms) >= 1)
        sample = ', '.join(nosingle[:6]) + (' +%d' % (len(nosingle) - 6) if len(nosingle) > 6 else '')
        lines.append('| %s | %d | %d | %d | %d | %d | %d | %d %s |' % (game, total, multi, byform['toggle'], byform['separate'], byform['cycle'], byform['positions'], len(nosingle), ('(' + sample + ')') if nosingle else ''))
        details.append((game, nosingle))
    lines += ['', '## Families without a single-input form, per game', '',
              'Short of inputs the planner places the up / down pair (one rocker), else the most important position only.', '']
    for game, items in details:
        byfam = defaultdict(list)
        for item in items:
            plane, fam_id = item.split('/', 1)
            byfam[fam_id].append(plane)
        if byfam:
            lines.append('- **%s**: ' % game + '; '.join('%s (%s)' % (k, ', '.join(sorted(set(v)))) for k, v in sorted(byfam.items())))
    # Every function a game offers in several forms (per aircraft: a toggle next to other commands of the function, two
    # form classes - pair, cycle, positions - or three positions or more), by its class; "unclassified" must stay 0.
    slotdir = {}
    for f in fmap['functions']:
        for s, d in (f.get('slots') or {}).items():
            slotdir.setdefault(s, (f['id'], d))
    def form_class(d):
        d = d.split('@')[0]
        if d == 'toggle':
            return 'toggle'
        if d in sum(PAIRS, ()):
            return 'pair'
        if d in CYCLE:
            return 'cycle'
        if d in STEP:
            return 'step'
        return 'plain' if d == '' else 'position'
    fam_of_map = {e['id'].split('_')[0] if False else e['id']: e for e in out}
    lines += ['', '## Every function with several forms, per game', '',
              'Per game: the (aircraft, function) cases where the catalog has the function in several forms, by how JoyPro '
              'treats them - family (one form per aircraft, above), set (the positions of one physical switch or hat), '
              'handled (an axis and its buttons), distinct (different commands under one map entry). Unclassified must be 0.', '',
              '| Game | Multi-form cases | family | set | handled | distinct | unclassified |', '|---|---|---|---|---|---|---|']
    unclassified = []
    for fn in sorted(os.listdir(F)):
        if not fn.endswith('.tsv') or fn.endswith('.rejected.tsv') or fn in ('slot_controls.tsv', 'function-names.tsv'):
            continue
        game = fn[:-4]
        per_air = defaultdict(lambda: defaultdict(set))
        for line in open(os.path.join(F, fn), encoding='utf-8'):
            if line.startswith('#'):
                continue
            q = line.rstrip('\n').split('\t')
            if len(q) < 4:
                continue
            if q[1] in slot_family:
                per_air[q[0]]['fam:' + slot_family[q[1]][0]].add((slot_family[q[1]][1], q[1]))
            elif q[1] in slotdir:
                m, d = slotdir[q[1]]
                per_air[q[0]][m].add((form_class(d), q[1]))
        counts = defaultdict(int)
        for plane, fns in per_air.items():
            for m, items in fns.items():
                classes = {c for c, s in items}
                if m.startswith('fam:'):
                    if len({c if c != 'positions' else 'separate' for c in classes}) >= 2 or len(items) >= 2:
                        counts['family'] += 1
                    continue
                forms = classes - {'plain', 'step'}
                if not (len(forms) >= 2 or ('toggle' in classes and len(items) >= 2) or len({s for c, s in items if c == 'position'}) >= 3):
                    continue
                kind = CLASS.get(m, 'unclassified')
                counts[kind] += 1
                if kind == 'unclassified':
                    unclassified.append('%s / %s / %s' % (game, plane, m))
        total = sum(counts.values())
        if total:
            lines.append('| %s | %d | %d | %d | %d | %d | %d |' % (game, total, counts['family'], counts['set'], counts['handled'], counts['distinct'], counts['unclassified']))
    lines += ['', 'Classes: ' + '; '.join('**%s**: %s (%s)' % (k, v, ', '.join(sorted(m for m, c in CLASS.items() if c == k))) for k, v in REASON.items()), '']
    if unclassified:
        lines += ['Unclassified: ' + ', '.join(unclassified[:60]), '']
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines) + '\n')
    print('unclassified', len(unclassified))
