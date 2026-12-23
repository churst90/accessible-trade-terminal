// Zero-dependency tests for the keyboard.js keydown trap.
//
// Run:  node tools/jstests/keyboard-tests.mjs
//
// Same approach as gesture-tests.mjs: load wwwroot/js/keyboard.js into a vm
// sandbox with a fake window/document, register the KEYBOARD handler, fire
// synthetic keydown events at it, and assert on two things — whether the event
// was preventDefault()ed, and what reached the .NET bridge.
//
// This exists because of the Space bug. `' '` is in trappedKeys (it plays the
// chart), the form-control exclusion covered only INPUT/TEXTAREA/SELECT, and
// nothing in the C# suite can observe a JS preventDefault — so e.preventDefault()
// cancelled the activation click on every button in the application and no test
// could see it. Enter still worked, and screen readers in browse mode synthesize
// a click rather than a keypress, which is why it survived for so long.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const source = readFileSync(
  join(root, 'AccessibleTrader.BlazorClient.Components', 'wwwroot', 'js', 'keyboard.js'), 'utf8');

// ── Sandbox scaffolding ─────────────────────────────────────────────────────

function makeHarness() {
  const calls = [];
  const dotnet = {
    invokeMethodAsync: (method, ...args) => { calls.push([method, ...args]); return Promise.resolve(); },
  };

  const windowListeners = {};
  const sandbox = {
    window: { addEventListener: (type, fn) => { (windowListeners[type] ??= []).push(fn); } },
    document: {
      getElementById: () => null,
      querySelectorAll: () => [],
      addEventListener: () => {},
      activeElement: null,
    },
    navigator: { userAgent: 'test' },
    console, Math,
    Date: { now: () => 100_000 },
    setTimeout: () => 0,
    clearTimeout: () => {},
    requestAnimationFrame: (cb) => { cb(); return 0; },
    cancelAnimationFrame: () => {},
  };
  sandbox.window.document = sandbox.document;
  sandbox.globalThis = sandbox;

  vm.createContext(sandbox);
  vm.runInContext(source, sandbox, { filename: 'keyboard.js' });
  sandbox.window.accessibleTrader.registerKeyboardHandler(dotnet);

  // A minimal DOM node. `attrs` become getAttribute/hasAttribute answers.
  // `parent` links a node to an ancestor chain so closest() can walk it; `focusable`
  // puts the node in the dialog's tab-stop list. Both default off, so every existing
  // test keeps the node it had.
  //
  // Two visibility answers, and they are deliberately NOT derived from each other.
  // `offsetParent` is what the trap used to filter on, and it is null for a rendered
  // element that is itself position:fixed — Toolbar's alertdialog. `getClientRects()`
  // is what the trap filters on now, and it is empty only for something with no layout
  // box. `fixed: true` models the first case: rendered, boxes present, offsetParent null.
  // Before this option existed the harness answered `offsetParent: {}` for every node,
  // so it could not express the one dialog that was actually escaping the trap. A double
  // that hands the code its own answer cannot fail for the thing it is meant to check.
  const node = (tagName, attrs = {}, opts = {}) => {
    const n = {
      tagName,
      isContentEditable: false,
      offsetParent: (opts.hidden || opts.fixed) ? null : {},
      getClientRects: () => (opts.hidden ? [] : [{ width: 1, height: 1 }]),
      parent: opts.parent ?? null,
      isConnected: opts.detached ? false : true,
      focusable: !!opts.focusable,
      focused: false,
      getAttribute: (k) => (k in attrs ? attrs[k] : null),
      hasAttribute: (k) => k in attrs,
      setAttribute: (k, v) => {
        attrs[k] = v;
        // The browser blurs whatever is inside a subtree that has just become inert. Model
        // it: without this, a harness node keeps focus after being inerted and every
        // assertion about the ORDER of "capture the return target" and "inert the
        // background" is answered by the double instead of by the code.
        if (k === 'inert' && sandbox.document.activeElement === n) sandbox.document.activeElement = null;
      },
      removeAttribute: (k) => { delete attrs[k]; },
      // `refusesFocus` models an element the browser will not focus — which is what an
      // element inside an `inert` subtree is. focus() is a silent no-op there: no throw,
      // no event, activeElement unchanged. Without a node that can say no, every test of
      // "did focus actually land" is answered by the harness rather than by the code.
      focus() {
        if (opts.refusesFocus) return;
        sandbox.document.activeElement = this;
        this.focused = true;
      },
      // Leaf by default. `dialog()` replaces this with a real containment check.
      contains: (el) => el === n,
    };
    // Minimal closest(): matches this node or an ancestor against a comma-separated
    // list of [role="x"] selectors, which is all ARROW_WIDGET_SELECTOR contains.
    n.closest = (selector) => {
      const roles = [...selector.matchAll(/\[role="([^"]+)"\]/g)].map(m => m[1]);
      for (let cur = n; cur; cur = cur.parent)
        if (roles.includes(cur.getAttribute('role'))) return cur;
      return null;
    };
    return n;
  };

  // Does `node` match one of the comma-separated simple selectors in `sel`?
  //
  // Only tag names and [tabindex] forms, which is all focusableSelector contains — but it
  // is applied for real. The previous harness returned the candidate list VERBATIM from
  // querySelectorAll, so the focusable selector was mocked past and never under test. That
  // is precisely how `summary` shipped missing: every test here was green while the browser
  // saw 19 tab stops that this file's selector did not, hit the `idx === -1` snap-back, and
  // pinned focus on one control in both directions. A harness that hands the code under test
  // its own answer cannot fail for the thing it is meant to be checking.
  //
  // `:not([tabindex="-1"])` is honoured on EVERY clause, not only the [tabindex] one. The
  // browser honours a negative tabindex on any element, and the harness used to ignore the
  // exclusion on tag clauses ("ignore the rest") — which is why the unconditional `summary`
  // clause looked correct here while ObjectTreeModal's roved-out <summary role="treeitem">
  // was escaping the trap backwards in a real browser.
  const matchesSelector = (sel, n) =>
    sel.split(',').map(x => x.trim()).some(part => {
      const ti = n.getAttribute('tabindex');
      if (part.includes(':not([tabindex="-1"])') && ti === '-1') return false;
      if (part.startsWith('[tabindex]')) return ti !== null;
      const tag = part.match(/^[a-zA-Z]+/);
      if (!tag) return false;
      if (tag[0].toLowerCase() !== n.tagName.toLowerCase()) return false;
      // `:not([disabled])` — honour the disabled exclusion; attribute parts are ignored.
      if (part.includes(':not([disabled])') && n.hasAttribute('disabled')) return false;
      return true;
    });

  // A dialog element with a candidate child list, wired the way the trap reads it. What
  // actually becomes a tab stop is decided by the selector the trap passes in.
  //
  // `opts.name` is the dialog's data-modal-name — the ModalName it published, which is how
  // the trap maps the top of the modal stack to an element. Defaults to the role so the
  // single-dialog tests need not care.
  const dialog = (role, focusables, opts = {}) => {
    const attrs = { role, 'data-modal-name': opts.name ?? role };
    if (opts.labelledBy) attrs['aria-labelledby'] = opts.labelledBy;
    const d = node('DIV', attrs, opts);
    for (const f of focusables) f.parent = d;
    d.querySelectorAll = (sel) => focusables.filter(f => matchesSelector(sel, f));
    d.contains = (el) => el === d || focusables.includes(el) ||
                         (el && el.parent ? d.contains(el.parent) : false);
    return d;
  };

  // Put dialogs in the document so the trap's querySelectorAll finds them, and push the
  // modal stack in MOUNT order — which is both DOM order and open order here, so a test
  // that wants the two to disagree calls api.setModalStack itself afterwards.
  //
  // The document answers two different queries now — the dialog family and the background
  // regions the modal treatment inerts — so both live in one dispatcher rather than in
  // whichever mount helper ran last. mountDialogs used to REPLACE querySelectorAll outright,
  // which would have made a region list silently disappear the moment a dialog mounted.
  let mountedDialogs = [];
  let mountedRegions = [];
  sandbox.document.querySelectorAll = (sel) => {
    if (sel.includes('data-background-region')) return mountedRegions;
    if (sel.includes('role=')) {
      return mountedDialogs.filter(d => sel.includes(`[role="${d.getAttribute('role')}"]`));
    }
    return [];
  };

  const mountDialogs = (...ds) => {
    mountedDialogs = ds;
    sandbox.window.accessibleTrader.setModalStack(ds.map(d => d.getAttribute('data-modal-name')));
  };

  // The app chrome behind a dialog: header, toolbar, tab bar, chart, status bar, footer.
  // Tagged in the components that own each root element; found here by the same attribute
  // selector production uses.
  const mountBackground = (...ns) => { mountedRegions = ns; return ns; };

  const setActive = (el) => { sandbox.document.activeElement = el; };

  // Fire a keydown and report whether the default action survived.
  const press = (key, target, mods = {}) => pressEvent(key, target, mods).defaultPrevented;

  // The same keydown, reporting whether it was stopped too. stopImmediatePropagation is
  // HONOURED here (later listeners do not run), because a stop the harness ignores is how the
  // rebinding capture stayed dead: the trap stopped every chord before the capture saw it.
  const pressEvent = (key, target, mods = {}) => {
    let defaultPrevented = false;
    let stopped = false;
    const ev = {
      key,
      code: mods.code,
      shiftKey: !!mods.shift, ctrlKey: !!mods.ctrl, altKey: !!mods.alt,
      // Answers false unless the test says otherwise, so a production check that never
      // asks is visible here rather than mocked past.
      getModifierState: (name) => name === 'AltGraph' && !!mods.altGraph,
      repeat: !!mods.repeat,
      target: target ?? node('DIV'),
      preventDefault: () => { defaultPrevented = true; },
      stopImmediatePropagation: () => { stopped = true; },
    };
    for (const fn of windowListeners.keydown ?? []) { fn(ev); if (stopped) break; }
    return { defaultPrevented, stopped };
  };

  const release = (key) => { for (const fn of windowListeners.keyup ?? []) fn({ key }); };

  return { calls, press, pressEvent, release, win: sandbox.window, node, dialog, mountDialogs, mountBackground, setActive,
           doc: sandbox.document, api: sandbox.window.accessibleTrader };
}

const results = [];
function test(name, fn) {
  try { fn(); results.push([name, null]); }
  catch (e) { results.push([name, e]); }
}
const keysSent = (calls) => calls.filter(c => c[0] === 'OnKeyDown').map(c => c[1]);

// ── Shift+Arrow: the anchor nudge, and the text field's own select-by-character ──
//
// The nudge moved from Alt+Shift+Arrow to Shift+Arrow on 2026-09-03: Orca takes
// Alt+Shift+Arrow for table-cell navigation, so on Linux with a screen reader the old chord
// never reached the page. The price of the new one is that Shift+Arrow is select-by-character
// in every text field, which is why the carve-out below is a condition of the chord and not a
// nicety.

test('Shift+Arrow from the chart reaches the dispatcher as a shifted LEFT', () => {
  const h = makeHarness();
  const prevented = h.press('ArrowLeft', h.node('DIV'), { shift: true });
  assert.equal(prevented, true, 'a chart chord must not also scroll or select');
  assert.deepEqual(h.calls.filter(c => c[0] === 'OnKeyDown').map(c => c.slice(1)),
    [['LEFT', true, false, false]]);   // (key, shift, ctrl, alt)
});

test('Shift+Arrow inside a text field is left to the field (select-by-character)', () => {
  for (const tag of ['INPUT', 'TEXTAREA', 'SELECT']) {
    const h = makeHarness();
    const prevented = h.press('ArrowRight', h.node(tag), { shift: true });
    assert.equal(prevented, false, `${tag}: preventDefault would cost the field selection`);
    assert.deepEqual(keysSent(h.calls), [], `${tag}: the nudge is chart-scoped and must not fire from a field`);
  }
  const h = makeHarness();
  const editable = h.node('DIV'); editable.isContentEditable = true;
  assert.equal(h.press('ArrowUp', editable, { shift: true }), false);
});

test('Alt+Shift+Arrow inside a text field is still left to the field (select-by-word on macOS)', () => {
  // The chord the nudge moved OFF. No command answers to it now, so trapping it in a field
  // would cost a real macOS binding for nothing — a worse trade than the one the carve-out
  // was written for.
  for (const tag of ['INPUT', 'TEXTAREA', 'SELECT']) {
    const h = makeHarness();
    assert.equal(h.press('ArrowRight', h.node(tag), { alt: true, shift: true }), false, tag);
    assert.deepEqual(keysSent(h.calls), [], tag);
  }
});

test('Ctrl+Alt+Shift+G and B still fire from a text field — they print nothing', () => {
  const h = makeHarness();
  h.press('G', h.node('INPUT'), { ctrl: true, alt: true, shift: true });
  h.press('B', h.node('INPUT'), { ctrl: true, alt: true, shift: true });
  assert.deepEqual(keysSent(h.calls), ['G', 'B']);
});

test('Option-transformed characters fall back to the physical key (macOS Ctrl+Option+Shift+G)', () => {
  // A US Mac reports Option+Shift+G as '˝'. Without the fallback the bridge receives '˝',
  // ShortcutManager finds no binding, and the chord is dead with no announcement.
  const h = makeHarness();
  h.press('˝', h.node('DIV'), { ctrl: true, alt: true, shift: true, code: 'KeyG' });
  h.press('ı', h.node('DIV'), { ctrl: true, alt: true, shift: true, code: 'KeyB' });
  h.press('¡', h.node('DIV'), { ctrl: true, alt: true, shift: true, code: 'Digit1' });
  assert.deepEqual(keysSent(h.calls), ['KEYG', 'KEYB', 'DIGIT1']);
  // The mock must NOT hand production its own answer: a plain letter keeps e.key.
  const h2 = makeHarness();
  h2.press('g', h2.node('DIV'), { ctrl: true, alt: true, shift: true, code: 'KeyG' });
  assert.deepEqual(keysSent(h2.calls), ['G']);
});

test('AltGr characters are typed, not chorded: AltGr+W (å) in a field reaches the field', () => {
  // Windows reports AltGr as Ctrl+Alt. Without the AltGraph check the character was
  // swallowed in every text field, and with the e.code fallback it would have become
  // Ctrl+Alt+W — Load Workspace — over the symbol box.
  const h = makeHarness();
  const prevented = h.press('å', h.node('INPUT'), { ctrl: true, alt: true, altGraph: true, code: 'KeyW' });
  assert.equal(prevented, false);
  assert.deepEqual(keysSent(h.calls), []);
  // And on the chart an AltGr glyph is still not a chord.
  const h2 = makeHarness();
  h2.press('€', h2.node('DIV'), { ctrl: true, alt: true, altGraph: true, code: 'KeyE' });
  assert.deepEqual(keysSent(h2.calls), []);
});

test('plain Alt+Arrow (pane scrolling) in a field is unchanged; Ctrl+Arrow is the field\'s word move', () => {
  // The carve-out above is exactly Alt+Shift; plain Alt+Arrow keeps its routing. Ctrl+Arrow
  // used to be trapped here too, which pinned the defect below: NavLeftJump is chart-scoped,
  // so the dispatcher dropped it in a field and the word move was lost for nothing.
  const h = makeHarness();
  assert.equal(h.press('ArrowUp', h.node('INPUT'), { alt: true }), true);
  assert.equal(h.press('ArrowLeft', h.node('INPUT'), { ctrl: true }), false);
  assert.deepEqual(keysSent(h.calls), ['UP']);
});

// ── Ctrl text-editing chords belong to the text field (2026-12-22) ─────────
//
// Every Ctrl chord in a text field was cancelled and sent to .NET, so on Windows and Linux
// nobody could paste a Pine script with Ctrl+V, copy, select all, undo, or move by word.
// Measured with real key presses in headless Chromium before the fix.

const EDITING_CHORDS = [
  ['v'], ['c'], ['x'], ['a'], ['z'], ['y'], ['V', { shift: true }], ['Z', { shift: true }],
  ['Home'], ['End'], ['ArrowLeft'], ['ArrowRight'], ['ArrowUp'], ['ArrowDown'],
  ['ArrowLeft', { shift: true }], ['End', { shift: true }],
  ['Backspace'], ['Delete'], ['Insert'], ['Enter'],
];

test('Ctrl editing chords in a textarea, text input, contenteditable and typed inputs reach the field', () => {
  const targets = (h) => {
    const editable = h.node('DIV'); editable.isContentEditable = true;
    const typed = ['search', 'url', 'email', 'password', 'number', 'tel', 'TEXT'].map(type => {
      const n = h.node('INPUT'); n.type = type; return n;
    });
    return [h.node('TEXTAREA'), h.node('INPUT'), editable, ...typed];
  };
  for (const [key, mods = {}] of EDITING_CHORDS) {
    const h = makeHarness();
    for (const target of targets(h)) {
      const ev = h.pressEvent(key, target, { ...mods, ctrl: true });
      const where = `Ctrl+${mods.shift ? 'Shift+' : ''}${key} in ${target.tagName}${target.type ? ' ' + target.type : ''}`;
      assert.equal(ev.defaultPrevented, false, `${where}: cancelled, so the field never edits`);
      assert.equal(ev.stopped, false, `${where}: stopped, so the field's own handler never sees it`);
    }
    assert.deepEqual(keysSent(h.calls), [], `Ctrl+${key}: a field's edit must not also reach the dispatcher`);
  }
});

test('the same chords off a text field keep their routing (chart, button, checkbox, select)', () => {
  // The chart owns Ctrl+Z (undo a drawing edit) and Ctrl+Left (jump); a button, checkbox or
  // <select> is not edited by these keys. Ctrl+Enter on the chart is the market quick trade.
  for (const make of [
    (h) => h.node('DIV'), (h) => h.node('BUTTON'), (h) => h.node('SELECT'),
    (h) => { const n = h.node('INPUT'); n.type = 'checkbox'; return n; },
    (h) => { const n = h.node('INPUT'); n.type = 'range'; return n; },
  ]) {
    const h = makeHarness();
    const t = make(h);
    assert.equal(h.press('z', t, { ctrl: true }), true, `${t.tagName} ${t.type ?? ''} Ctrl+Z`);
    assert.equal(h.press('ArrowLeft', t, { ctrl: true }), true, `${t.tagName} ${t.type ?? ''} Ctrl+Left`);
    assert.deepEqual(keysSent(h.calls), ['Z', 'LEFT']);
  }
});

test('Ctrl chords that are not text editing still fire from a text field', () => {
  // Ctrl+T new tab, Ctrl+W close tab, Ctrl+Tab next tab, Ctrl+Space play: global or app
  // chords with no meaning to a field.
  const h = makeHarness();
  h.press('t', h.node('TEXTAREA'), { ctrl: true });
  h.press('w', h.node('INPUT'), { ctrl: true });
  h.press('Tab', h.node('INPUT'), { ctrl: true });
  h.press(' ', h.node('INPUT'), { ctrl: true });
  assert.deepEqual(keysSent(h.calls), ['T', 'W', 'TAB', 'SPACE']);
});

test('getElementValue reads a field\'s live text, and every member PineInputList calls exists', () => {
  // PineInputList's Enter commits the field before the dialog adds; it reads the text here,
  // because the browser's change event arrives after the keydown. A renamed member on either
  // side would leave bUnit green (it plans the call by name) and Enter adding the old value.
  const h = makeHarness();
  const field = { value: 'typed' };
  h.doc.getElementById = (id) => (id === 'pine-confirm-0' ? field : null);
  assert.equal(h.api.getElementValue('pine-confirm-0'), 'typed');
  assert.equal(h.api.getElementValue('missing'), null);
  const cs = ['PineInputList.razor.cs', 'PineInputList.razor']
    .map(f => readFileSync(join(root, 'AccessibleTrader.BlazorClient.Components', f), 'utf8')).join('\n');
  const called = [...cs.matchAll(/"accessibleTrader\.(\w+)"/g)].map(m => m[1]);
  assert.ok(called.includes('getElementValue'), 'the scan found nothing, so it checks nothing');
  for (const name of called) assert.equal(typeof h.api[name], 'function', `accessibleTrader.${name}`);
});

test('on a non-Latin layout a Ctrl letter chord is matched by its physical key', () => {
  // A Russian layout reports Ctrl+V as the Cyrillic letter on that key; e.code is still KeyV.
  const h = makeHarness();
  for (const [key, code] of [['\u043c', 'KeyV'], ['\u0441', 'KeyC'], ['\u0444', 'KeyA'], ['\u044f', 'KeyZ']]) {
    const ev = h.pressEvent(key, h.node('TEXTAREA'), { ctrl: true, code });
    assert.equal(ev.defaultPrevented, false, `Ctrl+${code} (${key}) cancelled in a textarea`);
  }
  // A non-editing letter on the same layout is still not released: Ctrl+S's key is KeyS.
  assert.equal(h.press('\u044b', h.node('TEXTAREA'), { ctrl: true, code: 'KeyS' }), true);
});

test('an editing key with Alt as well is still a chord, not an edit (Ctrl+Alt+Z, Alt+V)', () => {
  const h = makeHarness();
  assert.equal(h.press('z', h.node('TEXTAREA'), { ctrl: true, alt: true }), true);
  assert.equal(h.press('v', h.node('INPUT'), { alt: true }), true);
  assert.deepEqual(keysSent(h.calls), ['Z', 'V']);
});

// ── The Space bug ───────────────────────────────────────────────────────────

test('Space on a button is left alone so the activation click survives', () => {
  const h = makeHarness();
  const prevented = h.press(' ', h.node('BUTTON'));

  assert.equal(prevented, false, 'preventDefault on a button cancels its activation');
  assert.deepEqual(keysSent(h.calls), [], 'the chart-play shortcut must not also fire');
});

test('Space on a <summary> disclosure is left alone', () => {
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('SUMMARY')), false);
});

