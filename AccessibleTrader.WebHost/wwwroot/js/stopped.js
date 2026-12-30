// The "This tab has stopped" dialog of a guest whose terminal was opened in a newer browser tab
// (one tab per guest, newest wins).
//
// The dialog itself is rendered by MainLayout. This file is the part that must keep working when
// the Blazor circuit is gone (the server restarted, or the old circuit was torn down): Reload is
// plain script, not a Blazor handler, and a CSP of script-src 'self' rules out an inline one, so
// the click is caught here by delegation. It also puts focus on the one button when the dialog
// appears, which a server-rendered `autofocus` does not do for an element added to a live page.
//
// A stopped tab must also go quiet and stop using the server, and a dialog alone does neither: its
// circuit is still connected, so its speech, sounds, alerts and market streams would carry on next
// to the new tab's. So when the dialog appears the circuit is ended (Blazor.disconnect sends the
// same beacon a closing page does, and the server disposes the circuit at once, which ends
// everything the circuit owned) and anything the browser is already saying is cut off. The
// framework then tries to reconnect and is refused; reconnect.js says nothing about that and does
// not reload this page, and app.css hides the framework's overlay.
(function () {
    'use strict';

    document.addEventListener('click', function (e) {
        var t = e.target;
        if (t && t.closest && t.closest('[data-stopped-reload]')) window.location.reload();
    });

    function focusReload() {
        var b = document.getElementById('tab-stopped-reload');
        if (b && document.activeElement !== b) b.focus();
    }

    function endCircuit() {
        try { if (window.speechSynthesis) window.speechSynthesis.cancel(); } catch (e) { /* nothing speaking */ }
        try { if (window.Blazor && typeof window.Blazor.disconnect === 'function') window.Blazor.disconnect(); }
        catch (e) { /* the page is not running a circuit */ }
    }

    // Coming back to this tab: the page behind the dialog is inert, so a screen reader that lands
    // on the document should land on the one button. Only when focus is not already on it.
    function comingBack() {
        if (document.getElementById('tab-stopped-dialog')) focusReload();
    }

    function start() {
        if (typeof MutationObserver === 'undefined') return;
        var seen = false;
        new MutationObserver(function () {
            var there = !!document.getElementById('tab-stopped-dialog');
            if (there && !seen) { focusReload(); endCircuit(); }
            seen = there;
        }).observe(document.body, { childList: true, subtree: true });
        document.addEventListener('visibilitychange', function () {
            if (document.visibilityState === 'visible') comingBack();
        });
        window.addEventListener('focus', comingBack);
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
    else start();
})();
