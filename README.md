# Stardew HTTP Bridge

SMAPI mod for Stardew Valley: a local HTTP bridge for spawning items and invoking in-game features.

Send a POST request to `http://127.0.0.1:8080/stardew/` (or your configured port) with a `CommandPayload` JSON body. The HTTP handler only queues requests; actions execute on the game thread.

## Configuration

Settings live in `config.json` in the mod folder (`Mods/Stardew_HTTP_Bridge/config.json`). The overlay options can also be edited in-game with [Generic Mod Config Menu](https://www.nexusmods.com/stardewvalley/mods/5098) (if installed):

```json
{
  "Port": 8087,
  "ToggleOverlayKey": "O",
  "ShowXpPopups": true,
  "ShowSkillProgress": true
}
```

`Port` defaults to `8080` if the file is missing. Restart the game after changing the port. `ToggleOverlayKey` hides/shows the forecast panels and HUD forecast (XP popups are controlled separately by `ShowXpPopups`). `ShowSkillProgress` adds numeric level progress under skill names in the skills menu.

| Field | Meaning |
|---|---|
| `Action` | Action ID (case-insensitive) |
| `Target` | Warp destination |
| `Id` | Item / sound / monster / hat / fish ID |
| `Amount` | Count or magnitude |
| `Duration` | Seconds for timed effects |
| `X`, `Y` | Optional warp tile coordinates |

```json
{ "Action": "spawn_item", "Id": "(O)74", "Amount": 1 }
```

## Action IDs

| `Action` | Effect | Parameters |
|---|---|---|
| `heal` | Restore HP and stamina to max | — |
| `spawn_item` | Add item to inventory | `Id` = `(O)<id>` or bare numeric ID, `random` picks from the pool below; `Amount` (default `1`) |
| `drink`, `eat` | Consume an item | `Id` = qualified item ID (default `(O)346`, Coffee) |
| `cash` | Add gold | `Amount` (default `500`) |
| `crash` | Remove gold | `Amount` (default `1000`) |
| `health` | Change HP | `Amount` (default `15`) |
| `energy` | Change stamina | `Amount` (default `15`) |
| `noise`, `sound` | Play a sound cue | `Id` = cue name (default: random from the list below) |
| `bomb` | Place bombs near the player | `Id` = `cherry`/`regular`/`mega` or `286`/`287`/`288` (also `random`); `Amount` (default `1`) |
| `warp` | Teleport the player | `Target` = location name, `random`, or empty; `X`/`Y` optional (default: safe arrival tile). IslandSouth/IslandWest need `Visited_Island` mail; IslandNorth needs `IS_ISLAND_NORTH_BRIDGE_FIXED`; IslandFarmHouse needs `Island_UpgradeHouse` mail. Random warp checks these conditions first. |
| `hat` | Equip a hat | `Id` = hat index (default: random `0..89`) |
| `shuffle` | Shuffle the inventory | — |
| `delete` | Delete one random inventory item | — |
| `speed` | Speed buff | `Amount` = bonus (default `3`), `Duration` seconds (default `10`) |
| `slug` | Slowness buff | `Amount` = slowdown (default `3`), `Duration` seconds (default `10`) |
| `freeze` | Lock player movement | `Duration` seconds (default `5`) |
| `reverse` | Invert movement controls | `Duration` seconds (default `10`) |
| `npc` | Show a random villager dialogue | — |
| `fish` | Open the bobber minigame | `Id` = fish item ID (default `(O)142`) |
| `monster`, `spawn_monster` | Spawn monsters | `Id` = monster type (default `random`/`adaptive`), `Amount` (default `1`) |
| `glitch`, `fake_crash` | Screen glitch + NPC scream | `Duration` seconds (default `3`) |

## Buff IDs

| Buff ID | Action | Effect |
|---|---|---|
| `firebot_speed` | `speed` | `BuffEffects.Speed = Amount`, duration `Duration * 1000` ms |
| `firebot_slug` | `slug` | `BuffEffects.Speed = -Amount`, duration `Duration * 1000` ms |

`freeze`, `reverse` and `glitch`/`fake_crash` are timed actions, not SMAPI buffs — their ID is the action name itself.

## Item IDs for `spawn_item`

With `Id: "random"` (or no `Id`), an item is picked from this weighted pool:

| Item ID | Weight | Count range |
|---|---|---|
| `330` | 10 | 1–5 |
| `382` | 10 | 1–5 |
| `378` | 8 | 1–4 |
| `380` | 8 | 1–3 |
| `390` | 6 | 5–10 |
| `388` | 6 | 5–10 |
| `80` | 6 | 1–3 |
| `771` | 6 | 3–6 |
| `535` | 5 | 1 |
| `536` | 5 | 1 |
| `537` | 4 | 1 |
| `749` | 3 | 1 |
| `60` | 2 | 1 |
| `62` | 2 | 1 |
| `64` | 2 | 1 |
| `66` | 2 | 1 |
| `68` | 2 | 1 |
| `70` | 1 | 1 |
| `72` | 5 | 1 |
| `788` | 4 | 1 |
| `337` | 4 | 1 |
| `74` | 2 | 1 |

## Bomb IDs for `bomb`

| `Id` | Qualified item ID |
|---|---|
| `cherry`, `286` | `(O)286` |
| `regular`, `287` | `(O)287` (default) |
| `mega`, `288` | `(O)288` |
| `random` | random of the three |

## Monster IDs for `monster` / `spawn_monster`

`bat`, `ghost`, `skeleton`, `serpent`, `shadow` / `shadowbrute`, `crab` / `rockcrab`, `mummy`, `fly`, `dust` / `dustspirit`; anything else spawns a green slime. `random` / `adaptive` picks a type unlocked by your mine progress.

## Sound IDs for `noise` / `sound`

With no `Id`, one of these cues is chosen at random:

```
Duck, cluck, rooster, cat, cow, pig, owl, crow,
ghost, parrot, slime, goat, dinosaur, mummyGasp,
thunder, gasp, stardrop, achievement, explosion, fireball,
wand, stairsdown, secret1, reward, yoba, portal, healSound,
levelUp, questcomplete, newArtifact, crystal, fairy, powerup,
hammer, coin, swordswipe, dirtyHit, discoverMineral,
axe, hoe, scissors, trashcan, openChest, shipment,
boulderBreak, clubhit, crit, slash, cast, pullItemFromWater,
dwop, boop, pluck, glug, sip, eating, gulp, grunt,
clack, purchase, sell, bubbles, furnace, woodWhack
```

## Warp locations for `warp`

`AnimalShop`, `ArchaeologyHouse`, `Backwoods`, `Beach`, `Blacksmith`, `BusStop`, `CommunityCenter`, `ElliottHouse`, `Farm`, `FishShop`, `Forest`, `HaleyHouse`, `Hospital`, `JojaMart`, `LeahHouse`, `ManorHouse`, `Mountain`, `Saloon`, `SamHouse`, `ScienceHouse`, `SeedShop`, `Sunroom`, `Tent`, `Town`, `Tunnel`, `WizardHouse`, `IslandSouth`, `IslandNorth`, `IslandFarmHouse`.

Unlock conditions for islands (checked by `GameStateQuery.CheckConditions` for random warp; explicit warp with a `Target` name bypasses them):
- `IslandSouth` → `PLAYER_HAS_MAIL Any Visited_Island`
- `IslandNorth` → `IS_ISLAND_NORTH_BRIDGE_FIXED`
- `IslandFarmHouse` → `PLAYER_HAS_MAIL Any Island_UpgradeHouse`

## Build

`dotnet build -c Release` (net6.0, `Pathoschild.Stardew.ModBuildConfig` 4.1.1).

## Multiplayer Sync Configuration

> **Note:** Skills, tools (`Axe`, `Hoe`, `Pickaxe`, `WateringCan`, raise-only), and seasonal starter seeds in the cabin giftbox are synchronized when a player joins. Profession sync is not implemented (`SyncProfessions` is reserved and logs a warning when enabled). Default seed IDs: Spring `(O)472`, Summer `(O)484`, Fall `(O)491`, Winter `(O)PowdermelonSeeds`.

| Field | Default | Purpose |
|---|---|---|
| `SyncToolsOnJoin` | `true` | Sync host tool upgrade levels to joining players |
| `SyncSkillsOnJoin` | `true` | Sync host skill levels/XP to joining players |
| `SyncProfessions` | `false` | Reserved; logs a warning if enabled (not implemented) |
| `SeasonalStarterSeeds` | `true` | Grant seasonal starter seeds to joining players |
| `SpringSeedId` | `"(O)472"` | Qualified item ID for Spring starter seeds |
| `SummerSeedId` | `"(O)484"` | Qualified item ID for Summer starter seeds |
| `FallSeedId` | `"(O)491"` | Qualified item ID for Fall starter seeds |
| `WinterSeedId` | `"(O)PowdermelonSeeds"` | Qualified item ID for Winter starter seeds |

## Бандли й Гюнтер у прогнозі

У панелях прогнозу жеод і таємничих скриньок біля кожного прогнозованого предмета можуть відображатися значки:
- `Б×N` — предмет потрібен для ще не виконаних слотів бандлів Community Center, де `N` — сумарна необхідна кількість за всіма відповідними незавершеними слотами.
- `Г` — предмет придатний для здачі в музей Гюнтера (`LibraryMuseum`) і ще не був зданий.

Обмеження:
- Інгредієнти з від'ємним ID (категорії), консервовані предмети, бандли Єнотів і бандли з частково обов'язковими слотами не враховуються (усі слоти в рядку бандла вважаються обов'язковими).
- Якщо обрано шлях Joja (`JojaMember`) або Community Center уже завершено, значки бандлів не показуються.

## Оверлей

Клавіша `ToggleOverlayKey` (за замовчуванням `O`) перемикає прогнозні панелі та HUD-прогноз. Налаштування можна змінити через Generic Mod Config Menu: HTTP-порт, клавішу оверлею й `ShowXpPopups`.

- **HUD** (під лічильником грошей): погода на завтра, щоденна удача та баф удачі, день народження жителя, а також компактні бейджі `КС` (неділя — ефір, середа — повтор) і `МТ` (день візиту мандрівного торговця). В інші дні бейджів немає; оновлюються один раз на день.
- **Меню навичок**: за `ShowSkillProgress` під кожною назвою навички пишеться `набрано/потрібно` — поточний XP і поріг наступного рівня (на 10-му рівні — поріг 10-го).
- **XP-попапи**: `ShowXpPopups` вмикає спливаючі `+N` над персонажем у кольорі відповідної навички (тривалість 120 тіків).
- **Меню інвентаря**: прогноз жеод і таємничих скриньок розташовані ліворуч одна під іншою; панель мандрівного торговця — праворуч і лише в дні його візиту. Предмети, потрібні для незавершених бандлів Community Center, мають пульсуючу рамку в слотах інвентаря (не показуються після Joja або завершення Community Center).

Усі панелі обмежуються межами `Game1.uiViewport` і не перекривають HUD під час подій.