test('Space on role=button / checkbox / switch / tab / option / treeitem is left alone', () => {
  for (const role of ['button', 'checkbox', 'switch', 'tab', 'option', 'treeitem',
                      'radio', 'menuitem', 'menuitemcheckbox', 'menuitemradio']) {
    const h = makeHarness();
    assert.equal(h.press(' ', h.node('DIV', { role })), false, `role=${role} was swallowed`);
  }
});

test('Space still plays the chart when focus is not on something activatable', () => {
  const h = makeHarness();
  const prevented = h.press(' ', h.node('DIV'));

  assert.equal(prevented, true, 'the shortcut still claims the key elsewhere');
  assert.deepEqual(keysSent(h.calls), ['SPACE']);
});

test('Space on a DISABLED button still plays the chart — it activates nothing', () => {
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('BUTTON', { disabled: '' })), false,
    'a native disabled button is still a BUTTON; leave its key alone');

  const h2 = makeHarness();
  assert.equal(h2.press(' ', h2.node('DIV', { role: 'button', disabled: '' })), true,
    'a disabled ARIA widget activates nothing, so the shortcut may have the key');
  assert.deepEqual(keysSent(h2.calls), ['SPACE']);
});

test('Space on a link is NOT excluded — browsers scroll, they do not activate', () => {
  // Deliberate deviation from the audit note, which suggested adding A to the
  // exclusion set. Space never activates a link, so excluding one would lose the
  // chart-play shortcut and hand the key to page scrolling instead.
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('A', { href: '#x' })), true);
  assert.deepEqual(keysSent(h.calls), ['SPACE']);
});

