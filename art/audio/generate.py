#!/usr/bin/env python
"""Regenerate every Lane Wars sound, the manifest, the QA report and the preview sheets.

    python art/audio/generate.py                 # everything (deterministic)
    python art/audio/generate.py --only heal     # ids containing 'heal'
    python art/audio/generate.py --family combat # one family (module in sounds/)
    python art/audio/generate.py --jobs 4 --no-sheets

Needs only Python 3 + numpy (Blender's bundled interpreter works):
    D:/tools/blender-4.5.18-windows-x64/4.5/python/bin/python.exe -B art/audio/generate.py
"""
import argparse
import importlib
import json
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

FAMILIES = ["combat", "units_highmark", "units_verdant", "buildings", "ui", "ambience", "music"]


def load():
    from lwsynth import registry
    for f in FAMILIES:
        importlib.import_module("sounds." + f)
    return registry


def _task(args):
    sid, v, want_cell = args
    reg = load()
    from lwsynth import analysis as A
    from lwsynth.wavio import write_wav
    sd = reg.SOUNDS[sid]
    t0 = time.time()
    x = reg.render(sid, v)
    rel = sd.files()[v]
    path = os.path.join(reg.OUT_DIR, rel.replace("/", os.sep))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    write_wav(path, x, loop=sd.loop)
    m = A.metrics(x, loop=sd.loop or reg.CATEGORIES[sd.cat]["integrated"])
    if sd.loop:
        m["seam_jump"], m["seam_level_db"], m["seam_click_db"] = A.loop_seam(x)
    m["bytes"] = os.path.getsize(path)
    m["secs"] = time.time() - t0
    cell = None
    if want_cell:
        info = (f"{m['dur'] * 1000:.0f}MS PK{m['peak_db']:.1f} L{m['lufs']:.1f} C{m['centroid']:.0f}"
                f" A{m['attack_ms']:.0f} B{m['low'] * 100:.0f}/{m['lowmid'] * 100:.0f}/{m['mid'] * 100:.0f}"
                f"/{m['highmid'] * 100:.0f}/{m['high'] * 100:.0f}")
        cell = A.cell(x, os.path.basename(rel)[:-4], info)
        if sd.loop:
            sinfo = (f"LAST 1.5 S + FIRST 1.5 S  JUMP {m['seam_jump']:.2f}X  CLICK {m['seam_click_db']:+.1f}DB"
                     f"  LEVEL {m['seam_level_db']:+.1f}DB")
            seam = A.cell(A.seam_view(x), sd.id + " SEAM", sinfo)
            return sid, v, rel, m, (cell, seam)
    return sid, v, rel, m, cell


def qa(reg, metrics):
    """Automatic checks. Returns (errors, warnings) as lists of strings."""
    errs, warns = [], []
    for sid, sd in reg.SOUNDS.items():
        c = reg.CATEGORIES[sd.cat]
        target = sd.lufs if sd.lufs is not None else c["lufs"]
        for rel in sd.files():
            m = metrics.get(rel)
            if m is None:
                errs.append(f"{rel}: not rendered")
                continue
            if m["peak_db"] > c["peak"] + 0.15:
                errs.append(f"{rel}: peak {m['peak_db']:.1f} dBFS above ceiling {c['peak']}")
            if m["dc"] > 0.002:
                errs.append(f"{rel}: DC offset {m['dc']:.4f}")
            if not sd.loop:
                if m["head"] > 0.01:
                    errs.append(f"{rel}: starts at {m['head']:.3f} (click)")
                if m["tail_db"] > -48.0:
                    errs.append(f"{rel}: last 10 ms at {m['tail_db']:.0f} dBFS (cut-off tail)")
            else:
                if m["seam_jump"] > 2.0:
                    errs.append(f"{rel}: loop seam jump {m['seam_jump']:.1f}x the normal step")
                if m.get("seam_click_db", 0.0) > 6.0:
                    errs.append(f"{rel}: click at the loop seam ({m['seam_click_db']:+.1f} dB of high-frequency energy)")
                if abs(m["seam_level_db"]) > 6.0 and sd.cat in ("ambience",):
                    warns.append(f"{rel}: level differs {m['seam_level_db']:.1f} dB across the loop seam")
            if m["lufs"] > target + 0.6:
                errs.append(f"{rel}: {m['lufs']:.1f} LUFS, louder than target {target}")
            if m["lufs"] < target - 3.0:
                warns.append(f"{rel}: {m['lufs']:.1f} LUFS, {target - m['lufs']:.1f} dB under target (peak-limited)")
            if m["dominant"] > 0.93:
                warns.append(f"{rel}: {m['dominant'] * 100:.0f}% of the energy in one partial (bare tone?)")
            if m["flatness"] > 0.55 and m["crest_db"] < 12.0 and sd.cat != "ambience":
                warns.append(f"{rel}: spectral flatness {m['flatness']:.2f} (bare noise?)")
            if sd.cat in ("combat_hit", "combat_attack"):
                if m["highmid"] > 0.40:
                    warns.append(f"{rel}: {m['highmid'] * 100:.0f}% of energy in 2-6 kHz (harsh when stacked)")
                if m["dur"] > 0.75:
                    warns.append(f"{rel}: {m['dur']:.2f} s is long for a repeating combat sound")
    return errs, warns


