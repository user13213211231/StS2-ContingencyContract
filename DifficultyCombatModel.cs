using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Models;

namespace ActDifficultyScaler;

/// <summary>
/// 單局單例模型：完全由宣告式 ContractRunState 與支援合約（協同戰術）驅動。
/// </summary>
public sealed partial class DifficultyCombatModel : HookedSingletonModel
{
    private sealed record CombatErosionSnapshot(int OriginalMaxHp, int AppliedMaxHp, int SuppressedHp);

    private static DifficultyCombatModel? _instance;
    private static bool _combatActive;
    private static WeakReference<CombatRoom>? _lastFinishedCombatRoom;

    internal static bool IsCombatActive => _combatActive;

    internal static bool IsCombatRoomFinished(CombatRoom room) =>
        _lastFinishedCombatRoom != null &&
        _lastFinishedCombatRoom.TryGetTarget(out CombatRoom? finished) &&
        ReferenceEquals(finished, room);

    private ulong _currentHuntedNetId;
    private readonly Dictionary<ulong, CombatErosionSnapshot> _erosionSnapshots = new();
    private readonly Dictionary<ulong, int> _powerCardsPlayedThisTurn = new();
    private readonly Dictionary<ulong, int> _skillCardsPlayedThisTurn = new();
    private readonly HashSet<ulong> _checkingTerrainPlayers = new();

    // === 階段 2：收藏品與詞條雙面刃暫態追蹤（每場戰鬥／每回合乾淨重置） ===
    private readonly HashSet<ulong> _skillBoostReadyPlayers = new();
    private readonly Dictionary<ulong, int> _attacksPlayedThisCombat = new();
    private readonly Dictionary<ulong, HashSet<CardType>> _cardTypesPlayedThisTurn = new();
    private readonly HashSet<ulong> _firstBlockUsedThisTurn = new();
    private readonly HashSet<ulong> _guardRingUsedThisTurn = new();
    private readonly HashSet<ulong> _enemyBreakEnergyUsedThisTurn = new();
    private readonly HashSet<ulong> _strategicDispatchRewardedThisTurn = new();
    private readonly HashSet<ulong> _highCostTriggeredThisTurn = new();
    private readonly HashSet<ulong> _zeroEnergyBonusDrawNextTurn = new();
    private readonly HashSet<uint> _contractBuffedEnemyIds = new();
    private readonly Dictionary<ulong, int> _powersPlayedThisCombat = new();
    private readonly Dictionary<ulong, int> _avengerHitsThisTurn = new();
    private readonly HashSet<ulong> _squadBreachedPlayersThisTurn = new();
    private bool _squadBreachedDazedThisTurn;
    private bool _squadAnyBreachLastRound;
    private bool _sharingPhalanxBlock;
    private int _exhaustTriggerCounter;
    private bool _playerTurnActive;
    private readonly Dictionary<ulong, int> _cardsPlayedThisTurn = new();
    private readonly HashSet<ulong> _pressureReleaseUsedThisTurn = new();
    private readonly HashSet<ulong> _handOfReturnUsedThisCombat = new();
    private readonly HashSet<uint> _supercriticalShieldedEnemyIds = new();
    private bool _emotionalEntitySpawnedThisCombat;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, MethodInfo> ClosedApplyManyCache = new();
    private static readonly PropertyInfo? AttackCmdSingleTargetProp = AccessTools.Property(typeof(AttackCommand), nameof(AttackCommand.SingleTarget));
    private static readonly FieldInfo? AttackCmdCombatStateField = AccessTools.Field(typeof(AttackCommand), "_combatState");

    private static readonly MethodInfo? GenericApplyManyMethod =
        typeof(PowerCmd)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(m =>
                m.Name == nameof(PowerCmd.Apply) &&
                m.IsGenericMethodDefinition &&
                m.GetParameters().Length == 6 &&
                m.GetParameters()[1].ParameterType == typeof(IEnumerable<Creature>));

    public override bool ShouldReceiveCombatHooks => true;

    public DifficultyCombatModel()
        : base(HookType.Combat)
    {
        _instance = this;
    }