// ── The modified variants stay global ───────────────────────────────────────

test('Ctrl+Space (PlayPause) still fires with a button focused', () => {
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('BUTTON'), { ctrl: true }), true);
  assert.deepEqual(keysSent(h.calls), ['SPACE']);
});

test('Shift+Space (PlaySeries) still fires with a button focused', () => {
  // Shift+Space is not an activation combination in any browser, so there is
  // nothing to protect and the chart command keeps working from anywhere.
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('BUTTON'), { shift: true }), true);
  assert.deepEqual(keysSent(h.calls), ['SPACE']);
});

// ── Regression guards on the rest of the trap ───────────────────────────────

test('Enter is not trapped at all (which is why the bug hid)', () => {
  const h = makeHarness();
  assert.equal(h.press('Enter', h.node('BUTTON')), false);
  assert.deepEqual(keysSent(h.calls), []);
});

// Shift+Enter places an armed quick trade as a limit at the cursor. Shift alone is not a
// modifier to the trap, so until 2026-11-02 the chord returned before reaching .NET.
test('Shift+Enter on the chart reaches the dispatcher (quick-trade limit)', () => {
  const h = makeHarness();
  h.api.setChartFocused(true);
  assert.equal(h.press('Enter', h.node('DIV'), { shift: true }), true);
  assert.equal(h.press('Enter', h.node('DIV')), true);
  assert.equal(keysSent(h.calls).length, 2, 'both Shift+Enter and Enter reach .NET from the chart');
});

test('Shift+Enter off the chart, or in a field on it, stays the page\'s', () => {
  const h = makeHarness();
  assert.equal(h.press('Enter', h.node('BUTTON'), { shift: true }), false);
  h.api.setChartFocused(true);
  assert.equal(h.press('Enter', h.node('TEXTAREA'), { shift: true }), false, 'a new line in a text area');
  assert.deepEqual(keysSent(h.calls), []);
});

test('typing a space in a text input is untouched', () => {
  const h = makeHarness();
  assert.equal(h.press(' ', h.node('INPUT')), false);
  assert.deepEqual(keysSent(h.calls), []);
});

test('arrow keys still reach the dispatcher from a button', () => {
  const h = makeHarness();
  assert.equal(h.press('ArrowLeft', h.node('BUTTON')), true);
  assert.deepEqual(keysSent(h.calls), ['LEFT']);
});

test('Escape still reaches the dispatcher from inside a form control', () => {
  const h = makeHarness();
  assert.equal(h.press('Escape', h.node('SELECT')), true);
  assert.deepEqual(keysSent(h.calls), ['ESCAPE']);
});

// ── F-keys in form controls ─────────────────────────────────────────────────
//
// The form-control guard returned for every unmodified key except Escape, so F1 in Settings'
// search box opened nothing, F2 could not mute while typing, and F12 opened the browser's
// DevTools from the toolbar's own <select>s — the exact place the handler promises F-keys
// work. Function keys are never text-input characters; they go through like Escape does.

test('F1 reaches the dispatcher from inside a text input', () => {
  const h = makeHarness();
  assert.equal(h.press('F1', h.node('INPUT')), true);
  assert.deepEqual(keysSent(h.calls), ['F1']);
});

test('F2 and F12 reach the dispatcher from a <select> and a <textarea>', () => {
  const h = makeHarness();
  assert.equal(h.press('F2', h.node('SELECT')), true);
  assert.equal(h.press('F12', h.node('TEXTAREA')), true);
  assert.deepEqual(keysSent(h.calls), ['F2', 'F12']);
});

