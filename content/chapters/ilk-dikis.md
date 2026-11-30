# 1. İlk Dikiş (1-10)

Data: [data/quests/ilk-dikis.json](../../data/quests/ilk-dikis.json). New NPCs on 1002: Kaptan Demir
1010 (440,372), Kâtibe Leyla 1011 (448,366), Tan Dede 1012 (420,380), Çiftçi Lale 1013
(528,410).

| ID | Name | Giver | Steps | Share |
|---|---|---|---|---|
| 1000 | Yoldaki Sülünler | Demir | 5 Pheasant | 0.35 |
| 1020 | Şehri Tanı | Demir | Warehouseman, Conductress | 0.3 |
| 1001 | Kâtibe Leyla | Demir | Leyla | 0.3 |
| 1021 | Demircinin Selamı | Conductress | Blacksmith | 0.3 |
| 1030 | İlk İksir | Pharmacist | 6 Pheasant | 0.5 |
| 1002 | Lale'nin Çiftliği | Leyla | Lale | 0.4 |
| 1022 | Zırhçının Ölçüsü | Blacksmith | Armorer | 0.3 |
| 1040 | Kayıp Gün | Tan Dede | Leyla | 0.4 |
| 1003 | Aynı Sabah | Lale | 8 Pheasant | 0.5 |
| 1032 | Sülün Yumurtası | Pharmacist | 8 Pheasant | 0.4 |
| 1004 | Defter Ne Diyor | Lale | Leyla | 0.4 |
| 1041 | Pazartesi Ne Aldın | Leyla | Storekeeper, Tan Dede | 0.5 |
| 1050 | Her Damda Bir Kumru | Leyla | 10 Turtledove | 0.6 |
| 1005 | İlk Dikiş | Leyla | 10 Turtledove → Lale | 0.7 |
| 1023 | Zırh Dolgusu | Armorer | 8 Turtledove | 0.5 |
| 1031 | Kumru Kanadı | Pharmacist | 10 Turtledove | 0.6 |
| 1042 | Depodaki Sandık | Tan Dede | Warehouseman, Tan Dede | 0.5 |
| 1006 | Salı Horozu | Lale | FlyingRooster | 0.9 |
| 1024 | Usta Rüzgâr | Armorer | Artisan Wind | 0.35 |
| 1051 | Aynı Kumru | Leyla | 12 Turtledove → Demir | 0.8 |
| 1007 | Mavi Güvercin | Lale | BlueCooer → Demir | 0.9 |
| 1043 | Pazartesiyi Sakla | Tan Dede | Leyla | 0.4 |
| 1008 | Uyanık | Demir | Leyla | 0.5 |

Shares: 11.4 of 11.25. A play-through taking the lowest-level open quest first, at 80% of the
shares (doing everything ends at the band's end), has 3-5 open from 1 to 10, 2 once at 4.

## Assumptions

- Plan's "Turtledove 7" is level 7, type 2. "Pheasant 1" is type 1.
- Pharmacist "gather" and Tan Dede "collect" are kills and talks; with `collect`, 1030, 1031,
  1032 drop feathers from the kills and 1042 hands over the chest's note.
- FlyingRooster (3300 life) and BlueCooer (8100) are too strong for one player at 8-10. The
  text says to bring friends, but only the last hit counts the kill. Their respawn went from
  an hour to 5 minutes.
- "East farms" and "south gate" are read from spawn spots: Pheasants south (430,480) and east
  (530,400), Turtledoves east (620,500). Not checked in the client.

## Can't show yet

- NPC names come from the client's npc.ini by look: Kaptan Demir shows as CaptainLi (same as
  the jail teleporter 43), Leyla ScholarWu, Tan Dede OldmanTang, Lale FarmerLynn. Questinfo.ini
  takes the same names. MsgNpcInfo can carry a name (booths do); untested for task NPCs.
- Dialog packets are Latin1, so ı, ş, ğ, İ break in the NPC dialog; Questinfo.ini is 1254.
- The quest dialog's own lines ("I have work for you.") are English.
- An NPC with no dialog of its own (Demir, Leyla, Tan Dede, Lale) answers "I have nothing to
  say to you yet." once its quests are done.
