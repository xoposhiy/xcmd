# Tests

- [Xcmd.Probe](Xcmd.Probe/) — **App behavior tests and a runner that works without opening windows**.
  - [Scenarios](Xcmd.Probe/Scenarios/) — **Test cases** (for example, checking that confirming a copy puts the file in the folder shown in the other panel).
  - [Infrastructure](Xcmd.Probe/Infrastructure/) — **Test setup and helpers** (for example, creating temporary folders and simulating key presses).
  - [Fixtures](Xcmd.Probe/Fixtures/) — **Sample archives used as test inputs**.
- [UiChecks.Tests](UiChecks.Tests/) checks the feedback ID analyzer and compiler diagnostic policy.
- [ArchitectureRadar.Tests](../tools/architecture-radar/ArchitectureRadar.Tests/) checks architecture metrics, rules and reports.
- [Xcmd.LaunchProbe](Xcmd.LaunchProbe/) — **Helper program for tests that need a second process** (for example, it keeps a file open while Xcmd tries to rename it).
