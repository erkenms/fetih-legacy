# Chapter plan

Stage 2, from the bible. Levels 1-40 in full for the beta; the rest in outline. Budget per
chapter: its level-ups ÷ 0.8 in shares of a level. Kill counts take minutes: 5-10 early,
up to 25 by 40. Monster IDs are from `content/toolbox/monsters.md`.

| Ch | Levels | Map | Title | Quest IDs | Quests | Budget |
|---|---|---|---|---|---|---|
| 1 | 1-10 | 1002 | İlk Dikiş | 1000-1099 | ~18 | 11.25 |
| 2 | 10-20 | 1002 | Hasat Hayaletleri | 1100-1199 | ~20 | 12.5 |
| 3 | 20-30 | 1002, 1011 | Anka Yolu | 1200-1299 | ~22 | 12.5 |
| 4 | 30-40 | 1011, dungeon | Hatırlayan Orman | 1300-1399 | ~24 | 12.5 |

## 1. İlk Dikiş (1-10), İkizşehir

Main line: Çiftçi Lale's farm repeats the same day; the rooster crows the same crow. Kaptan
Demir sends the player to look, Kâtibe Leyla writes it down, the player sees the first seam
and stops the loop by beating the Tuesday rooster. Ends: the player is called uyanık.

Side threads (open together): the Pharmacist's first potions (gather from Pheasant 1);
the Blacksmith and Armorer show the player their gear (talk chain, classic NPCs); Tan Dede
lost one day of his life (talk, collect); the Warehouseman and Conductress, so the player
knows the city (talk); a turtledove that lands on everyone's roof at once (Turtledove 7).

Monsters: Pheasant 1, Turtledove 7, the boss FlyingRooster 21 (3) as the rooster of the
repeating day, BlueCooer 22 (10) as the chapter's last fight.
NPCs: Kaptan Demir, Kâtibe Leyla, Çiftçi Lale, Tan Dede (new, near the city centre and the
east farms); classic shop NPCs.

## 2. Hasat Hayaletleri (10-20), İkizşehir plains

Main line: ghosts in the southern fields think it is harvest and work the land at night.
Ana Sema (Ninni Ocağı) wants them sung back to sleep; Kerem (Şafak Yolu, visiting) wants to
ask them what they see. The player does both and finds the ghosts are memories of farmers
who never existed. Ends with the WarGhost, the ghost who refuses to forget.

Side threads: Tan Dede's day, part two; Leyla's notes on the ghosts (collect from
Apparition 4); a robin that sings yesterday's song (Robin 3); the GameBird 23 (15) hunt for
the city's cook; the Kayıp Çocuk is first seen, once, and gone.

Monsters: Robin 3, Apparition 4, bosses GameBird 23 (15) and WarGhost 24 (20).
NPCs: Ana Sema, Kerem; the chapter's quests reuse chapter 1's people.

## 3. Anka Yolu (20-30), plains to Anka Kalesi

Main line: Kaptan Demir sends the player north-west with a letter to General Bahadır. The
road crosses the haunted west (Poltergeist 5, HeavyGhost 64, BattleGhost 25 boss at 25),
then the forest's edge where winged snakes nest. At Anka Kalesi the general doesn't believe
the letter until the FireSnake 26 (30) comes out of a seam in front of him.

Side threads: Kaşif İhsan maps a road that moves (reach steps); Prenses Ayla dreams other
people's dreams and asks the player to check one (talk, reach); Hekim Nuri's dream-sick
patients (collect from WingedSnake 6); a weapon trial unlocks at the class master in
İkizşehir; Anka Kalesi's classic NPCs.

Monsters: Poltergeist 5, HeavyGhostL23 64, WingedSnake 6, WingedSnakeL28 65, bosses
BattleGhost 25 (25) and FireSnake 26 (30).
NPCs: General Bahadır, Prenses Ayla, Kaşif İhsan, Hekim Nuri (new, Anka Kalesi).

## 4. Hatırlayan Orman (30-40), Anka forest and the first dungeon

Main line: the forest remembers. Bandits who were farmers last year rob travellers in their
sleep; rat people steal memories. Someone is cutting seams on purpose. The player follows
the cuts to a nightmare pocket, the first dungeon, and beats its keeper, the BlueElf.
Ends with Kerem admitting Şafak Yolu cuts seams to wake the Dreamer, and the first hint
that the Kayıp Çocuk is the one being woken.

Side threads: the bandits' own story (Bandit 7, BanditL33 66, then CateranBoss 27 at 35);
Ratling 8 and FireRatL38 67 carry stolen memories back to their owners (collect, talk);
Ayla's second dream; Ihsan's map, finished; Hekim Nuri's cure.

Monsters: Bandit 7, BanditL33 66, Ratling 8, FireRatL38 67, bosses CateranBoss 27 (35),
BlueElf 28 (40) moved into the dungeon.
Dungeon: map 1012 (Dreamland), a pocket of one nightmare; a `handler` step enters it.

## Later chapters (outline)

| Levels | Region | Story | IDs |
|---|---|---|---|
| 40-65 | Maymunşehir | why the apes don't dream; the half-dream snake people | 1400-1799 |
| 65-85 | Çöl Şehri | ruins never built; the sceptic commander; Peri Nazlı | 1800-2399 |
| 85-100 | Kuşadası | the edge; the sailors' stories come true; who tears the dream | 2400-2899 |
| 100-120 | Gizemli Kale | Hayalet Usta; the Dreamer's door; the first İntibah | 2900-3499 |
| 120-140 | Labirent, Buz Mağaraları, the threshold | for those who stay in their first life | 3500-4999 |
| 15-120 | the same, one layer deeper | second life, Derinde | 5000-6999 |
| 15-140 | the same, deepest | third life, Dipte | 7000-8999 |

## Handlers 1-40 needs

- `EnterPocket`: takes the player (and team) into the chapter 4 dungeon map.
- `WeaponTrial`: the trial at a class master; its own design comes later.
- `collect` and `reach` steps (engine step 3 in `docs/design/quests.md`).

## World changes

- New NPCs: Kaptan Demir 39, Kâtibe Leyla 757, Çiftçi Lale 407, Tan Dede 723, Ana Sema 12
  (İkizşehir); Kerem 364, General Bahadır 31, Prenses Ayla 112, Kaşif İhsan 914, Hekim
  Nuri 776 (Anka Kalesi); the Kayıp Çocuk 713 placed per quest.
- Classic NPCs stay; today's other NPCs on 1002 and 1011 that do nothing can go.
- Monsters: today's spawns fit the bands; BlueElf 28 moves into map 1012. New names for
  monsters are optional and come with each chapter.
- Map 1012 needs checking: size, walkable cells, and whether it reads as a dream.