    internal static void ClearTransientCombatState()
    {
        _combatActive = false;
        _lastFinishedCombatRoom = null;
        if (_instance == null) return;
        _instance._currentHuntedNetId = 0;
        _instance._erosionSnapshots.Clear();
        _instance._powerCardsPlayedThisTurn.Clear();
        _instance._skillCardsPlayedThisTurn.Clear();
        _instance._checkingTerrainPlayers.Clear();
        _instance._contractBuffedEnemyIds.Clear();
        MechaLockdownCardTracker.Clear();
        MultiHitOverloadTracker.Clear();
        CommsJamRelayPatch.Reset();
        SamiCardEffectTracker.Clear();
        _instance._cardsPlayedThisTurn.Clear();
        _instance._pressureReleaseUsedThisTurn.Clear();
        _instance._handOfReturnUsedThisCombat.Clear();
        _instance._supercriticalShieldedEnemyIds.Clear();
        _instance._emotionalEntitySpawnedThisCombat = false;
        _instance._skillBoostReadyPlayers.Clear();
        _instance._attacksPlayedThisCombat.Clear();
        _instance._powersPlayedThisCombat.Clear();
        _instance._avengerHitsThisTurn.Clear();
        _instance._squadBreachedPlayersThisTurn.Clear();
        _instance._squadBreachedDazedThisTurn = false;
        _instance._squadAnyBreachLastRound = false;
        _instance._sharingPhalanxBlock = false;
        _instance._exhaustTriggerCounter = 0;
        _instance._cardTypesPlayedThisTurn.Clear();
        _instance._firstBlockUsedThisTurn.Clear();
        _instance._guardRingUsedThisTurn.Clear();
        _instance._enemyBreakEnergyUsedThisTurn.Clear();
        _instance._strategicDispatchRewardedThisTurn.Clear();
        _instance._highCostTriggeredThisTurn.Clear();
        _instance._zeroEnergyBonusDrawNextTurn.Clear();
        _instance._longingGoldDoublePending = false;
        _instance._playerTurnActive = false;
    }

    private bool _longingGoldDoublePending;

    private void ResetTurnCardCounters()
    {
        _powerCardsPlayedThisTurn.Clear();
        _skillCardsPlayedThisTurn.Clear();
        _skillBoostReadyPlayers.Clear();
        _cardTypesPlayedThisTurn.Clear();
        _firstBlockUsedThisTurn.Clear();
        _guardRingUsedThisTurn.Clear();
        _enemyBreakEnergyUsedThisTurn.Clear();
        _strategicDispatchRewardedThisTurn.Clear();
        _highCostTriggeredThisTurn.Clear();
        _avengerHitsThisTurn.Clear();
        _cardsPlayedThisTurn.Clear();
        _pressureReleaseUsedThisTurn.Clear();
    }

    /// <summary>
    /// 同步「趨同性消耗／缺失」的最大生命上限扣除與回補：
    /// 依每位玩家實際扣除量（ConvergenceActualLossByPlayer）記錄並等額歸還，避免保底 10 時歸還倒賺上限。
    /// </summary>
    public static async Task SyncConvergenceMaxHpAsync(RunState runState)
    {
        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null || !contracts.Sami.Enabled)
        {
            return;
        }

        int desiredLoss = SamiCollapseEngine.CalculateDesiredConvergenceMaxHpLoss(contracts.Sami);
        bool anyChangeNeeded = contracts.Sami.ConvergenceAppliedMaxHpLoss != desiredLoss;
        if (!anyChangeNeeded)
        {
            foreach (Player p in runState.Players)
            {
                if (!p.Creature.IsAlive) continue;
                int actualLoss = GetPlayerConvergenceActualLoss(contracts.Sami, p.NetId);
                if (actualLoss != desiredLoss)
                {
                    anyChangeNeeded = true;
                    break;
                }
            }
        }

        if (!anyChangeNeeded) return;

        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
        {
            ContractMultiplayerSync.EnqueueOrRunGrant(
                runState,
                $"convergence_maxhp_host:{contracts.Sami.ConvergenceAppliedMaxHpLoss}->{desiredLoss}",
                rs => ApplyConvergenceToDesiredLossAsync(rs, desiredLoss));
            return;
        }

