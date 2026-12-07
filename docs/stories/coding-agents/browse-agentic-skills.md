---
title: "Browse agentic skills"
depends_on: [navigate-panels, open-other-panel, open-viewers, jump-to-name]
---

As a user, I want to browse my installed agent skills in a panel so that I can
read their instructions, find their files, and see which agents can find them.

### Implementation decisions

- Add Agentic Skills to the panel source menu. List local skills with their
  source paths and label each agent or shared folder where a copy is installed.
- Show identical skill packages together and keep their source paths. Open
  the instructions with F3 and locate the selected skill with Ctrl+Left or
  Ctrl+Right.
- Start name search with Alt and a letter. Use Up and Down to visit matching
  skills, including separate packages with the same name.
- Click a column heading to sort. Open filters with Alt+F7 in the other
  panel. Update the skill list as the user edits the name, agents, source
  groups or copy count. Close the editor to keep the filter. Escape clears
  an active filter, then returns to files on the next press. When a filter
  selects an agent or source, open or locate a copy that matches.

Source: Point Taken #151. Codex session ID `01a250ef-9229-7781-936f-ddc092220db9`.
