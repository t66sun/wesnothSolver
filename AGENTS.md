# Repository instructions

- Use English for all project documentation, code comments, commit messages, pull request titles and descriptions, and GitHub release titles and notes. Preserve localized UI strings and language-specific test data.

## Git workflow

- For every major change, create a dedicated branch, push it to GitHub, and open a pull request against `main`.
- Make a separate Git commit for each small change that affects functionality.
- At the end of every work session, push all commits from that session to the appropriate branch on `origin` and verify that the local and remote commit IDs match. For an open pull request, push updates to its source branch.

## Windows releases

- For every product update, run `./scripts/build.ps1 -IfNeeded` and `./scripts/publish.ps1` from the repository root with PowerShell 7.2 or newer. Commit the matching `release/WesnothSolver.exe`, `release/WesDuel.exe` and `release/build.json` with the update.
- Publish a new downloadable GitHub Release for each completed product update. The main-branch workflow publishes automatically. For a pre-merge release, run `./scripts/publish.ps1 -Publish` once from the clean, tested, pushed commit. Verify the tag, download the ZIP and compare both executable hashes with the local pair.
- Keep only the current pair in `release/`. Remove obsolete local Solver copies and temporary packages after verification. Preserve GitHub release history, user saves, benchmark records and the original teacher archive.
- Keep active PowerShell tools under `scripts/` and retire outdated tools and their evidence under `archive/`. Never publish `archive/local/` or `scratch/`.

## Strategy testing

- Prefer headless Wesnoth runs with `--nogui --nodelay` when tuning strategy. Use a visible game to verify desktop takeover, dialogs, or other behavior that depends on the UI.

<!-- CODEGRAPH_START -->
## CodeGraph

In repositories indexed by CodeGraph (a `.codegraph/` directory exists at the repo root), reach for it BEFORE grep/find or reading files when you need to understand or locate code:

- **MCP tool** (when available): `codegraph_explore` answers most code questions in one call — the relevant symbols' verbatim source plus the call paths between them, including dynamic-dispatch hops grep can't follow. Name a file or symbol in the query to read its current line-numbered source. If it's listed but deferred, load it by name via tool search.
- **Shell** (always works): `codegraph explore "<symbol names or question>"` prints the same output.

If there is no `.codegraph/` directory, skip CodeGraph entirely — indexing is the user's decision.
<!-- CODEGRAPH_END -->
