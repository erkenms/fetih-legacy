Start at [docs/overview.md](docs/overview.md).

- Docs, issues, comments, this file: write like what's already there. Short, one screen
  each; update or delete instead of appending. Chat with the user is the exception.
- The real 5619 client wins over the code. Unsure how it behaves → say so.
- Comments only for packet layouts and non-obvious reasons.
- Commits: one short line, no trailers.

## How a change goes ([docs/dev.md](docs/dev.md))

1. Work in your own worktree and branch, and push the branch whenever you like. The main
   checkout is the user's, and its slot (`mihenk`) is for launcher tests.
2. `./dev up` in your worktree runs its servers on its own slot; `./dev status` prints its
   address (`https://mihenk-N.fetihoyun.com`) and its server in the dev client's list
   (`Mihenk-N`). Sign in as any account with `./dev password`.
3. Check the change yourself there, then give the user the exact pages to open with a
   screenshot; for the game, the server to pick and what to do in it.
4. Only after the user has looked and said so: merge into `main` and push (that deploys
   live), then `./dev clean` to take your slot down and remove the worktree and branch.

Not on the user's Mac (a cloud session): no `./dev`. Build and test, push your branch, and say
what to check once it runs on the Mac.
