(function () {
    'use strict';

    var menu = document.getElementById('screen-menu');
    var menuBtn = menu && menu.querySelector('.screen-menu-btn');
    function setMenuOpen(open) {
        if (!menu) return;
        menu.classList.toggle('open', open);
        menuBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
    }

    if (menu) {
        menuBtn.addEventListener('click', function (e) {
            e.stopPropagation();
            setMenuOpen(!menu.classList.contains('open'));
        });
        document.addEventListener('click', function (e) { if (!menu.contains(e.target)) setMenuOpen(false); });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape') setMenuOpen(false); });
    }

    var fullscreenButton = document.getElementById('fs-btn');
    if (fullscreenButton) {
        var root = document.documentElement;
        var fullscreenSupported = !!(root.requestFullscreen || root.webkitRequestFullscreen);
        var isFullscreen = function () { return !!(document.fullscreenElement || document.webkitFullscreenElement); };
        var ignore = function () { };
        if (!fullscreenSupported) {
            fullscreenButton.style.display = 'none';
        } else {
            var syncButton = function () { fullscreenButton.classList.toggle('is-fs', isFullscreen()); };
            fullscreenButton.addEventListener('click', function () {
                var p;
                if (isFullscreen()) p = document.exitFullscreen ? document.exitFullscreen() : document.webkitExitFullscreen();
                else p = root.requestFullscreen ? root.requestFullscreen() : root.webkitRequestFullscreen();
                if (p && p.catch) p.catch(ignore);
            });
            document.addEventListener('fullscreenchange', syncButton);
            document.addEventListener('webkitfullscreenchange', syncButton);
            syncButton();
        }
    }

    function normalizePath(url) {
        return (new URL(url, window.location.href).pathname.replace(/\/+$/, '') || '/').toLowerCase();
    }

    function findScreenLink(url) {
        var target = normalizePath(url);
        var links = document.querySelectorAll('.screen-menu-list a');
        for (var i = 0; i < links.length; i++) {
            if (normalizePath(links[i].href) === target) return links[i];
        }
        return null;
    }

    function showScreen(link) {
        var template = document.getElementById('tpl-' + link.dataset.body);
        var oldMain = document.querySelector('.hmi > main');
        if (!template || !oldMain) return false;
        document.querySelectorAll('link[data-page-css]').forEach(function (css) {
            css.media = css.dataset.pageCss === link.dataset.css ? 'all' : 'not all';
        });
        document.title = link.dataset.docTitle;
        document.body.className = link.dataset.body;
        if (link.dataset.machine) document.body.dataset.machine = link.dataset.machine;
        else delete document.body.dataset.machine;
        document.querySelector('.hmi-title').textContent = link.dataset.heading;
        document.querySelector('.screen-menu-cur').textContent = link.dataset.shortTitle;
        document.querySelectorAll('.screen-menu-list a').forEach(function (item) {
            var active = item === link;
            item.className = active ? 'active' : '';
            item.parentElement.setAttribute('aria-selected', active ? 'true' : 'false');
        });
        oldMain.replaceWith(template.content.cloneNode(true));
        window.scrollTo(0, 0);
        if (window.hmiRealtime) window.hmiRealtime.restart();
        return true;
    }

    function navigate(url, pushHistory) {
        setMenuOpen(false);
        var link = findScreenLink(url);
        if (!link || !showScreen(link)) {
            window.location.href = url;
            return;
        }
        if (pushHistory) history.pushState({}, '', url);
    }

    document.addEventListener('click', function (e) {
        var link = e.target.closest && e.target.closest('.screen-menu-list a');
        if (!link || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        e.preventDefault();
        navigate(link.href, true);
    });

    window.addEventListener('popstate', function () {
        navigate(window.location.href, false);
    });
})();
