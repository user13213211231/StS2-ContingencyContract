using System.Text;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Networking.Sidecar;

namespace ActDifficultyScaler;

internal sealed record CollectiblePickMessage(ulong PlayerNetId, string CollectibleId, int PickIndex);
internal sealed record CollectibleCardUpgradeMessage(ulong PlayerNetId, int DeckIndex, string CardId);
internal sealed record ContractVoteMessage(ulong PlayerNetId, int Milestone, string ChoiceKey);
internal sealed record AbyssBossSyncMessage(ulong PlayerNetId, string Action, string BossId, string ApexTagId);
internal sealed record FoldartalImmediateRewardMessage(int Gold, int MaxHpBonus, decimal HealFraction);

/// <summary>
/// 透過 RitsuLib Sidecar 類型化訊息通道：
/// 1. 房主即時廣播危機合約狀態（含候選詞條、房主設定等級、即時投票票數與全體收藏品清單）。
/// 2. 隊友獨立完成收藏品三選一後，上報房主合併並廣播全隊。
/// 3. 多人詞條投票時，隊友點擊投票後上報房主，房主即時廣播票數並於全員投完時自動多數決／平手隨機結算。
/// </summary>
internal static class ContractMultiplayerSync
{
    private static readonly RitsuLibSidecarMessageDescriptor<ContractRunState> StateDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "contract_state_sync",
        Serialize: static state => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state)),
        Deserialize: static bytes => JsonSerializer.Deserialize<ContractRunState>(Encoding.UTF8.GetString(bytes)) ?? new ContractRunState(),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static readonly RitsuLibSidecarMessageDescriptor<CollectiblePickMessage> CollectiblePickDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "collectible_pick_sync",
        Serialize: static msg => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)),
        Deserialize: static bytes => JsonSerializer.Deserialize<CollectiblePickMessage>(Encoding.UTF8.GetString(bytes)) ?? new CollectiblePickMessage(0, string.Empty, 0),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static readonly RitsuLibSidecarMessageDescriptor<ContractVoteMessage> ContractVoteDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "contract_vote_sync",
        Serialize: static msg => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)),
        Deserialize: static bytes => JsonSerializer.Deserialize<ContractVoteMessage>(Encoding.UTF8.GetString(bytes)) ?? new ContractVoteMessage(0, 0, string.Empty),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static readonly RitsuLibSidecarMessageDescriptor<CollectibleCardUpgradeMessage> CollectibleUpgradeDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "collectible_upgrade_sync",
        Serialize: static msg => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)),
        Deserialize: static bytes => JsonSerializer.Deserialize<CollectibleCardUpgradeMessage>(Encoding.UTF8.GetString(bytes)) ?? new CollectibleCardUpgradeMessage(0, -1, string.Empty),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static readonly RitsuLibSidecarMessageDescriptor<AbyssBossSyncMessage> AbyssBossDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "abyss_boss_sync",
        Serialize: static msg => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)),
        Deserialize: static bytes => JsonSerializer.Deserialize<AbyssBossSyncMessage>(Encoding.UTF8.GetString(bytes)) ?? new AbyssBossSyncMessage(0, string.Empty, string.Empty, string.Empty),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static readonly RitsuLibSidecarMessageDescriptor<FoldartalImmediateRewardMessage> FoldartalRewardDescriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "foldartal_reward_sync",
        Serialize: static msg => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg)),
        Deserialize: static bytes => JsonSerializer.Deserialize<FoldartalImmediateRewardMessage>(Encoding.UTF8.GetString(bytes)) ?? new FoldartalImmediateRewardMessage(0, 0, 0m),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static IDisposable? _stateSubscription;
    private static IDisposable? _pickSubscription;
    private static IDisposable? _voteSubscription;
    private static IDisposable? _upgradeSubscription;
    private static IDisposable? _abyssSubscription;
    private static IDisposable? _foldartalRewardSubscription;

    private static readonly List<(string Tag, Func<RunState, Task> Action)> PendingPostCombatGrants = [];
    private static readonly HashSet<string> PendingGrantTags = new(StringComparer.Ordinal);
    private static bool _flushingPendingGrants;

    /// <summary>
    /// 判斷目前是否處於「多人對局且戰鬥正在進行中」。
    /// 在此狀態下不可透過非同步 Sidecar 通道直接修改 Player.Relics / Gold / Deck / MaxHp，
    /// 以免與遊戲本體的 PlayCardAction / AfterPlayerTurnStart Checksum 競態導致 StateDivergence 掉線。
    /// </summary>
    public static bool IsInMultiplayerCombat(RunState? runState)
    {
        if (runState == null || runState.Players.Count < 2)
        {
            return false;
        }

        if (CombatManager.Instance?.IsInProgress == true)
        {
            return true;
        }

        if (DifficultyCombatModel.IsCombatActive)
        {
            return true;
        }

        return runState.CurrentRoom is CombatRoom { IsPreFinished: false } cr &&
               !DifficultyCombatModel.IsCombatRoomFinished(cr);
    }

    public static void ClearPendingGrants()
    {
        PendingPostCombatGrants.Clear();
        PendingGrantTags.Clear();
        _flushingPendingGrants = false;
    }

    /// <summary>
    /// 執行會修改 RunState（遺物／金幣／生命上限／牌組升級）的獎勵邏輯：
    /// - 單人或非戰鬥期間：立即執行。
    /// - 多人戰鬥期間：排入佇列並於 AfterCombatEnd 戰後結算畫面統一依序執行，徹底消除非同步 Checksum 競態。
    /// </summary>
    public static void EnqueueOrRunGrant(RunState runState, string tag, Func<RunState, Task> grantAction)
    {
        if (IsInMultiplayerCombat(runState))
        {
            if (PendingGrantTags.Add(tag))
            {
                PendingPostCombatGrants.Add((tag, grantAction));
                Entry.Logger.Info($"[{Entry.ModId}] Deferred multiplayer RunState grant '{tag}' until combat ends.");
            }

            return;
        }

        _ = RunGrantSafelyAsync(runState, tag, grantAction);
    }

    public static async Task FlushPendingGrantsAsync(RunState runState)
    {
        if (_flushingPendingGrants || PendingPostCombatGrants.Count == 0 || IsInMultiplayerCombat(runState))
        {
            return;
        }

        _flushingPendingGrants = true;
        try
        {
            while (PendingPostCombatGrants.Count > 0 && !IsInMultiplayerCombat(runState))
            {
                List<(string Tag, Func<RunState, Task> Action)> batch = [.. PendingPostCombatGrants];
                PendingPostCombatGrants.Clear();
                PendingGrantTags.Clear();

                foreach ((string tag, Func<RunState, Task> action) in batch)
                {
                    await RunGrantSafelyAsync(runState, tag, action);
                }
            }
        }
        finally
        {
            _flushingPendingGrants = false;
        }
    }

    private static async Task RunGrantSafelyAsync(RunState runState, string tag, Func<RunState, Task> grantAction)
    {
        try
        {
            await grantAction(runState);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Deferred/immediate grant '{tag}' failed: {ex.Message}");
        }
    }

    public static void Register()
    {
        if (_stateSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(StateDescriptor);
            _stateSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(StateDescriptor, OnStateMessageReceived);
        }

        if (_pickSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(CollectiblePickDescriptor);
            _pickSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(CollectiblePickDescriptor, OnCollectiblePickReceived);
        }

        if (_voteSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(ContractVoteDescriptor);
            _voteSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(ContractVoteDescriptor, OnContractVoteReceived);
        }

        if (_upgradeSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(CollectibleUpgradeDescriptor);
            _upgradeSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(CollectibleUpgradeDescriptor, OnCollectibleUpgradeReceived);
        }

        if (_abyssSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(AbyssBossDescriptor);
            _abyssSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(AbyssBossDescriptor, OnAbyssBossSyncReceived);
        }

        if (_foldartalRewardSubscription == null)
        {
            RitsuLibSidecarTypedMessageRegistry.Register(FoldartalRewardDescriptor);
            _foldartalRewardSubscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(FoldartalRewardDescriptor, OnFoldartalRewardReceived);
        }
    }

    public static void BroadcastFoldartalReward(int gold, int maxHpBonus, decimal healFraction)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null || netService.Type != NetGameType.Host)
        {
            return;
        }

        try
        {
            var payload = new FoldartalImmediateRewardMessage(gold, maxHpBonus, healFraction);
            RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, FoldartalRewardDescriptor, payload);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to broadcast foldartal immediate reward: {ex.Message}");
        }
    }

    private static void OnFoldartalRewardReceived(RitsuLibSidecarTypedDispatchContext<FoldartalImmediateRewardMessage> context)
    {
        if (context.IsHostIngest || context.Message == null)
        {
            return;
        }

        FoldartalImmediateRewardMessage msg = context.Message;
        Callable.From(() =>
        {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null)
            {
                return;
            }

            _ = SamiFoldartalOverlay.ApplyFoldartalImmediateRewardsCoreAsync(
                runState,
                msg.Gold,
                msg.MaxHpBonus,
                msg.HealFraction,
                syncConvergenceMaxHp: false);
        }).CallDeferred();
    }

    public static void BroadcastFromHost(ContractRunState state)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null || netService.Type != NetGameType.Host)
        {
            return;
        }

        try
        {
            state.Normalize();
            bool sent = RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, StateDescriptor, state);
            Entry.Logger.Info(
                $"[{Entry.ModId}] Host broadcasted contract state (sent={sent}): " +
                $"tags={state.SelectedTagIds.Count}, risk={state.TotalRiskLevel}, milestone={state.LastProcessedMilestone}, votes={state.PendingVotes.Count}");
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to broadcast contract state: {ex.Message}");
        }
    }

    public static void SendVoteToHost(ulong playerNetId, int milestone, string choiceKey)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null || netService.Type != NetGameType.Client)
        {
            return;
        }

        try
        {
            var msg = new ContractVoteMessage(playerNetId, milestone, choiceKey);
            RitsuLibSidecarTypedMessageRegistry.SendToHost(netService, ContractVoteDescriptor, msg);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to send contract vote to host: {ex.Message}");
        }
    }

    public static void SyncCollectiblePick(RunState runState, ulong playerNetId, string collectibleId, int pickIndex)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null)
        {
            return;
        }

        if (netService.Type == NetGameType.Host)
        {
            BroadcastFromHost(Entry.GetOrCreateContractState(runState));
            return;
        }

        if (netService.Type == NetGameType.Client)
        {
            try
            {
                var payload = new CollectiblePickMessage(playerNetId, collectibleId, pickIndex);
                RitsuLibSidecarTypedMessageRegistry.SendToHost(netService, CollectiblePickDescriptor, payload);
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] Failed to send collectible pick to host: {ex.Message}");
            }
        }
    }

    public static void SyncChosenCardUpgrade(RunState runState, ulong playerNetId, int deckIndex, string cardId)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null)
        {
            return;
        }

        var payload = new CollectibleCardUpgradeMessage(playerNetId, deckIndex, cardId);
        try
        {
            if (netService.Type == NetGameType.Host)
            {
                RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, CollectibleUpgradeDescriptor, payload);
            }
            else if (netService.Type == NetGameType.Client)
            {
                RitsuLibSidecarTypedMessageRegistry.SendToHost(netService, CollectibleUpgradeDescriptor, payload);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to sync chosen card upgrade: {ex.Message}");
        }
    }

    /// <summary>
    /// 純邏輯驗證：檢查連線訊息的真實傳送者（SenderNetId）是否與宣稱的 PlayerNetId 一致（供單元測試直接呼叫）。
    /// </summary>
    internal static bool IsValidSenderForClaimedPlayer(
        ulong senderNetId,
        ulong claimedPlayerNetId,
        bool isHostIngest)
    {
        if (!isHostIngest)
        {
            return true;
        }

        return senderNetId != 0UL && claimedPlayerNetId != 0UL && senderNetId == claimedPlayerNetId;
    }

    private static bool VerifySenderMatchesClaimedPlayer(
        ulong senderNetId,
        ulong claimedPlayerNetId,
        bool isHostIngest,
        string channel)
    {
        if (IsValidSenderForClaimedPlayer(senderNetId, claimedPlayerNetId, isHostIngest))
        {
            return true;
        }

        Entry.Logger.Warn($"[{Entry.ModId}] Rejected spoofed '{channel}' message: sender={senderNetId}, claimed={claimedPlayerNetId}");
        return false;
    }

    /// <summary>
    /// 房主端驗證隊友挑選的藏品確實位於該玩家當次（PickIndex）確定性產生的三選一清單中。
    /// </summary>
    internal static bool IsCollectibleInDeterministicOffer(
        ContractRunState state,
        string stringSeed,
        ulong playerNetId,
        int pickIndex,
        string collectibleId)
    {
        if (string.IsNullOrWhiteSpace(collectibleId))
        {
            return false;
        }

        IReadOnlyList<string> owned = state.GetPlayerCollectibleIds(playerNetId);
        int seed = DeterministicHash.Combine(stringSeed, "collectible_offer", playerNetId, pickIndex);
        List<string> offers = CollectibleCatalog.RollOffers(owned, new Random(seed), 3, state.Sami.Enabled);
        return offers.Contains(collectibleId, StringComparer.Ordinal);
    }

    private static void OnCollectibleUpgradeReceived(RitsuLibSidecarTypedDispatchContext<CollectibleCardUpgradeMessage> context)
    {
        if (context.Message == null || string.IsNullOrWhiteSpace(context.Message.CardId))
        {
            return;
        }

        CollectibleCardUpgradeMessage msg = context.Message;
        bool isHostIngest = context.IsHostIngest;
        if (!VerifySenderMatchesClaimedPlayer(context.SenderNetId, msg.PlayerNetId, isHostIngest, "collectible_upgrade_sync"))
        {
            return;
        }

        Callable.From(() => ApplyChosenCardUpgrade(msg, isHostIngest)).CallDeferred();
    }

    private static void ApplyChosenCardUpgrade(CollectibleCardUpgradeMessage msg, bool isHostIngest)
    {
        try
        {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null)
            {
                return;
            }

            ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
            if (msg.PlayerNetId != localNetId)
            {
                Player? targetPlayer = runState.Players.FirstOrDefault(p => p.NetId == msg.PlayerNetId);
                if (targetPlayer != null)
                {
                    IReadOnlyList<CardModel> cards = targetPlayer.Deck.Cards;
                    CardModel? match = null;
                    if (msg.DeckIndex >= 0 && msg.DeckIndex < cards.Count &&
                        cards[msg.DeckIndex].IsUpgradable &&
                        string.Equals(cards[msg.DeckIndex].Id.ToString(), msg.CardId, StringComparison.Ordinal))
                    {
                        match = cards[msg.DeckIndex];
                    }
                    else
                    {
                        match = cards.FirstOrDefault(c => c.IsUpgradable && string.Equals(c.Id.ToString(), msg.CardId, StringComparison.Ordinal));
                    }

                    if (match != null)
                    {
                        CardModel targetCard = match;
                        EnqueueOrRunGrant(
                            runState,
                            $"card_upgrade:{msg.PlayerNetId}:{msg.DeckIndex}:{msg.CardId}",
                            _ =>
                            {
                                if (targetCard.IsUpgradable)
                                {
                                    CardCmd.Upgrade(targetCard);
                                    Entry.Logger.Info($"[{Entry.ModId}] Synced chosen card upgrade '{msg.CardId}' for player {msg.PlayerNetId}.");
                                }

                                return Task.CompletedTask;
                            });
                    }
                }
            }

            // 若由房主收到隊友的選牌升級訊息，轉發給其餘所有隊友確保整隊牌庫完全一致
            if (isHostIngest && Entry.IsAuthoritativeHost())
            {
                INetGameService? netService = RunManager.Instance?.NetService;
                if (netService != null && netService.Type == NetGameType.Host)
                {
                    RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, CollectibleUpgradeDescriptor, msg);
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed applying synced card upgrade: {ex.Message}");
        }
    }

    public static void SendAbyssBossSync(ulong playerNetId, string action, string bossId, string apexTagId)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null)
        {
            return;
        }

        var payload = new AbyssBossSyncMessage(playerNetId, action, bossId, apexTagId);
        try
        {
            if (netService.Type == NetGameType.Host)
            {
                RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, AbyssBossDescriptor, payload);
            }
            else if (netService.Type == NetGameType.Client)
            {
                RitsuLibSidecarTypedMessageRegistry.SendToHost(netService, AbyssBossDescriptor, payload);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to send abyss boss sync '{action}': {ex.Message}");
        }
    }

    private static void OnAbyssBossSyncReceived(RitsuLibSidecarTypedDispatchContext<AbyssBossSyncMessage> context)
    {
        if (context.Message == null || string.IsNullOrWhiteSpace(context.Message.Action))
        {
            return;
        }

        AbyssBossSyncMessage msg = context.Message;
        bool isHostIngest = context.IsHostIngest;

        // 房主專屬控制指令不可由隊友偽造發送至房主；隊友上報 ready 則必須比對真實 SenderNetId
        if (string.Equals(msg.Action, "ready", StringComparison.Ordinal))
        {
            if (!VerifySenderMatchesClaimedPlayer(context.SenderNetId, msg.PlayerNetId, isHostIngest, "abyss_boss_sync:ready"))
            {
                return;
            }
        }
        else if (isHostIngest)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Rejected unauthorized client abyss_boss_sync action '{msg.Action}' from {context.SenderNetId}");
            return;
        }

        if (string.Equals(msg.Action, "launch_sami_will", StringComparison.Ordinal))
        {
            Callable.From(SamiEndingBossOverlay.OnMultiplayerLaunchReceived).CallDeferred();
            return;
        }

        if (string.Equals(msg.Action, "sami_ending_heal", StringComparison.Ordinal))
        {
            Callable.From(() =>
            {
                RunState? rs = RunManager.Instance?.DebugOnlyGetState();
                if (rs != null) SamiEndingBossOverlay.EnsurePreEndingHealAppliedLocally(rs);
            }).CallDeferred();
            return;
        }

        Callable.From(() => AbyssProtocolRouletteOverlay.OnMultiplayerSyncReceived(msg, isHostIngest)).CallDeferred();
    }

    private static void OnContractVoteReceived(RitsuLibSidecarTypedDispatchContext<ContractVoteMessage> context)
    {
        if (context.Message == null || string.IsNullOrWhiteSpace(context.Message.ChoiceKey))
        {
            return;
        }

        ContractVoteMessage msg = context.Message;
        if (!VerifySenderMatchesClaimedPlayer(context.SenderNetId, msg.PlayerNetId, context.IsHostIngest, "contract_vote_sync"))
        {
            return;
        }

        Callable.From(() => ApplyContractVoteOnHost(msg)).CallDeferred();
    }

    private static void ApplyContractVoteOnHost(ContractVoteMessage msg)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        try
        {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null)
            {
                return;
            }

            ContractSelectionOverlay.RecordVoteOnHost(runState, msg.PlayerNetId, msg.Milestone, msg.ChoiceKey);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Host failed to apply client vote: {ex.Message}");
        }
    }

    private static void OnCollectiblePickReceived(RitsuLibSidecarTypedDispatchContext<CollectiblePickMessage> context)
    {
        if (context.Message == null || string.IsNullOrWhiteSpace(context.Message.CollectibleId))
        {
            return;
        }

        CollectiblePickMessage msg = context.Message;
        if (!VerifySenderMatchesClaimedPlayer(context.SenderNetId, msg.PlayerNetId, context.IsHostIngest, "collectible_pick_sync"))
        {
            return;
        }

        Callable.From(() => ApplyCollectiblePickOnHost(msg)).CallDeferred();
    }

    private static void ApplyCollectiblePickOnHost(CollectiblePickMessage msg)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        try
        {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null)
            {
                return;
            }

            bool added = false;
            Entry.ContractState.Modify(runState, state =>
            {
                state.Normalize();
                if (!IsCollectibleInDeterministicOffer(state, runState.Rng.StringSeed, msg.PlayerNetId, msg.PickIndex, msg.CollectibleId))
                {
                    Entry.Logger.Warn(
                        $"[{Entry.ModId}] Rejected invalid collectible pick '{msg.CollectibleId}' for player {msg.PlayerNetId} (pickIndex={msg.PickIndex}, not in deterministic offer).");
                    return;
                }

                added = state.TryRecordPlayerCollectible(msg.PlayerNetId, msg.CollectibleId, expectedPickIndex: msg.PickIndex);
            });

            if (added && CollectibleCatalog.TryGet(msg.CollectibleId, out CollectibleDefinition def))
            {
                CollectibleRelicRegistry.EnsureObtainedForPlayerFireAndForget(runState, msg.PlayerNetId, msg.CollectibleId);
                CollectibleRewardExecutor.GrantImmediateForPlayerFireAndForget(runState, msg.PlayerNetId, def, msg.PickIndex);
            }

            BroadcastFromHost(Entry.GetOrCreateContractState(runState));
            DifficultyHudPanel.RefreshActive();
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Host failed to apply client collectible pick: {ex.Message}");
        }
    }

    private static void OnStateMessageReceived(RitsuLibSidecarTypedDispatchContext<ContractRunState> context)
    {
        if (context.IsHostIngest || context.Message == null)
        {
            return;
        }

        var snapshot = new ContractRunState();
        snapshot.CopyFrom(context.Message);
        Callable.From(() => ApplyReceivedState(snapshot)).CallDeferred();
    }

    private static void ApplyReceivedState(ContractRunState incoming)
    {
        try
        {
            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null)
            {
                return;
            }

            ContractRunState current = Entry.GetOrCreateContractState(runState);
            int previousConvergenceLoss = current.Sami.ConvergenceAppliedMaxHpLoss;
            bool previousEndingSuppliesGranted = current.Sami.EndingBossSuppliesGranted;
            bool previousAbyssTriggered = current.AbyssFinalBossTriggered;
            var previousTags = new HashSet<string>(current.SelectedTagIds, StringComparer.Ordinal);
            var previousCollectibles = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach ((string k, List<string> list) in current.PlayerCollectibles)
            {
                previousCollectibles[k] = new HashSet<string>(list, StringComparer.Ordinal);
            }

            ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
            string localKey = ContractRunState.PlayerKey(localNetId);

            // 合併狀態（保留本機玩家剛選出尚未被房主回傳覆蓋的藏品，避免非同步回寫遺失）
            Entry.ContractState.Modify(runState, target =>
            {
                List<string> localOwnedBefore = target.PlayerCollectibles.TryGetValue(localKey, out List<string>? lo) ? [.. lo] : [];
                int localClaimedBefore = target.PlayerCollectibleClaimedCount.TryGetValue(localKey, out int lc) ? lc : 0;

                target.CopyFrom(incoming);

                if (localOwnedBefore.Count > 0)
                {
                    if (!target.PlayerCollectibles.TryGetValue(localKey, out List<string>? merged))
                    {
                        merged = [];
                        target.PlayerCollectibles[localKey] = merged;
                    }

                    foreach (string cid in localOwnedBefore)
                    {
                        if (!merged.Contains(cid, StringComparer.Ordinal))
                        {
                            merged.Add(cid);
                        }
                    }

                    int existingClaimed = target.PlayerCollectibleClaimedCount.TryGetValue(localKey, out int ec) ? ec : 0;
                    target.PlayerCollectibleClaimedCount[localKey] = Math.Max(Math.Max(existingClaimed, localClaimedBefore), merged.Count);
                }
            });

            // 同步「趨同性消耗」最大生命變化，避免僅房主改動 MaxHp 導致狀態分歧
            int convergenceDelta = incoming.Sami.ConvergenceAppliedMaxHpLoss - previousConvergenceLoss;
            if (convergenceDelta != 0)
            {
                EnqueueOrRunGrant(
                    runState,
                    $"convergence_maxhp:{previousConvergenceLoss}->{incoming.Sami.ConvergenceAppliedMaxHpLoss}",
                    rs => DifficultyCombatModel.ApplyConvergenceMaxHpDeltaAsync(rs, convergenceDelta));
            }

            // 同步薩米終局戰前 35% 回血補給（當房主廣播 EndingBossSuppliesGranted 轉為 true 時，隊友端亦立即補齊回血）
            if (!previousEndingSuppliesGranted && incoming.Sami.EndingBossSuppliesGranted)
            {
                SamiEndingBossOverlay.EnsurePreEndingHealAppliedLocally(runState);
            }

            // 同步絕境關底戰前 50% 回血與固定種子（999）額外終極協議發獎（防止房主先跳過輪盤導致隊友漏領或種子不同）
            if (!previousAbyssTriggered && incoming.AbyssFinalBossTriggered)
            {
                AbyssProtocolRouletteOverlay.EnsurePreBossHealAndApexRewardAppliedLocally(runState, incoming.AbyssBonusApexTagId);
            }

            // 同步發放新簽署終極協議的即時獎勵（絕境關底額外終極協議改由上方固定種子 999 通道統一發放，避免用錯誤里程碑重發）
            foreach (string tagId in incoming.SelectedTagIds)
            {
                if (string.Equals(tagId, incoming.AbyssBonusApexTagId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!previousTags.Contains(tagId) &&
                    ContractCatalog.TryGet(tagId, out ContractDefinition def) &&
                    def.SignupReward is { HasAnyReward: true })
                {
                    ContractRewardExecutor.GrantFireAndForget(runState, def, incoming.LastProcessedMilestone);
                }
            }

            // 同步對「其他隊友新收錄的藏品」執行確定性即時獎勵
            foreach ((string playerKey, List<string> newList) in incoming.PlayerCollectibles)
            {
                if (string.Equals(playerKey, localKey, StringComparison.Ordinal)) continue;
                if (!ulong.TryParse(playerKey, out ulong otherNetId)) continue;

                previousCollectibles.TryGetValue(playerKey, out HashSet<string>? oldSet);
                for (int i = 0; i < newList.Count; i++)
                {
                    string cid = newList[i];
                    if (oldSet == null || !oldSet.Contains(cid))
                    {
                        CollectibleRelicRegistry.EnsureObtainedForPlayerFireAndForget(runState, otherNetId, cid);
                        if (CollectibleCatalog.TryGet(cid, out CollectibleDefinition cdef) &&
                            cdef.ImmediateReward is { HasAnyReward: true })
                        {
                            CollectibleRewardExecutor.GrantImmediateForPlayerFireAndForget(runState, otherNetId, cdef, i);
                        }
                    }
                }
            }

            bool hasPendingVote = incoming.PendingMilestone > incoming.LastProcessedMilestone &&
                                  incoming.PendingOfferFamilyIds.Count > 0;
            DifficultyHudPanel.SetWaitingForHostContract(hasPendingVote);
            DifficultyHudPanel.RefreshActive();

            // 同步開啟、刷新或關閉多人同屏投票視窗
            ContractSelectionOverlay.OnMultiplayerStateSynced(runState);

            // 若投票已結束且本機玩家因最新危機等級解鎖新的收藏品三選一，立即彈出！
            if (!hasPendingVote)
            {
                CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(runState);
            }

            Entry.Logger.Info(
                $"[{Entry.ModId}] Client synced contract state from host: " +
                $"tags={incoming.SelectedTagIds.Count}, risk={incoming.TotalRiskLevel}, milestone={incoming.LastProcessedMilestone}, votes={incoming.PendingVotes.Count}");
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Client failed to apply contract state: {ex.Message}");
        }
    }
}
