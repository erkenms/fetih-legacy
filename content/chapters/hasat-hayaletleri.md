# 2. Hasat Hayaletleri (10-20)

Data: [data/quests/hasat-hayaletleri.json](../../data/quests/hasat-hayaletleri.json). New NPC on
1002: Kayıp Çocuk 1110 (380,600), among the Apparitions.

| ID | Name | Giver | Steps | Share |
|---|---|---|---|---|
| 1100 | Gece Hasadı | Demir | 10 Robin | 0.6 |
| 1101 | Leyla'ya Haber | Demir | Leyla | 0.35 |
| 1120 | Pazartesinin Yolu | Tan Dede | 10 Robin | 0.6 |
| 1102 | Tarladaki İzler | Leyla | 12 Robin → Lale | 0.7 |
| 1140 | Dünün Şarkısı | Lale | 10 Robin | 0.6 |
| 1103 | Kimsenin Çiftçisi | Lale | Tan Dede | 0.4 |
| 1150 | Aşçının Derdi | Storekeeper | 12 Robin | 0.6 |
| 1121 | Kondüktör Ne Gördü | Tan Dede | Conductress, Tan Dede | 0.45 |
| 1141 | Yarının Şarkısı | Lale | 12 Robin → Leyla | 0.7 |
| 1170 | Ardıç Tüyü | Pharmacist | 12 Robin | 0.6 |
| 1104 | Hiç Yaşamamışlar | Tan Dede | Demir | 0.35 |
| 1151 | Şenlik Kuşu | Storekeeper | GameBird | 0.9 |
| 1105 | Gece Çalışanlar | Demir | 12 Apparition | 0.9 |
| 1106 | Hatıra Mı Hayalet Mi | Demir | 10 Apparition → Leyla | 0.9 |
| 1130 | Hayalet Notları | Leyla | 10 Apparition | 0.8 |
| 1160 | Tarladaki Çocuk | Leyla | Kayıp Çocuk | 0.45 |
| 1122 | Dedenin Şarkısı | Tan Dede | 12 Apparition | 0.9 |
| 1131 | Aynı Cümle | Leyla | 12 Apparition | 0.8 |
| 1107 | Unutmayan Hayalet | Leyla | WarGhost | 0.9 |
| 1108 | Hasat Bitti | Leyla | Demir | 0.5 |

Shares: 13.0 of 12.5. A play-through at 80% pace has 3-5 open from 10 to 18, 2 at
the WarGhost while chapter 3 opens.

## Assumptions

- The "city's cook" has no NPC; the Storekeeper (1) gives the GameBird hunt for them.
- Leyla's ghost notes (1130, 1131) are kills; with `collect` they drop notes from Apparitions.
- Tan Dede's day ends here with a hint (he was left in the south with a child); the child is
  the Kayıp Çocuk, met in 1160.
- GameBird and WarGhost respawn in 5 minutes instead of an hour.
- Player text calls monsters by Turkish names (Ardıç Kuşu, Hayalet, Av Kuşu, Savaş Hayaleti);
  the client and Questinfo.ini still say Robin, Apparition, GameBird, WarGhost.

## Can't do yet

- The Kayıp Çocuk is "seen once, and gone": an NPC stands for everyone, always. It stays at
  380,600 after 1160 and answers "I have nothing to say to you yet." Needs per-player NPCs.
  It shows as GuardingKid (look 713).
