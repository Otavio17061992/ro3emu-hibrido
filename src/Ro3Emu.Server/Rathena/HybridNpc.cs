using Romsg;
using Ro3Emu.ClientHooks;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Game.Messaging;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Hybrid (Phase 5): the rAthena NPCs a hybrid player talks to. A click (32700) on a mirrored NPC goes to rAthena as
/// CZ_CONTACTNPC 0x0090; the script's dialog (0x00B4..0x00B7, 0x0142, 0x01D4, 0x08D6), its shops (0x00C4..0x00CB) and
/// the Kafra storage (invType 2 lists, 0x00F2, 0x0A0A, 0x00F6, 0x00F8) are kept here per account, on the game loop, and
/// drawn by the client hook <c>Ro1NpcUi</c> from 77020; its answers come back as 77021 (<see cref="HybridNpcProtocol"/>).
/// RO3's own dialog never opens for these NPCs: rAthena runs the script, as it does for an RO1 client.
/// </summary>
public sealed partial class HybridNpc(
    RathenaLink link, HybridWorldMirror mirror, HybridInventory inventory, HybridItemMap itemMap, GameData data, ILogger<HybridNpc> log)
    : INpcInteractionHandler
{
    /// <summary>Before RO3's own NPC handlers, after <see cref="HybridInventory"/> (-100, floor drops).</summary>
    public int Order => -90;

    private enum ShopStage { None, Prompt, Buy, Sell }

    private sealed class StorageSlot
    {
        public ushort Index;
        public uint ItemId;
        public byte Type, Refine;
        public int Count;
    }

    private sealed class NpcState
    {
        public uint ActiveNpcId;
        public string Title = "";
        public readonly List<string> Lines = [];
        public bool ClearOnNextSay, DialogOpen;
        public byte Mode = HybridNpcProtocol.DialogModeNone;
        public IReadOnlyList<NpcMenuOption> Menu = [];
        public uint ShopNpcId;
        public string ShopTitle = "";
        public ShopStage Shop;
        public List<NpcShopBuyEntry> BuyList = [];
        public List<NpcShopSellEntry> SellList = [];
        public bool StorageOpen;
        public Dictionary<ushort, StorageSlot> Storage = [];
        public Dictionary<ushort, StorageSlot>? StorageStaging;
        public ushort Used, Max;

        public bool AnyOpen => DialogOpen || Shop != ShopStage.None || StorageOpen;

        public void EndDialog()
        {
            ActiveNpcId = 0;
            Lines.Clear();
            ClearOnNextSay = DialogOpen = false;
            Mode = HybridNpcProtocol.DialogModeNone;
            Menu = [];
        }

        public void EndShop()
        {
            ShopNpcId = 0;
            Shop = ShopStage.None;
            BuyList = [];
            SellList = [];
        }

        public void EndStorage()
        {
            StorageOpen = false;
            Storage = [];
            StorageStaging = null;
        }
    }

    /// <summary>What one tick's NPC events changed, published once by <see cref="PublishAsync"/>.</summary>
    public sealed class NpcChange
    {
        public bool DialogDirty, ShopPromptDirty, ShopBuyDirty, ShopSellDirty, StorageDirty, CloseAll;
        public (bool IsSell, byte Result)? ShopResult;

        public bool Any => DialogDirty || ShopPromptDirty || ShopBuyDirty || ShopSellDirty || StorageDirty || CloseAll || ShopResult != null;

        public void ClearDirty()
        {
            DialogDirty = ShopPromptDirty = ShopBuyDirty = ShopSellDirty = StorageDirty = false;
            ShopResult = null;
        }
    }

    private readonly Dictionary<string, NpcState> _states = new(StringComparer.OrdinalIgnoreCase);

    private NpcState State(string account)
    {
        if (!_states.TryGetValue(account, out var st)) _states[account] = st = new NpcState();
        return st;
    }

    /// <summary>
    /// 32700 on a mirrored rAthena NPC: rAthena runs its script. Floor drops are <see cref="HybridInventory"/>'s.
    /// Result 0 would make the client run the template's own actions (NPCInteractConfig _iEXECAction: ActionConfig 53
    /// NPCInteractDialogue, 39 CapraTeleport) on top of the RO1 window, so a talk that started answers with a code whose
    /// ErrorCodeConfig row has no text (inferred: the client skips the actions on any non-zero Result and shows nothing).
    /// </summary>
    public async Task<bool> TryInteractAsync(GameSession session, NpcInteractionReq request)
    {
        if (!link.Enabled || !HybridUid.IsUnit(request.NpcUid)) return false;
        bool ok = TryTalkByUid(session, request.NpcUid);
        await session.SendGameAsync(SceneService.NpcInteraction,
            new NpcInteractionRsp { Result = ok ? ErrorCodes.Silent : ErrorCodes.NpcMissing, Req = request });
        return true;
    }

    /// <summary>
    /// Talks to the mirrored NPC <paramref name="uid"/> of the session's scene: CZ_CONTACTNPC 0x0090. rAthena ignores it
    /// while one of its dialogs is still open (clif_parse_NpcClicked, <c>sd->npc_id</c>), so the old one is dropped here
    /// only once rAthena answers the new click.
    /// </summary>
    public bool TryTalkByUid(GameSession session, long uid)
    {
        if (session.Account is not { } account || session.Dead || session.SceneLoading || link.Player(account) is not { } player) return false;
        if (!mirror.TryGetNpc(account, HybridUid.ToAid(uid), out var npc, out string name) || npc.SceneEntry != session.SceneEntry) return false;
        var st = State(account);
        if (st.ActiveNpcId != npc.Aid) st.Title = name;
        player.TalkToNpc(npc.Aid);
        LogTalk(log, session.Role?.Name, name, npc.Aid);
        return true;
    }

    /// <summary>The dialog title of <paramref name="npcId"/>: its mirrored name, else the last one talked to.</summary>
    private string TitleOf(string account, uint npcId, string fallback) =>
        npcId != 0 && mirror.TryGetNpc(account, npcId, out _, out string name) ? name : fallback;

    /// <summary>
    /// Warp, death or disconnect: whatever window was open closes, and nothing else this tick is drawn (a 0x00B4 and a
    /// 0x0091 of the same tick send only the close). rAthena ends its own script and storage on a map change.
    /// </summary>
    public void CloseSession(string account, NpcChange change)
    {
        bool had = change.Any || _states.TryGetValue(account, out var st) && st.AnyOpen;
        if (_states.TryGetValue(account, out var state))
        {
            state.EndDialog();
            state.EndShop();
            state.EndStorage();
        }
        change.ClearDirty();
        change.CloseAll |= had;
    }

    /// <summary>The scene is left: the windows close now, on the client too.</summary>
    public async Task CloseAndPublishAsync(GameSession s)
    {
        if (s.Account is not { } account || !_states.TryGetValue(account, out var st) || !st.AnyOpen) return;
        st.EndDialog();
        st.EndShop();
        st.EndStorage();
        if (s.ReceivesMessages) await s.SendGameRawAsync(HybridNpcProtocol.DownMsgId, HybridNpcProtocol.EncodeCloseAll());
    }

    public void Clear(string account) => _states.Remove(account);

    /// <summary>An open storage redraws its deposit pane when the bag changes.</summary>
    public void OnBagChanged(string account, NpcChange change)
    {
        if (_states.TryGetValue(account, out var st) && st.StorageOpen) change.StorageDirty = true;
    }

    /// <summary>The Phase 5 events and the storage lists (invType 2); false for any other event.</summary>
    public bool Apply(string account, RathenaEvent ev, NpcChange change) => ev switch
    {
        NpcSayEvent e => Do(() => ApplySay(account, e, change)),
        NpcWaitNextEvent e => Do(() => SetMode(account, e.NpcId, HybridNpcProtocol.DialogModeNext, [], change)),
        NpcClosePromptEvent e => Do(() => ApplyClosePrompt(account, e, change)),
        NpcMenuListEvent e => Do(() => SetMode(account, e.NpcId, HybridNpcProtocol.DialogModeMenu, HybridNpcProtocol.ParseMenuOptions(e.RawMenu), change)),
        NpcInputIntPromptEvent e => Do(() => SetMode(account, e.NpcId, HybridNpcProtocol.DialogModeInputInt, [], change)),
        NpcInputStrPromptEvent e => Do(() => SetMode(account, e.NpcId, HybridNpcProtocol.DialogModeInputStr, [], change)),
        NpcClearDialogEvent e => Do(() => ApplyClear(account, e, change)),
        NpcCutinEvent => true, // the RO1 cut-in pictures are not in the RO3 client (inferred: nothing to draw)
        _ => ApplyShopOrStorage(account, ev, change),
    };

    private static bool Do(Action action)
    {
        action();
        return true;
    }

    private void ApplySay(string account, NpcSayEvent e, NpcChange change)
    {
        var st = Open(account, e.NpcId);
        if (st.ClearOnNextSay)
        {
            st.Lines.Clear();
            st.ClearOnNextSay = false;
        }
        st.Lines.Add(e.Message);
        st.Mode = HybridNpcProtocol.DialogModeNone;
        st.Menu = [];
        change.DialogDirty = true;
    }

    /// <summary>
    /// 0x00B6. script.cpp buildin_end sends it whether or not a dialog was shown (a Healer's heal, after openstorage): one
    /// with no dialog open is not drawn, rAthena already ended the script. (inferred: the RO1 client has no window to close)
    /// </summary>
    private void ApplyClosePrompt(string account, NpcClosePromptEvent e, NpcChange change)
    {
        var st = State(account);
        if (!st.DialogOpen || st.ActiveNpcId != e.NpcId) return;
        SetMode(account, e.NpcId, HybridNpcProtocol.DialogModeClose, [], change);
    }

    private void SetMode(string account, uint npcId, byte mode, IReadOnlyList<NpcMenuOption> menu, NpcChange change)
    {
        var st = Open(account, npcId);
        st.Mode = mode;
        st.Menu = menu;
        change.DialogDirty = true;
    }

    private void ApplyClear(string account, NpcClearDialogEvent e, NpcChange change)
    {
        var st = State(account);
        if (!st.DialogOpen || st.ActiveNpcId != e.NpcId) return;
        st.Lines.Clear();
        change.DialogDirty = true;
    }

    /// <summary>The dialog of <paramref name="npcId"/>, opened (a new NPC starts an empty page under its own name).</summary>
    private NpcState Open(string account, uint npcId)
    {
        var st = State(account);
        if (!st.DialogOpen || st.ActiveNpcId != npcId)
        {
            string title = TitleOf(account, npcId, st.Title);
            st.EndDialog();
            st.Title = title;
            st.ActiveNpcId = npcId;
            st.DialogOpen = true;
        }
        return st;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} talks to rAthena NPC {Npc} ({Aid})")]
    private static partial void LogTalk(ILogger log, string? name, string npc, uint aid);
}
