#!/usr/bin/env python
"""Layering tests on the rendered files (run after generate.py).

1. Stack test: every frequently repeating sound is played 24 times within one second with
   random variation, pitch, level and timing. A sound that is fine alone can turn harsh or
   boomy in a crowd; the table shows the spectrum balance and crest factor of the pile.
2. Battle mix: six seconds of a late-game fight (about 60 sound events per second requested),
   pushed through the same rules the client is asked to implement: per-category voice limit,
   per-id cooldown, category volume, random pitch. Written to out/audio/stack_battle.wav for a
   human to listen to, and drawn to previews/stack_battle.png.
3. Key test: all tonal Verdant unit sounds at once; how much of the tonal energy sits on the
   notes of D major pentatonic.

    python art/audio/stacktest.py
"""
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from lwsynth import analysis as A  # noqa: E402
from lwsynth.core import SR, db2lin, lin2db, rng_for  # noqa: E402
from lwsynth.fx import resample, limiter  # noqa: E402
from lwsynth.registry import OUT_DIR, PREVIEW_DIR, ROOT  # noqa: E402
from lwsynth.wavio import read_wav, write_wav  # noqa: E402


def load_manifest():
    with open(os.path.join(OUT_DIR, "manifest.json"), encoding="utf-8") as f:
        return json.load(f)


_cache = {}


def wav(rel):
    if rel not in _cache:
        _cache[rel] = read_wav(os.path.join(OUT_DIR, rel.replace("/", os.sep)))[0]
    return _cache[rel]


def play(rng, snd, cat):
    """One playback as the client would do it: random variation, random pitch."""
    x = wav(snd["files"][int(rng.integers(len(snd["files"])))])
    if x.ndim == 2:
        x = x.mean(axis=1)
    st = snd["pitch_semitones"]
    if st:
        x = resample(x, 2.0 ** (rng.uniform(-st, st) / 12.0))
    return x


def stack(rng, snd, cat, plays=24, window=1.0):
    out = np.zeros(int((window + 3.0) * SR))
    for _ in range(plays):
        x = play(rng, snd, cat) * db2lin(rng.uniform(-12.0, 0.0))  # distance
        i = int(rng.uniform(0, window) * SR)
        out[i:i + len(x)] += x[: len(out) - i]
    last = np.nonzero(np.abs(out) > 1e-4)[0]
    return out[: last[-1] + 1] if len(last) else out[:SR]


