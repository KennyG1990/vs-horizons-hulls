"""Whether every mod of a test world is really there. The game goes on without a mod that it could not load, and then the checks say nothing about it."""
import json, re, zipfile
def missing(log, mods):
    """What a log of the game, read after its start, says about the mods in a folder that did not load. Empty when all of them did."""
    out = []; said = re.search(r"Mods, sorted by dependency: (.*)", log); there = {m.strip() for m in said[1].split(",")} if said else None
    if there is None: return ["the log does not say which mods there are"]
    for f in sorted(mods.glob("*.zip")):
        with zipfile.ZipFile(f) as z: mod = json.loads(z.read("modinfo.json").decode("utf-8-sig"))["modid"]
        why = [l.split("] ", 2)[-1] for l in log.splitlines() if f"[{mod}]" in l and re.search(r"Exception|could not load|declared as code mod", l, re.I) and re.search(r"load|retrieve all types", l)]
        if mod not in there: out.append(f"{mod} ({f.name}) is not in the list of mods")
        elif why: out.append(f"{mod} ({f.name}): {next((l for l in why if 'Could not load' in l), why[0])[:200]}")
    return out
