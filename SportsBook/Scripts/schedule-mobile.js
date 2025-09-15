// sync slot width = header cell width
(function syncSlotWidth() {
    var first = document.querySelector('.schedule-grid thead th.time-label');
    if (!first) return;
    var w = Math.ceil(first.getBoundingClientRect().width);
    if (w > 0) document.documentElement.style.setProperty('--slot-min', w + 'px');
})();
window.addEventListener('resize', function () {
    clearTimeout(window.__slotSync);
    window.__slotSync = setTimeout(function () {
        var first = document.querySelector('.schedule-grid thead th.time-label');
        if (!first) return;
        var w = Math.ceil(first.getBoundingClientRect().width);
        if (w > 0) document.documentElement.style.setProperty('--slot-min', w + 'px');
    }, 120);
});
(function () {
    var root = document.documentElement;
    var base = parseInt(getComputedStyle(root).getPropertyValue('--slot-min')) || 112;
    var cur = base;

    function apply(w) {
        cur = Math.max(72, Math.min(180, w));
        root.style.setProperty('--slot-min', cur + 'px');
        var pct = Math.round(cur / base * 100);
        var el = document.getElementById('zoomPct'); if (el) el.textContent = pct + '%';
    }

    var zi = document.getElementById('zoomIn'), zo = document.getElementById('zoomOut');
    if (zi) zi.addEventListener('click', function () { apply(cur + 8); });
    if (zo) zo.addEventListener('click', function () { apply(cur - 8); });

    // pinch-to-zoom
    var wrap = document.querySelector('.schedule-scroll');
    var pinchStart = null;
    function dist(touches) {
        var dx = touches[0].pageX - touches[1].pageX;
        var dy = touches[0].pageY - touches[1].pageY;
        return Math.hypot(dx, dy);
    }
    if (wrap) {
        wrap.addEventListener('touchstart', function (e) {
            if (e.touches.length === 2) { pinchStart = { d: dist(e.touches), w: cur }; }
        }, { passive: true });
        wrap.addEventListener('touchmove', function (e) {
            if (e.touches.length === 2 && pinchStart) {
                var ratio = dist(e.touches) / pinchStart.d;
                apply(pinchStart.w * ratio);
                e.preventDefault(); // กันหน้าเลื่อนระหว่าง pinch
            }
        }, { passive: false });
        wrap.addEventListener('touchend', function () { pinchStart = null; }, { passive: true });
    }
})();
