import sys, pathlib, ctypes
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import run_snapshots as r
from check_snapshots import check
exe, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)

def scale(percent):
    """Windows: the display's scale, by the call its Settings uses. Returns what it says it is."""
    u = ctypes.windll.user32
    paths, modes = ctypes.c_uint32(), ctypes.c_uint32()
    print("sizes", u.GetDisplayConfigBufferSizes(2, ctypes.byref(paths), ctypes.byref(modes)), paths.value, modes.value)
    p, m = (ctypes.c_byte * (72 * paths.value))(), (ctypes.c_byte * (64 * modes.value))()
    print("query", u.QueryDisplayConfig(2, ctypes.byref(paths), p, ctypes.byref(modes), m, None))
    adapter, source = bytes(p)[0:8], bytes(p)[8:12]
    class Head(ctypes.Structure):
        _fields_ = [("type", ctypes.c_int32), ("size", ctypes.c_uint32), ("adapter", ctypes.c_byte * 8), ("id", ctypes.c_byte * 4)]
    class Get(ctypes.Structure):
        _fields_ = [("h", Head), ("min", ctypes.c_int32), ("cur", ctypes.c_int32), ("max", ctypes.c_int32)]
    class Set(ctypes.Structure):
        _fields_ = [("h", Head), ("rel", ctypes.c_int32)]
    def head(kind, size): return Head(kind, size, (ctypes.c_byte * 8).from_buffer_copy(adapter), (ctypes.c_byte * 4).from_buffer_copy(source))
    g = Get(head(-3, ctypes.sizeof(Get)))
    print("get", u.DisplayConfigGetDeviceInfo(ctypes.byref(g)), g.min, g.cur, g.max)
    steps = [100, 125, 150, 175, 200, 225, 250]
    s = Set(head(-4, ctypes.sizeof(Set)), steps.index(percent) + g.min)
    print("set", u.DisplayConfigSetDeviceInfo(ctypes.byref(s)), u.GetDpiForSystem(), flush=True)

win = sys.platform == "win32"
runs = [("zh-dark", "zh", "dark", True, 100), ("en-light-used", "en", "light", True, 100), ("zh-light", "zh", "light", False, 100), ("de-dark", "de", "dark", True, 100)]
if win: runs.append(("zh-dark-125", "zh", "dark", True, 125))
for name, lang, theme, seeded, percent in runs:
    d = out / name; d.mkdir(); data = out / f"{name}-data"
    if percent != 100:
        try: scale(percent)
        except Exception as e: print("scale", repr(e))
    used = name == "en-light-used"
    if seeded: r.seed_sample_data(data, long=used)
    args = [str(exe), "--snapshot-ui", str(d), "--lang", lang, "--" + theme, "--demo", "--bottom"]
    if used: args += ["--history-long", "--crowded"]
    errors, hung = r.run_app(args, r.scenario_env(data, seeded), d, "process.log", timeout=600)
    try: errors += check(d, lang, False, used=used)
    except Exception as e: errors.append(repr(e))
    print(name, len(list(d.glob("*.png"))), *errors, sep="\n  ", flush=True)
