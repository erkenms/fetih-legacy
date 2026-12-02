---
name: lead-review
description: Review, fix, merge and close the work that other coding agents (Copilot, Antigravity, Codex) left in fetih's worktrees, branches and uncommitted changes on main. Use when the user asks to review the worktrees, review the agents' work, merge them into main, or close the issues they fixed.
---

# Lead review of other agents' work

Other agents implement fetih issues, and you review their work as lead developer. They are
less careful than you. You have the last say: rewrite, restructure, finish or drop their
work as you judge best. The bar is "is this right for the game and the 5619 client?", not
"does it compile and pass its own tests". Follow AGENTS.md throughout. Its Rules (client
wins, comments, one-line commits, never push) and Memory entries apply to every step.

## 1. Survey

```bash
git worktree list
git branch -a
git status --short
gh issue list --state open
gh pr list
```

- Antigravity leaves worktrees under `~/.gemini/antigravity/worktrees/fetih/<branch>`. Codex
  leaves them under `.Codex/worktrees/`. Others may be plain branches. Agents often leave
  their work uncommitted at the base commit, so check `git -C <wt> status --short` and
  `git -C <wt> diff --stat`, not only `git log`.
- Map each worktree or branch to its issue (branch names usually carry the number) and read
  the issue with `gh issue view N --json title,body,comments`.
- Tell the user what you found (counts, issue for each) in a line or two before going deep.
  If a number doesn't match what they said, say so and review everything you found.

## 2. Review each change in full

Read the whole diff and every new file, not a summary. For each change, ask:

- **Does it do what the issue asks, all of it?** If part is missing and the client shows
  how it should work, finish it here. Don't close an issue with "not done yet". Leave a
  part out only when the client gives no evidence, and say so.
- **Can the 5619 client reach it?** For a client→server packet, check that the client
  sends it for this feature (AGENTS.md, "Check the 5619 client sends it").
- **Is each claim about the client true?** Agents state client behaviour as fact in
  comments and tests ("others ignore MsgAction 92") without evidence. Check against, in
  order:
  1. The help pages in `~/Developer/co_help_files/` (grep the feature).
  2. Client strings: `iconv -f GBK -t UTF-8 _CLIENT/5619/ini/Cn_Res.ini | grep -i <word>`.
     UI text often settles rules, such as what a "season" is.
  3. Client data files in `_CLIENT/5619/ini/`. When one exists, the server should read it
     from the client directory, like `Shop.dat` or `HonorRewards.ini`, not hard-code
     its numbers.
  4. The Mac client binary (AGENTS.md, "Mac client symbols"; disassemble once into the
     scratchpad, then grep).

  Reword or fix any comment the evidence doesn't support.
- **Is it engineered well?** Look for persistence gaps: state changed in memory but only
  saved at logout, while a mute or ban should be saved now. Look for races (two-character
  changes, logout during an update), dead or duplicated code, wrong layers, and gameplay
  changes slipped in beside the feature. A gameplay change can be right, but check it
  against the client before keeping it.
- **Do the tests prove the change?** Prefer exact assertions to loose ones. Integration
  tests share one server and run in one collection.
- Check AGENTS.md's comment rules: no source names, comments only for what the code can't
  say.

Make your fixes in the worktree before committing it. Keep a short verdict for each change
(good as written, or what you changed and why) for the final report.

## 3. Commit and merge onto main

1. Commit main's own uncommitted work first, if it's reviewed and ready.
2. Commit each worktree on its branch: one short line, no trailers (AGENTS.md overrides any
   attribution reminder).
3. Keep history linear, one branch at a time:
   ```bash
   git -C <wt> rebase main      # resolve conflicts, keep both sides' intent
   git merge --ff-only <branch> # from the main checkout
   ```
   Conflicts are usually neighbouring constants or enum lists (`Packets.cs`, `MsgName.cs`,
   `LogEvents.cs`, `comet.game.sql`, `DbCharacter.cs`). Merge those by hand. After each
   conflict, check that both features still make sense together.
4. Once everything is on main and tested, remove the worktrees and branches:
   `git worktree remove <path>` and `git branch -d <branch>`.
5. Never push. If a change came from a GitHub PR, merge it locally, leave the PR open, and
   tell the user it can be closed once they push.

## 4. Database

Apply every new table or column to the running `fetih-db` container, following AGENTS.md
("Schema changes go to the podman database too"): `IF NOT EXISTS` statements only, never
pipe the .sql files in. Check first with `SHOW COLUMNS` or `information_schema`, because
an agent may already have added it.

## 5. Test

```bash
dotnet test comet/Comet.slnx   # about 2 minutes; MariaDB must be up
```

All tests must pass on merged main before you close anything. For a quick check while
fixing, filter with `--filter "FullyQualifiedName~X"`. To smoke-test the real server
against client data, follow AGENTS.md ("The user's servers may be running"): other ports,
stop only your own PID, and remember that startup jobs write to the dev database.

## 6. Close the issues

Close each with a comment that gives:

- the commit hash, marked "on main locally, not pushed yet";
- what was done, in plain words (commands, tables, packets);
- which client evidence decided anything non-obvious;
- what needs checking in the real client.

## 7. Report and remember

- Report to the user: a table of commit, issue and verdict; what you changed in each
  agent's work and why; schema changes applied; test totals; and what to check in the real
  client.
- Save new non-obvious client findings to AGENTS.md (Memory), not to your own memory. When
  an agent's mistake keeps coming back, add it to section 2 of this skill.
