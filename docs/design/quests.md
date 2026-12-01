# Quests

Quests and the people who give them are data, so agents write them without code. The
server plays them (`src/Fetih.Game/Quests/`, `Npcs/Conversation.cs`); the client build
writes `ini/Questinfo.ini` (quest window, tracker, "!"/"?", auto-walk) and our looks in
`ini/npc.ini` from the same files. Packets: [issue 106](https://github.com/erkenms/fetih/issues/106).
Fixed engine lines are in `Quests/Lines.cs`. Every quest is one-time.

## Characters: `data/characters.json`

```json
{ "id": 1010, "name": "Kaptan Demir", "look": 39, "map": 1002, "x": 440, "y": 372,
  "facing": 0, "role": 2, "face": 0,
  "greetings": {
    "first": ["Yeni misin? İyi. Burada işe yarayan birine hep ihtiyaç var."],
    "offer": ["Tam seni arıyordum. İş var.", "Nöbet uzun, iş çok. Bir el atar mısın?"],
    "open":  ["Hâlâ burada mısın? İş bekliyor.", "Ne oldu, bitti mi?"],
    "idle":  ["Şehir sakin. Şimdilik.", "Yine sen! Bugünlük bir işim yok."] },
  "talk": [ { "ask": "Ne yapıyorsun burada?", "answer": "Kapıyı tutuyorum.", "after": 1000, "until": 1008 } ] }
```

- Every NPC line is data; the engine only words the player's options (`Quests/Lines.cs`).
  A missing line is a load error, never a generic sentence.
- Greeting, one line at random for the situation: `first` meeting (remembered per
  player), else `open` (a quest it gave or finishes is open or ready), `offer` (a quest
  to take), `idle` (nothing to give). `first` and `idle` always; `offer` for givers,
  `open` for givers and finishers. Then its quests ("(sürüyor)", "(bitti)"), the small
  talk that fits (after quest `after` is done, until `until` is), and a classic NPC's
  shop, warehouse (`role` 3) or teleport, which stay by ID. A classic NPC with nothing
  to say after the first meeting goes straight to its service.
- Name at most 15 letters, over its head and in the quest window: the build copies
  npc.ini's `NpcType<look>` as `NpcType2000+` (in ID order) under the name; rebuild the
  client after adding one. Every NPC a quest names is here, not in `npcs.json`.

## A quest: `data/quests/<chapter>.json`

Every field and step: [sample.json](../../data/quests/sample.json) (checked, never played).

```json
{ "id": 1001, "chapter": "ilk-dikis", "line": "main", "name": "Kâtibe Leyla",
  "level": 2, "levels": [1, 15], "after": [1000], "classes": [],
  "giver": 1010, "finisher": 1011,
  "summary": "Kaptan'ın yanındaki Kâtibe Leyla ile konuş.", "text": "...",
  "accept": "Leyla hemen yanımda.", "progress": "Leyla şurada, iki adım ötede.",
  "done": "Seni Kaptan mı gönderdi? Gel, otur.",
  "steps": [ { "talk": 1011 } ],
  "reward": { "share": 0.3, "items": [], "silver": 0 } }
```

- `line`: `main` or `side`, the window's tabs "Ana Hikâye" and "Yan Görevler".
- The giver tells `text` once and says `accept` on accepting; the window carries
  `summary` and the steps. `progress`: giver or finisher while it's open; `done`: the
  finisher on turn-in. All four are required.
- Steps, any order, at most 7. Step n is counter n (MsgTaskDetailInfo, `[chk_quest id,n,1,target]`):
  - `talk`: done when that NPC is spoken to; it says `say` (required). A talk to the
    finisher is the turn-in itself: it starts done and needs no `say`.
  - `kill`: `{monsters, map (0 any), count}`, counted only while accepted.
  - `collect`: `{item, name, count, from, map, chance}`: goes straight into the bag on
    kill (falls back to ground if full) only while accepted and short. The client counts it
    (`[chk_item]`); turn-in takes the items, abandoning takes them all.
  - `reach`: `{map, x, y, name, range, note?}`: done within `range` cells (3); `note` is
    an optional one-line discovery notice shown on arrival.
- The quest window's Accept takes a quest anywhere; Abandon drops it.
- `share`: experience as a share of a level at `level`, so the curve can change.
- Load fails, with the file and quest, on an unknown NPC, monster, map, item or `after`.
- Studio edits characters at `/studio/characters` and shows them on its maps.
- Not yet: `handler` steps (a weapon trial, a dungeon); the Studio validator (bands'
  shares, 4-5 open quests).

## Not tried in the real client

Names from our npc.ini looks; "?" from talk counters; `[item_t]`, `[map]` links;
`Prequest` with several IDs meaning all of them; whether BeginNpcId's city field shows.
