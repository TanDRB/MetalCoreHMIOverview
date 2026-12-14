(function () {
    'use strict';

    var NO_VALUE = '--';
    var STOP_TEXT = 'STOP';
    var METRIC = { status: 0, pressure: 1, actual: 2, standard: 3 };
    var FIT_PADDING = 12;
    var STALE_AFTER_MS = 15000;
    var RECONNECT_DELAY_MS = 3000;
    var HUB_URL = '/hubs/hmi-realtime';
    var pageType = null;
    var applyPage = null;
    var fitTarget = null;
    var currentMachineNo = 1;
    var connection = null;
    var connectionBusy = false;
    var latestTags = {};
    var lastMessageAt = 0;
    var serverVersion = null;
    var showingNoData = false;
    var kepwareConnected = true;
    var streamConnected = true;
    var alertBox = document.getElementById('conn-alert');
    function isNumber(v) { return v !== null && v !== undefined && !isNaN(v); }
    function roundHalfUp(v, decimals) {
        var sign = v < 0 ? -1 : 1;
        return sign * Number(Math.round(Number(Math.abs(v) + 'e' + decimals)) + 'e-' + decimals);
    }
    function formatFixed(v, decimals, keepTrailingZeros) {
        if (!isNumber(v)) return NO_VALUE;
        var rounded = roundHalfUp(Number(v), decimals);
        var text = Number.isInteger(rounded) && !keepTrailingZeros ? String(rounded) : rounded.toFixed(decimals);
        return text.replace('.', ',');
    }
    function formatCompact(v) { return isNumber(v) ? (v % 1 === 0 ? String(v) : Number(v).toFixed(1)).replace('.', ',') : NO_VALUE; }
    function find(root, selector) { return root ? root.querySelector(selector) : null; }
    function setText(el, text) { if (el) el.textContent = text; }
    function setStateClass(el, base, extra) { if (el) el.className = (base + ' ' + extra).trim(); }
    function setTrailingText(el, text) {
        if (!el) return;
        var node = el.lastChild;
        if (node && node.nodeType === 3) node.nodeValue = text; else el.appendChild(document.createTextNode(text));
    }
    function setLeadingText(el, text) {
        if (!el) return;
        var node = el.firstChild;
        if (node && node.nodeType === 3) node.nodeValue = text; else el.insertBefore(document.createTextNode(text), el.firstChild);
    }

    function tagKey(machineNo, section, metric) { return machineNo + '|' + section + '|' + metric; }
    function hasValue(tag) { return !!tag && isNumber(tag.value); }
    function readingOf(tag, machineOn) {
        if (showingNoData) return null;
        if (!machineOn) return 0;
        return hasValue(tag) ? tag.value : null;
    }
    function formatReading(tag, machineOn, decimals, keepTrailingZeros) {
        var value = readingOf(tag, machineOn);
        return value === null ? NO_VALUE : formatFixed(value, decimals, keepTrailingZeros);
    }
    function stageStatusOf(pressure, machineStatusTag, actual) {
        if (hasValue(pressure)) return pressure.value > 0 ? { text: 'START', on: true } : { text: STOP_TEXT, on: false };
        var machine = machineStatusOf(machineStatusTag);
        if (machine.text === 'OFFLINE') return { text: 'OFFLINE', on: true };
        return machine.on && !hasValue(actual) ? { text: 'NO DATA', on: true } : machine;
    }
    function resultLabel(state) { return state === 'na' ? NO_VALUE : state === 'ng' ? 'NG' : 'OK'; }
    function isStopped(status) { return !showingNoData && status.text === STOP_TEXT; }
    function resultStateOf(tag) {
        if (!hasValue(tag) || !tag.result) return 'na';
        return tag.result === 'NG' ? 'ng' : 'ok';
    }

    function temperatureStateOf(tag) {
        if (!hasValue(tag)) return 'na';
        if (!isNumber(tag.standard) || !isNumber(tag.tolerance)) return resultStateOf(tag);
        return Math.abs(Math.round(tag.value) - tag.standard) <= tag.tolerance + 1e-9 ? 'ok' : 'ng';
    }

    function machineStatusOf(tag) {
        if (!hasValue(tag)) return { text: 'OFFLINE', on: false };
        return tag.value >= 1 ? { text: 'START', on: true } : { text: STOP_TEXT, on: false };
    }

    function applyOverview(tags) {
        document.querySelectorAll('.t-card').forEach(function (card) {
            var machineNo = +card.dataset.machine;
            var temperature = tags[tagKey(machineNo, 'Temperature', METRIC.actual)];
            var status = machineStatusOf(tags[tagKey(machineNo, 'Machine', METRIC.status)]);
            var state = status.on ? temperatureStateOf(temperature) : 'na';
            var start = find(card, '.t-start');
            setStateClass(start, 't-start', status.on ? '' : 'is-off');
            setTrailingText(start, status.text);
            setIcon(start, status.on ? 'fa-play' : 'fa-stop');
            if (temperature && isNumber(temperature.standard)) {
                setLeadingText(find(card, '.t-std-n'), formatCompact(temperature.standard));
                setText(find(card, '.t-std-n small'), temperature.unit || '°C');
            }
            setText(find(card, '.t-tol .t-info-val span'), temperature && isNumber(temperature.tolerance) ? '±' + formatCompact(temperature.tolerance) : NO_VALUE);
            var diff = showingNoData ? null : !status.on ? 0 : hasValue(temperature) && isNumber(temperature.standard) ? Math.round(temperature.value) - temperature.standard : null;
            setStateClass(find(card, '.t-diff'), 't-info-item t-diff', 't-' + (diff === null ? 'na' : state));
            setText(find(card, '.t-diff .t-arrow'), diff > 0 ? '▲' : diff < 0 ? '▼' : '');
            setText(find(card, '.t-diff .t-info-val span'), diff === null ? NO_VALUE : formatCompact(Math.abs(diff)));
            setStateClass(find(card, '.t-act'), 't-act', 't-' + state);
            setText(find(card, '.t-act-val b'), formatReading(temperature, status.on, 0));
            var pill = find(card, '.t-pill');
            var stopped = isStopped(status);
            setStateClass(pill, 't-pill', stopped ? 't-stop' : 't-' + state);
            setTrailingText(pill, stopped ? STOP_TEXT : resultLabel(state));
            setIcon(pill, stopped ? 'fa-square' : state === 'ng' ? 'fa-circle-xmark' : 'fa-circle-check');
            card.classList.toggle('is-ng', state === 'ng');
        });
    }

    function setIcon(el, name) {
        var icon = find(el, '.ico');
        if (!icon) return;
        icon.style.display = name ? '' : 'none';
        if (name) icon.className = 'ico fa-solid ' + name;
    }

    function applyViscosity(tags) {
        document.querySelectorAll('.v-panel').forEach(function (panel) {
            var section = panel.dataset.section;
            var stageStandard = null;
            var stageTolerance = null;
            panel.querySelectorAll('.v-tr').forEach(function (row) {
                var machineNo = +row.dataset.machine;
                var actual = tags[tagKey(machineNo, section, METRIC.actual)];
                var pressure = tags[tagKey(machineNo, section, METRIC.pressure)];
                var standard = tags[tagKey(machineNo, section, METRIC.standard)];
                var status = stageStatusOf(pressure, tags[tagKey(machineNo, 'Machine', METRIC.status)], actual);
                var state = status.on ? resultStateOf(actual) : 'na';
                var hasStandard = hasValue(standard);
                var started = status.text === 'START';
                var statusCell = find(row, '.v-st');
                setStateClass(statusCell, 'v-cell v-st', started ? 'is-on' : status.text === STOP_TEXT ? 'is-off' : 'is-off is-na');
                setTrailingText(statusCell, status.text);
                setIcon(statusCell, started ? 'fa-circle-play' : 'fa-circle-stop');
                row.classList.toggle('is-stop', status.text === STOP_TEXT);
                row.classList.toggle('is-ng', state === 'ng');
                if (hasStandard && !stageStandard) stageStandard = standard;
                if (actual && isNumber(actual.tolerance) && stageTolerance === null) stageTolerance = actual.tolerance;
                setStateClass(find(row, '.v-act'), 'v-cell v-act', 'is-' + state);
                setText(find(row, '.v-act b'), formatReading(actual, status.on, 1, true));
                var diff = showingNoData ? null : !status.on ? 0 : hasValue(actual) && hasStandard ? roundHalfUp(actual.value - standard.value, 1) : null;
                setStateClass(find(row, '.v-diff'), 'v-cell v-diff', state === 'ng' ? 'is-ng' : '');
                setText(find(row, '.v-diff .v-arrow'), diff > 0 ? '▲' : diff < 0 ? '▼' : '');
                setText(find(row, '.v-diff b'), diff === null ? NO_VALUE : formatFixed(Math.abs(diff), 1, true));
                var result = find(row, '.v-rs');
                setStateClass(result, 'v-cell v-rs', 'is-' + state);
                setTrailingText(result, resultLabel(state));
                setIcon(result, state === 'ng' ? 'fa-circle-exclamation' : 'fa-circle-check');
            });
            setText(find(panel, '.v-std b'), stageStandard ? formatFixed(stageStandard.value, 1, true) : NO_VALUE);
            setText(find(panel, '.v-tol b'), stageTolerance === null ? NO_VALUE : '±' + formatFixed(stageTolerance, 1, true));
        });
    }

    function applyMachine(tags) {
        var cards = [
            { cls: 'c1', actual: tagKey(currentMachineNo, 'Stage1', METRIC.actual), standard: tagKey(currentMachineNo, 'Stage1', METRIC.standard), decimals: 1 },
            { cls: 'c2', actual: tagKey(currentMachineNo, 'Stage2', METRIC.actual), standard: tagKey(currentMachineNo, 'Stage2', METRIC.standard), decimals: 1 },
            { cls: 'c3', actual: tagKey(currentMachineNo, 'Temperature', METRIC.actual), standard: null, decimals: 0 }
        ];
        var status = machineStatusOf(tags[tagKey(currentMachineNo, 'Machine', METRIC.status)]);
        var machineOn = status.on;
        var stopped = isStopped(status);
        cards.forEach(function (config) {
            var card = find(document, '.m-card.' + config.cls);
            if (!card) return;
            var actual = tags[config.actual];
            var isTemperature = config.standard === null;
            var state = !machineOn ? 'na' : isTemperature ? temperatureStateOf(actual) : resultStateOf(actual);
            var standardValue = null;
            if (!isTemperature && hasValue(tags[config.standard]) && tags[config.standard].value > 0) {
                standardValue = tags[config.standard].value;
            } else if (actual && isNumber(actual.standard)) {
                standardValue = actual.standard;
            }
            setLeadingText(find(card, '.m-std-val b'), standardValue !== null ? formatFixed(standardValue, config.decimals, config.decimals > 0) : NO_VALUE);
            setStateClass(find(card, '.m-actual'), 'm-actual', 'is-' + state);
            setText(find(card, '.m-value b'), stopped ? STOP_TEXT : formatReading(actual, machineOn, config.decimals, config.decimals > 0));
            var tolerance = find(card, '.m-tol');
            setStateClass(tolerance, 'm-tol', 'is-' + state);
            if (actual && isNumber(actual.tolerance)) setText(find(tolerance, 'b'), '±' + formatCompact(actual.tolerance));
            var result = find(card, '.m-result');
            setStateClass(result, 'm-result', 'is-' + state);
            setText(find(result, 'span'), stopped ? STOP_TEXT : resultLabel(state));
            var resultIcon = find(result, '.m-result-ico');
            if (resultIcon) resultIcon.className = 'm-result-ico fa-regular ' + (state === 'ng' ? 'fa-circle-xmark' : 'fa-circle-check');
        });
    }

    function hideUnitsOfEmptyValues() {
        document.querySelectorAll('b + small').forEach(function (unit) {
            var text = unit.previousElementSibling.textContent.trim();
            var stopped = text === STOP_TEXT;
            unit.style.display = stopped ? 'none' : '';
            unit.style.visibility = !stopped && text.indexOf(NO_VALUE) === 0 ? 'hidden' : '';
        });
        document.querySelectorAll('b > small').forEach(function (unit) {
            unit.style.visibility = unit.parentElement.textContent.trim().indexOf(NO_VALUE) === 0 ? 'hidden' : '';
        });
    }

    function fitValuesToCells() {
        hideUnitsOfEmptyValues();
        document.querySelectorAll(fitTarget[0]).forEach(function (el) {
            var box = el.closest(fitTarget[1]);
            if (!box) return;
            el.style.transform = '';
            var available = box.clientWidth - FIT_PADDING;
            var width = el.scrollWidth;
            el.style.transformOrigin = 'center';
            el.style.transform = width > available && available > 0 ? 'scale(' + (available / width).toFixed(3) + ')' : '';
        });
    }

    function showNoData() {
        showingNoData = true;
        applyPage({});
        showingNoData = false;
        hideUnitsOfEmptyValues();
    }

    function isOnline() {
        return streamConnected && kepwareConnected;
    }

    function renderConnection() {
        if (!alertBox) return;
        alertBox.hidden = isOnline();
        if (isOnline()) return;
        setText(find(alertBox, '.conn-alert-title'), streamConnected ? 'Mất kết nối với máy chủ Kepware' : 'Mất kết nối với máy chủ HMI');
        setText(find(alertBox, '.conn-alert-detail'), 'Đang thử kết nối lại...');
    }

    function renderPage() {
        if (!pageType) return;
        if (isOnline()) {
            applyPage(latestTags || {});
            fitValuesToCells();
        } else {
            showNoData();
        }
    }

    function onStatusMessage(status) {
        lastMessageAt = Date.now();
        if (status.version) {
            if (serverVersion && serverVersion !== status.version) {
                window.location.reload();
                return;
            }
            serverVersion = status.version;
        }
        var wasOnline = isOnline();
        streamConnected = true;
        kepwareConnected = !!status.connected;
        renderConnection();
        if (wasOnline !== isOnline()) renderPage();
    }

    function onTagsMessage(list) {
        lastMessageAt = Date.now();
        streamConnected = true;
        list.forEach(function (tag) { latestTags[tagKey(tag.machineNo, tag.section, tag.metric)] = tag; });
        renderConnection();
        renderPage();
    }

    function onDisconnected() {
        if (document.hidden) return;
        streamConnected = false;
        renderConnection();
        showNoData();
    }

    function joinScreen() {
        if (!connection || connection.state !== signalR.HubConnectionState.Connected) return;
        var screen = pageType === 'mach' ? 'mach-' + currentMachineNo : pageType;
        connection.invoke('JoinScreen', screen).catch(onDisconnected);
    }

    function createConnection() {
        var hub = new signalR.HubConnectionBuilder()
            .withUrl(HUB_URL)
            .withAutomaticReconnect([0, 1000, 3000, 5000])
            .configureLogging(signalR.LogLevel.None)
            .build();
        hub.on('status', onStatusMessage);
        hub.on('tags', onTagsMessage);
        hub.onreconnecting(onDisconnected);
        hub.onreconnected(joinScreen);
        hub.onclose(onDisconnected);
        return hub;
    }

    function runExclusive(action) {
        connectionBusy = true;
        action().catch(onDisconnected).then(function () { connectionBusy = false; });
    }

    function syncConnection() {
        if (!connection || connectionBusy) return;
        var state = connection.state;
        var states = signalR.HubConnectionState;
        if (document.hidden) {
            if (state === states.Connected) runExclusive(function () { return connection.stop(); });
            return;
        }
        if (state === states.Disconnected) {
            lastMessageAt = Date.now();
            runExclusive(function () { return connection.start().then(joinScreen); });
        } else if (state === states.Connected && Date.now() - lastMessageAt > STALE_AFTER_MS) {
            onDisconnected();
            runExclusive(function () { return connection.stop(); });
        }
    }

    function restart() {
        var classes = document.body.classList;
        pageType = classes.contains('ovw') ? 'ovw' : classes.contains('visc') ? 'visc' : classes.contains('mach') ? 'mach' : null;
        if (!pageType || !window.signalR) return;
        applyPage = { ovw: applyOverview, visc: applyViscosity, mach: applyMachine }[pageType];
        fitTarget = { ovw: ['.t-act-val', '.t-act'], visc: ['.v-tr .v-val', '.v-tr .v-cell'], mach: ['.m-value', '.m-actual'] }[pageType];
        currentMachineNo = +(document.body.dataset.machine || 1);
        if (connection) {
            renderPage();
            joinScreen();
            return;
        }
        showNoData();
        connection = createConnection();
        syncConnection();
        setInterval(syncConnection, RECONNECT_DELAY_MS);
        document.addEventListener('visibilitychange', syncConnection);
    }

    window.hmiRealtime = { restart: restart };
    window.addEventListener('resize', function () { if (pageType) fitValuesToCells(); });
    restart();
})();
