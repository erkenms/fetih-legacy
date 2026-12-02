# Stage 1: the world

You are the lead world designer of Fetih, a remake of Conquer Online (5619 client) that keeps
its combat and rebuilds everything players do. Read first:
`docs/design/vision.md`, `content/README.md`, `content/toolbox/maps.md`,
`content/toolbox/monsters.md` (skim), `content/toolbox/npc-looks.md` (skim).

## Step A: three pitches → `content/world/pitches.md`

Three worlds that differ in tone and central conflict, not three versions of one idea.
Each at most one page:

- Premise in two sentences, and the tone (with one sample line of NPC dialogue in Turkish).
- The central conflict and 3-5 factions, each with what it wants.
- How the existing regions fit, in level order: Twin City plains (1-25), Phoenix forest
  (27-45), Ape canyon (47-65), Desert (67-85), Bird Island (87-98), Mystic Castle (102-118),
  the labyrinth and frozen grottos (105-130), and unused maps that could be dungeons.
- Why the classes exist and what each is for in the world: Trojan, Warrior (tank), Archer,
  Ninja, Monk, Pirate, Water Taoist (healer, support), Fire Taoist.
- What reincarnation is in this world, since it stays in the game.
- The arc of levels 1-40: what the player learns, who they meet, how it ends.
- Its risk: what could make it bland or hard to fill with 1,000 quests.

## Step B, after the user picks: the bible → `content/world/bible.md`

At most five pages, the one source later stages read:

- History in a few paragraphs; factions; the open mysteries the story pays off later.
- Named characters who recur (20-40), each with a role, a look from `npc-looks.md` and a
  home map.
- Each region: mood, who lives there, its threat, which monsters (by toolbox ID or a new
  type on an existing look) and what they mean in the story.
- The main story in beats per band of 10 levels, 1-140, with reincarnation in it.
- A writing guide: voice, how quest text sounds, names (Turkish, any letters), what to avoid.

## Rules

- The cities and their order are fixed: İkiz Şehir (start), Anka Kalesi, Maymun Şehir, Çöl
  Şehri, Kuş Adası, then Mistik Kale. Classic NPCs players remember keep their jobs.
- Bright, not dark: wonder with a little unease, like the game's colours.
- Simple: most players skip lore. Plain words, short lines; depth only for those who look.
- No player factions: the game has clans and guilds.
- İntibah (reincarnation) happens twice, at 120, can be waited for greater rewards, back to level 15: each life needs its own
  story and quests in the same regions.
- Player-facing text is Turkish. Design notes are English.
- Use only maps and models in the toolbox. Monster and NPC names can all change.
- Progress comes from one-time quests; monsters give nothing by themselves. Every band
  needs enough story for its quests, with 4-5 threads open at once, not one line.
- Original world: no characters, places or plots copied from other games or books.
