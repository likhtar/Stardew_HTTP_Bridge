#nullable enable
using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace Stardew_HTTP_Bridge
{
    public class ModConfig
    {
        public int Port { get; set; } = 8080;
        public KeybindList ToggleOverlayKey { get; set; } = new(SButton.O);
        public bool ShowXpPopups { get; set; } = true;
        public bool ShowSkillProgress { get; set; } = true;
        public bool SyncToolsOnJoin { get; set; } = true;
        public bool SyncSkillsOnJoin { get; set; } = true;
        public bool SyncProfessions { get; set; } = false;
        public bool SeasonalStarterSeeds { get; set; } = true;
        public string SpringSeedId { get; set; } = "(O)472";
        public string SummerSeedId { get; set; } = "(O)484";
        public string FallSeedId { get; set; } = "(O)491";
        public string WinterSeedId { get; set; } = "(O)PowdermelonSeeds";
    }
}
