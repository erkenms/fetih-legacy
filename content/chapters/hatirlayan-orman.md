# 4. Hatırlayan Orman (30-40)

Data: [data/quests/hatirlayan-orman.json](../../data/quests/hatirlayan-orman.json). New NPC on
1011: Kayıp Çocuk 1310 (580,360), beside the BlueElf.

| ID | Name | Giver | Steps | Share |
|---|---|---|---|---|
| 1300 | Uykuda Soygun | Ayla | 15 Bandit → Bahadır | 0.55 |
| 1320 | Gece Gelen Haydutlar | Nuri | 15 Bandit | 0.55 |
| 1340 | İkinci Rüya | Ayla | Tan Dede (1002) | 0.35 |
| 1350 | Ormanın Haritası | İhsan | 15 Bandit | 0.55 |
| 1301 | Geçen Yılın Çiftçileri | Bahadır | 8 BanditL33 | 0.55 |
| 1321 | Uyurgezer Haydutlar | Nuri | 15 Bandit, 6 BanditL33 | 0.65 |
| 1351 | Batı Patikaları | İhsan | 18 Bandit, 6 BanditL33 | 0.65 |
| 1302 | Hatıra Hırsızları | Bahadır | 15 Ratling → Ayla | 0.55 |
| 1360 | Rüya İlacı | Nuri | 15 Ratling | 0.55 |
| 1303 | Dikişlerin Yönü | Ayla | İhsan | 0.3 |
| 1322 | Haydut Başı | Nuri | CateranBoss → Bahadır | 0.75 |
| 1330 | Çalınan Hatıralar | Ayla | 15 Ratling | 0.55 |
| 1304 | Tek Yön | İhsan | 15 Ratling, 6 FireRatL38 | 0.65 |
| 1323 | Uyanan Çiftçiler | Bahadır | Nuri | 0.3 |
| 1331 | Depocunun Anahtarı | Ayla | Anka Warehouseman | 0.3 |
| 1341 | Pazartesinin Sonu | Tan Dede | Kayıp Çocuk | 0.35 |
| 1361 | Son Doz | Nuri | 15 Ratling, 8 FireRatL38 | 0.65 |
| 1305 | Cebin Kapısı | İhsan | 20 Ratling → Bahadır | 0.65 |
| 1332 | Ateşli Fareler | Ayla | 8 FireRatL38 | 0.55 |
| 1333 | Generalin Hatırası | Ayla | 20 Ratling → Bahadır | 0.65 |
| 1352 | Harita Bitti | İhsan | Leyla (1002) | 0.35 |
| 1362 | Şifa | Nuri | Bahadır | 0.3 |
| 1306 | Cebin Bekçisi | Bahadır | BlueElf | 0.8 |
| 1307 | Cebin Kalbi | Bahadır | Kayıp Çocuk → Ayla | 0.35 |

Shares: 12.45 of 12.5. The play-through at 80% pace has 3-5 open from 30 to 39.

## Assumptions

- The rats' stolen memories (collect, talk) are kills and talks; with `collect`, 1330 and 1332
  drop memories that 1331 and 1333 hand back.
- Ayla's second dream closes Tan Dede's lost day: he taught the Kayıp Çocuk a song, and the
  child kept the day.
- CateranBoss and BlueElf respawn in 5 minutes instead of an hour.
- FireRatL38 (24 on the map) and BanditL33 (46) are few; counts are 6-8.

## Plan problems

- No dungeon. `EnterPocket` doesn't exist, so the BlueElf stays on 1011 and 1306 kills it
  there; the Kayıp Çocuk waits beside it. Map 1012 is also already in use: its portal comes
  from Maymunşehir's canyon (1020), it has the NPCs BoldBoy and Daniel, and its flag is
  `NeverWound`. Once the handler exists: 1305 ends with entering the pocket, 1306 is in 1012.
- The Kayıp Çocuk stands for everyone, before 1306 too, in the BlueElf's spawn area.