        await ApplyConvergenceToDesiredLossAsync(runState, desiredLoss);
    }

    private static int GetPlayerConvergenceActualLoss(SamiRunState sami, ulong netId)
    {
        string key = ContractRunState.PlayerKey(netId);
        if (sami.ConvergenceActualLossByPlayer.TryGetValue(key, out int actual))
        {
            return Math.Max(0, actual);
        }

        // 向下相容舊存檔（僅有共用 ConvergenceAppliedMaxHpLoss 欄位時）
        return Math.Max(0, sami.ConvergenceAppliedMaxHpLoss);
    }

    internal static async Task ApplyConvergenceToDesiredLossAsync(RunState runState, int desiredLoss)
    {
        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        var updatedLossByPlayer = new Dictionary<string, int>(StringComparer.Ordinal);
        using (ContractRewardExecutor.BeginRewardGrantScope())
        {
            foreach (Player p in runState.Players.OrderBy(pl => pl.NetId))
            {
                string key = ContractRunState.PlayerKey(p.NetId);
                int prevActual = GetPlayerConvergenceActualLoss(contracts.Sami, p.NetId);
                if (!p.Creature.IsAlive)
                {
                    if (prevActual > 0) updatedLossByPlayer[key] = prevActual;
                    continue;
                }

                (int nextMax, int newActual, int change) = SamiCollapseEngine.ComputeConvergenceHpAdjustment(
                    p.Creature.MaxHp,
                    prevActual,
                    desiredLoss);

                if (newActual > 0) updatedLossByPlayer[key] = newActual;

                if (change < 0)
                {
                    p.Creature.SetMaxHpInternal(nextMax);
                    if (p.Creature.CurrentHp > nextMax)
                    {
                        p.Creature.SetCurrentHpInternal(nextMax);
                    }
                }
                else if (change > 0)
                {
                    await CreatureCmd.GainMaxHp(p.Creature, change);
                }
            }
        }

        Entry.ContractState.Modify(runState, s =>
        {
            s.Sami.ConvergenceAppliedMaxHpLoss = Math.Max(0, desiredLoss);
            s.Sami.ConvergenceActualLossByPlayer = updatedLossByPlayer;
        });
        if (Entry.IsAuthoritativeHost() && runState.Players.Count >= 2)
        {
            ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
        }
    }

    internal static Task ApplyConvergenceMaxHpDeltaAsync(RunState runState, int delta)
    {
        if (delta == 0 || !Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return Task.CompletedTask;
        }

        int desired = Math.Max(0, contracts.Sami.ConvergenceAppliedMaxHpLoss + delta);
        return ApplyConvergenceToDesiredLossAsync(runState, desired);
    }

    private static bool IsEliteOrBossCombat(IRunState? runState) =>
        runState is RunState rs &&
        rs.CurrentRoom is CombatRoom cr &&
        cr.RoomType is RoomType.Elite or RoomType.Boss;

    private static Player? ResolveOwningPlayer(Creature? creature)
    {
        if (creature == null) return null;
        if (creature.Player != null) return creature.Player;
        return creature.PetOwner;
    }

    private int GetOldFanStacks(Player player, ICombatState? combatState)
    {
        if (combatState != null && combatState.PlayerCreatures.Count >= 2)
        {
            return Math.Max(0, combatState.PlayerCreatures.Count(c => c.IsAlive && c.Player != null && c.Player.NetId != player.NetId));
        }

        return _cardTypesPlayedThisTurn.TryGetValue(player.NetId, out HashSet<CardType>? types)
            ? types.Count
            : 0;
    }

    private static bool _loggedMissingApplyManyMethod;

    private static async Task ApplyPowerByTypeAsync(
        PlayerChoiceContext choiceContext,
        Type powerType,
        IEnumerable<Creature> targets,
        int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        if (GenericApplyManyMethod == null)
        {
            if (!_loggedMissingApplyManyMethod)
            {
                _loggedMissingApplyManyMethod = true;
                Entry.Logger.Error($"[{Entry.ModId}] PowerCmd.Apply<T>(targets) 反射查找失敗，開戰／詞條能力將無法套用！");
            }
            return;
        }

        if (!typeof(PowerModel).IsAssignableFrom(powerType))
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ApplyPowerByTypeAsync 收到非 PowerModel 型別：{powerType.FullName}");
            return;
        }

        try
        {
            MethodInfo closed = ClosedApplyManyCache.GetOrAdd(powerType, static t => GenericApplyManyMethod!.MakeGenericMethod(t));
            if (closed.Invoke(null, [choiceContext, targets, (decimal)amount, null, null, false]) is Task task)
            {
                await task;
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ApplyPowerByTypeAsync({powerType.Name}) failed: {ex.Message}");
        }
    }

    internal static bool IsEnemyAttackDamage(
        Creature? target,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (dealer == null || target == null) return false;
        if (dealer.Side != CombatSide.Enemy || target.Side != CombatSide.Player) return false;
        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unpowered) || props.HasFlag(ValueProp.Unblockable))
        {
            return false;
        }

        return cardSource == null;
    }

    internal static bool IsEnemyBlockGain(Creature? target, CardModel? cardSource) =>
        target != null && target.Side == CombatSide.Enemy && cardSource == null;

    internal static int GetFocusHuntAlivePlayerCount(Creature? target, ContractRunState? contracts)
    {
        if (contracts is not { HasFocusHunt: true } || target == null || target.GetPower<HuntedTargetPower>() == null)
        {
            return 0;
        }

        ICombatState? combatState = target.CombatState;
        if (combatState == null)
        {
            return 0;
        }

        int aliveCount = combatState.PlayerCreatures.Count(c => c.IsAlive);
        return aliveCount >= 2 ? aliveCount : 0;
    }

    internal static decimal GetEffectiveAttackMultiplier(
        IRunState runState,
        DifficultyRunConfig config,
        ContractRunState? contracts,
        Creature? target)
    {
        decimal extraAtk = contracts?.ExtraEnemyAttackBonusFraction ?? 0m;
        decimal baseMult = (runState.CurrentActIndex <= 0 && extraAtk <= 0m)
            ? 1m
            : config.GetAttackMultiplier(runState.CurrentActIndex, extraAtk);

        // 密文板「捕獵」：目標戰鬥敵方攻擊額外 +15%
        if (contracts != null && contracts.Sami.Enabled &&
            SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_b_e3", out _))
        {
            baseMult *= 1.15m;
        }

        // 多人「獵殺標記」：集火單一目標時 = 原傷 × 目前存活玩家人數 × 協議削弱係數（0.80 / 0.90）
        int huntAlivePlayers = GetFocusHuntAlivePlayerCount(target, contracts);
        if (huntAlivePlayers >= 2 && contracts != null)
        {
            baseMult *= huntAlivePlayers * contracts.FocusHuntDamageMultiplier;
        }

        return baseMult;
    }

    internal static decimal GetEffectiveSingleHitCap(
        DifficultyRunConfig config,
        ContractRunState? contracts,
        Creature? target)
    {
        if (config.AttackMaxSingleHitDamage <= 0)
        {
            return decimal.MaxValue;
        }

        decimal cap = config.AttackMaxSingleHitDamage;
        int huntAlivePlayers = GetFocusHuntAlivePlayerCount(target, contracts);
        if (huntAlivePlayers >= 2)
        {
            cap *= huntAlivePlayers;
        }

        return cap;
    }

    internal static decimal GetEffectivePlayerAttackMultiplier(
        DifficultyRunConfig? config,
        ContractRunState? contracts,
        Creature? dealer = null,
        Creature? target = null,
        ICombatState? combatState = null)
    {
        decimal mult = contracts?.PlayerAttackMultiplier ?? 1m;
        int roundNumber = combatState?.RoundNumber ?? _instance?.CurrentCombatState?.RoundNumber ?? 1;

        if (contracts is { EarlyThreeTurnsPlayerAttackBonus: > 0m } && roundNumber <= 3)
        {
            mult *= (1m + contracts.EarlyThreeTurnsPlayerAttackBonus);
        }

        if (config != null && config.HasSupport(SupportContractCatalog.OrdnanceId))
        {
            mult *= 1.30m;
        }

        Player? player = ResolveOwningPlayer(dealer);
        if (player != null && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            if (col.OwnedCount > 0)
            {
                bool targetHasBlock = target != null && target.Block > 0;
                bool skillBoostReady = _instance != null && _instance._skillBoostReadyPlayers.Contains(player.NetId);
                int fanStacks = _instance?.GetOldFanStacks(player, combatState ?? dealer?.CombatState) ?? 0;

                mult *= col.CalculateAttackMultiplier(
                    roundNumber,
                    player.Creature.CurrentHp,
                    player.Creature.MaxHp,
                    player.Gold,
                    contracts.SelectedTagIds.Count,
                    targetHasBlock,
                    skillBoostReady,
                    fanStacks,
                    contracts.NormalCombatWins,
                    contracts.EliteCombatWins,
                    contracts.BossCombatWins);

                if (col.AllDamageBonusFraction > 0m)
                {
                    mult *= (1m + col.AllDamageBonusFraction);
                }

                if (col.EliteBossDamageBonusFraction > 0m && IsEliteOrBossCombat(player.RunState ?? _instance?.CurrentRunState))
                {
                    mult *= (1m + col.EliteBossDamageBonusFraction);
                }

                // 范式中和儀：每階生效坍縮範式 +8% 攻擊
                if (col.SamiBonusPerParadigmFraction > 0m && contracts.Sami.Enabled)
                {
                    int totalLv = SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami);
                    if (totalLv > 0) mult *= (1m + (col.SamiBonusPerParadigmFraction * totalLv));
                }

                // 潰決之手：攻擊生命 ≤50% 敵人 +30% 傷害
                if (col.LowHpTargetBonusDamageFraction > 0m &&
                    target != null && target.MaxHp > 0 && target.CurrentHp * 2 <= target.MaxHp)
                {
                    mult *= (1m + col.LowHpTargetBonusDamageFraction);
                }
            }
        }

        // 密文板「歌唱」：目標戰鬥全隊攻擊 +25%
        if (contracts != null && contracts.Sami.Enabled &&
            SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e1", out _))
        {
            mult *= 1.25m;
        }

        if (contracts != null && contracts.EnemyAttackDamageTakenMultiplier != 1m)
        {
            mult *= contracts.EnemyAttackDamageTakenMultiplier;
        }

        return mult;
    }

    internal static decimal GetEffectivePlayerBlockMultiplier(
        DifficultyRunConfig? config,
        ContractRunState? contracts,
        Creature? target = null)
    {
        decimal mult = contracts?.PlayerBlockMultiplier ?? 1m;
        if (config != null && config.HasSupport(SupportContractCatalog.PrepId))
        {
            mult *= 1.35m;
        }

        Player? player = ResolveOwningPlayer(target);
        if (player != null && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            if (col.OwnedCount > 0)
            {
                mult *= col.CalculateBlockMultiplier(contracts.SelectedTagIds.Count, player.Gold);
            }
        }

        return mult;
    }

    internal static bool ShouldApplySingleHitCap(
        IRunState runState,
        DifficultyRunConfig config,
        ContractRunState? contracts)
    {
        return config.AttackMaxSingleHitDamage > 0;
    }

    // === 敵方攻擊與單下上限 ＋ 玩家攻擊縮放（高價值目標 / 乏力 / 協同戰術：軍械） ===
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        IRunState? runState = target?.CombatState?.RunState ?? dealer?.CombatState?.RunState ?? CurrentRunState;
        if (runState == null) return 1m;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        if (IsEnemyAttackDamage(target, props, dealer, cardSource))
        {
            return GetEffectiveAttackMultiplier(runState, config, contracts, target);
        }

        if (dealer?.Side == CombatSide.Player && target?.Side == CombatSide.Enemy)
        {
            if (props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable))
            {
                decimal m = GetEffectivePlayerAttackMultiplier(config, contracts, dealer, target, dealer.CombatState ?? CurrentCombatState);
                // （坍縮範式已移除所有正面收益，去量化僅保留加費效果）
                return m;
            }

            // 非攻擊傷害加成：環境：腐蝕氣體（+35%）、物理／法術防護與收藏品「璀璨悲泣」（+20%）
            decimal nonAttackMult = 1m;
            if (contracts is { PlayerNonAttackDamageBonusFraction: > 0m })
            {
                nonAttackMult *= (1m + contracts.PlayerNonAttackDamageBonusFraction);
            }

            if (contracts != null && contracts.EnemyNonAttackDamageTakenMultiplier != 1m)
            {
                nonAttackMult *= contracts.EnemyNonAttackDamageTakenMultiplier;
            }

            Player? ownerPlayer = ResolveOwningPlayer(dealer);
            if (ownerPlayer != null && contracts != null)
            {
                CollectibleAggregate col = contracts.GetPlayerCollectibles(ownerPlayer.NetId);
                if (col.AllDamageBonusFraction > 0m)
                {
                    nonAttackMult *= (1m + col.AllDamageBonusFraction);
                }

                if (col.NonAttackDamageBonusFraction > 0m)
                {
                    nonAttackMult *= (1m + col.NonAttackDamageBonusFraction);
                }

                if (col.EliteBossDamageBonusFraction > 0m && IsEliteOrBossCombat(runState))
                {
                    nonAttackMult *= (1m + col.EliteBossDamageBonusFraction);
                }
            }

            return nonAttackMult;
        }

        return 1m;
    }

    public override decimal ModifyDamageCap(
        Creature? target,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (!IsEnemyAttackDamage(target, props, dealer, cardSource)) return decimal.MaxValue;

        IRunState? runState = target?.CombatState?.RunState ?? CurrentRunState;
        if (runState == null || !Entry.TryGetRunConfig(runState, out DifficultyRunConfig config))
        {
            return decimal.MaxValue;
        }

        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        return ShouldApplySingleHitCap(runState, config, contracts)
            ? GetEffectiveSingleHitCap(config, contracts, target)
            : decimal.MaxValue;
    }

    // === 多人「獵殺標記」：將全體敵方攻擊重定向集中打向被標記玩家 ===
    public override Task BeforeAttack(AttackCommand command)
    {
        if (command.Attacker?.Side != CombatSide.Enemy || command.TargetSide != CombatSide.Player)
        {
            return Task.CompletedTask;
        }

        ICombatState? combatState = command.Attacker.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null || combatState.PlayerCreatures.Count < 2)
        {
            return Task.CompletedTask;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            !contracts.HasFocusHunt)
        {
            return Task.CompletedTask;
        }

        Creature? hunted = combatState.PlayerCreatures
            .FirstOrDefault(c => c.IsAlive && c.GetPower<HuntedTargetPower>() != null);
        if (hunted == null)
        {
            return Task.CompletedTask;
        }

        AttackCmdSingleTargetProp?.SetValue(command, hunted);
        AttackCmdCombatStateField?.SetValue(command, null);

        return Task.CompletedTask;
    }

    // === 敵方章節格擋縮放 ＋ 玩家護盾縮放（秘密作戰 / 分解 / 協同戰術：備戰） ===
    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        IRunState? runState = target?.CombatState?.RunState ?? CurrentRunState;
        if (runState == null) return 1m;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        if (IsEnemyBlockGain(target, cardSource))
        {
            decimal contractBlockBonus = contracts?.ExtraEnemyBlockBonusFraction ?? 0m;
            if (runState.CurrentActIndex <= 0 && contractBlockBonus <= 0m) return 1m;
            return DifficultyMath.CalculateActMultiplier(
                runState.CurrentActIndex,
                config.BlockBonusBp,
                maxMultiplierBp: 0,
                extraContractBonus: contractBlockBonus);
        }

        if (target?.Side == CombatSide.Player)
        {
            decimal blkMult = GetEffectivePlayerBlockMultiplier(config, contracts, target);
            if (contracts != null && contracts.Sami.Enabled)
            {
                if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e2", out _))
                {
                    blkMult *= 1.30m;
                }
                if (target.Player != null)
                {
                    CollectibleAggregate pCol = contracts.GetPlayerCollectibles(target.Player.NetId);
                    if (pCol.SamiBonusPerParadigmFraction > 0m)
                    {
                        int totalLv = SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami);
                        if (totalLv > 0) blkMult *= (1m + (pCol.SamiBonusPerParadigmFraction * totalLv));
                    }
                }
            }
            return blkMult;
        }

        return 1m;
    }

    // === 目標：絕密作戰（小盾減甲、大盾 ≥12 加甲） ＋ 收藏品「白英花」（每回合首盾 +5） ===
    public override decimal ModifyBlockAdditive(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target == null || !target.IsPlayer || target.IsPet || cardSource == null || block <= 0m)
        {
            return 0m;
        }

        IRunState? runState = target.CombatState?.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return 0m;
        }

        decimal additive = 0m;

        if (contracts.TopSecretFlatBlockPenalty > 0)
        {
            additive += (!contracts.AbyssModeActive && block >= 9m)
                ? contracts.TopSecretFlatBlockPenalty
                : -contracts.TopSecretFlatBlockPenalty;
        }

        if (target.Player != null && !_firstBlockUsedThisTurn.Contains(target.Player.NetId))
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(target.Player.NetId);
            if (col.FirstBlockPerTurnBonus > 0)
            {
                additive += col.FirstBlockPerTurnBonus;
            }
        }

        return additive;
    }

    public override async Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource)
    {
        if (creature == null || !creature.IsPlayer || creature.IsPet || creature.Player == null || amount <= 0m)
        {
            return;
        }

        if (cardSource != null)
        {
            _firstBlockUsedThisTurn.Add(creature.Player.NetId);
        }

        // 協同：盾陣聯防 — 獲得卡牌／能力護甲時，血量比例最低的 1 名其他存活隊友同步分得 30%/25% 護甲
        if (_sharingPhalanxBlock || (cardSource == null && props.HasFlag(ValueProp.Unpowered)))
        {
            return;
        }

        ICombatState? combatState = creature.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null || combatState.PlayerCreatures.Count < 2)
        {
            return;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.PhalanxShareFraction <= 0m)
        {
            return;
        }

        Creature? lowestAlly = combatState.PlayerCreatures
            .Where(c => c != creature && c.IsAlive && !c.IsPet && c.Player != null)
            .OrderBy(c => (decimal)c.CurrentHp / Math.Max(1, c.MaxHp))
            .ThenBy(c => c.Player!.NetId)
            .FirstOrDefault();

        if (lowestAlly == null)
        {
            return;
        }

        decimal shared = Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * contracts.PhalanxShareFraction));
        _sharingPhalanxBlock = true;
        try
        {
            await CreatureCmd.GainBlock(lowestAlly, shared, ValueProp.Unpowered, null, fast: true);
        }
        finally
        {
            _sharingPhalanxBlock = false;
        }
    }

    // === 隊友陣亡觸發（獵殺標記／陣亡狂潮） ＋ 敵方陣亡觸發（血騎士：沸血每死 1 敵友其餘 +3 力量） ===
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature == null || !creature.IsDead)
        {
            return;
        }

        // 血騎士：沸血 — 每死去一名敵方友軍，場上其餘存活敵人獲得 +3 力量
        if (creature.Side == CombatSide.Enemy)
        {
            ICombatState? enemyCs = creature.CombatState ?? CurrentCombatState;
            IRunState? enemyRs = enemyCs?.RunState ?? CurrentRunState;
            if (enemyCs != null && enemyRs != null &&
                Entry.TryGetContractState(enemyRs, out ContractRunState? enemyContracts) &&
                enemyContracts is { EnemyDeathAllyStrength: > 0 })
            {
                var remainingEnemies = enemyCs.HittableEnemies.Where(e => e.IsAlive && e != creature).ToList();
                if (remainingEnemies.Count > 0)
                {
                    await PowerCmd.Apply<StrengthPower>(choiceContext, remainingEnemies, enemyContracts.EnemyDeathAllyStrength, null, null);
                }
            }

            return;
        }

        // 僅對「真正的玩家本體」陣亡觸發，排除亡靈法師骨僕 Osty 等玩家側召喚物 (Pet) 被擊破時誤觸發
        if (!creature.IsPlayer ||
            creature.IsPet ||
            creature.Player == null)
        {
            return;
        }

        ICombatState? combatState = creature.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null || !combatState.PlayerCreatures.Contains(creature))
        {
            return;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

        bool wasHuntedTarget = contracts.HasFocusHunt &&
            (creature.GetPower<HuntedTargetPower>() != null ||
             (creature.Player != null && _currentHuntedNetId != 0 && creature.Player.NetId == _currentHuntedNetId));

        if (wasHuntedTarget)
        {
            _currentHuntedNetId = 0;
            if (contracts.FocusHuntDeathEnemyStrength > 0)
            {
                await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, contracts.FocusHuntDeathEnemyStrength, null, null);
            }

            if (contracts.FocusHuntDeathEnemyBlock > 0)
            {
                int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
                decimal scaledBlock = contracts.FocusHuntDeathEnemyBlock * playerCount;
                foreach (Creature enemy in aliveEnemies)
                {
                    await CreatureCmd.GainBlock(enemy, scaledBlock, ValueProp.Unpowered, null, fast: true);
                }
            }
        }

        if (contracts.TeammateDeathEnemyHealFraction > 0m)
        {
            foreach (Creature enemy in aliveEnemies)
            {
                decimal heal = Math.Max(1m, DifficultyMath.RoundAwayFromZero(enemy.MaxHp * contracts.TeammateDeathEnemyHealFraction));
                await CreatureCmd.Heal(enemy, heal);
            }
        }

        if (contracts.TeammateDeathEnemyStrength > 0)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, contracts.TeammateDeathEnemyStrength, null, null);
        }
    }

    // === 目標：最後防線（玩家受破甲傷敵人強化） ＋ 收藏品「國王的護戒」（首破甲反盾＋施虛弱） ===
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == null || !target.IsPlayer || target.IsPet || dealer?.Side != CombatSide.Enemy || result.UnblockedDamage <= 0)
        {
            return;
        }

        ICombatState? combatState = target.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        // 「國王的護戒」：【需生命 ≤50%】每回合首次受敵方破甲傷時立刻補甲並對攻擊者施加虛弱
        if (target.Player != null &&
            target.IsAlive &&
            CollectibleAggregate.IsLowHpActive(target.CurrentHp, target.MaxHp) &&
            !_guardRingUsedThisTurn.Contains(target.Player.NetId))
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(target.Player.NetId);
            if (col.GuardRingBlock > 0 || col.GuardRingWeak > 0)
            {
                _guardRingUsedThisTurn.Add(target.Player.NetId);
                if (col.GuardRingBlock > 0)
                {
                    await CreatureCmd.GainBlock(target, col.GuardRingBlock, ValueProp.Unpowered, null, fast: true);
                }

                if (col.GuardRingWeak > 0 && dealer.IsAlive)
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, dealer, col.GuardRingWeak, target, null);
                }
            }
        }

        // 「復仇者」：每場戰鬥承受敵方破甲傷害時永久 +1 力量（每回合最多觸發 2 次）
        if (target.Player != null && target.IsAlive)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(target.Player.NetId);
            if (col.AvengerHitGainStrength > 0)
            {
                int hits = _avengerHitsThisTurn.GetValueOrDefault(target.Player.NetId);
                if (hits < 2)
                {
                    _avengerHitsThisTurn[target.Player.NetId] = hits + 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, target, col.AvengerHitGainStrength, target, null);
                }
            }
        }

        // 協同：戰線連坐 — 任一隊友遭破甲時全體存活敵人 +1 力量（每隊友每回合最多 1 次）；Lv.2 首次破甲往全隊棄牌堆塞入 1 張暈眩
        if (combatState.PlayerCreatures.Count >= 2 &&
            (contracts.SquadBreachEnemyStrength > 0 || contracts.SquadBreachDazedCount > 0))
        {
            _squadAnyBreachLastRound = true;
            if (contracts.SquadBreachEnemyStrength > 0 &&
                target.Player != null &&
                _squadBreachedPlayersThisTurn.Add(target.Player.NetId))
            {
                var breachEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
                if (breachEnemies.Count > 0)
                {
                    await PowerCmd.Apply<StrengthPower>(choiceContext, breachEnemies, contracts.SquadBreachEnemyStrength, null, null);
                }
            }

            if (contracts.SquadBreachDazedCount > 0 && !_squadBreachedDazedThisTurn)
            {
                _squadBreachedDazedThisTurn = true;
                foreach (Creature ally in combatState.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet))
                {
                    await CardPileCmd.AddToCombatAndPreview<Dazed>(
                        ally,
                        PileType.Discard,
                        contracts.SquadBreachDazedCount,
                        null,
                        CardPilePosition.Bottom);
                }
            }
        }

        // 深溟：硬殼與利齒 — 敵人造成未被格擋（破甲）傷害時，攻擊者額外獲得 +1 層荊棘
        if (contracts.EnemyUnblockedHitGainThorns > 0 && dealer.IsAlive)
        {
            await PowerCmd.Apply<ThornsPower>(choiceContext, dealer, contracts.EnemyUnblockedHitGainThorns, dealer, null);
        }

        if (contracts.LastLinePenaltyStrength <= 0 && contracts.LastLinePenaltyBlock <= 0)
        {
            goto SamiCollapseHitTrack;
        }

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) goto SamiCollapseHitTrack;

        if (contracts.LastLinePenaltyStrength > 0)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, contracts.LastLinePenaltyStrength, null, null);
        }

        if (contracts.LastLinePenaltyBlock > 0)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            decimal gain = contracts.LastLinePenaltyBlock * playerCount;
            foreach (Creature enemy in aliveEnemies)
            {
                await CreatureCmd.GainBlock(enemy, gain, ValueProp.Unpowered, null, fast: true);
            }
        }

    SamiCollapseHitTrack:
        // 【異格】目標：赤紅鋒刃 — 敵方造成破甲傷害時額外附加 1 層易傷！
        if (contracts.Sami.IsAlterSigned("enemy_start_str") && target.IsAlive)
        {
            await PowerCmd.Apply<VulnerablePower>(choiceContext, target, 1, dealer, null);
        }

        // === ❄️ 探索者的銀凇止境：戰鬥中承受破甲損血累計計數 → 達標自動推進坍縮值 +1 與抽取範式！ ===
        if (contracts.Sami.Enabled && runState is RunState concreteSamiHit && Entry.IsAuthoritativeHost())
        {
            SamiCollapseTransition? tr = null;
            Entry.ContractState.Modify(concreteSamiHit, s =>
            {
                int seed = DeterministicHash.Combine(concreteSamiHit.Rng.StringSeed, concreteSamiHit.TotalFloor, s.Sami.CollapseValue, s.Sami.DamageHitCounter, "hit_collapse");
                tr = SamiCollapseEngine.RecordPlayerUnblockedHit(s.Sami, concreteSamiHit.Players.Count, seed);
                if (tr != null && s.Sami.HasParadigm(SamiDlcCatalog.ParadigmDominion))
                {
                    SamiCollapseEngine.EnsureDominionMapCoords(s.Sami, concreteSamiHit.Map, concreteSamiHit.CurrentActIndex, concreteSamiHit.CurrentMapCoord?.row ?? -1, seed ^ 0x3A21);
                }
            });

            if (tr != null)
            {
                ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(concreteSamiHit));
                await SyncConvergenceMaxHpAsync(concreteSamiHit);
                SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(tr);
                SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                DifficultyHudPanel.RefreshActive();
            }
        }
    }

    // === ❄️ 藏品「潰決之手」（≤15% 生命非 Boss 斬殺）與「復還之手」（首次致命傷鎖血回 35% 血＋15 甲） ===
    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer?.Side != CombatSide.Player || target?.Side != CombatSide.Enemy || !target.IsAlive || target.MaxHp <= 0)
        {
            return;
        }

        Player? owner = ResolveOwningPlayer(dealer);
        IRunState? runState = owner?.RunState ?? CurrentRunState;
        if (owner == null || runState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null) return;

        // 【異格】源石環境：超臨界活性 — 任一敵人（含 Boss）首次跌破 50% 血量時立刻獲得 10×人數 護甲！
        if (contracts.Sami.IsAlterSigned("enemy_hp") &&
            target.CurrentHp * 2 <= target.MaxHp &&
            target.CombatId.HasValue &&
            _supercriticalShieldedEnemyIds.Add(target.CombatId.Value))
        {
            int pCount = Math.Max(1, runState.Players.Count);
            await CreatureCmd.GainBlock(target, 10 * pCount, ValueProp.Unpowered, null, fast: true);
        }

        // 「破滅之手」斬殺效果明確排除 Boss 房
        bool isBossRoom = runState.CurrentRoom is CombatRoom cr && cr.RoomType == RoomType.Boss;
        if (isBossRoom) return;

        CollectibleAggregate col = contracts.GetPlayerCollectibles(owner.NetId);
        if (col.ExecuteNonBossHpFraction > 0m && target.CurrentHp <= target.MaxHp * col.ExecuteNonBossHpFraction)
        {
            await CreatureCmd.Kill(target);
        }
    }

    public override bool ShouldDieLate(Creature creature)
    {
        if (creature == null || !creature.IsPlayer || creature.IsPet || creature.Player == null) return true;
        IRunState? runState = creature.Player.RunState ?? CurrentRunState;
        if (runState == null || !Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null) return true;

        CollectibleAggregate col = contracts.GetPlayerCollectibles(creature.Player.NetId);
        if (col.CheatDeathHealFraction > 0m && !_handOfReturnUsedThisCombat.Contains(creature.Player.NetId))
        {
            return false;
        }

        return true;
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature == null || !creature.IsPlayer || creature.IsPet || creature.Player == null) return;
        IRunState? runState = creature.Player.RunState ?? CurrentRunState;
        if (runState == null || !Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null) return;

        CollectibleAggregate col = contracts.GetPlayerCollectibles(creature.Player.NetId);
        if (col.CheatDeathHealFraction > 0m && _handOfReturnUsedThisCombat.Add(creature.Player.NetId))
        {
            int healAmt = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(creature.MaxHp * col.CheatDeathHealFraction));
            creature.SetCurrentHpInternal(Math.Min(creature.MaxHp, Math.Max(1, healAmt)));
            await CreatureCmd.GainBlock(creature, 15m, ValueProp.Unpowered, null, fast: true);
        }
    }

}
