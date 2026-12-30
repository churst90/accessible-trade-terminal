// Zero-dependency tests for the WebHost's reconnect.js: what a screen reader user hears while
// the circuit is down.
//
// Run:  node tools/jstests/reconnect-tests.mjs
//
// The browser suite drops a real circuit and counts what the assertive node is given over
// 2.5 s. This file drives the minutes a browser test cannot wait out: the framework rewrites
// the attempt counter once a second for as long as it retries (about seven minutes with the
// back-off), and until 2026-09-24 every rewrite re-announced the whole sentence.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const source = readFileSync(join(root, 'AccessibleTrader.WebHost', 'wwwroot', 'js', 'reconnect.js'), 'utf8');

function makeHarness({ pageVersion = '', served = null } = {}) {
  let now = 1_000_000;
  const els = {};
  const el = (id) => (els[id] = { id, textContent: '', classes: new Set(),
    classList: { contains: (c) => els[id].classes.has(c) } });
  el('components-reconnect-modal'); el('components-reconnect-current-attempt');
  el('components-reconnect-max-retries'); el('reconnect-status'); el('reconnect-progress');
  // Every write to a speaking node, in order, including the empty "clear" of a re-announce.
  const log = [];
  for (const id of ['reconnect-status', 'reconnect-progress']) {
    let v = '';
    Object.defineProperty(els[id], 'textContent', { get: () => v, set: (x) => { v = x; log.push([id, x]); } });
  }
  let observerFn = null;
  // /healthz: `served` is the version the server answers with, or null while it is down.
  const asked = [];
  const reloads = [];
  let interval = null;
  const server = { version: served, status: 200 };
  const delays = [];
  const hold = { on: false, cbs: [] };   // when on, timers wait for runHeld()
  // The browser's AbortSignal.timeout, fired by hand: `timeouts` holds each one's delay.
  const timeouts = [];
  const aborts = [];
  const sandbox = {
    AbortSignal: { timeout: (ms) => { timeouts.push(ms); const s = { onabort: null }; aborts.push(s); return s; } },
    window: { requestAnimationFrame: (cb) => cb(), location: { reload: () => reloads.push(now) } },
    document: {
      readyState: 'complete', getElementById: (id) => els[id] || null, addEventListener() {},
      querySelector: (sel) => sel === 'meta[name="terminal-version"]' && pageVersion
        ? { getAttribute: (n) => (n === 'content' ? pageVersion : null) } : null,
    },
    MutationObserver: class { constructor(fn) { observerFn = fn; } observe() {} },
    Date: { now: () => now },
    setTimeout: (cb, ms) => { delays.push(ms); if (hold.on) hold.cbs.push(cb); else cb(); },
    setInterval: (cb) => { interval = cb; return 1; },
    clearInterval: () => { interval = null; },
    fetch: (url, opts) => {
      asked.push([url, opts && opts.cache]);
      if (server.version === null) return Promise.reject(new Error('down'));
      // Accepts the connection and never answers, until the request's own timeout aborts it.
      if (server.version === 'hang') return new Promise((_, reject) => { if (opts && opts.signal) opts.signal.onabort = () => reject(new Error('timeout')); });
      return Promise.resolve({ ok: server.status === 200, status: server.status, headers: { get: (h) => (h === 'X-Terminal-Version' ? server.version : null) } });
    },
  };
  vm.createContext(sandbox);
  vm.runInContext(source, sandbox);

  const modal = els['components-reconnect-modal'];
  const setState = (s) => { modal.classes = new Set(['components-reconnect-' + s]); observerFn(); };
  // One framework tick: the counter's text is rewritten (same or new number) and it may re-add
  // the -retrying class; the observer fires either way.
  const tick = (attempt, max = '30') => {
    els['components-reconnect-current-attempt'].textContent = String(attempt);
    els['components-reconnect-max-retries'].textContent = max;
    modal.classes.add('components-reconnect-retrying');
    observerFn();
  };
  const advance = (ms) => { now += ms; };
  const spoken = (id) => log.filter(([n, x]) => n === id && x).map(([, x]) => x);
  // One poll of /healthz, then let its promise settle.
  const poll = async () => { if (interval) interval(); await new Promise((r) => setImmediate(r)); };
  const settle = () => new Promise((r) => setImmediate(r));
  const timeOut = () => { for (const s of aborts.splice(0)) if (s.onabort) s.onabort(); };
  // The stopped-tab dialog (a guest's tab a newer tab replaced) is on the page or it is not.
  const setStopped = (on) => { if (on) els['tab-stopped-dialog'] = { id: 'tab-stopped-dialog' }; else delete els['tab-stopped-dialog']; };
  return { hold, runHeld: () => hold.cbs.splice(0).forEach((f) => f()), setStopped, setState, tick, advance, spoken, log, asked, reloads, server, poll, settle, delays, timeouts, timeOut,
           polling: () => interval !== null };
}

