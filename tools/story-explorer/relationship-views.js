// @implements TraceStoryFiles
import {choices, element, link, reportHeading, reportHref, sourceLink} from './ui.js';
import {buildRelationships, epicGroups, fileBridges} from './relationships.js';

const snapshots = new WeakMap();
const pageSize = 5;
const basename = path => path.split('/').at(-1);
const count = (n, unit) => `${n} ${unit}${n === 1 ? '' : 's'}`;
const pairName = pair => `${pair.a.id} × ${pair.b.id}`;
const pairParams = pair => ({a: pair.a.id, b: pair.b.id});
const pairHref = (pair, scope) => reportHref('overlap', {scope, ...pairParams(pair)});

function model(data) {
  if (!snapshots.has(data)) snapshots.set(data, buildRelationships(data));
  return snapshots.get(data);
}

function frame(title, description, report, scope, context = {}) {
  const section = element('section', '', 'relations');
  const controls = element('div', '', 'report-controls');
  controls.append(choices('Story pairs', {cross: 'Across epics', all: 'All pairs'}, scope,
    value => reportHref(report, {scope: value, ...context})));
  const layout = element('div', '', 'relation-layout');
  const list = element('section', '', 'relation-list');
  const detail = element('section', '', 'relation-detail');
  layout.append(list, detail);
  section.append(reportHeading(title, description), controls, layout);
  return {section, controls, list, detail};
}

function selector(label, options, current, change) {
  const wrapper = element('label', label, 'relation-select');
  const select = element('select');
  for (const [value, name] of options) select.add(new Option(name, value));
  select.value = current;
  select.addEventListener('change', () => change(select.value));
  wrapper.append(select);
  return wrapper;
}

// Keep the chosen result on screen, including when it came from another report.
function resultList(node, title, rows, selected, describe, href) {
  node.append(element('h3', title));
  const start = Math.floor(rows.indexOf(selected) / pageSize) * pageSize;
  for (const row of rows.slice(start, start + pageSize)) {
    const [title, detail] = describe(row);
    const entry = link('', href(row), 'relation-result');
    entry.append(element('strong', title), element('span', detail));
    if (row === selected) entry.setAttribute('aria-current', 'true');
    node.append(entry);
  }
  const paging = element('nav', '', 'relation-paging');
  paging.setAttribute('aria-label', title + ' pages');
  if (start) paging.append(link('Previous', href(rows[start - pageSize])));
  paging.append(element('span', `${start + 1}–${Math.min(start + pageSize, rows.length)} of ${rows.length}`));
  if (start + pageSize < rows.length) paging.append(link('Next', href(rows[start + pageSize])));
  node.append(paging);
}

function empty(frame, message) {
  frame.list.hidden = true;
  frame.detail.append(element('p', message, 'empty'));
  return frame.section;
}

function stale(node) {
  node.append(element('p', 'The saved selection is outside the current map or filter. Showing the first match.', 'empty'));
}

function fileGroup(title, paths, files, scope, shared) {
  const group = element('section', '', 'relation-files');
  group.append(element('h4', `${title} · ${paths.length}`));
  if (!paths.length) group.append(element('p', 'None', 'empty'));
  for (const path of paths) {
    const row = element('div', '', 'relation-file');
    const name = sourceLink(basename(path), path);
    name.title = path + ' · Open source';
    const description = element('span', path.slice(0, path.lastIndexOf('/')), 'relation-directory');
    row.append(name, description);
    if (shared) row.append(link(`${files.get(path).stories.length} stories · Inspect bridge →`,
      reportHref('bridges', {scope, path}), 'relation-drill'));
    group.append(row);
  }
  return group;
}

// The two tracks share one column per distinct file, in the same order.
function tracks(pair, left, shared, right) {
  const chart = element('div', '', 'overlap-tracks');
  for (const [story, side] of [[pair.a, 'a'], [pair.b, 'b']]) {
    const row = element('div', '', 'overlap-track');
    const unique = side === 'a' ? left.length : right.length;
    row.append(link(story.id, '#story=' + story.id), element('span', count(unique + shared.length, 'file')));
    const strip = element('div', '', 'track-strip');
    for (const [paths, kind] of [[left, 'a'], [shared, 'both'], [right, 'b']]) {
      for (const path of paths) {
        if (kind === 'both' || kind === side) {
          const cell = sourceLink('', path, 'cell-' + kind);
          cell.setAttribute('aria-label', story.id + ' · ' + path);
          cell.title = path;
          strip.append(cell);
        } else {
          strip.append(element('i'));
        }
      }
    }
    row.append(strip);
    chart.append(row);
  }
  return chart;
}

