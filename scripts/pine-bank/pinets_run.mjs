// Runs one Pine script through PineTS (https://github.com/LuxAlgo/PineTS) for the Pine conformance
// bank's second-reference scorecard. Development only: PineTS is AGPL-3.0 and is never shipped with,
// copied into or loaded by the terminal. Install it in its own folder (npm install pinets@0.13.1)
// and pass that folder here.
//
//   node pinets_run.mjs <folder holding node_modules/pinets> <bars.json> <script.pine> <out.json>
//
// bars.json: {"interval_seconds": 86400, "bars": [[unix_seconds, open, high, low, close, volume], ...]}
// out.json:  {"ms": <run time>, "plots": {"<title>": [number | null, ...]}}  (null = na)
// Series whose title starts with "__" (PineTS's drawing collections) are left out.
import { readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { join } from 'node:path';

const [dir, barsPath, scriptPath, outPath] = process.argv.slice(2);
if (!outPath) {
  console.error('usage: node pinets_run.mjs <pinets folder> <bars.json> <script.pine> <out.json>');
  process.exit(2);
}
const { PineTS } = await import(pathToFileURL(join(dir, 'node_modules/pinets/dist/pinets.min.es.js')).href);
const input = JSON.parse(readFileSync(barsPath, 'utf8'));
const span = input.interval_seconds * 1000;
const candles = input.bars.map(b => ({
  openTime: b[0] * 1000, closeTime: b[0] * 1000 + span - 1,
  open: b[1], high: b[2], low: b[3], close: b[4], volume: b[5],
}));
const started = Date.now();
const result = await new PineTS(candles).run(readFileSync(scriptPath, 'utf8'));
const plots = {};
for (const [title, plot] of Object.entries(result.plots)) {
  if (title.startsWith('__')) continue;
  plots[title] = plot.data.map(p => {
    const v = p.value;
    if (typeof v === 'boolean') return v ? 1 : 0;
    return (typeof v === 'number' && Number.isFinite(v)) ? v : null;
  });
}
writeFileSync(outPath, JSON.stringify({ ms: Date.now() - started, plots }));