def main():
    man = load_manifest()
    cats, sounds = man["categories"], man["sounds"]
    lines = ["STACK TEST: 24 plays in 1 s, random variation/pitch/level",
             f"{'id':28s} {'alone':>21s}   {'stacked':>21s}  crest  peak",
             f"{'':28s} {'low/lmid/mid/hmid/hi':>21s}   {'low/lmid/mid/hmid/hi':>21s}   dB    dBFS"]
    cells = []
    worst = []
    for sid, snd in sounds.items():
        if snd["category"] not in ("combat_hit", "combat_attack", "unit_death"):
            continue
        rng = rng_for("stack_" + sid)
        one = A.metrics(wav(snd["files"][0]))
        s = stack(rng, snd, cats[snd["category"]])
        m = A.metrics(s)

        def bands(q):
            return f"{q['low'] * 100:3.0f}/{q['lowmid'] * 100:3.0f}/{q['mid'] * 100:3.0f}/{q['highmid'] * 100:3.0f}/{q['high'] * 100:2.0f}"

        lines.append(f"{sid:28s} {bands(one):>21s}   {bands(m):>21s}  {m['crest_db']:5.1f} {m['peak_db']:5.1f}")
        worst.append((m["highmid"], sid))
        cells.append(A.cell(s / max(1.0, np.max(np.abs(s))), sid + " X24",
                            f"HIGHMID {m['highmid'] * 100:.0f}% LOW {m['low'] * 100:.0f}% CREST {m['crest_db']:.0f} PK {m['peak_db']:.1f}"))
    worst.sort(reverse=True)
    lines.append("")
    lines.append("most 2-6 kHz energy when stacked: " + ", ".join(f"{s} {h * 100:.0f}%" for h, s in worst[:5]))
    for p in range(0, len(cells), 24):
        A.contact_sheet(os.path.join(PREVIEW_DIR, f"stack_{p // 24 + 1:02d}.png"), cells[p:p + 24], 4)

    # ---- battle mix --------------------------------------------------------------------
    rng = rng_for("battle")
    dur = 6.0
    weights = {"combat_hit": 0.42, "combat_attack": 0.36, "unit_death": 0.08, "unit_spawn": 0.06, "ability": 0.05,
               "heavy": 0.02, "economy": 0.01}
    by_cat = {c: [s for s in sounds.values() if s["category"] == c] for c in weights}
    names = {id(v): k for k, v in sounds.items()}
    out = np.zeros(int((dur + 4.0) * SR))
    active = {c: [] for c in weights}  # end times of playing voices
    last_start = {}
    asked = played = 0
    t = 0.0
    while t < dur:
        t += rng.exponential(1.0 / 60.0)
        asked += 1
        c = rng.choice(list(weights), p=np.array(list(weights.values())) / sum(weights.values()))
        snd = by_cat[c][int(rng.integers(len(by_cat[c])))]
        cat = cats[c]
        active[c] = [e for e in active[c] if e > t]
        key = names[id(snd)]
        if len(active[c]) >= cat["max_voices"] or t - last_start.get(key, -9.0) < cat["cooldown_ms"] / 1000.0:
            continue
        x = play(rng, snd, cat) * db2lin(cat["volume_db"] + rng.uniform(-10.0, 0.0))
        i = int(t * SR)
        out[i:i + len(x)] += x[: len(out) - i]
        active[c].append(t + len(x) / SR)
        last_start[key] = t
        played += 1
    out = out[: int((dur + 1.5) * SR)]
    m = A.metrics(out)
    lines += ["", f"BATTLE MIX: {asked} events requested in {dur:.0f} s, {played} played after voice limits and cooldowns",
              f"  peak {m['peak_db']:.1f} dBFS before the master limiter, loudest 200 ms {m['lufs']:.1f} LUFS, "
              f"integrated {A.loudness_integrated(out):.1f} LUFS, crest {m['crest_db']:.1f} dB",
              f"  spectrum low/lowmid/mid/highmid/high = {m['low'] * 100:.0f}/{m['lowmid'] * 100:.0f}/{m['mid'] * 100:.0f}/"
              f"{m['highmid'] * 100:.0f}/{m['high'] * 100:.0f} %, centroid {m['centroid']:.0f} Hz"]
    os.makedirs(os.path.join(ROOT, "out", "audio"), exist_ok=True)
    write_wav(os.path.join(ROOT, "out", "audio", "stack_battle.wav"), limiter(out, -1.0))
    A.big_spectrogram(os.path.join(PREVIEW_DIR, "stack_battle.png"), out / max(1.0, np.max(np.abs(out))),
                      "BATTLE MIX 6 S (VOICE LIMITS APPLIED)")

    # ---- key test ----------------------------------------------------------------------
    rng = rng_for("key")
    mix = np.zeros(4 * SR)
    for sid, snd in sounds.items():
        if snd["tonal"] and snd["family"] == "units_verdant":
            for rel in snd["files"]:
                x = wav(rel)
                i = int(rng.uniform(0, 1.0) * SR)
                mix[i:i + len(x)] += x[: len(mix) - i]
    P = np.abs(np.fft.rfft(mix * np.hanning(len(mix)))) ** 2
    f = np.fft.rfftfreq(len(mix), 1.0 / SR)
    sel = (f > 100) & (f < 4000)
    P, f = P[sel], f[sel]
    # tonal peaks only: bins well above the local floor
    k = 200
    floor = np.convolve(P, np.ones(k) / k, mode="same")
    tonal = P > 8.0 * floor
    semis = 12 * np.log2(f / 440.0) + 69
    near = np.round(semis)
    dev = np.abs(semis - near) * 100
    pc = (near.astype(int)) % 12
    names12 = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
    tot = P[tonal].sum() + 1e-20
    share = {names12[i]: P[tonal & (pc == i) & (dev < 35)].sum() / tot for i in range(12)}
    off = P[tonal & (dev >= 35)].sum() / tot
    in_key = sum(share[n] for n in ("D", "E", "F#", "A", "B"))
    lines += ["", "KEY TEST: every tonal Verdant unit sound at once (tonal peaks 100-4000 Hz)",
              "  " + "  ".join(f"{n} {v * 100:.0f}%" for n, v in share.items() if v > 0.004),
              f"  on D major pentatonic (D E F# A B): {in_key * 100:.0f}%   between notes (glides, bell-like partials): {off * 100:.0f}%"]
    text = "\n".join(lines) + "\n"
    with open(os.path.join(PREVIEW_DIR, "stack_report.txt"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(text)
    print(text)


if __name__ == "__main__":
    main()
