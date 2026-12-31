"""Writes engine/DeviceReference/keyboards.json: where every key sits (key units, 1 = one letter key), which parts a
keyboard size has, the mouse, and what is printed on the keys per layout. The engine and the app read that file
(KeyboardBoards.cs). Change the numbers here, then:

    python tools/keyboard/make_keyboards.py
"""
import json
import pathlib

import layout_labels

HERE = pathlib.Path(__file__).resolve().parent
TARGET = HERE.parent.parent / "engine" / "DeviceReference" / "keyboards.json"


def row(y, x, *keys):
    out = {}
    for key in keys:
        name, w = key if isinstance(key, tuple) else (key, 1)
        if name:
            out[name] = [round(x, 2), y, w, 1]
        x += w
    return out


DIGITS = ["D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9", "D0", "Minus", "Equals"]


def main(iso, compact=False, small=False):
    """The letter block, 15 units wide. compact: room for the arrows at the right (75 %, 65 %); small: Esc in the digit row."""
    keys = {}
    keys.update(row(0, 0, "Escape" if small else "Grave", *DIGITS, ("Backspace", 2)))
    keys.update(row(1, 0, ("Tab", 1.5), *"QWERTYUIOP", "LeftBracket", "RightBracket", *([] if iso else [("Backslash", 1.5)])))
    keys.update(row(2, 0, ("CapsLock", 1.75), *"ASDFGHJKL", "Semicolon", "Apostrophe", *(["Backslash"] if iso else [("Return", 2.25)])))
    if iso:
        # The ISO Enter key: the upper part, then the lower one.
        keys["Return"] = [13.5, 1, 1.5, 1, 13.75, 2, 1.25, 1]
    left = [("LeftShift", 1.25), "Oem102"] if iso else [("LeftShift", 2.25)]
    keys.update(row(3, 0, *left, *"ZXCVBNM", "Comma", "Period", "Slash", ("RightShift", 1.75 if compact else 2.75)))
    if compact:
        keys.update(row(4, 0, ("LeftControl", 1.25), ("LeftWindowsKey", 1.25), ("LeftAlt", 1.25), ("Space", 6.25), "RightAlt", "Applications", "RightControl",
                        "LeftArrow", "DownArrow", "RightArrow"))
        keys["UpArrow"] = [14, 3, 1, 1]
    else:
        keys.update(row(4, 0, ("LeftControl", 1.25), ("LeftWindowsKey", 1.25), ("LeftAlt", 1.25), ("Space", 6.25), ("RightAlt", 1.25), ("RightWindowsKey", 1.25),
                        ("Applications", 1.25), ("RightControl", 1.25)))
    return keys


F = ["F%d" % i for i in range(1, 13)]
BLOCKS = {
    "function": row(0, 0, "Escape", ("", 1), *F[:4], ("", .5), *F[4:8], ("", .5), *F[8:]),
    "function-compact": row(0, 0, "Escape", *F, "PrintScreen", "Insert", "Delete"),
    "main-iso": main(True), "main-ansi": main(False),
    "main-compact-iso": main(True, compact=True), "main-compact-ansi": main(False, compact=True),
    "main-65-iso": main(True, compact=True, small=True), "main-65-ansi": main(False, compact=True, small=True),
    "main-60-iso": main(True, small=True), "main-60-ansi": main(False, small=True),
    "column-75": {k: [0, i, 1, 1] for i, k in enumerate(["Home", "End", "PageUp", "PageDown"])},
    "column-65": {k: [0, i, 1, 1] for i, k in enumerate(["Delete", "PageUp", "PageDown", "End"])},
    "system": row(0, 0, "PrintScreen", "ScrollLock", "Pause"),
    "nav": {**row(0, 0, "Insert", "Home", "PageUp"), **row(1, 0, "Delete", "End", "PageDown"), "UpArrow": [1, 3, 1, 1],
            **row(4, 0, "LeftArrow", "DownArrow", "RightArrow")},
    "numpad": {**row(0, 0, "NumberLock", "NumberPadSlash", "NumberPadStar", "NumberPadMinus"), **row(1, 0, "NumberPad7", "NumberPad8", "NumberPad9"),
               **row(2, 0, "NumberPad4", "NumberPad5", "NumberPad6"), **row(3, 0, "NumberPad1", "NumberPad2", "NumberPad3"),
               **row(4, 0, ("NumberPad0", 2), "NumberPadPeriod"), "NumberPadPlus": [3, 1, 1, 2], "NumberPadEnter": [3, 3, 1, 2]},
}

