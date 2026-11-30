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
        var links = document.querySelectorAll('.screen-menu-list a[data-body]');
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
        document.querySelectorAll('.screen-menu-list a[data-body]').forEach(function (item) {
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
        if (window.hmiLayoutStale) {
            window.location.href = url;
            return;
        }
        var link = findScreenLink(url);
        if (!link || !showScreen(link)) {
            window.location.href = url;
            return;
        }
        if (pushHistory) history.pushState({}, '', url);
    }

    var AUTH_ICONS = { eye: "<i class=\"auth-ico fa-solid fa-eye\" aria-hidden=\"true\"></i>", eyeOff: "<i class=\"auth-ico fa-solid fa-eye-slash\" aria-hidden=\"true\"></i>" };
    var AUTH_DIALOG_HTML = "<div class=\"auth-dialog\" role=\"dialog\" aria-modal=\"true\" aria-labelledby=\"auth-title\">\n    <div class=\"auth-head\">\n        <span class=\"auth-badge\"><i class=\"auth-ico fa-solid fa-lock\" aria-hidden=\"true\"></i></span>\n        <span class=\"auth-divider\"></span>\n        <div class=\"auth-titles\">\n            <h3 id=\"auth-title\">Đăng nhập</h3>\n            <p>Để chỉnh sửa cài đặt hệ thống</p>\n        </div>\n        <i class=\"auth-art fa-solid fa-gears\" aria-hidden=\"true\"></i>\n    </div>\n    <label class=\"auth-field\">\n        <span class=\"auth-label\"><i class=\"auth-ico fa-solid fa-user\" aria-hidden=\"true\"></i>Tài khoản</span>\n        <span class=\"auth-wrap\"><i class=\"auth-ico fa-solid fa-user\" aria-hidden=\"true\"></i><input class=\"auth-input\" data-auth=\"username\" type=\"text\" autocomplete=\"username\" placeholder=\"Nhập tài khoản...\"></span>\n    </label>\n    <label class=\"auth-field\">\n        <span class=\"auth-label\"><i class=\"auth-ico fa-solid fa-lock\" aria-hidden=\"true\"></i>Mật khẩu</span>\n        <span class=\"auth-wrap\"><i class=\"auth-ico fa-solid fa-lock\" aria-hidden=\"true\"></i><input class=\"auth-input\" data-auth=\"password\" type=\"password\" autocomplete=\"current-password\" placeholder=\"Nhập mật khẩu...\"><button type=\"button\" class=\"auth-eye\" aria-label=\"Hiện mật khẩu\"><i class=\"auth-ico fa-solid fa-eye-slash\" aria-hidden=\"true\"></i></button></span>\n    </label>\n    <div class=\"auth-error\" role=\"alert\"></div>\n    <div class=\"auth-actions\">\n        <button type=\"button\" class=\"auth-primary\" data-auth=\"submit\"><i class=\"auth-ico fa-solid fa-right-to-bracket\" aria-hidden=\"true\"></i>Đăng nhập</button>\n        <button type=\"button\" class=\"auth-secondary\" data-auth=\"cancel\"><i class=\"auth-ico fa-solid fa-xmark\" aria-hidden=\"true\"></i>Hủy</button>\n    </div>\n</div>";

    function openLoginDialog() {
        return new Promise(function (resolve) {
            var overlay = document.createElement('div');
            overlay.className = 'auth-overlay';
            overlay.innerHTML = AUTH_DIALOG_HTML;
            var pick = function (name) { return overlay.querySelector('[data-auth="' + name + '"]'); };
            var username = pick('username');
            var password = pick('password');
            var submit = pick('submit');
            var cancel = pick('cancel');
            var eye = overlay.querySelector('.auth-eye');
            var error = overlay.querySelector('.auth-error');
            var close = function (ok) {
                document.removeEventListener('keydown', onKey);
                overlay.remove();
                resolve(ok);
            };
            var send = function () {
                submit.disabled = true;
                error.textContent = '';
                fetch('/api/auth/login', {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ username: username.value, password: password.value })
                })
                    .then(function (response) {
                        return response.json().catch(function () { return {}; }).then(function (data) {
                            if (response.ok) {
                                close(true);
                                return;
                            }
                            error.textContent = data.error || 'Đăng nhập thất bại.';
                            password.select();
                            submit.disabled = false;
                        });
                    })
                    .catch(function () {
                        error.textContent = 'Không kết nối được máy chủ.';
                        submit.disabled = false;
                    });
            };
            var onKey = function (e) {
                if (e.key === 'Escape') close(false);
                else if (e.key === 'Enter') send();
            };
            eye.addEventListener('click', function () {
                var hidden = password.type === 'password';
                password.type = hidden ? 'text' : 'password';
                eye.innerHTML = hidden ? AUTH_ICONS.eye : AUTH_ICONS.eyeOff;
                eye.setAttribute('aria-label', hidden ? 'Ẩn mật khẩu' : 'Hiện mật khẩu');
                password.focus();
            });
            document.addEventListener('keydown', onKey);
            submit.addEventListener('click', send);
            cancel.addEventListener('click', function () { close(false); });
            overlay.addEventListener('mousedown', function (e) { if (e.target === overlay) close(false); });
            document.body.appendChild(overlay);
            username.focus();
        });
    }

    function ensureLogin() {
        return fetch('/api/auth/me', { credentials: 'same-origin' })
            .then(function (response) { return response.json(); })
            .then(function (info) { return info.authenticated ? true : openLoginDialog(); })
            .catch(function () { return false; });
    }

    window.hmiAuth = { ensureLogin: ensureLogin };

    document.addEventListener('click', function (e) {
        var settingsLink = e.target.closest && e.target.closest('.hmi-cfg-link');
        if (settingsLink && !e.defaultPrevented && e.button === 0 && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.altKey) {
            e.preventDefault();
            setMenuOpen(false);
            ensureLogin().then(function (ok) { if (ok) window.location.href = settingsLink.href; });
            return;
        }
        var link = e.target.closest && e.target.closest('.screen-menu-list a, .brand-link');
        if (!link || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        e.preventDefault();
        navigate(link.href, true);
    });

    window.addEventListener('popstate', function () {
        navigate(window.location.href, false);
    });
})();
