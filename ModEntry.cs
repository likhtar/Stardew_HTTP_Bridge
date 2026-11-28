#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Buffs;
using StardewValley.Internal;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.Monsters;
using StardewValley.Objects;
using StardewValley.Tools;

namespace Stardew_HTTP_Bridge
{
    public class CommandPayload
    {
        public string Action { get; set; } = "";
        public string Target { get; set; } = "";
        public string Id { get; set; } = "";
        public int Amount { get; set; } = 0;
        public int Duration { get; set; } = 0;
        public int X { get; set; } = -1;
        public int Y { get; set; } = -1;
    }

    public class ModEntry : Mod
    {
        private HttpListener? _listener;
        private ModConfig _config = null!;
        private int _activePort = 0;
        private bool _showOverlay = true;
        private readonly int[] _prevXp = new int[5];
        private readonly List<XpPopup> _xpPopups = new();
        private int _merchantCacheTotalDays = -1;
        private readonly List<(Item Item, int Price)> _merchantStockCache = new();
        private int _hudBadgeDay = -1;
        private bool _queenOfSauceBadgeVisible;
        private bool _merchantBadgeVisible;
        private readonly ConcurrentQueue<CommandPayload> _commandQueue = new();
        private readonly ConcurrentQueue<long> _pendingJoins = new();
        private readonly Dictionary<long, int> _joinAttempts = new();
        private readonly Random _random = new();
        private int _reverseTicks = 0;
        private bool _reverseActive = false;
        private int _freezeTicks = 0;
        private bool _freezeActive = false;
        private InputButton _origMoveUp;
        private InputButton _origMoveDown;
        private InputButton _origMoveLeft;
        private InputButton _origMoveRight;

        private int _cachedMineDepth = 0;
        private bool _hasSkullKey = false;
        private bool _hasRustyKey = false;

        private int _glitchTicks = 0;
        private Texture2D? _pixelTexture;

        private uint _geodeCacheCounter = uint.MaxValue;
        private Dictionary<string, (string LootText, bool Rare)[]> _geodeLootCache = new();
        private List<Item> _geodeItems = new();
        private bool _geodeListInitialized = false;

        private uint _boxCacheCounter = uint.MaxValue;
        private Dictionary<string, (string LootText, bool Rare)[]> _boxLootCache = new();
        private List<Item> _boxItems = new();
        private bool _boxListInitialized = false;

        private Dictionary<string, (string QualifiedId, int Stack, int Quality)[]> _geodeLootMetaCache = new();
        private Dictionary<string, (string QualifiedId, int Stack, int Quality)[]> _boxLootMetaCache = new();
        private Dictionary<string, (int BundleCount, bool Museum)[]> _geodeBadgeCache = new();
        private Dictionary<string, (int BundleCount, bool Museum)[]> _boxBadgeCache = new();
        private int _bundleCacheTick = -100;
        private readonly Dictionary<string, List<(int Count, int MinQuality)>> _neededBundleItems = new();
        private bool _bundlesDisabled = false;
        private bool _museumWarned = false;

        private struct XpPopup
        {
            public int Amount;
            public int Skill;
            public Vector2 WorldPos;
            public int TicksLeft;

            public XpPopup(int amount, int skill, Vector2 worldPos)
            {
                Amount = amount;
                Skill = skill;
                WorldPos = worldPos;
                TicksLeft = 120;
            }
        }

        private static readonly int[] SkillRowXpIndices = { 0, 3, 2, 1, 4 };

        private static readonly string[] GeodeIds =
        {
            "(O)535", "(O)536", "(O)537", "(O)749", "(O)116", "(O)791"
        };

        private static readonly string[] BoxIds =
        {
            "(O)MysteryBox", "(O)GoldenMysteryBox"
        };

        private static readonly HashSet<string> RareLootIds = new()
        {
            "(O)74", "(O)72", "(O)386", "(O)384"
        };

        private static readonly (string Id, int Weight, int Min, int Max)[] RandomItemPool =
        {
            ("330", 10, 1, 5),
            ("382", 10, 1, 5),
            ("378", 8, 1, 4),
            ("380", 8, 1, 3),
            ("390", 6, 5, 10),
            ("388", 6, 5, 10),
            ("80", 6, 1, 3),
            ("771", 6, 3, 6),
            ("535", 5, 1, 1),
            ("536", 5, 1, 1),
            ("537", 4, 1, 1),
            ("749", 3, 1, 1),
            ("60", 2, 1, 1),
            ("62", 2, 1, 1),
            ("64", 2, 1, 1),
            ("66", 2, 1, 1),
            ("68", 2, 1, 1),
            ("70", 1, 1, 1),
            ("72", 5, 1, 1),
            ("788", 4, 1, 1),
            ("337", 4, 1, 1),
            ("74", 2, 1, 1)
        };

        private (string Id, int Min, int Max) PickRandomItem()
        {
            int total = RandomItemPool.Sum(entry => entry.Weight);
            int roll = _random.Next(total);
            foreach (var entry in RandomItemPool)
            {
                roll -= entry.Weight;
                if (roll < 0)
                {
                    return (entry.Id, entry.Min, entry.Max);
                }
            }
            return (RandomItemPool[^1].Id, 1, 1);
        }

        private static readonly string[] CreepySounds = { "ghost", "mummyGasp", "owl", "thunder", "secret1" };

        private static readonly (string Type, int MinMineDepth, bool NeedsSkullKey)[] MonsterProgression =
        {
            ("slime", 0, false),
            ("bat", 0, false),
            ("crab", 0, false),
            ("fly", 0, false),
            ("dust", 40, false),
            ("ghost", 51, false),
            ("skeleton", 71, false),
            ("serpent", 0, true),
            ("shadow", 0, true),
        };

        private static readonly string[] SafeWarpLocations =
        {
            "AnimalShop", "ArchaeologyHouse", "Backwoods", "Beach", "Blacksmith",
            "BusStop", "CommunityCenter", "ElliottHouse", "Farm", "FishShop",
            "Forest", "HaleyHouse", "Hospital", "JojaMart", "LeahHouse",
            "ManorHouse", "Mountain", "Saloon", "SamHouse", "ScienceHouse",
            "SeedShop", "Sunroom", "Tent", "Town", "Tunnel", "WizardHouse",
            "IslandSouth", "IslandNorth", "IslandFarmHouse"
        };

        private static readonly Dictionary<string, string> WarpUnlockQueries = new()
        {
            ["IslandSouth"] = "PLAYER_HAS_MAIL Any Visited_Island",
            ["IslandNorth"] = "IS_ISLAND_NORTH_BRIDGE_FIXED",
            ["IslandFarmHouse"] = "PLAYER_HAS_MAIL Any Island_UpgradeHouse"
        };

        public override void Entry(IModHelper helper)
        {
            _config = Helper.ReadConfig<ModConfig>();
            helper.Events.GameLoop.GameLaunched += OnGameLaunched;
            helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;
            helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
            helper.Events.GameLoop.DayStarted += OnDayStarted;
            helper.Events.Display.RenderedWorld += OnRenderedWorld;
            helper.Events.Display.RenderedHud += OnRenderedHud;
            helper.Events.Display.RenderedActiveMenu += OnRenderedActiveMenu;
            helper.Events.Display.MenuChanged += OnMenuChanged;
            helper.Events.Input.ButtonsChanged += OnButtonsChanged;
            helper.Events.Multiplayer.PeerConnected += OnPeerConnected;
            StartHttpServer();
        }

        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            var configMenu = Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
            if (configMenu == null) return;

            configMenu.Register(
                mod: ModManifest,
                reset: () => _config = new ModConfig(),
                save: () =>
                {
                    Helper.WriteConfig(_config);
                    if (_activePort != _config.Port)
                    {
                        RestartHttpServer();
                    }
                }
            );

            configMenu.AddTextOption(
                mod: ModManifest,
                getValue: () => _config.Port.ToString(),
                setValue: value =>
                {
                    if (int.TryParse(value.Trim(), out int port) && port is >= 1 and <= 65535)
                    {
                        _config.Port = port;
                    }
                },
                name: () => "HTTP Порт",
                tooltip: () => "Порт для HTTP-сервера (за замовчуванням 8080)."
            );

            configMenu.AddKeybindList(
                mod: ModManifest,
                getValue: () => _config.ToggleOverlayKey,
                setValue: value => _config.ToggleOverlayKey = value,
                name: () => "Клавіша оверлею",
                tooltip: () => "Клавіша для перемикання видимості оверлею передбачень (жеоди, скриньки та удача). За замовчуванням O."
            );

            configMenu.AddBoolOption(
                mod: ModManifest,
                getValue: () => _config.ShowXpPopups,
                setValue: value => _config.ShowXpPopups = value,
                name: () => "Показувати XP",
                tooltip: () => "Відображати отриманий досвід над персонажем."
            );

            configMenu.AddBoolOption(
                mod: ModManifest,
                getValue: () => _config.ShowSkillProgress,
                setValue: value => _config.ShowSkillProgress = value,
                name: () => "Прогрес навичок",
                tooltip: () => "Писати набраний/потрібний досвід під назвами навичок у меню навичок."
            );
        }

        private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
        {
            if (!Context.IsWorldReady) return;
            if (Game1.keyboardDispatcher?.Subscriber != null) return;

            if (_config.ToggleOverlayKey.JustPressed())
            {
                _showOverlay = !_showOverlay;
            }
        }

        private void OnMenuChanged(object? sender, MenuChangedEventArgs e)
        {
            _bundleCacheTick = -100;
        }

