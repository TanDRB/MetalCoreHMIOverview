(function () {
    'use strict';

    var NO_VALUE = '--';
    var METRIC = { status: 0, pressure: 1, actual: 2, standard: 3 };
    var FIT_PADDING = 12;
    var pageType = null;
    var applyPage = null;
    var fitTarget = null;
    var currentMachineNo = 1;
    var eventSource = null;
    function isNumber(v) { return v !== null && v !== undefined && !isNaN(v); }
    function formatFixed(v, decimals) { return isNumber(v) ? Number(v).toFixed(decimals).replace('.', ',') : NO_VALUE; }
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
    function resultLabel(state) { return state === 'na' ? NO_VALUE : state === 'ng' ? 'NG' : 'OK'; }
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
        return tag.value >= 1 ? { text: 'START', on: true } : { text: 'STOP', on: false };
    }

    function applyOverview(tags) {
        document.querySelectorAll('.t-card').forEach(function (card) {
            var machineNo = +card.dataset.machine;
            var temperature = tags[tagKey(machineNo, 'Temperature', METRIC.actual)];
            var state = temperatureStateOf(temperature);
            var status = machineStatusOf(tags[tagKey(machineNo, 'Machine', METRIC.status)]);
            var start = find(card, '.t-start');
            setStateClass(start, 't-start', status.on ? '' : 'is-off');
            setTrailingText(start, status.text);
            if (temperature && isNumber(temperature.standard) && isNumber(temperature.tolerance)) {
                setLeadingText(find(card, '.t-std-n'), formatCompact(temperature.standard));
                setText(find(card, '.t-std-n small'), temperature.unit || '°C');
                setText(find(card, '.t-std-tol'), '± ' + formatCompact(temperature.tolerance));
            }
            setStateClass(find(card, '.t-act'), 't-act', 't-' + state);
            setText(find(card, '.t-act-val b'), hasValue(temperature) ? formatFixed(temperature.value, 0) : NO_VALUE);
            var pill = find(card, '.t-pill');
            setStateClass(pill, 't-pill', 't-' + state);
            setTrailingText(pill, resultLabel(state));
            var icon = find(pill, 'use');
            if (icon) icon.setAttribute('href', state === 'ng' ? '#i-cross' : '#i-check');
            card.classList.toggle('is-ng', state === 'ng');
        });
    }

    function applyViscosity(tags) {
        document.querySelectorAll('.v-row').forEach(function (row) {
            var machineNo = +row.dataset.machine;
            var status = machineStatusOf(tags[tagKey(machineNo, 'Machine', METRIC.status)]);
            row.querySelectorAll('.v-stage').forEach(function (stage) {
                var section = stage.classList.contains('s1') ? 'Stage1' : 'Stage2';
                var actual = tags[tagKey(machineNo, section, METRIC.actual)];
                var pressure = tags[tagKey(machineNo, section, METRIC.pressure)];
                var standard = tags[tagKey(machineNo, section, METRIC.standard)];
                var state = resultStateOf(actual);
                var hasStandard = hasValue(standard);
                var cell = function (label) { return find(stage, '.v-cell[data-label="' + label + '"]'); };
                var statusBox = find(cell('STATUS'), '.v-box');
                setStateClass(statusBox, 'v-box', status.on ? 'v-ok' : 'v-na');
                setTrailingText(statusBox, status.text);
                setText(find(cell('PRESSURE'), 'b'), hasValue(pressure) ? formatFixed(pressure.value, 0) : NO_VALUE);
                setText(find(cell('TIÊU CHUẨN'), 'b'), hasStandard ? formatFixed(standard.value, 1) : NO_VALUE);
                setText(find(cell('TIÊU CHUẨN'), 'small'), hasStandard && actual ? '(±' + formatFixed(actual.tolerance, 1) + ')' : '');
                setStateClass(find(cell('THỰC TẾ'), '.v-box'), 'v-box v-actual', 'is-' + state);
                setText(find(cell('THỰC TẾ'), 'b'), hasValue(actual) ? formatFixed(actual.value, 1) : NO_VALUE);
                var diff = hasValue(actual) && hasStandard ? Math.round((actual.value - standard.value) * 10) / 10 : null;
                setText(find(cell('DIFF.'), 'b'), diff === null ? NO_VALUE : (diff > 0 ? '+' : '') + formatFixed(diff, 1));
                var result = find(cell('KẾT QUẢ'), '.v-box');
                setStateClass(result, 'v-box', state === 'ok' ? 'v-ok' : state === 'ng' ? 'v-ng' : 'v-na');
                setTrailingText(result, resultLabel(state));
            });
        });
    }

    function applyMachine(tags) {
        var cards = [
            { cls: 'c1', actual: tagKey(currentMachineNo, 'Stage1', METRIC.actual), standard: tagKey(currentMachineNo, 'Stage1', METRIC.standard), decimals: 1 },
            { cls: 'c2', actual: tagKey(currentMachineNo, 'Stage2', METRIC.actual), standard: tagKey(currentMachineNo, 'Stage2', METRIC.standard), decimals: 1 },
            { cls: 'c3', actual: tagKey(currentMachineNo, 'Temperature', METRIC.actual), standard: null, decimals: 0 }
        ];
        cards.forEach(function (config) {
            var card = find(document, '.m-card.' + config.cls);
            if (!card) return;
            var actual = tags[config.actual];
            var isTemperature = config.standard === null;
            var state = isTemperature ? temperatureStateOf(actual) : resultStateOf(actual);
            var standardValue = null;
            if (isTemperature) {
                if (actual && isNumber(actual.standard)) standardValue = actual.standard;
            } else if (hasValue(tags[config.standard])) {
                standardValue = tags[config.standard].value;
            }
            var showStandard = standardValue !== null && actual && isNumber(actual.tolerance);
            setLeadingText(find(card, '.m-std-val b'), showStandard ? formatFixed(standardValue, config.decimals) + ' ± ' + formatFixed(actual.tolerance, config.decimals) : NO_VALUE);
            setStateClass(find(card, '.m-actual'), 'm-actual', 'is-' + state);
            setText(find(card, '.m-value b'), hasValue(actual) ? formatFixed(actual.value, config.decimals) : NO_VALUE);
            var result = find(card, '.m-result');
            setStateClass(result, 'm-result', 'is-' + state);
            setText(result, resultLabel(state));
        });
    }

    function hideUnitsOfEmptyValues() {
        document.querySelectorAll('b + small').forEach(function (unit) {
            unit.style.visibility = unit.previousElementSibling.textContent.trim().indexOf(NO_VALUE) === 0 ? 'hidden' : '';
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
        applyPage({});
        hideUnitsOfEmptyValues();
    }

    function onTagsMessage(event) {
        var tags = {};
        try {
            JSON.parse(event.data).forEach(function (tag) { tags[tagKey(tag.machineNo, tag.section, tag.metric)] = tag; });
        } catch (e) {
            return;
        }
        applyPage(tags);
        fitValuesToCells();
    }

    function restart() {
        if (eventSource) {
            eventSource.close();
            eventSource = null;
        }
        var classes = document.body.classList;
        pageType = classes.contains('ovw') ? 'ovw' : classes.contains('visc') ? 'visc' : classes.contains('mach') ? 'mach' : null;
        if (!pageType || !window.EventSource) return;
        applyPage = { ovw: applyOverview, visc: applyViscosity, mach: applyMachine }[pageType];
        fitTarget = { ovw: ['.t-act-val', '.t-act'], visc: ['.v-val', '.v-box'], mach: ['.m-value', '.m-actual'] }[pageType];
        currentMachineNo = +(document.body.dataset.machine || 1);
        showNoData();
        eventSource = new EventSource('/api/tags/stream');
        eventSource.onmessage = onTagsMessage;
        eventSource.onerror = showNoData;
    }

    window.hmiRealtime = { restart: restart };
    window.addEventListener('resize', function () { if (pageType) fitValuesToCells(); });
    restart();
})();
