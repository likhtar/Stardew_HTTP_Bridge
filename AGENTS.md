# AGENTS.md

Public notes for `Stardew_HTTP_Bridge`: a local HTTP bridge for Stardew Valley that spawns items and invokes in-game features. Reply in Ukrainian.

## Architecture

- `HttpListener` on `http://127.0.0.1:<Port>/stardew/` (+ `localhost:<Port>`), default `8080`, configurable via `config.json` (`ModConfig.Port`). POST body = `CommandPayload` JSON (case-insensitive):
  `Action`, `Target`, `Id`, `Amount`, `Duration`, `X`, `Y`.
- HTTP handler only enqueues into a `ConcurrentQueue`; actions run on the game thread in `OnUpdateTicked` (guards `Context.IsWorldReady`). Never run game code on the HTTP thread.
- Supported actions (switch in `ExecuteCommand`): `heal`, `spawn_item`, `drink`/`eat`, `cash`, `crash`, `health`, `energy`, `noise`/`sound`, `bomb`, `warp`, `hat`, `shuffle`, `delete`, `speed`, `slug`, `freeze`, `reverse`, `npc`, `fish`, `monster`/`spawn_monster`.
- Full ID reference (actions, buffs, items, bombs, monsters, sounds, warp locations) lives in `README.md` — keep it there when adding features.
- HUD messages are in Ukrainian. Code style: `#nullable enable`, no code comments unless asked.

### Critical design decisions (learned the hard way)

- **Warp** (`TeleportPlayer`): NEVER use `GameLocation.getRandomTile()` — it can land the player in water/walls/off-map (unwinnable). Always warp to `location.GetData().DefaultArrivalTile` (the game's safe arrival point from `Data/Locations`). For random warp, pick only from the curated `SafeWarpLocations` list (Farm, Town, Beach, Saloon, SeedShop, …; mines/desert/caves excluded). Island locations (`IslandSouth`, `IslandNorth`, `IslandFarmHouse`) require extra checks via `WarpUnlockQueries` (`GameStateQuery.CheckConditions`). Unknown location name → log warning, skip warp (do NOT silently fall back to Farm).
- **Reverse controls**: do NOT flip `xVelocity/yVelocity` (janky, only works mid-motion). Instead swap `Game1.options.moveUpButton[0]` ↔ `moveDownButton[0]`, `moveLeftButton[0]` ↔ `moveRightButton[0]`; save originals, restore after `duration * 60` ticks in `OnUpdateTicked`. Guard with `_reverseActive`.
- **NPC dialogue**: pick from `Utility.getAllCharacters()` filtered by `c.IsVillager` (any location, not just current). Show via `npc.CurrentDialogue.Push(new Dialogue(npc, "en", text)); Game1.drawDialogue(npc);` — not `new DialogueBox(...)` directly.
- **Multiplayer sync**: `PeerConnected` enqueues player IDs into `_pendingJoins`, processed on the game thread in `OnUpdateTicked` (`ProcessPendingJoins`) once the guest is online and `homeLocation` is populated. Skills and tools (`Axe`, `Hoe`, `Pickaxe`, `WateringCan`) follow a raise-only rule. Cabin starter giftboxes are identified via `Chest.giftboxIsStarterGift`. Host mutates guest `Items` and `NetInt` fields directly; network delivery is only verified by testing with a second player.
- **Forecast badges (Bundles & Museum)**: кеш потрібних для бандлів предметів оновлюється не частіше ніж раз на 30 тиків (і при зміні меню); значки (`Б×N`, `Г`) малюються прямокутниками через `GetPixelTexture` і текстом без ігрових текстур.

## Build

`dotnet build -c Release` (net6.0, `Pathoschild.Stardew.ModBuildConfig` 4.1.1). ModBuildConfig auto-copies the mod to the game's Mods folder and generates a release zip. No `GamePath` needed — it auto-detects the Steam install.
