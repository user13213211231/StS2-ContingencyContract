using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.RunData;
using STS2RitsuLib.Utils.Persistence;

namespace ActDifficultyScaler;

[ModInitializer(nameof(Initialize))]
public static class Entry
{
    public const string ModId = "ActDifficultyScaler";
    public const string Version = "0.16.0";
    public const string RunConfigKey = "act_difficulty_config";
    public const string ContractStateKey = "act_contract_state";
    public const string DefaultsKey = "defaults";

    public static readonly Logger Logger = RitsuLibFramework.CreateLogger(ModId);

    public static RunSavedData<DifficultyRunConfig> RunConfig { get; private set; } = null!;
    public static RunSavedData<ContractRunState> ContractState { get; private set; } = null!;
    public static ModDataStore DefaultsStore { get; private set; } = null!;

    public static void Initialize()
    {
        try
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            RitsuLibFramework.EnsureGodotScriptsRegistered(assembly, Logger);

            using (RitsuLibFramework.BeginModDataRegistration(ModId, true))
            {
                DefaultsStore = RitsuLibFramework.GetDataStore(ModId);
                DefaultsStore.Register(
                    DefaultsKey,
                    "defaults.json",
                    SaveScope.Global,
                    () => new DifficultyDefaults(),
                    true);

                RunSavedDataStore runStore = RitsuLibFramework.GetRunSavedDataStore(ModId);

                RunConfig = runStore.Register(
                    RunConfigKey,
                    () => new DifficultyRunConfig(),
                    new RunSavedDataOptions
                    {
                        SchemaVersion = 1,
                        WritePolicy = RunSavedDataWritePolicy.WhenNonDefault,
                        SyncLobbyOnChange = true
                    });

                ContractState = runStore.Register(
                    ContractStateKey,
                    () => new ContractRunState(),
                    new RunSavedDataOptions
                    {
                        SchemaVersion = 1,
                        WritePolicy = RunSavedDataWritePolicy.WhenNonDefault,
                        SyncLobbyOnChange = false
                    });

                var contentRegistry = RitsuLibFramework.GetContentRegistry(ModId);
                contentRegistry.RegisterSingleton<DifficultyCombatModel>();
                contentRegistry.RegisterPower<MultiHitOverloadPower>();
                contentRegistry.RegisterPower<TempoShacklePower>();
                contentRegistry.RegisterPower<BloodthirstPower>();
                contentRegistry.RegisterPower<HuntedTargetPower>();
                contentRegistry.RegisterPower<FateChainPower>();
                contentRegistry.RegisterPower<FireAndSteelPower>();
                contentRegistry.RegisterPower<FirstTurnGuardPower>();
                contentRegistry.RegisterPower<MilitaryTrainingPower>();
                contentRegistry.RegisterPower<FaustSnipePower>();
                contentRegistry.RegisterPower<KnightTrainingPower>();
                contentRegistry.RegisterPower<ZizaiShieldPower>();
                contentRegistry.RegisterPower<FormationSynergyPower>();
                contentRegistry.RegisterPower<FrontlineAdvancePower>();
                contentRegistry.RegisterPower<NervousImpairmentPower>();
                contentRegistry.RegisterPower<NervousShockPower>();
                contentRegistry.RegisterPower<DeflectionFieldPower>();
                contentRegistry.RegisterPower<HeraldLeaderPower>();
                contentRegistry.RegisterPower<RhineEngineerPower>();
                contentRegistry.RegisterPower<RapidHealingPower>();
                contentRegistry.RegisterPower<PiercingBoltsPower>();
                contentRegistry.RegisterPower<BattlefieldGhostPower>();
                contentRegistry.RegisterPower<FrostNovaPower>();
                contentRegistry.RegisterPower<ApexZizaiPower>();
                contentRegistry.RegisterPower<ShreddingBladePower>();
                contentRegistry.RegisterPower<ChillPower>();
                contentRegistry.RegisterPower<FrozenPower>();
                contentRegistry.RegisterPower<PatriotMarchPower>();
                contentRegistry.RegisterPower<SarkazSentinelPower>();
                contentRegistry.RegisterPower<NecrosisImpairmentPower>();
                contentRegistry.RegisterPower<VolatileSlugPower>();
                contentRegistry.RegisterPower<BladeDancePower>();
                contentRegistry.RegisterPower<MechaLockdownPower>();
                contentRegistry.RegisterPower<MechaOverloadPower>();
                contentRegistry.RegisterPower<FireRotationPower>();
                contentRegistry.RegisterPower<SharedLogisticsPower>();
                contentRegistry.RegisterCard<StatusCardPool, RuggedTerrainCard>();
                CollectibleRelicRegistry.RegisterAll(contentRegistry);
            }

            TacticalAssetLoader.RegisterPowerAssetsAndLocalization();

            RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(evt =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
                DifficultyHudPanel.ResetRecentChanges();

                if (TryGetRunConfig(evt.RunState, out DifficultyRunConfig config))
                {
                    if (config.AbyssModeEnabled && evt.RunState is RunState concreteStart)
                    {
                        ContractState.Modify(concreteStart, s =>
                        {
                            s.Normalize();
                            s.AbyssModeActive = true;
                        });
                    }

                    Logger.Info(
                        $"[{ModId}] RunStarted mp={evt.IsMultiplayer} host={IsAuthoritativeHost()} abyss={config.AbyssModeEnabled} " +
                        $"hp=+{DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp)}% " +
                        $"atk=+{DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp)}% " +
                        $"blk=+{DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp)}% " +
                        $"contractInterval={config.ContractIntervalFloors}F");
                }
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(evt =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
                DifficultyHudPanel.ResetRecentChanges();

                if (IsAuthoritativeHost() && TryGetContractState(evt.RunState, out ContractRunState? contracts) && contracts != null)
                {
                    ContractMultiplayerSync.BroadcastFromHost(contracts);
                }

                CollectibleRelicRegistry.SyncAllOwnedRelicsOnLoad(evt.RunState);
                ContractSelectionOverlay.ReopenPendingIfNeeded(evt.RunState);
                CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(evt.RunState);
                DifficultyHudPanel.RefreshActive();
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(_ =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                ContractCodexOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
            }, true);

            RitsuLibFramework.SubscribeLifecycle<MapGeneratedEvent>(_ =>
            {
                DifficultyHudPanel.RefreshActive();
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunSavedDataPreparingEvent>(evt =>
            {
                if (!IsAuthoritativeHost())
                {
                    return;
                }

                RunConfig.Modify(evt.RunState, config =>
                {
                    config.Normalize();
                    config.Locked = true;
                });
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunSavedDataLobbyStagingEvent>(_ =>
            {
                DifficultyPanel.RefreshAll();
            }, true);

            ContractMultiplayerSync.Register();
            DifficultyPanel.Register();
            DifficultyHudPanel.Register();
            ContractSettlementPanel.Register();

            var harmony = new Harmony(ModId);
            harmony.PatchAll(assembly);

            Logger.Info($"[{ModId}] v{Version} initialized successfully.");
        }
        catch (Exception ex)
        {
            Logger.Error($"[{ModId}] initialization failed: {ex}");
            throw;
        }
    }

    public static bool IsAuthoritativeHost()
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService != null)
        {
            return netService.Type != NetGameType.Client;
        }

        return true;
    }

    public static bool IsLobbyAbyssModeEnabled()
    {
        if (DifficultyPanel.TryGetActiveLobbyConfig(out DifficultyRunConfig? cfg) && cfg != null)
        {
            return cfg.AbyssModeEnabled;
        }

        return false;
    }

    public static DifficultyDefaults GetDefaults()
    {
        DifficultyDefaults defaults = DefaultsStore.Get<DifficultyDefaults>(DefaultsKey);
        defaults.Normalize();
        return defaults;
    }

    public static void SaveDefaults(DifficultyRunConfig config)
    {
        DefaultsStore.Modify<DifficultyDefaults>(DefaultsKey, defaults => defaults.CopyFrom(config));
        DefaultsStore.Save(DefaultsKey);
    }

    public static void SaveHudPreferences(bool dockRight, int expandStage)
    {
        try
        {
            DefaultsStore.Modify<DifficultyDefaults>(DefaultsKey, defaults =>
            {
                defaults.HudDockRight = dockRight;
                defaults.HudExpandStage = Math.Clamp(expandStage, 0, 2);
            });
            DefaultsStore.Save(DefaultsKey);
        }
        catch { }
    }

    public static bool TryGetRunConfig(IRunState? runState, out DifficultyRunConfig config)
    {
        config = null!;
        if (runState is not RunState concreteState || RunConfig == null)
        {
            return false;
        }

        if (!RunConfig.TryGet(concreteState, out DifficultyRunConfig? stored) || stored == null)
        {
            return false;
        }

        stored.Normalize();
        config = stored;
        return true;
    }

    public static bool TryGetContractState(IRunState? runState, out ContractRunState? state)
    {
        state = null;
        if (runState is not RunState concreteState || ContractState == null)
        {
            return false;
        }

        if (!ContractState.TryGet(concreteState, out ContractRunState? stored) || stored == null)
        {
            return false;
        }

        stored.Normalize();
        state = stored;
        return true;
    }

    public static ContractRunState GetOrCreateContractState(RunState runState)
    {
        if (TryGetContractState(runState, out ContractRunState? existing) && existing != null)
        {
            return existing;
        }

        var created = new ContractRunState();
        ContractState.Set(runState, created);
        return created;
    }
}
