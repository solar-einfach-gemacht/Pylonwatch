namespace PylontechDeluxe
{
    /// <summary>Eigene Auswertungsseite mit Grafiken (Aufruf: /auswertung). Ohne externe Bibliotheken, läuft auch ohne Internet.</summary>
    public static class AnalysisPage
    {
        public const string Html = """
<!DOCTYPE html>
<html lang="de">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<title>PylonWatch Auswertung</title>
<style>
  :root { --bg:#f4f7f6; --card:#ffffff; --text:#2c3e50; --muted:#7f8c8d; --primary:#3498db; --ok:#2ecc71; --warn:#f1c40f; --bad:#e74c3c; --r:12px; }
  * { box-sizing: border-box; }
  body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background: var(--bg); color: var(--text); margin: 0; padding: 20px; }
  .wrap { max-width: 1200px; margin: 0 auto; }
  .top { display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:10px; margin-bottom:14px; }
  h1 { margin:0; font-size:26px; font-weight:800; }
  a.back { color: var(--primary); font-weight:700; text-decoration:none; }
  .tabs { display:flex; gap:6px; flex-wrap:wrap; margin-bottom:16px; }
  .tab { padding:8px 14px; border-radius:8px; border:1px solid #cfd8dc; background:#fff; cursor:pointer; font-weight:700; font-size:14px; }
  .tab.active { background: var(--primary); color:#fff; border-color: var(--primary); }
  .card { background: var(--card); border-radius: var(--r); padding: 18px; box-shadow: 0 4px 10px rgba(0,0,0,0.05); margin-bottom: 16px; }
  .card h2 { margin: 0 0 4px 0; font-size: 17px; }
  .muted { color: var(--muted); font-size: 13px; }
  .ctl { display:flex; gap:12px; align-items:center; flex-wrap:wrap; margin: 10px 0 14px 0; }
  select, input[type=date] { padding: 8px 10px; border-radius: 8px; border: 1px solid #bdc3c7; font-size: 14px; background:#fff; }
  .scroll { overflow-x: auto; }
  .legend { display:flex; flex-wrap:wrap; gap:6px 16px; font-size:12px; margin-top:8px; }
  .legend i { display:inline-block; width:14px; height:4px; margin-right:5px; vertical-align:middle; border-radius:2px; }
  .mtab { border-collapse: separate; border-spacing: 3px; font-size: 13px; }
  .mtab th { font-size: 11px; color: #7f8c8d; text-transform: uppercase; padding: 4px 8px; }
  .mtab td { padding: 5px 10px; text-align: center; border-radius: 4px; min-width: 38px; }
  .dtab { width:100%; border-collapse: collapse; font-size: 13px; }
  .dtab th { text-align:left; font-size: 11px; color: #7f8c8d; text-transform: uppercase; padding: 7px 8px; border-bottom: 2px solid #e2e8f0; white-space: nowrap; }
  .dtab td { padding: 7px 8px; border-bottom: 1px solid #eef2f5; vertical-align: top; }
  .dtab tr.click { cursor: pointer; }
  .dtab tr.click:hover { background: #f0f7ff; }
  .kpi-grid { display:grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 12px; margin: 12px 0 16px 0; }
  .kpi { background:#f8fafc; border:1px solid #e2e8f0; border-radius:10px; padding:12px 14px; }
  .kpi-l { font-size:11px; text-transform:uppercase; font-weight:700; color:var(--muted); }
  .kpi-v { font-size:22px; font-weight:800; color:var(--text); margin-top:4px; }
  .kpi-s { font-size:11.5px; color:var(--muted); margin-top:2px; }
  pre { background:#f1f5f9; padding:14px; border-radius:10px; overflow-x:auto; font-size:12.5px; line-height:1.45; }
  .pill { display:inline-block; padding:2px 8px; border-radius:6px; color:#fff; font-weight:700; font-size:12px; }
  .btn-link { display:inline-block; padding:7px 12px; border-radius:8px; border:1px solid var(--primary); color:var(--primary); font-weight:700; font-size:13px; text-decoration:none; background:#fff; cursor:pointer; }
  @media print { .tabs, .ctl, .top a { display:none; } body { background:#fff; padding:0; } .card { box-shadow:none; border:1px solid #ddd; } }
</style>
</head>
<body>
<div class="wrap">
  <div class="top"><h1>&#128202; Auswertung</h1><a class="back" href="/">&larr; zum Dashboard</a></div>
  <div class="tabs" id="tabs"></div>
  <div id="view"><div class="card muted">Lade...</div></div>
</div>

<script>
const TABS = [
  ['heat','&Uuml;bersicht'],
  ['trend','Verlauf'],
  ['cells','Akku-Detail'],
  ['charge','Ladeende'],
  ['balancing','Balancing'],
  ['drift','Drift-Studie'],
  ['soc','SOC-Streuung'],
  ['cerbo','Tagesverlauf (Cerbo)'],
  ['months','Monate'],
  ['reports','Berichte']
];
let cfg = { DeltaWarnMv: 30, DeltaAlarmMv: 80, ChargeEndRecommendV: 52.2, HighSocThreshold: 96 };
let sums = null;
let current = 'heat';

async function jget(u) { const r = await fetch(u); return await r.json(); }
function label(uid) { const g = Math.floor(uid / 100), i = uid % 100; return 'G' + g + '-' + i; }
function color(i, n) { return 'hsl(' + Math.round(360 * i / Math.max(1, n)) + ',65%,45%)'; }
function median(a) { if(a.length === 0) return null; const s = a.slice().sort((x, y) => x - y), m = Math.floor(s.length / 2); return s.length % 2 ? s[m] : (s[m-1] + s[m]) / 2; }
function pad(n) { return (n < 10 ? '0' : '') + n; }
function fmtDay(ms) { const d = new Date(ms); return pad(d.getDate()) + '.' + pad(d.getMonth() + 1) + '.'; }
function fmtTime(ms) { const d = new Date(ms); return pad(d.getHours()) + ':' + pad(d.getMinutes()); }
function dayMs(s) { const p = s.split('-'); return new Date(+p[0], +p[1] - 1, +p[2]).getTime(); }
function timeMs(s) { const a = s.split(' '), d = a[0].split('-'), t = a[1].split(':'); return new Date(+d[0], +d[1] - 1, +d[2], +t[0], +t[1], +(t[2] || 0)).getTime(); }
function fmtMonth(ms) { const d = new Date(ms); return pad(d.getMonth() + 1) + '/' + String(d.getFullYear()).slice(2); }
function monthMs(m) { const p = m.split('-'); return new Date(+p[0], +p[1] - 1, 1).getTime(); }
function scoreColor(sc) { if(sc >= 85) return '#2ecc71'; if(sc >= 70) return '#f1c40f'; if(sc >= 50) return '#e67e22'; return '#e74c3c'; }
function dateStr(d) { return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()); }
function empty(t) { return '<div class="muted" style="padding:14px 0;">' + t + '</div>'; }

// ---------------------------------------------------------------------------
// Liniendiagramm als SVG
// ---------------------------------------------------------------------------
function lineChart(o) {
  const W = 900, H = o.height || 240, pl = 52, pr = 12, pt = 10, pb = 26;
  let xmin = Infinity, xmax = -Infinity, ymin = Infinity, ymax = -Infinity, any = false;
  o.series.forEach(s => s.points.forEach(p => {
    if(p[1] === null || p[1] === undefined || isNaN(p[1])) return;
    any = true;
    if(p[0] < xmin) xmin = p[0]; if(p[0] > xmax) xmax = p[0];
    if(p[1] < ymin) ymin = p[1]; if(p[1] > ymax) ymax = p[1];
  }));
  if(!any) return empty('Keine Daten im gew&auml;hlten Zeitraum.');
  (o.hlines || []).forEach(h => { if(h.y < ymin) ymin = h.y; if(h.y > ymax) ymax = h.y; });
  if(xmin === xmax) xmax = xmin + 1;
  if(o.yMin !== undefined) ymin = o.yMin; else { const pad2 = (ymax - ymin) * 0.08 || 1; ymin -= pad2; }
  if(o.yMax !== undefined) ymax = o.yMax; else { const pad2 = (ymax - ymin) * 0.08 || 1; ymax += pad2; }
  if(ymax <= ymin) ymax = ymin + 1;
  const x = v => pl + (v - xmin) / (xmax - xmin) * (W - pl - pr);
  const y = v => pt + (H - pt - pb) * (1 - (v - ymin) / (ymax - ymin));
  const fmtX = o.xKind === 'time' ? fmtTime : (o.xKind === 'month' ? fmtMonth : fmtDay);
  let svg = '<svg viewBox="0 0 ' + W + ' ' + H + '" style="width:100%;height:auto;min-width:560px;background:#f8fafc;border-radius:10px;border:1px solid #e2e8f0;">';
  for(let k = 0; k <= 4; k++) {
    const v = ymin + (ymax - ymin) * k / 4;
    const dec = (ymax - ymin) < 5 ? 2 : ((ymax - ymin) < 50 ? 1 : 0);
    svg += '<line x1="' + pl + '" x2="' + (W - pr) + '" y1="' + y(v) + '" y2="' + y(v) + '" stroke="#e2e8f0"/><text x="' + (pl - 6) + '" y="' + (y(v) + 4) + '" font-size="11" text-anchor="end" fill="#7f8c8d">' + v.toFixed(dec) + '</text>';
  }
  let xticks = [];
  if(o.xKind === 'month') { const set = {}; o.series.forEach(s => s.points.forEach(p => { set[p[0]] = 1; })); xticks = Object.keys(set).map(Number).sort((a, b) => a - b); }
  else { for(let k = 0; k <= 5; k++) xticks.push(xmin + (xmax - xmin) * k / 5); }
  xticks.forEach(v => {
    svg += '<text x="' + x(v) + '" y="' + (H - 7) + '" font-size="11" text-anchor="middle" fill="#7f8c8d">' + fmtX(v) + '</text>';
  });
  (o.hlines || []).forEach(h => {
    svg += '<line x1="' + pl + '" x2="' + (W - pr) + '" y1="' + y(h.y) + '" y2="' + y(h.y) + '" stroke="' + h.color + '" stroke-dasharray="6 4" stroke-width="1.5"/><text x="' + (W - pr - 4) + '" y="' + (y(h.y) - 4) + '" font-size="11" text-anchor="end" fill="' + h.color + '">' + h.label + '</text>';
  });
  o.series.forEach(s => {
    let seg = [];
    const flush = () => {
      if(seg.length > 1) svg += '<polyline fill="none" stroke="' + s.color + '" stroke-width="2"' + (s.dash ? ' stroke-dasharray="' + s.dash + '"' : '') + ' points="' + seg.join(' ') + '"><title>' + s.name + '</title></polyline>';
      else if(seg.length === 1) { const c = seg[0].split(','); svg += '<circle cx="' + c[0] + '" cy="' + c[1] + '" r="3" fill="' + s.color + '"><title>' + s.name + '</title></circle>'; }
      seg = [];
    };
    s.points.forEach(p => { if(p[1] === null || p[1] === undefined || isNaN(p[1])) flush(); else seg.push(x(p[0]).toFixed(1) + ',' + y(p[1]).toFixed(1)); });
    flush();
  });
  svg += '</svg>';
  let leg = '<div class="legend">';
  o.series.forEach(s => { leg += '<span><i style="background:' + s.color + '"></i>' + s.name + '</span>'; });
  leg += '</div>';
  return '<div class="scroll">' + svg + '</div>' + leg;
}

// ---------------------------------------------------------------------------
// Punktdiagramm als SVG (z. B. Zelldifferenz über SOC)
// ---------------------------------------------------------------------------
function scatterChart(o) {
  const W = 900, H = o.height || 260, pl = 52, pr = 16, pt = 12, pb = 30;
  let xmin = o.xMin !== undefined ? o.xMin : Infinity, xmax = o.xMax !== undefined ? o.xMax : -Infinity;
  let ymin = o.yMin !== undefined ? o.yMin : Infinity, ymax = o.yMax !== undefined ? o.yMax : -Infinity;
  let any = false;
  o.series.forEach(s => s.points.forEach(p => {
    any = true;
    if(o.xMin === undefined && p[0] < xmin) xmin = p[0];
    if(o.xMax === undefined && p[0] > xmax) xmax = p[0];
    if(o.yMin === undefined && p[1] < ymin) ymin = p[1];
    if(o.yMax === undefined && p[1] > ymax) ymax = p[1];
  }));
  if(!any) return empty('Keine Datenpunkte vorhanden.');
  if(xmax <= xmin) { xmin = Math.max(0, xmin - 5); xmax = Math.min(100, xmax + 5); }
  if(o.yMax === undefined) ymax = Math.max(15, Math.ceil(ymax / 5) * 5 + 5);
  const x = v => pl + (v - xmin) / (xmax - xmin) * (W - pl - pr);
  const y = v => pt + (H - pt - pb) * (1 - (v - ymin) / (ymax - ymin));
  let svg = '<svg viewBox="0 0 ' + W + ' ' + H + '" style="width:100%;height:auto;min-width:560px;background:#f8fafc;border-radius:10px;border:1px solid #e2e8f0;">';
  for(let k = 0; k <= 4; k++) {
    const v = ymin + (ymax - ymin) * k / 4;
    svg += '<line x1="' + pl + '" x2="' + (W - pr) + '" y1="' + y(v) + '" y2="' + y(v) + '" stroke="#e2e8f0"/><text x="' + (pl - 6) + '" y="' + (y(v) + 4) + '" font-size="11" text-anchor="end" fill="#7f8c8d">' + v.toFixed(0) + '</text>';
  }
  for(let k = 0; k <= 5; k++) {
    const v = xmin + (xmax - xmin) * k / 5;
    svg += '<line x1="' + x(v) + '" x2="' + x(v) + '" y1="' + pt + '" y2="' + (H - pb) + '" stroke="#eef2f5"/><text x="' + x(v) + '" y="' + (H - 8) + '" font-size="11" text-anchor="middle" fill="#7f8c8d">' + v.toFixed(0) + ' %</text>';
  }
  (o.hlines || []).forEach(h => {
    if(h.y >= ymin && h.y <= ymax)
      svg += '<line x1="' + pl + '" x2="' + (W - pr) + '" y1="' + y(h.y) + '" y2="' + y(h.y) + '" stroke="' + h.color + '" stroke-dasharray="6 4" stroke-width="1.5"/><text x="' + (W - pr - 4) + '" y="' + (y(h.y) - 4) + '" font-size="11" text-anchor="end" fill="' + h.color + '">' + h.label + '</text>';
  });
  o.series.forEach(s => {
    s.points.forEach(p => {
      svg += '<circle cx="' + x(p[0]).toFixed(1) + '" cy="' + y(p[1]).toFixed(1) + '" r="3.4" fill="' + s.color + '" fill-opacity="0.78"><title>' + (p[2] || (s.name + ': ' + p[0] + ' % / ' + p[1] + ' mV')) + '</title></circle>';
    });
  });
  svg += '</svg>';
  let leg = '<div class="legend">';
  o.series.forEach(s => { leg += '<span><i style="background:' + s.color + ';height:9px;width:9px;border-radius:50%"></i>' + s.name + ' (' + s.points.length + ')</span>'; });
  leg += '</div>';
  return '<div class="scroll">' + svg + '</div>' + leg;
}

function deltaColor(v) {
  if(v === null || v === undefined) return '#e5e9ec';
  const w = cfg.DeltaWarnMv, a = cfg.DeltaAlarmMv;
  if(v <= w * 0.5) return '#2ecc71';
  if(v <= w) return '#9bd97a';
  if(v <= (w + a) / 2) return '#f1c40f';
  if(v < a) return '#e67e22';
  return '#e74c3c';
}

// ---------------------------------------------------------------------------
// Ansicht 1: Heatmap Akkus x Tage
// ---------------------------------------------------------------------------
function heatmapHtml(data, days, metric) {
  const uids = [...new Set(data.map(s => s.Uid))].sort((a, b) => a - b);
  if(uids.length === 0) return empty('Noch keine Tagesdaten vorhanden. Sobald Messungen aufgezeichnet sind, erscheint hier die &Uuml;bersicht.');
  const today = new Date(); today.setHours(0, 0, 0, 0);
  const dates = [];
  for(let i = days - 1; i >= 0; i--) { const d = new Date(today); d.setDate(d.getDate() - i); dates.push(dateStr(d)); }
  const map = {};
  data.forEach(s => { map[s.Uid + '|' + s.Date] = s; });
  const cw = days > 60 ? 9 : (days > 30 ? 13 : 20), ch = 22, left = 54, top = 28;
  const W = left + dates.length * cw + 10, H = top + uids.length * ch + 10;
  let svg = '<svg width="' + W + '" height="' + H + '" style="font-family:inherit">';
  dates.forEach((d, i) => {
    if(i % (days > 60 ? 7 : (days > 30 ? 3 : 2)) === 0) svg += '<text x="' + (left + i * cw) + '" y="' + (top - 8) + '" font-size="10" fill="#7f8c8d">' + d.substring(8) + '.' + d.substring(5, 7) + '.</text>';
  });
  uids.forEach((u, r) => {
    svg += '<text x="' + (left - 6) + '" y="' + (top + r * ch + 15) + '" font-size="12" font-weight="700" text-anchor="end" fill="#2c3e50">' + label(u) + '</text>';
    dates.forEach((d, i) => {
      const s = map[u + '|' + d];
      let v = null, tip = d + ': keine Daten';
      if(s) {
        if(metric === 'median') { v = s.DeltaMedian; tip = d + ': Tages-Median ' + v + ' mV (alle Messungen)'; }
        else if(s.HighSocSamples > 0) {
          v = metric === 'max' ? s.DeltaHighSocMax : s.DeltaHighSocMedian;
          tip = d + ': ' + v + ' mV am Ladeende (' + s.HighSocSamples + ' Messungen)';
        } else tip = d + ': kein Ladeende erreicht';
      }
      svg += '<rect x="' + (left + i * cw) + '" y="' + (top + r * ch) + '" width="' + (cw - 1) + '" height="' + (ch - 2) + '" rx="2" fill="' + deltaColor(v) + '"><title>' + label(u) + ' ' + tip + '</title></rect>';
    });
  });
  svg += '</svg>';
  const w = cfg.DeltaWarnMv, a = cfg.DeltaAlarmMv;
  const leg = '<div class="legend">' +
    [['#2ecc71', 'bis ' + Math.round(w / 2) + ' mV'], ['#9bd97a', 'bis ' + w + ' mV (normal)'], ['#f1c40f', 'auff&auml;llig'], ['#e67e22', 'deutlich'], ['#e74c3c', 'ab ' + a + ' mV (Alarm)'], ['#e5e9ec', 'keine Daten / kein Ladeende']]
      .map(p => '<span><i style="background:' + p[0] + ';height:12px;width:12px"></i>' + p[1] + '</span>').join('') + '</div>';
  return '<div class="scroll">' + svg + '</div>' + leg;
}

function viewHeat() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>&Uuml;bersicht: Zelldifferenz je Akku und Tag</h2><div class="muted">Jedes K&auml;stchen ist ein Tag. Gr&uuml;n = Zellen eng beieinander. Grau = an diesem Tag wurde kein Ladeende (SOC &ge; ' + cfg.HighSocThreshold + ' %) erreicht.</div>' +
    '<div class="ctl"><label>Zeitraum <select id="hDays"><option value="14">14 Tage</option><option value="30" selected>30 Tage</option><option value="60">60 Tage</option><option value="90">90 Tage</option></select></label>' +
    '<label>Wert <select id="hMetric"><option value="median" selected>Ladeende (Median)</option><option value="max">Ladeende (Maximum)</option><option value="all">Alle Messungen (Median)</option></select></label></div>' +
    '<div id="hOut"></div></div>';
  const draw = () => {
    let m = document.getElementById('hMetric').value;
    document.getElementById('hOut').innerHTML = heatmapHtml(sums, parseInt(document.getElementById('hDays').value), m === 'all' ? 'median' : (m === 'max' ? 'max' : 'high'));
  };
  document.getElementById('hDays').onchange = draw; document.getElementById('hMetric').onchange = draw;
  draw();
}

// ---------------------------------------------------------------------------
// Ansicht 2: Verlauf
// ---------------------------------------------------------------------------
function trendHtml(data, uidSel) {
  const hl = [{ y: cfg.DeltaWarnMv, color: '#e67e22', label: 'normal bis ' + cfg.DeltaWarnMv + ' mV' }, { y: cfg.DeltaAlarmMv, color: '#e74c3c', label: 'Alarm ab ' + cfg.DeltaAlarmMv + ' mV' }];
  if(uidSel === 'all') {
    const uids = [...new Set(data.map(s => s.Uid))].sort((a, b) => a - b);
    const series = uids.map((u, i) => ({ name: label(u), color: color(i, uids.length), points: data.filter(s => s.Uid === u && s.HighSocSamples > 0).map(s => [dayMs(s.Date), s.DeltaHighSocMedian]) }));
    return lineChart({ series: series, xKind: 'day', yMin: 0, hlines: hl, height: 300 });
  }
  const u = parseInt(uidSel), rows = data.filter(s => s.Uid === u);
  return lineChart({ xKind: 'day', yMin: 0, hlines: hl, height: 300, series: [
    { name: 'Ladeende (Median)', color: '#3498db', points: rows.filter(s => s.HighSocSamples > 0).map(s => [dayMs(s.Date), s.DeltaHighSocMedian]) },
    { name: 'Ladeende (Maximum)', color: '#e74c3c', dash: '5 3', points: rows.filter(s => s.HighSocSamples > 0).map(s => [dayMs(s.Date), s.DeltaHighSocMax]) },
    { name: 'Alle Messungen (Median)', color: '#95a5a6', points: rows.map(s => [dayMs(s.Date), s.DeltaMedian]) }
  ] });
}

function uidOptions(data, withAll) {
  const uids = [...new Set(data.map(s => s.Uid))].sort((a, b) => a - b);
  return (withAll ? '<option value="all">Alle Akkus (Ladeende-Median)</option>' : '') + uids.map(u => '<option value="' + u + '">' + label(u) + '</option>').join('');
}

function viewTrend() {
  const v = document.getElementById('view');
  if(!sums.length) { v.innerHTML = '<div class="card">' + empty('Noch keine Daten.') + '</div>'; return; }
  v.innerHTML = '<div class="card"><h2>Verlauf der Zelldifferenz</h2><div class="muted">Die gestrichelten Linien zeigen deine Grenzwerte. Entscheidend ist, ob die Kurve &uuml;ber Wochen langsam ansteigt.</div>' +
    '<div class="ctl"><label>Akku <select id="tSel">' + uidOptions(sums, true) + '</select></label></div><div id="tOut"></div></div>';
  const draw = () => { document.getElementById('tOut').innerHTML = trendHtml(sums, document.getElementById('tSel').value); };
  document.getElementById('tSel').onchange = draw; draw();
}

// ---------------------------------------------------------------------------
// Ansicht 3: Akku-Detail (15 Zellen beim letzten Ladeende)
// ---------------------------------------------------------------------------
function cellsHtml(res) {
  if(!res || !res.Current) return empty('F&uuml;r diesen Akku gibt es noch keine Messung am Ladeende (SOC &ge; ' + cfg.HighSocThreshold + ' %).');
  const c = res.Current, e = res.Earlier;
  const W = 900, H = 280, pl = 52, pr = 12, pt = 14, pb = 40;
  const present = c.Cells.map((v, i) => [i, v]).filter(p => p[1] > 0);
  const mean = present.reduce((a, p) => a + p[1], 0) / present.length;
  const devs = c.Cells.map(v => v > 0 ? (v - mean) * 1000 : null);
  let emean = null, edevs = null;
  if(e) { const ep = e.Cells.filter(v => v > 0); emean = ep.reduce((a, v) => a + v, 0) / ep.length; edevs = e.Cells.map(v => v > 0 ? (v - emean) * 1000 : null); }
  let m = 10;
  devs.concat(edevs || []).forEach(d => { if(d !== null && Math.abs(d) > m) m = Math.abs(d); });
  m = Math.ceil(m / 10) * 10;
  const bw = (W - pl - pr) / 15, y = v => pt + (H - pt - pb) * (1 - (v + m) / (2 * m));
  const minV = Math.min.apply(null, present.map(p => p[1]));
  let svg = '<svg viewBox="0 0 ' + W + ' ' + H + '" style="width:100%;height:auto;min-width:600px;background:#f8fafc;border-radius:10px;border:1px solid #e2e8f0;">';
  for(let k = -2; k <= 2; k++) { const v = m * k / 2; svg += '<line x1="' + pl + '" x2="' + (W - pr) + '" y1="' + y(v) + '" y2="' + y(v) + '" stroke="' + (k === 0 ? '#95a5a6' : '#e2e8f0') + '"/><text x="' + (pl - 6) + '" y="' + (y(v) + 4) + '" font-size="11" text-anchor="end" fill="#7f8c8d">' + (v > 0 ? '+' : '') + v.toFixed(0) + '</text>'; }
  devs.forEach((d, i) => {
    const x0 = pl + i * bw + bw * 0.18, w = bw * 0.64;
    if(d !== null) {
      const diff = (c.Cells[i] - minV) * 1000, col = diff >= 30 ? '#e74c3c' : (diff >= 15 ? '#f1c40f' : '#2ecc71');
      const yy = y(Math.max(d, 0)), hh = Math.abs(y(d) - y(0));
      svg += '<rect x="' + x0 + '" y="' + yy + '" width="' + w + '" height="' + Math.max(hh, 1) + '" fill="' + col + '" rx="2"><title>Zelle ' + (i + 1) + ': ' + c.Cells[i].toFixed(3) + ' V (' + (d > 0 ? '+' : '') + d.toFixed(1) + ' mV zum Mittel)</title></rect>';
      svg += '<text x="' + (x0 + w / 2) + '" y="' + (H - 22) + '" font-size="10.5" text-anchor="middle" fill="#2c3e50">' + c.Cells[i].toFixed(3) + '</text>';
    }
    if(edevs && edevs[i] !== null) svg += '<line x1="' + x0 + '" x2="' + (x0 + w) + '" y1="' + y(edevs[i]) + '" y2="' + y(edevs[i]) + '" stroke="#34495e" stroke-width="2.5"><title>Zelle ' + (i + 1) + ' am ' + e.Time + ': ' + (edevs[i] > 0 ? '+' : '') + edevs[i].toFixed(1) + ' mV</title></line>';
    svg += '<text x="' + (x0 + w / 2) + '" y="' + (H - 8) + '" font-size="11" font-weight="700" text-anchor="middle" fill="#7f8c8d">Z' + (i + 1) + '</text>';
  });
  svg += '</svg>';
  let info = '<div class="muted" style="margin-top:8px;">Messung vom <b>' + c.Time + '</b> bei ' + c.Soc + ' % SOC, Zelldifferenz ' + c.Delta + ' mV. Balken = Abweichung vom Mittelwert in mV.';
  if(e) info += ' Der schwarze Strich zeigt dieselbe Zelle am <b>' + e.Time + '</b> (' + e.Delta + ' mV Differenz).';
  else info += ' F&uuml;r einen Vergleich mit einer &auml;lteren Messung (mind. 25 Tage) fehlen noch Daten.';
  return '<div class="scroll">' + svg + '</div>' + info + '</div>';
}

function viewCells() {
  const v = document.getElementById('view');
  if(!sums.length) { v.innerHTML = '<div class="card">' + empty('Noch keine Daten.') + '</div>'; return; }
  v.innerHTML = '<div class="card"><h2>Akku-Detail: Zellen beim Ladeende</h2><div class="muted">Zeigt, welche Zellen vom Mittelwert abweichen. Dauerhaft zu hohe und zu tiefe Zellen sind gleich wichtig.</div>' +
    '<div class="ctl"><label>Akku <select id="cSel">' + uidOptions(sums, false) + '</select></label></div><div id="cOut">' + empty('Lade...') + '</div></div>';
  const draw = async () => {
    document.getElementById('cOut').innerHTML = empty('Lade...');
    try { document.getElementById('cOut').innerHTML = cellsHtml(await jget('/api/cells?uid=' + document.getElementById('cSel').value)); }
    catch(e) { document.getElementById('cOut').innerHTML = empty('Konnte nicht geladen werden.'); }
  };
  document.getElementById('cSel').onchange = draw; draw();
}

// ---------------------------------------------------------------------------
// Ansicht 4: Ladeende (Spannung und Tage ohne Vollladung)
// ---------------------------------------------------------------------------
function chargeHtml(data) {
  if(!data.length) return empty('Noch keine Daten.');
  const byDate = {};
  data.forEach(s => { (byDate[s.Date] = byDate[s.Date] || []).push(s); });
  const dates = Object.keys(byDate).sort();
  const vpts = dates.map(d => { const vs = byDate[d].filter(s => s.VoltHighSocMax > 0).map(s => s.VoltHighSocMax); return [dayMs(d), vs.length ? median(vs) : null]; });
  const chart = lineChart({ xKind: 'day', height: 240, series: [{ name: 'H&ouml;chste Packspannung am Ladeende', color: '#3498db', points: vpts }],
    hlines: [{ y: cfg.ChargeEndRecommendV, color: '#27ae60', label: 'deine Empfehlung ' + cfg.ChargeEndRecommendV + ' V' }] });
  const cw = Math.max(6, Math.min(22, Math.floor(860 / dates.length))), W = 40 + dates.length * cw;
  let strip = '<svg width="' + W + '" height="46" style="font-family:inherit">';
  let since = 0, maxGap = 0;
  dates.forEach((d, i) => {
    const hi = byDate[d].some(s => s.HighSocSamples > 0);
    since = hi ? 0 : since + 1; if(since > maxGap) maxGap = since;
    strip += '<rect x="' + (20 + i * cw) + '" y="6" width="' + (cw - 1) + '" height="22" rx="2" fill="' + (hi ? '#2ecc71' : '#d5dbdf') + '"><title>' + d + (hi ? ': Ladeende erreicht' : ': kein Ladeende') + '</title></rect>';
    if(i % Math.ceil(dates.length / 8) === 0) strip += '<text x="' + (20 + i * cw) + '" y="42" font-size="10" fill="#7f8c8d">' + d.substring(8) + '.' + d.substring(5, 7) + '.</text>';
  });
  strip += '</svg>';
  return '<div class="card" style="box-shadow:none;padding:0;margin:0 0 18px 0;"><h2>Ladeende-Spannung je Tag</h2><div class="muted">Gestrichelt: deine Praxisempfehlung zur Schonung der Zellen. Reine Information, ohne Einfluss auf die Bewertung.</div>' + chart + '</div>' +
    '<h2>Tage mit und ohne Ladeende</h2><div class="muted">Gr&uuml;n = mindestens ein Akku hat SOC &ge; ' + cfg.HighSocThreshold + ' % erreicht (Balancing m&ouml;glich). Grau = nicht. L&auml;ngste Pause im Zeitraum: <b>' + maxGap + ' Tage</b>.</div><div class="scroll">' + strip + '</div>';
}

function viewCharge() {
  document.getElementById('view').innerHTML = '<div class="card">' + chargeHtml(sums) + '</div>';
}

// ---------------------------------------------------------------------------
// Ansicht 5: Balancing-Analyse (BAL-Flag + BMS-Temperaturanstieg)
// ---------------------------------------------------------------------------
function viewBalancing() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>Balancing-Analyse (BAL-Flag &amp; BMS-Temperatur)</h2>' +
    '<div class="muted">Wertet das echte <b>BAL</b>-Flag jeder Zelle am Ladeende aus. Zeigt exakt, bei welcher Gesamt- und Zellspannung das Balancing startet, wie lange es l&auml;uft, wie stark die Zelldifferenz sinkt und wie sich die BMS-Temperatur durch die Balancer-Widerst&auml;nde erw&auml;rmt.</div>' +
    '<div class="ctl"><label>Zeitraum <select id="bDays"><option value="7">7 Tage</option><option value="14" selected>14 Tage</option><option value="30">30 Tage</option><option value="60">60 Tage</option></select></label></div>' +
    '<div id="bOut">' + empty('Lade...') + '</div></div>' +
    '<div class="card" id="bDetailCard" style="display:none;"><h2 id="bDetailTitle">Detailverlauf</h2><div id="bDetailOut"></div></div>';

  const loadDetail = async (day, uid) => {
    const card = document.getElementById('bDetailCard');
    const out = document.getElementById('bDetailOut');
    document.getElementById('bDetailTitle').innerHTML = 'Balancing-Verlauf: ' + label(uid) + ' am ' + day;
    card.style.display = 'block';
    out.innerHTML = empty('Lade Tagesverlauf...');
    card.scrollIntoView({ behavior: 'smooth', block: 'start' });
    try {
      const res = await jget('/api/balancingdetail?date=' + day + '&uid=' + uid);
      const R = res.Rows || [];
      if(!R.length) { out.innerHTML = empty('Keine Einzelmessungen gefunden.'); return; }
      let h = '<div class="muted" style="margin-bottom:10px;">Steigt die BMS-Temperatur bei niedrigem Ladestrom genau dann an, wenn aktive Balancer-Zellen (&gt; 0) gemeldet werden, sieht man direkt die Verlustw&auml;rme der Balancer-Widerst&auml;nde.</div>';
      h += '<h2 style="margin-top:8px;">Zelldifferenz (mV) &amp; aktive Balancer-Zellen</h2>';
      h += lineChart({ xKind: 'time', yMin: 0, height: 220, series: [
        { name: 'Zelldifferenz (mV)', color: '#e74c3c', points: R.map(r => [timeMs(r.T), r.Delta]) },
        { name: 'Aktive BAL-Zellen (x5)', color: '#8e44ad', dash: '4 3', points: R.map(r => [timeMs(r.T), r.BalCnt * 5]) }
      ] });
      h += '<h2 style="margin-top:16px;">BMS-Temperatur vs. Zelltemperatur (&deg;C)</h2>';
      h += lineChart({ xKind: 'time', height: 210, series: [
        { name: 'BMS-Temperatur (&deg;C)', color: '#e67e22', points: R.map(r => [timeMs(r.T), r.BmsT]) },
        { name: 'Max. Zelltemperatur (&deg;C)', color: '#3498db', points: R.map(r => [timeMs(r.T), r.CellT]) }
      ] });
      h += '<h2 style="margin-top:16px;">Gesamtspannung (V) &amp; h&ouml;chste Zelle</h2>';
      h += lineChart({ xKind: 'time', height: 210, series: [
        { name: 'Packspannung (V)', color: '#27ae60', points: R.map(r => [timeMs(r.T), r.V]) }
      ], hlines: [{ y: 51.8, color: '#95a5a6', label: '51,8 V' }, { y: cfg.ChargeEndRecommendV, color: '#27ae60', label: cfg.ChargeEndRecommendV + ' V' }] });
      out.innerHTML = h;
    } catch(e) { out.innerHTML = empty('Detailverlauf konnte nicht geladen werden.'); }
  };

  const draw = async () => {
    document.getElementById('bOut').innerHTML = empty('Lade...');
    document.getElementById('bDetailCard').style.display = 'none';
    try {
      const d = await jget('/api/balancing?days=' + document.getElementById('bDays').value);
      if(!d.HasBalInfo) {
        document.getElementById('bOut').innerHTML = empty('Noch keine Messdaten mit BAL-Spalte vorhanden. Ab dieser Version zeichnet PylonWatch das BAL-Flag jeder Zelle automatisch in den Rohdaten mit auf &ndash; nach dem n&auml;chsten Ladeende erscheinen hier die Balancing-Phasen.');
        return;
      }
      if(!d.Sessions || !d.Sessions.length) {
        document.getElementById('bOut').innerHTML = empty('Im gew&auml;hlten Zeitraum wurde kein aktives Balancing (BAL = Y) beobachtet.');
        return;
      }
      let kpi = '<div class="kpi-grid">' +
        '<div class="kpi"><div class="kpi-l">Erfasste Phasen</div><div class="kpi-v">' + d.Count + '</div><div class="kpi-s">im gew&auml;hlten Zeitraum</div></div>' +
        '<div class="kpi"><div class="kpi-l">Tiefste Startspannung</div><div class="kpi-v" style="color:#27ae60">' + (d.MinStartVoltage !== null ? d.MinStartVoltage.toFixed(2) + ' V' : '&ndash;') + '</div><div class="kpi-s">beweist Balancing-Start unter 52 V</div></div>' +
        '<div class="kpi"><div class="kpi-l">&Oslash; Balancing-Dauer</div><div class="kpi-v">' + (d.AvgDurationMin !== null ? d.AvgDurationMin + ' Min' : '&ndash;') + '</div><div class="kpi-s">pro erfasster Phase</div></div>' +
        '<div class="kpi"><div class="kpi-l">Max. BMS-Erw&auml;rmung</div><div class="kpi-v" style="color:#e67e22">' + (d.MaxBmsRise !== null ? '+' + d.MaxBmsRise.toFixed(1) + ' &deg;C' : '&ndash;') + '</div><div class="kpi-s">durch Balancer-Widerst&auml;nde</div></div>' +
        '</div>';

      let tbl = '<div class="muted" style="margin-bottom:8px;">Klick auf eine Zeile zeigt den Verlauf von Spannung, Zelldifferenz und BMS-Temperatur f&uuml;r diesen Tag.</div>';
      tbl += '<div class="scroll"><table class="dtab"><tr><th>Datum / Zeit</th><th>Akku</th><th>Start-Spannung</th><th>Start Max-Zelle</th><th>SOC / Strom</th><th>Dauer</th><th>&Delta;U Start &rarr; Ende</th><th>BMS-Temp (&Delta;T)</th><th>Status</th><th>Aktive Zellen</th></tr>';
      d.Sessions.forEach((s, idx) => {
        const diffDelta = s.EndDeltaMv - s.StartDeltaMv;
        const dCol = diffDelta < 0 ? '#27ae60' : (diffDelta > 0 ? '#e67e22' : '#7f8c8d');
        const stCol = s.EndState.indexOf('beendet') === 0 ? '#2ecc71' : (s.EndState.indexOf('abgebrochen') === 0 ? '#e67e22' : '#95a5a6');
        tbl += '<tr class="click" data-day="' + s.Date + '" data-uid="' + s.Uid + '">' +
          '<td><b>' + s.Date + '</b><br><span class="muted">' + s.StartTime + ' &ndash; ' + s.EndTime + '</span></td>' +
          '<td><b>' + label(s.Uid) + '</b></td>' +
          '<td><b>' + s.StartVoltage.toFixed(2) + ' V</b><br><span class="muted">Max ' + s.MaxVoltage.toFixed(2) + ' V</span></td>' +
          '<td><b>' + s.StartMaxCell.toFixed(3) + ' V</b><br><span class="muted">Min ' + s.StartMinCell.toFixed(3) + ' V</span></td>' +
          '<td>' + s.StartSoc + ' %<br><span class="muted">' + s.StartCurrent.toFixed(1) + ' A</span></td>' +
          '<td>' + (s.DurationMin > 0 ? s.DurationMin + ' Min' : '&lt; 5 Min') + '<br><span class="muted">' + s.Samples + ' Messg.</span></td>' +
          '<td><b>' + s.StartDeltaMv + ' &rarr; ' + s.EndDeltaMv + ' mV</b><br><span style="color:' + dCol + ';font-size:11.5px;font-weight:700">' + (diffDelta > 0 ? '+' : '') + diffDelta + ' mV</span></td>' +
          '<td>' + s.BmsTempStart.toFixed(1) + ' &rarr; ' + s.BmsTempMax.toFixed(1) + ' &deg;C<br><span class="muted">+' + s.BmsTempRise.toFixed(1) + ' &deg;C (Zelle +' + s.CellTempRise.toFixed(1) + ')</span></td>' +
          '<td><span class="pill" style="background:' + stCol + '">' + s.EndState + '</span></td>' +
          '<td style="max-width:220px;font-size:12px;">' + s.ActiveCells + '</td>' +
          '</tr>';
      });
      tbl += '</table></div>';
      document.getElementById('bOut').innerHTML = kpi + tbl;
      document.querySelectorAll('#bOut tr.click').forEach(tr => {
        tr.onclick = () => loadDetail(tr.getAttribute('data-day'), parseInt(tr.getAttribute('data-uid')));
      });
    } catch(e) { document.getElementById('bOut').innerHTML = empty('Konnte nicht geladen werden.'); }
  };
  document.getElementById('bDays').onchange = draw;
  draw();
}

// ---------------------------------------------------------------------------
// Ansicht 6: Drift-Studie (mittlerer SOC-Bereich, optionaler Fokus-Modus)
// ---------------------------------------------------------------------------
function viewDrift() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>Zelldrift-Studie (mittlerer SOC-Bereich)</h2>' +
    '<div class="muted">Zeigt die hochaufl&ouml;senden Messreihen des optionalen Drift-Fokus-Modus (z. B. Graphit-Phasen&uuml;bergang um 70&ndash;75 % SOC). Einschaltbar unter <b>Einstellungen &rarr; Drift-Studie</b>.</div>' +
    '<div id="drStatus" style="margin-top:8px;font-size:13px;font-weight:700;"></div>' +
    '<div class="ctl"><label>Tag <select id="drDay"></select></label><label>Akku <select id="drUid"><option value="all">Alle Akkus</option></select></label><a id="drDl" class="btn-link" href="#" style="display:none;">Studien-CSV herunterladen</a></div>' +
    '<div id="drOut">' + empty('Lade...') + '</div></div>';

  let curData = null;

  const renderData = () => {
    const out = document.getElementById('drOut');
    if(!curData || !curData.Exists || !curData.Rows.length) {
      out.innerHTML = empty('F&uuml;r diesen Tag liegen keine Drift-Studien-Daten vor.');
      return;
    }
    const sel = document.getElementById('drUid').value;
    const rows = sel === 'all' ? curData.Rows : curData.Rows.filter(r => String(r.Uid) === sel);
    if(!rows.length) { out.innerHTML = empty('Keine Daten f&uuml;r diesen Akku.'); return; }

    let meta = '<div class="kpi-grid">';
    const bList = sel === 'all' ? curData.Batteries : curData.Batteries.filter(b => String(b.Uid) === sel);
    bList.slice(0, 6).forEach(b => {
      meta += '<div class="kpi"><div class="kpi-l">' + label(b.Uid) + ' &middot; ' + b.Device + '</div><div class="kpi-v">' + b.MaxDelta + ' mV</div><div class="kpi-s">FW ' + b.Firmware + ' &middot; SOC ' + b.MinSoc + '&ndash;' + b.MaxSoc + ' % &middot; ' + b.Count + ' Messg.</div></div>';
    });
    meta += '</div>';

    // 1) Zelldifferenz über SOC (getrennt nach Entladen / Laden / Ruhe)
    const dis = [], chg = [], idle = [];
    rows.forEach(r => {
      const tip = label(r.Uid) + ' ' + r.T.substring(11, 16) + ': SOC ' + r.Soc + ' %, ' + r.Delta + ' mV, ' + r.I.toFixed(1) + ' A (' + r.CellMin.toFixed(3) + '–' + r.CellMax.toFixed(3) + ' V)';
      const pt = [r.Soc, r.Delta, tip];
      if(r.I < -1.0) dis.push(pt);
      else if(r.I > 1.0) chg.push(pt);
      else idle.push(pt);
    });
    let h = meta + '<h2 style="margin-top:8px;">Zelldifferenz &uuml;ber SOC (nach Stromrichtung)</h2>' +
      '<div class="muted" style="margin-bottom:8px;">Trennt Entladen, Laden und Ruhestrom (&plusmn;1 A), damit man ohmsche Lastspitzen sauber von elektrochemischen Effekten unterscheiden kann.</div>' +
      scatterChart({
        xMin: 0, xMax: 100, yMin: 0, height: 270,
        hlines: [{ y: 10, color: '#95a5a6', label: '10 mV' }, { y: cfg.DeltaWarnMv, color: '#e67e22', label: cfg.DeltaWarnMv + ' mV' }],
        series: [
          { name: 'Entladen (&lt; -1 A)', color: '#e74c3c', points: dis },
          { name: 'Laden (&gt; +1 A)', color: '#2ecc71', points: chg },
          { name: 'Ruhe (&plusmn;1 A)', color: '#3498db', points: idle }
        ]
      });

    // 2) Zeitverlauf Delta & Strom
    if(sel !== 'all') {
      h += '<h2 style="margin-top:18px;">Zeitverlauf: Zelldifferenz (mV) &amp; Strom (A)</h2>' +
        lineChart({ xKind: 'time', height: 220, series: [
          { name: 'Zelldifferenz (mV)', color: '#e74c3c', points: rows.map(r => [timeMs(r.T), r.Delta]) },
          { name: 'Strom (A)', color: '#16a085', dash: '4 3', points: rows.map(r => [timeMs(r.T), r.I]) }
        ] });
      h += '<h2 style="margin-top:16px;">Zeitverlauf: SOC (%) &amp; Temperatur (&deg;C)</h2>' +
        lineChart({ xKind: 'time', height: 200, series: [
          { name: 'SOC (%)', color: '#3498db', points: rows.map(r => [timeMs(r.T), r.Soc]) },
          { name: 'BMS-Temp (&deg;C)', color: '#e67e22', points: rows.map(r => [timeMs(r.T), r.Temp]) }
        ] });
    } else {
      const uids = [...new Set(rows.map(r => r.Uid))].sort((a, b) => a - b);
      h += '<h2 style="margin-top:18px;">Zeitverlauf: Zelldifferenz je Akku (mV)</h2>' +
        lineChart({ xKind: 'time', yMin: 0, height: 240, series: uids.map((u, i) => ({
          name: label(u), color: color(i, uids.length),
          points: rows.filter(r => r.Uid === u).map(r => [timeMs(r.T), r.Delta])
        })) });
    }

    out.innerHTML = h;
  };

  const loadDay = async () => {
    const day = document.getElementById('drDay').value;
    const dl = document.getElementById('drDl');
    if(!day) {
      dl.style.display = 'none';
      document.getElementById('drOut').innerHTML = empty('Noch keine Drift-Studien-Dateien vorhanden. Aktiviere den Modus unter Einstellungen &rarr; Drift-Studie, sobald eine Zelldifferenz im mittleren SOC-Bereich auftritt, wird automatisch eine CSV erstellt.');
      return;
    }
    dl.href = '/api/download?kind=drift&date=' + day;
    dl.style.display = 'inline-block';
    document.getElementById('drOut').innerHTML = empty('Lade Messreihe...');
    try {
      curData = await jget('/api/drift?date=' + day);
      const sel = document.getElementById('drUid');
      const prev = sel.value;
      sel.innerHTML = '<option value="all">Alle Akkus</option>' + (curData.Batteries || []).map(b => '<option value="' + b.Uid + '">' + label(b.Uid) + ' (' + b.Device + ', max ' + b.MaxDelta + ' mV)</option>').join('');
      if([...sel.options].some(o => o.value === prev)) sel.value = prev;
      renderData();
    } catch(e) { document.getElementById('drOut').innerHTML = empty('Konnte nicht geladen werden.'); }
  };

  document.getElementById('drDay').onchange = loadDay;
  document.getElementById('drUid').onchange = renderData;

  jget('/api/driftdates').then(info => {
    const st = document.getElementById('drStatus');
    st.style.color = info.Enabled ? '#27ae60' : '#7f8c8d';
    st.innerHTML = 'Status Drift-Fokus-Modus: ' + info.Status;
    const sel = document.getElementById('drDay');
    const dates = info.Dates || [];
    sel.innerHTML = dates.length ? dates.map(d => '<option value="' + d + '">' + d + '</option>').join('') : '<option value="">keine Dateien</option>';
    loadDay();
  }).catch(() => { document.getElementById('drOut').innerHTML = empty('Konnte nicht geladen werden.'); });
}

// ---------------------------------------------------------------------------
// Ansicht 7: SOC-Streuung je Gruppe
// ---------------------------------------------------------------------------
function socHtml(pts) {
  if(!pts.length) return empty('Noch keine Messungen mit mehreren Akkus pro Gruppe.');
  const groups = [...new Set(pts.map(p => p.G))].sort();
  const series = groups.map((g, i) => ({ name: 'Gruppe ' + g, color: color(i, groups.length), points: pts.filter(p => p.G === g).map(p => [timeMs(p.T), p.Spread]) }));
  const last = groups.map(g => { const l = pts.filter(p => p.G === g); const p = l[l.length - 1]; return 'Gruppe ' + g + ': ' + p.Spread + ' Punkte (' + p.Min + ' bis ' + p.Max + ' %)'; }).join(' &middot; ');
  return lineChart({ xKind: 'time', yMin: 0, height: 260, series: series }) + '<div class="muted" style="margin-top:8px;">Letzter Stand: ' + last + '</div>';
}

function viewSoc() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>SOC-Streuung innerhalb einer Gruppe</h2><div class="muted">Unterschied zwischen dem h&ouml;chsten und dem niedrigsten SOC der Akkus einer Gruppe. Typisch ist, dass er sich nach einer Volladung wieder schlie&szlig;t. Kleine Unterschiede (einige Prozent) beim Entladen sind in Foren h&auml;ufig beschrieben.</div>' +
    '<div class="ctl"><label>Zeitraum <select id="sDays"><option value="3">3 Tage</option><option value="7">7 Tage</option><option value="14" selected>14 Tage</option><option value="30">30 Tage</option></select></label></div><div id="sOut">' + empty('Lade...') + '</div></div>';
  const draw = async () => {
    document.getElementById('sOut').innerHTML = empty('Lade...');
    try { document.getElementById('sOut').innerHTML = socHtml(await jget('/api/socspread?days=' + document.getElementById('sDays').value)); }
    catch(e) { document.getElementById('sOut').innerHTML = empty('Konnte nicht geladen werden.'); }
  };
  document.getElementById('sDays').onchange = draw; draw();
}

// ---------------------------------------------------------------------------
// Ansicht 8: Tagesverlauf aus der Cerbo-Aufzeichnung
// ---------------------------------------------------------------------------
function cerboHtml(res) {
  if(!res || !res.Exists || !res.Rows.length) return empty('F&uuml;r diesen Tag gibt es keine Cerbo-Aufzeichnung. Sie l&auml;sst sich in den Einstellungen unter &bdquo;Cerbo GX&ldquo; &rarr; &bdquo;Zus&auml;tzlich Cerbo-Daten aufzeichnen&ldquo; einschalten.');
  const R = res.Rows;
  const col = i => R.map(r => [timeMs(r[0]), r[i]]);
  let html = '<h2 style="margin-top:6px;">SOC</h2>' + lineChart({ xKind: 'time', height: 190, yMin: 0, yMax: 100, series: [{ name: 'SOC in %', color: '#3498db', points: col(1) }] });
  html += '<h2 style="margin-top:18px;">Spannung der Batterie</h2>' + lineChart({ xKind: 'time', height: 190, series: [{ name: 'Spannung in V', color: '#8e44ad', points: col(2) }] });
  html += '<h2 style="margin-top:18px;">Leistung und Strom</h2>' + lineChart({ xKind: 'time', height: 190, series: [{ name: 'Leistung in W', color: '#e67e22', points: col(4) }, { name: 'Strom in A (x10)', color: '#16a085', dash: '4 3', points: R.map(r => [timeMs(r[0]), r[3] === null ? null : r[3] * 10]) }] });
  html += '<h2 style="margin-top:18px;">Niedrigste und h&ouml;chste Zellspannung (Gesamtsystem)</h2>' + lineChart({ xKind: 'time', height: 210, series: [{ name: 'niedrigste Zelle in V', color: '#2980b9', points: col(6) }, { name: 'h&ouml;chste Zelle in V', color: '#c0392b', points: col(7) }] });
  html += '<h2 style="margin-top:18px;">Zelldifferenz im Gesamtsystem</h2><div class="muted">H&ouml;chste minus niedrigste Zelle &uuml;ber alle Akkus. So sieht man das Auseinanderlaufen beim Entladen, ohne die Akkus per RS232 zu belasten.</div>' +
    lineChart({ xKind: 'time', height: 210, yMin: 0, series: [{ name: 'Differenz in mV', color: '#e74c3c', points: col(8) }], hlines: [{ y: cfg.DeltaWarnMv, color: '#e67e22', label: cfg.DeltaWarnMv + ' mV' }] });
  const mods = R.map(r => r[9]).filter(v => v !== null);
  if(mods.length) html += '<div class="muted" style="margin-top:12px;">Module online: zuletzt ' + mods[mods.length - 1] + ' (Minimum des Tages ' + Math.min.apply(null, mods) + ').</div>';
  return html;
}

function viewCerbo() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>Tagesverlauf aus der Cerbo-Aufzeichnung</h2><div class="muted">L&uuml;ckenlos, unabh&auml;ngig von den SOC-Messfenstern. Der Cerbo kennt nur die niedrigste und h&ouml;chste Zelle des Gesamtsystems, nicht die einzelnen Akkus.</div>' +
    '<div class="ctl"><label>Tag <input type="date" id="dDay" value="' + dateStr(new Date()) + '"></label></div><div id="dOut">' + empty('Lade...') + '</div></div>';
  const draw = async () => {
    document.getElementById('dOut').innerHTML = empty('Lade...');
    try { document.getElementById('dOut').innerHTML = cerboHtml(await jget('/api/cerbo?date=' + document.getElementById('dDay').value)); }
    catch(e) { document.getElementById('dOut').innerHTML = empty('Konnte nicht geladen werden.'); }
  };
  document.getElementById('dDay').onchange = draw; draw();
}

// ---------------------------------------------------------------------------
// Ansicht 9: Monate (Entwicklung über die Monate)
// ---------------------------------------------------------------------------
function monthsTableHtml(d) {
  const stats = d.Stats || [];
  if(!stats.length) return empty('Noch keine Monatsdaten. Der erste Monatsbericht entsteht nach Ablauf eines Monats mit Messungen.');
  const months = d.Months;
  const uids = [...new Set(stats.map(s => s.Uid))].sort((a, b) => a - b);
  const map = {};
  stats.forEach(s => { map[s.Uid + '|' + s.Month] = s; });
  let h = '<div class="scroll"><table class="mtab"><tr><th>Akku</th>' + months.map(m => '<th>' + m.substring(5) + '/' + m.substring(2, 4) + (m === d.Current ? '*' : '') + '</th>').join('') + '<th>Trend</th><th>Score</th></tr>';
  uids.forEach(u => {
    let row = '<tr><td><b>' + label(u) + '</b></td>';
    const vals = [];
    months.forEach(m => {
      const s = map[u + '|' + m];
      if(s && s.ChargeEndDays > 0) {
        vals.push(s.DeltaHighMedian);
        row += '<td style="background:' + deltaColor(s.DeltaHighMedian) + '" title="' + label(u) + ' ' + m + ': typisch ' + s.DeltaHighMedian + ' mV, Spitze ' + s.DeltaHighMax + ' mV, ' + s.ChargeEndDays + ' Ladeende-Tage">' + s.DeltaHighMedian.toFixed(0) + '</td>';
      } else { vals.push(null); row += '<td style="background:#e5e9ec">&ndash;</td>'; }
    });
    const v = vals.filter(x => x !== null);
    let tr = '&ndash;';
    if(v.length >= 2) {
      const diff = v[v.length - 1] - v[v.length - 2];
      tr = diff >= 3 ? '<span style="color:#e74c3c;font-weight:700">&uarr; +' + diff.toFixed(0) + ' mV</span>' : (diff <= -3 ? '<span style="color:#27ae60;font-weight:700">&darr; ' + diff.toFixed(0) + ' mV</span>' : '&rarr; stabil');
    }
    const last = months.map(m => map[u + '|' + m]).filter(Boolean).pop();
    row += '<td>' + tr + '</td><td>' + (last ? '<span class="pill" style="background:' + scoreColor(last.Score) + '">' + last.Score + '</span>' : '&ndash;') + '</td></tr>';
    h += row;
  });
  h += '</table></div><div class="legend" style="margin-top:6px;">Typische Zelldifferenz am Ladeende in mV je Monat (Median der Tageswerte). * = laufender Monat. Trend: Vergleich der letzten beiden Monate.</div>';
  return h;
}

function monthsTrendHtml(d, sel) {
  const stats = d.Stats || [];
  const hl = [{ y: cfg.DeltaWarnMv, color: '#e67e22', label: 'normal bis ' + cfg.DeltaWarnMv + ' mV' }, { y: cfg.DeltaAlarmMv, color: '#e74c3c', label: 'Alarm ab ' + cfg.DeltaAlarmMv + ' mV' }];
  if(sel === 'all') {
    const uids = [...new Set(stats.map(s => s.Uid))].sort((a, b) => a - b);
    const series = uids.map((u, i) => ({ name: label(u), color: color(i, uids.length), points: stats.filter(s => s.Uid === u && s.ChargeEndDays > 0).map(s => [monthMs(s.Month), s.DeltaHighMedian]) }));
    return lineChart({ series: series, xKind: 'month', yMin: 0, hlines: hl, height: 280 });
  }
  const u = parseInt(sel), rows = stats.filter(s => s.Uid === u && s.ChargeEndDays > 0);
  return lineChart({ xKind: 'month', yMin: 0, hlines: hl, height: 280, series: [
    { name: 'typisch (Median)', color: '#3498db', points: rows.map(s => [monthMs(s.Month), s.DeltaHighMedian]) },
    { name: 'h&ouml;chste Spitze', color: '#e74c3c', dash: '5 3', points: rows.map(s => [monthMs(s.Month), s.DeltaHighMax]) }
  ] });
}

function viewMonths() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>Entwicklung &uuml;ber die Monate</h2><div class="muted">So erkennst du, ob ein Akku &uuml;ber Monate schlechter wird. Gr&uuml;n = Zellen eng beieinander, Rot = hohe Differenz. Monatsberichte entstehen automatisch am Monatsersten.</div><div id="mOut">' + empty('Lade...') + '</div></div>' +
    '<div class="card"><h2>Verlauf je Akku</h2><div class="ctl"><label>Akku <select id="mSel"></select></label></div><div id="mTrend"></div></div>' +
    '<div class="card"><h2>Monatsbericht mit Fazit</h2><div class="ctl"><label>Monat <select id="mRep"></select></label></div><pre id="mReport">Lade...</pre></div>';
  jget('/api/months').then(d => {
    document.getElementById('mOut').innerHTML = monthsTableHtml(d);
    const sel = document.getElementById('mSel');
    const uids = [...new Set((d.Stats || []).map(s => s.Uid))].sort((a, b) => a - b);
    sel.innerHTML = '<option value="all">Alle Akkus</option>' + uids.map(u => '<option value="' + u + '">' + label(u) + '</option>').join('');
    const drawT = () => { document.getElementById('mTrend').innerHTML = (d.Stats || []).length ? monthsTrendHtml(d, sel.value) : empty('Noch keine Monatsdaten.'); };
    sel.onchange = drawT; drawT();
    const rs = document.getElementById('mRep');
    rs.innerHTML = (d.Months || []).slice().reverse().map(m => '<option value="' + m + '">' + m + (m === d.Current ? ' (bisheriger Stand)' : '') + '</option>').join('');
    const drawR = async () => {
      if(!rs.value) { document.getElementById('mReport').textContent = 'Noch kein Monatsbericht vorhanden.'; return; }
      try { const r = await fetch('/api/monthreport?month=' + rs.value); document.getElementById('mReport').textContent = await r.text(); }
      catch(e) { document.getElementById('mReport').textContent = 'Konnte nicht geladen werden.'; }
    };
    rs.onchange = drawR; drawR();
  }).catch(() => { document.getElementById('mOut').innerHTML = empty('Konnte nicht geladen werden.'); });
}

// ---------------------------------------------------------------------------
// Ansicht 10: Berichte
// ---------------------------------------------------------------------------
function viewReports() {
  const v = document.getElementById('view');
  v.innerHTML = '<div class="card"><h2>Tagesberichte</h2><div class="muted">Jeden Tag nach Mitternacht wird ein Bericht erstellt. Mit dem Druckdialog des Browsers l&auml;sst er sich als PDF speichern.</div>' +
    '<div class="ctl"><label>Bericht <select id="rSel"><option value="today">Heute (aktueller Stand)</option></select></label> <a href="#" id="rDl" class="back" style="font-size:13px;">herunterladen</a></div><pre id="rOut">Lade...</pre></div>';
  jget('/api/reports').then(list => {
    const sel = document.getElementById('rSel');
    list.forEach(d => { const o = document.createElement('option'); o.value = d; o.textContent = d; sel.appendChild(o); });
  }).catch(() => {});
  const draw = async () => {
    const d = document.getElementById('rSel').value;
    document.getElementById('rDl').href = d === 'today' ? '/api/report?date=today' : '/api/download?kind=report&date=' + d;
    try { const r = await fetch('/api/report?date=' + d); document.getElementById('rOut').textContent = await r.text(); }
    catch(e) { document.getElementById('rOut').textContent = 'Konnte nicht geladen werden.'; }
  };
  document.getElementById('rSel').onchange = draw; draw();
}

// ---------------------------------------------------------------------------
const VIEWS = {
  heat: viewHeat, trend: viewTrend, cells: viewCells, charge: viewCharge,
  balancing: viewBalancing, drift: viewDrift,
  soc: viewSoc, cerbo: viewCerbo, months: viewMonths, reports: viewReports
};
function show(t) {
  current = t;
  document.getElementById('tabs').innerHTML = TABS.map(x => '<div class="tab' + (x[0] === t ? ' active' : '') + '" data-t="' + x[0] + '">' + x[1] + '</div>').join('');
  document.querySelectorAll('.tab').forEach(el => { el.onclick = () => show(el.getAttribute('data-t')); });
  VIEWS[t]();
}

async function init() {
  try { const c = await jget('/api/settings'); Object.keys(cfg).forEach(k => { if(c[k] !== undefined) cfg[k] = c[k]; }); } catch(e) {}
  try { sums = await jget('/api/summaries?days=120'); } catch(e) { sums = []; }
  show('heat');
}
if(typeof document !== 'undefined' && document.getElementById('tabs')) init();
</script>
</body>
</html>
""";
    }
}
