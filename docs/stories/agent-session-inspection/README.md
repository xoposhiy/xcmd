---
title: "Inspect agent sessions"
role: user
depends_on:
  - coding-agents
---

As a user, I want to see how an agent did a task in a session so that I can
make agents work more efficiently, improve the quality of their work and
learn how the project is organized.

- Efficiency: find failed and repeated tool calls, extra reads, and the
  context and API cost spent on learning the project, development and checks.
- Quality: see which tests and checks the agent ran, which documentation and
  similar solutions it used, and which skills it loaded.
- Project knowledge: see where the agent found documentation, which sources
  helped it and where it started to learn the project.

The inspector reads the local Codex or Claude Code transcript. It works
offline and does not need a model to classify tool calls.

[All epics](../README.md)