# A size: its blocks at their places. "narrow" is the same keyboard for a narrow picture, the blocks of the right side below.
SIZES = [
    {"id": "full", "name": "Full size", "blocks": [["function", 0, 0], ["main", 0, 1.35], ["system", 15.3, 0], ["nav", 15.3, 1.35], ["numpad", 18.6, 1.35]],
     "narrow": [["function", 0, 0], ["main", 0, 1.35], ["nav", 1.5, 6.7], ["system", 5, 6.7], ["numpad", 9.5, 6.7]]},
    {"id": "tkl", "name": "Without number block", "blocks": [["function", 0, 0], ["main", 0, 1.35], ["system", 15.3, 0], ["nav", 15.3, 1.35]],
     "narrow": [["function", 0, 0], ["main", 0, 1.35], ["nav", 1.5, 6.7], ["system", 5, 6.7]]},
    {"id": "75", "name": "Compact, 75 %", "blocks": [["function-compact", 0, 0], ["main-compact", 0, 1.1], ["column-75", 15, 1.1]]},
    {"id": "65", "name": "Compact, 65 %", "blocks": [["main-65", 0, 0], ["column-65", 15, 0]]},
    {"id": "60", "name": "Compact, 60 %", "blocks": [["main-60", 0, 0]]},
]

# (The other spellings of a key are engine/KeyboardKeyNames.cs's.)

# What is printed on the keys with a word, per language ("en" also for every key a language does not name).
NAMES = {
    "en": {"Escape": "Esc", "PrintScreen": "Print", "ScrollLock": "Scroll", "Pause": "Pause", "Backspace": "Back", "Tab": "Tab", "CapsLock": "Caps", "Return": "Enter",
           "LeftShift": "Shift", "RightShift": "Shift", "LeftControl": "Ctrl", "RightControl": "Ctrl", "LeftAlt": "Alt", "RightAlt": "Alt", "LeftWindowsKey": "Win",
           "RightWindowsKey": "Win", "Applications": "Menu", "Space": "Space", "Insert": "Ins", "Delete": "Del", "Home": "Home", "End": "End", "PageUp": "PgUp",
           "PageDown": "PgDn", "UpArrow": "\u2191", "DownArrow": "\u2193", "LeftArrow": "\u2190", "RightArrow": "\u2192", "NumberLock": "Num", "NumberPadSlash": "/",
           "NumberPadStar": "*", "NumberPadMinus": "-", "NumberPadPlus": "+", "NumberPadEnter": "Enter", "NumberPadPeriod": "."},
    "de": {"PrintScreen": "Druck", "ScrollLock": "Rollen", "Backspace": "R\u00fcck", "CapsLock": "Fest", "LeftShift": "Umschalt", "RightShift": "Umschalt",
           "LeftControl": "Strg", "RightControl": "Strg", "RightAlt": "AltGr", "Applications": "Men\u00fc", "Space": "Leertaste", "Insert": "Einfg", "Delete": "Entf",
           "Home": "Pos1", "End": "Ende", "PageUp": "Bild\u2191", "PageDown": "Bild\u2193", "NumberPadPeriod": ","},
    "fr": {"PrintScreen": "Impr", "ScrollLock": "Arr\u00eat", "CapsLock": "Verr", "RightAlt": "AltGr", "Return": "Entr\u00e9e", "Space": "Espace", "Insert": "Inser",
           "Delete": "Suppr", "LeftShift": "Maj", "RightShift": "Maj", "Home": "D\u00e9but", "End": "Fin", "PageUp": "Page\u2191", "PageDown": "Page\u2193",
           "NumberPadEnter": "Entr"},
    "es": {"PrintScreen": "Impr", "ScrollLock": "Bloq", "CapsLock": "Bloq", "RightAlt": "AltGr", "Return": "Intro", "Space": "Espacio", "LeftShift": "May\u00fas",
           "RightShift": "May\u00fas", "Insert": "Ins", "Delete": "Supr", "Home": "Inicio", "End": "Fin", "PageUp": "Re P\u00e1g", "PageDown": "Av P\u00e1g",
           "NumberPadEnter": "Intro"},
    "it": {"PrintScreen": "Stamp", "ScrollLock": "Bloc", "CapsLock": "Bloc", "RightAlt": "AltGr", "Return": "Invio", "Space": "Spazio", "LeftShift": "Maiusc",
           "RightShift": "Maiusc", "Delete": "Canc", "End": "Fine", "PageUp": "Pag\u2191", "PageDown": "Pag\u2193", "NumberPadEnter": "Invio"},
}
TITLES = {"us": "English (US)", "uk": "English (UK)", "de": "Deutsch", "ch": "Deutsch (Schweiz)", "fr": "Fran\u00e7ais", "be": "Belge", "es": "Espa\u00f1ol",
          "it": "Italiano", "pt": "Portugu\u00eas", "br": "Portugu\u00eas (Brasil)", "se": "Svenska / Suomi", "no": "Norsk", "dk": "Dansk", "cz": "\u010ce\u0161tina",
          "hu": "Magyar", "tr": "T\u00fcrk\u00e7e", "ru": "\u0420\u0443\u0441\u0441\u043a\u0438\u0439"}