        private void OnPeerConnected(object? sender, PeerConnectedEventArgs e)
        {
            if (!Context.IsMainPlayer) return;
            _pendingJoins.Enqueue(e.Peer.PlayerID);
            Monitor.Log($"[Multiplayer] Гравець {e.Peer.PlayerID} підключився, додано в чергу синхронізації.", LogLevel.Info);
        }

        private void ProcessPendingJoins()
        {
            if (!Context.IsMainPlayer) return;

            int n = _pendingJoins.Count;
            for (int i = 0; i < n; i++)
            {
                if (!_pendingJoins.TryDequeue(out long id)) break;

                Farmer? farmer = Game1.GetPlayer(id);
                bool ready = farmer != null && Game1.otherFarmers.ContainsKey(id) && !string.IsNullOrEmpty(farmer.homeLocation.Value);

                if (!ready)
                {
                    _joinAttempts.TryGetValue(id, out int attempts);
                    attempts++;
                    if (attempts < 600)
                    {
                        _joinAttempts[id] = attempts;
                        _pendingJoins.Enqueue(id);
                    }
                    else
                    {
                        _joinAttempts.Remove(id);
                        Monitor.Log($"[Multiplayer] Гравець {id} не став готовим за 600 спроб, синхронізацію скасовано.", LogLevel.Warn);
                    }
                    continue;
                }

                _joinAttempts.Remove(id);
                if (_config.SyncSkillsOnJoin)
                {
                    SyncSkills(farmer!);
                }
                if (_config.SyncProfessions)
                {
                    Monitor.Log("[Multiplayer] Синхронізацію професій не реалізовано.", LogLevel.Warn);
                }
                if (_config.SyncToolsOnJoin)
                {
                    SyncTools(farmer!);
                }
                if (_config.SeasonalStarterSeeds)
                {
                    SyncSeasonalSeeds(farmer!);
                }
            }
        }

        private void SyncSkills(Farmer guest)
        {
            Farmer host = Game1.player;
            var skills = new (string Name, Netcode.NetInt HostLevel, Netcode.NetInt GuestLevel, int XpIndex)[]
            {
                ("Фермерство", host.farmingLevel, guest.farmingLevel, 0),
                ("Рибалка", host.fishingLevel, guest.fishingLevel, 1),
                ("Збиральство", host.foragingLevel, guest.foragingLevel, 2),
                ("Шахтарство", host.miningLevel, guest.miningLevel, 3),
                ("Бійництво", host.combatLevel, guest.combatLevel, 4),
                ("Удача", host.luckLevel, guest.luckLevel, 5)
            };

            List<string> raised = new();
            foreach (var (name, hostLevel, guestLevel, xpIndex) in skills)
            {
                if (hostLevel.Value > guestLevel.Value)
                {
                    guestLevel.Value = hostLevel.Value;
                    guest.experiencePoints[xpIndex] = Math.Max(guest.experiencePoints[xpIndex], host.experiencePoints[xpIndex]);
                    raised.Add(name);
                }
            }

            if (raised.Count > 0)
            {
                Monitor.Log($"[Multiplayer] Піднято скіли для {guest.Name}: {string.Join(", ", raised)}.", LogLevel.Info);
            }
            else
            {
                Monitor.Log($"[Multiplayer] Для {guest.Name} скіли вже не нижчі за хостові.", LogLevel.Info);
            }
        }

        private void SyncTools(Farmer guest)
        {
            var toolTypes = new (string Name, Func<Item?, bool> Match)[]
            {
                ("Сокира", i => i is Axe),
                ("Мотика", i => i is Hoe),
                ("Кайло", i => i is Pickaxe),
                ("Лійка", i => i is WateringCan)
            };

            List<string> upgraded = new();
            foreach (var (name, match) in toolTypes)
            {
                Tool? hostTool = Game1.player.Items.FirstOrDefault(match) as Tool;
                Tool? guestTool = guest.Items.FirstOrDefault(match) as Tool;
                if (hostTool == null || guestTool == null) continue;

                if (hostTool.UpgradeLevel > guestTool.UpgradeLevel)
                {
                    guestTool.UpgradeLevel = hostTool.UpgradeLevel;
                    upgraded.Add($"{name} (рівень {hostTool.UpgradeLevel})");
                }
            }

            if (upgraded.Count > 0)
            {
                Monitor.Log($"[Multiplayer] Підвищено інструменти для {guest.Name}: {string.Join(", ", upgraded)}.", LogLevel.Info);
            }
            else
            {
                Monitor.Log($"[Multiplayer] Для {guest.Name} інструменти вже не нижчі за хостові.", LogLevel.Info);
            }
        }

        private Cabin? FindCabin(Farmer guest)
        {
            Cabin? cabin = Game1.getLocationFromName(guest.homeLocation.Value) as Cabin;
            return cabin ?? Game1.locations.OfType<Cabin>().FirstOrDefault(c => c.OwnerId == guest.UniqueMultiplayerID);
        }

        private void SyncSeasonalSeeds(Farmer guest)
        {
            Cabin? cabin = FindCabin(guest);
            if (cabin == null)
            {
                Monitor.Log($"[Multiplayer] Кабіну для гравця {guest.Name} не знайдено.", LogLevel.Warn);
                return;
            }

            Chest? giftBox = cabin.objects.Values.OfType<Chest>().FirstOrDefault(c => c.giftboxIsStarterGift.Value);
            if (giftBox == null)
            {
                Monitor.Log($"[Multiplayer] Стартовий пакунок у кабіні {guest.Name} відсутній (уже відкрито).", LogLevel.Info);
                return;
            }

            string? seasonalId = Game1.currentSeason switch
            {
                "spring" => _config.SpringSeedId,
                "summer" => _config.SummerSeedId,
                "fall" => _config.FallSeedId,
                "winter" => _config.WinterSeedId,
                _ => null
            };
            if (string.IsNullOrWhiteSpace(seasonalId))
            {
                Monitor.Log($"[Multiplayer] Невідомий сезон '{Game1.currentSeason}', заміну стартового насіння скасовано.", LogLevel.Warn);
                return;
            }
            if (!ItemRegistry.Exists(seasonalId))
            {
                Monitor.Log($"[Multiplayer] Недійсний ID сезонного насіння '{seasonalId}', заміну скасовано.", LogLevel.Warn);
                return;
            }

            bool replacedAny = false;
            for (int i = 0; i < giftBox.Items.Count; i++)
            {
                if (giftBox.Items[i] is StardewValley.Object obj && obj.Category == StardewValley.Object.SeedsCategory)
                {
                    if (obj.QualifiedItemId == seasonalId) continue;

                    int stack = obj.Stack;
                    Item? replacement = ItemRegistry.Create(seasonalId, stack);
                    if (replacement == null) continue;

                    string oldName = obj.DisplayName;
                    string oldId = obj.QualifiedItemId;
                    giftBox.Items[i] = replacement;
                    replacedAny = true;
                    Monitor.Log($"[Multiplayer] Для {guest.Name} замінено стартове насіння {oldName} ({oldId}) x{stack} на {replacement.DisplayName} ({seasonalId}) x{stack}.", LogLevel.Info);
                }
            }

            if (!replacedAny)
            {
                Monitor.Log($"[Multiplayer] Для {guest.Name} заміна стартового насіння не потрібна.", LogLevel.Info);
            }
        }

