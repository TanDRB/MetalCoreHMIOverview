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

    function loadStylesheet(href) {
        return new Promise(function (resolve) {
            var link = document.createElement('link');
            link.rel = 'stylesheet';
            link.href = href;
            link.onload = link.onerror = function () { resolve(link); };
            document.head.appendChild(link);
        });
    }

    function copyMenuState(from) {
        var cur = document.querySelector('.screen-menu-cur');
        var newCur = from.querySelector('.screen-menu-cur');
        if (cur && newCur) cur.textContent = newCur.textContent;
        var items = document.querySelectorAll('.screen-menu-list li');
        var newItems = from.querySelectorAll('.screen-menu-list li');
        items.forEach(function (li, i) {
            var src = newItems[i];
            if (!src) return;
            li.setAttribute('aria-selected', src.getAttribute('aria-selected'));
            li.firstElementChild.className = src.firstElementChild.className;
        });
    }

    function swapPage(doc) {
        var newMain = doc.querySelector('.hmi > main');
        var oldMain = document.querySelector('.hmi > main');
        if (!newMain || !oldMain) throw new Error('layout');
        var newCss = doc.getElementById('page-css');
        var oldCss = document.getElementById('page-css');
        var cssReady = Promise.resolve();
        if (newCss && oldCss && newCss.getAttribute('href') !== oldCss.getAttribute('href')) {
            cssReady = loadStylesheet(newCss.getAttribute('href')).then(function (link) {
                oldCss.remove();
                link.id = 'page-css';
            });
        }
        return cssReady.then(function () {
            document.title = doc.title;
            document.body.className = doc.body.className;
            if (doc.body.dataset.machine) document.body.dataset.machine = doc.body.dataset.machine;
            else delete document.body.dataset.machine;
            document.querySelector('.hmi-title').textContent = doc.querySelector('.hmi-title').textContent;
            copyMenuState(doc);
            oldMain.replaceWith(document.importNode(newMain, true));
            window.scrollTo(0, 0);
            if (window.hmiRealtime) window.hmiRealtime.restart();
        });
    }

    function navigate(url, pushHistory) {
        setMenuOpen(false);
        return fetch(url, { credentials: 'same-origin' })
            .then(function (r) {
                if (!r.ok) throw new Error(r.status);
                return r.text();
            })
            .then(function (html) {
                return swapPage(new DOMParser().parseFromString(html, 'text/html'));
            })
            .then(function () {
                if (pushHistory) history.pushState({}, '', url);
            })
            .catch(function () {
                window.location.href = url;
            });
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