test('F1 reaches the dispatcher from a contenteditable region', () => {
  const h = makeHarness();
  const editable = h.node('DIV');
  editable.isContentEditable = true;
  assert.equal(h.press('F1', editable), true);
  assert.deepEqual(keysSent(h.calls), ['F1']);
});

test('an unbound F-key (F8) in a text input is still left alone', () => {
  const h = makeHarness();
  assert.equal(h.press('F8', h.node('INPUT')), false);
  assert.deepEqual(keysSent(h.calls), []);
});

test('Shift+F10 in a text field keeps the native context menu (paste, spell-check)', () => {
  // The keyboard equivalent of right-click. Its command (OpenDrawingContextMenu) is
  // chart-scoped and the dispatcher drops it off-chart, so trapping it here would only
  // cost the user the menu. Plain F10 (ReplayPlayPause) still goes through.
  const h = makeHarness();
  assert.equal(h.press('F10', h.node('INPUT'), { shift: true }), false);
  assert.equal(h.press('F10', h.node('TEXTAREA'), { shift: true }), false);
  assert.deepEqual(keysSent(h.calls), []);
  assert.equal(h.press('F10', h.node('INPUT')), true);
  assert.deepEqual(keysSent(h.calls), ['F10']);
});

test('letters in a text input stay typable even with the chart focused', () => {
  const h = makeHarness();
  h.api.setChartFocused(true);
  assert.equal(h.press('h', h.node('INPUT')), false);
  assert.equal(h.press('m', h.node('TEXTAREA')), false);
  assert.deepEqual(keysSent(h.calls), []);
});

// ── The formation pin keys (2026-09-19) ─────────────────────────────────────
//
// Shift+; produces ':' in a browser. Nothing mapped it, so the key that releases a pinned
// chart formation never resolved — and with one pinned, comma and period stop at its two edges
// and the boundary message names Shift+semicolon as the way out. A dead key was the exit.

test('Shift+; reaches the dispatcher as a shifted OEM1, the same key as the bare semicolon', () => {
  const h = makeHarness();
  h.api.setChartFocused(true);
  assert.equal(h.press(':', h.node('DIV'), { shift: true }), true);
  assert.equal(h.press(';', h.node('DIV')), true);
  assert.deepEqual(h.calls.filter(c => c[0] === 'OnKeyDown').map(c => c.slice(1)),
    [['OEM1', true, false, false], ['OEM1', false, false, false]]);
});

test('a bare semicolon is gated on chart focus, like comma and period', () => {
  const h = makeHarness();
  assert.equal(h.press(';', h.node('DIV')), false, 'chart not focused — ; must stay typable');
  assert.deepEqual(keysSent(h.calls), []);
});

test('single-letter chart commands stay gated on chart focus', () => {
  const h = makeHarness();
  assert.equal(h.press('h', h.node('DIV')), false, 'chart not focused — h must stay typable');

  h.api.setChartFocused(true);
  assert.equal(h.press('h', h.node('DIV')), true);
  assert.deepEqual(keysSent(h.calls), ['H']);
});

// ── The Tab trap (2026-09-01 accessibility audit) ───────────────────────────

test('Shift+Tab from the opening heading is trapped inside the dialog', () => {
  // THE defect. ModalBase focuses the <h2 tabindex="-1"> on open, and the trap's
  // focusableSelector ends with [tabindex]:not([tabindex="-1"]) — so the heading is
  // deliberately NOT a tab stop. The old branch logic tested `active === first` and
  // `active === last`; the heading is neither, and modal.contains(active) is true, so
  // no branch fired at all. preventDefault never ran and the browser's own sequential
  // navigation took over — backward from the first element of a dialog means backward
  // OUT of it. Every one of the 25 dialogs leaked on the very first Shift+Tab.
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const heading = h.node('H2', { tabindex: '-1' });
  const d = h.dialog('dialog', [first, last]);
  heading.parent = d;
  h.mountDialogs(d);
  h.setActive(heading);

  assert.equal(h.press('Tab', heading, { shift: true }), true,
    'Shift+Tab from the heading was not trapped — focus escapes the dialog');
  assert.equal(h.doc.activeElement, last,
    'Shift+Tab from the heading must wrap to the LAST focusable, not the first');
});

test('Tab from the opening heading goes forward to the first control', () => {
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const heading = h.node('H2', { tabindex: '-1' });
  const d = h.dialog('dialog', [first, last]);
  heading.parent = d;
  h.mountDialogs(d);
  h.setActive(heading);

  assert.equal(h.press('Tab', heading), true);
  assert.equal(h.doc.activeElement, first);
});

test('Tab wraps at the end and Shift+Tab wraps at the start', () => {
  // The behaviour the old logic DID get right. Pinned so the rewrite cannot lose it.
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const d = h.dialog('dialog', [first, last]);
  h.mountDialogs(d);

  h.setActive(last);
  assert.equal(h.press('Tab', last), true);
  assert.equal(h.doc.activeElement, first, 'Tab at the end must wrap to the start');

  h.setActive(first);
  assert.equal(h.press('Tab', first, { shift: true }), true);
  assert.equal(h.doc.activeElement, last, 'Shift+Tab at the start must wrap to the end');
});

test('Tab in the middle of the list is left alone', () => {
  // Anti-vacuity: a trap that claims EVERY Tab is a trap that pins focus.
  const h = makeHarness();
  const a = h.node('BUTTON', {}, { focusable: true });
  const b = h.node('BUTTON', {}, { focusable: true });
  const c = h.node('BUTTON', {}, { focusable: true });
  const d = h.dialog('dialog', [a, b, c]);
  h.mountDialogs(d);
  h.setActive(b);

  assert.equal(h.press('Tab', b), false,
    'a Tab from the middle of the list must reach the browser untouched');
});

test('the trap sees role=alertdialog, not just role=dialog', () => {
  // ModalContractScanTests was widened to {dialog, alertdialog} on 2026-08-29 and this
  // selector was not widened with it, so the destructive "strip your indicators and
  // drawings" confirmation armed the counter and then fell through
  // `if (dialogs.length === 0) return`. A guard written in C# does not protect the JS.
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const heading = h.node('H2', { tabindex: '-1' });
  const d = h.dialog('alertdialog', [first, last]);
  heading.parent = d;
  h.mountDialogs(d);
  h.setActive(heading);

  assert.equal(h.press('Tab', heading, { shift: true }), true,
    'an alertdialog is invisible to the trap — Tab walks out of a destructive prompt');
  assert.equal(h.doc.activeElement, last);
});

test('focus that has escaped the dialog is rehomed to the correct end', () => {
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const outside = h.node('BUTTON');
  const d = h.dialog('dialog', [first, last]);
  h.mountDialogs(d);

  h.setActive(outside);
  assert.equal(h.press('Tab', outside), true);
  assert.equal(h.doc.activeElement, first, 'forward rehome goes to the first control');

  h.setActive(outside);
  assert.equal(h.press('Tab', outside, { shift: true }), true);
  assert.equal(h.doc.activeElement, last, 'backward rehome goes to the last control');
});

// ── The three escapes the 2026-09-02 review demonstrated ────────────────────

test('a dialog that is itself position:fixed (offsetParent null) is still seen by the trap', () => {
  // THE headline of the review, and the reason "trapped at last" was false. Toolbar's
  // destructive "strip your indicators and drawings" alertdialog carries position:fixed on
  // the element ITSELF, and CSSOM-View defines offsetParent as null for such an element.
  // The trap filtered dialogs on `offsetParent !== null`, so the widened selector found the
  // alertdialog and the very next line threw it away — Chromium 140 saw zero dialogs and
  // Tab walked out of an unanswered destructive prompt. The test above this section passed
  // throughout because every node here answered `offsetParent: {}`.
  const h = makeHarness();
  const first = h.node('BUTTON', {}, { focusable: true });
  const last  = h.node('BUTTON', {}, { focusable: true });
  const heading = h.node('H3', { tabindex: '-1' });
  const d = h.dialog('alertdialog', [first, last], { fixed: true });
  heading.parent = d;
  h.mountDialogs(d);

  h.setActive(heading);
  assert.equal(h.press('Tab', heading, { shift: true }), true,
    'a position:fixed alertdialog is invisible to the trap — its offsetParent is null, and ' +
    'Shift+Tab from its heading walks out onto the Load button that raised it');
  assert.equal(h.doc.activeElement, last);

  h.setActive(last);
  assert.equal(h.press('Tab', last), true, 'Tab from the last button must wrap, not escape');
  assert.equal(h.doc.activeElement, first);
});