        private void StartHttpServer()
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://127.0.0.1:{_config.Port}/stardew/");
                _listener.Prefixes.Add($"http://localhost:{_config.Port}/stardew/");
                _listener.Start();
                _activePort = _config.Port;
                Monitor.Log($"HTTP Server started on 127.0.0.1:{_config.Port} and localhost:{_config.Port}", LogLevel.Info);
                _listener.BeginGetContext(OnHttpRequest, null);
            }
            catch (Exception ex)
            {
                Monitor.Log($"Failed to start HTTP Server on port {_config.Port}: {ex.Message}", LogLevel.Error);
            }
        }

        private void StopHttpServer()
        {
            try
            {
                if (_listener != null)
                {
                    if (_listener.IsListening)
                    {
                        _listener.Stop();
                    }
                    _listener.Close();
                    _listener = null;
                }
            }
            catch (Exception ex)
            {
                Monitor.Log($"Error stopping HTTP Server: {ex.Message}", LogLevel.Warn);
            }
        }

        private void RestartHttpServer()
        {
            StopHttpServer();
            StartHttpServer();
        }

        private void OnHttpRequest(IAsyncResult result)
        {
            if (_listener == null || !_listener.IsListening) return;

            try
            {
                HttpListenerContext context = _listener.EndGetContext(result);
                _listener.BeginGetContext(OnHttpRequest, null);

                HttpListenerRequest request = context.Request;
                HttpListenerResponse response = context.Response;

                if (request.HttpMethod == "POST")
                {
                    using StreamReader reader = new(request.InputStream, request.ContentEncoding);
                    string body = reader.ReadToEnd();

                    var payload = JsonSerializer.Deserialize<CommandPayload>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (payload != null)
                    {
                        _commandQueue.Enqueue(payload);
                    }

                    byte[] buffer = Encoding.UTF8.GetBytes("{\"status\":\"ok\"}");
                    response.ContentType = "application/json";
                    response.ContentLength64 = buffer.Length;
                    response.OutputStream.Write(buffer, 0, buffer.Length);
                }
                else
                {
                    response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                }

                response.OutputStream.Close();
            }
            catch (Exception ex)
            {
                Monitor.Log($"HTTP handling error: {ex.Message}", LogLevel.Error);
            }
        }

        private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            CacheProgression();
            CacheXpBaseline();
        }

        private void OnDayStarted(object? sender, DayStartedEventArgs e)
        {
            CacheProgression();
            CacheXpBaseline();
        }

        private void CacheXpBaseline()
        {
            for (int i = 0; i < _prevXp.Length; i++)
            {
                _prevXp[i] = Game1.player.experiencePoints[i];
            }
        }

        private void CacheProgression()
        {
            if (!Context.IsWorldReady) return;
            _cachedMineDepth = Game1.player.deepestMineLevel;
            _hasSkullKey = Game1.MasterPlayer.mailReceived.Contains("HasSkullKey");
            _hasRustyKey = Game1.MasterPlayer.mailReceived.Contains("HasRustyKey");

            var pool = MonsterProgression.Where(m =>
                _cachedMineDepth >= m.MinMineDepth &&
                (!m.NeedsSkullKey || _hasSkullKey)
            ).Select(m => m.Type).ToList();

            Monitor.Log($"[Progression] Шахта: {_cachedMineDepth} | SkullKey: {_hasSkullKey} | RustyKey: {_hasRustyKey} | Доступні монстри: {string.Join(", ", pool)}", LogLevel.Info);
        }

        private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            if (!Context.IsWorldReady) return;

            ProcessPendingJoins();

            for (int i = _xpPopups.Count - 1; i >= 0; i--)
            {
                XpPopup popup = _xpPopups[i];
                popup.TicksLeft--;
                _xpPopups[i] = popup;
                if (popup.TicksLeft <= 0) _xpPopups.RemoveAt(i);
            }

            var xp = Game1.player.experiencePoints;
            for (int skill = 0; skill < _prevXp.Length; skill++)
            {
                int gained = xp[skill] - _prevXp[skill];
                if (_config.ShowXpPopups && gained > 0)
                {
                    Point foot = Game1.player.StandingPixel;
                    Vector2 spawnPos = new(foot.X + _random.Next(-14, 15), foot.Y + 8);
                    _xpPopups.Add(new XpPopup(gained, skill, spawnPos));
                }
                _prevXp[skill] = xp[skill];
            }

            if (_freezeTicks > 0)
            {
                Game1.player.forceTimePass = true;
                Game1.player.canMove = false;
                Game1.player.canOnlyWalk = true;
                if (--_freezeTicks == 0)
                {
                    Game1.player.forceTimePass = false;
                    Game1.player.canMove = true;
                    Game1.player.canOnlyWalk = false;
                    _freezeActive = false;
                    Game1.addHUDMessage(new HUDMessage("Розморожено!", HUDMessage.newQuest_type));
                }
            }

            if (_reverseTicks > 0 && --_reverseTicks == 0)
            {
                RestoreMoveBindings();
            }

            while (_commandQueue.TryDequeue(out var cmd))
            {
                ExecuteCommand(cmd);
            }
        }

        private void ExecuteCommand(CommandPayload cmd)
        {
            Monitor.Log($"[Firebot] Виконання дії: {cmd.Action} (ID: {cmd.Id})", LogLevel.Info);
            int amount = cmd.Amount;
            int duration = cmd.Duration > 0 ? cmd.Duration : 10;

            switch (cmd.Action.ToLower())
            {
                case "heal":
                    Game1.player.health = Game1.player.maxHealth;
                    Game1.player.stamina = Game1.player.maxStamina.Value;
                    Game1.addHUDMessage(new HUDMessage("HP та Енергію відновлено!", HUDMessage.newQuest_type));
                    break;

                case "spawn_item":
                    if (string.IsNullOrEmpty(cmd.Id) || cmd.Id.Equals("random", StringComparison.OrdinalIgnoreCase))
                    {
                        var (rndId, min, max) = PickRandomItem();
                        int rndCount = min >= max ? min : _random.Next(min, max + 1);
                        Item? item = ItemRegistry.Create($"(O){rndId}", rndCount);
                        if (item != null)
                        {
                            Game1.player.addItemByMenuIfNecessary(item);
                            Game1.addHUDMessage(new HUDMessage($"Отримано: {item.DisplayName} x{rndCount}", HUDMessage.newQuest_type));
                        }
                    }
                    else if (!string.IsNullOrEmpty(cmd.Id))
                    {
                        int count = amount > 0 ? amount : 1;
                        string itemId = cmd.Id.StartsWith("(") ? cmd.Id : $"(O){cmd.Id}";
                        Item? item = ItemRegistry.Create(itemId, count);
                        if (item != null)
                        {
                            Game1.player.addItemByMenuIfNecessary(item);
                            Game1.addHUDMessage(new HUDMessage($"Отримано: {item.DisplayName} x{count}", HUDMessage.newQuest_type));
                        }
                    }
                    break;

                case "drink":
                case "eat":
                    string drinkId = string.IsNullOrEmpty(cmd.Id) ? "(O)346" : cmd.Id;
                    if (ItemRegistry.Create(drinkId) is StardewValley.Object drinkObj)
                    {
                        Game1.player.eatObject(drinkObj);
                    }
                    break;

                case "cash":
                    int gain = amount != 0 ? amount : 500;
                    Game1.player.Money += gain;
                    Game1.addHUDMessage(new HUDMessage($"+{gain}G", HUDMessage.newQuest_type));
                    break;

                case "crash":
                    int loss = amount != 0 ? amount : 1000;
                    Game1.player.Money = Math.Max(0, Game1.player.Money - loss);
                    Game1.addHUDMessage(new HUDMessage($"-{loss}G", HUDMessage.error_type));
                    break;

                case "health":
                    int hpChange = amount != 0 ? amount : 15;
                    Game1.player.health = Math.Clamp(Game1.player.health + hpChange, 1, Game1.player.maxHealth);
                    break;

                case "energy":
                    int staminaChange = amount != 0 ? amount : 15;
                    Game1.player.stamina = Math.Clamp(Game1.player.stamina + staminaChange, -100, Game1.player.maxStamina.Value);
                    break;

                case "noise":
                case "sound":
                    string sound = string.IsNullOrEmpty(cmd.Id) ? GetRandomSound() : cmd.Id;
                    Game1.playSound(sound);
                    Monitor.Log($"[Sound] Відтворено звук: {sound}", LogLevel.Info);
                    break;

                case "bomb":
                    int bombCount = cmd.Amount > 0 ? cmd.Amount : 1;
                    for (int i = 0; i < bombCount; i++)
                    {
                        SpawnBomb(cmd.Id);
                    }
                    break;

                case "warp":
                    TeleportPlayer(cmd.Target, cmd.X, cmd.Y);
                    break;

                case "hat":
                    string hatId = string.IsNullOrEmpty(cmd.Id) ? _random.Next(0, 90).ToString() : cmd.Id;
                    Game1.player.hat.Value = new Hat(hatId);
                    break;

                case "shuffle":
                    var items = Game1.player.Items.ToList();
                    var shuffled = items.OrderBy(_ => _random.Next()).ToList();
                    for (int i = 0; i < items.Count; i++)
                    {
                        Game1.player.Items[i] = shuffled[i];
                    }
                    Game1.addHUDMessage(new HUDMessage("Інвентар перемішано!", HUDMessage.error_type));
                    break;

                    case "delete":
                        var validIndices = Enumerable.Range(0, Game1.player.Items.Count)
                            .Where(i => Game1.player.Items[i] != null).ToList();
                        if (validIndices.Count > 0)
                        {
                            int indexToRemove = validIndices[_random.Next(validIndices.Count)];
                            Item itemToRemove = Game1.player.Items[indexToRemove];
                            string itemName = itemToRemove.DisplayName;

                            Game1.player.Items[indexToRemove] = null;
                            Game1.addHUDMessage(new HUDMessage($"Видалено предмет: {itemName}", HUDMessage.error_type));

                            // Вивід у консоль SMAPI та лог-файл:
                            Monitor.Log($"[Delete] Видалено предмет з інвентаря: {itemName}", LogLevel.Info);
                        }
                        else
                        {
                            Monitor.Log("[Delete] Інвентар порожній, нічого видаляти.", LogLevel.Warn);
                        }
                        break;

                case "speed":
                    int speedVal = amount != 0 ? amount : 3;
                    Game1.player.applyBuff(new Buff("firebot_speed", "Speed Boost", "Speed", duration * 1000, null, -1, new BuffEffects { Speed = { speedVal } }));
                    break;

                case "slug":
                    int slowVal = amount != 0 ? -amount : -3;
                    Game1.player.applyBuff(new Buff("firebot_slug", "Slowness", "Slug", duration * 1000, null, -1, new BuffEffects { Speed = { slowVal } }));
                    break;

                case "freeze":
                    int freezeSec = duration > 0 ? duration : 5;
                    if (_freezeActive) break;
                    _freezeActive = true;
                    Game1.player.forceTimePass = true;
                    Game1.player.canMove = false;
                    Game1.player.canOnlyWalk = true;
                    _freezeTicks = freezeSec * 60;
                    Game1.addHUDMessage(new HUDMessage($"Заморожено на {freezeSec} сек!", HUDMessage.error_type));
                    break;

                case "reverse":
                    int reverseSec = duration > 0 ? duration : 10;
                    if (_reverseActive) break;
                    if (!_freezeActive && !_reverseActive)
                    {
                        _origMoveUp = Game1.options.moveUpButton[0];
                        _origMoveDown = Game1.options.moveDownButton[0];
                        _origMoveLeft = Game1.options.moveLeftButton[0];
                        _origMoveRight = Game1.options.moveRightButton[0];
                    }
                    _reverseActive = true;
                    Game1.options.moveUpButton[0] = _origMoveDown;
                    Game1.options.moveDownButton[0] = _origMoveUp;
                    Game1.options.moveLeftButton[0] = _origMoveRight;
                    Game1.options.moveRightButton[0] = _origMoveLeft;
                    _reverseTicks = reverseSec * 60;
                    Game1.addHUDMessage(new HUDMessage($"Керування інвертовано на {reverseSec} сек!", HUDMessage.error_type));
                    break;

                case "npc":
                    var allNpcs = Utility.getAllCharacters();
                    var villagers = allNpcs.Where(c => c is not null && c.IsVillager).ToList();
                    if (villagers.Count == 0)
                        villagers = allNpcs.Where(c => c is not null).ToList();
                    if (villagers.Count > 0)
                    {
                        var npc = villagers[_random.Next(villagers.Count)];
                        npc.CurrentDialogue.Push(new Dialogue(npc, "en", "Привіт від глядачів Твіча!"));
                        Game1.drawDialogue(npc);
                    }
                    break;

                case "fish":
                    string fishId = string.IsNullOrEmpty(cmd.Id) ? "(O)142" : cmd.Id;
                    Game1.activeClickableMenu = new BobberBar(fishId, 0.5f, false, new List<string>(), "", false, "", false);
                    break;

                case "monster":
                case "spawn_monster":
                    int monsterCount = cmd.Amount > 0 ? cmd.Amount : 1;
                    for (int i = 0; i < monsterCount; i++)
                    {
                        SpawnMonster(cmd.Id);
                    }
                    break;

                case "glitch":
                case "fake_crash":
                    int glitchDuration = cmd.Duration > 0 ? cmd.Duration : 3;
                    TriggerGlitchEffect(glitchDuration);
                    TriggerNpcScream();
                    break;
            }
        }

        private void SpawnBomb(string bombType)
        {
            // Якщо спавнимо кілька бомб — додаємо випадковий зсув на ±1-2 клітинки
            Vector2 targetTile = Game1.player.Tile + new Vector2(_random.Next(-1, 2), _random.Next(-1, 2));

            string type = string.IsNullOrEmpty(bombType) ? "regular" : bombType.ToLower();
            if (type == "random")
            {
                string[] types = { "cherry", "regular", "mega" };
                type = types[_random.Next(types.Length)];
            }

            string bombId = type switch
            {
                "cherry" or "286" or "(O)286" => "(O)286",
                "mega" or "288" or "(O)288" => "(O)288",
                _ => "(O)287"
            };

            // Створюємо предмет і викликаємо placementAction БЕЗ додавання в Game1.currentLocation.objects
            var bombObj = ItemRegistry.Create<StardewValley.Object>(bombId);
            int x = (int)targetTile.X * 64;
            int y = (int)targetTile.Y * 64;

            // placementAction сам запустить таймер вибуху та анімацію ґнота
            bool placed = bombObj.placementAction(Game1.currentLocation, x, y, Game1.player);

            if (placed)
            {
                Monitor.Log($"[Bomb] Активовано бомбу {bombId} на клітинці ({targetTile.X}, {targetTile.Y})", LogLevel.Info);
            }
            else
            {
                Monitor.Log($"[Bomb] Не вдалося встановити бомбу на ({targetTile.X}, {targetTile.Y})", LogLevel.Warn);
            }
        }

        private void SpawnMonster(string monsterType)
        {
            var loc = Game1.currentLocation;
            Vector2 spawnTile = FindValidSpawnTile(loc, Game1.player.Tile, 3);
            Vector2 pixelPos = spawnTile * 64f;

            string type = string.IsNullOrEmpty(monsterType) || monsterType.Equals("random", StringComparison.OrdinalIgnoreCase) || monsterType.Equals("adaptive", StringComparison.OrdinalIgnoreCase)
                ? GetUnlockedMonsterType()
                : monsterType;

            Monster monster = type.ToLower() switch
            {
                "bat" => new Bat(pixelPos),
                "ghost" => new Ghost(pixelPos),
                "skeleton" => new Skeleton(pixelPos),
                "serpent" => new Serpent(pixelPos),
                "shadow" or "shadowbrute" => new ShadowBrute(pixelPos),
                "crab" or "rockcrab" => new RockCrab(pixelPos),
                "mummy" => new Mummy(pixelPos),
                "fly" => new Fly(pixelPos),
                "dust" or "dustspirit" => new DustSpirit(pixelPos),
                _ => new GreenSlime(pixelPos)
            };

            loc.addCharacter(monster);
            Monitor.Log($"[Monster] Заспавнено монстра: {type} (клітинка: {spawnTile.X}, {spawnTile.Y})", LogLevel.Info);
        }

        private Vector2 FindValidSpawnTile(GameLocation loc, Vector2 center, int radius)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 tile = center + new Vector2(_random.Next(-radius, radius + 1), _random.Next(-radius, radius + 1));
                int tx = (int)tile.X;
                int ty = (int)tile.Y;
                if (loc.isTilePassable(tile) && !loc.isWaterTile(tx, ty) && !loc.IsTileOccupiedBy(tile))
                    return tile;
            }
            Monitor.Log("[Monster] Не знайдено прохідний тайл, спавн на тайлі гравця.", LogLevel.Warn);
            return center;
        }

        private string GetUnlockedMonsterType()
        {
            var pool = MonsterProgression.Where(m =>
                _cachedMineDepth >= m.MinMineDepth &&
                (!m.NeedsSkullKey || _hasSkullKey)
            ).Select(m => m.Type).ToList();

            return pool.Count > 0
                ? pool[_random.Next(pool.Count)]
                : "slime";
        }

        private bool IsLocationUnlocked(GameLocation loc)
        {
            var data = loc?.GetData();
            return data != null && data.DefaultArrivalTile != null;
        }

        private bool IsWarpAllowed(string name)
        {
            if (WarpUnlockQueries.TryGetValue(name, out string? query)
                && !string.IsNullOrEmpty(query)
                && !GameStateQuery.CheckConditions(query))
            {
                return false;
            }
            return IsLocationUnlocked(Game1.getLocationFromName(name));
        }

        private void TeleportPlayer(string targetLocation, int x, int y)
        {
            GameLocation locationToWarp;
            if (string.Equals(targetLocation, "random", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(targetLocation))
            {
                var candidates = SafeWarpLocations
                    .Where(c => IsWarpAllowed(c))
                    .Select(Game1.getLocationFromName)
                    .ToList();
                if (candidates.Count == 0)
                {
                    Monitor.Log("[Warp] Немає безпечних локацій для телепорту.", LogLevel.Warn);
                    return;
                }
                locationToWarp = candidates[_random.Next(candidates.Count)];
            }
            else
            {
                locationToWarp = Game1.getLocationFromName(targetLocation);
                if (locationToWarp == null)
                {
                    Monitor.Log($"[Warp] Локацію '{targetLocation}' не знайдено.", LogLevel.Warn);
                    return;
                }
            }

            Vector2 tile;
            if (x >= 0 && y >= 0)
            {
                tile = new Vector2(x, y);
            }
            else if (locationToWarp.GetData()?.DefaultArrivalTile is Point arrivalTile)
            {
                tile = new Vector2(arrivalTile.X, arrivalTile.Y);
            }
            else
            {
                Monitor.Log($"[Warp] У локації '{locationToWarp.Name}' немає точки прибуття, пропускаю.", LogLevel.Warn);
                return;
            }

            Game1.warpFarmer(locationToWarp.Name, (int)tile.X, (int)tile.Y, false);
        }

        private void RestoreMoveBindings()
        {
            if (!_reverseActive) return;
            Game1.options.moveUpButton[0] = _origMoveUp;
            Game1.options.moveDownButton[0] = _origMoveDown;
            Game1.options.moveLeftButton[0] = _origMoveLeft;
            Game1.options.moveRightButton[0] = _origMoveRight;
            _reverseActive = false;
            Game1.addHUDMessage(new HUDMessage("Керування відновлено.", HUDMessage.newQuest_type));
        }

        private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
        {
            if (!Context.IsWorldReady) return;

            if (_showOverlay && Game1.activeClickableMenu == null && !Game1.paused)
            {
                DrawHudLuckWeather(e.SpriteBatch);
            }

            if (_config.ShowXpPopups && _xpPopups.Count > 0)
            {
                DrawXpPopups(e.SpriteBatch);
            }

            if (_freezeTicks > 0)
            {
                int secs = (_freezeTicks + 59) / 60;
                string text = $"Заморожено: {secs}с";
                var font = Game1.dialogueFont;
                var pos = new Vector2(16, 16);
                e.SpriteBatch.DrawString(font, text, pos + new Vector2(2, 2), Color.Black * 0.6f);
                e.SpriteBatch.DrawString(font, text, pos, Color.LightCyan);
            }

            if (_glitchTicks > 0)
            {
                _glitchTicks--;

                var batch = e.SpriteBatch;
                var pixel = GetPixelTexture(batch);
                var vp = Game1.uiViewport;
                int vw = vp.Width;
                int vh = vp.Height;

                if (_random.NextDouble() < 0.3)
                {
                    batch.Draw(pixel, new Rectangle(0, 0, vw, vh), Color.Red * 0.2f);
                }
                else if (_random.NextDouble() < 0.3)
                {
                    batch.Draw(pixel, new Rectangle(0, 0, vw, vh), Color.Cyan * 0.2f);
                }

                int numStripes = _random.Next(10, 25);
                for (int i = 0; i < numStripes; i++)
                {
                    int y = _random.Next(0, vh);
                    int height = _random.Next(2, 20);
                    Color color = _random.Next(2) == 0 ? Color.Black : Color.White;
                    batch.Draw(pixel, new Rectangle(0, y, vw, height), color * (float)_random.NextDouble());
                }
            }
        }
        private void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
        {
            if (!Context.IsWorldReady || !_config.ShowXpPopups || _xpPopups.Count == 0) return;
            DrawXpPopups(e.SpriteBatch);
        }

        private void DrawHudLuckWeather(SpriteBatch b)
        {
            var dtb = Game1.dayTimeMoneyBox;
            if (dtb == null || !Game1.displayHUD || Game1.eventUp) return;

            RefreshHudBadges();

            var font = Game1.smallFont;
            float lineH = font.MeasureString("Ag").Y + 4;

            double luck = Game1.player.DailyLuck;
            int buffLuck = Game1.player.buffs.LuckLevel;
            string weatherText = $"Завтра: {GetWeatherLabel(Game1.weatherForTomorrow)}";
            string luckText = $"Удача: {luck.ToString("+0.###;-0.###;0")} ({GetLuckLabel(luck)})";
            string buffText = $"Баф удачі: {buffLuck.ToString("+0;-0;0")}";
            Color luckColor = luck >= 0.02 ? Color.LightGreen : (luck <= -0.02 ? Color.Salmon : Color.White);
            Color buffColor = buffLuck > 0 ? Color.LightGreen : Color.White;

            var birthday = Utility.getAllCharacters()
                .FirstOrDefault(c => c is not null && c.IsVillager
                    && c.Birthday_Season == Game1.currentSeason
                    && c.Birthday_Day == Game1.dayOfMonth);
            string? birthdayText = birthday != null ? $"ДН {birthday.displayName}" : null;
            bool hasBadges = _queenOfSauceBadgeVisible || _merchantBadgeVisible;

            float maxW = font.MeasureString(weatherText).X;
            maxW = Math.Max(maxW, font.MeasureString(luckText).X);
            maxW = Math.Max(maxW, font.MeasureString(buffText).X);
            if (birthdayText != null)
                maxW = Math.Max(maxW, font.MeasureString(birthdayText).X);
            if (_queenOfSauceBadgeVisible)
                maxW = Math.Max(maxW, font.MeasureString("КС").X + 8f);
            if (_merchantBadgeVisible)
                maxW = Math.Max(maxW, font.MeasureString("МТ").X + 8f + (_queenOfSauceBadgeVisible ? font.MeasureString("КС").X + 12f : 0f));

            int lineCount = 3 + (birthdayText != null ? 1 : 0) + (hasBadges ? 1 : 0);
            float panelW = maxW + 20;
            float panelH = lineCount * lineH + 16;

            float px = dtb.xPositionOnScreen + DayTimeMoneyBox.width - panelW;
            float py = dtb.yPositionOnScreen + DayTimeMoneyBox.height + 8;
            if (px < 4) px = 4;
            if (py < 4) py = 4;
            if (px + panelW > Game1.uiViewport.Width - 4) px = Math.Max(4, Game1.uiViewport.Width - panelW - 4);

            float textX = px + 10;

            var pixel = GetPixelTexture(b);
            b.Draw(pixel, new Rectangle((int)px, (int)py, (int)panelW, (int)panelH), Color.Black * 0.5f);

            float y = py + 8;
            Utility.drawTextWithShadow(b, weatherText, font, new Vector2(textX, y), Color.White);
            y += lineH;
            Utility.drawTextWithShadow(b, luckText, font, new Vector2(textX, y), luckColor);
            y += lineH;
            Utility.drawTextWithShadow(b, buffText, font, new Vector2(textX, y), buffColor);
            if (birthdayText != null)
            {
                y += lineH;
                Utility.drawTextWithShadow(b, birthdayText, font, new Vector2(textX, y), Color.Gold);
            }

            if (hasBadges)
            {
                y += lineH;
                float badgeX = textX;
                if (_queenOfSauceBadgeVisible)
                {
                    float width = font.MeasureString("КС").X;
                    b.Draw(pixel, new Rectangle((int)badgeX - 3, (int)y - 2, (int)width + 8, (int)lineH), new Color(46, 139, 87) * 0.75f);
                    Utility.drawTextWithShadow(b, "КС", font, new Vector2(badgeX, y), Color.LightGreen);
                    badgeX += width + 12f;
                }
                if (_merchantBadgeVisible)
                {
                    float width = font.MeasureString("МТ").X;
                    b.Draw(pixel, new Rectangle((int)badgeX - 3, (int)y - 2, (int)width + 8, (int)lineH), new Color(180, 120, 40) * 0.75f);
                    Utility.drawTextWithShadow(b, "МТ", font, new Vector2(badgeX, y), Color.Gold);
                }
            }
        }

        private void DrawXpPopups(SpriteBatch b)
        {
            var font = Game1.smallFont;
            foreach (var popup in _xpPopups)
            {
                float progress = 1f - (popup.TicksLeft / 120f);
                float alpha = popup.TicksLeft < 30 ? popup.TicksLeft / 30f : 1f;

                Vector2 worldRise = new(popup.WorldPos.X, popup.WorldPos.Y - progress * 56f);
                Vector2 screenPos = Game1.GlobalToLocal(Game1.viewport, worldRise);

                string text = $"+{popup.Amount}";
                Vector2 textSize = font.MeasureString(text);
                screenPos.X -= textSize.X / 2f;

                Color skillColor = popup.Skill switch
                {
                    0 => new Color(90, 230, 90),
                    1 => new Color(40, 100, 220),
                    2 => new Color(250, 225, 60),
                    3 => new Color(180, 180, 180),
                    4 => new Color(210, 35, 35),
                    _ => Color.White
                };
                Color outlineColor = popup.Skill switch
                {
                    0 => Color.Black,
                    1 => Color.White,
                    2 => Color.Black,
                    3 => Color.Black,
                    4 => Color.White,
                    _ => Color.Black
                };

                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0)
                            b.DrawString(font, text, screenPos + new Vector2(dx * 1.5f, dy * 1.5f), outlineColor * alpha);
                b.DrawString(font, text, screenPos, skillColor * alpha);
            }
        }

        private void OnRenderedActiveMenu(object? sender, RenderedActiveMenuEventArgs e)
        {
            if (!Context.IsWorldReady) return;

            if (_config.ShowSkillProgress && Game1.activeClickableMenu is GameMenu skillsHost
                && skillsHost.GetCurrentPage() is SkillsPage skillsPage)
            {
                DrawSkillProgress(e.SpriteBatch, skillsPage);
            }

            if (!_showOverlay) return;

            bool showPanels = (Game1.activeClickableMenu is GameMenu menu && menu.currentTab == GameMenu.inventoryTab)
                || Game1.activeClickableMenu is GeodeMenu;
            if (!showPanels) return;

            EnsureGeodeList();
            RefreshGeodeCache();
            EnsureBoxList();
            RefreshMysteryBoxCache();
            RefreshBundleNeededCache();

            float infoH = GetInfoPanelHeight();
            float boxH = (3 + 2 * _boxItems.Count) * (Game1.smallFont.MeasureString("Ag").Y + 6) + 18 + 24;
            float gap = 12f;
            float totalH = infoH + gap + boxH;
            float infoY = Math.Max(8f, (Game1.uiViewport.Height - totalH) / 2f);
            float boxY = infoY + infoH + gap;

            DrawInfoPanel(e.SpriteBatch, infoY);
            if (_boxItems.Count > 0 && _boxLootCache.Count > 0)
            {
                DrawMysteryBoxPanel(e.SpriteBatch, boxY);
            }

            if (Game1.activeClickableMenu is GameMenu)
            {
                DrawTravelingMerchantPanel(e.SpriteBatch);
            }

            if (Game1.activeClickableMenu is GameMenu gameMenu && gameMenu.GetCurrentPage() is InventoryPage invPage)
            {
                DrawInventoryBundleHighlights(e.SpriteBatch, invPage.inventory);
            }
        }

        private void DrawInventoryBundleHighlights(SpriteBatch b, InventoryMenu invMenu)
        {
            if (invMenu == null || invMenu.actualInventory == null || _bundlesDisabled || _neededBundleItems.Count == 0) return;

            var positions = invMenu.GetSlotDrawPositions();
            if (positions.Count == 0) return;

            float pulse = 0.5f + 0.5f * (float)Math.Sin(Game1.ticks * 0.12);
            Color color = new Color(120, 240, 140) * (0.35f + 0.5f * pulse);
            var pixel = GetPixelTexture(b);

            for (int i = 0; i < invMenu.capacity && i < positions.Count && i < invMenu.actualInventory.Count; i++)
            {
                Item? item = invMenu.actualInventory[i];
                if (item == null || GetBundleNeededCount(item, item.Quality) <= 0) continue;

                Vector2 pos = positions[i];
                int x = (int)pos.X;
                int y = (int)pos.Y;
                const int thickness = 3;
                b.Draw(pixel, new Rectangle(x, y, 64, thickness), color);
                b.Draw(pixel, new Rectangle(x, y + 64 - thickness, 64, thickness), color);
                b.Draw(pixel, new Rectangle(x, y, thickness, 64), color);
                b.Draw(pixel, new Rectangle(x + 64 - thickness, y, thickness, 64), color);
            }
        }

        private void DrawSkillProgress(SpriteBatch b, SkillsPage menu)
        {
            var font = Game1.smallFont;
            bool localizedLayout = LocalizedContentManager.CurrentLanguageCode is LocalizedContentManager.LanguageCode.ru
                or LocalizedContentManager.LanguageCode.it;
            int panelX = localizedLayout
                ? menu.xPositionOnScreen + menu.width - 448 - 48
                : menu.xPositionOnScreen + IClickableMenu.borderWidth + IClickableMenu.spaceToClearTopBorder + 256 - 8;
            int panelY = menu.yPositionOnScreen + IClickableMenu.spaceToClearTopBorder + IClickableMenu.borderWidth - 8;
            float lineH = font.MeasureString("Ag").Y + 2;

            for (int row = 0; row < SkillRowXpIndices.Length; row++)
            {
                int skillIndex = SkillRowXpIndices[row];
                int level = Game1.player.GetUnmodifiedSkillLevel(skillIndex);
                int gained = Game1.player.experiencePoints[skillIndex];
                int needed = Farmer.getBaseExperienceForLevel(Math.Min(level + 1, 10));
                string name = Game1.content.LoadString($"Strings\\StringsFromCSFiles:SkillsPage.cs.{11604 + row}");
                float x = panelX - font.MeasureString(name).X + 4f - 64f;
                float y = panelY + 4 + row * 68 + lineH + 1;
                Utility.drawTextWithShadow(b, $"{gained}/{needed}", font, new Vector2(x, y), new Color(210, 225, 240));
            }
        }

        private float GetInfoPanelHeight()
        {
            float lineH = Game1.smallFont.MeasureString("Ag").Y + 6;
            bool hasGeodes = _geodeItems.Count > 0 && _geodeLootCache.Count > 0;
            return (hasGeodes ? (3 + 1 + 2 * (1 + _geodeItems.Count)) * lineH + 26 : 3 * lineH) + 24;
        }

        private void DrawInfoPanel(SpriteBatch b, float topY)
        {
            EnsureGeodeList();
            RefreshGeodeCache();
            RefreshBundleNeededCache();

            var activeMenu = Game1.activeClickableMenu;
            if (activeMenu == null) return;

            var font = Game1.smallFont;
            float lineH = font.MeasureString("Ag").Y + 6;

            double luck = Game1.player.DailyLuck;
            int buffLuck = Game1.player.buffs.LuckLevel;
            string weatherText = $"Завтра: {GetWeatherLabel(Game1.weatherForTomorrow)}";
            string luckText = $"Удача: {luck.ToString("+0.###;-0.###;0")} ({GetLuckLabel(luck)})";
            string buffText = $"Баф удачі: {buffLuck.ToString("+0;-0;0")}";
            Color luckColor = luck >= 0.02 ? Color.LightGreen : (luck <= -0.02 ? Color.Salmon : Color.White);
            Color buffColor = buffLuck > 0 ? Color.LightGreen : Color.White;

            bool hasGeodes = _geodeItems.Count > 0 && _geodeLootCache.Count > 0;
            uint counter = Game1.stats.GeodesCracked;
            string step1 = $"Наступна (#{counter + 1}):";
            string step2 = $"Через одну (#{counter + 2}):";
            string header = "Прогноз жеод";

            float iconW = 40f;
            float maxW = font.MeasureString(weatherText).X;
            maxW = Math.Max(maxW, font.MeasureString(luckText).X);
            maxW = Math.Max(maxW, font.MeasureString(buffText).X);
            if (hasGeodes)
            {
                maxW = Math.Max(maxW, font.MeasureString(header).X);
                maxW = Math.Max(maxW, font.MeasureString(step1).X);
                for (int i = 0; i < _geodeItems.Count; i++)
                {
                    string geodeId = _geodeItems[i].QualifiedItemId;
                    string label = GetGeodeLabel(_geodeItems[i]);
                    var lootArr = _geodeLootCache[geodeId];
                    _geodeBadgeCache.TryGetValue(geodeId, out var badgeArr);
                    for (int step = 0; step < lootArr.Length; step++)
                    {
                        var (lootText, _) = lootArr[step];
                        var badge = badgeArr != null && step < badgeArr.Length ? badgeArr[step] : default;
                        float w = iconW + font.MeasureString($"{label}: {lootText}").X + GetLootBadgesWidth(font, badge.BundleCount, badge.Museum);
                        maxW = Math.Max(maxW, w);
                    }
                }
            }

            float panelW = maxW + 24;
            float x = activeMenu.xPositionOnScreen - panelW - 8;
            if (x < 4) x = 4;
            float textX = x + 12;
            float geodeTextX = textX + iconW;

            float blockH;
            if (hasGeodes)
            {
                blockH = (3 + 1 + 2 * (1 + _geodeItems.Count)) * lineH + 26;
            }
            else
            {
                blockH = 3 * lineH;
            }
            float startY = Math.Max(8f, topY);

            var pixel = GetPixelTexture(b);
            b.Draw(pixel, new Rectangle((int)x - 4, (int)startY - 10, (int)panelW, (int)blockH + 24), Color.Black * 0.55f);

            float y = startY;
            Utility.drawTextWithShadow(b, weatherText, font, new Vector2(textX, y), Color.White);
            y += lineH;
            Utility.drawTextWithShadow(b, luckText, font, new Vector2(textX, y), luckColor);
            y += lineH;
            Utility.drawTextWithShadow(b, buffText, font, new Vector2(textX, y), buffColor);
            y += lineH;

            if (!hasGeodes) return;

            y += 8;
            b.Draw(pixel, new Rectangle((int)textX, (int)y, (int)maxW, 2), Color.White * 0.25f);
            y += 12;

            Utility.drawTextWithShadow(b, header, font, new Vector2(textX, y), Color.Gold);
            y += lineH + 2;

            for (int step = 0; step < 2; step++)
            {
                string stepHeader = step == 0 ? step1 : step2;
                Utility.drawTextWithShadow(b, stepHeader, font, new Vector2(textX, y), Color.White);
                y += lineH;

                for (int i = 0; i < _geodeItems.Count; i++)
                {
                    var geode = _geodeItems[i];
                    string geodeId = geode.QualifiedItemId;
                    string label = GetGeodeLabel(geode);
                    var (lootText, rare) = _geodeLootCache[geodeId][step];

                    geode.drawInMenu(b, new Vector2(textX, y - 2), 0.5f);

                    Color lootColor = rare ? Color.Gold : Color.White;
                    string lineText = $"{label}: {lootText}";
                    Utility.drawTextWithShadow(b, lineText, font, new Vector2(geodeTextX, y), lootColor);
                    var badge = _geodeBadgeCache.TryGetValue(geodeId, out var badgeArr) && step < badgeArr.Length ? badgeArr[step] : default;
                    DrawLootBadges(b, font, geodeTextX + font.MeasureString(lineText).X + 6f, y, badge.BundleCount, badge.Museum);
                    y += lineH;
                }
                y += 8;
            }
        }

        private static string GetGeodeLabel(Item geode) => geode.QualifiedItemId switch
        {
            "(O)535" => "Зеода",
            "(O)536" => "Замерзла",
            "(O)537" => "Магмова",
            "(O)749" => "Omni",
            "(O)116" => "Скриня",
            "(O)791" => "Кокос",
            _ => geode.DisplayName
        };

        private void EnsureGeodeList()
        {
            if (_geodeListInitialized) return;
            _geodeListInitialized = true;
            _geodeItems.Clear();
            for (int i = 0; i < GeodeIds.Length; i++)
            {
                try
                {
                    Item? geode = ItemRegistry.Create(GeodeIds[i]);
                    if (geode != null && Utility.IsGeode(geode))
                    {
                        _geodeItems.Add(geode);
                    }
                }
                catch
                {
                }
            }
        }

        private void RefreshGeodeCache()
        {
            uint counter = Game1.stats.GeodesCracked;
            if (counter == _geodeCacheCounter && _geodeLootCache.Count > 0) return;

            _geodeCacheCounter = counter;
            _geodeLootCache.Clear();
            _geodeLootMetaCache.Clear();

            uint orig = counter;
            try
            {
                foreach (var geode in _geodeItems)
                {
                    var entries = new (string LootText, bool Rare)[2];
                    var metaEntries = new (string QualifiedId, int Stack, int Quality)[2];
                    for (int step = 1; step <= 2; step++)
                    {
                        Game1.stats.GeodesCracked = orig + (uint)step;
                        Item? loot = Utility.getTreasureFromGeode(geode);
                        if (loot != null)
                        {
                            string text = loot.Stack > 1 ? $"{loot.DisplayName} x{loot.Stack}" : loot.DisplayName;
                            bool rare = RareLootIds.Contains(loot.QualifiedItemId);
                            entries[step - 1] = (text, rare);
                            metaEntries[step - 1] = (loot.QualifiedItemId, loot.Stack, loot.Quality);
                        }
                        else
                        {
                            entries[step - 1] = ("?", false);
                            metaEntries[step - 1] = ("", 0, 0);
                        }
                    }
                    _geodeLootCache[geode.QualifiedItemId] = entries;
                    _geodeLootMetaCache[geode.QualifiedItemId] = metaEntries;
                }
            }
            finally
            {
                Game1.stats.GeodesCracked = orig;
            }
            RebuildBadgeCaches();
        }

        private void DrawMysteryBoxPanel(SpriteBatch b, float topY)
        {
            EnsureBoxList();
            RefreshMysteryBoxCache();
            RefreshBundleNeededCache();

            if (_boxItems.Count == 0 || _boxLootCache.Count == 0) return;

            var activeMenu = Game1.activeClickableMenu;
            if (activeMenu == null) return;

            var font = Game1.smallFont;
            float lineH = font.MeasureString("Ag").Y + 6;

            string header = "Прогноз скриньок";
            uint boxCounter = Game1.stats.Get("MysteryBoxesOpened");
            string step1 = $"Наступна (#{boxCounter + 1}):";
            string step2 = $"Через одну (#{boxCounter + 2}):";

            float iconW = 40f;
            float maxW = font.MeasureString(header).X;
            maxW = Math.Max(maxW, font.MeasureString(step1).X);
            maxW = Math.Max(maxW, font.MeasureString(step2).X);
            for (int i = 0; i < _boxItems.Count; i++)
            {
                string boxId = _boxItems[i].QualifiedItemId;
                string label = GetBoxLabel(_boxItems[i]);
                var lootArr = _boxLootCache[boxId];
                _boxBadgeCache.TryGetValue(boxId, out var badgeArr);
                for (int step = 0; step < lootArr.Length; step++)
                {
                    var (lootText, _) = lootArr[step];
                    var badge = badgeArr != null && step < badgeArr.Length ? badgeArr[step] : default;
                    float w = iconW + font.MeasureString($"{label}: {lootText}").X + GetLootBadgesWidth(font, badge.BundleCount, badge.Museum);
                    maxW = Math.Max(maxW, w);
                }
            }

            float panelW = maxW + 24;
            float blockH = (3 + 2 * _boxItems.Count) * lineH + 18;
            float viewportW = Game1.uiViewport.Width;
            float viewportH = Game1.uiViewport.Height;
            float x = activeMenu.xPositionOnScreen - panelW - 8;
            if (x < 4) x = 4;
            if (x + panelW > viewportW - 4) x = Math.Max(4, viewportW - panelW - 4);

            float startY = Math.Max(8f, topY);
            if (startY + blockH + 24 > viewportH - 4)
                startY = Math.Max(8f, viewportH - blockH - 28);

            float textX = x + 12;
            float iconTextX = textX + iconW;

            var pixel = GetPixelTexture(b);
            b.Draw(pixel, new Rectangle((int)x - 4, (int)startY - 10, (int)panelW, (int)blockH + 24), Color.Black * 0.55f);

            float y = startY;
            Utility.drawTextWithShadow(b, header, font, new Vector2(textX, y), Color.Gold);
            y += lineH + 2;

            for (int step = 0; step < 2; step++)
            {
                string stepHeader = step == 0 ? step1 : step2;
                Utility.drawTextWithShadow(b, stepHeader, font, new Vector2(textX, y), Color.White);
                y += lineH;

                for (int i = 0; i < _boxItems.Count; i++)
                {
                    var box = _boxItems[i];
                    string boxId = box.QualifiedItemId;
                    string label = GetBoxLabel(box);
                    var (lootText, rare) = _boxLootCache[boxId][step];

                    box.drawInMenu(b, new Vector2(textX, y - 2), 0.5f);

                    Color lootColor = rare ? Color.Gold : Color.White;
                    string lineText = $"{label}: {lootText}";
                    Utility.drawTextWithShadow(b, lineText, font, new Vector2(iconTextX, y), lootColor);
                    var badge = _boxBadgeCache.TryGetValue(boxId, out var badgeArr) && step < badgeArr.Length ? badgeArr[step] : default;
                    DrawLootBadges(b, font, iconTextX + font.MeasureString(lineText).X + 6f, y, badge.BundleCount, badge.Museum);
                    y += lineH;
                }
                y += 8;
            }
        }

        private void EnsureMerchantStockCache()
        {
            int today = Game1.Date.TotalDays;
            if (_merchantCacheTotalDays == today) return;

            _merchantCacheTotalDays = today;
            _merchantStockCache.Clear();
            try
            {
                var stock = ShopBuilder.GetShopStock(Game1.shop_travelingCart);
                if (stock == null) return;
                foreach (var kvp in stock)
                {
                    if (kvp.Key is Item item)
                        _merchantStockCache.Add((item, kvp.Value.Price));
                }
            }
            catch
            {
                _merchantStockCache.Clear();
            }
        }

        private void RefreshHudBadges()
        {
            if (_hudBadgeDay == Game1.Date.TotalDays) return;
            _hudBadgeDay = Game1.Date.TotalDays;

            int dayOfWeek = Game1.dayOfMonth % 7;
            _queenOfSauceBadgeVisible = dayOfWeek == 0 || dayOfWeek == 3;
            _merchantBadgeVisible = false;

            if (Game1.getLocationFromName("Forest") is Forest forest && forest.ShouldTravelingMerchantVisitToday())
            {
                EnsureMerchantStockCache();
                _merchantBadgeVisible = true;
            }
        }

        private void DrawTravelingMerchantPanel(SpriteBatch b)
        {
            if (Game1.getLocationFromName("Forest") is not Forest forest || !forest.ShouldTravelingMerchantVisitToday())
                return;

            if (Game1.activeClickableMenu is not GameMenu menu) return;

            EnsureMerchantStockCache();

            if (_merchantStockCache.Count == 0) return;

            var font = Game1.smallFont;
            float lineH = font.MeasureString("Ag").Y + 6;
            float iconSize = 36f;

            float maxW = font.MeasureString("Мандрівний торговець").X;
            foreach (var (item, price) in _merchantStockCache)
            {
                string label = $"{item.DisplayName}  {price}G";
                maxW = Math.Max(maxW, iconSize + font.MeasureString(label).X);
            }
            maxW = Math.Min(maxW, 300f);

            float panelW = maxW + 24;
            float totalH = lineH + 2 + _merchantStockCache.Count * (lineH + 2) + 16;

            float rightEdge = menu.xPositionOnScreen + menu.width + 84;
            if (menu.GetCurrentPage() is InventoryPage invPage && invPage.trashCan != null)
                rightEdge = Math.Max(rightEdge, invPage.trashCan.bounds.Right + 16);

            float panelX = rightEdge;
            int vpW = Game1.uiViewport.Width;
            if (panelX + panelW > vpW - 4)
                panelX = Math.Max(4, vpW - panelW - 4);

            float panelY = menu.yPositionOnScreen + (menu.height - totalH) / 2f;
            if (panelY < 4) panelY = 4;
            if (panelY + totalH > Game1.uiViewport.Height - 4)
                panelY = Math.Max(4, Game1.uiViewport.Height - totalH - 4);

            var pixel = GetPixelTexture(b);
            b.Draw(pixel, new Rectangle((int)panelX - 4, (int)panelY - 4, (int)panelW + 8, (int)totalH + 8), Color.Black * 0.55f);

            float textX = panelX + 12;
            float y = panelY + 8;

            Utility.drawTextWithShadow(b, "Мандрівний торговець", font, new Vector2(textX, y), Color.Gold);
            y += lineH + 2;

            foreach (var (item, price) in _merchantStockCache)
            {
                string name = item.DisplayName;
                string priceSuffix = $"  {price}G";
                float maxNameW = maxW - iconSize - font.MeasureString(priceSuffix).X;
                if (font.MeasureString(name).X > maxNameW)
                {
                    while (name.Length > 1 && font.MeasureString(name + "…").X > maxNameW)
                        name = name[..^1];
                    name += "…";
                }
                string label = $"{name}{priceSuffix}";

                item.drawInMenu(b, new Vector2(textX - 2, y - 2), 0.45f);
                Utility.drawTextWithShadow(b, label, font, new Vector2(textX + iconSize, y + 4), Color.White);
                y += lineH + 2;
            }
        }

        private static string GetBoxLabel(Item box) => box.QualifiedItemId switch
        {
            "(O)MysteryBox" => "Таємнича",
            "(O)GoldenMysteryBox" => "Золота",
            _ => box.DisplayName
        };

        private void EnsureBoxList()
        {
            if (_boxListInitialized) return;
            _boxListInitialized = true;
            _boxItems.Clear();
            for (int i = 0; i < BoxIds.Length; i++)
            {
                try
                {
                    Item? box = ItemRegistry.Create(BoxIds[i]);
                    if (box != null && Utility.IsGeode(box))
                    {
                        _boxItems.Add(box);
                    }
                }
                catch
                {
                }
            }
        }

        private void RefreshMysteryBoxCache()
        {
            uint counter = Game1.stats.Get("MysteryBoxesOpened");
            if (counter == _boxCacheCounter && _boxLootCache.Count > 0) return;

            _boxCacheCounter = counter;
            _boxLootCache.Clear();
            _boxLootMetaCache.Clear();

            uint orig = counter;
            bool hadBook = Game1.player.mailReceived.Contains("GotMysteryBook");
            try
            {
                foreach (var box in _boxItems)
                {
                    var entries = new (string LootText, bool Rare)[2];
                    var metaEntries = new (string QualifiedId, int Stack, int Quality)[2];
                    for (int step = 1; step <= 2; step++)
                    {
                        Game1.stats.Set("MysteryBoxesOpened", orig + (uint)step);
                        if (!hadBook) Game1.player.mailReceived.Remove("GotMysteryBook");

                        Item? loot = Utility.getTreasureFromGeode(box);
                        if (loot != null)
                        {
                            string text = loot.Stack > 1 ? $"{loot.DisplayName} x{loot.Stack}" : loot.DisplayName;
                            bool rare = RareLootIds.Contains(loot.QualifiedItemId);
                            entries[step - 1] = (text, rare);
                            metaEntries[step - 1] = (loot.QualifiedItemId, loot.Stack, loot.Quality);
                        }
                        else
                        {
                            entries[step - 1] = ("?", false);
                            metaEntries[step - 1] = ("", 0, 0);
                        }

                        if (!hadBook) Game1.player.mailReceived.Remove("GotMysteryBook");
                        Game1.stats.Set("MysteryBoxesOpened", orig);
                    }
                    _boxLootCache[box.QualifiedItemId] = entries;
                    _boxLootMetaCache[box.QualifiedItemId] = metaEntries;
                }
            }
            finally
            {
                if (!hadBook) Game1.player.mailReceived.Remove("GotMysteryBook");
                Game1.stats.Set("MysteryBoxesOpened", orig);
            }
            RebuildBadgeCaches();
        }

        private void RefreshBundleNeededCache()
        {
            if (_bundleCacheTick >= 0 && Game1.ticks - _bundleCacheTick < 30) return;
            _bundleCacheTick = Game1.ticks;

            bool joja = Game1.MasterPlayer.mailReceived.Contains("JojaMember");
            bool ccComplete = (Game1.getLocationFromName("CommunityCenter") is CommunityCenter cc && cc.areAllAreasComplete())
                || Game1.MasterPlayer.hasCompletedCommunityCenter();
            _bundlesDisabled = joja || ccComplete;
            _neededBundleItems.Clear();

            if (!_bundlesDisabled)
            {
                foreach (var kvp in Game1.netWorldState.Value.BundleData)
                {
                    string[] keyParts = kvp.Key.Split('/');
                    if (keyParts.Length < 2 || !int.TryParse(keyParts[1], out int bundleIndex)) continue;

                    if (!Game1.netWorldState.Value.Bundles.TryGetValue(bundleIndex, out bool[]? slots) || slots == null)
                        continue;

                    string[] valParts = kvp.Value.Split('/');
                    if (valParts.Length < 3) continue;

                    string[] tokens = ArgUtility.SplitBySpace(valParts[2]);
                    if (tokens.Length % 3 != 0) continue;

                    int slotCount = tokens.Length / 3;
                    for (int s = 0; s < slotCount; s++)
                    {
                        if (s < slots.Length && slots[s]) continue;

                        string rawId = tokens[s * 3];
                        if (rawId.StartsWith("-")) continue;
                        if (!int.TryParse(tokens[s * 3 + 1], out int count) || count <= 0) continue;
                        if (!int.TryParse(tokens[s * 3 + 2], out int minQuality)) continue;

                        if (!_neededBundleItems.TryGetValue(rawId, out var list))
                        {
                            list = new List<(int Count, int MinQuality)>();
                            _neededBundleItems[rawId] = list;
                        }
                        list.Add((count, minQuality));
                    }
                }
            }

            RebuildBadgeCaches();
        }

        private void RebuildBadgeCaches()
        {
            RebuildBadgeCache(_geodeLootMetaCache, _geodeBadgeCache);
            RebuildBadgeCache(_boxLootMetaCache, _boxBadgeCache);
        }

        private void RebuildBadgeCache(
            Dictionary<string, (string QualifiedId, int Stack, int Quality)[]> metaCache,
            Dictionary<string, (int BundleCount, bool Museum)[]> badgeCache)
        {
            badgeCache.Clear();
            foreach (var kvp in metaCache)
            {
                var entries = new (int BundleCount, bool Museum)[kvp.Value.Length];
                for (int step = 0; step < kvp.Value.Length; step++)
                {
                    var meta = kvp.Value[step];
                    if (string.IsNullOrEmpty(meta.QualifiedId)) continue;

                    Item? probe = ItemRegistry.Create(meta.QualifiedId);
                    if (probe == null) continue;

                    entries[step] = (GetBundleNeededCount(probe, meta.Quality), IsNeededForMuseum(probe));
                }
                badgeCache[kvp.Key] = entries;
            }
        }

        private int GetBundleNeededCount(Item probe, int quality)
        {
            if (_bundlesDisabled || _neededBundleItems.Count == 0) return 0;

            int total = 0;
            foreach (var kvp in _neededBundleItems)
            {
                if (!ItemRegistry.HasItemId(probe, kvp.Key)) continue;
                foreach (var (count, minQuality) in kvp.Value)
                {
                    if (quality >= minQuality)
                        total += count;
                }
            }
            return total;
        }

        private bool IsNeededForMuseum(Item probe)
        {
            if (Game1.getLocationFromName("ArchaeologyHouse") is not LibraryMuseum museum)
            {
                if (!_museumWarned)
                {
                    _museumWarned = true;
                    Monitor.Log("[Музей] Локацію 'ArchaeologyHouse' (LibraryMuseum) не знайдено, значок Гюнтера вимкнено.", LogLevel.Warn);
                }
                return false;
            }

            return museum.isItemSuitableForDonation(probe);
        }

        private float GetLootBadgesWidth(SpriteFont font, int bundleCount, bool museum)
        {
            float width = 0f;
            if (bundleCount > 0)
            {
                width += 6f + font.MeasureString($"Б×{bundleCount}").X + 10f;
            }
            if (museum)
            {
                width += 6f + font.MeasureString("Г").X + 10f;
            }
            return width;
        }

        private void DrawLootBadges(SpriteBatch b, SpriteFont font, float x, float y, int bundleCount, bool museum)
        {
            if (bundleCount <= 0 && !museum) return;

            var pixel = GetPixelTexture(b);
            float curX = x;

            if (bundleCount > 0)
            {
                string text = $"Б×{bundleCount}";
                Vector2 size = font.MeasureString(text);
                int boxW = (int)size.X + 10;
                int boxH = (int)size.Y;
                b.Draw(pixel, new Rectangle((int)curX, (int)y, boxW, boxH), new Color(46, 139, 87) * 0.9f);
                Utility.drawTextWithShadow(b, text, font, new Vector2(curX + 5f, y), Color.White);
                curX += boxW + 6f;
            }

            if (museum)
            {
                string text = "Г";
                Vector2 size = font.MeasureString(text);
                int boxW = (int)size.X + 10;
                int boxH = (int)size.Y;
                b.Draw(pixel, new Rectangle((int)curX, (int)y, boxW, boxH), new Color(180, 120, 40) * 0.9f);
                Utility.drawTextWithShadow(b, text, font, new Vector2(curX + 5f, y), Color.White);
            }
        }

        private static string GetWeatherLabel(string weather) => weather switch
        {
            "Sun" => "Сонячно",
            "Rain" => "Дощ",
            "Storm" => "Гроза",
            "Wind" => "Вітер",
            "Snow" => "Сніг",
            "GreenRain" => "Зелений дощ",
            "Wedding" => "Весілля",
            "Festival" => "Фестиваль",
            _ => weather
        };

        private static string GetLuckLabel(double luck) => luck switch
        {
            >= 0.07 => "Чудова",
            >= 0.02 => "Добра",
            > -0.02 => "Нормальна",
            > -0.07 => "Погана",
            _ => "Жахлива"
        };

        private Texture2D GetPixelTexture(SpriteBatch b)
        {
            if (_pixelTexture == null)
            {
                _pixelTexture = new Texture2D(b.GraphicsDevice, 1, 1);
                _pixelTexture.SetData(new[] { Color.White });
            }
            return _pixelTexture;
        }

        private void TriggerGlitchEffect(int durationSec)
        {
            _glitchTicks = durationSec * 60;
            Game1.playSound("thunder");
        }

        private void TriggerNpcScream()
        {
            var villagers = Utility.getAllCharacters().Where(c => c is not null && c.IsVillager).ToList();
            if (villagers.Count == 0) return;

            var npc = villagers[_random.Next(villagers.Count)];
            string glitchText = GenerateGlitchString(_random.Next(30, 70));

            string sound = CreepySounds[_random.Next(CreepySounds.Length)];
            Game1.playSound(sound);

            if (Game1.activeClickableMenu == null)
            {
                npc.CurrentDialogue.Push(new Dialogue(npc, "en", glitchText));
                Game1.drawDialogue(npc);
            }
        }

        private string GenerateGlitchString(int length)
        {
            const string chars = "#@%&*!?01<>{}[]/\\|=+-_^~";
            StringBuilder result = new();
            for (int i = 0; i < length; i++)
            {
                result.Append(chars[_random.Next(chars.Length)]);
            }
            return result.ToString();
        }

        private string GetRandomSound()
        {
            string[] sounds = {
                // Тварини та істоти
                "Duck", "cluck", "rooster", "cat", "cow", "pig", "owl", "crow",
                "ghost", "parrot", "slime", "goat", "dinosaur", "mummyGasp",

                // Магія, бонуси та UI
                "thunder", "gasp", "stardrop", "achievement", "explosion", "fireball",
                "wand", "stairsdown", "secret1", "reward", "yoba", "portal", "healSound",
                "levelUp", "questcomplete", "newArtifact", "crystal", "fairy", "powerup",

                // Дії, зброя та предмети
                "hammer", "coin", "swordswipe", "dirtyHit", "discoverMineral",
                "axe", "hoe", "scissors", "trashcan", "openChest", "shipment",
                "boulderBreak", "clubhit", "crit", "slash", "cast", "pullItemFromWater",

                // Кумедні, побутові та міні-ігри
                "dwop", "boop", "pluck", "glug", "sip", "eating", "gulp", "grunt",
                "clack", "purchase", "sell", "bubbles", "furnace", "woodWhack"
            };
            return sounds[_random.Next(sounds.Length)];
        }
    }
}
