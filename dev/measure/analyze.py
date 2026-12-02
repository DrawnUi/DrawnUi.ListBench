#!/usr/bin/env python3
"""Scores ListBench runs from the frames the phone presented, the same way for every app.

  analyze.py run <run dir>          one JSON line: the run's numbers
  analyze.py summary <results.jsonl> median and range per app and check, runs flagged by the phone's state left out

A run dir (dev/measure.sh) holds log.txt (the app's "LISTBENCH" lines), sf.txt (SurfaceFlinger --latency polls of the
app's layers), env.txt (phone state before the run, PSS after it) and, for pages in Chrome, frames.txt (the frames
Chrome presented, from its own trace, in the same rows: Chrome's SurfaceControl layers are not in --latency).

- Clock: the actual present time of every frame (2nd column of --latency), all on CLOCK_MONOTONIC; the apps only log
  moments ("LISTBENCH mark <name> t=<ns>") on that clock (browser pages: wall clock, mapped with the phone's offset).
- Scored layer: the app's layer that presented the most frames while scored.
- Late frame: a gap between two presents over 1.5x the refresh period (16.7 ms at 90 Hz).
- Frames of a window: the frames the app queued inside it (1st column of --latency, the buffer's queue time), so a
  deeper or shallower frame queue does not move frames in or out; gaps are between their presents.
- List check: the window from scroll-start to scroll-end. Feed check: the windows while the list moves (move-on to
  move-off, from the list's own scroll state); gaps while it rests are not frames anyone waits for.
- Rows on screen after reload: bind to the first present whose buffer was queued after the start of the first frame
  that shows rows (the app's "rows" mark); median of the warm runs.
"""
import json
import re
import statistics
import sys
from collections import defaultdict
from pathlib import Path

INT64_MAX = 2**63 - 1


def read_env(d):
    env = {}
    p = d / 'env.txt'
    if p.exists():
        for line in p.read_text().splitlines():
            if '=' in line:
                k, v = line.split('=', 1)
                env[k.strip()] = v.strip()
    return env


def read_marks(d, offset):
    marks = []
    for line in (d / 'log.txt').read_text(errors='replace').splitlines():
        m = re.search(r'LISTBENCH mark (\S+) t=(-?\d+)(.*)', line)
        if not m:
            continue
        t = int(m.group(2))
        if t > 10**17:  # wall clock (browser): onto the monotonic clock
            t -= offset
        marks.append((m.group(1), t, dict(re.findall(r'(\w+)=(\S+)', m.group(3)))))
    return marks


def read_sf(d):
    """{layer: {present: queued}}, [(layer, [presents of one poll])], refresh period in ns."""
    layers, polls, period = defaultdict(dict), [], None
    layer, first = None, False
    text = (d / 'sf.txt').read_text(errors='replace')
    if (d / 'frames.txt').exists():
        text += '\n' + (d / 'frames.txt').read_text(errors='replace')
    for line in text.splitlines():
        if line.startswith('### '):
            layer, first = line[4:].strip(), True
            polls.append((layer, []))
            continue
        parts = line.split()
        if first and len(parts) == 1 and parts[0].isdigit():
            period = period or int(parts[0])
            first = False
            continue
        if len(parts) == 3 and all(p.lstrip('-').isdigit() for p in parts):
            queued, present = int(parts[0]), int(parts[1])
            if present <= 0 or present >= INT64_MAX or queued <= 0:  # fence still pending
                continue
            layers[layer][present] = queued
            polls[-1][1].append(present)
    return layers, polls, period or 11_111_111


def at(sorted_values, q):
    return sorted_values[min(len(sorted_values) - 1, int(q * len(sorted_values)))] if sorted_values else 0


def intervals(marks, on, off, start, end):
    """Pairs of on/off marks, clipped to [start, end]; one still open at the end closes there."""
    out, opened = [], None
    for name, t, _ in sorted(marks, key=lambda m: m[1]):
        if name == on and opened is None:
            opened = t
        elif name == off and opened is not None:
            out.append((opened, t))
            opened = None
    if opened is not None:
        out.append((opened, end))
    return [(max(a, start), min(b, end)) for a, b in out if min(b, end) > max(a, start)]


def score(frames, windows):
    """frames: {present: queued}. Frames queued inside the windows, and the gaps between their presents in ms."""
    count, gaps = 0, []
    for on, off in windows:
        ps = sorted(p for p, q in frames.items() if on <= q <= off)
        count += len(ps)
        gaps += [(b - a) / 1e6 for a, b in zip(ps, ps[1:])]
    return count, gaps


