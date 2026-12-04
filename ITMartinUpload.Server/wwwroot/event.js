// Event page ("Til Claude", bogshoppen photo shortcut ...): "Tag billede" without the Blazor circuit.
// User 2026-12-04: "upload is slow ... when I open it I have to refresh".
// 1) The photo goes as one plain HTTP POST (fast; works even if the circuit died while the phone slept).
// 2) Back on the page after a pause -> reload, so the feed and buttons are fresh. Never while the
//    camera is open or a photo is being sent (iOS hides the page while the camera is up).
(function () {
    if (!/^\/event\//.test(location.pathname)) return;

    var picking = false, sending = false, hiddenAt = 0;

    function slug() { return decodeURIComponent(location.pathname.split('/')[2] || ''); }
    function token() { return new URLSearchParams(location.search).get('token') || ''; }

    function setLabel(text, busy) {
        var l = document.getElementById('ev-cam-label');
        if (!l) return;
        if (!l.dataset.orig) l.dataset.orig = l.innerHTML;
        if (text === null) { l.innerHTML = l.dataset.orig; l.classList.remove('busy'); return; }
        l.textContent = text;
        l.classList.toggle('busy', !!busy);
    }

    function send(file, n) {
        return new Promise(function (resolve) {
            var by = localStorage.getItem('event-name') || '';
            var url = '/api/event/' + encodeURIComponent(slug()) + '/photo?token=' + encodeURIComponent(token()) +
                '&by=' + encodeURIComponent(by) + '&n=' + n;
            var fd = new FormData();
            fd.append('file', file, file.name || ('foto-' + n + '.jpg'));
            var x = new XMLHttpRequest();
            x.open('POST', url);
            x.upload.onprogress = function (e) {
                if (e.lengthComputable) setLabel('Sender… ' + Math.round(e.loaded * 100 / e.total) + ' %', true);
            };
            x.onload = function () { resolve(x.status >= 200 && x.status < 300); };
            x.onerror = function () { resolve(false); };
            x.send(fd);
        });
    }

    document.addEventListener('click', function (e) {
        if (e.target.closest && e.target.closest('label[for="ev-cam"], label[for="ev-lib"]')) picking = true;
    }, true);

    document.addEventListener('change', async function (e) {
        if (e.target.id !== 'ev-lib') picking = false;
        if (e.target.id !== 'ev-cam') return;
        var input = e.target, files = Array.from(input.files || []);
        if (files.length === 0) return;
        sending = true;
        var ok = true;
        for (var i = 0; i < files.length; i++) ok = (await send(files[i], i + 1)) && ok;
        input.value = '';
        sending = false;
        setLabel(ok ? 'Gemt' : 'Kunne ikke sende – prøv igen', false);
        setTimeout(function () { setLabel(null); }, ok ? 1500 : 4000);
        // The feed refreshes itself every 8 s.
    }, true);

    document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'hidden') { hiddenAt = Date.now(); return; }
        // Picking: iOS gives no event when the camera is cancelled, so give up on it after 5 minutes.
        if (picking && Date.now() - hiddenAt < 300000) return;
        picking = false;
        if (!sending && hiddenAt && Date.now() - hiddenAt > 30000) location.reload();
    });

    // iOS home-screen apps come back from the back/forward cache with a dead connection.
    window.addEventListener('pageshow', function (e) { if (e.persisted) location.reload(); });
})();
