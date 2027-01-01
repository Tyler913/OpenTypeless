import sys, subprocess, pathlib
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import run_snapshots as r
from check_snapshots import check
exe, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
for name, lang, theme, seeded in [("en-light-used","en","light",True),("en-light","en","light",False),("en-dark","en","dark",True),("zh-light","zh","light",False),("de-dark","de","dark",True)]:
    d = out / name; d.mkdir(); data = out / f"{name}-data"
    used = name == "en-light-used"
    if seeded: r.seed_sample_data(data, long=used)
    args = [str(exe), "--snapshot-ui", str(d), "--lang", lang, "--" + theme, "--demo", "--bottom"]
    errors, hung = r.run_app(args, r.scenario_env(data, seeded), d, "process.log", timeout=420)
    try: errors += check(d, lang, False, used=used)
    except Exception as e: errors.append(repr(e))
    print(name, len(list(d.glob("*.png"))), *errors, sep="\n  ", flush=True)