def lost_polls(polls, layer, windows):
    """Polls of the scored layer that do not overlap the previous one while it was scored: frames may be missing."""
    lost, previous = 0, None
    for name, ps in polls:
        if name != layer or not ps:
            continue
        if previous and min(ps) > max(previous) and any(a < min(ps) and b > max(previous) for a, b in windows):
            lost += 1
        previous = ps
    return lost


def covered(polls, layer):
    """Spans of time whose every present of the layer is known: one poll holds the frames since its oldest one, and
    polls that overlap join into one span."""
    spans = []
    for name, ps in polls:
        if name == layer and ps:
            spans.append([min(ps), max(ps)])
    merged = []
    for a, b in sorted(spans):
        if merged and a <= merged[-1][1]:
            merged[-1][1] = max(merged[-1][1], b)
        else:
            merged.append([a, b])
    return merged


def run(d):
    d = Path(d)
    env = read_env(d)
    offset = int(env.get('clock_offset_ns', 0))
    marks = read_marks(d, offset)
    layers, polls, period = read_sf(d)
    first = {n: t for n, t, _ in reversed(marks)}
    out = {k: env.get(k) for k in ('app', 'check', 'rows', 'round', 'battery', 'temp', 'bigcore_max', 'flag')}
    out['dir'] = d.name
    if 'scroll-start' in first:
        windows = [(first['scroll-start'], first['scroll-end'])]
    elif 'watch-start' in first:
        ws, we = first['watch-start'], first['watch-end']
        windows = intervals(marks, 'move-on', 'move-off', ws, we)
        out['atEndMs'] = round(sum(b - a for a, b in intervals(marks, 'end-on', 'end-off', ws, we)) / 1e6)
        out['movingMs'] = round(sum(b - a for a, b in windows) / 1e6)
    else:
        out['error'] = 'no scroll or watch marks'
        return out
    if not layers:
        out['error'] = 'no SurfaceFlinger frames'
        return out
    layer = max(layers, key=lambda name: score(layers[name], windows)[0])
    presents = sorted(layers[layer])
    count, gaps = score(layers[layer], windows)
    limit = 1.5 * period / 1e6
    g = sorted(gaps)
    out.update(layer=layer, refreshMs=round(period / 1e6, 2), frames=count, late=sum(x > limit for x in gaps),
               p99=round(at(g, 0.99), 1), max=round(g[-1], 1) if g else 0, lostPolls=lost_polls(polls, layer, windows))
    if 'scroll-start' in first:
        out['refreshes'] = round((first['scroll-end'] - first['scroll-start']) / period)
    # rows on screen after each reload
    binds = {a.get('run'): t for n, t, a in marks if n == 'bind'}
    spans = covered(polls, layer)
    reloads = {}
    for n, t, a in marks:
        if n != 'rows' or a.get('run') not in binds:
            continue
        # Chrome's first column is the frame's begin: the page's own frame callback that marks it runs inside that
        # refresh, up to one period later
        early = period if layer.startswith('chrome') else 0
        shown = next((p for p in presents if layers[layer][p] >= t - early and p > binds[a['run']]), None)
        # only when no frame between the bind and that present can be missing from the polls
        if shown and any(x <= binds[a['run']] and shown <= y for x, y in spans):
            reloads[int(a['run'])] = round((shown - binds[a['run']]) / 1e6, 1)
    warm = [v for k, v in reloads.items() if k >= 2]
    if warm:
        out['reload'] = round(statistics.median(warm), 1)
        out['reloadRuns'] = len(warm)
    if env.get('pss_kb'):
        out['pssMB'] = round(int(env['pss_kb']) / 1024)
    return out


def summary(path):
    groups = defaultdict(list)
    skipped = 0
    for line in Path(path).read_text().splitlines():
        r = json.loads(line)
        if r.get('flag') or r.get('error') or r.get('lostPolls'):
            skipped += 1
            continue
        groups[(r['check'], r['rows'], r['app'])].append(r)
    keys = ('frames', 'refreshes', 'late', 'p99', 'max', 'reload', 'pssMB', 'atEndMs', 'movingMs')
    print('| check | app | runs | ' + ' | '.join(keys) + ' |')
    print('|' + '---|' * (len(keys) + 3))
    for (check, rows, app), rs in sorted(groups.items()):
        cells = []
        for k in keys:
            v = [r[k] for r in rs if r.get(k) is not None]
            cells.append('' if not v else f'{statistics.median(v):g} ({min(v):g}-{max(v):g})')
        print(f'| {check} {rows} | {app} | {len(rs)} | ' + ' | '.join(cells) + ' |')
    if skipped:
        print(f'\n{skipped} runs left out (phone state flagged, error or SurfaceFlinger polls that did not overlap)')


if __name__ == '__main__':
    if sys.argv[1] == 'run':
        print(json.dumps(run(sys.argv[2])))
    else:
        summary(sys.argv[2])