let passed = 0, failed = 0;
async function test(name, fn) {
  try { await fn(); passed++; console.log('  ok   ' + name); }
  catch (e) { failed++; console.log('  FAIL ' + name + '\n       ' + e.message); }
}

console.log('reconnect.js');

await test('a drop is announced once, however many times the countdown ticks', () => {
  const h = makeHarness();
  h.setState('show');
  for (let s = 0; s < 30; s++) { h.tick(1 + Math.floor(s / 5)); h.advance(1000); }
  assert.equal(h.spoken('reconnect-status').length, 1, h.spoken('reconnect-status').join(' | '));
  assert.match(h.spoken('reconnect-status')[0], /Reconnecting/);
});

await test('progress is polite, names the attempt, and comes at most once a minute', () => {
  const h = makeHarness();
  h.setState('show');
  // Seven minutes of retrying, a new attempt every 15 s, the counter rewritten every second.
  let attempt = 1;
  for (let s = 0; s < 420; s++) {
    if (s % 15 === 0) attempt++;
    h.tick(attempt);
    h.advance(1000);
  }
  const progress = h.spoken('reconnect-progress');
  assert.ok(progress.length >= 5 && progress.length <= 7, `${progress.length} progress announcements in 7 minutes`);
  assert.match(progress[0], /Still reconnecting\. Attempt \d+ of 30\./);
  assert.equal(h.spoken('reconnect-status').length, 1, 'progress must not go to the assertive node');
});

await test('no progress without a new attempt number, even after a minute', () => {
  const h = makeHarness();
  h.setState('show');
  for (let s = 0; s < 120; s++) { h.tick(3); h.advance(1000); }
  assert.deepEqual(h.spoken('reconnect-progress'), []);
});

await test('every state change is announced, each with its own sentence', () => {
  const h = makeHarness();
  for (const [state, re] of [['show', /Reconnecting/], ['failed', /Retry now/], ['show', /Reconnecting/],
                             ['hide', /Reconnected/], ['rejected', /session ended/],
                             ['resume-failed', /session ended/]]) {
    h.setState(state);
    const said = h.spoken('reconnect-status');
    assert.match(said[said.length - 1], re, state);
  }
  assert.equal(h.spoken('reconnect-status').length, 6);
});

await test('the same sentence twice in a row is still a change the screen reader hears', () => {
  const h = makeHarness();
  h.setState('rejected');
  h.setState('resume-failed');   // same sentence as rejected
  const writes = h.log.filter(([n]) => n === 'reconnect-status').map(([, x]) => x);
  assert.equal(writes.at(-2), '', 'cleared first');
  assert.match(writes.at(-1), /session ended/);
});

// ── After an update (docs/UPDATER_DESIGN.md section 5) ─────────────────────────────

await test('after an update the page says the new version once and reloads', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: null });
  h.setState('show');
  await h.settle();
  assert.ok(h.polling(), 'asks /healthz while the connection is down');
  await h.poll();                       // the old server is gone, the new one not up yet
  assert.deepEqual(h.reloads, []);
  h.server.version = '2.19.1';
  await h.poll();
  assert.equal(h.reloads.length, 1, 'reloads once the new version answers');
  assert.equal(h.spoken('reconnect-status').at(-1), 'Updated to version 2.19.1. Reloading.');
  assert.ok(!h.polling(), 'stops asking');
  assert.deepEqual(h.asked[0], ['healthz', 'no-store'], 'relative to <base href>, never cached');
  // The framework gives up on the old circuit after that: it must not talk over it.
  h.setState('rejected');
  assert.equal(h.spoken('reconnect-status').at(-1), 'Updated to version 2.19.1. Reloading.');
  await h.poll();
  assert.equal(h.reloads.length, 1);
});

await test('a session the updated server rejects is announced as the update, not as lost', async () => {
  // Measured in tools/update-e2e: the tab reconnected to the new server 1.5 s after Install now,
  // before the next poll, and said "Your session ended ... Press the Reload the terminal button".
  const h = makeHarness({ pageVersion: '2.19.0', served: null });
  h.setState('show');
  await h.settle();
  await h.poll();                       // the old server has gone
  h.server.version = '2.19.1';
  h.setState('rejected');
  await h.settle();
  await h.settle();
  assert.equal(h.reloads.length, 1);
  assert.deepEqual(h.spoken('reconnect-status').filter((t) => /session ended/.test(t)), []);
  assert.equal(h.spoken('reconnect-status').at(-1), 'Updated to version 2.19.1. Reloading.');
});

