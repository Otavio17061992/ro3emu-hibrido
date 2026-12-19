namespace Ro3Emu.Server.Rathena;

/// <summary>
/// DI aggregator for the per-domain rAthena bridges consumed by <see cref="HybridSync"/> (world units, combat,
/// progression, inventory, and upcoming NPC/skill bridges) so <see cref="HybridSync"/> stays compact.
/// </summary>
public sealed class HybridBridges(
    HybridWorldMirror mirror,
    HybridCombat combat,
    HybridProgression progression,
    HybridInventory inventory,
    HybridNpc npc,
    HybridLooks looks)
{
    public HybridWorldMirror Mirror => mirror;
    public HybridCombat Combat => combat;
    public HybridProgression Progression => progression;
    public HybridInventory Inventory => inventory;
    public HybridNpc Npc => npc;
    public HybridLooks Looks => looks;
}
