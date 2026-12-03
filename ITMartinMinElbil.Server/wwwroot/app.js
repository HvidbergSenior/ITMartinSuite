// MinElbil - "Gennemskue et abonnement". The answers live only in this phone's localStorage; every change asks
// /api/sammenlign again (debounced) and shows the cheapest first, then every subscription for the year.
(function () {
    'use strict';
    var KEY = 'minelbil-svar';
    var s = {
        parking: 'Forening', home: null, op: 'egen', assoc: 2.38, km: 15000,
        car: 'Volkswagen ID.3', kwh: 18, hybrid: false, fast: 5, work: 0, workKr: 0,
    };
    try { Object.assign(s, JSON.parse(localStorage.getItem(KEY) || '{}')); } catch (e) { }

    var cars = [], ops = [], timer = null, seq = 0;
    function $(id) { return document.getElementById(id); }
    function kr(v) { return Math.round(v).toLocaleString('da-DK') + ' kr.'; }
    function dec(v) { return Number(v).toLocaleString('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
    function num(id, fallback) { var v = parseFloat(String($(id).value).replace(',', '.')); return isNaN(v) ? fallback : v; }
    function esc(t) { var d = document.createElement('div'); d.textContent = t == null ? '' : String(t); return d.innerHTML; }
    function save() { try { localStorage.setItem(KEY, JSON.stringify(s)); } catch (e) { } }

    function mark(groupSel, attr, value) {
        document.querySelectorAll(groupSel + ' [' + attr + ']').forEach(function (b) {
            var on = b.getAttribute(attr) === String(value);
            b.classList.toggle('is-on', on);
            b.setAttribute('aria-pressed', on ? 'true' : 'false');
        });
    }

    function showRows() {
        var own = s.parking === 'EgenPladsMedBoks' || s.parking === 'EgenPladsUdenBoks';
        $('me-home-row').hidden = !own;
        $('me-assoc-row').hidden = s.parking !== 'Forening';
        $('me-own-row').hidden = s.car !== '';
        mark('#me-parking', 'data-parking', s.parking);
        mark('#me-fast', 'data-fast', s.fast);
        mark('.me-small', 'data-km', s.km);
    }

    function fill() {
        $('me-car').innerHTML = cars.map(function (c) {
            return '<option value="' + esc(c.navn) + '">' + esc(c.navn) + ' (' + dec(c.kwh) + ' kWh/100 km)</option>';
        }).join('') + '<option value="">Anden bil – skriv forbruget selv</option>';
        $('me-op').innerHTML = ops.map(function (o) { return '<option value="' + esc(o.id) + '">' + esc(o.navn) + '</option>'; }).join('');
        $('me-car').value = s.car;
        if ($('me-car').value !== s.car) { s.car = ''; $('me-car').value = ''; }
        $('me-op').value = s.op;
        $('me-home').value = s.home;
        $('me-assoc').value = s.assoc;
        $('me-km').value = s.km;
        $('me-kwh').value = s.kwh;
        $('me-hybrid').checked = !!s.hybrid;
        $('me-work').value = s.work;
        $('me-workkr').value = s.workKr;
        opHelp();
    }

    function opHelp() {
        var o = ops.find(function (x) { return x.id === s.op; });
        $('me-assoc-help').textContent = o ? 'Typisk ' + dec(o.kr) + ' kr. – ' + o.note + '. Skriv jeres egen pris, hvis du kender den.' : '';
    }

    function read() {
        s.home = num('me-home', s.home);
        s.assoc = num('me-assoc', s.assoc);
        s.km = Math.round(num('me-km', s.km));
        s.car = $('me-car').value;
        var c = cars.find(function (x) { return x.navn === s.car; });
        if (c) { s.kwh = c.kwh; $('me-kwh').value = c.kwh; } else s.kwh = num('me-kwh', s.kwh);
        s.hybrid = $('me-hybrid').checked;
        s.work = Math.round(num('me-work', 0));
        s.workKr = num('me-workkr', 0);
    }

    function changed() { read(); save(); showRows(); clearTimeout(timer); timer = setTimeout(compare, 250); }

    function compare() {
        var my = ++seq;
        fetch('/api/sammenlign', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                kmPerYear: s.km, kwhPer100Km: s.kwh, fastSharePct: s.fast, plugInHybrid: s.hybrid, parking: s.parking,
                homeKrPerKwh: s.home || 0, foreningOperator: s.op, foreningKrPerKwh: s.assoc || 0,
                workSharePct: s.work, workKrPerKwh: s.workKr,
            }),
        }).then(function (r) { return r.ok ? r.json() : Promise.reject(); })
            .then(function (d) { if (my === seq) show(d); })
            .catch(function () { if (my === seq) $('me-best').textContent = 'Kunne ikke regne lige nu – prøv igen om lidt.'; });
    }

    function show(d) {
        var b = d.bedst;
        if (!b) {
            $('me-best').textContent = 'Intet abonnement passer';
            $('me-best-kr').innerHTML = '&nbsp;';
            $('me-best-sub').textContent = 'Uden en ladeboks hjemme skal du vælge et abonnement med ladeboks – eller lade ude.';
        } else {
            $('me-best').textContent = b.titel;
            $('me-best-kr').textContent = kr(b.foersteAar) + ' det første år';
            var sub = 'Ca. ' + kr(b.prMd) + ' om måneden for ' + d.km.toLocaleString('da-DK') + ' km (' + d.kwhAar.toLocaleString('da-DK') + ' kWh).';
            if (b.engang > 0) sub += ' Heraf ' + kr(b.engang) + ' én gang til installation.';
            if (d.spares > 0 && b.id !== 'ingen') sub += ' Du sparer ' + kr(d.spares) + ' i forhold til at lade uden abonnement.';
            if (b.tjekPris) sub += ' Prisen skal tjekkes hos ' + b.selskab + ', før du skifter.';
            $('me-best-sub').textContent = sub;
        }
        $('me-bands').textContent = bands(d.baand, d.km);

        $('me-list').innerHTML = d.muligheder.map(function (o, i) {
            var badges = (o.tjekPris ? '<span class="me-badge">Pris skal tjekkes</span>' : '') +
                (o.giverBoks ? '<span class="me-badge me-badge-soft">Med ladeboks</span>' : '');
            var price = o.problem ? '<span class="me-no">Kan ikke: ' + esc(o.problem) + '</span>'
                : '<b>' + kr(o.foersteAar) + '</b><span class="me-sub">' + kr(o.prMd) + '/md · ' + dec(o.kr100km) + ' kr./100 km</span>';
            var lines = o.linjer.map(function (l) {
                return '<tr><td>' + esc(l.sted) + '</td><td>' + l.kwh.toLocaleString('da-DK') + ' kWh</td><td>' + dec(l.krKwh) + '</td><td>' + kr(l.kr) + '</td><td>' + esc(l.via) + '</td></tr>';
            }).join('');
            var src = o.kilde ? '<p class="k-help">Kilde: <a href="' + esc(o.kilde) + '" target="_blank" rel="noopener">' + esc(new URL(o.kilde).hostname) + '</a>, tjekket ' + new Date(o.tjekket).toLocaleDateString('da-DK') + '</p>' : '';
            return '<li class="' + (o.problem ? 'me-off' : '') + '"><details><summary>' +
                '<span class="me-rank">' + (o.problem ? '–' : (i + 1)) + '</span>' +
                '<span class="me-name">' + esc(o.titel) + badges + '<span class="me-sub">' + esc(o.slags) + '</span></span>' +
                '<span class="me-price">' + price + '</span></summary>' +
                '<div class="me-detail"><p>' + esc(o.note) + '</p>' +
                '<p>Fast pris: ' + kr(o.gebyrAar) + ' om året' + (o.engang > 0 ? ' · Installation/boks: ' + kr(o.engang) + ' én gang' : '') + ' · I snit ' + dec(o.krKwh) + ' kr. pr. kWh</p>' +
                '<div class="me-table-wrap"><table class="me-table"><thead><tr><th>Sted</th><th>Om året</th><th>kr./kWh</th><th>Pris</th><th>Betalt via</th></tr></thead><tbody>' + lines + '</tbody></table></div>' +
                src + '</div></details></li>';
        }).join('');
    }

    function bands(list, km) {
        if (!list || list.length < 2) return list && list.length === 1 ? list[0].titel + ' er billigst, uanset hvor meget du kører (2.000–60.000 km).' : '';
        var t = list.map(function (b) { return b.titel + ' fra ' + b.fra.toLocaleString('da-DK') + ' km'; });
        return 'Billigst afhænger af km: ' + t.join(', ') + '.';
    }

    document.addEventListener('click', function (e) {
        var p = e.target.closest('[data-parking]'), f = e.target.closest('[data-fast]'), k = e.target.closest('[data-km]');
        if (p) { s.parking = p.getAttribute('data-parking'); save(); showRows(); compare(); }
        if (f) { s.fast = parseInt(f.getAttribute('data-fast'), 10); save(); showRows(); compare(); }
        if (k) { $('me-km').value = k.getAttribute('data-km'); changed(); }
    });
    ['me-home', 'me-assoc', 'me-km', 'me-kwh', 'me-work', 'me-workkr'].forEach(function (id) { $(id).addEventListener('input', changed); });
    $('me-car').addEventListener('change', changed);
    $('me-hybrid').addEventListener('change', changed);
    $('me-op').addEventListener('change', function () {
        s.op = $('me-op').value;
        var o = ops.find(function (x) { return x.id === s.op; });
        if (o) { s.assoc = o.kr; $('me-assoc').value = o.kr; }
        opHelp(); changed();
    });

    fetch('/api/start').then(function (r) { return r.json(); }).then(function (d) {
        cars = d.biler; ops = d.foreninger;
        if (s.home == null) s.home = d.hjemKr;
        $('me-home-help').textContent = d.nat
            ? 'Nattens pris (kl. 0-6) ' + new Date(d.nat.dato).toLocaleDateString('da-DK') + ' i ' + d.nat.omraade + ': ' + dec(d.nat.kr) + ' kr. alt inkl. – fra ElPriser. Har du fast pris, så skriv din egen.'
            : 'Skøn: ' + dec(d.hjemKr) + ' kr. om natten. Skriv din egen pris, hvis du kender den.';
        fill(); showRows(); compare();
    }).catch(function () { $('me-best').textContent = 'Siden kunne ikke starte – prøv igen om lidt.'; });
})();

// Lys/Mørk in the header - same button and memory pattern as ElPriser and Temperatur.
(function () {
    function sync() {
        var current = document.documentElement.getAttribute('data-theme') || 'light';
        var btn = document.getElementById('themeToggleBtn');
        if (btn) btn.textContent = current === 'light' ? 'Mørk' : 'Lys';
        var meta = document.querySelector('meta[name=theme-color]');
        if (meta) meta.setAttribute('content', current === 'light' ? '#f5f5f7' : '#0f1117');
    }
    document.addEventListener('click', function (e) {
        if (!e.target.closest || !e.target.closest('#themeToggleBtn')) return;
        var next = (document.documentElement.getAttribute('data-theme') || 'light') === 'light' ? 'dark' : 'light';
        document.documentElement.setAttribute('data-theme', next);
        try { localStorage.setItem('minelbil_theme', next); } catch (err) { }
        sync();
    });
    sync();
})();
