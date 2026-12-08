// The same sample session drives all three prototypes.
const paths = {
  instructions: "AGENTS.md",
  catalog: "docs/stories/README.md",
  story: "docs/stories/coding-agents/inspect-agent-session.md",
  window: "src/Xcmd.Desktop/Features/Viewer/Inspector/SessionInspectorWindow.cs",
  list: "src/Xcmd.Desktop/Features/Panels/AgentSessionView.Loading.cs",
  session: "src/Xcmd.Core/AgentSession.cs",
};

const events = [
  {
    id: "root", time: "00:02", kind: "discovery", action: "List",
    label: "List repository root", target: "xcmd/",
    command: "Get-ChildItem -Name",
    output: "docs\nsrc\ntests\nAGENTS.md",
  },
  {
    id: "instructions", time: "00:09", kind: "docs", action: "Read",
    path: paths.instructions,
    command: "Get-Content -LiteralPath AGENTS.md",
    output: "Start with the epics and user stories (docs/stories/README.md).",
  },
  {
    id: "catalog", time: "00:17", kind: "docs", action: "Read",
    path: paths.catalog,
    command: `Get-Content -LiteralPath ${paths.catalog}`,
    output: "Each epic directory contains its description in README.md and one Markdown file per user story.",
  },
  {
    id: "story", time: "00:28", kind: "docs", action: "Read",
    path: paths.story,
    command: `Get-Content -LiteralPath ${paths.story}`,
    output: "Press F3 on a selected agent session to open the session inspector.",
  },
  {
    id: "search", time: "00:41", kind: "discovery", action: "Search",
    label: "Find inspector and session files", target: "src/",
    command: 'rg --files src | rg "SessionInspectorWindow|AgentSession"',
    output: [paths.window, paths.list, paths.session].join("\n"),
  },
  {
    id: "window", time: "00:52", kind: "source", action: "Read",
    path: paths.window,
    command: `Get-Content -LiteralPath ${paths.window} -TotalCount 95`,
    output: "internal sealed class SessionInspectorWindow : Window\n...\nOpened += async (_, _) => await LoadAsync();",
  },
  {
    id: "list", time: "01:07", kind: "source", action: "Read",
    path: paths.list,
    command: `Get-Content -LiteralPath ${paths.list} -TotalCount 70`,
    output: "internal Task LoadAsync(IAgentSessions reader, SessionAgent? filter, bool active)",
  },
  {
    id: "session", time: "01:15", kind: "source", action: "Read",
    path: paths.session,
    command: `Get-Content -LiteralPath ${paths.session} -TotalCount 60`,
    output: "public sealed record AgentSession(SessionAgent Agent, Guid Id, string Topic, string Directory, DateTimeOffset Updated)",
  },
  {
    id: "window-return", time: "01:24", kind: "source", action: "Read",
    path: paths.window,
    command: `Select-String -LiteralPath ${paths.window} -Pattern OpenFor -Context 1,4`,
    output: "internal void OpenFor(Window owner, InspectorHandoff? saved = null)",
    note: "The story gives me the F3 behavior. SessionInspectorWindow.cs shows where the window opens and starts loading. AgentSessionView.Loading.cs is where the session list loads.",
  },
];

const inspector = document.querySelector("#inspector");
const sessionList = document.querySelector("#session-list");
const openButton = sessionList.querySelector("[data-open]");
const closeButton = inspector.querySelector("[data-close]");
const evidence = inspector.querySelector("[data-evidence]");
const firstSteps = events.slice(0, 2);

function node(tag, className, content) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (content) element.textContent = content;
  return element;
}

function fileName(path) {
  return path.split("/").at(-1);
}

function eventName(event) {
  return event.label ?? fileName(event.path);
}

function reviewItem(element, name) {
  element.dataset.review = name;
  return element;
}

function pick(value, ...content) {
  const button = node("button", "pick");
  button.type = "button";
  button.dataset.pick = value;
  button.setAttribute("aria-pressed", "false");
  button.append(...content);
  return button;
}

function markSelected(value) {
  for (const button of inspector.querySelectorAll("[data-pick]")) {
    const active = button.dataset.pick === value;
    button.setAttribute("aria-pressed", String(active));
    button.closest("tr")?.toggleAttribute("data-current", active);
  }
}

function agentNote(event) {
  const note = node("div", "recorded-note");
  note.append(node("span", "", `Agent note at ${event.time}`), node("blockquote", "", event.note));
  return note;
}

function record(event, heading, expanded = true) {
  const element = reviewItem(node("div", "record"), "recorded-call");
  element.append(node("p", "record-heading", heading));
  const command = node("details");
  command.append(node("summary", "", "Recorded command"), node("pre", "", event.command));
  if (expanded) {
    element.append(node("p", "muted record-output", "Recorded output excerpt"), node("pre", "", event.output), command);
  } else {
    const disclosure = node("details");
    disclosure.append(node("summary", "", "Recorded output excerpt"), node("pre", "", event.output));
    element.append(disclosure, command);
  }
  if (event.note) element.append(agentNote(event));
  return element;
}

