// @implements benchmark-file-action-recognition
namespace Sminer.Review;

public static class ReviewPage
{
    public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Recognizer review</title>
<style>
  :root { --bg:#ffffff; --fg:#141414; --muted:#5c5c5c; --line:#e4e4e4; --soft:#f6f6f4; --hover:#f1f1ee;
          --link:#0b57d0; --read:#0b57d0; --write:#9a4700; --none:#5c5c5c; --read-hit:#dde9ff; --write-hit:#ffe7d1;
          --good:#105b2b; --lenient:#704300; --bad:#962018; --mention:#6f3fbf; color-scheme:light; }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--bg); color:var(--fg); font:16px/1.5 system-ui, -apple-system, "Segoe UI", sans-serif; }
  header { position:sticky; top:0; background:var(--bg); border-bottom:1px solid var(--line); height:56px;
           padding:0 24px; display:flex; gap:16px; align-items:center; z-index:2; }
  header h1 { font-size:18px; margin:0; white-space:nowrap; }
  header .spacer { flex:1; }
  .run-picker { display:flex; gap:8px; align-items:center; min-width:0; }
  #run { min-width:0; }
  #run-status { padding:16px 24px; }
  button, select { font:inherit; font-size:15px; padding:4px 10px; border:1px solid #c9c9c9; border-radius:4px;
                   background:var(--bg); color:var(--fg); }
  @media (max-width: 600px) {
    header { gap:8px; padding:0 10px; }
    header h1, header select, header button { font-size:14px; }
  }
  button { cursor:pointer; }
  button:hover { background:var(--hover); }
  button:disabled { opacity:.5; cursor:default; }
  a { color:var(--link); text-decoration:none; }
  a:hover { text-decoration:underline; }
  h2 { font-size:22px; font-weight:650; margin:48px 0 12px; }
  h3 { font-size:17px; font-weight:650; margin:32px 0 6px; }
  code { font-size:14px; }
  .meta { color:var(--muted); font-size:14px; }
  .hint { color:var(--muted); font-size:14px; margin:8px 0 0; max-width:75ch; }
  table { border-collapse:collapse; font-size:15px; }
  td, th { text-align:left; padding:6px 10px; border-bottom:1px solid var(--line); vertical-align:top; }
  th { color:var(--muted); font-weight:600; font-size:14px; border-bottom:1px solid #bdbdbd; }
  td.num, th.num { text-align:right; font-variant-numeric:tabular-nums; white-space:nowrap; }
  td.zero, span.zero { color:#a0a0a0; }
  td.path { word-break:break-all; font-family:ui-monospace, Consolas, monospace; font-size:14px; }
  a.err { color:var(--bad); font-weight:650; }
  a.lenient { color:var(--lenient); font-weight:650; }

  /* Overview */
  #overview { max-width:1040px; margin:0 auto; padding:24px 24px 96px; }
  #summary > h2:first-child { margin-top:8px; }
  .stats { display:grid; grid-template-columns:repeat(3, minmax(0, 1fr)); gap:12px 24px; }
  .stats + .stats { margin-top:16px; }
  .stat .value { font-size:30px; font-weight:650; font-variant-numeric:tabular-nums; line-height:1.2; }
  .stat .label { color:var(--muted); font-size:14px; }
  .stats.checks .value { font-size:20px; }
  .score-filters { display:flex; flex-wrap:wrap; gap:8px 24px; margin-bottom:12px; }
  .score-filters fieldset { display:flex; flex-wrap:wrap; align-items:center; gap:4px 12px; min-width:0;
                            border:0; margin:0; padding:0; }
  .score-filters legend { padding:0; color:var(--muted); font-size:14px; font-weight:600; }
  .score-filters label { display:inline-flex; align-items:center; gap:4px; white-space:nowrap; cursor:pointer; font-size:14px; }
  .score-filters input { margin:0; }
  .git-group { display:flex; flex-wrap:wrap; gap:4px 10px; padding:3px 8px; background:var(--soft); }
  .git-group > label:first-child { font-weight:650; }
  .table-scroll { overflow-x:auto; }
  table.scores { width:100%; min-width:860px; table-layout:fixed; }
  table.scores col.number { width:8%; }
  table.scores th { vertical-align:bottom; padding-inline:6px; }
  table.scores td:first-child { overflow-wrap:anywhere; }
  table.scores td.depth-0 { font-weight:600; }
  table.scores td.depth-1 { padding-left:28px; }
  table.scores td.depth-2 { padding-left:52px; }
  table.scores .tool-heading th { padding-top:14px; }
  .metric-count { display:block; color:#505050; font-size:12px; font-weight:400; line-height:1.25; }
  .matrix { min-width:420px; }
  .matrix td, .matrix th { text-align:right; font-variant-numeric:tabular-nums; white-space:nowrap; }
  .matrix th:first-child { text-align:left; }
  .matrix td.diagonal { color:var(--good); }
  @media (max-width: 760px) { table.scores { font-size:13px; } td, th { padding:6px 4px; } }


  /* Errors */
  #errors { display:grid; grid-template-columns:360px minmax(0,1fr); height:calc(100vh - 56px); }
  @media (max-width: 900px) { #errors { grid-template-columns:1fr; height:auto; } #list { max-height:40vh; border-right:0; border-bottom:1px solid var(--line); } }
  #list { border-right:1px solid var(--line); overflow:auto; }
  #list .title { padding:14px 16px; border-bottom:1px solid var(--line); position:sticky; top:0; background:var(--bg); }
  #list .title strong { display:block; font-size:16px; }
  .entry { display:block; padding:10px 16px; border-bottom:1px solid var(--line); color:inherit; }
  .entry:hover { background:var(--hover); text-decoration:none; }
  .entry.current { background:var(--soft); box-shadow:inset 4px 0 0 var(--fg); }
  .entry .head { display:flex; justify-content:space-between; gap:8px; font-weight:600; }
  .entry .issue { font-size:14px; display:flex; gap:8px; min-width:0; }
  .entry .issue span:last-child { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; color:var(--muted); }
  .kind { white-space:nowrap; color:var(--bad); font-weight:600; }
  .kind.full-as-part { color:var(--lenient); } .kind.empty-read { color:var(--muted); }
  #detail { overflow:auto; padding:20px 28px 64px; }
  #detail h2 { margin:0; font-size:20px; }
  .toolbar { display:flex; flex-wrap:wrap; align-items:center; gap:12px; }
  .call-head { display:flex; flex-wrap:wrap; justify-content:space-between; align-items:baseline; gap:12px; }
  .transcript-panels { display:grid; gap:28px; grid-template-columns:repeat(2,minmax(0,1fr)); align-items:start; margin-top:12px; }
  .transcript-panels h3 { margin:0 0 6px; }
  @media (max-width: 1300px) { .transcript-panels { grid-template-columns:1fr; } }
  #paths { max-height:min(46vh, 520px); overflow:auto; margin-top:10px; }
  .comparison { width:100%; }
  .comparison th { position:sticky; top:0; background:var(--bg); z-index:1; }
  .comparison td:first-child { width:45%; }
  .comparison tr.focus td:first-child { box-shadow:inset 4px 0 0 var(--bad); }
  .comparison tr.selected td { background:var(--soft); }
  .path-select { margin:0; border:0; background:none; padding:0 0 0 4px; text-align:left; color:inherit;
                 word-break:break-all; font:inherit; cursor:pointer; }
  .path-select:hover { background:none; text-decoration:underline; }
  .path-select[aria-pressed="true"] { font-weight:700; }
  .action { font-weight:600; white-space:nowrap; }
  .Read { color:var(--read); } .Write { color:var(--write); } .none { color:var(--none); }
  pre { position:relative; margin:0; max-height:70vh; overflow:auto; white-space:pre-wrap; word-break:break-word;
        font:13px/1.45 ui-monospace, Consolas, monospace; background:var(--soft); padding:10px 12px; }
  pre .line { display:block; min-height:1.45em; }
  pre .line.Read { background:var(--read-hit); }
  pre .line.Write { background:var(--write-hit); }
  pre .line.Read.Write { background:linear-gradient(90deg, var(--read-hit), var(--write-hit)); }
  pre .line.mention { box-shadow:inset 3px 0 0 var(--mention); }
  .samples { font-family:ui-monospace, Consolas, monospace; font-size:12px; color:var(--muted); }
  .legend { display:flex; gap:16px; flex-wrap:wrap; margin-top:20px; }
  .legend span::before { content:""; display:inline-block; width:12px; height:12px; margin-right:6px; vertical-align:-1px; }
  .legend .l-read::before { background:var(--read-hit); } .legend .l-write::before { background:var(--write-hit); }
  .legend .l-mention::before { background:var(--mention); width:3px; }
  [hidden] { display:none !important; }
</style>
</head>
<body>
<header>
  <h1>Recognizer review</h1>
  <a id="to-overview" href="#overview">Overview</a>
  <span class="spacer"></span>
  <label class="run-picker"><span class="meta">Run</span><select id="run" disabled></select></label>
  <button id="reload">Reload</button>
</header>
<div id="run-status" class="meta" role="status">Loading runs…</div>
<div id="overview" hidden>
  <div id="summary"></div>
  <h2>Scores</h2>
  <div id="score-filters" class="score-filters">
    <fieldset>
      <legend>Agent</legend>
      <label><input type="checkbox" name="agent" value="Claude" checked> Claude</label>
      <label><input type="checkbox" name="agent" value="Codex" checked> Codex</label>
    </fieldset>
    <fieldset>
      <legend>Git state</legend>
      <div class="git-group">
        <label><input type="checkbox" checked> Git</label>
        <label><input type="checkbox" name="git" value="tracked" checked> Tracked</label>
        <label><input type="checkbox" name="git" value="untracked" checked> Untracked</label>
      </div>
      <div class="git-group">
        <label><input type="checkbox" checked> Non-Git</label>
        <label><input type="checkbox" name="git" value="outside" checked> Outside</label>
        <label><input type="checkbox" name="git" value="ignored" checked> Ignored</label>
      </div>
      <label id="unknown-git" hidden><input type="checkbox" name="git" value="unknown" checked disabled> Unknown</label>
    </fieldset>
  </div>
  <div id="scores"></div>
  <div id="confusion"></div>
</div>
<div id="errors" hidden>
  <nav id="list"></nav>
  <div id="detail"></div>
</div>
<script>
const $ = id => document.getElementById(id);
const levels = ["path", "family", "action"];
const selectionKeys = ["kind", "granularity", "level", "value", "result", "agent", "tool", "git", "extension", "path", "reference", "predicted"];

let calls = [], outcomeRows = [], confusionRows = [], savedSummary = null;
let shownRun, pendingRun, loadRequest = 0, loadFailed = false;

function escapeHtml(text) {
  return String(text ?? "").replace(/[&<>"]/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"}[c]));
}

// ---------- Data ----------

function setComparison(data) {
  calls = data.calls;
  savedSummary = data.savedSummary;
  outcomeRows = [];
  confusionRows = [];
  calls.forEach((call, index) => {
    for (const path of call.paths) {
      path.differs = path.outcomes.some(outcome => isDifference(outcome.result));
      const base = { call: index, agent: call.agent, tool: call.tool, path: path.path, extension: path.extension, git: path.git };
      for (const outcome of path.outcomes) outcomeRows.push({ ...base, kind: "outcome", ...outcome });
      const confusion = path.confusion;
      if (!confusion) continue;
      confusionRows.push({ ...base, kind: "confusion", granularity: "fine",
        reference: confusion.reference, predicted: confusion.predicted, result: confusion.result });
      const sameFamilies = confusion.coarseReference === confusion.coarsePredicted;
      confusionRows.push({ ...base, kind: "confusion", granularity: "coarse",
        reference: confusion.coarseReference, predicted: confusion.coarsePredicted,
        result: confusion.result === "empty-read" ? "empty-read" : sameFamilies ? "matched" : isError(confusion.result) ? confusion.result : "missed" });
    }
  });
  $("run").title = data.predictionsFound ? data.predictionsFile : `No predictions: ${data.predictionsFile}`;
  const unknownGit = $("unknown-git");
  unknownGit.hidden = !calls.some(call => call.paths.some(path => !path.git));
  unknownGit.querySelector("input").disabled = unknownGit.hidden;
}

const runDate = new Intl.DateTimeFormat("en-GB", { dateStyle: "medium", timeStyle: "medium" });
const runInAddress = () => new URLSearchParams(location.search).get("run");

function runAddress(id, hash = location.hash) {
  const url = new URL(location.href);
  url.searchParams.set("run", id);
  url.hash = hash;
  return url;
}

async function loadRun(id, reload = false) {
  const request = ++loadRequest;
  ++requestNumber;
  pendingRun = id;
  $("overview").hidden = $("errors").hidden = true;
  $("run-status").hidden = false;
  $("run-status").textContent = "Loading run…";
  $("reload").disabled = true;
  const query = id === null ? "" : "?" + new URLSearchParams({ run: id });
  try {
    if (reload) await fetch("/api/reload" + query, { method: "POST" });
    const [list, comparison] = await Promise.all([fetch("/api/runs"), fetch("/api/comparison" + query)]);
    const runs = await list.json();
    const data = comparison.ok ? await comparison.json() : null;
    if (request !== loadRequest) return;
    const picker = $("run");
    picker.replaceChildren(...runs.map(run => new Option(
      run.startedUtc ? runDate.format(new Date(run.startedUtc)) : "Dataset file", run.id)));
    picker.value = data?.run ?? id ?? "";
    picker.disabled = !runs.length;
    if (!data) throw new Error(comparison.status === 404 ? "This run is unavailable. Select another run." : "Could not load the run.");
    setComparison(data);
    shownRun = data.run;
    history.replaceState(null, "", runAddress(shownRun));
    $("run-status").hidden = true;
    loadFailed = false;
  } catch (error) {
    if (request !== loadRequest) return;
    shownRun = id;
    loadFailed = true;
    $("run-status").textContent = error.message || "Could not load the run.";
  } finally {
    if (request === loadRequest) {
      pendingRun = undefined;
      $("reload").disabled = false;
      route();
    }
  }
}

const filters = $("score-filters");
const agentOptions = [...filters.querySelectorAll('input[name="agent"]')];

function checkedFilter(name) {
  const options = [...filters.querySelectorAll(`input[name="${name}"]:enabled`)];
  const checked = options.filter(option => option.checked).map(option => option.value);
  return checked.length === options.length ? undefined : checked.join(",") || "-";
}

for (const group of filters.querySelectorAll(".git-group")) {
  const [toggle, ...states] = group.querySelectorAll("input");
  const updateToggle = () => {
    const checked = states.filter(state => state.checked).length;
    toggle.checked = checked === states.length;
    toggle.indeterminate = checked > 0 && checked < states.length;
  };
  updateToggle();
  group.addEventListener("change", event => {
    if (event.target === toggle) for (const state of states) state.checked = toggle.checked;
    updateToggle();
  });
}
filters.addEventListener("change", event => {
  if (event.target.name === "agent" && !agentOptions.some(option => option.checked)) {
    for (const option of agentOptions) option.checked = true;
  }
  renderOverview();
});

function filterMatches(value, filter) {
  return !filter || filter.split(",").includes(value);
}

function gitMatches(state, filter) {
  // Keep the Git group in older error links working.
  return filterMatches(state ?? "unknown", filter === "kept" ? "tracked,untracked" : filter);
}

const callMatches = (call, selection) => filterMatches(call.agent, selection.agent) && (!selection.tool || call.tool === selection.tool);
const inScope = (row, selection) => callMatches(row, selection) && gitMatches(row.git, selection.git);

// ---------- Metrics ----------

// Full→Part is a difference with its own group. A read of an empty file is not a difference.
const isDifference = result => result === "missed" || result === "extra" || result === "full-as-part";
const isError = result => result === "missed" || result === "extra";

function metrics(rows) {
  let matched = 0, missed = 0, extra = 0, fullAsPart = 0;
  for (const row of rows) {
    if (row.result === "matched") matched++;
    else if (row.result === "missed") missed++;
    else if (row.result === "extra") extra++;
    else if (row.result === "full-as-part") fullAsPart++;
  }
  // Benchmark scores exclude Full→Part and reads of empty files.
  const reference = matched + missed, predicted = matched + extra;
  return { reference, predicted, matched, missed, extra, fullAsPart,
    precision: predicted ? matched / predicted : null,
    recall: reference ? matched / reference : null,
    f1: reference + predicted ? 2 * matched / (reference + predicted) : null };
}

function groupBy(rows, key) {
  const groups = new Map();
  for (const row of rows) {
    const name = key(row) ?? "(none)";
    if (!groups.has(name)) groups.set(name, []);
    groups.get(name).push(row);
  }
  return groups;
}

const percent = value => value === null ? "—" : value > 0 && value < 0.01 ? "&lt;1%" : Math.round(value * 100) + "%";
const countFormat = new Intl.NumberFormat("en");

function share(count, total) {
  const rate = percent(total ? count / total : null);
  return count || total ? `${rate} <span class="metric-count">${countFormat.format(count)}</span>` : rate;
}

function link(selection) {
  const params = new URLSearchParams();
  for (const key of selectionKeys) if (selection[key] !== undefined && selection[key] !== null && selection[key] !== "") params.set(key, selection[key]);
  return "#errors?" + params;
}

function shareLink(count, total, selection, cls = "err") {
  if (!count) return `<span class="zero">${share(count, total)}</span>`;
  return selection ? `<a class="${cls}" href="${link(selection)}">${share(count, total)}</a>` : share(count, total);
}

const scoreColors = [
  [0, "#f5a2a0"], [0.48, "#ffcbc6"], [0.52, "#ffc08a"], [0.68, "#ffd49b"],
  [0.72, "#ffe493"], [0.8, "#fff0a4"], [0.91, "#c8eabd"], [1, "#91d69d"],
];

function scoreCell(value) {
  if (value === null) return `<td class="num zero">—</td>`;
  const index = scoreColors.findIndex(([limit], index) => index > 0 && value <= limit);
  const [start, from] = scoreColors[index - 1];
  const [end, to] = scoreColors[index];
  const weight = 100 * (value - start) / (end - start);
  return `<td class="num" style="background-color:color-mix(in oklab, ${from}, ${to} ${weight}%)">${percent(value)}</td>`;
}

const scoreColumns = `<colgroup><col>${'<col class="number">'.repeat(9)}</colgroup>`;
const scoreHead = scoreColumns + `<thead><tr><th>Level</th><th class="num" title="Units in the dataset, including Full→Part">Dataset</th>
  <th class="num" title="Units in the recognizer prediction used for scoring">Predicted</th><th class="num">Matched</th>
  <th class="num" title="In the dataset, not in the prediction">Missed</th><th class="num" title="In the prediction, not in the dataset">Extra</th>
  <th class="num" title="The dataset has X.Full, the recognizer has X.Part. Included in Dataset. Excluded from precision, recall, and F1.">Full→Part</th>
  <th class="num">Precision</th><th class="num">Recall</th><th class="num">F1</th></tr></thead>`;

// One row of a score table. The selection describes the rows; missed and extra open their errors.
function scoreRow(name, m, selection, nameClass = "") {
  const dataset = m.reference + m.fullAsPart;
  const resultLink = result => selection ? { ...selection, result } : null;
  const nameCell = selection && m.missed + m.extra
    ? `<a href="${link({ ...selection, result: "error" })}" title="Open the errors">${escapeHtml(name)}</a>` : escapeHtml(name);
  return `<tr><td class="${nameClass}">${nameCell}</td><td class="num">${countFormat.format(dataset)}</td><td class="num">${countFormat.format(m.predicted)}</td>
    <td class="num">${countFormat.format(m.matched)}</td><td class="num">${shareLink(m.missed, dataset, resultLink("missed"))}</td>
    <td class="num">${shareLink(m.extra, dataset, resultLink("extra"))}</td>
    <td class="num">${shareLink(m.fullAsPart, dataset, resultLink("full-as-part"), "lenient")}</td>
    ${scoreCell(m.precision)}${scoreCell(m.recall)}${scoreCell(m.f1)}</tr>`;
}

// ---------- Overview ----------

const scoreRows = [
  { name: "Path", depth: 0, selection: { level: "path" } },
  { name: "Family (Read / Write)", depth: 0, selection: { level: "family" } },
  ...["Read", "Write"].flatMap(family => [
    { name: family, depth: 1, selection: { level: "family", value: family } },
    { name: `${family}.Full`, depth: 2, selection: { level: "action", value: `${family}.Full` } },
    { name: `${family}.Part`, depth: 2, selection: { level: "action", value: `${family}.Part` } },
  ]),
  { name: "Action (Full / Part)", depth: 0, selection: { level: "action" } },
];

function tile(value, label, href) {
  const count = countFormat.format(value);
  return `<div class="stat"><div class="value">${href && value ? `<a href="${href}">${count}</a>` : count}</div>
    <div class="label">${label}</div></div>`;
}

function renderOverview() {
  $("score-filters").hidden = Boolean(savedSummary);
  if (savedSummary) {
    renderSavedOverview(savedSummary);
    return;
  }
  const base = { agent: checkedFilter("agent"), git: checkedFilter("git") };
  const scopedCalls = calls.filter(call => callMatches(call, base));
  const compared = scopedCalls.filter(call => call.compared);
  const rows = outcomeRows.filter(row => inScope(row, base));
  const byLevel = Object.fromEntries(levels.map(level => [level, rows.filter(row => row.level === level)]));
  const scopedPaths = call => call.paths.filter(path => gitMatches(path.git, base.git));
  const sessionCount = new Set(scopedCalls.map(call => `${call.agent}|${call.sessionId}`)).size;
  const labelCount = scopedCalls.reduce((sum, call) => sum + scopedPaths(call).reduce((s, path) => s + path.dataset.length, 0), 0);

  $("summary").innerHTML = `<h2>Dataset</h2>
    <div class="stats">
      ${tile(sessionCount, "sessions")}
      ${tile(scopedCalls.length, "tool calls", link({ kind: "all", ...base }))}
      ${tile(labelCount, "labels")}
    </div>
    <div class="stats checks">
      ${tile(scopedCalls.length - compared.length, "calls without a prediction", link({ kind: "unscored", ...base }))}
      ${tile(scopedCalls.filter(call => call.paths.every(path => path.dataset.length === 0)).length, "calls without labels")}
    </div>`;

  if (!compared.length) {
    const help = calls.some(call => call.compared) ? "" : " Pass <code>--predictions FILE</code>.";
    $("scores").innerHTML = scopedCalls.length ? `<p>No predictions match the calls in view.${help}</p>
      <p><a href="${link({ kind: "all", ...base })}">Browse calls in view</a></p>` : "<p>No calls match the filters.</p>";
    $("confusion").innerHTML = "";
    return;
  }

  const rowsInTable = scoreRows.map(({ name, depth, selection }) => scoreRow(name,
    metrics(byLevel[selection.level].filter(row => !selection.value || row.value === selection.value)),
    { kind: "outcome", ...selection, ...base }, `depth-${depth}`));
  const actionByTool = groupBy(byLevel.action.filter(row => row.result !== "empty-read"), row => row.tool);
  const tools = [...actionByTool.keys()].sort((a, b) => a.localeCompare(b)).map(tool => scoreRow(tool,
    metrics(actionByTool.get(tool)), { kind: "outcome", level: "action", ...base, tool }, "depth-1"));
  renderScores(rowsInTable, tools);
  $("confusion").innerHTML = `<h2>Confusion</h2>
    ${confusionMatrix("Families", "coarse", confusionRows.filter(row => row.granularity === "coarse" && inScope(row, base)), base)}
    ${confusionMatrix("Actions", "fine", confusionRows.filter(row => row.granularity === "fine" && inScope(row, base)), base)}`;
}

function renderScores(rows, tools) {
  $("scores").innerHTML = `<div class="table-scroll"><table class="scores" aria-label="Scores">${scoreHead}
    <tbody>${rows.join("")}</tbody>
    ${tools.length ? `<tbody><tr class="tool-heading"><th colspan="10" scope="rowgroup">By tool (Action)</th></tr>
    ${tools.join("")}</tbody>` : ""}</table></div>
    <p class="hint">Path compares the file paths of a call. Family compares Read and Write for each path, without Full and Part.
    Action compares the full action, for example Read.Part. Each count is a number of paths, families, or actions.</p>
    <p class="hint">Missed, Extra, and Full→Part are percentages of Dataset. Dataset includes Full→Part. A dash means Dataset is zero.</p>
    <p class="hint">Full→Part counts the paths where the dataset has a full action and the recognizer has the part action of the same family.
    Precision, recall, and F1 exclude Full→Part and predicted reads of empty files. When the recognizer gives both Full and Part for a path, Full counts.
    ${savedSummary ? "" : "Select a percentage or a row name to open the errors."}</p>`;
}

function renderSavedOverview({ counts, overall, byTool, confusion }) {
  $("summary").innerHTML = `<h2>Dataset</h2>
    <div class="stats">${tile(counts.datasetCalls, "tool calls")}${tile(counts.unmatchedCalls, "calls without a prediction")}</div>
    <p class="hint">Showing saved totals. The original dataset rows for this run are unavailable, so filters and call details are unavailable.</p>`;
  const breakdowns = { family: overall.byFamily, action: overall.byAction };
  const rows = scoreRows.map(({ name, depth, selection: { level, value } }) => {
    const recorded = value ? breakdowns[level]?.[value] : overall[level];
    return scoreRow(name, recorded ?? metrics([]), null, `depth-${depth}`);
  });
  const tools = Object.entries(byTool ?? {}).filter(([, tool]) => {
    const score = tool.scores.action;
    return score.reference + score.extra + score.fullAsPart > 0;
  }).map(([name, tool]) => scoreRow(name, tool.scores.action, null, "depth-1"));
  renderScores(rows, tools);
  $("confusion").innerHTML = `<h2>Confusion</h2>
    ${confusionMatrix("Families", "coarse", savedConfusion(confusion ?? [], true))}
    ${confusionMatrix("Actions", "fine", savedConfusion(confusion ?? [], false))}`;
}

function savedConfusion(rows, coarse) {
  const results = { Matched: "matched", Missed: "missed", Extra: "extra", EmptyRead: "empty-read", FullAsPart: "full-as-part" };
  return rows.map(row => {
    const reference = coarse ? row.coarseReference : row.reference;
    const predicted = coarse ? row.coarsePredicted : row.predicted;
    let result = results[row.result];
    if (coarse && result !== "empty-read") {
      if (reference === predicted) result = "matched";
      else if (!isError(result)) result = "missed";
    }
    return { reference, predicted, result, count: row.count };
  });
}

const categoryOrder = ["None", "Path only", "Read", "Read.Full", "Read.Part", "Write", "Write.Full", "Write.Part"];
const matrixColors = { diagonal: "#a8dbb0", error: "#fab3af", lenient: "#f9d487" };

function matrixCellType(rows) {
  if (rows[0].reference === rows[0].predicted) return "diagonal";
  return rows.every(row => row.result === "full-as-part") ? "lenient" : "error";
}

const pathCount = rows => rows.reduce((count, row) => count + (row.count ?? 1), 0);

function confusionMatrix(title, granularity, scoped, base) {
  const rows = scoped.filter(row => row.result !== "empty-read");
  const total = pathCount(rows);
  const emptyReads = pathCount(scoped) - total;
  if (!scoped.length) return "";
  const rank = value => categoryOrder.includes(value) ? categoryOrder.indexOf(value) : categoryOrder.length;
  const categories = [...new Set(rows.flatMap(row => [row.reference, row.predicted]))]
    .sort((a, b) => rank(a) - rank(b) || a.localeCompare(b));
  const cellKey = (reference, predicted) => JSON.stringify([reference, predicted]);
  const cells = groupBy(rows, row => cellKey(row.reference, row.predicted));
  const maxByType = { diagonal: 0, error: 0, lenient: 0 };
  for (const found of cells.values()) {
    const type = matrixCellType(found);
    maxByType[type] = Math.max(maxByType[type], pathCount(found));
  }
  const cell = (reference, predicted) => {
    const found = cells.get(cellKey(reference, predicted));
    if (!found) return `<td class="zero">·</td>`;
    const type = matrixCellType(found);
    const count = pathCount(found);
    const intensity = 20 + 80 * Math.sqrt(count / maxByType[type]);
    const lenient = type === "lenient";
    const selection = base ? { kind: "confusion", granularity, reference, predicted, result: lenient ? "full-as-part" : "any", ...base } : null;
    const content = type === "diagonal" ? share(count, total) : shareLink(count, total, selection, lenient ? "lenient" : "err");
    return `<td class="${type}" style="background-color:color-mix(in oklab, white, ${matrixColors[type]} ${intensity}%)">${content}</td>`;
  };
  const errors = pathCount(rows.filter(row => isError(row.result)));
  const errorLabel = `${percent(total ? errors / total : null)} of paths have errors`;
  const emptyLabel = `${countFormat.format(emptyReads)} reads of empty files`;
  return `<h3>${title}: dataset ↓ recognizer →</h3>
    ${rows.length ? `<div class="table-scroll"><table class="matrix" aria-label="${title} confusion matrix"><tr><th></th>
      ${categories.map(c => `<th scope="col">${escapeHtml(c)}</th>`).join("")}</tr>
      ${categories.map(r => `<tr><th scope="row">${escapeHtml(r)}</th>${categories.map(p => cell(r, p)).join("")}</tr>`).join("")}</table></div>` : ""}
    <p class="hint">${errors ? `${base ? `<a class="err" href="${link({ kind: "confusion", granularity, ...base })}">${errorLabel}</a>` : errorLabel} · ${countFormat.format(errors)}` : ""}
    ${emptyReads ? `${base ? `<a href="${link({ kind: "confusion", granularity, result: "empty-read", ...base })}">${emptyLabel}</a>` : emptyLabel} are not counted.` : ""}</p>`;
}

// ---------- Errors ----------

function parseSelection(params) {
  const selection = {};
  for (const key of selectionKeys) if (params.has(key)) selection[key] = params.get(key);
  return selection;
}

function rowMatches(row, selection) {
  if (!inScope(row, selection)) return false;
  for (const key of ["granularity", "level", "value", "extension", "path", "reference", "predicted"]) {
    if (selection[key] !== undefined && row[key] !== selection[key]) return false;
  }
  if (selection.result === "any") return row.result !== "matched";
  return !selection.result || selection.result === "error" ? isError(row.result) : row.result === selection.result;
}

// The calls of the list, each with the rows that put the call in the list.
function listEntries(selection) {
  if (selection.kind === "all" || selection.kind === "unscored") {
    return calls.map((call, index) => ({ index, call }))
      .filter(({ call }) => callMatches(call, selection) && (selection.kind === "all" || !call.compared))
      .map(({ index, call }) => ({ index, call, rows: outcomeRows.filter(row => row.call === index && row.level === "path"
        && gitMatches(row.git, selection.git) && isError(row.result)) }));
  }
  const source = selection.kind === "confusion" ? confusionRows : outcomeRows;
  const groups = groupBy(source.filter(row => rowMatches(row, selection)), row => row.call);
  return [...groups].map(([index, rows]) => ({ index: Number(index), call: calls[index], rows })).sort((a, b) => a.index - b.index);
}

function describeSelection(selection) {
  if (selection.kind === "all") return "All calls";
  if (selection.kind === "unscored") return "Calls without a prediction";
  const parts = [];
  if (selection.kind === "confusion") {
    const matrix = selection.granularity === "coarse" ? "Families" : "Actions";
    parts.push(selection.reference ? `${matrix}: dataset ${selection.reference} → recognizer ${selection.predicted}`
      : selection.result === "empty-read" ? "Predicted reads of empty files" : `${matrix}: paths with errors`);
  } else {
    const result = { missed: "Missed", extra: "Extra", error: "Missed or extra",
      "full-as-part": "Full predicted as Part", "empty-read": "Predicted reads of empty files" }[selection.result ?? "error"];
    parts.push(`${result} · ${selection.level}${selection.value ? " " + selection.value : ""}`);
  }
  for (const key of ["agent", "tool", "git", "extension", "path"]) {
    if (!selection[key]) continue;
    const value = key === "agent" || key === "git" ? selection[key].split(",").join(", ") : selection[key];
    parts.push(`${key} ${value}`);
  }
  return parts.join(" · ");
}

function describeRow(row) {
  if (row.kind === "confusion") return `${row.reference} → ${row.predicted}`;
  if (row.result === "full-as-part") return `${row.value} → ${row.value.replace(".Full", ".Part")}`;
  if (row.result === "empty-read") return `${row.value} of empty file`;
  return `${row.result} ${row.value ?? "path"}`;
}

const callKey = call => `${call.agent}|${call.sessionId}|${call.callId}`;
const fileName = path => path.split(/[\\/]/).pop();

let entries = [], position = -1, selection = {}, requestNumber = 0, current = null, focusPaths = new Set();

function renderErrors(params) {
  selection = parseSelection(params);
  entries = listEntries(selection);
  const wanted = params.get("call");
  position = Math.max(0, entries.findIndex(entry => callKey(entry.call) === wanted));
  const errorCount = entries.reduce((sum, entry) => sum + entry.rows.length, 0);
  const isErrors = selection.kind !== "all" && selection.kind !== "unscored";
  $("list").innerHTML = `<div class="title"><strong>${escapeHtml(describeSelection(selection))}</strong>
      <span class="meta">${isErrors ? `${errorCount} in ` : ""}${entries.length} calls · j / k to move</span></div>` +
    entries.map((entry, i) => {
      const issues = entry.rows.slice(0, 4).map(row =>
        `<div class="issue"><span class="kind ${row.result}">${escapeHtml(describeRow(row))}</span><span title="${escapeHtml(row.path)}">${escapeHtml(fileName(row.path))}</span></div>`).join("");
      const more = entry.rows.length > 4 ? `<div class="meta">and ${entry.rows.length - 4} more</div>` : "";
      return `<a class="entry" data-entry="${i}" href="${linkTo(i)}"><div class="head"><span>${escapeHtml(entry.call.agent)} · ${escapeHtml(entry.call.tool)}</span>
        <span class="meta">${entry.call.compared ? "" : "no prediction"}</span></div>${issues}${more}</a>`;
    }).join("");
  if (!entries.length) {
    $("detail").innerHTML = `<p class="meta">No calls match.</p>`;
    return;
  }
  showEntry();
}

function linkTo(i) {
  const params = new URLSearchParams(location.hash.slice(location.hash.indexOf("?") + 1));
  params.set("call", callKey(entries[i].call));
  return "#errors?" + params;
}

function move(step) {
  if (!entries.length) return;
  const next = (position + step + entries.length) % entries.length;
  history.replaceState(null, "", linkTo(next));
  position = next;
  showEntry();
}

async function showEntry() {
  $("list").querySelectorAll(".entry").forEach(item => item.classList.toggle("current", Number(item.dataset.entry) === position));
  $("list").querySelector(".entry.current")?.scrollIntoView({ block: "nearest" });
  const entry = entries[position];
  focusPaths = new Set(entry.rows.map(row => row.path));
  const request = ++requestNumber;
  const params = new URLSearchParams({ run: shownRun, agent: entry.call.agent, sessionId: entry.call.sessionId, callId: entry.call.callId });
  const response = await fetch("/api/call?" + params);
  if (request !== requestNumber) return;
  if (!response.ok) { $("detail").innerHTML = `<p class="meta">The call is not in the dataset any more. Reload.</p>`; return; }
  current = await response.json();
  if (request !== requestNumber) return;
  for (const path of current.paths) path.differs = path.outcomes.some(outcome => isDifference(outcome.result));
  renderCall();
}

function actionList(actions) {
  if (!actions?.length) return `<span class="meta" aria-label="No entry">—</span>`;
  return actions.map(action => {
    const family = action?.startsWith("Read.") ? "Read" : action?.startsWith("Write.") ? "Write" : "none";
    return `<div class="action ${family}">${escapeHtml(action ?? "Path only")}</div>`;
  }).join("");
}

function evidence(labels) {
  return labels.map(label => {
    const sources = [...(label.accesses ?? [])];
    if (label.mentioned) sources.push("mention");
    const samples = (label.samples ?? []).map(escapeHtml).join("<br>");
    const size = label.size === 0 ? " · empty file" : label.evidence === 0 && label.size > 0 ? " · no evidence lines in the file" : "";
    const toolResult = label.action?.startsWith("Write.") ? "write confirmed by the tool" : "image returned by the tool";
    const detail = label.basis === "toolresult" ? toolResult : `${label.matched}/${label.evidence} lines${size}`;
    return `<div>${escapeHtml(label.action ?? "Path only")} · ${detail}
       ${sources.length ? " · " + escapeHtml(sources.join(", ")) : ""}</div>
       ${samples ? `<div class="samples">${samples}</div>` : ""}`;
  }).join("");
}

function renderCall() {
  const differing = current.paths.filter(path => path.differs).length;
  const result = !current.compared ? "No prediction for this call" :
    differing ? `${differing} of ${current.paths.length} paths differ` : "Dataset and recognizer agree";
  $("detail").innerHTML = `
    <div class="call-head">
      <h2>${escapeHtml(current.agent)} · ${escapeHtml(current.tool)} <span class="meta">${position + 1} of ${entries.length}</span></h2>
      <span class="toolbar"><button id="previous">Previous</button><button id="next">Next</button>
      <a href="${escapeHtml(linkTo(position))}">Link to this call</a></span>
    </div>
    <p class="meta">${escapeHtml(current.sessionId)} · ${escapeHtml(current.callId)}<br>
      Working directory ${escapeHtml(current.cwd)} · ${current.accessedFiles} accessed files · ${escapeHtml(current.started)}</p>
    <div class="toolbar">
      <strong>${result}</strong>
      ${current.compared ? '<label><input id="show-matches" type="checkbox"> Show matching paths</label>' : ""}
      <input id="path-filter" type="search" style="font:inherit;font-size:15px;padding:3px 8px;border:1px solid #c9c9c9;border-radius:4px" aria-label="Filter paths" placeholder="Filter paths">
    </div>
    <div id="paths"></div>
    <p class="hint">A red mark shows the paths of the selected errors. Select a path to highlight its dataset evidence and the lines that name the file.</p>
    <div class="legend meta"><span class="l-read">read evidence</span><span class="l-write">write evidence</span><span class="l-mention">names the selected file</span></div>
    <div class="transcript-panels">
      <div><h3>Input</h3><pre id="input"></pre></div>
      <div><h3>Output</h3><pre id="output"></pre></div>
    </div>`;
  $("previous").onclick = () => move(-1);
  $("next").onclick = () => move(1);
  if ($("show-matches")) $("show-matches").onchange = () => renderPaths(selectedPath);
  $("path-filter").oninput = () => renderPaths(selectedPath);
  const first = current.paths.find(path => focusPaths.has(path.path) && path.labelIndexes.length)
    ?? current.paths.find(path => focusPaths.has(path.path));
  renderPaths(first?.path ?? null);
}

let selectedPath = null;

function renderPaths(pathToSelect) {
  selectedPath = pathToSelect;
  const includeMatches = $("show-matches")?.checked ?? true;
  const search = $("path-filter").value.trim().toLowerCase();
  const rank = path => focusPaths.has(path.path) ? 0 : path.differs ? 1 : 2;
  const rows = [...current.paths].sort((a, b) => rank(a) - rank(b));
  const visible = rows.filter(path => (includeMatches || path.differs || focusPaths.has(path.path) || path.path === selectedPath)
    && path.path.toLowerCase().includes(search));
  const emptyMessage = !rows.length ? "No file paths recorded." :
    !search && !includeMatches ? "Enable Show matching paths to see these files." : "No paths match the filter.";
  $("paths").innerHTML = visible.length
    ? `<table class="comparison"><thead><tr><th>Path</th><th>Dataset</th>${current.compared ? "<th>Recognizer</th>" : ""}<th>Dataset evidence</th></tr></thead>
      <tbody>${visible.map(path => `<tr class="${focusPaths.has(path.path) ? "focus" : ""} ${path.path === selectedPath ? "selected" : ""}">
        <td class="path"><button class="path-select" data-path="${escapeHtml(path.path)}" aria-pressed="${path.path === selectedPath}">${escapeHtml(path.path)}</button>
          <div class="meta">${escapeHtml(path.git ?? "git state unknown")}</div></td>
        <td>${actionList(path.dataset)}</td>${current.compared ? `<td>${actionList(path.recognizer)}</td>` : ""}
        <td>${evidence(path.labelIndexes.map(index => current.labels[index]))}</td></tr>`).join("")}</tbody></table>`
    : `<p class="meta">${emptyMessage}</p>`;
  $("paths").querySelectorAll(".path-select").forEach(button => button.onclick = () =>
    renderPaths(selectedPath === button.dataset.path ? null : button.dataset.path));
  $("paths").querySelector("tr.selected")?.scrollIntoView({ block: "nearest" });
  const path = current.paths.find(item => item.path === selectedPath);
  showText(path ? path.labelIndexes : null, path?.path);
}

// Each label stores the indexes of the call text lines that matched the file:
// output lines for reads, input lines for writes. Without a selection the page
// marks the lines of all labels.
function lineMarks(labels, which) {
  // Line index -> { families, files }. The files go to the hover hint of the line.
  const marks = new Map();
  for (const label of labels) {
    if (!label.action || label.text !== which) continue;
    const family = label.action.split(".")[0];
    for (const [first, last] of label.lines ?? [])
      for (let i = first; i <= last; i++) {
        if (!marks.has(i)) marks.set(i, { families: new Set(), files: new Set() });
        marks.get(i).families.add(family);
        marks.get(i).files.add(`${label.action}  ${label.path}`);
      }
  }
  return marks;
}

function renderText(text, labels, which, name) {
  const lines = String(text ?? "").split("\n");
  const marks = lineMarks(labels, which);
  const needle = name?.toLowerCase();
  return lines.map((line, i) => {
    const found = marks.get(i);
    const classes = found ? [...found.families] : [];
    if (needle && line.toLowerCase().includes(needle)) classes.push("mention");
    const hint = found ? ` title="${escapeHtml([...found.files].join("\n"))}"` : "";
    return `<span class="line ${classes.join(" ")}"${hint}>${escapeHtml(line) || " "}</span>`;
  }).join("");
}

function showText(indexes, path) {
  const labels = indexes === null ? current.labels : indexes.map(index => current.labels[index]);
  const name = path ? fileName(path) : null;
  $("input").innerHTML = renderText(current.input, labels, "input", name);
  $("output").innerHTML = renderText(current.output, labels, "output", name);
  for (const id of ["input", "output"]) {
    const pane = $(id);
    const first = indexes === null ? null : pane.querySelector(".line.Read, .line.Write, .line.mention");
    pane.scrollTop = first ? Math.max(0, first.offsetTop - 8) : 0;
  }
}

// ---------- Navigation ----------

function route() {
  const id = runInAddress();
  if (pendingRun === id) return;
  if (pendingRun !== undefined || shownRun !== id) {
    loadRun(id);
    return;
  }
  if (loadFailed) return;
  const hash = location.hash;
  const errors = !savedSummary && hash.startsWith("#errors");
  $("overview").hidden = errors;
  $("errors").hidden = !errors;
  if (errors) renderErrors(new URLSearchParams(hash.slice(hash.indexOf("?") + 1)));
  else renderOverview();
}

window.addEventListener("hashchange", route);
window.addEventListener("popstate", route);
document.addEventListener("keydown", event => {
  if ($("errors").hidden || event.target.matches("input, select, textarea") || event.ctrlKey || event.metaKey || event.altKey) return;
  if (event.key === "j") move(1);
  if (event.key === "k") move(-1);
  if (event.key === "Escape") location.hash = "#overview";
});
$("run").onchange = event => {
  history.pushState(null, "", runAddress(event.target.value, "#overview"));
  route();
};
$("reload").onclick = () => loadRun(runInAddress(), true);

route();
</script>
</body>
</html>
""";
}
