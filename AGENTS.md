Start at [docs/overview.md](docs/overview.md).

- Docs, issues, comments, this file: write like what's already there. Short, one screen
  each; update or delete instead of appending. Chat with the user is the exception.
- The real 5619 client wins over the code. Unsure how it behaves → say so.
- Comments only for packet layouts and non-obvious reasons.
- Commits: one short line, no trailers.

## How a change goes ([docs/dev.md](docs/dev.md))

1. Work in your own worktree and branch when other agents may be working; push the branch
   whenever you like.
2. `./dev up` in your checkout runs its servers (a worktree gets its own ports and database);
   `./dev status` prints your address. Sign in as any account with `./dev password`.
3. Check the change yourself there, then tell the user the exact pages to open at that address
   (`https://mihenk….fetihoyun.com/...`) with a screenshot; for the game, what to do in it.
4. Only after the user has looked and said so: merge into `main` and push. That deploys live.

Not on the user's Mac (a cloud session): no `./dev`. Build and test, push your branch, and say
what to check once it runs on the Mac.