function showEvent(event) {
  markSelected(event.id);
  evidence.replaceChildren(
    node("p", "evidence-title", eventName(event)),
    node("p", "path", event.path ?? event.target),
    record(event, `${event.time} elapsed · ${event.action} · PowerShell`),
  );
}

function setInspectorOpen(open) {
  inspector.hidden = !open;
  sessionList.hidden = open;
  if (open) closeButton.focus();
  else openButton.focus();
}

openButton.addEventListener("click", () => setInspectorOpen(true));
closeButton.addEventListener("click", () => setInspectorOpen(false));
document.addEventListener("keydown", event => {
  if (event.key === "F3") {
    event.preventDefault();
    if (inspector.hidden) setInspectorOpen(true);
  } else if (event.key === "Escape" && !inspector.hidden) {
    event.preventDefault();
    setInspectorOpen(false);
  }
});

const readsByPath = new Map();
for (const event of events) {
  if (!event.path) continue;
  if (!readsByPath.has(event.path)) readsByPath.set(event.path, []);
  readsByPath.get(event.path).push(event);
}

function renderHistory() {
  const rows = document.querySelector("#history-rows");
  const filter = document.querySelector("#step-filter");
  let selected = events[0];

  function updateRows() {
    const visible = filter.value === "all" ? events : events.filter(event => event.kind === filter.value);
    if (!visible.includes(selected)) selected = visible[0];
    rows.replaceChildren(...visible.map(event => {
      const row = reviewItem(node("tr"), "session-step");
      const target = node("td");
      const button = pick(event.id, node("span", "", eventName(event)));
      row.addEventListener("click", () => {
        selected = event;
        showEvent(event);
      });
      target.append(button);
      row.append(node("td", "time", event.time), node("td", "", event.action), target);
      return row;
    }));
    showEvent(selected);
  }

  filter.addEventListener("change", updateRows);
  updateRows();
}

function eventListItem(event) {
  const item = reviewItem(node("li"), "session-step");
  const button = pick(event.id, node("span", "", eventName(event)), node("span", "time muted", event.time));
  button.addEventListener("click", () => {
    showEvent(event);
    const laterNote = readsByPath.get(event.path)?.find(read => read.id !== event.id && read.note);
    if (laterNote) evidence.append(agentNote(laterNote));
  });
  item.append(button);
  return item;
}

function renderGuide() {
  const firstReads = [...readsByPath.values()].map(reads => reads[0]);
  document.querySelector("#start-steps").append(...firstSteps.map(eventListItem));
  document.querySelector("#doc-steps").append(...firstReads.filter(event => event.kind === "docs").map(eventListItem));
  document.querySelector("#source-steps").append(...firstReads.filter(event => event.kind === "source").map(eventListItem));
  showEvent(events[0]);
}

function renderMap() {
  const heading = document.querySelector("#file-evidence-title");
  const folders = new Map();
  for (const path of readsByPath.keys()) {
    const parts = path.split("/");
    let entries = folders;
    for (const part of parts.slice(0, -1)) {
      if (!entries.has(part)) entries.set(part, new Map());
      entries = entries.get(part);
    }
    entries.set(parts.at(-1), path);
  }

  function showFile(path) {
    const reads = readsByPath.get(path);
    heading.textContent = "Selected file";
    markSelected(path);
    const count = reads.length === 1 ? "1 read" : `${reads.length} reads`;
    evidence.replaceChildren(
      node("p", "evidence-title", fileName(path)),
      node("p", "path", path),
      node("p", "evidence-meta", `First read at ${reads[0].time} · ${count}`),
      ...reads.map((event, index) => record(event, `Read at ${event.time} · PowerShell`, index === 0)),
    );
  }

  function fileTree(entries) {
    const list = node("ul", "tree-list");
    for (const [name, entry] of entries) {
      if (typeof entry === "string") {
        const item = reviewItem(node("li"), "file");
        const total = readsByPath.get(entry).length;
        const button = pick(entry, node("span", "", name), node("span", "read-count", total === 1 ? "1 read" : `${total} reads`));
        button.addEventListener("click", () => showFile(entry));
        item.append(button);
        list.append(item);
      } else {
        const item = reviewItem(node("li"), "folder");
        const folder = node("details", "tree-folder");
        folder.open = true;
        let label = name;
        let children = entry;
        while (children.size === 1 && children.values().next().value instanceof Map) {
          const [child, childEntries] = children.entries().next().value;
          label += `/${child}`;
          children = childEntries;
        }
        folder.append(node("summary", "", label), fileTree(children));
        item.append(folder);
        list.append(item);
      }
    }
    return list;
  }

  document.querySelector("#file-tree").append(fileTree(folders));
  const openingItems = firstSteps.map(event => {
    const item = reviewItem(node("li"), "opening-step");
    const button = pick(event.id, node("span", "time muted", event.time), node("span", "", eventName(event)));
    button.addEventListener("click", () => {
      if (event.path) {
        showFile(event.path);
      } else {
        heading.textContent = "Selected step";
        showEvent(event);
      }
    });
    item.append(button);
    return item;
  });
  document.querySelector("#opening-steps").append(...openingItems);
  showFile(paths.window);
}

const render = {
  history: renderHistory,
  guide: renderGuide,
  map: renderMap,
};
render[inspector.dataset.view]();
