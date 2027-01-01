// Widget roles the browser (or the widget's own key handler) activates with Space.
// Native <button> and <summary> are matched by tag; everything else declares a role.
//
// <a href> is deliberately ABSENT: Space does not activate a link in any browser — it
// scrolls — so excluding links would cost the chart-play shortcut and buy no activation.
const SPACE_ACTIVATION_ROLES = [
    'button', 'checkbox', 'switch', 'radio', 'tab', 'option', 'treeitem',
    'menuitem', 'menuitemcheckbox', 'menuitemradio',
];

/**
 * Whether pressing Space on this element is meant to activate it, rather than to
 * reach the chart-playback shortcut. Exported on window for the JS test suite.
 */
function isSpaceActivationTarget(target) {
    if (!target) return false;

    const tag = target.tagName;
    if (tag === 'BUTTON' || tag === 'SUMMARY') return true;

    // A disabled control activates nothing, so the shortcut may still have it.
    if (target.hasAttribute && target.hasAttribute('disabled')) return false;

    const role = target.getAttribute ? target.getAttribute('role') : null;
    return !!role && SPACE_ACTIVATION_ROLES.indexOf(role) >= 0;
}

// Keys that scroll a scrollable container. Trapped for the chart, but released back to the
// browser while a modal owns the keyboard — see the guard in the keydown handler.
const SCROLL_KEYS = [
    'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown',
    'Home', 'End', 'PageUp', 'PageDown',
];

// Ctrl chords a text field edits with (paste, copy, cut, select all, undo, redo, Ctrl+Insert
// copy, word and field moves, word deletes, Ctrl+Enter). Released to a text field, never sent
// to .NET. See the guard in the keydown handler. Letters are matched by textChordKey.
const TEXT_EDITING_CHORD_KEYS = [
    'a', 'c', 'v', 'x', 'z', 'y',
    'Home', 'End', 'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown',
    'Backspace', 'Delete', 'Insert', 'Enter',
];

// A chord's key as TEXT_EDITING_CHORD_KEYS names it. A letter is lower-cased. On a non-Latin
// layout Ctrl+V reports the layout's letter (a Russian layout gives the Cyrillic letter on
// that key), so a letter outside A-Z falls back to the physical key, e.code 'KeyV', as
// normalizeKeyName does for Option on a Mac.
function textChordKey(e) {
    const key = e.key;
    if (typeof key !== 'string' || key.length !== 1) return key;
    if (/^[A-Za-z]$/.test(key)) return key.toLowerCase();
    if (typeof e.code === 'string' && /^Key[A-Z]$/.test(e.code)) return e.code.slice(3).toLowerCase();
    return key;
}

// <input> types that take typed text. A checkbox, radio, range or button input is not edited
// by the chords above.
const TEXT_INPUT_TYPES = ['text', 'search', 'url', 'email', 'password', 'number', 'tel'];

// Composite widgets that consume arrow keys themselves. Focus inside one of these keeps the
// trapped behaviour even while a modal is open, because the widget's own handler needs the
// key and relies on this file to suppress the browser's scroll.
const ARROW_WIDGET_SELECTOR =
    '[role="tablist"], [role="tab"], [role="tree"], [role="treeitem"], ' +
    '[role="listbox"], [role="option"], [role="menu"], [role="menuitem"], ' +
    '[role="radiogroup"], [role="slider"], [role="spinbutton"], [role="grid"]';

/**
 * The key name ShortcutManager expects for a keydown. Used by the shortcut trap AND by the
 * rebinding capture: until 2026-09-24 the capture sent the raw e.key, so a command rebound to
 * Space was stored as " " while the trap sent "SPACE", and the new binding could never fire.
 */
const PUNCTUATION_BY_CODE = { Comma: ',', Period: '.', Quote: "'", Slash: '/', Semicolon: ';' };

function normalizeKeyName(e, isAltGr) {
    let key = e.key;
    // With Alt held, macOS (Option) reports the TRANSFORMED character: Option+Shift+G
    // is '˝' on a US Mac, so the lookup for Ctrl+Alt+Shift+G found nothing and the
    // chord was dead with no announcement. The physical key is in e.code ('KeyG',
    // 'Digit1'), which NormalizeKey already maps to 'G' / '1'. Never for AltGr (see
    // the trap), and not for a dead key ('Dead' is not a single character, so it falls
    // through unchanged — no shipped chord sits on a dead key on a US Mac today).
    if (e.altKey && !isAltGr && typeof key === 'string' && key.length === 1 && !/^[A-Za-z0-9]$/.test(key)
        && typeof e.code === 'string' && /^(Key[A-Z]|Digit[0-9])$/.test(e.code)) {
        key = e.code;
    }
    // The same for the punctuation keys the bar lists sit on: Option+Shift+comma is '¯' on a
    // US Mac, so Ctrl+Alt+Shift+comma (formations on or off) would match nothing.
    else if (e.altKey && !isAltGr && typeof key === 'string' && key.length === 1 && !/^[A-Za-z0-9]$/.test(key)
        && typeof e.code === 'string' && PUNCTUATION_BY_CODE[e.code] !== undefined) {
        key = PUNCTUATION_BY_CODE[e.code];
    }
    if (key === 'ArrowLeft') key = 'LEFT';
    else if (key === 'ArrowRight') key = 'RIGHT';
    else if (key === 'ArrowUp') key = 'UP';
    else if (key === 'ArrowDown') key = 'DOWN';
    else if (key === ' ') key = 'SPACE';
    else if (key === '[') key = 'OEM4';
    else if (key === ']') key = 'OEM6';
    else if (key === '{') key = 'OEM4';
    else if (key === '}') key = 'OEM6';
    else if (key === '\\') key = 'OEM5';
    else if (key === '-') key = 'OEMMINUS';
    else if (key === '=') key = 'OEMPLUS';
    else if (key === '_') key = 'OEMMINUS';
    else if (key === '+') key = 'OEMPLUS';
    // Shift+/ produces '?' — the browser reports the character a keypress PRODUCES, not
    // the key that was pressed — so a binding on '/' with Shift held would never match.
    // Both land on OEM2, which NormalizeKey resolves back to '/'.
    else if (key === '/') key = 'OEM2';
    else if (key === '?') key = 'OEM2';
    // Shift+; produces ':' the same way. Both land on OEM1, which NormalizeKey resolves
    // back to ';' — the key that clears a pinned chart formation was unreachable until
    // 2026-09-19 because ':' matched no binding.
    else if (key === ';') key = 'OEM1';
    else if (key === ':') key = 'OEM1';
    else if (key === 'Delete') key = 'DELETE';
    else if (key === 'Escape') key = 'ESCAPE';
    else if (key === 'ContextMenu') key = 'CONTEXTMENU';
    return key;
}