def write_manifest(reg, metrics):
    cats = {}
    for k, c in reg.CATEGORIES.items():
        cats[k] = {"bus": c["bus"], "positional": not c["stereo"], "volume_db": c["volume_db"],
                   "pitch_semitones": c["pitch"], "max_voices": c["voices"], "cooldown_ms": c["cooldown_ms"],
                   "ref_distance_m": c["ref_m"], "max_distance_m": c["max_m"], "target_lufs": c["lufs"]}
    sounds = {}
    for sid in sorted(reg.SOUNDS):
        sd = reg.SOUNDS[sid]
        c = reg.CATEGORIES[sd.cat]
        files = sd.files()
        durs = [metrics[f]["dur"] for f in files if f in metrics]
        pitch = 0.0 if (sd.tonal or sd.loop) else (sd.pitch if sd.pitch is not None else c["pitch"])
        sounds[sid] = {"category": sd.cat, "family": sd.family, "files": files, "loop": sd.loop,
                       "tonal": sd.tonal, "pitch_semitones": pitch,
                       "length_ms": int(round(1000 * max(durs))) if durs else 0,
                       "trigger": sd.trigger}
    from sounds import mapping
    missing = sorted(i for i in mapping.referenced_ids() if i not in reg.SOUNDS)
    if missing:
        raise SystemExit(f"sounds/mapping.py refers to unknown sound ids: {missing}")
    doc = {"version": 1, "sample_rate": 44100, "generator": "art/audio/generate.py",
           "categories": cats, "sounds": sounds, "units": mapping.UNITS, "buildings": mapping.BUILDINGS,
           "impact_by_material": mapping.IMPACTS, "events": mapping.EVENTS}
    with open(os.path.join(reg.OUT_DIR, "manifest.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, indent=1)
        f.write("\n")


def write_doc_table(reg, metrics):
    """Rewrite the generated sound list in docs/AUDIO.md (between the BEGIN/END markers)."""
    path = os.path.join(reg.ROOT, "docs", "AUDIO.md")
    if not os.path.exists(path):
        return
    lines = []
    titles = {"combat": "Combat (generic, by attack type and material)", "units_highmark": "Highmark units",
              "units_verdant": "Verdant Choir units", "buildings": "Buildings and castles",
              "ui": "Economy, interface and stingers", "ambience": "Ambience", "music": "Music (optional)"}
    for fam in FAMILIES:
        ids = [s for s in reg.SOUNDS if reg.SOUNDS[s].family == fam]
        if not ids:
            continue
        lines += ["", f"### {titles.get(fam, fam)}", "",
                  "| Id | Files | Category | Length | Level | Pitch | Trigger | What you hear |",
                  "|---|---|---|---|---|---|---|---|"]
        for sid in ids:
            sd = reg.SOUNDS[sid]
            c = reg.CATEGORIES[sd.cat]
            fs = sd.files()
            ms = [metrics[f] for f in fs if f in metrics]
            if not ms:
                continue
            d0, d1 = min(m["dur"] for m in ms), max(m["dur"] for m in ms)
            length = f"{d1:.2f} s" if d1 - d0 < 0.015 else f"{d0:.2f}-{d1:.2f} s"
            lufs = sum(m["lufs"] for m in ms) / len(ms)
            name = fs[0] if len(fs) == 1 else f"{fs[0][:-6]}01..{len(fs):02d}.wav"
            pitch = 0.0 if (sd.tonal or sd.loop) else (sd.pitch if sd.pitch is not None else c["pitch"])
            ptxt = "fixed (in key)" if sd.tonal else ("fixed" if pitch == 0 else f"+-{pitch:g} st")
            flags = " loop" if sd.loop else ""
            lines.append(f"| `{sid}` | `{name}` ({len(fs)}) | {sd.cat}{flags} | {length} | {lufs:.0f} LUFS | {ptxt} | "
                         f"{sd.trigger} | {sd.desc} |")
    with open(path, encoding="utf-8") as f:
        doc = f.read()
    a, b = "<!-- BEGIN SOUND TABLE (generated by art/audio/generate.py) -->", "<!-- END SOUND TABLE -->"
    if a in doc and b in doc:
        doc = doc[: doc.index(a) + len(a)] + "\n" + "\n".join(lines) + "\n\n" + doc[doc.index(b):]
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(doc)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--only", default=None, help="render only ids containing this text")
    ap.add_argument("--family", default=None, help="render only this family (module name)")
    ap.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 4) - 4))
    ap.add_argument("--no-sheets", action="store_true")
    ap.add_argument("--table", action="store_true", help="print the metrics of every rendered file")
    args = ap.parse_args()

    reg = load()
    from lwsynth import analysis as A
    ids = [s for s in reg.SOUNDS if (not args.only or args.only in s)
           and (not args.family or reg.SOUNDS[s].family == args.family)]
    partial = bool(args.only or args.family)
    tasks = [(sid, v, not args.no_sheets) for sid in ids for v in range(reg.SOUNDS[sid].n)]
    t0 = time.time()
    if args.jobs > 1 and len(tasks) > 3:
        import multiprocessing as mp
        with mp.Pool(args.jobs) as pool:
            results = pool.map(_task, tasks, chunksize=1)
    else:
        results = [_task(t) for t in tasks]

    os.makedirs(reg.PREVIEW_DIR, exist_ok=True)
    mpath = os.path.join(reg.PREVIEW_DIR, "metrics.json")
    metrics = {}
    if partial and os.path.exists(mpath):
        with open(mpath, encoding="utf-8") as f:
            metrics = json.load(f)
    for sid, v, rel, m, cell in results:
        metrics[rel] = {k: (round(val, 5) if isinstance(val, float) else val) for k, val in m.items() if k != "secs"}
    valid = {f for sd in reg.SOUNDS.values() for f in sd.files()}
    metrics = {k: metrics[k] for k in sorted(metrics) if k in valid}
    with open(mpath, "w", encoding="utf-8", newline="\n") as f:
        json.dump(metrics, f, indent=1)
        f.write("\n")

    if not partial:
        # remove files that no longer belong to a registered sound
        for sub in ("sfx", "ui", "ambience", "music"):
            d = os.path.join(reg.OUT_DIR, sub)
            for name in os.listdir(d) if os.path.isdir(d) else []:
                base = name[:-7] if name.endswith(".import") else name
                if base.endswith(".wav") and f"{sub}/{base}" not in valid:
                    os.remove(os.path.join(d, name))
                    print("removed stale", f"{sub}/{name}")

    if not args.no_sheets:
        by_family = {}
        seams = []
        for sid, v, rel, m, cell in results:
            if isinstance(cell, tuple):
                cell, seam = cell
                seams.append(seam)
            by_family.setdefault(reg.SOUNDS[sid].family, []).append(cell)
        if seams:
            A.contact_sheet(os.path.join(reg.PREVIEW_DIR, "loop_seams.png" if not partial else "_partial_loop_seams.png"),
                            seams, 3)
        for fam, cells in by_family.items():
            if not partial:
                for name in os.listdir(reg.PREVIEW_DIR):
                    if name.startswith(fam + "_") and name.endswith(".png"):
                        os.remove(os.path.join(reg.PREVIEW_DIR, name))
            per = 24
            for p in range(0, len(cells), per):
                name = f"{fam}_{p // per + 1:02d}.png" if not partial else f"_partial_{fam}_{p // per + 1:02d}.png"
                A.contact_sheet(os.path.join(reg.PREVIEW_DIR, name), cells[p:p + per], 4)

    if args.table:
        print(f"{'file':38s} {'ms':>5s} {'peak':>5s} {'lufs':>6s} {'cent':>5s} {'att':>4s}  low/lmid/mid/hmid/high  flat  dom")
        for sid, v, rel, m, cell in results:
            print(f"{os.path.basename(rel)[:-4]:38s} {m['dur'] * 1000:5.0f} {m['peak_db']:5.1f} {m['lufs']:6.1f} "
                  f"{m['centroid']:5.0f} {m['attack_ms']:4.0f}  {m['low'] * 100:3.0f}/{m['lowmid'] * 100:3.0f}/"
                  f"{m['mid'] * 100:3.0f}/{m['highmid'] * 100:3.0f}/{m['high'] * 100:3.0f}       "
                  f"{m['flatness']:.2f} {m['dominant']:.2f}")
    write_manifest(reg, metrics)
    if not partial:
        write_doc_table(reg, metrics)
    errs, warns = qa(reg, metrics) if not partial else qa_partial(reg, metrics, ids)
    total = sum(m["bytes"] for m in metrics.values())
    lines = [f"sounds: {len(reg.SOUNDS)} ids, {len(valid)} files, {total / 1e6:.1f} MB",
             f"errors: {len(errs)}  warnings: {len(warns)}"]
    lines += ["ERROR " + e for e in errs] + ["warn  " + w for w in warns]
    if not partial:
        with open(os.path.join(reg.PREVIEW_DIR, "qa_report.txt"), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines) + "\n")
    print("\n".join(lines))
    slow = sorted(results, key=lambda r: -r[3]["secs"])[:5]
    print(f"rendered {len(tasks)} files in {time.time() - t0:.1f} s; slowest: "
          + ", ".join(f"{r[2]} {r[3]['secs']:.1f}s" for r in slow))
    return 1 if errs else 0


def qa_partial(reg, metrics, ids):
    errs, warns = qa(reg, metrics)
    keep = tuple(f"/{i}" for i in ids)

    def mine(s):
        name = s.split(":")[0]
        return any(k + "_" in name or k + "." in name for k in keep)

    return [e for e in errs if mine(e)], [w for w in warns if mine(w)]


if __name__ == "__main__":
    sys.exit(main())
