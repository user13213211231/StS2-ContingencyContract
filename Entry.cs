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
    public const string Version = "0.17.3";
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
                contentRegistry.RegisterPower<SamiWillIceWallPower>();
                contentRegistry.RegisterPower<SamiEntropyTreeScarPower>();
                contentRegistry.RegisterPower<SamiGardenerBarrierPower>();
                contentRegistry.RegisterPower<SamiSandsTwinKingPower>();
                contentRegistry.RegisterPower<SamiNonlinearAccelPower>();
                contentRegistry.RegisterPower<SamiEmotionalEntityPower>();
                contentRegistry.RegisterPower<SamiDominionHandPower>();
                contentRegistry.RegisterPower<SamiNurseryPollutionPower>();
                contentRegistry.RegisterPower<SamiWillBossCorePower>();
                contentRegistry.RegisterPower<SamiWillChargingPower>();
                contentRegistry.RegisterPower<SamiIceCrystalPower>();
                contentRegistry.RegisterMonster<SamiWillBossMonster>();
                contentRegistry.RegisterMonster<SamiIceCrystalMinion>();
                contentRegistry.RegisterGlobalEncounter<SamiWillBossEncounter>();
                contentRegistry.RegisterCard<StatusCardPool, RuggedTerrainCard>();
                contentRegistry.RegisterCard<StatusCardPool, SamiNurseryCard>();
                contentRegistry.RegisterCard<StatusCardPool, SamiStabilizerCard>();
                contentRegistry.RegisterCard<StatusCardPool, SamiFrostVineCard>();
                CollectibleRelicRegistry.RegisterAll(contentRegistry);
            }

            TacticalAssetLoader.RegisterPowerAssetsAndLocalization();

            RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(evt =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractMultiplayerSync.ClearPendingGrants();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
                SamiFoldartalOverlay.CloseActive();
                SamiEndingBossOverlay.CloseActive();
                DifficultyHudPanel.ResetRecentChanges();

                if (TryGetRunConfig(evt.RunState, out DifficultyRunConfig config))
                {
                    config.Normalize();
                    if ((config.AbyssModeEnabled || config.SamiDlcEnabled) && evt.RunState is RunState concreteStart)
                    {
                        ContractState.Modify(concreteStart, s =>
                        {
                            s.Normalize();
                            if (config.AbyssModeEnabled) s.AbyssModeActive = true;
                            if (config.SamiDlcEnabled) SamiCollapseEngine.InitializeForNewRun(s.Sami);
                        });
                    }

                    Logger.Info(
                        $"[{ModId}] RunStarted mp={evt.IsMultiplayer} host={IsAuthoritativeHost()} abyss={config.AbyssModeEnabled} samiDlc={config.SamiDlcEnabled} " +
                        $"hp=+{DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp)}% " +
                        $"atk=+{DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp)}% " +
                        $"blk=+{DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp)}% " +
                        $"contractInterval={config.ContractIntervalFloors}F");
                }
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(evt =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractMultiplayerSync.ClearPendingGrants();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
                SamiFoldartalOverlay.CloseActive();
                SamiEndingBossOverlay.CloseActive();
                DifficultyHudPanel.ResetRecentChanges();

                if (TryGetRunConfig(evt.RunState, out DifficultyRunConfig loadedConfig))
                {
                    loadedConfig.Normalize();
                }

                if (TryGetContractState(evt.RunState, out ContractRunState? loadedContracts) && loadedContracts != null)
                {
                    loadedContracts.Normalize();
                    if (IsAuthoritativeHost())
                    {
                        ContractMultiplayerSync.BroadcastFromHost(loadedContracts);
                    }
                }

                CollectibleRelicRegistry.SyncAllOwnedRelicsOnLoad(evt.RunState);
                ContractSelectionOverlay.ReopenPendingIfNeeded(evt.RunState);
                CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(evt.RunState);
                DifficultyHudPanel.RefreshActive();
                SamiHudWidget.RefreshActive();
            }, true);

            RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(_ =>
            {
                DifficultyCombatModel.ClearTransientCombatState();
                ContractMultiplayerSync.ClearPendingGrants();
                ContractSelectionOverlay.CloseActive();
                CollectibleSelectionOverlay.CloseActive();
                ContractCodexOverlay.CloseActive();
                PlayerStatsOverlay.CloseActive();
                AbyssProtocolRouletteOverlay.CloseActive();
                SamiFoldartalOverlay.CloseActive();
                SamiEndingBossOverlay.CloseActive();
                SamiVisualsAndMapOverlay.CancelMapTargetingMode();
            }, true);

            RitsuLibFramework.SubscribeLifecycle<MapGeneratedEvent>(evt =>
            {
                if (IsAuthoritativeHost() && evt.RunState is RunState concreteRun &&
                    TryGetContractState(concreteRun, out ContractRunState? contracts) && contracts != null &&
                    contracts.Sami.Enabled)
                {
                    ContractState.Modify(concreteRun, s =>
                    {
                        int seed = DeterministicHash.Combine(concreteRun.Rng.StringSeed, concreteRun.CurrentActIndex, s.Sami.CollapseValue, "dominion");
                        SamiCollapseEngine.EnsureDominionMapCoords(s.Sami, concreteRun.Map, concreteRun.CurrentActIndex, concreteRun.CurrentMapCoord?.row ?? -1, seed);
                    });
                    ContractMultiplayerSync.BroadcastFromHost(GetOrCreateContractState(concreteRun));
                }
                SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                DifficultyHudPanel.RefreshActive();
                SamiHudWidget.RefreshActive();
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
            SamiHudWidget.Register();
            ContractSettlementPanel.Register();

            var harmony = new Harmony(ModId);
            ApplyHarmonyPatchesSafely(harmony, assembly);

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
        catch (Exception ex)
        {
            Logger.Warn($"[{ModId}] SaveHudPreferences failed: {ex.Message}");
        }
    }

    private static void ApplyHarmonyPatchesSafely(Harmony harmony, Assembly assembly)
    {
        var patchTypes = assembly.GetTypes()
            .Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), inherit: false).Length > 0)
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();

        int succeeded = 0;
        var failed = new List<string>();
        foreach (Type patchType in patchTypes)
        {
            try
            {
                harmony.CreateClassProcessor(patchType).Patch();
                succeeded++;
            }
            catch (Exception ex)
            {
                failed.Add(patchType.Name);
                Logger.Error($"[{ModId}] Harmony patch failed for {patchType.FullName}: {ex.Message}");
            }
        }

        if (failed.Count > 0)
        {
            Logger.Warn($"[{ModId}] Harmony patching completed with {succeeded} succeeded, {failed.Count} failed: {string.Join(", ", failed)}");
        }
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
        created.Normalize();
        ContractState.Set(runState, created);
        return created;
    }
}
