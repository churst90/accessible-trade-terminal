// The browser half of tools/update-e2e/run.sh: a headless Chromium driven over the DevTools
// protocol (no npm packages). It opens the terminal, waits for the update window, presses
// Download update and Install now, then waits for the tab to reload by itself and for the new
// page to say the version is installed. Everything the page puts in a live region or gives the
// browser voice is recorded from before each load, so the sentences can be checked after the
// reload too.
//
// node drive.mjs <chrome> <page url> <profile dir> <old version> <new version> <spoken.txt>
//
// spoken.txt is what the server said through spd-say, where it is installed (run.sh points the
// test's speech-dispatcher at it). The browser voice is used only where it is not.

import { spawn } from 'node:child_process';
import { readFileSync } from 'node:fs';

const [chrome, url, profile, oldV, newV, spokenFile] = process.argv.slice(2);
const desktopSaid = () => { try { return readFileSync(spokenFile, 'utf8').split('\n').filter(Boolean); } catch { return []; } };
const port = 9300 + Math.floor(Math.random() * 500);
const browser = spawn(chrome, [
  '--headless=new', '--mute-audio', '--no-first-run', '--no-default-browser-check',
  '--disable-gpu', `--user-data-dir=${profile}`, `--remote-debugging-port=${port}`, 'about:blank',
], { stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let failed = false;
let js = async () => undefined;
const fail = (why) => { console.log('FAIL: ' + why); failed = true; };

try {
  let target = null;
  for (let i = 0; i < 100 && !target; i++) {
    await sleep(200);
    try {
      const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
      target = list.find((t) => t.type === 'page');
    } catch { /* not up yet */ }
  }
  if (!target) throw new Error('Chromium did not start.');

  const ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
  let id = 0;
  const waiting = new Map();
  ws.onmessage = (m) => {
    const msg = JSON.parse(m.data);
    if (msg.id && waiting.has(msg.id)) { waiting.get(msg.id)(msg); waiting.delete(msg.id); }
  };
  const send = (method, params = {}) => new Promise((r) => {
    const n = ++id; waiting.set(n, r); ws.send(JSON.stringify({ id: n, method, params }));
  });
  js = async (expr) => (await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true })).result?.result?.value;
  const until = async (what, expr, seconds) => {
    for (let i = 0; i < seconds * 4; i++) {
      try { const v = await js(expr); if (v) return v; } catch { /* page between loads */ }
      await sleep(250);
    }
    throw new Error(`Timed out waiting for ${what}.`);
  };

  // Every live region's text, kept in sessionStorage so it survives the reload.
  await send('Page.enable');
  await send('Page.addScriptToEvaluateOnNewDocument', { source: `
    (() => {
      // A returning user has chosen where speech goes; without it a first-visit prompt asks.
      try { if (!localStorage.getItem('att.speechOutput')) localStorage.setItem('att.speechOutput', 'both'); } catch {}
      const key = 'e2e-spoken';
      // Each entry is [time, text], so the order across the reload can be printed.
      const said = (t) => { const a = JSON.parse(sessionStorage.getItem(key) || '[]'); a.push([Date.now(), t]); sessionStorage.setItem(key, JSON.stringify(a)); };
      new MutationObserver((ms) => {
        // A page being parsed is not speaking: its markup arrives before the stylesheet hides it.
        if (document.readyState === 'loading') return;
        for (const m of ms) {
          const el = m.target.nodeType === 1 ? m.target : m.target.parentElement;
          const live = el && el.closest && el.closest('[aria-live],[role=status],[role=alert]');
          // Blazor's error banner is in the markup from the start, hidden until an error.
          if (live && live.id === 'blazor-error-ui' && getComputedStyle(live).display === 'none') continue;
          if (live && live.textContent.trim()) said(live.textContent.trim());
        }
      }).observe(document, { subtree: true, childList: true, characterData: true });
      // The browser voice (the default output) never touches the page: record what it is given.
      const speak = SpeechSynthesis.prototype.speak;
      SpeechSynthesis.prototype.speak = function (u) { if (u && u.text) said(u.text); return speak.call(this, u); };
    })();` });
  await send('Page.navigate', { url });

  const meta = `document.querySelector('meta[name="terminal-version"]')?.content`;
  await until('the page', `${meta} === ${JSON.stringify(oldV)}`, 60);
  console.log(`Page served by ${oldV}.`);

  await until('the update window', `!!document.getElementById('update-download')`, 120);
  console.log('Update window: ' + await js(`document.getElementById('update-desc')?.textContent`));
  await sleep(600);   // keys and clicks are ignored for 400 ms after it opens
  await js(`document.getElementById('update-download').click()`);
  await until('the question', `!!document.getElementById('update-install')`, 10);
  console.log('Asked: ' + await js(`document.getElementById('update-confirm')?.textContent`));
  await js(`document.getElementById('update-install').click()`);
  const pressed = Date.now();
  console.log(`Pressed Install now at ${new Date().toTimeString().slice(0, 8)}.`);

  await until('the reload', `${meta} === ${JSON.stringify(newV)}`, 300);
  const took = Math.round((Date.now() - pressed) / 1000);
  console.log(`The tab reloaded by itself and is served by ${newV}, ${took} s after Install now.`);
  // 30 s or more is the host's shutdown timeout: the old server waited for the tab's session.
  if (took >= 30) fail(`the reload took ${took} s; the old server waited for the tab before it stopped.`);
  const want = `Accessible Trader ${newV} is installed.`;
  const timeline = async () => (await js(`JSON.parse(sessionStorage.getItem('e2e-spoken') || '[]')`).catch(() => null)) || [];
  const heard = async () => [...(await timeline()).map(([, t]) => t), ...desktopSaid()];
  for (let i = 0; ; i++) {
    if ((await heard()).some((t) => t.includes(want))) break;
    if (i >= 240) throw new Error('Timed out waiting for the installed sentence.');
    await sleep(250);
  }

  const spoken = await heard();
  const updateLines = [...new Set(spoken.filter((t) => /update|version|install|reload/i.test(t)))];
  console.log('Spoken about the update:\n  ' + updateLines.join('\n  '));
  console.log('Page timeline, seconds after Install now:\n  ' + (await timeline())
    .filter(([at]) => at >= pressed - 1000)
    .map(([at, t]) => `${((at - pressed) / 1000).toFixed(1)}  ${t.replace(/\s+/g, ' ').slice(0, 110)}`).join('\n  '));
  if (!spoken.some((t) => t.includes(`Updated to version ${newV}. Reloading.`))) fail('the old tab never said it was reloading.');
  if (spoken.filter((t) => t === want).length > 1) fail('the installed sentence was said more than once.');
  // Neither is true of an update, and both are said assertively.
  if (spoken.some((t) => /session ended/i.test(t))) fail('the tab said its session ended, with a button to press.');
  if (spoken.some((t) => /unhandled error/i.test(t))) fail('the tab showed the unhandled error banner.');
  ws.close();
} catch (e) {
  fail(e.message);
  try {
    const spoken = ((await js(`JSON.parse(sessionStorage.getItem('e2e-spoken') || '[]')`)) || []).map(([, t]) => t);
    console.log('Recorded on this page (' + (spoken || []).length + '):\n  ' + [...new Set(spoken || [])].slice(-40).join('\n  '));
    console.log('Said through spd-say:\n  ' + desktopSaid().slice(-40).join('\n  '));
    await js(`window.accessibleTrader.speak('e2e probe', false)`);
    console.log('Probe recorded: ' + await js(`JSON.parse(sessionStorage.getItem('e2e-spoken') || '[]').some((e) => e[1] === 'e2e probe')`));
    console.log('Error banner shown: ' + await js(`getComputedStyle(document.getElementById('blazor-error-ui')).display !== 'none'`));
    console.log('Open dialogs: ' + await js(`[...document.querySelectorAll('[role=dialog],[role=alertdialog],dialog[open]')].filter((d) => d.offsetParent !== null || d.open).map((d) => d.id || d.getAttribute('aria-label') || d.textContent.trim().slice(0, 60)).join(' | ')`));
  } catch { /* no page */ }
} finally {
  browser.kill();
}
process.exit(failed ? 1 : 0);