test('a <summary> roved to tabindex="-1" is NOT a tab stop, so the tree dialog does not leak backwards', () => {
  // The regression the `summary` fix opened. ObjectTreeModal's pane headers are
  // <summary role="treeitem"> under a roving tabindex; after one ArrowDown, treeKeyboard.js
  // has set the summary to -1 and the series div to 0. On a hosted build nothing focusable
  // precedes the tree, so the browser's backward order from the series div leaves the
  // dialog. The trap's selector said `summary` with no exclusion, listed the roved-out
  // summary as index 0 and the series div as index 1, and let the keystroke through.
  const h = makeHarness();
  const heading = h.node('H2', { tabindex: '-1' });
  const pane    = h.node('SUMMARY', { role: 'treeitem', tabindex: '-1' });
  const series  = h.node('DIV',     { role: 'treeitem', tabindex: '0' });
  const close   = h.node('BUTTON');
  const d = h.dialog('dialog', [pane, series, close]);
  heading.parent = d;
  h.mountDialogs(d);
  h.setActive(series);

  assert.equal(h.press('Tab', series, { shift: true }), true,
    'Shift+Tab from the first REAL tab stop was let through — the roved-out summary is being ' +
    'counted as a stop ahead of it, and the browser walks backward out of the dialog');
  assert.equal(h.doc.activeElement, close,
    'Shift+Tab from the first real stop must wrap to the last control');
});

test('with two dialogs open, the trap keeps focus in the one on TOP OF THE STACK, not the last in the DOM', () => {
  // Stacked dialogs, demonstrated rather than inferred. HelpModal is rendered before nineteen
  // other modals in MainLayout and F1 is allowed while a modal is open, so Settings then F1
  // stacks Help on top while Settings stays LAST in the document. The trap took
  // dialogs[length - 1], judged Help's focus to be "outside the modal", and moved it into
  // Settings' search box by its own hand. The fix is the ordered modal stack CommandDispatcher
  // aims Escape by, pushed here by MainLayout and resolved to an element by data-modal-name.
  const h = makeHarness();
  const sSearch = h.node('INPUT', { type: 'search' });
  const sClose  = h.node('BUTTON');
  const settings = h.dialog('dialog', [sSearch, sClose], { name: 'Settings' });
  const hSummary = h.node('SUMMARY');
  const hClose   = h.node('BUTTON');
  const help = h.dialog('dialog', [hSummary, hClose], { name: 'Help' });
  h.mountDialogs(help, settings);   // DOM order: Help first, Settings last
  h.api.setModalStack(['Settings', 'Help']);   // open order: Settings first, Help on top

  h.setActive(hSummary);
  assert.equal(h.press('Tab', hSummary), false,
    'Tab from the first of two stops in Help must be an ordinary move the browser owns — ' +
    'it was claimed, which means the trap thinks focus is outside "the" modal (Settings)');
  assert.equal(h.doc.activeElement, hSummary, 'focus must not have been moved into Settings');

  h.setActive(hClose);
  assert.equal(h.press('Tab', hClose), true);
  assert.equal(h.doc.activeElement, hSummary,
    'Tab from the end of Help must wrap inside HELP, not land in Settings');

  // Focus that has left every dialog is rehomed into the dialog on TOP OF THE STACK — Help —
  // not the DOM-last one. The containment mitigation left this case rehoming into Settings,
  // underneath Help; observed in a real browser as Tab from <body> landing in s-search.
  const outside = h.node('BUTTON');
  h.setActive(outside);
  assert.equal(h.press('Tab', outside), true);
  assert.equal(h.doc.activeElement, hSummary,
    'escaped focus must be rehomed into the top of the stack (Help), not DOM-last (Settings)');
});

test('focus standing in the dialog BENEATH the top one is brought up into the top one', () => {
  // Top of the stack is Help, which is DOM-first; the user is somehow standing in Settings
  // underneath it (a click, a stale focus). aria-modal on Help has already told the screen
  // reader not to describe anything outside Help, so the next Tab must move them into Help —
  // the containment mitigation would have kept them in Settings.
  const h = makeHarness();
  const sSearch = h.node('INPUT', { type: 'search' });
  const sClose  = h.node('BUTTON');
  const settings = h.dialog('dialog', [sSearch, sClose], { name: 'Settings' });
  const hSummary = h.node('SUMMARY');
  const hClose   = h.node('BUTTON');
  const help = h.dialog('dialog', [hSummary, hClose], { name: 'Help' });
  h.mountDialogs(help, settings);
  h.api.setModalStack(['Settings', 'Help']);   // Settings opened first, Help on top

  h.setActive(sClose);
  assert.equal(h.press('Tab', sClose), true);
  assert.equal(h.doc.activeElement, hSummary, 'focus under the top dialog is brought up into it (Tab)');
  h.setActive(sSearch);
  assert.equal(h.press('Tab', sSearch, { shift: true }), true);
  assert.equal(h.doc.activeElement, hClose, 'focus under the top dialog is brought up into it (Shift+Tab)');
});

test('a stack entry with no dialog element (a role=menu) falls through to the entry beneath', () => {
  // The context menus push onto the stack under names no dialog wears. With Help (DOM-first)
  // under such an entry, the trap must resolve Help — not DOM-last Settings, not nothing.
  const h = makeHarness();
  const sSearch = h.node('INPUT', { type: 'search' });
  const sClose  = h.node('BUTTON');
  const settings = h.dialog('dialog', [sSearch, sClose], { name: 'Settings' });
  const hSummary = h.node('SUMMARY');
  const hClose   = h.node('BUTTON');
  const help = h.dialog('dialog', [hSummary, hClose], { name: 'Help' });
  h.mountDialogs(help, settings);
  h.api.setModalStack(['Settings', 'Help', 'ChartContextMenu']);   // the menu is not a dialog

  const outside = h.node('BUTTON');
  h.setActive(outside);
  assert.equal(h.press('Tab', outside), true);
  assert.equal(h.doc.activeElement, hSummary, 'Help is the nearest entry below the menu that has a dialog');
});

test('a return target OUTSIDE the dialog now on top is not used — the heading is', () => {
  // A opened from the chart; B opened over A; A closed out of order (a parent closing under
  // its child). A's recorded return target is the chart control, which is BEHIND B's
  // aria-modal — putting the user there would be the original defect by another route.
  const h = makeHarness();
  const chart = h.node('DIV', { tabindex: '0' });
  const aClose = h.node('BUTTON');
  const a = h.dialog('dialog', [aClose], { name: 'A' });
  const bHeading = h.node('H2', { id: 'b-title', tabindex: '-1' });
  const bClose = h.node('BUTTON');
  const b = h.dialog('dialog', [bClose], { name: 'B', labelledBy: 'b-title' });
  h.doc.getElementById = (id) => (id === 'b-title' ? bHeading : null);
  h.setActive(chart);
  h.mountDialogs(a);            // [A], return target: chart
  h.setActive(aClose);
  h.mountDialogs(a, b);         // [A, B], return target: aClose
  h.setActive(null);            // focus dropped (the closing render took it) — not in B

  h.api.setModalStack(['B']);   // A closed underneath B
  assert.equal(h.doc.activeElement, bHeading,
    'the chart is outside B, so B\'s heading is where the user goes — never behind an aria-modal');
});

test('closing a dialog UNDERNEATH the top one leaves focus where it is, in the top one', () => {
  // A parent closing under its child, or a late close event: the user is in B, A goes away
  // beneath them. Yanking them to B's heading would be a focus bug of this file's own making.
  const h = makeHarness();
  const aClose = h.node('BUTTON');
  const a = h.dialog('dialog', [aClose], { name: 'A' });
  const bHeading = h.node('H2', { id: 'b-title', tabindex: '-1' });
  const bInput = h.node('INPUT');
  const b = h.dialog('dialog', [bInput], { name: 'B', labelledBy: 'b-title' });
  h.doc.getElementById = (id) => (id === 'b-title' ? bHeading : null);
  h.mountDialogs(a);
  h.setActive(aClose);
  h.mountDialogs(a, b);
  h.setActive(bInput);

  h.api.setModalStack(['B']);   // A closed underneath B
  assert.equal(h.doc.activeElement, bInput, 'the user was already in the top dialog; nothing should move');
});

test('a disabled opener is not a place to return to — the heading is', () => {
  const h = makeHarness();
  const sHeading = h.node('H2', { id: 's-title', tabindex: '-1' });
  const opener   = h.node('BUTTON', { disabled: '' });   // disabled itself after opening
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [opener, sClose], { name: 'Settings', labelledBy: 's-title' });
  const editor   = h.dialog('dialog', [h.node('BUTTON')], { name: 'ThemeEditor' });
  h.doc.getElementById = (id) => (id === 's-title' ? sHeading : null);
  h.mountDialogs(settings);
  h.setActive(opener);
  h.mountDialogs(settings, editor);
  h.setActive(null);

  h.api.setModalStack(['Settings']);
  assert.equal(h.doc.activeElement, sHeading, 'a disabled control cannot take focus; the heading can');
});

