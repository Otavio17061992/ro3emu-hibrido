using Romsg;
using Ro3Emu.Server.Accounts;

namespace Ro3Emu.Server.Game;

/// <summary>
/// Hybrid mode's bag (Rathena.HybridInventory): rAthena owns the items, worn gear and zeny of a session that has a live
/// rAthena player. <see cref="CharacterService.HybridItems"/> is null when the link is off, and each method returns null
/// for a session without one, so the native RO3 bag runs unchanged.
/// </summary>
public interface IHybridInventory
{
    /// <summary>The session's bag belongs to rAthena.</summary>
    bool OwnsInventory(GameSession s);

    /// <summary>
    /// rAthena's inventory as RO3 items (bag: Grid 0, worn: an EquipGridType grid), built for 5009 / 5007 and never
    /// stored: the session's own SQLite items stay untouched. Null for a native session.
    /// </summary>
    IReadOnlyList<InvItem>? ItemsOf(GameSession s);

    /// <summary>rAthena's zeny, or null for a native session.</summary>
    long? ZenyOf(GameSession s);

    /// <summary>31323 / 31337: uses an rAthena item (CZ_USE_ITEM2); the result code, or null for a native session.</summary>
    Task<int?> TryUseItemAsync(GameSession s, ItemUseReq req, bool reply);

    /// <summary>31400: wears or takes off an rAthena item; true when hybrid took the request (the reply follows rAthena's answer).</summary>
    Task<bool> TryEquipAsync(GameSession s, EquipItemOprReq req);

    /// <summary>31327 (dismantle): RO1 has none, so the items are dropped on the ground in rAthena; the result code, or null
    /// for a native session.</summary>
    int? TryDropItems(GameSession s, IEnumerable<KeyValuePair<long, int>> items);
}