function reachControls(pair, files, limit, href) {
  const nav = element('nav', '', 'reach-controls');
  nav.setAttribute('aria-label', 'Maximum stories per file');
  for (const [max, label] of [[Infinity, 'All files'], [5, 'Up to 5 stories per file'], [2, 'Up to 2 stories per file']]) {
    const n = pair.shared.filter(path => files.get(path).stories.length <= max).length;
    const option = link('', href(max), 'reach-choice');
    const bar = element('span', '', 'reach-track');
    const fill = element('i');
    fill.style.width = `${100 * n / pair.shared.length}%`;
    bar.append(fill);
    option.append(element('span', label), element('strong', `${n} shared`), bar);
    if (max === limit) option.setAttribute('aria-current', 'true');
    nav.append(option);
  }
  return nav;
}

export function renderOverlap(data, selected) {
  const {pairs, files, byStory} = model(data);
  const scope = selected.scope === 'all' ? 'all' : 'cross';
  const focus = byStory.has(selected.focus) ? selected.focus : '';
  const context = focus ? {focus} : {};
  const view = frame('Story overlap', 'Each column is one production file under src/. Select a filled cell to read its source.',
    'overlap', scope, context);
  const options = [...byStory.keys()].sort().map(id => [id, id]);
  view.controls.append(selector('Focus story', [['', 'Any story'], ...options], focus,
    id => { location.hash = reportHref('overlap', id ? {scope, focus: id} : {scope}); }));
  const rows = pairs.filter(pair => (scope === 'all' || pair.crossEpic) && (!focus || pair.a.id === focus || pair.b.id === focus));
  if (!rows.length) return empty(view, 'No story pairs share production files in this selection.');
  const match = rows.find(pair => pair.a.id === selected.a && pair.b.id === selected.b);
  const pair = match || rows[0];
  if ((!match && (selected.a || selected.b)) || (selected.focus && !focus)) stale(view.detail);
  resultList(view.list, 'Closest file sets', rows, pair, row => [pairName(row),
    `${row.shared.length} of ${count(row.union, 'file')} shared · ${Math.round(row.overlap * 100)}%`],
    row => reportHref('overlap', {scope, ...context, ...pairParams(row)}));
  const limit = ['5', '2'].includes(selected.limit) ? Number(selected.limit) : Infinity;
  const visible = path => files.get(path).stories.length <= limit;
  const byReach = (a, b) => files.get(a).stories.length - files.get(b).stories.length || a.localeCompare(b);
  const left = [...pair.a.paths].filter(path => visible(path) && !pair.b.paths.has(path)).sort(byReach);
  const shared = pair.shared.filter(visible).sort(byReach);
  const right = [...pair.b.paths].filter(path => visible(path) && !pair.a.paths.has(path)).sort(byReach);
  view.detail.append(element('p', pair.a.epic.title + ' / ' + pair.b.epic.title, 'relation-context'),
    element('h3', pairName(pair), 'relation-title'),
    reachControls(pair, files, limit, max => reportHref('overlap', {scope, ...context, ...pairParams(pair),
      ...(max === Infinity ? {} : {limit: max})})),
    element('h4', `${shared.length} of ${count(left.length + shared.length + right.length, 'distinct file')} shared`),
    tracks(pair, left, shared, right));
  const evidence = element('div', '', 'overlap-evidence');
  evidence.append(fileGroup('Both stories', shared, files, scope, true),
    fileGroup(pair.a.id + ' only', left, files, scope, false),
    fileGroup(pair.b.id + ' only', right, files, scope, false));
  view.detail.append(evidence);
  return view.section;
}

function bridgeBar(lost, total) {
  const strip = element('div', '', 'bridge-strip');
  strip.setAttribute('aria-hidden', 'true');
  for (const [n, kind] of [[lost, 'lost'], [total - lost, 'kept']]) {
    if (!n) continue;
    const segment = element('span', '', 'bridge-' + kind);
    segment.style.flexGrow = n;
    strip.append(segment);
  }
  return strip;
}

