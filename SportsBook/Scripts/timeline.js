(function () {
    var table = document.getElementById('timelineTable');
    if (!table) return;

    var dragging = false;
    var startTd = null;

    function isFree(td) {
        return td && td.classList.contains('timeslot') && td.classList.contains('free');
    }

    function clearMark(row) {
        var scope = row || table;
        scope.querySelectorAll('td.timeslot.free.selecting, td.timeslot.free.selected')
            .forEach(function (td) {
                td.classList.remove('selecting');
                td.classList.remove('selected');
            });
    }

    function markRange(row, a, b, cls) {
        var tds = Array.from(row.querySelectorAll('td.timeslot.free'));
        var i = tds.indexOf(a), j = tds.indexOf(b);
        if (i < 0 || j < 0) return;
        var from = Math.min(i, j), to = Math.max(i, j);
        for (var k = from; k <= to; k++) {
            tds[k].classList.add(cls);
        }
    }

    function notifySelection(row, a, b) {
        var slot = parseInt(table.dataset.slot || '30', 10);
        var courtId = row.getAttribute('data-court-id') || '';
        var tds = Array.from(row.querySelectorAll('td.timeslot.free'));
        var i = tds.indexOf(a), j = tds.indexOf(b);
        if (i < 0 || j < 0) return;

        var first = tds[Math.min(i, j)];
        var last = tds[Math.max(i, j)];
        var start = first.getAttribute('data-time');
        var endBase = last.getAttribute('data-time');

        // addMinutes(HH:mm, slot)
        var p = endBase.split(':'), h = +p[0], m = +p[1] + slot;
        var d = new Date(2000, 1, 1, h, m, 0, 0);
        var end = String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0');

        // แจ้งกลับไปให้ Index.cshtml
        if (typeof window.onSlotSelected === 'function') {
            window.onSlotSelected({ courtId: courtId, start: start, end: end });
        }
    }

    table.addEventListener('mousedown', function (e) {
        var td = e.target.closest('td');
        if (!isFree(td)) return;
        dragging = true;
        startTd = td;
        clearMark(td.parentElement);
        td.classList.add('selecting');
        e.preventDefault();
    });

    table.addEventListener('mousemove', function (e) {
        if (!dragging || !startTd) return;
        var td = e.target.closest('td');
        if (!isFree(td)) return;
        var row = startTd.parentElement;
        clearMark(row);
        markRange(row, startTd, td, 'selecting');
    });

    // mouseup + touchend
    function endDrag(e) {
        if (!dragging || !startTd) return;
        var td = (e.changedTouches ? document.elementFromPoint(
            e.changedTouches[0].clientX, e.changedTouches[0].clientY) : e.target);
        td = td && td.closest ? td.closest('td') : null;
        if (!isFree(td)) td = startTd;

        var row = startTd.parentElement;
        // เปลี่ยน selecting -> selected
        var selecting = row.querySelectorAll('td.timeslot.free.selecting');
        selecting.forEach(function (el) {
            el.classList.remove('selecting');
            el.classList.add('selected');
        });

        notifySelection(row, startTd, td);
        dragging = false;
        startTd = null;
    }

    document.addEventListener('mouseup', endDrag);
    document.addEventListener('touchend', endDrag, { passive: true });

    // คลิกทีเดียวเลือกช่องเดียว
    table.addEventListener('click', function (e) {
        var td = e.target.closest('td');
        if (!isFree(td)) return;
        var row = td.parentElement;
        clearMark(row);
        td.classList.add('selected');
        notifySelection(row, td, td);
    });
})();
