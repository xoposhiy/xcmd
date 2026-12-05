---
title: "Package inputs"
---

As a developer, I want to build the application from declared, versioned inputs so that
I can reproduce builds and manage dependencies explicitly.

### Implementation decisions

- Use C# and Avalonia for the Windows application. The user approved the technology
  after the panel prototype and its checks without visible windows.
  Sources: [2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md → Turn 3](../../codex-sessions/2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md#turn-3); [2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md → Turn 5](../../codex-sessions/2026-11-09T17-26-43-01a1c122-2779-74c3-a276-4a53a78726fd.md#turn-5).

- Build one configuration for the user's Windows machine rather than spending local
  build time on multiple configurations or platforms.
  Source: [2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md → Turn 3](../../codex-sessions/2026-11-10T16-00-01-01a1c5f9-01c7-7fd2-87f3-056a703409ae.md#turn-3).