test('a re-open that moves an entry to the top keeps the return targets it already knew', () => {
  // F1 with Help already open UNDER Settings: the C# stack moves Help to the top and pushes
  // [Settings, Help]; this side saw [Help, Settings]. That is a reorder — the rebuild path —
  // and Settings' return target must survive it, because Settings will still close later.
  const h = makeHarness();
  const chart    = h.node('DIV', { tabindex: '0' });
  const hSummary = h.node('SUMMARY');
  const help     = h.dialog('dialog', [hSummary], { name: 'Help' });
  const opener   = h.node('BUTTON');
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [opener, sClose], { name: 'Settings' });
  h.setActive(chart);
  h.mountDialogs(help);                 // [Help], Help's return target: chart
  h.setActive(hSummary);
  h.mountDialogs(help, settings);       // [Help, Settings], Settings' return target: hSummary
  h.setActive(sClose);

  h.api.setModalStack(['Settings', 'Help']);   // F1 again: Help moved to the top (a reorder)
  assert.deepEqual(h.api._modalStack.map(e => e.name), ['Settings', 'Help']);
  assert.equal(h.api._modalStack[0].returnTo, hSummary, 'Settings still knows where it came from');
  assert.equal(h.api._modalStack[1].returnTo, chart, 'and so does Help');
});

test('a return target that has left the document is not used — the heading is', () => {
  const h = makeHarness();
  const sHeading = h.node('H2', { id: 's-title', tabindex: '-1' });
  const opener   = h.node('BUTTON', {}, { detached: true });   // re-rendered away meanwhile
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [opener, sClose], { name: 'Settings', labelledBy: 's-title' });
  const editor   = h.dialog('dialog', [h.node('BUTTON')], { name: 'ThemeEditor' });
  h.doc.getElementById = (id) => (id === 's-title' ? sHeading : null);
  h.mountDialogs(settings);
  h.setActive(opener);
  h.mountDialogs(settings, editor);
  h.setActive(null);

  h.api.setModalStack(['Settings']);
  assert.equal(h.doc.activeElement, sHeading, 'a detached opener cannot take focus; the heading can');
});

test('closing a stacked dialog returns focus to the control that opened it', () => {
  // Settings' "New theme" button opens the theme editor. When the editor closes, Settings is
  // still open and the user should be back on that button — not on <body>, which is where the
  // closing render used to leave them (the dispatcher only sends focus to the chart when the
  // LAST modal closes, and nothing else moved it).
  const h = makeHarness();
  const newTheme = h.node('BUTTON');
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [newTheme, sClose], { name: 'Settings' });
  const tInput   = h.node('INPUT');
  const tClose   = h.node('BUTTON');
  const editor   = h.dialog('dialog', [tInput, tClose], { name: 'ThemeEditor' });
  h.mountDialogs(settings);                 // stack: [Settings]
  h.setActive(newTheme);                    // the user is on the button that opens the editor
  h.mountDialogs(settings, editor);         // stack: [Settings, ThemeEditor] — push records newTheme
  h.setActive(tClose);                      // the user worked in the editor

  h.api.setModalStack(['Settings']);        // the editor closed; Settings remains
  assert.equal(h.doc.activeElement, newTheme, 'focus must return to the control that opened the closed dialog');
  assert.equal(h.api._openModalCount, 1);
});

test('when the opener is no longer rendered, focus returns to the top dialog\'s heading', () => {
  const h = makeHarness();
  const heading  = h.node('H2', { id: 's-title', tabindex: '-1' });
  const opener   = h.node('BUTTON', {}, { hidden: true });   // e.g. on a tab panel now hidden
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [opener, sClose], { name: 'Settings', labelledBy: 's-title' });
  const editor   = h.dialog('dialog', [h.node('BUTTON')], { name: 'ThemeEditor' });
  h.doc.getElementById = (id) => (id === 's-title' ? heading : null);
  h.mountDialogs(settings);
  h.setActive(opener);
  h.mountDialogs(settings, editor);
  h.setActive(null);

  h.api.setModalStack(['Settings']);
  assert.equal(h.doc.activeElement, heading, 'a hidden opener is not a place to put the user; the heading is');
});

test('the LAST close moves nothing here — the chart focus request is the dispatcher\'s', () => {
  const h = makeHarness();
  const sClose   = h.node('BUTTON');
  const settings = h.dialog('dialog', [sClose], { name: 'Settings' });
  const outside  = h.node('BUTTON');
  h.setActive(outside);
  h.mountDialogs(settings);                 // records outside as the return target
  h.setActive(sClose);

  h.api.setModalStack([]);
  assert.equal(h.doc.activeElement, sClose, 'no dialog remains, so nothing is refocused from here');
  assert.equal(h.api._openModalCount, 0);
  assert.equal(h.api._modalStack.length, 0);
});

test('an out-of-step stack is rebuilt from the names rather than thrown away', () => {
  const h = makeHarness();
  const sSearch  = h.node('INPUT');
  const settings = h.dialog('dialog', [sSearch], { name: 'Settings' });
  const hSummary = h.node('SUMMARY');
  const help     = h.dialog('dialog', [hSummary], { name: 'Help' });
  h.mountDialogs(help, settings);
  h.api.setModalStack(['Wallet']);                       // something this side never saw
  h.api.setModalStack(['Settings', 'Help', 'Wallet']);   // two pushes at once — cannot diff
  assert.deepEqual(h.api._modalStack.map(e => e.name), ['Settings', 'Help', 'Wallet']);
  assert.equal(h.api._openModalCount, 3);

  // Wallet has no element; Help is the nearest entry with one, so the trap still works.
  const outside = h.node('BUTTON');
  h.setActive(outside);
  assert.equal(h.press('Tab', outside), true);
  assert.equal(h.doc.activeElement, hSummary);
});

// ── Scroll keys inside a dialog (2026-09-01 accessibility audit) ────────────

test('scroll keys are released while a modal is open, so a tall dialog can be read', () => {
  // CommandDispatcher's allowedWhileModalOpen list is Escape plus F1-F4 and nothing
  // else, so preventDefault here bought nothing and cost the ability to READ a dialog.
  // HelpModal has two focusable elements with ~400 lines of guide between them: the
  // keyboard reference could not be scrolled by keyboard.
  const h = makeHarness();
  h.api.setModalStack(['Help']);
  for (const key of ['ArrowDown', 'ArrowUp', 'PageDown', 'PageUp', 'Home', 'End']) {
    assert.equal(h.press(key, h.node('H2', { tabindex: '-1' })), false,
      `${key} was swallowed inside a dialog, so the content cannot be scrolled`);
  }
  assert.deepEqual(keysSent(h.calls), [], 'and no chart command fires either');
});

test('a <summary> disclosure is a tab stop, so Tab is not pinned on a details-built dialog', () => {
  // THE REGRESSION, and it reached main. HelpModal is built from 37 <details> blocks;
  // <summary> is focusable by default, so the browser's tab order had ~19 stops while
  // focusableSelector knew about 2. Every Tab landed on a summary, which is inside the
  // dialog but absent from the trap's list, so the `idx === -1` branch treated it as an
  // escape and snapped focus back to `first`. Focus bounced on one control forever, in
  // BOTH directions — and the release that freed the scroll keys so the keyboard
  // reference could be read is the one that made it unreadable by Tab.
  const h = makeHarness();
  const close   = h.node('BUTTON');
  const summary = h.node('SUMMARY');
  const d = h.dialog('dialog', [close, summary]);
  h.mountDialogs(d);
  h.setActive(close);

  // From the first of two stops, a forward Tab is an ordinary move the browser owns.
  assert.equal(h.press('Tab', close), false,
    'Tab from the first of two real tab stops was trapped — the summary is not in the ' +
    'trap\'s focusable list, so it snapped focus back and pinned the dialog');
});

test('an element inside the dialog that is genuinely NOT a tab stop still seeds the trap', () => {
  // The other half, so the fix above cannot be "delete the idx === -1 branch". The opening
  // <h2 tabindex="-1"> is inside the dialog and is deliberately not a tab stop; a Tab from
  // it must still be claimed and seeded, or the browser walks out of the dialog.
  const h = makeHarness();
  const only = h.node('BUTTON');
  const heading = h.node('H2', { tabindex: '-1' });
  const d = h.dialog('dialog', [only]);
  heading.parent = d;
  h.mountDialogs(d);
  h.setActive(heading);

  assert.equal(h.press('Tab', heading), true,
    'Tab from the non-focusable heading must be trapped and seeded');
  assert.equal(h.doc.activeElement, only);
});

test('a SHIFTED arrow is not a scroll key: under a dialog it still reaches the dispatcher', () => {
  // The dispatcher answers Shift+Arrow under a dialog since 2026-09-03 — "Not while
  // Properties is open. Escape closes it." — or runs it under the Object Tree. Released here
  // as a scroll key, that sentence would be unreachable from a button or the heading, i.e.
  // from most of the dialog it names.
  const h = makeHarness();
  h.api.setModalStack(['Properties']);
  const button = h.node('BUTTON');
  assert.equal(h.press('ArrowRight', button, { shift: true }), true, 'the chord was released to the browser');
  assert.deepEqual(h.calls.filter(c => c[0] === 'OnKeyDown').map(c => c.slice(1)),
    [['RIGHT', true, false, false]]);
  // The unshifted arrow is still the dialog's, so it can be read.
  assert.equal(h.press('ArrowDown', h.node('H2', { tabindex: '-1' })), false);
});

