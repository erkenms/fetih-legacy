# Development

The Mac runs the servers, so a change shows in seconds, not after a deploy.

```bash
./dev up             # account, game, web (and the tunnel), in the background
./dev status         # what runs, the site's addresses, the password
./dev logs web       # account, game, web or tunnel
./dev restart game   # after changing account or game; the web reloads by itself
./dev db             # copy of the live databases; the ones replaced go to .local/db/previous
./dev accounts       # every account and its role
./dev down
```

The web runs under `dotnet watch` (a page or C# change shows in a second or two); account and
game run as built. `./dev db` sets every account's password in the copy to `./dev password`
(`.local/dev/password`, gitignored), so anyone can sign in as the admin, a GM or a player.

## Several agents at once

Each agent works in its own worktree and runs its own `./dev up`. The main checkout is slot 0;
a worktree takes the first free slot 1-5 (`.local/dev/slot`):

| Slot | Web | Account, game, RPC | Address |
|---|---|---|---|
| 0 | `:5820` | `:9960`, `:5816`, `:5817` | `mihenk.fetihoyun.com` |
| n | `:5820 + 100n` | each `+ 100n` | `mihenk-n.fetihoyun.com` |

A worktree gets its own databases, copied from the main checkout's at its first `up`, and reads
the main checkout's client and assets. The game client plays slot 0.

## From the phone

The `mihenk` names reach the Mac through one Cloudflare tunnel, behind Cloudflare Access (your
email, a one-time PIN). Every account there shares one known password, so `./dev up` starts the
tunnel only while Access guards all six names. Set up on a new Mac with `./dev tunnel-setup`
(signs in to Cloudflare, creates the `fetih-dev` tunnel and the DNS names); Access is in Zero
Trust → Access → Applications.

Agents are reached through their own apps (Claude: Remote Control on this Mac's sessions). Keep
the Mac awake. How an agent hands a change over: [AGENTS.md](../AGENTS.md).

## The game

The Windows client built with `--ip` of the Mac (the `Altay` realm's `172.16.60.1` from the VM)
plays against slot 0's game server.

## Client sources

`.local/client/co_5619` and `fo_3105` aren't in git. `./deploy/sources.sh pull` fetches them from
the private R2 bucket `fetih` (`client-base/`; `push` uploads them from the Mac).