window.accessibleTrader = {

    // Exposed for tests; the keydown trap calls the module-scope function directly.
    _isSpaceActivationTarget: isSpaceActivationTarget,

    // Exposed for tests: the scroll-key release must be provably scoped.
    _scrollKeys: SCROLL_KEYS,
    _arrowWidgetSelector: ARROW_WIDGET_SELECTOR,

    // THE ordered modal stack, bottom first, as pushed by MainLayout from the C# ModalStack
    // on every open/close: `[{ name, returnTo }]`. `name` is the ModalName the dialog
    // published and wears as `data-modal-name`; `returnTo` is the element that had focus
    // when the entry was pushed — the control that opened it, because the push arrives
    // before the render that shows the dialog — and is where focus goes back to when that
    // dialog closes while others remain open. When non-empty, the Tab trap is armed, and the
    // top entry's name is resolved to a dialog element at trap time by the ARIA dialog-family
    // lookup (role="dialog" OR role="alertdialog"). Keep that selector and this comment in
    // step — they drifted once already.
    //
    // This replaced a bare counter fed by `setModalOpen(true|false)`. A counter can say
    // whether a modal is open; it cannot say which one is on top, and "top" was being read
    // off DOM order instead — which is MainLayout's constant render order, not open order.
    _modalStack: [],

    // Derived from _modalStack.length. Kept because the browser harness and the scan guards
    // read it as "the app's own count of open modals".
    _openModalCount: 0,

    // Tracks whether the chart element currently has keyboard focus. Driven by
    // ChartArea's @onfocus/@onblur handlers which call setChartFocused(true|false).
    // Used to gate single-letter chart commands (h, m, p, drawing-tool letters)
    // so they only trap keystrokes when the chart is the active focus target.
    // Without this, typing 'h' inside any custom (non-native) input would trigger
    // the "hide" command instead of inserting the letter.
    //
    // Starts FALSE because the app launches with focus on the WebView's banner
    // heading, not the chart — chart commands should not fire until the user has
    // explicitly put focus into the chart (via Tab, mouse click, or
    // Ctrl+Alt+Shift+C).
    _chartFocused: false,

    // True once registerKeyboardHandler has finished wiring the window-level listeners.
    //
    // This exists because "the page has loaded" and "a keystroke reaches the app" are two
    // different moments on the web host: the markup arrives from the server render, then the
    // Blazor circuit connects, and only then does GlobalInputService.InitializeAsync call into
    // here. A keystroke sent in between is silently dropped — there is no listener yet — which
    // on a slow first connect looks exactly like a broken shortcut.
    //
    // The browser harness (AccessibleTrader.BrowserTests) waits on this before pressing
    // anything, so a failure there means the shortcut is wrong rather than early.
    _inputReady: false,

    /**
     * Called from .NET (CommandDispatcher / ChartFocusService) when the focus ring
     * enters or leaves the chart region. When false, single-letter chart commands
     * are skipped in the keydown trap; modifier chords and function keys still fire.
     */
    setChartFocused: function (focused) {
        this._chartFocused = !!focused;
    },

    /**
     * Called from MainLayout with the WHOLE ordered stack of open modal names, bottom
     * first, after every open or close. Replaces what was known before rather than
     * adjusting it, so one dropped call cannot leave this side a modal out of step for
     * the rest of the session.
     *
     * Exactly one entry changes per call in practice, and the diff below assumes at
     * most one push or one removal; anything else (or a disagreement about the entries
     * that should have stayed) rebuilds from the names alone, with no return targets —
     * the trap still works, only the close-time focus return degrades to the heading.
     *
     * On a removal that leaves other modals open, focus is put back where it was when
     * the removed modal opened, provided that element is still rendered and inside the
     * dialog now on top; otherwise the top dialog's labelling heading. When the LAST
     * modal closes nothing is done here — CommandDispatcher publishes
     * RequestChartFocusEvent and the chart takes focus, as before — except for a dialog
     * in _returnsFocusItself, which goes back to where the user was.
     */
    setModalStack: function (names) {
        names = Array.isArray(names) ? names.map(n => (n === null || n === undefined) ? null : String(n)) : [];
        const prev = this._modalStack;
        let next = null;
        let removed = null;

        // First index at which the two sequences disagree (names.length / prev.length when
        // one is a prefix of the other).
        let d = 0;
        while (d < prev.length && d < names.length && prev[d].name === names[d]) d++;

        if (names.length === prev.length + 1 && prev.slice(d).every((e, k) => e.name === names[d + 1 + k])) {
            next = prev.slice(0, d);
            next.push({ name: names[d], returnTo: document.activeElement });
            next = next.concat(prev.slice(d));
        } else if (names.length === prev.length - 1 && prev.slice(d + 1).every((e, k) => e.name === names[d + k])) {
            removed = prev[d];
            next = prev.slice(0, d).concat(prev.slice(d + 1));
        } else if (names.length === prev.length && d === names.length) {
            next = prev;                                    // nothing changed
        } else {
            // Out of step (two changes at once, a dropped call, a re-open that moved an entry to
            // the top): rebuild from the names, keeping the return target of every entry this
            // side still recognises by name. Only entries it has never seen lose theirs.
            next = names.map(n => ({ name: n, returnTo: (prev.find(e => e.name === n) || {}).returnTo || null }));
        }

        this._modalStack = next;
        this._openModalCount = next.length;

        // AFTER the diff above, never before: the push branch records `returnTo` as
        // document.activeElement, and inerting the background first would have already
        // moved focus off it onto <body>. The background is what the user was in.
        this._applyBackgroundInert();

        if (removed && next.length > 0) this._returnFocusAfterClose(removed);
        else if (removed && this._returnsFocusItself.indexOf(removed.name) >= 0) this._returnFocusToPage(removed);
    },

    /**
     * The update window, which opens without the user asking, and Report this chart, opened
     * from the shared-chart strip. When the last one closes, focus goes back to where the user
     * was, not to the chart (CommandDispatcher leaves these to this; ModalStack.ReturnsFocusItself
     * names the same ones).
     */
    _returnsFocusItself: ['Update available', 'ReportSharedChart', 'Share'],

    /** Back to the element that had focus when the dialog opened, or to the chart if it is gone. */
    _returnFocusToPage: function (removed) {
        const target = removed.returnTo;
        const usable = target && target.isConnected && target.focus && target !== document.body
                    && !(target.hasAttribute && target.hasAttribute('disabled'))
                    && target.getClientRects().length > 0
                    && !this._visibleDialogs().some(dlg => dlg.contains(target));
        if (usable) {
            target.focus();
            if (document.activeElement === target) return;
        }
        this.focusElement('chart-interact-zone');
    },

    /**
     * The app chrome behind a modal, tagged at the source in the components that own each
     * root element: header, toolbar, tab bar, chart <main>, indicator bar, touch nav bar,
     * status bar, footer.
     *
     * It is an opt-IN list rather than "everything except the dialog" on purpose. The two
     * ARIA speech buffers are siblings of <main>, not inside it, and they are THE announcing
     * channel of a screen-reader-first app — `inert` strips a subtree out of the
     * accessibility tree entirely, so inerting a common wrapper would not merely mute the
     * background, it would silence the application while any dialog was open. Nothing that
     * a modal-open state should hide is reachable without a tag, and nothing that must keep
     * speaking can acquire one by accident.
     */
    _backgroundRegionSelector: '[data-background-region]',

    /**
     * Marks the background chrome `inert` while any modal is open, and clears it when the
     * last one closes.
     *
     * <p>`aria-modal="true"` is ADVISORY: it asks the screen reader not to describe anything
     * outside the dialog, and does nothing about focus, clicks, or an AT that walks the tree
     * anyway. Measured on 2026-09-04: with the AT-SPI bridge attached and Orca running, 6 of
     * 14 modals lost focus to somewhere outside themselves — background toolbar buttons, the
     * body, a heading behind the dialog — with an EMPTY JavaScript stack, i.e. moved by the
     * embedder rather than by page script. No amount of app-side re-focusing wins that race;
     * `inert` removes the destinations instead.</p>
     *
     * <p>Re-applied on every stack change rather than toggled on the edges, so a background
     * element that Blazor added while a modal was open (a tab bar rendering its first tab, a
     * touch nav bar appearing) is caught by the next change instead of staying live
     * underneath the dialog.</p>
     */
    _applyBackgroundInert: function () {
        const open = this._modalStack.length > 0;
        const regions = document.querySelectorAll(this._backgroundRegionSelector);
        for (let i = 0; i < regions.length; i++) {
            // The attribute, not the IDL property: the attribute is what the CSS
            // `[inert]` rules and the browser harness both read, and setting it is what
            // older engines that shipped the attribute before the property understand.
            if (open) regions[i].setAttribute('inert', '');
            else regions[i].removeAttribute('inert');
        }
    },

    /**
     * After a stacked close: back to the control that opened the closed dialog, if it is
     * still rendered and inside the dialog now on top; else that dialog's heading.
     *
     * The call arrives before the render that removes the closed dialog, so this runs
     * while the old dialog is still in the DOM with focus inside it — which is fine, the
     * element being focused is in the dialog beneath and stays. Without this, the closing
     * render removed the focused element and the browser dropped focus on <body>, inside
     * no dialog, with a dialog still open and aria-modal telling the screen reader not to
     * describe anything outside it.
     */
    _returnFocusAfterClose: function (removed) {
        const dialogs = this._visibleDialogs();
        const top = this._topDialog(dialogs);

        // The removed entry was not the top (a parent closed underneath its child, or a close
        // event arrived late): the user is already in the dialog that is on top, and moving
        // them to its heading would be its own focus bug. Leave them where they are.
        if (top && top.contains(document.activeElement)) return;

        const target = removed.returnTo;
        const usable = target && target.isConnected && target.focus
                    && !(target.hasAttribute && target.hasAttribute('disabled'))
                    && target.getClientRects().length > 0
                    && (top ? top.contains(target) : dialogs.some(dlg => dlg.contains(target)));
        if (usable) {
            target.focus();
            if (document.activeElement === target) return;   // else fall through to the heading
        }
        if (!top) return;
        const labelId = top.getAttribute('aria-labelledby');
        const heading = labelId ? document.getElementById(labelId) : null;
        (heading && heading.focus ? heading : top).focus();
    },

    /** Every rendered element of the ARIA dialog family, in DOM order. */
    _visibleDialogs: function () {
        return Array.prototype.slice.call(
                document.querySelectorAll('[role="dialog"], [role="alertdialog"]'))
            .filter(el => el.getClientRects().length > 0);
    },

    /**
     * The dialog element for the top of the modal stack: the rendered dialog wearing the
     * top entry's name as `data-modal-name`, or — if that entry has no dialog element (a
     * context menu is on the stack but is a role="menu", or the dialog has not rendered
     * yet) — the next entry down that has one. Null when no entry resolves, which is the
     * caller's cue to fall back to containment and then DOM order.
     */
    _topDialog: function (dialogs) {
        const stack = this._modalStack;
        for (let i = stack.length - 1; i >= 0; i--) {
            const name = stack[i].name;
            if (name === null) continue;
            const el = dialogs.find(dlg => dlg.getAttribute('data-modal-name') === name);
            if (el) return el;
        }
        return null;
    },

    /**
     * Registers a global keydown handler that captures navigation and shortcut keys
     * and forwards them to the .NET keyboard pipeline via JSInterop.
     *
     * WHY GLOBAL: Blazor's Razor onkeydown only fires when a specific element is focused.
     * For a keyboard-first accessibility app, F1-F12 and arrow keys must work regardless
     * of which element is focused — including when the user is in the toolbar dropdowns.
     *
     * EXCLUSIONS: Normal text input in <input>/<textarea>/<select> is preserved unless
     * a modifier key (Ctrl/Alt) is held, which is always a shortcut.
     */
    registerKeyboardHandler: function (dotnetHelper) {
        const self = this;

        // ── Tab trap ────────────────────────────────────────────────────────────────
        // Runs in capture phase ahead of the shortcut dispatcher. When a modal is
        // open, keep Tab/Shift+Tab inside the modal's focusable element list rather
        // than letting focus escape to the toolbar behind the overlay. The modal
        // element is discovered at trap time as the last visible `role="dialog"` —
        // last wins so stacked modals trap correctly (the topmost is active).
        //
        // The selector must cover the WHOLE ARIA dialog family, not just role="dialog".
        // ModalContractScanTests was widened to {dialog, alertdialog} on 2026-08-29 after a
        // recorded live miss, and this selector was not widened with it — so the C# scanner
        // knew about alertdialog and the JavaScript did not. The one overlay that used the
        // role was Toolbar's destructive "strip your indicators and drawings" confirmation:
        // it publishes ModalStateChangedEvent, so _openModalCount went above zero and the
        // trap armed, then querySelectorAll found nothing and the trap returned — leaving
        // Tab free to walk out of an unanswered destructive prompt onto the Load button
        // that raised it. A role the trap does not know is a way out of the trap.
        //
        // Widening the selector did NOT trap it, and the commit that widened it said it had.
        // The next line used to filter on `el.offsetParent !== null`, and CSSOM-View defines
        // offsetParent as null for an element that is itself `position: fixed` — which is
        // exactly how Toolbar's alertdialog is styled. ModalBase dialogs survived that filter
        // only because THEIR position:fixed is on the parent .modal-overlay. So the selector
        // found the alertdialog and the filter one line below threw it away; reproduced in a
        // real Chromium, zero dialogs seen. offsetParent is not a visibility test. An element
        // is rendered iff it has at least one layout box, and getClientRects() reports exactly
        // that — empty for display:none (and for anything inside a display:none ancestor),
        // non-empty for fixed, sticky, absolute and static alike.
        //
        // A filter one line below a widened selector is invisible to a scan that reads the
        // selector string. The guard in ChromeAccessibilityScanTests now reads this whole
        // block for `offsetParent`, and keyboard-tests.mjs has a node that is fixed and
        // therefore offsetParent-less, so this cannot regress silently in either direction.
        window.addEventListener('keydown', function (e) {
            if (e.key !== 'Tab') return;
            if (self._modalStack.length === 0) return;
            const dialogs = self._visibleDialogs();
            if (dialogs.length === 0) return;

            // The dialog to keep focus in is the TOP OF THE MODAL STACK — the same stack, in
            // the same open order, that CommandDispatcher aims Escape by. Its top name is
            // resolved to the rendered dialog wearing it as data-modal-name.
            //
            // It used to be `dialogs[dialogs.length - 1]`: DOM order, which is fixed by
            // MainLayout, where HelpModal is rendered before nineteen other modals. F1 is in
            // the dispatcher's allowedWhileModalOpen list, so Settings then F1 stacked Help on
            // top of Settings while Settings was still the last dialog in the document. From
            // anywhere in Help, the first Tab was judged "outside the modal" and this trap
            // itself moved focus INTO Settings — underneath the dialog the user was reading.
            // The interim mitigation (prefer the dialog containing focus) still rehomed a
            // focus that had left every dialog — a click on the overlay — into Settings.
            //
            // The fallbacks are for a stack entry with no dialog element (role="menu" context
            // menus are on the stack; a dialog not yet rendered): the dialog containing focus,
            // then DOM-last, as before.
            const active0 = document.activeElement;
            const modal = self._topDialog(dialogs)
                       || dialogs.find(d => active0 && d.contains(active0))
                       || dialogs[dialogs.length - 1];

            // This list must match the BROWSER'S real tab order, not merely look sensible, because
            // of the `idx === -1` branch below: an element that is inside the dialog and IS a tab
            // stop, but is missing from this selector, gets treated as an escape and snapped back
            // to `first`. Focus then bounces on one element forever, in both directions.
            //
            // `summary` is how that shipped. HelpModal is built from 37 <details> blocks and
            // <summary> is focusable by default, so the browser saw ~19 tab stops and this
            // selector saw 2 — every Tab landed on a summary, hit the snap-back, and returned to
            // the same control. The keyboard reference became unreadable in the same release that
            // released the scroll keys to make it readable. Caught by the CI browser job, which is
            // the only place this file's behaviour can be observed.
            //
            // The others are here for the same reason and not because anything uses them today:
            // each is a default tab stop, so each is a future instance of the identical bug.
            //
            // Every tag clause carries `:not([tabindex="-1"])`, because the browser honours a
            // negative tabindex on ANY element and so must this list. The unconditional
            // `summary` clause that fixed HelpModal opened the mirror-image hole in
            // ObjectTreeModal: its pane headers are <summary role="treeitem"> under a roving
            // tabindex, and treeKeyboard.js sets every treeitem but the current one to -1. On a
            // hosted build nothing focusable precedes the tree, so after Alt+O, Tab, ArrowDown
            // the current series div was index 1 of THIS list (the roved-out summary was
            // index 0), no branch fired, and the browser walked backward past the summary and
            // the heading — both -1 — out of the dialog. A fix that widens a selector needs the
            // same exclusions on every new clause.
            const focusableSelector =
                'a[href]:not([tabindex="-1"]), area[href]:not([tabindex="-1"]), ' +
                'button:not([disabled]):not([tabindex="-1"]), ' +
                'input:not([disabled]):not([type="hidden"]):not([tabindex="-1"]), ' +
                'select:not([disabled]):not([tabindex="-1"]), textarea:not([disabled]):not([tabindex="-1"]), ' +
                'summary:not([tabindex="-1"]), iframe:not([tabindex="-1"]), ' +
                'audio[controls]:not([tabindex="-1"]), video[controls]:not([tabindex="-1"]), ' +
                '[contenteditable]:not([contenteditable="false"]):not([tabindex="-1"]), ' +
                '[tabindex]:not([tabindex="-1"])';
            const focusables = Array.prototype.slice.call(modal.querySelectorAll(focusableSelector))
                .filter(el => !el.hasAttribute('disabled') && el.getClientRects().length > 0);
            if (focusables.length === 0) return;

            const first = focusables[0];
            const last  = focusables[focusables.length - 1];
            const active = document.activeElement;

            // Trap on CONTAINMENT AND POSITION, never on identity with first/last.
            //
            // The previous form tested `active === first` / `active === last`, which has a hole
            // exactly one keystroke wide at the moment every dialog opens. ModalBase focuses the
            // <h2 tabindex="-1">, and `focusableSelector` ends with [tabindex]:not([tabindex="-1"])
            // — so the heading is DELIBERATELY not in `focusables`. On open the heading is neither
            // `first` nor `last`, and modal.contains(active) is true, so no branch fired,
            // preventDefault was never called, and the browser ran its own sequential navigation.
            // Backward from the first element of the dialog means backward OUT of it, because
            // nothing focusable precedes the h2 inside .modal-content.
            //
            // The user is then standing on a background control while the dialog still claims
            // aria-modal="true", so the screen reader has restricted its buffer to the dialog and
            // will not describe where they now are. On the Trading Dashboard the nearest control
            // behind is the toolbar's Load button, which reloads the chart out from under an
            // order form.
            //
            // Tab_never_escapes_an_open_dialog stayed green throughout because it only ever
            // pressed Tab. The forward direction genuinely worked; the guard exercised one half
            // of the rule it stated. Its Shift+Tab twin now covers the other half.
            const inside = active && modal.contains(active);
            const idx = inside ? focusables.indexOf(active) : -1;

            if (!inside || idx === -1) {
                // Either focus escaped the modal (a click outside), or it is on an element inside
                // the modal that is not a tab stop — the opening heading being the case that
                // matters. Both mean the browser's own sequential order would leave the dialog,
                // so the trap owns this keystroke outright and seeds the correct end.
                e.preventDefault();
                (e.shiftKey ? last : first).focus();
            } else if (e.shiftKey && idx === 0) {
                e.preventDefault();
                last.focus();
            } else if (!e.shiftKey && idx === focusables.length - 1) {
                e.preventDefault();
                first.focus();
            }
        }, true);
        // Capture phase: run before any bubble-phase handler, and before WebView2/browser
        // tries to consume reserved chords like Ctrl+Shift+T, Ctrl+Shift+N, Ctrl+Shift+P.
        // stopImmediatePropagation is used on modifier chords so no downstream handler fires.
        window.addEventListener('keydown', function (e) {
            // ── Rebinding capture (Settings → Keyboard → Rebind) ────────────────────
            //
            // Handled HERE, first, and not by a listener of its own. The capture used to be a
            // document-level capture listener, and this window-level one runs before it: for a
            // modifier chord it called stopImmediatePropagation, so no chord could ever be
            // captured (the row sat on "waiting..." forever), and Escape — which the panel says
            // cancels — reached the dispatcher, closed Settings, AND was captured, rebinding the
            // command to Escape. Measured in a real Chromium on 2026-09-24.
            // Only keys aimed at the capture field count (see captureNextKey), and a held key's
            // auto-repeat is not a new press: holding Enter on Rebind must not capture Enter.
            if (self._keyCapture && !e.repeat
                && (!self._keyCaptureTarget || e.target === self._keyCaptureTarget)) {
                if (e.key === 'Shift' || e.key === 'Control' || e.key === 'Alt'
                    || e.key === 'Meta' || e.key === 'AltGraph') return;
                const helper = self._keyCapture;
                self._disarmKeyCapture();
                // Tab cancels and still moves focus: binding Tab would take away the key that
                // moves between controls.
                if (e.key === 'Tab') { helper.invokeMethodAsync('OnKeyCaptureCancelled', true); return; }
                e.preventDefault();
                e.stopImmediatePropagation();
                if (e.key === 'Escape') { helper.invokeMethodAsync('OnKeyCaptureCancelled', false); return; }
                const altGr = typeof e.getModifierState === 'function' && e.getModifierState('AltGraph') === true;
                helper.invokeMethodAsync('OnKeyCaptured',
                    normalizeKeyName(e, altGr).toUpperCase(), e.shiftKey, e.ctrlKey, e.altKey);
                return;
            }

            const trappedKeys = [
                'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown',
                'Home', 'End', 'PageUp', 'PageDown',
                'Delete', 'Escape',
                // Application/Menu key (the dedicated context-menu key on most Windows
                // keyboards). Bound to OpenDrawingContextMenu in ShortcutManager — keyboard
                // parity with right-click.
                'ContextMenu',
                'F1', 'F2', 'F3', 'F4', 'F5', 'F6', 'F7',
                'F9', 'F10', 'F11', 'F12',
                ' ', '[', ']', '{', '}', '\\', '-', '=', '_', '+',
                // Comma / period: step between chart formations. Trapped so they reach .NET
                // without a modifier, and gated on chart focus below exactly like the single
                // letters — they are ordinary printable characters and must stay typable.
                ',', '.',
                // Semicolon / Shift+; (which a browser reports as ':'): the next / previous of the
                // overlapping formations leads the readout. Neither was in this list until
                // 2026-09-19, so both returned here and never reached .NET — documented, bound,
                // tested on the .NET side, and unreachable from the browser.
                ';', ':',
                // The three bar lists since 2026-11-20 (Cody): comma formations, period headlines,
                // apostrophe market events, each with Shift for previous. Shift+comma is '<',
                // Shift+period '>' and Shift+apostrophe '"' as a browser reports them; none was in
                // this list, so Shift+comma/period could never step back, and apostrophe reached
                // .NET only through ChartArea's own handler — without preventDefault, so
                // Firefox's apostrophe quick-find opened over the chart as well.
                "'", '"', '<', '>',
                // Slash opens the Go bar from anywhere outside a text box (Cody, 2026-11-20).
                '/',
                // Single-letter chart commands: H (hide), M (mute), N (narrate), P (properties).
                // These are also trapped so they reach .NET even without a modifier.
                // The form-control guard below (isFormControl && !isModified) still
                // allows the user to type h/m/n/p freely in <input>, <select>, <textarea>.
                'h', 'H', 'm', 'M', 'n', 'N', 'p', 'P',
                'r', 'R', 'e', 'E', 'g', 'G',
                'w', 'W', 'b', 'B', 'k', 'K', 'j', 'J',
                'a', 'A', 'i', 'I', 's', 'S',
                // Drawing-tool letters (also lowercase for safety when Shift is held).
                't', 'T', 'v', 'V', 'c', 'C', 'f', 'F', 'l', 'L',
                'n', 'N', 'o', 'O', 'q', 'Q', 'u', 'U', 'x', 'X',
                'y', 'Y', 'z', 'Z', 'd', 'D'
            ];

            // AltGr on Windows reports ctrlKey AND altKey — it is how a US-International or
            // German layout types å, €, @. That is not a chord; treating it as one swallowed
            // those characters in every text field, and with the e.code fallback below it
            // would have resolved AltGr+W (å) to Ctrl+Alt+W and opened Load Workspace over
            // the symbol box. getModifierState('AltGraph') is the one signal that tells the
            // two apart.
            const isAltGr = typeof e.getModifierState === 'function' && e.getModifierState('AltGraph') === true;
            const isModified = (e.ctrlKey || e.altKey) && !isAltGr;
            const isShifted = e.shiftKey;
            // A bare Enter on the chart places the next point of a drawing in progress. Only on
            // the chart: everywhere else Enter activates the button or submits the field it is
            // on, and trapping it would break every one of them. Shift+Enter on the chart places
            // an armed quick trade as a limit (QuickPlaceLimit); until 2026-11-02 it returned
            // here, because Shift alone is not a modifier, and the order was never placed.
            // Ctrl+Enter (market) always got through as a modified chord.
            // A row of the Strategies outline or its saved list is a listbox option. Space on it
            // scrolled the dialog behind the row: the Space-activation release below lets it
            // through to the browser. PageUp, PageDown, Home and End were already cancelled by the
            // composite-widget rule under a modal (ARROW_WIDGET_SELECTOR); they are listed here
            // too so this one rule states what an option in these lists keeps. Cancel the scroll
            // and leave the key for Blazor's own handler. Narrow on purpose: only an option
            // inside the outline or the saved list, never modified. Removing Space alone turns
            // StrategiesWindowKeyBrowserTests red; removing PageDown alone does not (see above).
            if (!e.ctrlKey && !e.altKey && !e.metaKey && e.target.closest &&
                e.target.closest('[role="option"]') &&
                e.target.closest('[data-owns-keys="outline"], #strategies-saved-list, #strategies-pine-list') &&
                (e.key === ' ' || e.key === 'PageUp' || e.key === 'PageDown' || e.key === 'Home' || e.key === 'End')) {
                e.preventDefault();
                return;
            }
            const isChartEnter = e.key === 'Enter' && self._chartFocused;
            const isTrapped = trappedKeys.includes(e.key) || isChartEnter;

            if (!isTrapped && !isModified) return;

            // Allow normal keyboard use inside form controls unless a modifier is held.
            // Escape and the function keys are the exceptions: neither is ever a text-input
            // character, and both must always reach the dispatcher. Escape so a form-heavy modal
            // (e.g. the Sound Designer) can be Escaped out of while focus sits on a
            // <select>/<input>/<textarea>; F-keys because until 2026-09-02 this guard swallowed
            // them too, so F1 in Settings' search box opened nothing, F2 could not mute while
            // typing, and F12 opened the browser's DevTools from the toolbar's own <select>s —
            // the exact controls the comment above promises function keys work from (WCAG 2.1.1).
            // An F-key that is not in trappedKeys (F8) never reaches this line. Shift+F10 is
            // carved back out: it is the keyboard equivalent of right-click, and in a text
            // field the native context menu (paste, spell-check) is what the user wants —
            // the command it maps to (OpenDrawingContextMenu) is chart-scoped and would be
            // dropped by the dispatcher anyway, so trapping it would only cost the menu.
            const tag = e.target.tagName;
            const isFormControl = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT';
            const isEditable = e.target.isContentEditable === true;
            const isFunctionKey = /^F\d{1,2}$/.test(e.key) && !(e.key === 'F10' && isShifted);
            if ((isFormControl || isEditable) && !isModified && e.key !== 'Escape' && !isFunctionKey) return;

            // A Ctrl text-editing chord belongs to the text field it is pressed in.
            //
            // Until 2026-12-22 every Ctrl chord in a text field fell through to the
            // preventDefault() at the bottom, because `isModified` only lets an UNmodified key go
            // above. Measured in headless Chromium (a synthetic keydown on a textarea and a text
            // input): Ctrl+V, C, X, A, Z, Y, Ctrl+Home, End, Ctrl+Arrow (with or without Shift),
            // Ctrl+Backspace, Delete and Ctrl+Enter were all cancelled and sent to .NET. So on
            // Windows and Linux nobody could paste a script, copy, select all, undo or jump to the
            // top of a field by keyboard; only Shift+Insert and the context menu pasted. (Mac's
            // Cmd chords were never affected: metaKey is not in `isModified`.)
            //
            // Nothing is lost by releasing them. Every app command on one of these chords is
            // chart-scoped (UndoChartEdit Ctrl+Z, RedoChartEdit Ctrl+Y, NavLeftJump/NavRightJump
            // Ctrl+Left/Right, NavComponentInPane Ctrl+Up/Down, QuickPlaceMarket Ctrl+Enter;
            // CommandDispatcher.IsChartScopedCommand), so the dispatcher drops it unless the chart
            // has focus, and a text field never is the chart. Global Ctrl chords (Ctrl+T, W, Tab,
            // Space) are not text-editing keys and still go through. Ctrl+Enter reaching the
            // field is also what lets a dialog's own @onkeydown see it (the Pine "Set inputs"
            // dialog adds on Ctrl+Enter in a textarea): stopImmediatePropagation below, in the
            // window's capture phase, kept it from every handler on the page.
            //
            // Text entry only: a checkbox, button or <select> is not edited by these keys.
            const isTextEntry = isEditable || tag === 'TEXTAREA' ||
                (tag === 'INPUT' && TEXT_INPUT_TYPES.indexOf((e.target.type || 'text').toLowerCase()) >= 0);
            if (isTextEntry && e.ctrlKey && !e.altKey && !isAltGr &&
                TEXT_EDITING_CHORD_KEYS.indexOf(textChordKey(e)) >= 0) return;

            // The Strategies outline owns Alt+Up, Alt+Down (move a line) and Ctrl+Z (undo) while
            // focus is on a non-text control inside it (data-owns-keys="outline"). Without this
            // the capture-phase handler cancelled the keydown and Blazor never saw it. Nothing
            // is lost: chart Ctrl+Z is chart-scoped and a modal blocks it anyway.
            if (!isAltGr && e.target.closest && e.target.closest('[data-owns-keys="outline"]')) {
                const k = (e.key || '').toLowerCase();
                if ((e.altKey && !e.ctrlKey && !e.shiftKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) ||
                    (e.ctrlKey && !e.altKey && !e.shiftKey && k === 'z')) return;
            }

            // A Shift-modified arrow belongs to the field it is pressed in, Alt or no Alt.
            //
            // Shift+Arrow nudges a drawing anchor (it was Alt+Shift+Arrow until 2026-09-03;
            // Orca claims that chord for table-cell navigation, so it never reached the page).
            // Shift+Arrow is SELECT-BY-CHARACTER in every text field, and Alt+Shift+Arrow is
            // select-by-WORD on macOS. Neither may be trapped in a field: the nudge is
            // chart-scoped, so the dispatcher would drop it anyway, and the only thing
            // preventDefault could achieve there is taking the selection away.
            //
            // WHICH HALF OF THIS LINE IS LOAD-BEARING, measured rather than assumed: delete it
            // and only the ALT+Shift case regresses. `isModified` is (ctrl || alt), so Shift on
            // its own already returns at the generic form-control guard above, and no chord
            // answers to Alt+Shift+Arrow any more — trapping it would cost a real macOS binding
            // for nothing at all. The Shift-only half is written out anyway, and deliberately:
            // it states the property the chord was accepted under rather than leaning on the
            // spelling of one boolean twenty lines up, which is exactly the coupling that made
            // F1-F12 dead in every text field until 2026-09-02.
            //
            // (Ctrl+Alt+Shift+G / B are not arrows and print nothing, so they still go through.)
            const isArrowKey = e.key === 'ArrowLeft' || e.key === 'ArrowRight' ||
                               e.key === 'ArrowUp'   || e.key === 'ArrowDown';
            if ((isFormControl || isEditable) && isArrowKey && isShifted && !e.ctrlKey) return;

            // ── Scroll keys belong to the dialog while a dialog owns the keyboard ───
            //
            // These keys are trapped here because they drive the chart. But CommandDispatcher
            // already refuses every one of the resulting commands while a modal is open — its
            // allowedWhileModalOpen list is Escape plus F1-F4 and nothing else — so calling
            // preventDefault() here bought nothing and cost the user the ability to READ a
            // dialog taller than the viewport.
            //
            // .modal-content is `max-height: calc(100vh - 120px); overflow-y: auto`, and focus
            // opens on the <h2 tabindex="-1">. HelpModal's own tab stops are its <summary>
            // headings and Close, with ~400 lines of guide and ten shortcut tables between them.
            // Down and Page Down did nothing at all, so the keyboard reference could not be read
            // by keyboard. Only Tab moved the viewport, which skips every line of prose that is
            // not a control. (This comment first said "exactly two focusable elements" — that was
            // measured with the focusable selector above BEFORE it knew about <summary>, and
            // believing it is what let the pinning defect through.)
            //
            // Composite widgets are excluded: a tablist, tree, listbox, menu, radiogroup or
            // slider consumes arrows itself, and none of the three NavigateTablistAsync callers
            // calls preventDefault — they rely on this handler for it. Releasing the key there
            // would move the tab AND scroll the dialog behind it.
            //
            // A SHIFTED arrow is not a scroll key: it is the anchor nudge, and since 2026-09-03
            // the dispatcher answers it under a dialog — aloud ("Not while Properties is open.
            // Escape closes it."), or by running it under the Object Tree. Released here it
            // would never reach the dispatcher from a button or a heading, and the refusal the
            // dispatcher speaks would be unreachable from most of the dialog it names. Inside
            // a text field the form-control release above has already claimed it.
            if (self._openModalCount > 0 && !isModified && !(isShifted && isArrowKey)
                && SCROLL_KEYS.indexOf(e.key) >= 0) {
                const owner = e.target.closest ? e.target.closest(ARROW_WIDGET_SELECTOR) : null;
                if (!owner) return;
            }

            // ── Space must still activate whatever has focus ────────────────────────
            //
            // Space is trapped here because it plays the chart (SPACE → PlayChart). The
            // exclusion above covers INPUT/TEXTAREA/SELECT but NOT buttons — and Space is
            // how a button is activated. So e.preventDefault() below was cancelling the
            // activation click on every one of the ~200 buttons in the app, plus every
            // <summary> disclosure in Help and My Data.
            //
            // Enter still worked, which is why this survived; so did NVDA and JAWS in
            // BROWSE mode, because they synthesize a click rather than a real keypress.
            // The people it broke are everyone in focus/forms mode, keyboard-only sighted
            // users, switch access and voice control — for whom Space IS the activation key.
            //
            // Scoped to unmodified, unshifted Space, which is the exact combination the
            // browser activates on. Ctrl+Space (PlayPause) and Shift+Space (PlaySeries)
            // are chart commands with no activation behaviour to preserve, so they still
            // fire from anywhere.
            if (e.key === ' ' && !isModified && !isShifted && isSpaceActivationTarget(e.target)) return;

            // Gate single-letter chart commands on chart focus. Function keys and
            // modifier chords still fire everywhere for accessibility. This stops
            // a letter like 'h' from firing the "hide" command when the user is
            // typing into a custom Blazor input that isn't a native INPUT/TEXTAREA.
            // Comma, period and semicolon are included: they are printable characters bound to
            // the chart formation keys (jump, jump, pin), and firing them from a custom
            // (non-native) editor would eat the user's punctuation.
            const isSingleLetter = !isModified && !isShifted &&
                e.key.length === 1 && /^[a-zA-Z0-9,.;]$/.test(e.key);
            if (isSingleLetter && !self._chartFocused) return;
            // The bar-list punctuation with Shift (back one formation, headline, event; Shift+;
            // back one formation at the bar) and apostrophe itself: chart keys too, printable
            // everywhere else. Slash is not here: it opens the Go bar from any panel.
            const isChartPunctuation = !isModified && e.key.length === 1 && /^[<>"':]$/.test(e.key);
            if (isChartPunctuation && !self._chartFocused) return;

            // For modifier chords (Ctrl/Alt/Ctrl+Shift), hard-stop the event so the WebView
            // doesn't route it to reserved browser shortcuts (reopen tab / new incognito / etc).
            e.preventDefault();
            if (isModified) e.stopImmediatePropagation();

            const key = normalizeKeyName(e, isAltGr);

            dotnetHelper.invokeMethodAsync('OnKeyDown',
                key.toUpperCase(), e.shiftKey, e.ctrlKey, e.altKey);
        }, true);  // capture phase — runs before bubble and before WebView reserved chords

        // Stop the sustaining navigation audio voice immediately on key release.
        // Only fires for navigation keys — no need to intercept every keyup.
        const navKeys = ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'];
        window.addEventListener('keyup', function (e) {
            if (navKeys.includes(e.key)) {
                dotnetHelper.invokeMethodAsync('OnKeyUp', e.key);
            }
        });

        // Last line on purpose: every listener above is attached before anything is told
        // the pipeline is armed. See the _inputReady comment at the top of this object.
        self._inputReady = true;
    },

    /**
     * Registers mouse handlers on the chart interaction zone for drawing tools.
     */
    registerMouseHandler: function (dotnetHelper, elementId) {
        const el = document.getElementById(elementId);
        if (!el) return;

        // Tracks whether a drag started on the chart. Used so a mouse-up that lands
        // OUTSIDE the chart (window listener below) still forwards a MouseUp to .NET —
        // otherwise a pan/draw drag released off-canvas would never terminate.
        let buttonDown = false;

        el.addEventListener('mousedown', function (e) {
            buttonDown = true;
            const rect = el.getBoundingClientRect();
            dotnetHelper.invokeMethodAsync('OnMouseEvent',
                e.clientX - rect.left, e.clientY - rect.top, 'MouseDown', rect.width, rect.height);
        });

        // MouseMove fires unconditionally (regardless of button state) so the live
        // drawing preview can track the cursor during click-click placement, not just
        // click-drag. Throttled via requestAnimationFrame so at most one .NET dispatch
        // happens per paint tick — keeps the drag-preview smooth without flooding the
        // JS interop bridge on a fast mouse.
        //
        // The position is measured when the frame fires, against the rect at that moment, and
        // canvasRegion.syncRect reports that rect first if it has not been reported yet. The
        // hover tracker keeps the last move in screen terms (the rect it was measured against
        // plus the offset) so it can re-map a parked mouse when the chart scrolls or resizes
        // under it; that only works if a move and the rect it is paired with are the same rect.
        // Measured at event time instead, the offset and the width came from two different
        // events' rects, and a scroll inside the frame paired the move with the wrong rect.
        let moveRafHandle = 0;
        let pendingClientX = 0, pendingClientY = 0;
        el.addEventListener('mousemove', function (e) {
            pendingClientX = e.clientX;
            pendingClientY = e.clientY;
            if (moveRafHandle) return;
            moveRafHandle = requestAnimationFrame(function () {
                moveRafHandle = 0;
                if (window.canvasRegion && window.canvasRegion.syncRect) window.canvasRegion.syncRect();
                const rect = el.getBoundingClientRect();
                dotnetHelper.invokeMethodAsync('OnMouseEvent',
                    pendingClientX - rect.left, pendingClientY - rect.top, 'MouseMove', rect.width, rect.height);
            });
        });

        el.addEventListener('mouseup', function (e) {
            buttonDown = false;
            const rect = el.getBoundingClientRect();
            // Shift+click measures a range (spoken summary) instead of selecting.
            const type = e.shiftKey ? 'ShiftMouseUp' : 'MouseUp';
            dotnetHelper.invokeMethodAsync('OnMouseEvent',
                e.clientX - rect.left, e.clientY - rect.top, type, rect.width, rect.height);
        });

        // Release outside the chart still ends the drag. The element's own mouseup
        // (target phase) fires first and clears buttonDown, so a release over the chart
        // is not double-reported here; only off-canvas releases reach this branch.
        window.addEventListener('mouseup', function (e) {
            if (!buttonDown) return;
            buttonDown = false;
            const rect = el.getBoundingClientRect();
            const type = e.shiftKey ? 'ShiftMouseUp' : 'MouseUp';
            dotnetHelper.invokeMethodAsync('OnMouseEvent',
                e.clientX - rect.left, e.clientY - rect.top, type, rect.width, rect.height);
        });

        // Right-click → suppress the browser context menu and forward the cursor
        // position to .NET. DrawingInteractionManager decides whether to surface a
        // drawing-specific context menu (hit-tests anchors) or no-op.
        el.addEventListener('contextmenu', function (e) {
            e.preventDefault();
            const rect = el.getBoundingClientRect();
            dotnetHelper.invokeMethodAsync('OnContextMenu',
                e.clientX - rect.left, e.clientY - rect.top, rect.width, rect.height);
        });

        // Scroll-wheel zoom. Passive:false so we can preventDefault — otherwise the
        // browser scrolls the page under the chart instead of zooming. Direction is
        // +1 for wheel-up (zoom in) and -1 for wheel-down (zoom out); anchor fraction
        // is the cursor's X position within the chart rect, so the bar under the
        // cursor stays fixed as the viewport expands or contracts.
        //
        // Shift+wheel — or a horizontal trackpad swipe — pans through time instead of
        // zooming (motor-friendly: no click-hold needed). Scroll down/right = newer
        // bars, up/left = older bars.
        el.addEventListener('wheel', function (e) {
            e.preventDefault();
            const rect = el.getBoundingClientRect();
            const horizontal = Math.abs(e.deltaX) > Math.abs(e.deltaY);
            if (e.shiftKey || horizontal) {
                const delta = horizontal ? e.deltaX : e.deltaY;
                if (delta !== 0) {
                    dotnetHelper.invokeMethodAsync('OnWheelPan', delta > 0 ? 1 : -1);
                }
                return;
            }
            const anchorFraction = (e.clientX - rect.left) / Math.max(1, rect.width);
            const direction = e.deltaY < 0 ? 1 : -1;
            dotnetHelper.invokeMethodAsync('OnWheel', direction, anchorFraction);
        }, { passive: false });

        // Double-click on the chart jumps to the live edge (latest bar) — the mouse
        // twin of the keyboard's jump-to-live command.
        el.addEventListener('dblclick', function () {
            dotnetHelper.invokeMethodAsync('OnDoubleClick');
        });

        // Cursor leaving the chart hides the hover crosshair. Forwarded as a distinct
        // mouse type; the drawing pipeline ignores it.
        el.addEventListener('mouseleave', function () {
            const rect = el.getBoundingClientRect();
            dotnetHelper.invokeMethodAsync('OnMouseEvent', -1, -1, 'MouseLeave', rect.width, rect.height);
        });

        // ── Touch gestures (Phase C) ────────────────────────────────────────
        // Synthesizes the SAME .NET bridge calls the mouse produces, so every
        // touch gesture reuses the tested mouse pipelines:
        //   tap        → MouseDown+MouseUp at rest → select bar (spoken + sonified)
        //   drag       → MouseDown / MouseMove… / MouseUp → viewport pan
        //   pinch      → OnWheel(direction, centroidFraction) → anchored zoom
        //   double-tap → OnDoubleClick → jump to live edge
        //   long-press → OnContextMenu → chart / drawing context menu
        // preventDefault on touchstart suppresses the browser's synthetic mouse
        // events so nothing double-fires (touch-action: none on the element is
        // the belt to this brace). When VoiceOver/TalkBack run, the screen
        // reader owns the touchscreen and these rarely fire — the accessible
        // paths are the bar-navigator slider and the touch toolbar buttons.
        const touchState = {
            mode: 'idle',      // idle | pending | drag | pinch | consumed
            startX: 0, startY: 0,
            lastTapAt: 0, lastTapX: 0, lastTapY: 0,
            pressTimer: 0,
            pinchDist: 0,
        };
        const TAP_SLOP_PX = 10;        // finger jitter allowance before a tap becomes a drag
        const LONG_PRESS_MS = 550;
        const DOUBLE_TAP_MS = 300;
        const DOUBLE_TAP_SLOP_PX = 40;
        const PINCH_STEP = 1.08;       // one zoom notch per 8% spread change

        function clearPressTimer() {
            if (touchState.pressTimer) { clearTimeout(touchState.pressTimer); touchState.pressTimer = 0; }
        }

        el.addEventListener('touchstart', function (e) {
            e.preventDefault();
            if (e.touches.length === 1 && window.accessibleTrader._touchExploreMode) {
                // Explore: report the bar under the finger from the very first
                // contact; no long-press timer (context menu is reachable by
                // turning Explore off), no drag threshold.
                const rect = el.getBoundingClientRect();
                touchState.mode = 'explore';
                touchState.startX = e.touches[0].clientX - rect.left;
                touchState.startY = e.touches[0].clientY - rect.top;
                clearPressTimer();
                dotnetHelper.invokeMethodAsync('OnMouseEvent',
                    touchState.startX, touchState.startY, 'TouchExplore', rect.width, rect.height);
                return;
            }
            if (e.touches.length === 1) {
                const rect = el.getBoundingClientRect();
                touchState.mode = 'pending';
                touchState.startX = e.touches[0].clientX - rect.left;
                touchState.startY = e.touches[0].clientY - rect.top;
                clearPressTimer();
                touchState.pressTimer = setTimeout(function () {
                    if (touchState.mode !== 'pending') return;
                    touchState.mode = 'consumed';   // long-press: eat the touchend
                    const r = el.getBoundingClientRect();
                    dotnetHelper.invokeMethodAsync('OnContextMenu',
                        touchState.startX, touchState.startY, r.width, r.height);
                }, LONG_PRESS_MS);
            } else if (e.touches.length === 2) {
                clearPressTimer();
                if (touchState.mode === 'drag') {
                    // Second finger lands mid-drag: close the synthetic mouse sequence.
                    const r = el.getBoundingClientRect();
                    dotnetHelper.invokeMethodAsync('OnMouseEvent',
                        e.touches[0].clientX - r.left, e.touches[0].clientY - r.top,
                        'MouseUp', r.width, r.height);
                }
                touchState.mode = 'pinch';
                touchState.pinchDist = Math.hypot(
                    e.touches[0].clientX - e.touches[1].clientX,
                    e.touches[0].clientY - e.touches[1].clientY);
            }
        }, { passive: false });

        // Drag moves are RAF-throttled like the mouse path so the interop
        // bridge sees at most one dispatch per paint tick.
        let touchMoveRaf = 0;
        let pendingTouch = null;
        el.addEventListener('touchmove', function (e) {
            e.preventDefault();
            const rect = el.getBoundingClientRect();

            if (touchState.mode === 'pinch' && e.touches.length >= 2) {
                const d = Math.hypot(
                    e.touches[0].clientX - e.touches[1].clientX,
                    e.touches[0].clientY - e.touches[1].clientY);
                if (d <= 0 || touchState.pinchDist <= 0) return;
                const centroidFraction =
                    ((e.touches[0].clientX + e.touches[1].clientX) / 2 - rect.left)
                    / Math.max(1, rect.width);
                while (d / touchState.pinchDist >= PINCH_STEP) {           // spread → zoom in
                    dotnetHelper.invokeMethodAsync('OnWheel', 1, centroidFraction);
                    touchState.pinchDist *= PINCH_STEP;
                }
                while (touchState.pinchDist / d >= PINCH_STEP) {           // squeeze → zoom out
                    dotnetHelper.invokeMethodAsync('OnWheel', -1, centroidFraction);
                    touchState.pinchDist /= PINCH_STEP;
                }
                return;
            }

            if (e.touches.length !== 1) return;
            const x = e.touches[0].clientX - rect.left;
            const y = e.touches[0].clientY - rect.top;

            if (touchState.mode === 'explore') {
                pendingTouch = { x: x, y: y, w: rect.width, h: rect.height };
                if (touchMoveRaf) return;
                touchMoveRaf = requestAnimationFrame(function () {
                    touchMoveRaf = 0;
                    if (!pendingTouch || touchState.mode !== 'explore') return;
                    dotnetHelper.invokeMethodAsync('OnMouseEvent',
                        pendingTouch.x, pendingTouch.y, 'TouchExplore', pendingTouch.w, pendingTouch.h);
                });
                return;
            }

            if (touchState.mode === 'pending') {
                if (Math.hypot(x - touchState.startX, y - touchState.startY) < TAP_SLOP_PX) return;
                clearPressTimer();
                touchState.mode = 'drag';
                dotnetHelper.invokeMethodAsync('OnMouseEvent',
                    touchState.startX, touchState.startY, 'MouseDown', rect.width, rect.height);
            }
            if (touchState.mode === 'drag') {
                pendingTouch = { x: x, y: y, w: rect.width, h: rect.height };
                if (touchMoveRaf) return;
                touchMoveRaf = requestAnimationFrame(function () {
                    touchMoveRaf = 0;
                    if (!pendingTouch || touchState.mode !== 'drag') return;
                    dotnetHelper.invokeMethodAsync('OnMouseEvent',
                        pendingTouch.x, pendingTouch.y, 'MouseMove', pendingTouch.w, pendingTouch.h);
                });
            }
        }, { passive: false });

        el.addEventListener('touchend', function (e) {
            e.preventDefault();
            clearPressTimer();
            if (e.touches.length > 0) {
                // Fingers remain (pinch → one finger left). Wait for a clean lift.
                touchState.mode = 'consumed';
                return;
            }
            const rect = el.getBoundingClientRect();
            if (touchState.mode === 'explore') {
                dotnetHelper.invokeMethodAsync('OnMouseEvent', -1, -1, 'MouseLeave', rect.width, rect.height);
            } else if (touchState.mode === 'drag') {
                const t = e.changedTouches[0];
                dotnetHelper.invokeMethodAsync('OnMouseEvent',
                    t.clientX - rect.left, t.clientY - rect.top, 'MouseUp', rect.width, rect.height);
            } else if (touchState.mode === 'pending') {
                const now = Date.now();
                const isDoubleTap = (now - touchState.lastTapAt) < DOUBLE_TAP_MS
                    && Math.hypot(touchState.startX - touchState.lastTapX,
                                  touchState.startY - touchState.lastTapY) < DOUBLE_TAP_SLOP_PX;
                if (isDoubleTap) {
                    touchState.lastTapAt = 0;
                    dotnetHelper.invokeMethodAsync('OnDoubleClick');
                } else {
                    touchState.lastTapAt = now;
                    touchState.lastTapX = touchState.startX;
                    touchState.lastTapY = touchState.startY;
                    // Tap = click-select: full down+up at the rest position.
                    dotnetHelper.invokeMethodAsync('OnMouseEvent',
                        touchState.startX, touchState.startY, 'MouseDown', rect.width, rect.height);
                    dotnetHelper.invokeMethodAsync('OnMouseEvent',
                        touchState.startX, touchState.startY, 'MouseUp', rect.width, rect.height);
                }
            }
            touchState.mode = 'idle';
        }, { passive: false });

        el.addEventListener('touchcancel', function () {
            clearPressTimer();
            if (touchState.mode === 'drag') {
                const rect = el.getBoundingClientRect();
                dotnetHelper.invokeMethodAsync('OnMouseEvent',
                    touchState.startX, touchState.startY, 'MouseUp', rect.width, rect.height);
            }
            touchState.mode = 'idle';
        });
    },

    /**
     * Applies the user's UI text scale (Settings → Appearance → Text size).
     * rem-based typography follows the root font-size; layout px dimensions stay.
     */
    setUiScale: function (percent) {
        const clamped = Math.min(250, Math.max(50, percent | 0));
        document.documentElement.style.fontSize = (clamped * 16 / 100) + 'px';
    },

    /**
     * Shows or hides the text caption under every toolbar icon (Settings → Appearance →
     * Toolbar captions). A class on <html>, not a per-button re-render: the caption span is
     * always in the DOM and app.css decides whether it takes any height. Off is the default
     * and needs no call, so an icon-only user never sees captions flash on first paint.
     */
    setToolbarCaptions: function (show) {
        document.documentElement.classList.toggle('toolbar-captions', !!show);
    },

    /**
     * Reports the chart surface's CSS size and devicePixelRatio so the server
     * can render the chart PNG at native resolution (HiDPI sharpness).
     */
    getChartMetrics: function (elementId) {
        const el = document.getElementById(elementId);
        if (!el) return [0, 0, 1];
        const rect = el.getBoundingClientRect();
        return [rect.width, rect.height, window.devicePixelRatio || 1];
    },

    /**
     * Moves keyboard focus to an element by its id.
     * Called by AddIndicatorModal when it opens so screen readers discover the dialog.
     */
    // Touch Explore mode (Phase C explore-by-touch): when on, a single finger
    // sliding over the chart SPEAKS AND SONIFIES the bars under it instead of
    // panning the viewport. Toggled by the TouchNavBar Explore button; state
    // lives here because the gesture engine below consults it per-event.
    _touchExploreMode: false,
    setTouchExploreMode: function (on) {
        window.accessibleTrader._touchExploreMode = !!on;
    },

    /**
     * Move keyboard focus to an element by id, waiting for it to exist.
     *
     * Callers are almost always a modal that has just set its visibility flag and
     * yielded once. A single yield does NOT guarantee Blazor's render batch has
     * reached the DOM: the batch is applied asynchronously, and how long that takes
     * scales with how much markup the batch contains. Small dialogs won that race and
     * the largest one — the trading dashboard, with its tab strip, order book and
     * three data tables — lost it, so Alt+T opened a dialog that never took focus
     * while every other modal worked. A lookup that returns null then silently does
     * nothing is indistinguishable from a modal with no focus handling at all.
     *
     * So retry across animation frames rather than giving up on the first miss. The
     * budget is ~10 frames (about 160 ms at 60 Hz) — long enough for any batch this
     * app produces, short enough that a genuinely absent id costs nothing visible.
     *
     * Retrying introduces one hazard of its own: focus landing late, after the user
     * has already moved it. Guarded by remembering what was focused when the call
     * started and abandoning the retry if anything else changes it, so a late frame
     * can never yank the user back out of wherever they went.
     *
     * "Found it" is NOT the success condition — "it took focus" is. `el.focus()` is a
     * silent no-op on an element inside an `inert` subtree, and the app inerts its whole
     * background while a modal is open (see _applyBackgroundInert). The last modal's close
     * therefore races: CommandDispatcher publishes RequestChartFocusEvent from its own
     * ModalStack.Changed handler, and the call that CLEARS inert is a different subscriber
     * to the same event. Ordering them is possible but fragile — one added subscription
     * reverses it — so the retry treats a refused focus exactly as it treats a missing
     * element, and the very next frame (inert now gone) lands it. Containment, not
     * equality, because a container may delegate focus to a descendant.
     */
    /**
     * The real `open` state of a <details>, for the one caller that must not guess it.
     *
     * ObjectTreeModal renders `open` from C# AND listens for `toggle`, which makes the two
     * a feedback loop unless the handler reads the DOM instead of flipping a bool: Blazor
     * applies attributes AFTER inserting the element, so rendering <details open> fires a
     * `toggle` that no user caused. See ReadDisclosureAsync in that component.
     */
    isDisclosureOpen: function (element) {
        return !!(element && element.open);
    },

    /**
     * Roving tabindex for a role="menu" built from ordinary buttons.
     *
     * keyboard.js releases Arrow/Home/End to a [role="menu"] because the widget is
     * supposed to handle them; a menu that does not is keyboard-dead. This keeps one
     * item as the single Tab stop and moves focus with the arrow keys, wrapping at
     * both ends. `step` is +1, -1, "home" or "end".
     */
    moveMenuFocus: function (menuId, step) {
        const menu = document.getElementById(menuId);
        if (!menu) return;
        const items = Array.from(menu.querySelectorAll('[role="menuitem"]'));
        if (!items.length) return;

        let index = items.indexOf(document.activeElement);
        if (step === 'home') index = 0;
        else if (step === 'end') index = items.length - 1;
        else if (index < 0) index = step > 0 ? 0 : items.length - 1;
        else index = (index + (step > 0 ? 1 : -1) + items.length) % items.length;

        items.forEach(function (el, i) { el.tabIndex = i === index ? 0 : -1; });
        items[index].focus();
    },

    /** Make the first item the menu's only Tab stop before focus is moved to it. */
    initMenuFocus: function (menuId) {
        const menu = document.getElementById(menuId);
        if (!menu) return;
        const items = Array.from(menu.querySelectorAll('[role="menuitem"]'));
        items.forEach(function (el, i) { el.tabIndex = i === 0 ? 0 : -1; });
    },

    /**
     * focusElement, but only when nothing has focus yet (the page itself). Used once, for the
     * chart a first visit opened: a user who has already tabbed somewhere keeps their place.
     * Returns whether focus was asked for.
     */
    focusElementIfIdle: function (elementId) {
        const active = document.activeElement;
        if (active && active !== document.body && active !== document.documentElement) return false;
        this.focusElement(elementId);
        return true;
    },

    focusElement: function (elementId) {
        const startedOn = document.activeElement;
        let framesLeft = 10;

        const attempt = function () {
            const el = document.getElementById(elementId);
            if (el) {
                el.focus();
                if (document.activeElement === el || el.contains(document.activeElement)) return;
            }
            if (--framesLeft <= 0) return;
            // Something else claimed focus while we were waiting — that is the user or
            // a later render, and either outranks this request.
            if (document.activeElement !== startedOn) return;
            requestAnimationFrame(attempt);
        };

        attempt();
    },

    /**
     * Focus the element only if focus has been lost: the focused element was removed by a render (a row whose
     * drawing went away at a bar close) and the browser dropped focus to the body. Focus anywhere else is left alone.
     */
    focusIfLost: function (elementId) {
        const active = document.activeElement;
        if (active && active !== document.body && active.isConnected) return;
        const el = document.getElementById(elementId);
        if (el) el.focus();
    },

    setSelectionRange: function (elementId, start, end) {
        const el = document.getElementById(elementId);
        if (!el || typeof el.setSelectionRange !== 'function') return;
        try {
            const s = Math.max(0, Number(start) || 0);
            const e = end === undefined || end === null ? s : Math.max(0, Number(end) || 0);
            el.setSelectionRange(s, e);
        } catch { /* best effort, like focusElement */ }
    },

    // The live text of a field, for a key that acts before the field's change event arrives
    // (PineInputList's Enter). Null when there is no such element.
    getElementValue: function (elementId) {
        const el = document.getElementById(elementId);
        return el && typeof el.value === 'string' ? el.value : null;
    },

    getSelectionStart: function (elementId) {
        const el = document.getElementById(elementId);
        if (!el) return 0;
        return typeof el.selectionStart === 'number' ? el.selectionStart : 0;
    },

    /**
     * True when the device actually has a touch input. Used to gate the touch
     * navigation toolbar out of the DOM entirely on desktop — CSS media queries
     * alone left it in the accessibility tree for screen-reader users on some
     * desktop browsers.
     */
    isTouchCapable: function () {
        // "Touch device" = coarse PRIMARY pointer AND no fine pointer anywhere.
        // Desktop Linux input stacks (incl. accessibility setups) can misreport
        // the primary pointer as coarse, but a desktop always HAS a fine pointer
        // (the mouse) - any-pointer:fine is the reliable discriminator. Phones
        // have no fine pointer at all. Tablets with a paired mouse fall back to
        // hidden; the Settings "Always show" override covers them.
        if (!window.matchMedia) return false;
        return window.matchMedia('(pointer: coarse)').matches
            && !window.matchMedia('(any-pointer: fine)').matches;
    },

    downloadCsv: function(filename, content) {
        const blob = new Blob([content], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = filename;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    },

    /**
     * Downloads binary content supplied as a Base64 string.
     * Used for .atpkg zip export and any future binary file downloads.
     */
    downloadBlob: function(filename, base64Data, mimeType) {
        const bytes = atob(base64Data);
        const buffer = new ArrayBuffer(bytes.length);
        const view = new Uint8Array(buffer);
        for (let i = 0; i < bytes.length; i++) view[i] = bytes.charCodeAt(i);
        const blob = new Blob([buffer], { type: mimeType || 'application/octet-stream' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = filename;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    },

    /**
     * Opens a native file picker and resolves with the selected file's text content.
     * Used for importing settings profiles (.json).
     */
    readFileAsText: function(accept) {
        return new Promise(function(resolve, reject) {
            const input = document.createElement('input');
            input.type = 'file';
            input.accept = accept || '*';
            input.onchange = function(e) {
                const file = e.target.files[0];
                if (!file) { reject('No file selected'); return; }
                const reader = new FileReader();
                reader.onload = function(ev) { resolve(ev.target.result); };
                reader.onerror = function() { reject('Failed to read file'); };
                reader.readAsText(file);
            };
            input.click();
        });
    },

    /**
     * Opens a native file picker and resolves with the selected file's Base64 content.
     * Used for importing binary .atpkg zip packages.
     */
    readFileAsBase64: function(accept) {
        return new Promise(function(resolve, reject) {
            const input = document.createElement('input');
            input.type = 'file';
            input.accept = accept || '*';
            input.onchange = function(e) {
                const file = e.target.files[0];
                if (!file) { reject('No file selected'); return; }
                const reader = new FileReader();
                reader.onload = function(ev) {
                    // Strip the data URL prefix to get raw base64
                    const base64 = ev.target.result.split(',')[1];
                    resolve(base64);
                };
                reader.onerror = function() { reject('Failed to read file'); };
                reader.readAsDataURL(file);
            };
            input.click();
        });
    },

    /**
     * Registers a one-shot keydown capture at the top of the event capture chain.
     * Used by the keyboard rebinding UI in Settings → Keyboard tab.
     * Fires OnKeyCaptured on the .NET helper with the key details, then removes itself.
     */
    /**
     * Applies a theme's CSS custom properties to the document root.
     *
     * The chart canvas is painted by Skia, but every toolbar, dialog and label around it is
     * HTML — so without this a theme change repaints the chart and leaves the frame around it
     * on the old palette. `vars` is a plain { "--name": "value" } object built by
     * ThemeCssBridge; setting them on documentElement means every rule that reads
     * var(--name) updates in one go, with no per-component plumbing.
     *
     * Failure here must be survivable: app.css keeps a full :root fallback block, so if this
     * never runs the application renders in the default palette rather than unstyled.
     */
    applyThemeVariables: function(vars) {
        if (!vars) return;
        var root = document.documentElement;
        for (var name in vars) {
            if (Object.prototype.hasOwnProperty.call(vars, name)) {
                root.style.setProperty(name, vars[name]);
            }
        }
    },

    // The .NET helper waiting for the next key, or null, and the field the capture is bound
    // to. Read by the shortcut trap in registerKeyboardHandler, which owns the capture.
    _keyCapture: null,
    _keyCaptureTarget: null,
    _keyCaptureBlur: null,

    /**
     * Arms a one-shot capture of the next key for the keyboard rebinding UI in Settings →
     * Keyboard. The trap calls OnKeyCaptured on the helper with the key in the SAME spelling
     * it dispatches shortcuts in, or OnKeyCaptureCancelled(viaTab) for Escape, Tab, or focus
     * leaving the field.
     *
     * With a `targetId`, the capture belongs to that element: it is focused (an edit field puts
     * a screen reader in focus mode, so letters and arrows reach the page), only keys aimed at
     * it are captured, and leaving it cancels, so a capture cannot stay armed and swallow a key
     * typed somewhere else.
     */
    captureNextKey: function (dotNetHelper, targetId) {
        this._disarmKeyCapture();
        this._keyCapture = dotNetHelper;
        const target = targetId ? document.getElementById(targetId) : null;
        if (!target) return;
        const self = this;
        this._keyCaptureTarget = target;
        this._keyCaptureBlur = function () {
            if (self._keyCapture !== dotNetHelper) return;
            self._disarmKeyCapture();
            dotNetHelper.invokeMethodAsync('OnKeyCaptureCancelled', false);
        };
        target.addEventListener('blur', this._keyCaptureBlur);
        target.focus();
    },

    /** Disarms a pending capture (the Cancel button, or the dialog going away). */
    cancelKeyCapture: function () {
        this._disarmKeyCapture();
    },

    _disarmKeyCapture: function () {
        if (this._keyCaptureTarget && this._keyCaptureBlur)
            this._keyCaptureTarget.removeEventListener('blur', this._keyCaptureBlur);
        this._keyCapture = null;
        this._keyCaptureTarget = null;
        this._keyCaptureBlur = null;
    },

    // ── The update window: when it may open (docs/UPDATER_DESIGN.md section 4) ──────────────
    // It does not open on top of work: not while a text field has focus or within 2 seconds of
    // a key. .NET asks userIsBusy() before opening; while an offer waits, updateWait() calls
    // back once the field loses focus or the keys go quiet, and the dialog asks again.
    _lastKeyAt: 0,
    _updateRef: null,
    _updateQuiet: null,

    /** True while a text field has focus or a key was pressed in the last 2 seconds. */
    userIsBusy: function () {
        return this._inTextField(document.activeElement) || (Date.now() - this._lastKeyAt) < 2000;
    },

    _inTextField: function (el) {
        if (!el || el === document.body) return false;
        if (el.isContentEditable) return true;
        const tag = el.tagName;
        if (tag === 'TEXTAREA' || tag === 'SELECT') return true;
        if (tag !== 'INPUT') return false;
        const type = (el.getAttribute('type') || 'text').toLowerCase();
        return ['button', 'checkbox', 'radio', 'submit', 'reset', 'range', 'color', 'file', 'image'].indexOf(type) < 0;
    },

    /**
     * Registers the update window once per page: key times, whether the page is visible
     * (reported through OnPageVisible), and the wake-up while an offer waits. Returns whether
     * the page is visible now.
     */
    updateWatch: function (dotNetRef) {
        this._updateRef = dotNetRef;
        if (!this._updateWatching) {
            this._updateWatching = true;
            const self = this;
            document.addEventListener('keydown', function () {
                self._lastKeyAt = Date.now();
                if (self._updateWaiting) {
                    clearTimeout(self._updateQuiet);
                    self._updateQuiet = setTimeout(function () { self._updateWake(); }, 2100);
                }
            }, true);
            document.addEventListener('focusout', function (e) {
                if (self._updateWaiting && self._inTextField(e.target))
                    setTimeout(function () { self._updateWake(); }, 0);
            }, true);
            document.addEventListener('visibilitychange', function () {
                const ref = self._updateRef;
                if (ref) ref.invokeMethodAsync('OnPageVisible', document.visibilityState === 'visible').catch(function () { });
            });
        }
        return document.visibilityState === 'visible';
    },

    /** An offer is waiting (true) or not (false). */
    updateWait: function (waiting) {
        this._updateWaiting = !!waiting;
        if (!waiting) clearTimeout(this._updateQuiet);
    },

    _updateWake: function () {
        if (!this._updateWaiting || this.userIsBusy()) return;
        const ref = this._updateRef;
        if (ref) ref.invokeMethodAsync('OnUserIdle').catch(function () { });
    },

    updateUnwatch: function () {
        this._updateRef = null;
        this._updateWaiting = false;
        clearTimeout(this._updateQuiet);
    }
};
