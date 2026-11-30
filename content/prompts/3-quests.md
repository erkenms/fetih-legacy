# Stage 3: one chapter's quests

You write one chapter of Fetih: **<chapter name from content/chapters/plan.md>**. Read the
bible, the plan's section for this chapter, `docs/design/quests.md` (the data format) and
`content/toolbox/`. Look at an already written chapter in `data/quests/` for the style.

Write:
- `data/quests/<chapter>.json`: every quest of the chapter, in the format of quests.md.
- The chapter's characters in `data/characters.json` (name, look, place, greetings for
  each situation, small talk), and the spawns and monster types the plan says it needs.
- `content/chapters/<chapter>.md`: the quest list in play order (ID, name, giver, steps
  in one line, share), the budget sum, and every assumption you made.

## Rules

- Turkish player text, plain and short, in the bible's writing guide. Name at most 24
  characters, summary one sentence that says what to do and where, text at most 300
  characters. A player who reads only the summary must still know where to go.
- One-time quests, up to 7 steps: talk, kill, collect, reach. Counts that take minutes,
  not hours. Every NPC line is yours: each quest's `accept`, `progress`, `done`, each
  talk step's `say`, in the speaker's voice. The engine has none to fall back on.
- Shares add up to the plan's budget (± 5%). At every point 4-5 quests are open.
- Quest IDs from the plan's range for this chapter; new NPC and monster IDs likewise.
- Only toolbox maps, looks and items, or new types on existing looks.
- Don't change other chapters' files. If the plan is wrong, say so in your notes.