test('scroll keys are still trapped inside a dialog composite widget', () => {
  // None of the three NavigateTablistAsync callers calls preventDefault — they rely on
  // this file for it. Releasing the key here would move the tab AND scroll the dialog.
  const h = makeHarness();
  h.api.setModalStack(['Help']);
  const tablist = h.node('DIV', { role: 'tablist' });
  const tab = h.node('BUTTON', { role: 'tab' }, { parent: tablist });

  assert.equal(h.press('ArrowRight', tab), true,
    'a tablist consumes arrows itself and needs the browser scroll suppressed');
});

test('scroll keys still drive the chart when no modal is open', () => {
  const h = makeHarness();
  h.api.setChartFocused(true);
  assert.equal(h.press('ArrowRight', h.node('DIV')), true);
  assert.deepEqual(keysSent(h.calls), ['RIGHT'], 'chart navigation must be untouched');
});

// ── The modal background is inert ───────────────────────────────────────────
//
// `aria-modal="true"` is advisory. It asks the screen reader not to describe anything
// outside the dialog and does nothing at all about focus. Measured on 2026-09-04: with the
// AT-SPI bridge attached and Orca running, 6 of 14 modals lost focus to somewhere outside
// themselves, every one of those moves carrying an EMPTY JavaScript stack — dispatched by
// the embedder, not by page script. `inert` is the standard treatment and the only one that
// works against a mover the page cannot intercept: it removes the destinations.

const REGIONS = ['HEADER', 'NAV', 'MAIN', 'SECTION', 'FOOTER'];

function background(h) {
  return h.mountBackground(...REGIONS.map(tag => h.node(tag, { 'data-background-region': '' })));
}

test('the background is NOT inert with no modal open', () => {
  // The vacuity floor for every assertion below. Without it, a build that inerted the
  // chrome unconditionally — i.e. one that silenced and unfocusable-d the whole terminal
  // for the entire session — passes the "inert while open" test perfectly.
  const h = makeHarness();
  const regions = background(h);
  h.api.setModalStack([]);
  assert.deepEqual(regions.map(r => r.hasAttribute('inert')), [false, false, false, false, false]);
});

test('every background region goes inert when a modal opens', () => {
  const h = makeHarness();
  const regions = background(h);
  h.api.setModalStack(['Settings']);
  assert.deepEqual(regions.map(r => r.hasAttribute('inert')), [true, true, true, true, true]);
});

test('the background stays inert while a SECOND modal is open on top', () => {
  const h = makeHarness();
  const regions = background(h);
  h.api.setModalStack(['Settings']);
  h.api.setModalStack(['Settings', 'Help']);
  assert.ok(regions.every(r => r.hasAttribute('inert')), 'two open dialogs is still "a modal is open"');
});

test('closing one of two modals leaves the background inert', () => {
  // The bug this rules out is an edge-triggered toggle: "a modal closed, so clear inert".
  // Escape out of Help while Settings is still open and the toolbar behind BOTH dialogs
  // would come back to life.
  const h = makeHarness();
  const regions = background(h);
  h.api.setModalStack(['Settings', 'Help']);
  h.api.setModalStack(['Settings']);
  assert.ok(regions.every(r => r.hasAttribute('inert')), 'one dialog is still open');
});

test('the background comes back when the LAST modal closes', () => {
  const h = makeHarness();
  const regions = background(h);
  h.api.setModalStack(['Settings']);
  h.api.setModalStack([]);
  assert.deepEqual(regions.map(r => r.hasAttribute('inert')), [false, false, false, false, false]);
});

test('a region rendered while a modal was already open is caught by the next change', () => {
  // Re-applied on every stack change rather than toggled on the edges. The touch nav bar
  // and the tab bar can both appear mid-session; one that arrived during a modal and was
  // never told would sit live and focusable underneath the dialog.
  const h = makeHarness();
  background(h);
  h.api.setModalStack(['Settings']);
  const late = h.node('NAV', { 'data-background-region': '' });
  h.mountBackground(late);
  assert.equal(late.hasAttribute('inert'), false, 'nothing has re-scanned yet');
  h.api.setModalStack(['Settings', 'Help']);
  assert.equal(late.hasAttribute('inert'), true);
});

test('the return target is captured BEFORE the background goes inert', () => {
  // Why _applyBackgroundInert is called at the END of setModalStack and not at the top.
  // The push branch records document.activeElement as the element to give focus back to,
  // and at push time that element is still in the BACKGROUND — the push arrives before the
  // render that shows the dialog. Inerting first blurs it, and the entry is created holding
  // whatever the browser dropped focus onto instead of the control the user pressed.
  //
  // The tab bar is the region used here because it is the one that is really focusable:
  // .tab-bar carries tabindex="0" and is a genuine tab stop behind every dialog.
  const h = makeHarness();
  const tabBar = h.node('DIV', { 'data-background-region': '', tabindex: '0' });
  h.mountBackground(tabBar);
  h.setActive(tabBar);

  h.api.setModalStack(['Settings']);

  assert.equal(h.api._modalStack[0].returnTo, tabBar,
    'the entry recorded the background control, not what inert blurred it to');
  assert.equal(tabBar.hasAttribute('inert'), true, 'and the background did go inert');
});

test('focusElement retries an element that refuses focus, and takes it once it stops', () => {
  // An element inside an inert subtree accepts focus() and does nothing with it. The last
  // modal's close races: CommandDispatcher publishes RequestChartFocusEvent from its own
  // ModalStack.Changed handler, and the call that CLEARS inert is a different subscriber to
  // the same event. So "found the element" is not success — "it took focus" is.
  const h = makeHarness();
  let inert = true;
  const chart = h.node('DIV', { id: 'chart-interact-zone' });
  // requestAnimationFrame is synchronous in this harness, so the retry runs immediately;
  // lifting the refusal on the first retry frame models inert being cleared a beat later.
  chart.focus = function () {
    if (inert) { inert = false; return; }   // silently refused, exactly as inert refuses
    h.setActive(chart);
    chart.focused = true;
  };
  h.doc.getElementById = (id) => (id === 'chart-interact-zone' ? chart : null);

  h.api.focusElement('chart-interact-zone');

  assert.equal(chart.focused, true, 'the retry landed the focus the first attempt was refused');
});

test('focusElement never pulls focus back from where the user has since gone (A2k K42)', () => {
  // The retry waits for a dialog that has not rendered yet. If the user moves meanwhile, a late
  // frame that still landed the focus would yank them out of wherever they went.
  const h = makeHarness();
  const target = h.node('DIV', { id: 'late' });
  const elsewhere = h.node('BUTTON');
  let lookups = 0;
  h.doc.getElementById = (id) => {
    if (id !== 'late') return null;
    if (lookups++ === 0) { h.setActive(elsewhere); return null; }   // not rendered; the user moves
    return target;                                                   // rendered a frame later
  };

  h.api.focusElement('late');

  assert.equal(target.focused, false, 'the late frame took focus back from the user');
  assert.equal(h.doc.activeElement, elsewhere);
});

test('once the chart loses focus, a letter typed elsewhere is not a chart command (A2k K44)', () => {
  // setChartFocused(false) is what stops H from hiding the focused series while the user types
  // an "h" into a custom editor. A flag that only ever turns on arms every letter for good the
  // first time the chart is focused.
  const h = makeHarness();
  h.api.setChartFocused(true);
  h.api.setChartFocused(false);
  assert.equal(h.press('h', h.node('DIV')), false);
  assert.deepEqual(keysSent(h.calls), []);
});

test('text size is held between 50% and 250% (A2k K45)', () => {
  // Settings → Appearance → Text size. A saved or imported value outside the range must not
  // shrink the interface to nothing or blow it past the viewport.
  const h = makeHarness();
  h.doc.documentElement = { style: {} };
  for (const [pct, px] of [[1000, '40px'], [10, '8px'], [0, '8px'], [125, '20px']]) {
    h.api.setUiScale(pct);
    assert.equal(h.doc.documentElement.style.fontSize, px, `${pct}%`);
  }
});

test('a desktop that also reports a coarse pointer is not a touch device (A2k K46)', () => {
  // Desktop Linux input stacks (accessibility setups among them) can report the PRIMARY pointer
  // as coarse. The touch toolbar would then sit in the accessibility tree of a desktop screen
  // reader for good. A fine pointer anywhere is the discriminator.
  const media = (coarse, fine) => (q) => ({ matches: q === '(pointer: coarse)' ? coarse : q === '(any-pointer: fine)' ? fine : false });
  const h = makeHarness();
  for (const [coarse, fine, expected] of [[true, true, false], [true, false, true], [false, true, false]]) {
    h.win.matchMedia = media(coarse, fine);
    assert.equal(h.api.isTouchCapable(), expected, `coarse=${coarse} fine=${fine}`);
  }
});

test('the chart metrics carry the device pixel ratio, so HiDPI renders sharp (A2k K47)', () => {
  const h = makeHarness();
  const el = h.node('DIV');
  el.getBoundingClientRect = () => ({ width: 800, height: 400 });
  h.doc.getElementById = (id) => (id === 'chart' ? el : null);
  h.win.devicePixelRatio = 2;
  assert.deepEqual([...h.api.getChartMetrics('chart')], [800, 400, 2]);
  h.win.devicePixelRatio = undefined;
  assert.deepEqual([...h.api.getChartMetrics('chart')], [800, 400, 1], 'no ratio reported: 1');
  assert.deepEqual([...h.api.getChartMetrics('missing')], [0, 0, 1]);
});

