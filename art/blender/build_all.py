"""Rebuild every model, preview and check.

    python art/blender/build_all.py [options] [asset ids ...]
    blender --background --python art/blender/build_all.py -- [options] [ids ...]

  --jobs N       Blender processes in parallel (default 4)
  --quick        only the beauty and game-size previews
  --no-preview   export .glb + .meta.json only
  --no-verify    skip the re-import check
  --no-lineup    skip the all-assets line-up renders

Each file under art/blender/assets/<kind>/ is one asset and can also be run
on its own:  blender --background --python art/blender/assets/units/militia.py
Exit code 1 if any asset fails its budget or the round-trip check.
"""
import glob
import os
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_BLENDER = 'D:/tools/blender-4.5.18-windows-x64/blender.exe'


def blender_exe():
    if os.environ.get('BLENDER'):
        return os.environ['BLENDER']
    try:
        import bpy
        return bpy.app.binary_path
    except ImportError:
        return DEFAULT_BLENDER


def run_script(script, extra):
    cmd = [blender_exe(), '--background', '--python', script]
    if extra:
        cmd += ['--'] + extra
    t0 = time.time()
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                       errors='replace')
    keep = [l for l in p.stdout.splitlines()
            if l.startswith(('ASSET', 'VERIFY')) or 'Traceback' in l or 'Error' in l]
    ok = p.returncode == 0 and not any(l.startswith('ASSET_ERROR') or 'Traceback' in l for l in keep)
    if script.endswith('verify_glb.py'):
        ok = ok and any(l.startswith('VERIFY_SUMMARY') and l.endswith(' 0 failed') for l in keep)
    elif 'assets' in script:
        ok = ok and any(l.startswith('ASSET_DONE') for l in keep)
    return script, ok, keep, time.time() - t0, p.stdout


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
    jobs = 4
    if '--jobs' in argv:
        i = argv.index('--jobs')
        jobs = int(argv[i + 1])
        del argv[i:i + 2]
    flags = [a for a in argv if a in ('--quick', '--no-preview', '--force')]
    ids = [a for a in argv if not a.startswith('--')]
    scripts = sorted(glob.glob(os.path.join(HERE, 'assets', '*', '*.py')))
    scripts = [s for s in scripts if not os.path.basename(s).startswith('_')]
    if ids:
        scripts = [s for s in scripts if os.path.splitext(os.path.basename(s))[0] in ids]
    # the militia is the size reference in building previews: build it first
    first = [s for s in scripts if os.path.basename(s) == 'militia.py']
    rest = [s for s in scripts if s not in first]
    t0 = time.time()
    results = [run_script(s, flags) for s in first]
    with ThreadPoolExecutor(max_workers=max(1, jobs)) as ex:
        results += list(ex.map(lambda s: run_script(s, flags), rest))
    failed = 0
    for script, ok, keep, dt, out in results:
        name = os.path.relpath(script, HERE).replace('\\', '/')
        head = [l for l in keep if l.startswith('ASSET ')]
        print('%-4s %-40s %5.1fs  %s' % ('ok' if ok else 'FAIL', name, dt,
                                         head[0][6:] if head else ''))
        for l in keep:
            if l.startswith(('ASSET_WARN', 'ASSET_ERROR')) or 'Traceback' in l or 'Error' in l:
                print('       ' + l)
        if not ok:
            failed += 1
            print('\n'.join('       | ' + l for l in out.splitlines()[-12:]))
    if '--no-verify' not in argv:
        script, ok, keep, dt, out = run_script(os.path.join(HERE, 'verify_glb.py'), ids)
        for l in keep:
            print(l)
        if not ok:
            failed += 1
    if '--no-lineup' not in argv and '--no-preview' not in argv and not ids:
        script, ok, keep, dt, out = run_script(os.path.join(HERE, 'render_lineup.py'), [])
        print('%-4s render_lineup.py %5.1fs' % ('ok' if ok else 'FAIL', dt))
        if not ok:
            failed += 1
            print('\n'.join('       | ' + l for l in out.splitlines()[-12:]))
    print('build_all: %d assets, %d failures, %.0f s' % (len(results), failed, time.time() - t0))
    sys.exit(1 if failed else 0)


if __name__ == '__main__':
    main()
