# 3. Anka Yolu (20-30)

Data: [data/quests/anka-yolu.json](../../data/quests/anka-yolu.json). New NPCs on 1011: General
Bahadır 1210 (236,258), Prenses Ayla 1211 (240,245), Hekim Nuri 1212 (210,262), Kaşif İhsan
1213 (270,260).

| ID | Name | Giver | Steps | Share |
|---|---|---|---|---|
| 1200 | Generale Mektup | Demir | 12 Poltergeist | 0.7 |
| 1250 | Batıdaki Sesler | Leyla | 12 Poltergeist | 0.65 |
| 1252 | Batıdaki Kuzen | Lale | 12 Poltergeist | 0.65 |
| 1201 | Ağır Hayaletler | Demir | 6 HeavyGhostL23 | 0.6 |
| 1251 | Ağır Adımlar | Leyla | 10 Poltergeist, 6 HeavyGhostL23 | 0.6 |
| 1202 | Yol Kesen Hayalet | Demir | BattleGhost | 0.85 |
| 1254 | Uzun Yol İksiri | Pharmacist | 12 Poltergeist | 0.65 |
| 1203 | Anka Kalesi | Demir | Bahadır | 0.35 |
| 1220 | Yürüyen Yol | İhsan | Anka Conductress, İhsan | 0.35 |
| 1253 | Dedenin Sorusu | Tan Dede | Ayla | 0.35 |
| 1255 | Ters Bağlı İnekler | Lale | 15 Poltergeist | 0.65 |
| 1204 | Generalin Şüphesi | Bahadır | 12 WingedSnake | 0.65 |
| 1230 | Başkasının Rüyası | Ayla | Anka Warehouseman, Ayla | 0.35 |
| 1240 | Rüya Hastaları | Nuri | 10 WingedSnake | 0.65 |
| 1221 | Haritanın Kenarı | İhsan | 10 WingedSnake | 0.65 |
| 1205 | Yuvanın Bekçileri | Bahadır | 6 WingedSnakeL28 | 0.6 |
| 1231 | Yılanın Rüyası | Ayla | 10 WingedSnake | 0.65 |
| 1241 | Uyuyan Nöbetçi | Nuri | Bahadır | 0.35 |
| 1222 | Yol Yine Kaydı | İhsan | 12 WingedSnake | 0.65 |
| 1242 | Pul İlacı | Bahadır | 12 WingedSnake or L28 → Nuri | 0.65 |
| 1206 | Dikişten Çıkan Yılan | Bahadır | FireSnake | 0.85 |
| 1207 | General İnandı | Bahadır | Ayla | 0.35 |

Shares: 12.8 of 12.5. The play-through at 80% pace has 3-5 open from 20 to 29 (6 once at 25,
when Anka opens).

## Assumptions

- Anka's side threads open by level (24-25), not after the BattleGhost, so the player isn't
  stuck behind one boss. The main line still goes through it.
- Kaşif İhsan's moving road ("reach") is a talk to the Anka Conductress and snake kills; with
  `reach`, 1220-1222 become walks to points north of the castle.
- Ayla's "check one dream" (talk, reach) is a talk to the Anka Warehouseman.
- Hekim Nuri's patients ("collect" from WingedSnake) are kills; with `collect`, scales drop.
- Anka's Pharmacist, Blacksmith, Armorer and Storekeeper are shops (role 1) whose click may
  never reach the server, so no quest talks to them.
- HeavyGhostL23 (14 on the map) and WingedSnakeL28 (14) are few; counts are 6.
- BattleGhost and FireSnake respawn in 5 minutes instead of an hour.

## Can't do yet

- The weapon trial at the class master (`WeaponTrial` handler) is left out. Once it exists,
  a quest around 25 at the İkizşehir class masters.
- General Bahadır shows as GeneralBravery, the same look as NPC 31 in İkizşehir. Ayla shows
  as Princess, Nuri as DoctorMurphy, İhsan as OldExplorer.