test('focusElement gives up on an element that never accepts focus', () => {
  // The retry is bounded. A permanently unfocusable id must cost ten frames and stop, not
  // spin — and must not leave the harness (or a browser) in a loop.
  const h = makeHarness();
  let attempts = 0;
  const el = h.node('DIV', { id: 'never' }, { refusesFocus: true });
  el.focus = () => { attempts++; };
  h.doc.getElementById = (id) => (id === 'never' ? el : null);

  h.api.focusElement('never');

  assert.equal(attempts, 10, 'the ~10-frame budget, spent and then abandoned');
});

// ── Report ──────────────────────────────────────────────────────────────────

// ── Three survivors of the A2k campaign (2026-09-24) ─────────────────────────────

test('the Menu key reaches the dispatcher as CONTEXTMENU (keyboard parity with right-click)', () => {
  const h = makeHarness();
  assert.equal(h.press('ContextMenu', h.node('DIV')), true, 'the browser menu must not open over the chart');
  assert.deepEqual(keysSent(h.calls), ['CONTEXTMENU']);
});

test('a modifier chord is hard-stopped, so the browser never sees a reserved shortcut', () => {
  // Ctrl+Shift+T reopens a tab, Ctrl+Shift+N opens a private window: the app binds chords like
  // these, and a later listener (the browser's, the WebView's) must not also act on them.
  const h = makeHarness();
  const r = h.pressEvent('t', h.node('DIV'), { ctrl: true, shift: true });
  assert.equal(r.defaultPrevented, true);
  assert.equal(r.stopped, true);
  const plain = makeHarness();
  plain.api.setChartFocused(true);
  assert.equal(plain.pressEvent('h', plain.node('DIV')).stopped, false, 'an unmodified key is not stopped');
});

test('releasing an arrow stops the sustained navigation tone; other keys do not ask', () => {
  const h = makeHarness();
  h.release('ArrowLeft');
  h.release('h');
  assert.deepEqual(h.calls.filter(c => c[0] === 'OnKeyUp'), [['OnKeyUp', 'ArrowLeft']]);
});

// ── The rebinding capture (Settings → Keyboard → Rebind) ────────────────────────
//
// Measured broken in a real Chromium on 2026-09-24: the capture was a document-level
// listener behind this window-level trap, so a modifier chord was stopped before it arrived
// (the row sat on "waiting..." forever) and Escape was dispatched as a shortcut, closing
// Settings, AND captured, binding the command to Escape.

const captureHarness = () => {
  const h = makeHarness();
  const captured = [];
  const helper = { invokeMethodAsync: (m, ...a) => { captured.push([m, ...a]); return Promise.resolve(); } };
  h.api.captureNextKey(helper);
  return { ...h, captured };
};

test('capture: a modifier chord is captured, and never reaches the dispatcher', () => {
  const h = captureHarness();
  const r = h.pressEvent('y', h.node('BUTTON'), { ctrl: true, alt: true, shift: true, code: 'KeyY' });
  assert.deepEqual(h.captured, [['OnKeyCaptured', 'Y', true, true, true]]);
  assert.deepEqual(keysSent(h.calls), [], 'the chord must not ALSO run the command it is replacing');
  assert.equal(r.defaultPrevented, true);
});

test('capture: Escape cancels, and neither dispatches nor binds', () => {
  const h = captureHarness();
  const r = h.pressEvent('Escape', h.node('BUTTON'));
  assert.deepEqual(h.captured, [['OnKeyCaptureCancelled', false]]);
  assert.deepEqual(keysSent(h.calls), [], 'Escape reaching the dispatcher closes Settings');
  assert.equal(r.defaultPrevented, true);
  assert.equal(r.stopped, true, 'the dialog\'s own Escape handling must not see it either');
});

test('capture: Tab cancels and still moves focus', () => {
  const h = captureHarness();
  const r = h.pressEvent('Tab', h.node('BUTTON'));
  assert.deepEqual(h.captured, [['OnKeyCaptureCancelled', true]], 'viaTab, so .NET does not pull focus back');
  assert.equal(r.defaultPrevented, false, 'binding Tab would take the key that moves between controls');
});

test('capture: a lone modifier waits for the real key', () => {
  const h = captureHarness();
  for (const k of ['Shift', 'Control', 'Alt', 'Meta', 'AltGraph']) h.pressEvent(k, h.node('BUTTON'));
  assert.deepEqual(h.captured, []);
  h.pressEvent('k', h.node('BUTTON'), { ctrl: true, alt: true });
  assert.equal(h.captured.length, 1);
});

test('capture: the key is spelled the way the trap dispatches it', () => {
  // Space was stored as " " while the trap sends "SPACE", so a command rebound to Space never
  // fired. Every key that the trap renames must be captured under the same name.
  for (const [key, expected, mods] of [[' ', 'SPACE', {}], ['ArrowLeft', 'LEFT', {}], ['[', 'OEM4', {}],
                                        ['?', 'OEM2', { shift: true }], [':', 'OEM1', { shift: true }],
                                        ['˝', 'KEYG', { alt: true, shift: true, code: 'KeyG' }]]) {
    const h = captureHarness();
    h.pressEvent(key, h.node('BUTTON'), mods);
    const dispatched = makeHarness();
    dispatched.api.setChartFocused(true);
    dispatched.press(key, dispatched.node('DIV'), { ...mods, ctrl: true });
    assert.equal(h.captured[0][1], expected, `captured ${JSON.stringify(key)}`);
    assert.equal(keysSent(dispatched.calls)[0], expected, `dispatched ${JSON.stringify(key)}`);
  }
});

test('capture: one key only, then the trap is back to normal', () => {
  const h = captureHarness();
  h.pressEvent('k', h.node('BUTTON'), { ctrl: true, alt: true });
  h.pressEvent('F5', h.node('BUTTON'));
  assert.equal(h.captured.length, 1);
  assert.deepEqual(keysSent(h.calls), ['F5']);
});

// The capture bound to its field (an accessibility review of the first fix, 2026-09-24): with
// focus on a button, NVDA and JAWS stay in browse mode and eat letters and arrows, and a
// capture nothing disarmed swallowed the next key pressed anywhere.
const fieldCaptureHarness = () => {
  const h = makeHarness();
  const listeners = {};
  const field = h.node('INPUT');
  field.addEventListener = (t, fn) => { listeners[t] = fn; };
  field.removeEventListener = (t, fn) => { if (listeners[t] === fn) delete listeners[t]; };
  h.doc.getElementById = (id) => (id === 'rebind-capture' ? field : null);
  const captured = [];
  const helper = { invokeMethodAsync: (m, ...a) => { captured.push([m, ...a]); return Promise.resolve(); } };
  h.api.captureNextKey(helper, 'rebind-capture');
  return { ...h, field, captured, blur: () => listeners.blur && listeners.blur() };
};

test('capture: the field takes focus, so a screen reader is in focus mode', () => {
  const h = fieldCaptureHarness();
  assert.equal(h.doc.activeElement, h.field);
});

test('capture: a key aimed somewhere else is not captured', () => {
  const h = fieldCaptureHarness();
  h.pressEvent('k', h.node('BUTTON'), { ctrl: true, alt: true });
  assert.deepEqual(h.captured, []);
  h.pressEvent('k', h.field, { ctrl: true, alt: true });
  assert.deepEqual(h.captured, [['OnKeyCaptured', 'K', false, true, true]]);
});

test('capture: leaving the field cancels, once', () => {
  const h = fieldCaptureHarness();
  h.blur();
  h.blur();
  assert.deepEqual(h.captured, [['OnKeyCaptureCancelled', false]]);
  h.pressEvent('k', h.field, { ctrl: true, alt: true });
  assert.equal(h.captured.length, 1, 'disarmed: nothing more is captured');
});

test('capture: Tab from the field cancels without a second cancel from the blur', () => {
  const h = fieldCaptureHarness();
  h.pressEvent('Tab', h.field);
  h.blur();
  assert.deepEqual(h.captured, [['OnKeyCaptureCancelled', true]]);
});

test('capture: an auto-repeat is not a new press', () => {
  const h = fieldCaptureHarness();
  h.pressEvent('Enter', h.field, { repeat: true });
  assert.deepEqual(h.captured, []);
});

test('capture: cancelKeyCapture disarms it, so the next key is not swallowed', () => {
  const h = captureHarness();
  h.api.cancelKeyCapture();
  const r = h.pressEvent('Tab', h.node('BUTTON'));
  assert.deepEqual(h.captured, []);
  assert.equal(r.defaultPrevented, false);
});

let failed = 0;
for (const [name, err] of results) {
  if (err) { failed++; console.error(`FAIL  ${name}\n      ${err.message}`); }
  else console.log(`ok    ${name}`);
}
console.log(`\n${results.length - failed}/${results.length} passed`);
process.exit(failed ? 1 : 0);
