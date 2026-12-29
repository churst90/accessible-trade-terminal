// The "This tab has stopped" dialog of a guest whose terminal was opened in a newer browser tab
// (one tab per guest, newest wins).
//
// The dialog itself is rendered by MainLayout. This file is the part that must keep working when
// the Blazor circuit is gone (the server restarted, or the old circuit was torn down): Reload is
// plain script, not a Blazor handler, and a CSP of script-src 'self' rules out an inline one, so
// the click is caught here by delegation. It also puts focus on the one button when the dialog
// appears, which a server-rendered `autofocus` does not do for an element added to a live page.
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

    function start() {
        if (typeof MutationObserver === 'undefined') return;
        var seen = false;
        new MutationObserver(function () {
            var there = !!document.getElementById('tab-stopped-dialog');
            if (there && !seen) focusReload();
            seen = there;
        }).observe(document.body, { childList: true, subtree: true });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start);
    else start();
})();
