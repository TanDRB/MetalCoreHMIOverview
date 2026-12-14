(function () {
    'use strict';

    var ROLE_LABELS = {
        'Machine/Status': 'Trạng thái máy',
        'Temperature/Actual': 'Nhiệt độ thực tế',
        'Stage1/Pressure': 'Chemlok 205 - Áp lực',
        'Stage1/Actual': 'Chemlok 205 - Thực tế',
        'Stage1/Standard': 'Chemlok 205 - Tiêu chuẩn (PLC)',
        'Stage2/Pressure': 'Chemlok 6108 - Áp lực',
        'Stage2/Actual': 'Chemlok 6108 - Thực tế',
        'Stage2/Standard': 'Chemlok 6108 - Tiêu chuẩn (PLC)'
    };
    var TEMPLATE_LABELS = [
        ['Status', 'Trạng thái máy (START/STOP)'],
        ['Temperature', 'Nhiệt độ thực tế'],
        ['Pressure', 'Áp lực Chemlok'],
        ['ViscosityActual', 'Độ nhớt thực tế (VISCOSITY TT)'],
        ['ViscosityStandard', 'Độ nhớt tiêu chuẩn từ PLC (VISCOSITY TC)']
    ];
    var VISIBLE_TABS = ['limits'];
    var TABS = [
        ['machines', 'Máy'],
        ['connections', 'Kết nối Kepware'],
        ['limits', 'Tiêu chuẩn & dung sai'],
        ['templates', 'Mẫu NodeId']
    ].filter(function (tab) { return VISIBLE_TABS.indexOf(tab[0]) >= 0; });
    var root = null;
    var state = { user: null, tab: VISIBLE_TABS[0], connections: [], machines: [], limits: [], templates: {}, tags: [], selectedMachine: null, selectedConnection: null };
    var messageTimer = null;
    var armedButton = null;

    function el(tag, attrs, children) {
        var node = document.createElement(tag);
        Object.keys(attrs || {}).forEach(function (key) {
            var value = attrs[key];
            if (value === null || value === undefined || value === false) return;
            if (key === 'text') node.textContent = value;
            else if (key === 'class') node.className = value;
            else if (key.indexOf('on') === 0) node.addEventListener(key.slice(2), value);
            else if (key === 'value') node.value = value;
            else if (key === 'checked') node.checked = true;
            else node.setAttribute(key, value === true ? '' : value);
        });
        (children || []).forEach(function (child) {
            if (child) node.appendChild(typeof child === 'string' ? document.createTextNode(child) : child);
        });
        return node;
    }

    var ICONS = { machine: 'fa-industry', link: 'fa-link', target: 'fa-bullseye', layers: 'fa-layer-group', logout: 'fa-right-from-bracket', play: 'fa-circle-play', thermo: 'fa-temperature-half', flask: 'fa-flask', drop: 'fa-droplet', gear: 'fa-gear', copy: 'fa-copy', save: 'fa-floppy-disk' };
    var TEMPLATE_ICONS = { Status: 'play', Temperature: 'thermo', Pressure: 'flask', ViscosityActual: 'drop', ViscosityStandard: 'gear' };
    var TAB_ICONS = { machines: 'machine', connections: 'link', limits: 'target', templates: 'layers' };

    function icon(name, className) {
        var node = document.createElement('i');
        node.className = (className || 'cfg-ico') + ' fa-solid ' + ICONS[name];
        node.setAttribute('aria-hidden', 'true');
        return node;
    }

    function iconText(name, text) {
        return [icon(name), document.createTextNode(text)];
    }

    function hero(iconName, title, description, withArt) {
        var art = null;
        if (withArt) {
            art = document.createElement('span');
            art.className = 'cfg-hero-art-wrap';
            art.appendChild(icon('machine', 'cfg-hero-art'));
            art.appendChild(icon('gear', 'cfg-hero-art'));
        }
        return el('div', { class: 'cfg-hero' }, [
            el('span', { class: 'cfg-hero-badge' }, [icon(iconName, 'cfg-ico')]),
            el('div', { class: 'cfg-hero-text' }, [el('h3', { text: title }), description ? el('p', { text: description }) : null]),
            art
        ]);
    }

    function copyValue(input, button) {
        var done = function () {
            button.classList.add('is-done');
            setTimeout(function () { button.classList.remove('is-done'); }, 1200);
        };
        if (navigator.clipboard && window.isSecureContext) {
            navigator.clipboard.writeText(input.value).then(done);
            return;
        }
        input.select();
        document.execCommand('copy');
        done();
    }

    function showMessage(text, isError) {
        var box = root.querySelector('.cfg-message');
        if (!box) return;
        box.textContent = text;
        box.className = 'cfg-message ' + (isError ? 'is-error' : 'is-ok');
        clearTimeout(messageTimer);
        messageTimer = setTimeout(function () { box.className = 'cfg-message'; box.textContent = ''; }, 4000);
    }

    function api(method, url, body) {
        return fetch(url, {
            method: method,
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body)
        }).then(function (response) {
            return response.json().catch(function () { return {}; }).then(function (data) {
                if (response.status === 401 && url !== '/api/auth/login') {
                    state.user = null;
                    window.hmiAuth.ensureLogin().then(function (ok) {
                        if (ok) start();
                        else window.location.href = '/';
                    });
                    throw new Error('Phiên đăng nhập đã hết hạn, hãy đăng nhập lại.');
                }
                if (!response.ok) throw new Error(data.error || 'Thao tác thất bại.');
                return data;
            });
        });
    }

    function logout() {
        api('POST', '/api/auth/logout').then(function () { window.location.href = '/'; });
    }

    function numberOrNull(value) {
        var parsed = parseFloat(String(value).replace(',', '.'));
        return isNaN(parsed) ? null : parsed;
    }

    function formatNumber(value) {
        return value === null || value === undefined ? '' : String(value).replace('.', ',');
    }

    function field(label, input, hint) {
        return el('label', { class: 'cfg-field' }, [el('span', { text: label }), input, hint ? el('small', { text: hint }) : null]);
    }

    function armedDelete(label, action) {
        var button = el('button', { type: 'button', class: 'cfg-btn-danger', text: label });
        button.addEventListener('click', function () {
            if (armedButton === button) {
                armedButton = null;
                action();
                return;
            }
            armedButton = button;
            button.textContent = 'Bấm lần nữa để xóa';
            setTimeout(function () {
                if (armedButton === button) {
                    armedButton = null;
                    button.textContent = label;
                }
            }, 3500);
        });
        return button;
    }

    function connectionName(id) {
        var match = state.connections.filter(function (c) { return c.id === id; })[0];
        return match ? match.name : '-';
    }

    function loadAll() {
        return Promise.all([
            api('GET', '/api/settings/connections'),
            api('GET', '/api/settings/machines'),
            api('GET', '/api/settings/limits'),
            api('GET', '/api/settings/templates')
        ]).then(function (results) {
            state.connections = results[0];
            state.machines = results[1];
            state.limits = results[2];
            state.templates = results[3];
        });
    }

    function loadTags(machineNo) {
        if (machineNo === null) {
            state.tags = [];
            return Promise.resolve();
        }
        return api('GET', '/api/settings/machines/' + machineNo + '/tags').then(function (tags) { state.tags = tags; });
    }

    function refresh() {
        return loadAll()
            .then(function () { return loadTags(state.selectedMachine); })
            .then(render)
            .catch(function (err) { showMessage(err.message, true); });
    }

    function run(promise, successText) {
        return promise
            .then(function () { window.hmiLayoutStale = true; })
            .then(refresh)
            .then(function () { showMessage(successText, false); })
            .catch(function (err) { showMessage(err.message, true); });
    }

    function renderTabs() {
        var tabs = TABS.map(function (tab) {
            return el('button', {
                type: 'button',
                class: 'cfg-tab' + (state.tab === tab[0] ? ' is-active' : ''),
                onclick: function () { state.tab = tab[0]; render(); }
            }, iconText(TAB_ICONS[tab[0]], tab[1]));
        });
        tabs.push(el('button', { type: 'button', class: 'cfg-tab cfg-logout', onclick: logout }, iconText('logout', 'Đăng xuất (' + state.user + ')')));
        return el('div', { class: 'cfg-tabs' }, tabs);
    }

    function machineForm(machine) {
        var isNew = !machine;
        var data = machine || { machineNo: '', name: '', connectionId: state.connections.length ? state.connections[0].id : 0, isEnabled: true };
        var no = el('input', { class: 'cfg-input', type: 'number', min: '1', max: '999', value: data.machineNo, readonly: !isNew, placeholder: 'Tự động' });
        var name = el('input', { class: 'cfg-input', type: 'text', maxlength: '100', value: data.name, placeholder: 'Sơn gang cầu #09' });
        var connection = el('select', { class: 'cfg-input' }, state.connections.map(function (c) {
            return el('option', { value: c.id, text: c.name, selected: c.id === data.connectionId });
        }));
        connection.value = data.connectionId;
        var enabled = el('input', { type: 'checkbox', checked: data.isEnabled });
        var save = function () {
            var payload = { machineNo: no.value ? parseInt(no.value, 10) : null, name: name.value, connectionId: parseInt(connection.value, 10), isEnabled: enabled.checked };
            if (isNew) {
                run(api('POST', '/api/settings/machines', payload).then(function (created) { state.selectedMachine = created.machineNo; }), 'Đã thêm máy và tạo đủ tag theo mẫu NodeId.');
            } else {
                run(api('PUT', '/api/settings/machines/' + data.machineNo, payload), 'Đã lưu máy.');
            }
        };
        return el('div', { class: 'cfg-card cfg-form' }, [
            hero('machine', isNew ? 'Thêm máy mới' : 'Máy số ' + data.machineNo, isNew ? 'Tạo máy và tự sinh đủ tag theo mẫu NodeId.' : 'Sửa tên, kết nối hoặc ẩn máy này.', false),
            field('Số máy', no, isNew ? 'Để trống để tự lấy số tiếp theo' : null),
            field('Tên hiển thị', name),
            field('Kết nối Kepware', connection),
            el('label', { class: 'cfg-check' }, [enabled, el('span', { text: 'Hiển thị máy này' })]),
            el('div', { class: 'cfg-actions' }, [
                el('button', { type: 'button', class: 'cfg-btn-primary', text: isNew ? 'Thêm máy' : 'Lưu', onclick: save }),
                isNew ? null : el('button', { type: 'button', class: 'cfg-btn', text: 'Thêm máy khác', onclick: function () { state.selectedMachine = null; state.tags = []; render(); } }),
                isNew ? null : armedDelete('Xóa máy', function () {
                    state.selectedMachine = null;
                    run(api('DELETE', '/api/settings/machines/' + data.machineNo), 'Đã xóa máy.');
                })
            ])
        ]);
    }

    function tagTable() {
        if (state.selectedMachine === null) return null;
        var rows = state.tags.map(function (tag) {
            var nodeId = el('input', { class: 'cfg-input cfg-mono', type: 'text', value: tag.nodeId });
            var scale = el('input', { class: 'cfg-input cfg-narrow', type: 'text', value: formatNumber(tag.scale) });
            var enabled = el('input', { type: 'checkbox', checked: tag.isEnabled });
            var save = el('button', {
                type: 'button', class: 'cfg-btn', text: 'Lưu',
                onclick: function () {
                    run(api('PUT', '/api/settings/tags/' + tag.id, { nodeId: nodeId.value, scale: numberOrNull(scale.value) || 0, isEnabled: enabled.checked }), 'Đã lưu tag ' + tag.name + '.');
                }
            });
            return el('tr', {}, [
                el('td', { text: ROLE_LABELS[tag.section + '/' + tag.metric] || tag.name }),
                el('td', {}, [nodeId]),
                el('td', {}, [scale]),
                el('td', { class: 'cfg-center' }, [enabled]),
                el('td', {}, [save])
            ]);
        });
        return el('div', { class: 'cfg-card' }, [
            hero('layers', 'Tag Kepware của máy ' + state.selectedMachine, 'Sửa NodeId nếu tên tag trong Kepware khác mẫu rồi bấm Lưu ở cuối dòng.', false),
            el('div', { class: 'cfg-scroll' }, [el('table', { class: 'cfg-table' }, [
                el('thead', {}, [el('tr', {}, ['Thông số', 'NodeId trong Kepware', 'Hệ số nhân', 'Bật', ''].map(function (t) { return el('th', { text: t }); }))]),
                el('tbody', {}, rows)
            ])])
        ]);
    }

    function renderMachines() {
        var selected = state.machines.filter(function (m) { return m.machineNo === state.selectedMachine; })[0] || null;
        var rows = state.machines.map(function (m) {
            return el('tr', { class: m.machineNo === state.selectedMachine ? 'is-selected' : '', onclick: function () {
                state.selectedMachine = m.machineNo;
                loadTags(m.machineNo).then(render);
            } }, [
                el('td', { text: String(m.machineNo).padStart(2, '0') }),
                el('td', { text: m.name }),
                el('td', { text: connectionName(m.connectionId) }),
                el('td', { class: 'cfg-center', text: m.isEnabled ? 'Bật' : 'Tắt' })
            ]);
        });
        return el('div', { class: 'cfg-split' }, [
            el('div', { class: 'cfg-card' }, [
                el('div', { class: 'cfg-card-head' }, [
                    hero('machine', 'Danh sách máy', 'Chọn một máy để sửa thông tin và tag Kepware.', false),
                    el('button', { type: 'button', class: 'cfg-btn-primary', text: '+ Thêm máy', onclick: function () { state.selectedMachine = null; state.tags = []; render(); } })
                ]),
                el('div', { class: 'cfg-scroll' }, [el('table', { class: 'cfg-table cfg-clickable' }, [
                    el('thead', {}, [el('tr', {}, ['Số', 'Tên', 'Kết nối', 'Hiển thị'].map(function (t) { return el('th', { text: t }); }))]),
                    el('tbody', {}, rows)
                ])])
            ]),
            el('div', { class: 'cfg-stack' }, [machineForm(selected), tagTable()])
        ]);
    }

    function connectionForm(connection) {
        var isNew = !connection;
        var data = connection || { name: '', endpointUrl: 'opc.tcp://', username: '', hasPassword: false, isEnabled: true };
        var name = el('input', { class: 'cfg-input', type: 'text', maxlength: '100', value: data.name, placeholder: 'Kepware xưởng 2' });
        var endpoint = el('input', { class: 'cfg-input cfg-mono', type: 'text', maxlength: '300', value: data.endpointUrl, placeholder: 'opc.tcp://192.168.1.10:49320' });
        var username = el('input', { class: 'cfg-input', type: 'text', maxlength: '100', value: data.username || '', autocomplete: 'off' });
        var password = el('input', { class: 'cfg-input', type: 'password', maxlength: '200', autocomplete: 'new-password', placeholder: data.hasPassword ? 'Để trống để giữ mật khẩu cũ' : '' });
        var enabled = el('input', { type: 'checkbox', checked: data.isEnabled });
        var save = function () {
            var payload = { name: name.value, endpointUrl: endpoint.value, username: username.value, password: password.value, isEnabled: enabled.checked };
            if (isNew) {
                run(api('POST', '/api/settings/connections', payload).then(function (created) { state.selectedConnection = created.id; }), 'Đã thêm kết nối.');
            } else {
                run(api('PUT', '/api/settings/connections/' + data.id, payload), 'Đã lưu kết nối.');
            }
        };
        return el('div', { class: 'cfg-card cfg-form' }, [
            hero('link', isNew ? 'Thêm kết nối Kepware' : 'Kết nối: ' + data.name, 'Địa chỉ máy chủ Kepware (OPC UA) mà phần mềm sẽ đọc dữ liệu.', false),
            field('Tên kết nối', name),
            field('Địa chỉ Kepware (OPC UA)', endpoint),
            field('Tài khoản', username, 'Để trống nếu dùng tài khoản mặc định trong cấu hình'),
            field('Mật khẩu', password),
            el('label', { class: 'cfg-check' }, [enabled, el('span', { text: 'Bật kết nối' })]),
            el('div', { class: 'cfg-actions' }, [
                el('button', { type: 'button', class: 'cfg-btn-primary', text: isNew ? 'Thêm kết nối' : 'Lưu', onclick: save }),
                isNew ? null : el('button', { type: 'button', class: 'cfg-btn', text: 'Thêm kết nối khác', onclick: function () { state.selectedConnection = null; render(); } }),
                isNew ? null : armedDelete('Xóa kết nối', function () {
                    state.selectedConnection = null;
                    run(api('DELETE', '/api/settings/connections/' + data.id), 'Đã xóa kết nối.');
                })
            ])
        ]);
    }

    function renderConnections() {
        var selected = state.connections.filter(function (c) { return c.id === state.selectedConnection; })[0] || null;
        var rows = state.connections.map(function (c) {
            var status = !c.isEnabled ? 'Tắt' : c.isConnected ? 'Đã kết nối' : 'Chưa kết nối';
            return el('tr', { class: c.id === state.selectedConnection ? 'is-selected' : '', onclick: function () { state.selectedConnection = c.id; render(); } }, [
                el('td', { text: c.name }),
                el('td', { class: 'cfg-mono', text: c.endpointUrl }),
                el('td', {}, [el('span', { class: 'cfg-badge ' + (c.isConnected ? 'is-ok' : 'is-off'), text: status })])
            ]);
        });
        return el('div', { class: 'cfg-split' }, [
            el('div', { class: 'cfg-card' }, [
                el('div', { class: 'cfg-card-head' }, [
                    hero('link', 'Danh sách kết nối', 'Mỗi máy dùng một kết nối tới máy chủ Kepware.', false),
                    el('button', { type: 'button', class: 'cfg-btn-primary', text: '+ Thêm kết nối', onclick: function () { state.selectedConnection = null; render(); } })
                ]),
                el('div', { class: 'cfg-scroll' }, [el('table', { class: 'cfg-table cfg-clickable' }, [
                    el('thead', {}, [el('tr', {}, ['Tên', 'Địa chỉ', 'Trạng thái'].map(function (t) { return el('th', { text: t }); }))]),
                    el('tbody', {}, rows)
                ])])
            ]),
            connectionForm(selected)
        ]);
    }

    function renderLimits() {
        var rows = state.limits.map(function (limit) {
            var temperatureStandard = el('input', { class: 'cfg-input cfg-narrow', type: 'text', value: formatNumber(limit.temperatureStandard) });
            var temperatureTolerance = el('input', { class: 'cfg-input cfg-narrow', type: 'text', value: formatNumber(limit.temperatureTolerance) });
            var stage1 = el('input', { class: 'cfg-input cfg-narrow', type: 'text', value: formatNumber(limit.stage1Tolerance) });
            var stage2 = el('input', { class: 'cfg-input cfg-narrow', type: 'text', value: formatNumber(limit.stage2Tolerance) });
            var save = el('button', {
                type: 'button', class: 'cfg-btn-primary', text: 'Lưu',
                onclick: function () {
                    var payload = {
                        temperatureStandard: numberOrNull(temperatureStandard.value),
                        temperatureTolerance: numberOrNull(temperatureTolerance.value),
                        stage1Tolerance: numberOrNull(stage1.value),
                        stage2Tolerance: numberOrNull(stage2.value)
                    };
                    if (Object.keys(payload).some(function (k) { return payload[k] === null; })) {
                        showMessage('Hãy nhập đủ số cho cả 4 ô của máy ' + limit.machineNo + '.', true);
                        return;
                    }
                    run(api('PUT', '/api/settings/limits/' + limit.machineNo, payload), 'Đã lưu tiêu chuẩn và dung sai máy ' + limit.machineNo + '.');
                }
            });
            return el('tr', {}, [
                el('td', { text: String(limit.machineNo).padStart(2, '0') + ' - ' + limit.name }),
                el('td', {}, [temperatureStandard]),
                el('td', {}, [temperatureTolerance]),
                el('td', {}, [stage1]),
                el('td', {}, [stage2]),
                el('td', {}, [save])
            ]);
        });
        return el('div', { class: 'cfg-card' }, [
            hero('target', 'Tiêu chuẩn và dung sai từng máy', 'Tiêu chuẩn độ nhớt Chemlok luôn lấy từ PLC (tag VISCOSITY TC), tại đây chỉ chỉnh dung sai. Dùng dấu phẩy hoặc dấu chấm cho số thập phân.', true),
            el('div', { class: 'cfg-scroll' }, [el('table', { class: 'cfg-table' }, [
                el('thead', {}, [el('tr', {}, ['Máy', 'Nhiệt độ - Tiêu chuẩn (°C)', 'Nhiệt độ - Dung sai (°C)', 'Chemlok 205 - Dung sai (s)', 'Chemlok 6108 - Dung sai (s)', ''].map(function (t) { return el('th', { text: t }); }))]),
                el('tbody', {}, rows)
            ])])
        ]);
    }

    function renderTemplates() {
        var inputs = {};
        var rows = TEMPLATE_LABELS.map(function (item) {
            var input = el('input', { class: 'cfg-input cfg-mono', type: 'text', maxlength: '300', value: state.templates[item[0]] || '' });
            inputs[item[0]] = input;
            var copy = el('button', { type: 'button', class: 'cfg-copy', title: 'Sao chép', 'aria-label': 'Sao chép' }, [icon('copy')]);
            copy.addEventListener('click', function () { copyValue(input, copy); });
            return el('div', { class: 'cfg-tpl-row' }, [
                el('div', { class: 'cfg-tpl-label' }, iconText(TEMPLATE_ICONS[item[0]], item[1])),
                el('div', { class: 'cfg-tpl-field' }, [input, copy])
            ]);
        });
        var save = function () {
            var payload = {};
            TEMPLATE_LABELS.forEach(function (item) { payload[item[0]] = inputs[item[0]].value; });
            run(api('PUT', '/api/settings/templates', payload), 'Đã lưu mẫu NodeId và cập nhật NodeId của tất cả máy.');
        };
        return el('div', { class: 'cfg-card' }, [
            hero('layers', 'Mẫu NodeId Kepware', 'Dùng {N} cho số máy và {S} cho số công đoạn (1 hoặc 2). Mẫu này dùng khi thêm máy mới; khi lưu, NodeId của tất cả máy hiện có cũng được tạo lại theo mẫu.', true),
            el('div', { class: 'cfg-tpl-list' }, rows),
            el('div', { class: 'cfg-actions' }, [el('button', { type: 'button', class: 'cfg-btn-primary cfg-btn-wide', onclick: save }, iconText('save', 'Lưu mẫu và áp dụng cho mọi máy'))])
        ]);
    }

    function render() {
        armedButton = null;
        var bodies = { machines: renderMachines, connections: renderConnections, limits: renderLimits, templates: renderTemplates };
        root.replaceChildren(
            renderTabs(),
            el('div', { class: 'cfg-message' }),
            bodies[state.tab]()
        );
    }

    function start() {
        root = document.getElementById('cfg-root');
        if (!root) return;
        window.hmiAuth.ensureLogin().then(function (ok) {
            if (!ok) {
                window.location.href = '/';
                return null;
            }
            return api('GET', '/api/auth/me').then(function (info) {
                state.user = info.username;
                root.replaceChildren(el('div', { class: 'cfg-message' }));
                return refresh();
            });
        });
    }

    window.hmiSettings = { start: start };
    start();
})();
