# Content

The world, story and quests, written by agents in stages; the user approves each stage
before the next starts. Rules for the game: [docs/design/vision.md](../docs/design/vision.md),
for quests: [docs/design/quests.md](../docs/design/quests.md).

| Stage | Prompt | Writes | Needs |
|---|---|---|---|
| 0 Toolbox | `dotnet run tools/build/build.cs toolbox` | `toolbox/` | the asset build |
| 1 World | [prompts/1-world.md](prompts/1-world.md) | `world/pitches.md`, then `world/bible.md` | 0 |
| 2 Chapters | [prompts/2-chapters.md](prompts/2-chapters.md) | `chapters/plan.md` | an approved bible |
| 3 Quests | [prompts/3-quests.md](prompts/3-quests.md) | `data/quests/<chapter>.json`, NPCs, spawns | an approved plan, the quest engine |
| 4 Review | [prompts/4-review.md](prompts/4-review.md) | `chapters/<chapter>-review.md` | 3, the validator |

Run a stage by giving an agent its prompt, filled in where it says. Feedback goes back to
the same agent as notes; it revises, not restarts.

The toolbox is what exists, not what's fixed: today's NPCs come from another emulator and
can all go, monsters can be moved, renamed or given new types on existing looks, and any
NPC look can become a new NPC. Maps and models are fixed until we have our own client.
