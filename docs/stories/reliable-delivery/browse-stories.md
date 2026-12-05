---
title: "Browse stories"
---

As a developer, I want to browse epics and their user stories in reading order so that
I can learn the product and find the need behind a change.

### Implementation decisions

- Keep the epic/story catalogue as the LivingDoc. Archive older documents as historical
  ChangeDocs with an AGENTS.md explaining that they do not define current behavior.
  Source: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 1](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-1).

- Give each epic a directory with a `README.md` and each story its own Markdown
  file. Use dash-case IDs and keep structured fields in YAML front matter.
  Keep `role` for product-user and developer needs. Let Steller build the
  catalogue from paths and order stories by `depends_on`, then by title when
  dependencies allow either order.
  Codex session ID `01a245f2-33e8-7e10-9c92-8cecece1ab0d`.

- Keep the short classic user-story formula as the main description. Store explicitly
  agreed implementation decisions separately; needs change less often than
  implementation choices, which can remain experimental.
  Source: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 2](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-2).

- Reuse an existing story with unchanged wording without asking the user to confirm it.
  Codex session ID `01a20024-3466-7680-b829-784bc0a74a0a`.

- Put guidance needed for all work in AGENTS.md and link to separate files under docs
  for occasional processes. Prefer goals, agent judgment and briefly justified agreed
  rules over micromanagement.
  Source: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 2](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-2).

- Use a small web explorer that reads the catalogue and source map, expands epics to
  their stories and shows the related implementation files.
  Source: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 1](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-1).

- Use larger, higher-contrast text and compact spacing in Story Explorer so the
  catalogue and reports are easier to read.
  Codex session ID `01a1ee05-92a1-7883-94d6-647f83318fc3`.

- Develop Story Explorer in the separate Steller repository. Serve it locally
  and include a setup guide for adding a story map to another repository.
  Codex session ID `01a245f2-33e8-7e10-9c92-8cecece1ab0d`.

- Keep condensed project session transcripts under docs: user prompts, final agent
  replies and edited-file lists when available. Omit command and tool-call logs from
  this documentation source.
  Source: [2026-11-17T22-22-21-01a1eb63-aeab-7531-92f3-de6b1d125c93.md → Turn 1](../../codex-sessions/2026-11-17T22-22-21-01a1eb63-aeab-7531-92f3-de6b1d125c93.md#turn-1).

- Record each implementation decision the user explicitly states or accepts in the
  relevant story. Include the Codex session ID when recording the decision and link to
  the relevant turn when the export is available.
  Codex session ID `01a1ebb3-eaeb-76e2-aaa4-27311890b241`.

### Previous catalogue layout

- Use one Markdown file per epic with front matter, semantic word-based IDs, and a
  logical reading order for epics and their stories. Later stories may rely on earlier
  context. Include developer stories as well as product-user stories.
  Source: [2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md → Turn 2](../../codex-sessions/2026-11-17T20-42-24-01a1eb08-2f67-7ae0-a7bb-5dbfa98f5c49.md#turn-2).
