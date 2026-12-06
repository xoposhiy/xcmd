---
title: "Sync repository"
depends_on:
  - see-repository-state
---

As a user, I want to push and pull from the Git status menu so that I can
sync the current repository without leaving Xcmd.

### Implementation decisions

- Offer Push and Pull in the repository actions menu. When the local branch
  and its upstream both have unique commits, offer Pull with rebase and Pull
  with merge.
  Feedback 8936cf6. Codex session ID 01a1ef14-4083-7e53-915f-46aed5aab6cd.
