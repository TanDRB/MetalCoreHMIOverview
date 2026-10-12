(function () {
    'use strict';

    var NA = '--';
    var METRIC = { status: 0, pressure: 1, actual: 2, standard: 3 };
    var MIN_FIT_PADDING = 12;

    var page = null;
    var apply = null;
    var fit = null;
    var machineNo = 1;
    var source = null;

    function isNumber(v) { return v !== null && v !== undefined && !isNaN(v); }
    function num(v, decimals) { return isNumber(v) ? Number(v).toFixed(decimals).replace('.', ',') : NA; }
    function shortNum(v) { return isNumber(v) ? (v % 1 === 0 ? String(v) : Number(v).toFixed(1)).replace('.', ',') : NA; }

    function $(root, selector) { return root ? root.querySelector(selector) : null; }
    function setText(el, text) { if (el) el.textContent = text; }
    function setClass(el, base, extra) { if (el) el.className = (base + ' ' + extra).trim(); }
    function setLastText(el, text) {
        if (!el) return;
        var node = el.lastChild;
        if (node && node.nodeType === 3) node.nodeValue = text; else el.appendChild(document.createTextNode(text));
    }
    function setFirstText(el, text) {
        if (!el) return;
        var node = el.firstChild;
        if (node && node.nodeType === 3) node.nodeValue = text; else el.insertBefore(document.createTextNode(text), el.firstChild);
    }

    function key(machine, section, metric) { return machine + '|' + section + '|' + metric; }
    function hasValue(tag) { return !!tag && isNumber(tag.value); }
    function resultLabel(state) { return state === 'na' ? NA : state === 'ng' ? 'NG' : 'OK'; }

    function stateOf(tag) {
        if (!hasValue(tag) || !tag.result) return 'na';
        return tag.result === 'NG' ? 'ng' : 'ok';
    }

    function temperatureStateOf(tag) {
        if (!hasValue(tag)) return 'na';
        if (!isNumber(tag.standard) || !isNumber(tag.tolerance)) return stateOf(tag);
        return Math.abs(Math.round(tag.value) - tag.standard) <= tag.tolerance + 1e-9 ? 'ok' : 'ng';
    }

    function machineStatus(tag) {
        if (!hasValue(tag)) return { text: 'OFFLINE', on: false };
        return tag.value >= 1 ? { text: 'START', on: true } : { text: 'STOP', on: false };
    }

    function applyOverview(tags) {
        document.querySelectorAll('.t-card').forEach(function (card) {
            var machine = +card.dataset.machine;
            var temperature = tags[key(machine, 'Temperature', METRIC.actual)];
            var state = temperatureStateOf(temperature);
            var status = machineStatus(tags[key(machine, 'Machine', METRIC.status)]);

            var start = $(card, '.t-start');
            setClass(start, 't-start', status.on ? '' : 'is-off');
            setLastText(start, status.text);

            if (temperature && isNumber(temperature.standard) && isNumber(temperature.tolerance)) {
                setFirstText($(card, '.t-std-n'), shortNum(temperature.standard));
                setText($(card, '.t-std-n small'), temperature.unit || '°C');
                setText($(card, '.t-std-tol'), '± ' + shortNum(temperature.tolerance));
            }

            setClass($(card, '.t-act'), 't-act', 't-' + state);
            setText($(card, '.t-act-val b'), hasValue(temperature) ? num(temperature.value, 0) : NA);

            var pill = $(card, '.t-pill');
            setClass(pill, 't-pill', 't-' + state);
            setLastText(pill, resultLabel(state));
            var icon = $(pill, 'use');
            if (icon) icon.setAttribute('href', state === 'ng' ? '#i-cross' : '#i-check');
            card.classList.toggle('is-ng', state === 'ng');
        });
    }

    function applyViscosity(tags) {
        document.querySelectorAll('.v-row').forEach(function (row) {
            var machine = +row.dataset.machine;
            var status = machineStatus(tags[key(machine, 'Machine', METRIC.status)]);

            row.querySelectorAll('.v-stage').forEach(function (stage) {
                var section = stage.classList.contains('s1') ? 'Stage1' : 'Stage2';
                var actual = tags[key(machine, section, METRIC.actual)];
                var pressure = tags[key(machine, section, METRIC.pressure)];
                var standard = tags[key(machine, section, METRIC.standard)];
                var state = stateOf(actual);
                var hasStandard = hasValue(standard);
                var cell = function (label) { return $(stage, '.v-cell[data-label="' + label + '"]'); };

                var statusBox = $(cell('STATUS'), '.v-box');
                setClass(statusBox, 'v-box', status.on ? 'v-ok' : 'v-na');
                setLastText(statusBox, status.text);

                setText($(cell('PRESSURE'), 'b'), hasValue(pressure) ? num(pressure.value, 0) : NA);

                setText($(cell('TIÊU CHUẨN'), 'b'), hasStandard ? num(standard.value, 1) : NA);
                setText($(cell('TIÊU CHUẨN'), 'small'), hasStandard && actual ? '(±' + num(actual.tolerance, 1) + ')' : '');

                setClass($(cell('THỰC TẾ'), '.v-box'), 'v-box v-actual', 'is-' + state);
                setText($(cell('THỰC TẾ'), 'b'), hasValue(actual) ? num(actual.value, 1) : NA);

                var diff = hasValue(actual) && hasStandard ? Math.round((actual.value - standard.value) * 10) / 10 : null;
                setText($(cell('DIFF.'), 'b'), diff === null ? NA : (diff > 0 ? '+' : '') + num(diff, 1));

                var result = $(cell('KẾT QUẢ'), '.v-box');
                setClass(result, 'v-box', state === 'ok' ? 'v-ok' : state === 'ng' ? 'v-ng' : 'v-na');
                setLastText(result, resultLabel(state));
            });
        });
    }


    function applyMachine(tags) {
        var cards = [
            { cls: 'c1', actual: key(machineNo, 'Stage1', METRIC.actual), standard: key(machineNo, 'Stage1', METRIC.standard), decimals: 1 },
            { cls: 'c2', actual: key(machineNo, 'Stage2', METRIC.actual), standard: key(machineNo, 'Stage2', METRIC.standard), decimals: 1 },
            { cls: 'c3', actual: key(machineNo, 'Temperature', METRIC.actual), standard: null, decimals: 0 }
        ];

        cards.forEach(function (c) {
            var card = $(document, '.m-card.' + c.cls);
            if (!card) return;

            var actual = tags[c.actual];
            var isTemperature = c.standard === null;
            var state = isTemperature ? temperatureStateOf(actual) : stateOf(actual);

            var standardValue = null;
            if (isTemperature) {
                if (actual && isNumber(actual.standard)) standardValue = actual.standard;
            } else if (hasValue(tags[c.standard])) {
                standardValue = tags[c.standard].value;
            }
            var showStandard = standardValue !== null && actual && isNumber(actual.tolerance);
            setFirstText($(card, '.m-std-val b'), showStandard ? num(standardValue, c.decimals) + ' ± ' + num(actual.tolerance, c.decimals) : NA);

            setClass($(card, '.m-actual'), 'm-actual', 'is-' + state);
            setText($(card, '.m-value b'), hasValue(actual) ? num(actual.value, c.decimals) : NA);

            var result = $(card, '.m-result');
            setClass(result, 'm-result', 'is-' + state);
            setText(result, resultLabel(state));
        });
    }


    function hideUnitsOfEmptyValues() {
        document.querySelectorAll('b + small').forEach(function (unit) {
            unit.style.visibility = unit.previousElementSibling.textContent.trim().indexOf(NA) === 0 ? 'hidden' : '';
        });
        document.querySelectorAll('b > small').forEach(function (unit) {
            unit.style.visibility = unit.parentElement.textContent.trim().indexOf(NA) === 0 ? 'hidden' : '';
        });
    }

    function fitValuesToCells() {
        hideUnitsOfEmptyValues();
        document.querySelectorAll(fit[0]).forEach(function (el) {
            var box = el.closest(fit[1]);
            if (!box) return;
            el.style.transform = '';
            var available = box.clientWidth - MIN_FIT_PADDING;
            var width = el.scrollWidth;
            el.style.transformOrigin = 'center';
            el.style.transform = width > available && available > 0 ? 'scale(' + (available / width).toFixed(3) + ')' : '';
        });
    }

    function showNoData() {
        apply({});
        hideUnitsOfEmptyValues();
    }

    function onMessage(event) {
        var tags = {};
        try {
            JSON.parse(event.data).forEach(function (t) { tags[key(t.machineNo, t.section, t.metric)] = t; });
        } catch (e) {
            return;
        }
        apply(tags);
        fitValuesToCells();
    }

    function restart() {
        if (source) {
            source.close();
            source = null;
        }

        var classes = document.body.classList;
        page = classes.contains('ovw') ? 'ovw' : classes.contains('visc') ? 'visc' : classes.contains('mach') ? 'mach' : null;
        if (!page || !window.EventSource) return;

        apply = { ovw: applyOverview, visc: applyViscosity, mach: applyMachine }[page];
        fit = { ovw: ['.t-act-val', '.t-act'], visc: ['.v-val', '.v-box'], mach: ['.m-value', '.m-actual'] }[page];
        machineNo = +(document.body.dataset.machine || 1);

        showNoData();
        source = new EventSource('/api/tags/stream');
        source.onmessage = onMessage;
        source.onerror = showNoData;
    }

    window.hmiRealtime = { restart: restart };
    window.addEventListener('resize', function () { if (page) fitValuesToCells(); });
    restart();
})();
