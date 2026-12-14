---
name: radar
description: Improve architecture and code design based on architecture radar output.
---

# Goal

Find the worst places in the code to refactor and refactor.

1. Run `./radar.ps1` to get report.
2. Select the refactoring target.
3. Refactor wisely. The goal is to improve the code, not to remove radar warnings.
4. Verify that refactoring didn't break anything.
4. Commit
5. Make a short report to user: what was improved, how, radar changes.
