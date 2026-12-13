// KWin script loaded by gwyf-coop.sh: tiles the game windows over the whole monitor
// (including panel areas), using the tag the mod puts in each window title:
//   "Gamble With Your Friends [GWYF P2/3 grid]"  ->  player 2 of 3, grid layout
const TAG = /\[GWYF P(\d)\/(\d) (\w+)\]/;
const busy = new Set();

function tile(area, slot, n, layout) {
    if (layout === "auto") layout = n === 2 ? "rows" : "grid";
    if (n <= 1) return { x: area.x, y: area.y, width: area.width, height: area.height };
    if (layout === "rows") {
        const h = Math.floor(area.height / n);
        return { x: area.x, y: area.y + slot * h, width: area.width, height: h };
    }
    if (layout === "columns") {
        const w = Math.floor(area.width / n);
        return { x: area.x + slot * w, y: area.y, width: w, height: area.height };
    }
    const hw = Math.floor(area.width / 2), hh = Math.floor(area.height / 2);
    return { x: area.x + (slot % 2) * hw, y: area.y + Math.floor(slot / 2) * hh, width: hw, height: hh };
}

function gameWindows() {
    return workspace.windowList().filter(w => TAG.test(w.caption || ""));
}

// All tiles go on the monitor that player 1's window is on.
function targetArea() {
    for (const w of gameWindows()) {
        const m = TAG.exec(w.caption);
        if (m[1] === "1" && w.output) return w.output.geometry;
    }
    return workspace.activeScreen ? workspace.activeScreen.geometry : null;
}

function apply(w) {
    const m = TAG.exec(w.caption || "");
    if (!m || busy.has(w)) return;
    const area = targetArea();
    if (!area) return;
    const t = tile(area, parseInt(m[1]) - 1, parseInt(m[2]), m[3]);
    const g = w.frameGeometry;
    if (g.x === t.x && g.y === t.y && g.width === t.width && g.height === t.height && w.noBorder) return;
    busy.add(w);
    try {
        w.noBorder = true;
        w.keepAbove = true;
        w.frameGeometry = t;
    } finally {
        busy.delete(w);
    }
}

function watch(w) {
    w.captionChanged.connect(() => applyAll());
    w.frameGeometryChanged.connect(() => apply(w));
    apply(w);
}

function applyAll() { gameWindows().forEach(apply); }

workspace.windowAdded.connect(watch);
workspace.windowList().forEach(watch);
