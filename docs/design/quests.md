# Quests

Steps 1 and 2 of the order are built (`src/Fetih.Game/Quests/`). How the client's quest window and its packets work: the study in
[issue 106](https://github.com/erkenms/fetih/issues/106). This page replaces its model: there,
quest text came from the client's ini and behaviour from C# dialogs. Here both come from
our data, so agents can write quests without code.

## Shape

- Quests are data: `data/quests/<chapter>.json` as `{"quests": [...]}`, written by people or agents, checked by a
  validator in Studio.
- The server plays the data. The client build writes `ini/Questinfo.ini` from the same data
  (plain text), like `levexp.dat`, so the quest window, tracker, "!"/"?" over NPCs and
  auto-walk show our quests. The client's 486 quests go.
- No C# per quest. A step can name a handler for what data can't say (a weapon trial, an
  instance); those stay few.

## A quest

```json
{ "id": 1001, "chapter": "twin-city", "name": "Rats in the Granary",
  "level": 8, "levels": [6, 14], "after": [1000], "classes": [],
  "giver": 2001, "finisher": 4,
  "summary": "The Captain wants the granary cleared.", "text": "...",
  "steps": [
    { "talk": 4 },
    { "kill": { "monsters": [1, 2], "map": 1002, "count": 20 } },
    { "collect": { "item": 711000, "count": 5, "from": [1], "chance": 30 } },
    { "reach": { "map": 1002, "x": 300, "y": 280 } },
    { "handler": "WeaponTrial" } ],
  "reward": { "share": 0.35, "items": [], "silver": 0 } }
```

- Step n keeps its progress in counter n; steps can be done in any order. Collect, reach
  and handler steps fail the load until they're built.
- `kill` is a server counter: `[chk_quest id,n,1,count]` in the ini, MsgTaskDetailInfo
  counter n (at most 7). It counts only while the quest is accepted.
- `collect` drops a quest item only while the quest is accepted; the client counts it
  (`[chk_item]`). Abandoning takes the items.
- `talk` is a plain `[npc ...]` link, done when that NPC is spoken to.
- An NPC lists the quests it gives and finishes before its own dialog ("Something else"
  goes on to it). The quest window's Accept takes a quest anywhere; Abandon drops it.
- `share` is experience as a share of a level at the quest's `level`, so the curve can
  change without touching quests.
- Every quest is one-time. No dailies.

## Validator

- NPCs, maps, monsters and items exist; monsters are within the band.
- Each band's shares add up to its levels ÷ 0.8.
- 4-5 quests are open at once at every point of a band, not one line.
- At most 7 counters; names and text fit the window.

## State

The `task` table from the study: status, counters 1-7, accepted and end times, per
character. No row is "not accepted".

## Order

1. Packets, `task` table, engine with `talk` and `kill`.
2. `Questinfo.ini` from the data in the client build.
3. `collect`, `reach`, handlers; the validator.
4. The toolbox export for agents, then the first chapter (1-40).

## Open

- Turkish text: ship `ini/CodePage.ini` with `1254`, as the Turkish client fo_3105 does
  ([client-notes.md](../client-notes.md)), write the ini files in Windows-1254 and send packet
  strings in 1254 (Latin1 today). Not tried yet; typing Turkish into chat is unknown.
- Tab names (`[TaskType]`): one tab per chapter, named by its slug for now.
- Not tried in the real client: the window, tracker, "!"/"?" marks and counters with our
  Questinfo.ini, and whether the client reads BeginNpcId's name and city fields.
