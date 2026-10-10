(function () {
    'use strict';

    var FULLSCREEN_KEY = 'hmiFullscreen';

    var menu = document.getElementById('screen-menu');
    if (menu) {
        var menuBtn = menu.querySelector('.screen-menu-btn');
        var setOpen = function (open) {
            menu.classList.toggle('open', open);
            menuBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
        };
        menuBtn.addEventListener('click', function (e) {
            e.stopPropagation();
            setOpen(!menu.classList.contains('open'));
        });
        document.addEventListener('click', function (e) { if (!menu.contains(e.target)) setOpen(false); });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape') setOpen(false); });
    }

    var fsBtn = document.getElementById('fs-btn');
    if (!fsBtn) return;

    var root = document.documentElement;
    if (!(root.requestFullscreen || root.webkitRequestFullscreen)) {
        fsBtn.style.display = 'none';
        return;
    }

    function isFullscreen() { return !!(document.fullscreenElement || document.webkitFullscreenElement); }
    function ignore() { }
    function enter() {
        var p = root.requestFullscreen ? root.requestFullscreen() : root.webkitRequestFullscreen();
        if (p && p.catch) p.catch(ignore);
    }
    function exit() {
        var p = document.exitFullscreen ? document.exitFullscreen() : document.webkitExitFullscreen();
        if (p && p.catch) p.catch(ignore);
    }
    function remember(value) {
        try { localStorage.setItem(FULLSCREEN_KEY, value ? '1' : '0'); } catch (e) { }
    }
    function remembered() {
        try { return localStorage.getItem(FULLSCREEN_KEY) === '1'; } catch (e) { return false; }
    }
    function syncButton() { fsBtn.classList.toggle('is-fs', isFullscreen()); }

    fsBtn.addEventListener('click', function () {
        if (isFullscreen()) { remember(false); exit(); } else { remember(true); enter(); }
    });
    document.addEventListener('fullscreenchange', syncButton);
    document.addEventListener('webkitfullscreenchange', syncButton);
    syncButton();

    if (remembered() && !isFullscreen()) {
        var rearm = function () {
            document.removeEventListener('pointerdown', rearm, true);
            document.removeEventListener('keydown', rearm, true);
            if (!isFullscreen() && remembered()) enter();
        };
        document.addEventListener('pointerdown', rearm, true);
        document.addEventListener('keydown', rearm, true);
    }
})();
