using System.Text;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Networking.Sidecar;

namespace ActDifficultyScaler;

internal sealed record CollectiblePickMessage(ulong PlayerNetId, string CollectibleId, int PickIndex);
internal sealed record ContractVoteMessage(ulong PlayerNetId, int Milestone, string ChoiceKey);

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

    private static IDisposable? _stateSubscription;
    private static IDisposable? _pickSubscription;
    private static IDisposable? _voteSubscription;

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

    private static void OnContractVoteReceived(RitsuLibSidecarTypedDispatchContext<ContractVoteMessage> context)
    {
        if (context.Message == null || string.IsNullOrWhiteSpace(context.Message.ChoiceKey))
        {
            return;
        }

        ContractVoteMessage msg = context.Message;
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
                added = state.TryRecordPlayerCollectible(msg.PlayerNetId, msg.CollectibleId);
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

            // 同步發放新簽署終極協議的即時獎勵
            foreach (string tagId in incoming.SelectedTagIds)
            {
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
