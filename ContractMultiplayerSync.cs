using System.Text;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Networking.Sidecar;

namespace ActDifficultyScaler;

/// <summary>
/// 透過 RitsuLib Sidecar 類型化訊息通道，在多人連線局內由房主即時廣播危機合約狀態給所有隊友。
/// </summary>
internal static class ContractMultiplayerSync
{
    private static readonly RitsuLibSidecarMessageDescriptor<ContractRunState> Descriptor = new(
        ModuleId: Entry.ModId,
        MessageKey: "contract_state_sync",
        Serialize: static state => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state)),
        Deserialize: static bytes => JsonSerializer.Deserialize<ContractRunState>(Encoding.UTF8.GetString(bytes)) ?? new ContractRunState(),
        Delivery: RitsuLibSidecarDeliverySemantics.StableSync,
        Required: false);

    private static IDisposable? _subscription;

    public static void Register()
    {
        if (_subscription != null)
        {
            return;
        }

        RitsuLibSidecarTypedMessageRegistry.Register(Descriptor);
        _subscription = RitsuLibSidecarTypedMessageRegistry.Subscribe(Descriptor, OnMessageReceived);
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
            bool sent = RitsuLibSidecarTypedMessageRegistry.Broadcast(netService, Descriptor, state);
            Entry.Logger.Info(
                $"[{Entry.ModId}] Host broadcasted contract state (sent={sent}): " +
                $"tags={state.SelectedTagIds.Count}, risk={state.TotalRiskLevel}, milestone={state.LastProcessedMilestone}");
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to broadcast contract state: {ex.Message}");
        }
    }

    private static void OnMessageReceived(RitsuLibSidecarTypedDispatchContext<ContractRunState> context)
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

            // 偵測新簽署的詞條（例如終極協議），讓隊友同步執行確定性補償獎勵發放
            var previousTags = new HashSet<string>(
                Entry.GetOrCreateContractState(runState).SelectedTagIds,
                StringComparer.Ordinal);

            Entry.ContractState.Modify(runState, target => target.CopyFrom(incoming));

            foreach (string tagId in incoming.SelectedTagIds)
            {
                if (!previousTags.Contains(tagId) &&
                    ContractCatalog.TryGet(tagId, out ContractDefinition def) &&
                    def.SignupReward is { HasAnyReward: true })
                {
                    ContractRewardExecutor.GrantFireAndForget(runState, def, incoming.LastProcessedMilestone);
                }
            }

            DifficultyHudPanel.SetWaitingForHostContract(incoming.PendingMilestone > incoming.LastProcessedMilestone);
            DifficultyHudPanel.RefreshActive();

            Entry.Logger.Info(
                $"[{Entry.ModId}] Client synced contract state from host: " +
                $"tags={incoming.SelectedTagIds.Count}, risk={incoming.TotalRiskLevel}, milestone={incoming.LastProcessedMilestone}");
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Client failed to apply contract state: {ex.Message}");
        }
    }
}
