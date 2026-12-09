# Maintain stories

Keep the [LivingDoc](../stories/README.md) useful for learning the product, locating
related code and considering responsibility boundaries. Product users and
developers both have stories.

## Needs and decisions

An epic describes a broad need that changes rarely. A user story describes a more
specific need and changes when that need is understood differently. Its main text
is a short statement: `As a <role>, I want <capability> so that <benefit>.`

### Review the story for a feature commit

When the feature is ready and the user asks to commit it, identify the need the
feature serves. Read the existing stories in context. Reuse a story when its
statement already covers the need. Propose revised wording if the need has
changed, or a new story under an existing epic if the need is distinct.

When reusing an existing story with unchanged wording, proceed without asking
the user to confirm it. For a new or reworded story, show the user the epic,
story ID and full proposed statement. Explain in one sentence how the finished
feature meets the need. Get the user's explicit approval of the wording and its
place in the catalogue before committing.
If the user already approved that exact wording and placement for this feature,
use that approval. Apply agreed catalogue changes and check the source mappings.

### Technical stories

Create a technical story only when an identifiable infrastructure module provides
one shared capability to at least two distinct, existing user stories. A story
where a developer uses a tool has a user goal of its own. For example, a developer
who opens Story Explorer to find the files for a feature is a user of the explorer.

For a proposed technical story, complete this sentence and point to the code for
both uses: “Module M provides X. Story A uses X to do one thing. Story B uses X
to do another.” For example, archive browsing uses the archive reader to list a
directory, and file search uses it to find matching names inside archives.
Count distinct needs. Two calls for the same feature count once. A possible
future consumer does not count.

Map the shared module to its technical story. Map each caller's feature-specific
behavior to the user story it implements. If a file also makes a decision for
a particular feature, keep that direct feature link.

### Epic changes

Discuss every proposed epic change with the project developer before editing the
epic. Describe the exact change and get explicit approval for it. This applies to
creating, removing, merging, splitting, renaming, and rewording epics, including
changes to an epic's scope, goal, or catalogue fields.

If a new story fits no existing epic, explain why. Show the proposed epic title,
role and full need statement alongside the story it would contain. Ask the user
explicitly whether to create the epic with that wording. Wait for approval of
the epic itself before adding it to the catalogue.

### Story decisions

Keep current decisions the user explicitly requested or accepted under
`### Implementation decisions` in the relevant story. Check the user’s words
in the Codex session or the original Point Taken ticket, and check that the
code still follows the decision. Include the Codex session ID when available
and the ticket number when the request came from Point Taken. A working feature,
an agent's summary, or silence after a proposal is insufficient evidence of approval.

When a later decision replaces an earlier one, move the earlier decision to
`### Rejected Decisions`. Keep its source and say which decision replaced it and
why, when the reason is known. Omit empty sections.

Run this PowerShell command from the current Codex session to get its ID.

```powershell
$env:CODEX_SESSION_ID
```

Record the ID in the story as `Codex session ID <session-id>`. After the session
ends and an export is available, add a link to the relevant turn with its
`#turn-N` anchor. When adding an export to Git, commit the export and its links
together.

## Catalogue format

Give each epic a directory under `docs/stories` and put its description in
`README.md`. Give each story its own Markdown file in its epic directory.
Use the directory and file names as IDs, such as `working-locations` and
`navigate-panels`. Use short dash-case IDs that are unique across all epics and
stories. Keep an ID stable when changing a title or moving a story to another epic.
Reserve retired IDs for their original needs.

Use YAML front matter with `title` and `role` for an epic and `title` for a story.
Use `user` for product users, `developer` for people who develop, test, or release
Xcmd, and `user-developer` when the need serves both roles. Each story inherits
its epic's role and can set its own `role`. Put needs and supporting material in
the Markdown body.

Use `depends_on` in a story to list the IDs of stories whose capabilities it needs.
Use `depends_on` in an epic to list the IDs of epics that it builds on.
Steller builds navigation from the files. It shows prerequisites first and uses
titles to order independent stories and epics.

## Source mapping

Use file-level comments near the start of authored source files, with exactly two
relation names and comma-separated story IDs:

```csharp
// @implements navigate-panels, sort-entries
```

```csharp
// @tests navigate-panels, sort-entries
```

Use the language's comment syntax, preserving required shebangs or file directives.
`implements` means that the file contains part of the story's implementation.
`tests` means that the file checks the story's behavior or provides test code specific
to that behavior, such as a fixture or a driver for a particular window. List IDs only;
resolve descriptions in the catalogue instead of copying them into source.

Map direct responsibilities. A shared utility maps to the developer story for the
capability it provides. For example, the common headless runner and input driver
implement `headless-verification`. A driver for the search window maps to the search
behaviors it directly exercises. Keep window-specific steps and fixtures separate
from the shared runner. Generated and third-party files, binaries and formats without
comments are outside this annotation format.

Source comments own the file-to-story relations. Browsing views derive both
directions from them; do not maintain parallel file lists in the stories. Counts
are review aids, not automatic refactoring rules or proof of test coverage.

Authored production code, tests, test helpers, scripts, build configuration and
text assets have source annotations. Run `steller .` from the Xcmd root and open
the printed local URL to browse epics, stories and their implementation and test
files. Steller reads the current worktree and the source scope in
[.storyteller.json](../../.storyteller.json). Source links open plain text in a
new tab. Open **Setup guide** in Story Explorer to connect another repository.

Use `steller . --check` or `./scripts/Explore-Stories.ps1 -Check` to validate
metadata, story dependencies and source annotations without starting the server.
Review the completeness and meaning of source links when changing a file.

## Commit responsibility

Before every commit, review the affected needs, decisions and mappings together
with the changed files. Add or correct annotations in authored source files being
changed. Check that IDs resolve, remove stale relations and update the story only
when its need or an explicit implementation agreement changes. A routine fix can
belong to an existing story without changing its statement.

For catalogue edits, check unique IDs, dependencies and links. Structural
checks can detect broken references. Review whether the story and its mappings
describe the work accurately.
