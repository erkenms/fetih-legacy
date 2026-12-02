# Development

The Mac runs the servers, so a change shows in seconds, not after a deploy.

```bash
./dev up             # account, game, web (and the tunnel), in the background
./dev status         # what runs, the site's addresses, the password
./dev logs web       # account, game, web or tunnel
./dev restart game   # after changing account or game; the web reloads by itself
./dev db             # copy of the live databases; the ones replaced go to .local/db/previous
./dev accounts       # every account and its role
./dev client         # the dev client and its launcher (below)
./dev down
./dev clean [slot]   # a slot down for good: a worktree's databases, then the worktree and branch
```

The web runs under `dotnet watch` (a page or C# change shows in a second or two); account and
game run as built. `./dev db` sets every account's password in the copy to `./dev password`
(`.local/dev/password`, gitignored), so anyone can sign in as the admin, a GM or a player.

## Slots

Agents work in worktrees, each running its own `./dev up`; the main checkout is yours and the
launcher's. A worktree takes the first free slot 1-5 (`.local/dev/slot`):

| Slot | Web | Account, game, RPC | Site | Dev client |
|---|---|---|---|---|
| 0, main checkout | `:5820` | `:9960`, `:5816`, `:5817` | `mihenk.fetihoyun.com` | `Mihenk` |
| n, a worktree | `:5820 + 100n` | each `+ 100n` | `mihenk-n.fetihoyun.com` | `Mihenk-n` |

A worktree gets its own databases, copied from the main checkout's at its first `up`, and reads
the main checkout's client and assets. `./dev clean` removes the worktree only when git agrees
(nothing uncommitted) and the branch only once it's merged.

## From the phone

The `mihenk` names reach the Mac through one Cloudflare tunnel, behind Cloudflare Access (your
email, a one-time PIN). Every account there shares one known password, so `./dev up` starts the
tunnel only while Access guards all six names. Set up on a new Mac with `./dev tunnel-setup`
(signs in to Cloudflare, creates the `fetih-dev` tunnel and the DNS names); Access is in Zero
Trust → Access → Applications.

Agents are reached through their own apps (Claude: Remote Control on this Mac's sessions). Keep
the Mac awake. How an agent hands a change over: [AGENTS.md](../AGENTS.md).

## The game and the launcher

`./dev client` builds the dev client into `.local/dev-client/`: its server list has `Mihenk` and
`Mihenk-1` to `-5` (`client/servers.dev.json`) at `172.16.60.1`, the Mac as the Windows VM sees it,
and each slot's account server sends the game to that slot's game server. Its launcher (channel
`dev`) installs as "Fetih Dev" beside the live game and patches from slot 0's
`https://mihenk.fetihoyun.com/patch`, so run `./dev client` again to try a client or launcher
change. Install it once from `.local/dev-client/patch/download/Fetih.exe`. The launcher can't
sign in to Access, so `/patch` needs its own Access application with a Bypass policy.

## Client sources

`.local/client/co_5619` and `fo_3105` aren't in git. `./deploy/sources.sh pull` fetches them from
the private R2 bucket `fetih` (`client-base/`; `push` uploads them from the Mac).
