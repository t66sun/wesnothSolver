# Repository instructions

## Git workflow

- For every major change, create a dedicated branch, push it to GitHub, and open a pull request against `main`.
- Make a separate Git commit for each small change that affects functionality.
- At the end of every work session, push all commits from that session to the appropriate branch on `origin` and verify that the local and remote commit IDs match. For an open pull request, push updates to its source branch.

## Strategy testing

- Prefer headless Wesnoth runs with `--nogui --nodelay` when tuning strategy. Use a visible game to verify desktop takeover, dialogs, or other behavior that depends on the UI.

<!-- CODEGRAPH_START -->
## CodeGraph

In repositories indexed by CodeGraph (a `.codegraph/` directory exists at the repo root), reach for it BEFORE grep/find or reading files when you need to understand or locate code:

- **MCP tool** (when available): `codegraph_explore` answers most code questions in one call — the relevant symbols' verbatim source plus the call paths between them, including dynamic-dispatch hops grep can't follow. Name a file or symbol in the query to read its current line-numbered source. If it's listed but deferred, load it by name via tool search.
- **Shell** (always works): `codegraph explore "<symbol names or question>"` prints the same output.

If there is no `.codegraph/` directory, skip CodeGraph entirely — indexing is the user's decision.
<!-- CODEGRAPH_END -->
