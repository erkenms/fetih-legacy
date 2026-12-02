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

The `mihenk` names reach the Mac through one Cloudflare tunnel. Set it up once:

1. `./dev tunnel-setup`: installs `cloudflared`, signs in to Cloudflare (browser), creates the
   `fetih-dev` tunnel and a DNS name per slot.
2. Cloudflare Zero Trust → Access → Applications → Self-hosted, `mihenk.fetihoyun.com` and
   `mihenk-1` to `mihenk-5`, policy Allow, your email, one-time PIN. Without it anyone could
   open them.
3. `./dev restart` in the main checkout (the tunnel runs with slot 0).

Agents are reached through the Claude app (Remote Control on this Mac's sessions). Keep the Mac
awake.

## The loop

1. Ask for a change (voice, a screenshot, a link).
2. The agent changes it, checks it on its slot, and answers with the exact pages on its
   `mihenk` address and a screenshot; for the game, what to do in it.
3. You say it's done; the agent merges to `main` and pushes, which deploys live (deploy.md).

## The game

The Windows client built with `--ip` of the Mac (the `Altay` realm's `172.16.60.1` from the VM)
plays against slot 0's game server.

## Client sources

`.local/client/co_5619` and `fo_3105` aren't in git. `./deploy/sources.sh pull` fetches them from
the private R2 bucket `fetih` (`client-base/`; `push` uploads them from the Mac).
