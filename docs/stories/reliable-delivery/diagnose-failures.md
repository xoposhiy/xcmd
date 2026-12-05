---
title: "Diagnose failures"
---

As a developer, I want to inspect the error and where it occurred after Xcmd fails
to start, an operation fails, or the app crashes so that I can investigate the
cause without having to reproduce the failure first.

### Current coverage

If an exception occurs while the main window is starting, Xcmd tries to save the
exception to `startup-error.txt` beside the session file. The next recorded
startup failure replaces that file. Persistent diagnostics for failures and
crashes during normal use remain open.