await test('a rejected session with the server unreachable is still announced', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: null });
  h.setState('resume-failed');
  await h.settle();
  await h.settle();
  assert.match(h.spoken('reconnect-status').at(-1), /session ended/);
  assert.deepEqual(h.reloads, []);
});

await test('a rejected session is announced when the server takes the question and never answers', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: 'hang' });
  h.setState('rejected');
  await h.settle();
  assert.deepEqual(h.spoken('reconnect-status').filter((t) => /session ended/.test(t)), []);
  assert.ok(h.timeouts.length >= 1 && h.timeouts.every((ms) => ms > 0 && ms <= 3000), `timeouts ${h.timeouts}`);
  h.timeOut();
  await h.settle();
  await h.settle();
  assert.match(h.spoken('reconnect-status').at(-1), /session ended/);
  assert.deepEqual(h.reloads, []);
});

await test('the reload waits long enough for the sentence to be spoken', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.1' });
  h.setState('show');
  await h.settle();
  assert.equal(h.reloads.length, 1);
  assert.ok(h.delays.at(-1) >= 4000, `reloaded after ${h.delays.at(-1)} ms`);
});

await test('an error page naming another version (a proxy 503) never reloads', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.1' });
  h.server.status = 503;
  h.setState('show');
  await h.settle();
  await h.poll();
  assert.deepEqual(h.reloads, []);
  assert.ok(h.polling(), 'keeps asking');
  h.server.status = 200;
  await h.poll();
  assert.equal(h.reloads.length, 1);
});

await test('the same version answering is a plain reconnect, not a reload', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.0' });
  h.setState('rejected');
  await h.settle();
  await h.poll();
  assert.deepEqual(h.reloads, []);
  assert.match(h.spoken('reconnect-status').at(-1), /session ended/);
});

await test('reconnected: it stops asking', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.0' });
  h.setState('show');
  await h.settle();
  assert.ok(h.polling());
  h.setState('hide');
  assert.ok(!h.polling());
});

await test('a page with no version (an older page, or no meta) never asks', async () => {
  const h = makeHarness({ pageVersion: '', served: '2.19.1' });
  h.setState('show');
  await h.settle();
  assert.ok(!h.polling());
  assert.deepEqual(h.asked, []);
  assert.deepEqual(h.reloads, []);
});

await test('a stopped tab (the stopped dialog is up) says nothing about the lost connection', async () => {
  const h = makeHarness();
  h.setStopped(true);
  h.setState('show');
  h.tick(1);
  h.setState('failed');
  h.setState('rejected');
  assert.deepEqual(h.log, [], 'a stopped tab spoke: ' + JSON.stringify(h.log));
});

await test('a stopped tab never asks the server for its version and never reloads after an update', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.1' });
  h.setStopped(true);
  h.setState('show');
  await h.settle();
  await h.poll();
  await h.settle();
  assert.deepEqual(h.asked, [], 'a stopped tab polled /healthz');
  assert.deepEqual(h.reloads, [], 'a stopped tab reloaded, which would claim the guest place back');
  assert.ok(!h.polling());
});

await test('a tab that is stopped after the update was noticed does not reload when the delay ends', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.1' });
  h.hold.on = true;
  h.setState('show');
  await h.settle();
  assert.equal(h.hold.cbs.length, 1, 'the update was not noticed, so this test proves nothing');
  h.setStopped(true);          // stopped between noticing the update and the reload
  h.runHeld();
  assert.deepEqual(h.reloads, []);
});

await test('a tab stopped while it was already watching stops asking, and ignores an answer already on its way', async () => {
  const h = makeHarness({ pageVersion: '2.19.0', served: '2.19.0' });
  h.setState('show');
  await h.settle();
  const before = h.asked.length;
  h.setStopped(true);
  await h.poll();
  assert.equal(h.asked.length, before, 'asked the server after it was stopped');
  // An answer in flight when the tab is stopped must not start a reload.
  h.setStopped(false);
  h.server.version = '2.19.1';
  h.hold.on = true;
  const p = h.poll();
  h.setStopped(true);
  await p; await h.settle();
  assert.equal(h.hold.cbs.length, 0, 'a reload was scheduled for a stopped tab');
  assert.deepEqual(h.reloads, []);
});

console.log(`\n${passed} passed, ${failed} failed`);
if (failed) process.exit(1);