# The mouse: the text box of each part [x, y, w, h], the end of its line on the mouse [x, y] and the shapes of the drawing
# [part, x, y, w, h, corner radii top left, top right, bottom right, bottom left] ("" = only drawn).
MOUSE = {
    "width": 18.4, "height": 7.6,
    "parts": [
        {"id": "MOUSE_BTN1", "name": "Left button", "short": "Left", "box": [0, 0.3, 6, 1.3], "spot": [7.9, 1.6]},
        {"id": "MOUSE_BTN5", "name": "Side button, front", "short": "5", "box": [0, 2.1, 6, 1.3], "spot": [7.15, 3.3]},
        {"id": "MOUSE_BTN4", "name": "Side button, back", "short": "4", "box": [0, 3.9, 6, 1.3], "spot": [7.15, 4.55]},
        {"id": "MOUSE_X", "name": "Move left and right", "short": "\u2194", "axis": True, "box": [0, 5.7, 6, 1.3], "spot": [8.5, 5.9]},
        {"id": "MOUSE_BTN2", "name": "Right button", "short": "Right", "box": [12.4, 0.3, 6, 1.3], "spot": [10.5, 1.6]},
        {"id": "MOUSE_WHEEL_UP", "name": "Wheel up", "short": "\u2191", "box": [12.4, 1.68, 6, 0.95], "spot": [9.2, 1.3]},
        {"id": "MOUSE_BTN3", "name": "Press the wheel", "short": "Wheel", "box": [12.4, 2.71, 6, 0.95], "spot": [9.2, 2.05]},
        {"id": "MOUSE_WHEEL_DOWN", "name": "Wheel down", "short": "\u2193", "box": [12.4, 3.74, 6, 0.95], "spot": [9.2, 2.8]},
        {"id": "MOUSE_WHEEL", "name": "Turn the wheel (axis)", "short": "\u21c5", "axis": True, "box": [12.4, 4.77, 6, 0.85]},
        {"id": "MOUSE_Y", "name": "Move forward and back", "short": "\u2195", "axis": True, "box": [12.4, 5.7, 6, 1.3], "spot": [9.9, 5.9]},
        *[{"id": "MOUSE_BTN%d" % n, "name": "Button %d" % n, "short": str(n), "optional": True, "box": [0 if n % 2 == 0 else 12.4, round(7.3 + 1.6 * ((n - 4) // 2 - (n % 2 == 0)), 2), 6, 1.3]}
          for n in range(6, 13)],
    ],
    "shapes": [
        ["", 7.05, 0.2, 4.3, 7.0, 2.1, 2.1, 2.15, 2.15],
        ["MOUSE_BTN1", 7.2, 0.35, 1.68, 2.9, 1.6, 0.12, 0.12, 0.12],
        ["MOUSE_BTN2", 9.52, 0.35, 1.68, 2.9, 0.12, 1.6, 0.12, 0.12],
        ["MOUSE_WHEEL_UP", 8.98, 1.0, 0.44, 0.6, 0.22, 0.22, 0.06, 0.06],
        ["MOUSE_BTN3", 8.98, 1.68, 0.44, 0.74, 0.06, 0.06, 0.06, 0.06],
        ["MOUSE_WHEEL_DOWN", 8.98, 2.5, 0.44, 0.6, 0.06, 0.06, 0.22, 0.22],
        ["MOUSE_BTN5", 6.93, 2.85, 0.36, 0.95, 0.15, 0.08, 0.08, 0.15],
        ["MOUSE_BTN4", 6.93, 4.0, 0.36, 1.1, 0.15, 0.08, 0.08, 0.15],
    ],
}


def compact(value):
    return json.dumps(value, ensure_ascii=False)


if __name__ == "__main__":
    lines = ["{", ' "about": "Made by tools/keyboard/make_keyboards.py. Key places in key units (1 = a letter key): x, y, width, height; the ISO Enter key has a second part.",',
             ' "sizes": [', ",\n".join("  " + compact(s) for s in SIZES), " ],", ' "blocks": {']
    lines += [",\n".join('  %s: {\n%s\n  }' % (compact(n), ",\n".join("   %s: %s" % (compact(k), compact(r)) for k, r in b.items())) for n, b in BLOCKS.items()), " },"]
    lines += [' "scan": ' + compact({k: c for c, k in layout_labels.KEYS.items()}) + ","]
    lines += [' "names": {', ",\n".join("  %s: %s" % (compact(k), compact(a)) for k, a in NAMES.items()), " },"]
    layouts = [{"id": i, "title": TITLES[i], "lang": lang, "shape": s, "names": n, "keys": layout_labels.labels(d)} for i, lang, s, n, d in layout_labels.LAYOUTS]
    lines += [' "layouts": [', ",\n".join("  " + compact(x) for x in layouts), " ],"]
    mouse = {k: v for k, v in MOUSE.items() if k in ("width", "height")}
    lines += [' "mouse": {', '  "width": %s, "height": %s,' % (mouse["width"], mouse["height"]), '  "parts": [', ",\n".join("   " + compact(p) for p in MOUSE["parts"]), "  ],",
              '  "shapes": [', ",\n".join("   " + compact(s) for s in MOUSE["shapes"]), "  ]", " }", "}"]
    text = "\n".join(lines) + "\n"
    json.loads(text)
    TARGET.write_text(text, encoding="utf-8", newline="\n")
    print(TARGET, len(text))
