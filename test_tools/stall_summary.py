import csv, sys
for path in sys.argv[1:]:
    rows = sorted(((int(r['thread']), float(r['atMs']), float(r['gapMs'])) for r in csv.DictReader(open(path))), key=lambda r: r[1])
    clusters = []
    for t, at, g in rows:
        if clusters and at - clusters[-1]['at'] < 5:
            c = clusters[-1]; c['threads'].add(t); c['gap'] = max(c['gap'], g)
        else:
            clusters.append({'at': at, 'gap': g, 'threads': {t}})
    threads = max((len(c['threads']) for c in clusters), default=0)
    wide = [c for c in clusters if len(c['threads']) >= 3 and c['gap'] >= 5]
    print(f'== {path.split("/")[-1]}: machine-wide freezes >= 5 ms: {len(wide)}')
    prev = None
    for c in wide:
        delta = '' if prev is None else f'  (+{(c["at"] - prev) / 1000:.1f}s)'
        print(f'   {c["at"] / 1000:7.2f}s  {c["gap"]:6.2f} ms{delta}')
        prev = c['at']