function examples(title, pairs, scope) {
  const group = element('section', '', 'bridge-examples');
  group.append(element('h4', `${title} · ${pairs.length}`));
  const more = element('details');
  more.append(element('summary', `Show ${pairs.length - 3} more`));
  if (!pairs.length) group.append(element('p', 'None', 'empty'));
  for (const [index, pair] of pairs.entries()) {
    const item = link(pairName(pair), pairHref(pair, scope));
    (index < 3 ? group : more).append(item);
  }
  if (pairs.length > 3) group.append(more);
  return group;
}

function boundaryDetail(row, scope, key) {
  const groups = epicGroups(row.pairs);
  const current = groups.find(group => group.key === key) || groups[0];
  const section = element('section', '', 'bridge-boundary');
  section.append(element('h4', 'Which epics meet here?'));
  const chart = element('nav', '', 'boundary-chart');
  chart.setAttribute('aria-label', 'Epic pairs by pairs lost');
  const max = Math.max(...groups.map(group => group.pairs.length));
  const more = element('details');
  const visible = new Set([...groups.slice(0, 3), current]);
  more.append(element('summary', `Show ${groups.length - visible.size} more epic pairs`));
  for (const group of groups) {
    const label = [...new Set(group.epics.map(epic => epic.id))].join(' × ');
    const entry = link('', reportHref('bridges', {scope, path: row.file.path, group: group.key}), 'boundary-row');
    const bar = bridgeBar(group.lost, group.pairs.length);
    bar.style.width = `${100 * group.pairs.length / max}%`;
    const track = element('span', '', 'boundary-track');
    track.append(bar);
    entry.append(element('span', label), track, element('span', `${group.lost} of ${group.pairs.length} lost`));
    if (group === current) entry.setAttribute('aria-current', 'true');
    (visible.has(group) ? chart : more).append(entry);
  }
  if (groups.length > visible.size) chart.append(more);
  const evidence = element('div', '', 'bridge-evidence');
  evidence.append(examples('Only this file', current.pairs.filter(pair => pair.shared.length === 1), scope),
    examples('Other shared files', current.pairs.filter(pair => pair.shared.length > 1), scope));
  section.append(chart, element('h4', [...new Set(current.epics.map(epic => epic.title))].join(' × ')), evidence);
  return section;
}

export function renderBridges(data, selected) {
  const {files} = model(data);
  const scope = selected.scope === 'all' ? 'all' : 'cross';
  const rows = fileBridges(files, scope === 'cross');
  const view = frame('File bridges', 'See which story pairs lose their last shared production file when one file is left out of the map.',
    'bridges', scope, selected.path ? {path: selected.path} : {});
  if (!rows.length) return empty(view, 'No files connect story pairs in this selection.');
  const match = rows.find(row => row.file.path === selected.path);
  const row = match || rows[0];
  if (selected.path && !match) stale(view.detail);
  const href = row => reportHref('bridges', {scope, path: row.file.path});
  const options = rows.map(row => [row.file.path, row.file.path]).sort((a, b) => a[0].localeCompare(b[0]));
  view.controls.append(selector('Inspect file', options, row.file.path,
    path => { location.hash = reportHref('bridges', {scope, path}); }));
  resultList(view.list, 'Most pairs lost', rows, row, item => [basename(item.file.path),
    `${item.lost} of ${count(item.pairs.length, 'pair')} lost`], href);
  const {file, pairs, lost} = row;
  const legend = element('div', '', 'bridge-legend');
  legend.append(element('span', `${lost} lose their only shared file`, 'lost-key'),
    element('span', `${pairs.length - lost} still share another file`, 'kept-key'));
  view.detail.append(element('p', file.path.slice(0, file.path.lastIndexOf('/')), 'relation-context'),
    element('h3', basename(file.path), 'relation-title'), sourceLink('Open source ↗', file.path),
    element('h4', `${count(pairs.length, 'story pair')} share this file`, 'bridge-total'),
    bridgeBar(lost, pairs.length), legend, boundaryDetail(row, scope, selected.group));
  return view.section;
}
