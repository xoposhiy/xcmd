// @implements TraceStoryFiles
// Each pair records the distinct production files tagged with both stories.
export function buildRelationships({stories, matrixFiles}) {
  const production = new Set(matrixFiles);
  const files = new Map();
  const pairs = [];
  const byStory = new Map();
  for (const {story, epic} of stories) {
    const paths = new Set(story.implements.map(file => file.path).filter(path => production.has(path)));
    const item = {id: story.id, epic, paths};
    byStory.set(item.id, item);
    const matches = new Map();
    for (const path of paths) {
      if (!files.has(path)) files.set(path, {path, stories: [], pairs: []});
      const file = files.get(path);
      for (const other of file.stories) {
        if (!matches.has(other)) matches.set(other, []);
        matches.get(other).push(path);
      }
      file.stories.push(item);
    }
    for (const [other, shared] of matches) {
      const union = other.paths.size + paths.size - shared.length;
      const pair = {a: other, b: item, shared, union, overlap: shared.length / union,
        crossEpic: other.epic.id !== epic.id};
      pairs.push(pair);
      for (const path of shared) files.get(path).pairs.push(pair);
    }
  }
  pairs.sort((x, y) => y.overlap - x.overlap || y.shared.length - x.shared.length ||
    x.a.id.localeCompare(y.a.id) || x.b.id.localeCompare(y.b.id));
  return {pairs, files, byStory};
}

export function fileBridges(files, crossEpic) {
  const rows = [];
  for (const file of files.values()) {
    const pairs = crossEpic ? file.pairs.filter(pair => pair.crossEpic) : file.pairs;
    if (!pairs.length) continue;
    const lost = pairs.filter(pair => pair.shared.length === 1).length;
    rows.push({file, pairs, lost});
  }
  return rows.sort((x, y) => y.lost - x.lost || y.pairs.length - x.pairs.length ||
    x.file.path.localeCompare(y.file.path));
}

export function epicGroups(pairs) {
  const groups = new Map();
  for (const pair of pairs) {
    const epics = [pair.a.epic, pair.b.epic].sort((a, b) => a.order - b.order);
    const key = epics.map(epic => epic.id).join('/');
    if (!groups.has(key)) groups.set(key, {key, epics, pairs: [], lost: 0});
    const group = groups.get(key);
    group.pairs.push(pair);
    if (pair.shared.length === 1) group.lost++;
  }
  return [...groups.values()].sort((x, y) => y.lost - x.lost || y.pairs.length - x.pairs.length ||
    x.key.localeCompare(y.key));
}
