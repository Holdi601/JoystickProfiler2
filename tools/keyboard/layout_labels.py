"""Key labels per keyboard layout for DB/Keyboard/keyboards.json ("layouts").

Reads the character tables of Windows' own layout files (System32\\KBD*.DLL) and prints, per layout, what is printed on
each character key (JoyPro's key id: label). Loads the files as data libraries only; the PC's keyboard settings stay as
they are. Run it again only when a layout is added (make_keyboards.py calls it).
"""
import ctypes as C

KEYS = {0x29: "Grave", 0x02: "D1", 0x03: "D2", 0x04: "D3", 0x05: "D4", 0x06: "D5", 0x07: "D6", 0x08: "D7", 0x09: "D8",
        0x0A: "D9", 0x0B: "D0", 0x0C: "Minus", 0x0D: "Equals", 0x1A: "LeftBracket", 0x1B: "RightBracket", 0x27: "Semicolon",
        0x28: "Apostrophe", 0x2B: "Backslash", 0x56: "Oem102", 0x33: "Comma", 0x34: "Period", 0x35: "Slash"}
KEYS.update({sc: c for row, first in (("QWERTYUIOP", 0x10), ("ASDFGHJKL", 0x1E), ("ZXCVBNM", 0x2C)) for sc, c in enumerate(row, first)})

# id, Windows language id (the low word of the layout), shape, name of the names table, file
LAYOUTS = [("us", 0x0409, "ansi", "en", "US"), ("uk", 0x0809, "iso", "en", "UK"), ("de", 0x0407, "iso", "de", "GR"),
           ("ch", 0x0807, "iso", "de", "SG"), ("fr", 0x040C, "iso", "fr", "FR"), ("be", 0x080C, "iso", "fr", "BE"),
           ("es", 0x040A, "iso", "es", "SP"), ("it", 0x0410, "iso", "it", "IT"), ("pt", 0x0816, "iso", "en", "PO"),
           ("br", 0x0416, "iso", "en", "BR"), ("se", 0x041D, "iso", "en", "SW"), ("no", 0x0414, "iso", "en", "NO"),
           ("dk", 0x0406, "iso", "en", "DA"), ("cz", 0x0405, "iso", "en", "CZ"), ("hu", 0x040E, "iso", "en", "HU"),
           ("tr", 0x041F, "iso", "en", "TUQ"), ("ru", 0x0419, "ansi", "en", "RU")]


class Tables(C.Structure):
    _fields_ = [("mods", C.c_void_p), ("chars", C.c_void_p), ("dead", C.c_void_p), ("names", C.c_void_p), ("ext", C.c_void_p),
                ("deadnames", C.c_void_p), ("vsc", C.POINTER(C.c_ushort)), ("max", C.c_ubyte)]


class CharTable(C.Structure):
    _fields_ = [("rows", C.c_void_p), ("n", C.c_ubyte), ("size", C.c_ubyte)]


def labels(dll):
    lib = C.WinDLL("KBD" + dll + ".DLL")
    lib.KbdLayerDescriptor.restype = C.POINTER(Tables)
    t = lib.KbdLayerDescriptor().contents
    chars = {}
    table = t.chars
    while True:
        ct = CharTable.from_address(table)
        if not ct.rows:
            break
        row = ct.rows
        while True:
            vk = C.c_ubyte.from_address(row).value
            if vk == 0:
                break
            w = [C.c_ushort.from_address(row + 2 + 2 * i).value for i in range(min(2, ct.n))]
            if vk != 0xFF:
                following = row + ct.size
                w = [C.c_ushort.from_address(following + 2 + 2 * i).value if c == 0xF001 else c for i, c in enumerate(w)]
                chars.setdefault(vk, ["" if c >= 0xF000 or c < 33 else chr(c) for c in w] + [""])
            row += ct.size
        table += C.sizeof(CharTable)
    out = {}
    for sc, key in KEYS.items():
        vk = t.vsc[sc] & 0xFF if sc < t.max else 0
        base, shift = (chars.get(vk) or ["", ""])[:2]
        label = shift if shift.isdigit() else base.upper() if len(base.upper()) == 1 and base != "\u00b5" else base
        if dll == "TUQ" and base == "i":
            label = "\u0130"
        if label and label != (key[1:] if key[0] == "D" and len(key) == 2 else key):
            out[key] = label
    return out
