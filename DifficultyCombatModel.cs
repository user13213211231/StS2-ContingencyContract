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
public sealed class DifficultyCombatModel : HookedSingletonModel
{
    private sealed record CombatErosionSnapshot(int OriginalMaxHp, int AppliedMaxHp, int SuppressedHp);

    private static DifficultyCombatModel? _instance;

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
        _instance._playerTurnActive = false;
    }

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
    /// 同步「趨同性消耗／缺失」的最大生命上限扣除與回補（坍縮值下降時 1:1 回補生命上限！）。
    /// </summary>
    public static async Task SyncConvergenceMaxHpAsync(RunState runState)
    {
        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null || !contracts.Sami.Enabled)
        {
            return;
        }

        int desiredLoss = SamiCollapseEngine.CalculateDesiredConvergenceMaxHpLoss(contracts.Sami);
        int appliedLoss = contracts.Sami.ConvergenceAppliedMaxHpLoss;
        int delta = desiredLoss - appliedLoss;
        if (delta == 0) return;

        ContractRewardExecutor.IsGrantingReward = true;
        try
        {
            foreach (Player p in runState.Players)
            {
                if (!p.Creature.IsAlive) continue;
                if (delta > 0)
                {
                    int minFloor = Math.Max(10, p.Creature.MaxHp / 5);
                    int nextMax = Math.Max(minFloor, p.Creature.MaxHp - delta);
                    p.Creature.SetMaxHpInternal(nextMax);
                    if (p.Creature.CurrentHp > nextMax)
                    {
                        p.Creature.SetCurrentHpInternal(nextMax);
                    }
                }
                else
                {
                    await CreatureCmd.GainMaxHp(p.Creature, -delta);
                }
            }

            Entry.ContractState.Modify(runState, s => s.Sami.ConvergenceAppliedMaxHpLoss = desiredLoss);
        }
        finally
        {
            ContractRewardExecutor.IsGrantingReward = false;
        }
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

    private static async Task ApplyPowerByTypeAsync(
        PlayerChoiceContext choiceContext,
        Type powerType,
        IEnumerable<Creature> targets,
        int amount)
    {
        if (amount <= 0 || GenericApplyManyMethod == null || !typeof(PowerModel).IsAssignableFrom(powerType))
        {
            return;
        }

        try
        {
            MethodInfo closed = GenericApplyManyMethod.MakeGenericMethod(powerType);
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

        Traverse trav = Traverse.Create(command);
        trav.Property(nameof(AttackCommand.SingleTarget)).SetValue(hunted);
        trav.Field("_combatState").SetValue(null);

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

    // === 目標：戰略調度（限制每回合可打出的能力牌 / 技能牌次數） ===
    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (card == null || !card.IsMutable || card.Owner == null) return true;
        IRunState? runState = card.Owner.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return true;
        }

        ulong netId = card.Owner.NetId;

        if (card.Type == CardType.Power && contracts.MaxPowerCardsPerTurn > 0)
        {
            _powerCardsPlayedThisTurn.TryGetValue(netId, out int playedPowers);
            if (playedPowers >= contracts.MaxPowerCardsPerTurn)
            {
                return false;
            }
        }

        if (card.Type == CardType.Skill && contracts.MaxSkillCardsPerTurn > 0)
        {
            _skillCardsPlayedThisTurn.TryGetValue(netId, out int playedSkills);
            if (playedSkills >= contracts.MaxSkillCardsPerTurn)
            {
                return false;
            }
        }

        return true;
    }

    // === 紀錄本回合能力／技能牌次數 ＋ 收藏品（綠葉菜罐頭 / 轟鳴之手 / 鏽刃·突襲 / 老蒲扇） ===
    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card == null || !card.IsMutable || card.Owner == null) return Task.CompletedTask;

        ulong netId = card.Owner.NetId;

        if (card.Type == CardType.Power)
        {
            _powerCardsPlayedThisTurn[netId] = _powerCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }
        else if (card.Type == CardType.Skill)
        {
            _skillCardsPlayedThisTurn[netId] = _skillCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }

        if (!_cardTypesPlayedThisTurn.TryGetValue(netId, out HashSet<CardType>? seenTypes))
        {
            seenTypes = [];
            _cardTypesPlayedThisTurn[netId] = seenTypes;
        }
        seenTypes.Add(card.Type);

        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card == null || !card.IsMutable) return;
        Player? owner = card.Owner;
        if (owner == null || !owner.Creature.IsAlive) return;

        IRunState? runState = owner.RunState ?? CurrentRunState;
        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        // 坍縮範式「氣壓異常 / 氣壓失序」已移除第 4 張牌正回饋，僅保留抽牌減少效果。

        // 目標：戰略調度 — 觸發單回合能力／技能上限當下，立刻回復能量並抽牌（每回合限 1 次）
        if ((contracts.StrategicDispatchTriggerEnergy > 0 || contracts.StrategicDispatchTriggerDraw > 0) &&
            !_strategicDispatchRewardedThisTurn.Contains(owner.NetId))
        {
            bool hitPowerCap = card.Type == CardType.Power &&
                               contracts.MaxPowerCardsPerTurn > 0 &&
                               _powerCardsPlayedThisTurn.GetValueOrDefault(owner.NetId) >= contracts.MaxPowerCardsPerTurn;
            bool hitSkillCap = card.Type == CardType.Skill &&
                               contracts.MaxSkillCardsPerTurn > 0 &&
                               _skillCardsPlayedThisTurn.GetValueOrDefault(owner.NetId) >= contracts.MaxSkillCardsPerTurn;

            if (hitPowerCap || hitSkillCap)
            {
                _strategicDispatchRewardedThisTurn.Add(owner.NetId);
                if (contracts.StrategicDispatchTriggerEnergy > 0)
                {
                    await PlayerCmd.GainEnergy(contracts.StrategicDispatchTriggerEnergy, owner);
                }

                if (contracts.StrategicDispatchTriggerDraw > 0)
                {
                    await CardPileCmd.Draw(choiceContext, contracts.StrategicDispatchTriggerDraw, owner);
                }
            }
        }

        // 源石環境：目的性侵蝕 — 打出能力牌時敵方獲甲與力量，玩家立刻回復能量
        if (card.Type == CardType.Power &&
            (contracts.TargetedErosionEnemyBlock > 0 || contracts.TargetedErosionEnemyStrength > 0 || contracts.TargetedErosionPlayerEnergy > 0))
        {
            CombatState? cs = CurrentCombatState;
            if (cs != null)
            {
                int pCount = Math.Max(1, cs.PlayerCreatures.Count);
                var aliveEnemies = cs.HittableEnemies.Where(e => e.IsAlive).ToList();
                if (aliveEnemies.Count > 0)
                {
                    if (contracts.TargetedErosionEnemyBlock > 0)
                    {
                        decimal gainBlk = contracts.TargetedErosionEnemyBlock * pCount;
                        foreach (Creature enemy in aliveEnemies)
                        {
                            await CreatureCmd.GainBlock(enemy, gainBlk, ValueProp.Unpowered, null, fast: true);
                        }
                    }

                    if (contracts.TargetedErosionEnemyStrength > 0)
                    {
                        await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, contracts.TargetedErosionEnemyStrength, null, null);
                    }
                }
            }

            if (contracts.TargetedErosionPlayerEnergy > 0)
            {
                await PlayerCmd.GainEnergy(contracts.TargetedErosionPlayerEnergy, owner);
            }
        }

        CollectibleAggregate col = contracts.GetPlayerCollectibles(owner.NetId);
        if (col.OwnedCount <= 0) return;

        // 敘拉古人的憤怒：每回合首次實際花費 ≥2 點能量出牌時，回復能量並抽牌
        if ((col.HighCostFirstCardEnergy > 0 || col.HighCostFirstCardDraw > 0) &&
            cardPlay != null &&
            cardPlay.Resources.EnergySpent >= 2 &&
            _highCostTriggeredThisTurn.Add(owner.NetId))
        {
            if (col.HighCostFirstCardEnergy > 0)
            {
                await PlayerCmd.GainEnergy(col.HighCostFirstCardEnergy, owner);
            }

            if (col.HighCostFirstCardDraw > 0)
            {
                await CardPileCmd.Draw(choiceContext, col.HighCostFirstCardDraw, owner);
            }
        }

        // 皇帝的收藏：每打出 1 張能力牌對全體敵人造成非攻擊直傷並獲得護甲
        if (card.Type == CardType.Power)
        {
            int powerCount = _powersPlayedThisCombat.GetValueOrDefault(owner.NetId) + 1;
            _powersPlayedThisCombat[owner.NetId] = powerCount;

            if (col.PowerPlayAoeDamage > 0 || col.PowerPlayBlock > 0)
            {
                if (col.PowerPlayAoeDamage > 0 && CurrentCombatState != null)
                {
                    var aliveEnemies = CurrentCombatState.HittableEnemies.Where(e => e.IsAlive).ToList();
                    if (aliveEnemies.Count > 0)
                    {
                        await CreatureCmd.Damage(choiceContext, aliveEnemies, col.PowerPlayAoeDamage, ValueProp.Unpowered, owner.Creature);
                    }
                }

                if (col.PowerPlayBlock > 0 && owner.Creature.IsAlive)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.PowerPlayBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            // 「聖城之擁」：每場戰鬥前 2 張能力牌賦予 1 層人工製品與 +8 護甲
            if (powerCount <= 2 && (col.FirstTwoPowersArtifact > 0 || col.FirstTwoPowersBlock > 0) && owner.Creature.IsAlive)
            {
                if (col.FirstTwoPowersArtifact > 0)
                {
                    await PowerCmd.Apply<ArtifactPower>(choiceContext, owner.Creature, col.FirstTwoPowersArtifact, null, null);
                }

                if (col.FirstTwoPowersBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.FirstTwoPowersBlock, ValueProp.Unpowered, null, fast: true);
                }
            }
        }

        if (card.Type == CardType.Skill)
        {
            int skillCount = _skillCardsPlayedThisTurn.GetValueOrDefault(owner.NetId);

            // 「法術殺手」：每回合打出第 2 張技能牌對全體敵人造成 6 點非攻擊傷害
            if (col.SecondSkillAoeDamage > 0 && skillCount == 2 && CurrentCombatState != null)
            {
                var aliveEnemies = CurrentCombatState.HittableEnemies.Where(e => e.IsAlive).ToList();
                if (aliveEnemies.Count > 0)
                {
                    await CreatureCmd.Damage(choiceContext, aliveEnemies, col.SecondSkillAoeDamage, ValueProp.Unpowered, owner.Creature);
                }
            }

            // 斷杖·織法者：每回合每打出 3 張技能牌，獲得 8 護甲並抽 1 張牌
            if ((col.Every3SkillsBlock > 0 || col.Every3SkillsDraw > 0) && skillCount > 0 && skillCount % 3 == 0 && owner.Creature.IsAlive)
            {
                if (col.Every3SkillsBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.Every3SkillsBlock, ValueProp.Unpowered, null, fast: true);
                }

                if (col.Every3SkillsDraw > 0)
                {
                    await CardPileCmd.Draw(choiceContext, col.Every3SkillsDraw, owner);
                }
            }
        }

        // 綠葉菜罐頭：打出技能牌蓄勢，打出攻擊牌後消耗
        if (col.SkillBoostNextAttackFraction > 0m)
        {
            if (card.Type == CardType.Skill)
            {
                _skillBoostReadyPlayers.Add(owner.NetId);
            }
            else if (card.Type == CardType.Attack)
            {
                _skillBoostReadyPlayers.Remove(owner.NetId);
            }
        }

        if (card.Type == CardType.Attack)
        {
            // 轟鳴之手：每場戰鬥每打出 3 張攻擊牌獲得力量
            if (col.StrengthPer3Attacks > 0)
            {
                int count = _attacksPlayedThisCombat.GetValueOrDefault(owner.NetId) + 1;
                _attacksPlayedThisCombat[owner.NetId] = count;
                if (count % 3 == 0)
                {
                    await PowerCmd.Apply<StrengthPower>(choiceContext, owner.Creature, col.StrengthPer3Attacks, null, null);
                }
            }

            // 鏽刃-神力：第 1 回合每打出 1 張攻擊牌獲得護甲
            if (col.FirstTurnAttackGrantBlock > 0 && (CurrentCombatState?.RoundNumber ?? 1) == 1)
            {
                await CreatureCmd.GainBlock(owner.Creature, col.FirstTurnAttackGrantBlock, ValueProp.Unpowered, null, fast: true);
            }

            // 漆黑的舞鞋：每打出 1 張攻擊牌獲得 2 點護甲
            if (col.AttackPlayGrantBlock > 0)
            {
                await CreatureCmd.GainBlock(owner.Creature, col.AttackPlayGrantBlock, ValueProp.Unpowered, null, fast: true);
            }
        }
    }

    // === 每回合基礎能量上限：協同戰術：技巧（+1） ＋ 收藏品（國王的延伸 / 國王套裝 ≥2 件） ===
    public override decimal ModifyMaxEnergy(Player player, decimal amount)
    {
        IRunState? runState = player?.RunState ?? CurrentRunState;
        if (runState == null) return amount;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        decimal result = amount;
        if (config != null && config.HasSupport(SupportContractCatalog.TacticsId))
        {
            result += 1m;
        }

        if (player != null && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            result += col.GetEffectiveMaxEnergyBonus(
                player.Creature.CurrentHp,
                player.Creature.MaxHp,
                contracts.NormalCombatWins,
                contracts.EliteCombatWins,
                contracts.BossCombatWins);
        }

        return result;
    }

    /// <summary>
    /// 多階段 Boss 死亡復活不掉 Buff：敵方所有的增益狀態（Buff，包含危機合約與終極協議狀態）在死亡階段轉換時不被移除！
    /// </summary>
    public override bool ShouldPowerBeRemovedOnDeath(PowerModel power)
    {
        if (power?.Owner?.Side == CombatSide.Enemy && power.Type == PowerType.Buff)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// 若多階段 Boss 或召喚物在戰鬥中途以全新 Creature 實例登場，自動補上本場危機合約的敵方強化狀態！
    /// </summary>
    public override async Task AfterCreatureAddedToCombat(Creature creature)
    {
        if (creature == null || creature.Side != CombatSide.Enemy || !creature.IsAlive)
        {
            return;
        }

        uint cid = creature.CombatId ?? 0u;
        if (cid != 0u && !_contractBuffedEnemyIds.Add(cid))
        {
            return;
        }

        IRunState? runState = creature.CombatState?.RunState ?? CurrentRunState ?? RunManager.Instance?.DebugOnlyGetState();
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.SelectedTagIds.Count == 0)
        {
            return;
        }

        var choiceContext = new BlockingPlayerChoiceContext();
        int playerCount = Math.Max(1, creature.CombatState?.PlayerCreatures.Count ?? runState.Players.Count);
        Creature[] singleList = [creature];

        if (contracts.EnemyStartBlock > 0)
        {
            await CreatureCmd.GainBlock(creature, contracts.EnemyStartBlock * playerCount, ValueProp.Unpowered, null, fast: true);
        }

        foreach (ContractPowerGrant grant in contracts.GetEnemyStartPowers())
        {
            await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, singleList, grant.Amount);
        }

        int deflectionStacks = contracts.GetEffectiveDeflectionFieldStacks(playerCount);
        if (deflectionStacks > 0)
        {
            await PowerCmd.Apply<DeflectionFieldPower>(choiceContext, creature, deflectionStacks, null, null);
        }

        if (contracts.VolatileSlugDeathDamage > 0)
        {
            await PowerCmd.Apply<VolatileSlugPower>(choiceContext, creature, contracts.VolatileSlugDeathDamage, null, null);
        }

        if (contracts.ManfredDodgeActive)
        {
            int manfredLayers = playerCount >= 3 ? 2 : 1;
            await PowerCmd.Apply<MilitaryTrainingPower>(choiceContext, creature, manfredLayers, null, null);
        }
    }

    // === 戰鬥開場：敵我狀態、源石環境：侵蝕、協同戰術：備戰、詞條開戰護甲與收藏品開戰特效 ===
    public override async Task BeforeCombatStartLate()
    {
        _currentHuntedNetId = 0;
        _erosionSnapshots.Clear();
        _attacksPlayedThisCombat.Clear();
        _zeroEnergyBonusDrawNextTurn.Clear();
        _contractBuffedEnemyIds.Clear();
        MechaLockdownCardTracker.Clear();
        MultiHitOverloadTracker.Clear();
        SamiCardEffectTracker.Clear();
        _handOfReturnUsedThisCombat.Clear();
        _supercriticalShieldedEnemyIds.Clear();
        _emotionalEntitySpawnedThisCombat = false;
        ResetTurnCardCounters();

        IRunState? runState = CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        // 若隊伍剛踏入已烙印密文板的地圖節點且尚未於 AfterRoomEntered 消費，於開戰前立刻消費並套用！
        if (runState is RunState concretePreCombat &&
            Entry.IsAuthoritativeHost() &&
            concretePreCombat.CurrentMapCoord is { } preCoord &&
            Entry.TryGetContractState(concretePreCombat, out ContractRunState? preContracts) &&
            preContracts is { Sami.Enabled: true })
        {
            List<string> preStamps = [];
            Entry.ContractState.Modify(concretePreCombat, st =>
            {
                preStamps = SamiCollapseEngine.ConsumeDeclaredNodeEffects(st.Sami, preCoord);
            });
            if (preStamps.Count > 0)
            {
                await SamiFoldartalOverlay.ApplyMapNodeFoldartalStampsAsync(concretePreCombat, preStamps);
            }
        }

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        var choiceContext = new ThrowingPlayerChoiceContext();

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        var enemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (enemies.Count > 0 && contracts != null)
        {
            foreach (Creature e in enemies)
            {
                if (e.CombatId.HasValue) _contractBuffedEnemyIds.Add(e.CombatId.Value);
            }
            if (contracts.EnemyStartBlock > 0)
            {
                decimal scaledStartBlock = contracts.EnemyStartBlock * playerCount;
                foreach (Creature enemy in enemies)
                {
                    await CreatureCmd.GainBlock(enemy, scaledStartBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            foreach (ContractPowerGrant grant in contracts.GetEnemyStartPowers())
            {
                await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, enemies, grant.Amount);
            }

            // 目標：偏折力場 — 依玩家人數動態增加總層數（單人 5/8，每多 1 人 +2/+3）
            int deflectionStacks = contracts.GetEffectiveDeflectionFieldStacks(playerCount);
            if (deflectionStacks > 0)
            {
                await PowerCmd.Apply<DeflectionFieldPower>(choiceContext, enemies, deflectionStacks, null, null);
            }

            // 復仇：火與鋼 / 自在：破桎而出 / 霜星：永凍寒潮 — 單一核心敵人賦予（多怪戰盡量分散至不同高血量敵人）
            var assignedApexCores = new HashSet<Creature>();
            Creature PickCoreEnemy(int salt)
            {
                var pool = enemies.Where(e => !assignedApexCores.Contains(e)).ToList();
                if (pool.Count == 0) pool = enemies;
                int maxHp = pool.Max(e => e.MaxHp);
                var topHp = pool.Where(e => e.MaxHp == maxHp).ToList();
                var rng = new Random(unchecked((runState.TotalFloor * 7919) ^ (enemies.Count * 131) ^ salt));
                Creature chosen = topHp[rng.Next(topHp.Count)];
                assignedApexCores.Add(chosen);
                return chosen;
            }

            if (contracts.FireAndSteelSingleTargetPercent > 0)
            {
                Creature steelTarget = PickCoreEnemy(0x3F29);
                await PowerCmd.Apply<ArtifactPower>(choiceContext, steelTarget, 1, null, null);
                await PowerCmd.Apply<FireAndSteelPower>(choiceContext, steelTarget, contracts.FireAndSteelSingleTargetPercent, null, null);
            }

            if (contracts.ApexZizaiSingleTargetBlock > 0)
            {
                Creature zizaiTarget = PickCoreEnemy(0x6B41);
                await PowerCmd.Apply<ApexZizaiPower>(choiceContext, zizaiTarget, contracts.ApexZizaiSingleTargetBlock, null, null);
            }

            if (contracts.FrostNovaSingleTargetBlock > 0)
            {
                Creature frostTarget = PickCoreEnemy(0x9C13);
                await PowerCmd.Apply<FrostNovaPower>(choiceContext, frostTarget, contracts.FrostNovaSingleTargetBlock, null, null);
            }

            // === ❄️ 銀凇止境 DLC：四大結局 Boss 終極協議（若正在直面對應本尊 Boss 則避免重複疊加同一狀態） ===
            bool isFightingSamiWillBoss = enemies.Any(e => e.Monster is SamiWillBossMonster);
            if (contracts.SamiWillActive && !isFightingSamiWillBoss)
            {
                Creature willTarget = PickCoreEnemy(0x1A41);
                int amt = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiWillId) ? 2 : 1;
                await PowerCmd.Apply<SamiWillIceWallPower>(choiceContext, willTarget, amt, null, null);
            }

            if (contracts.SamiEntropyActive)
            {
                Creature entTarget = PickCoreEnemy(0x2B52);
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiEntropyId);
                await PowerCmd.Apply<SamiEntropyTreeScarPower>(choiceContext, entTarget, alter ? 2 : 1, null, null);
                await PowerCmd.Apply<StrengthPower>(choiceContext, entTarget, alter ? 4 : 2, null, null);
                await CreatureCmd.GainBlock(entTarget, (alter ? 30 : 20) * playerCount, ValueProp.Unpowered, null, fast: true);
            }

            if (contracts.SamiGardenerActive)
            {
                Creature garTarget = PickCoreEnemy(0x3C63);
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiGardenerId);
                int barrierStacks = SamiCollapseEngine.GetGardenerBarrierStacks(playerCount, alter);
                SamiGardenerBarrierPower? bar = await PowerCmd.Apply<SamiGardenerBarrierPower>(choiceContext, garTarget, barrierStacks, null, null);
                if (bar != null)
                {
                    bar.IsAlterVariant = alter;
                }
            }

            if (contracts.SamiSandsActive)
            {
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiSandsId);
                Creature king1 = PickCoreEnemy(0x4D74);
                await PowerCmd.Apply<SamiSandsTwinKingPower>(choiceContext, king1, alter ? 3 : 1, null, null);
                if (enemies.Count >= 2)
                {
                    Creature king2 = PickCoreEnemy(0x5E85);
                    if (king2 != king1)
                    {
                        await PowerCmd.Apply<SamiSandsTwinKingPower>(choiceContext, king2, alter ? 4 : 2, null, null);
                    }
                }
            }

            // === ❄️ 銀凇止境 DLC：坍縮範式開戰機制（情緒實體機率突變、非線性加速、捕獵密文） ===
            if (contracts.Sami.Enabled)
            {
                int emoLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmEmotional);
                if (emoLv > 0)
                {
                    int chance = emoLv >= 2 ? 15 : 10;
                    var emoRng = new Random(HashCode.Combine(runState.Rng.StringSeed, runState.TotalFloor, enemies.Count, "sami_emo"));
                    foreach (Creature enemy in enemies)
                    {
                        if (emoRng.Next(100) < chance)
                        {
                            decimal hpMult = emoLv >= 2 ? 1.70m : 1.45m;
                            int boostedMax = Math.Max(enemy.MaxHp + 1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * hpMult));
                            enemy.SetMaxHpInternal(boostedMax);
                            enemy.SetCurrentHpInternal(boostedMax);
                            await PowerCmd.Apply<StrengthPower>(choiceContext, enemy, emoLv >= 2 ? 2 : 1, null, null);
                            await PowerCmd.Apply<SamiEmotionalEntityPower>(choiceContext, enemy, emoLv, null, null);
                            _emotionalEntitySpawnedThisCombat = true;
                            break; // 每場戰鬥最多出現 1 隻情緒／恐怖實體
                        }
                    }
                }

                int nlLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmNonlinear);
                if (nlLv > 0)
                {
                    await PowerCmd.Apply<SamiNonlinearAccelPower>(choiceContext, enemies, nlLv, null, null);
                }

                if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_b_e3", out _))
                {
                    foreach (Creature enemy in enemies)
                    {
                        int boosted = Math.Max(enemy.MaxHp + 1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * 1.15m));
                        enemy.SetMaxHpInternal(boosted);
                        enemy.SetCurrentHpInternal(boosted);
                    }
                }
            }

            if (contracts.PatriotMarchSingleTargetPercent > 0)
            {
                Creature patriotTarget = PickCoreEnemy(0xA417);
                await PowerCmd.Apply<PatriotMarchPower>(choiceContext, patriotTarget, contracts.PatriotMarchSingleTargetPercent, null, null);
            }

            // 曼弗雷德：提卡茲新生 — 全體獲得 50% 全傷閃避盾（1~2 人 1 層；3 人以上 2 層）
            if (contracts.ManfredDodgeActive)
            {
                int manfredLayers = playerCount >= 3 ? 2 : 1;
                await PowerCmd.Apply<MilitaryTrainingPower>(choiceContext, enemies, manfredLayers, null, null);
            }

            // 尖滅測試：傳令兵指令 ＆ 技術革新（確定性隨機挑出核心單位）
            var pickRng = new Random(unchecked((runState.TotalFloor * 3137) ^ (enemies.Count * 97) ^ 0x5A17));
            Creature? heraldTarget = null;
            if (contracts.HeraldAuraPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    heraldTarget = enemies[pickRng.Next(enemies.Count)];
                    await PowerCmd.Apply<HeraldLeaderPower>(choiceContext, heraldTarget, contracts.HeraldAuraPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.HeraldAuraPercent >= 25 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            if (contracts.RhineEngineerHealPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    var engCandidates = enemies.Where(e => e != heraldTarget).ToList();
                    Creature engTarget = engCandidates.Count > 0
                        ? engCandidates[pickRng.Next(engCandidates.Count)]
                        : enemies[0];
                    await PowerCmd.Apply<RhineEngineerPower>(choiceContext, engTarget, contracts.RhineEngineerHealPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.RhineEngineerHealPercent >= 14 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // 尖滅測試：戰場幽靈 — 多怪戰指定後排 1 隻敵人獲得隱匿單體減傷，單怪戰改獲力量
            if (contracts.BattlefieldGhostPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    Creature ghostTarget = enemies[^1];
                    await PowerCmd.Apply<BattlefieldGhostPower>(choiceContext, ghostTarget, contracts.BattlefieldGhostPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.BattlefieldGhostPercent >= 50 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // PRTS 淬火塵霾：薩卡茲哨兵 — 多怪戰指定 1 隻敵人沉睡警戒（受傷未死即拉警報），單怪戰改獲力量
            if (contracts.SarkazSentinelStrength > 0)
            {
                if (enemies.Count >= 2)
                {
                    var sentinelCandidates = enemies.Where(e => e != heraldTarget).ToList();
                    Creature sentinelTarget = sentinelCandidates.Count > 0
                        ? sentinelCandidates[pickRng.Next(sentinelCandidates.Count)]
                        : enemies[0];
                    await PowerCmd.Apply<SarkazSentinelPower>(choiceContext, sentinelTarget, contracts.SarkazSentinelStrength, null, null);
                }
                else
                {
                    int soloStr = contracts.SarkazSentinelStrength >= 4 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // 源石環境：侵蝕 ＋ 收藏品《大靜謐》— 敵方戰鬥中最大生命直接降低（合計上限 50%）
            decimal collectibleEnemyHpCut = 0m;
            foreach (Creature pc in combatState.PlayerCreatures)
            {
                if (pc.Player != null)
                {
                    decimal cut = contracts.GetPlayerCollectibles(pc.Player.NetId).CombatStartEnemyMaxHpReductionFraction;
                    if (cut > collectibleEnemyHpCut) collectibleEnemyHpCut = cut;
                }
            }

            decimal totalEnemyHpCut = Math.Min(0.50m, contracts.EnemyCombatMaxHpReductionFraction + collectibleEnemyHpCut);
            if (totalEnemyHpCut > 0m)
            {
                decimal enemyKeepRatio = 1m - totalEnemyHpCut;
                foreach (Creature enemy in enemies)
                {
                    int reducedMax = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * enemyKeepRatio));
                    enemy.SetMaxHpInternal(reducedMax);
                    if (enemy.CurrentHp > reducedMax)
                    {
                        enemy.SetCurrentHpInternal(reducedMax);
                    }
                }
            }
        }

        var players = combatState.Creatures
            .Where(c => c.Side == CombatSide.Player && c.Player != null && c.IsAlive)
            .ToList();

        if (players.Count > 0)
        {
            // 源石環境：侵蝕 — 戰鬥中暫時壓低最大生命上限（戰後於 AfterCombatEnd 自動復原）
            if (contracts is { CombatMaxHpReductionFraction: > 0m })
            {
                decimal keepRatio = 1m - contracts.CombatMaxHpReductionFraction;
                foreach (Creature p in players)
                {
                    int origMax = p.MaxHp;
                    int origCur = p.CurrentHp;
                    int cappedMax = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(origMax * keepRatio));
                    int suppressed = Math.Max(0, origCur - cappedMax);

                    _erosionSnapshots[p.Player!.NetId] = new CombatErosionSnapshot(origMax, cappedMax, suppressed);

                    p.SetMaxHpInternal(cappedMax);
                    if (p.CurrentHp > cappedMax)
                    {
                        p.SetCurrentHpInternal(cappedMax);
                    }
                }
            }

            // 協同戰術：備戰 — 開戰獲得 15 點護甲
            if (config.HasSupport(SupportContractCatalog.PrepId))
            {
                foreach (Creature p in players)
                {
                    await CreatureCmd.GainBlock(p, 15m, ValueProp.Unpowered, null, fast: true);
                }
            }

            if (contracts != null)
            {
                // 詞條開戰護甲（鐵壁防禦 / 物資管制 / 荊棘裝甲）
                if (contracts.PlayerCombatStartBonusBlock > 0)
                {
                    foreach (Creature p in players)
                    {
                        await CreatureCmd.GainBlock(p, contracts.PlayerCombatStartBonusBlock, ValueProp.Unpowered, null, fast: true);
                    }
                }

                foreach (ContractPowerGrant grant in contracts.GetPlayerStartPowers())
                {
                    await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, players, grant.Amount);
                }

                // 神經損傷（一般源石環境 或 深溟終極協議強化版）：於開局統一賦予 3 層計數（絕不重複疊加成 6 層，且絕境模式照常生效）
                if (contracts.NervousImpairmentBurstDamage > 0)
                {
                    foreach (Creature p in players)
                    {
                        if (p.GetPower<NervousImpairmentPower>() == null)
                        {
                            await PowerCmd.Apply<NervousImpairmentPower>(choiceContext, p, 3, null, null);
                        }
                    }
                }

                // 尖滅測試：動力裝甲過載 — 開場賦予【高壓鎖定】（絕境模式下仍正常生效，因屬負面壓制）
                if (contracts.MechaLockdownPercent > 0)
                {
                    foreach (Creature p in players)
                    {
                        MechaLockdownPower? lockdown = await PowerCmd.Apply<MechaLockdownPower>(choiceContext, p, MechaLockdownPower.DefaultTurnCap, null, null);
                        if (lockdown != null)
                        {
                            lockdown.LockPercent = contracts.MechaLockdownPercent;
                            if (p.Player != null)
                            {
                                lockdown.RollTurnLockedCards(p.Player, Math.Max(1, combatState.RoundNumber));
                            }
                        }
                    }
                }

                // 協同：資源統籌 — 多人戰開局賦予【資源統籌】（每回合限打 6/5 張，打滿幫隊友回能抽牌）
                if (contracts.SharedLogisticsCardCap > 0 && players.Count >= 2)
                {
                    foreach (Creature p in players)
                    {
                        SharedLogisticsPower? slog = await PowerCmd.Apply<SharedLogisticsPower>(choiceContext, p, contracts.SharedLogisticsCardCap, null, null);
                        if (slog != null)
                        {
                            slog.TurnCardCap = contracts.SharedLogisticsCardCap;
                        }
                    }
                }

                // 收藏品開戰效果：國王的鎧甲（≤50% 血量開戰 +20 甲）、赤金的遠征（金幣開戰盾）、諸王的冠冕 / 刀舞 / 投幣玩具 / 漆黑舞鞋 / 生命之水 / 文明的存續
                int maxStartVuln = 0;
                int maxStartWeak = 0;
                foreach (Creature p in players)
                {
                    if (p.Player == null) continue;
                    CollectibleAggregate col = contracts.GetPlayerCollectibles(p.Player.NetId);
                    int kingStartBlock = col.GetEffectiveCombatStartBlock(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (kingStartBlock > 0)
                    {
                        await CreatureCmd.GainBlock(p, kingStartBlock, ValueProp.Unpowered, null, fast: true);
                    }

                    int startStr = col.GetEffectiveCombatStartStrength(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (startStr > 0)
                    {
                        await PowerCmd.Apply<StrengthPower>(choiceContext, p, startStr, null, null);
                    }

                    int startDex = col.GetEffectiveCombatStartDexterity(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (startDex > 0)
                    {
                        await PowerCmd.Apply<DexterityPower>(choiceContext, p, startDex, null, null);
                    }

                    if (col.CombatStartArtifact > 0)
                    {
                        await PowerCmd.Apply<ArtifactPower>(choiceContext, p, col.CombatStartArtifact, null, null);
                    }

                    if (col.HasBladeDancePower)
                    {
                        BladeDancePower? bd = await PowerCmd.Apply<BladeDancePower>(choiceContext, p, 1, null, null);
                        bd?.ResetInitialDisplay();
                    }

                    // === ❄️ 銀凇止境 DLC 藏品開戰效果（活木甲 / 烏薩斯斷刃 / 安瑪的愛） ===
                    if (col.CombatStartMaxHpBlockFraction > 0m)
                    {
                        int woodBlk = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(p.MaxHp * col.CombatStartMaxHpBlockFraction));
                        await CreatureCmd.GainBlock(p, woodBlk, ValueProp.Unpowered, null, fast: true);
                    }

                    if (col.SamiStrengthPerParadigm > 0 && contracts.Sami.Enabled)
                    {
                        int totalParaLv = SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami);
                        if (totalParaLv > 0)
                        {
                            await PowerCmd.Apply<StrengthPower>(choiceContext, p, col.SamiStrengthPerParadigm * totalParaLv, null, null);
                        }
                    }

                    if (col.HasAnmaWonder)
                    {
                        int roll = Math.Abs(HashCode.Combine(runState.Rng.StringSeed, runState.TotalFloor, p.Player.NetId, "anma")) % 4;
                        switch (roll)
                        {
                            case 0:
                                await PlayerCmd.GainEnergy(1m, p.Player);
                                break;
                            case 1:
                                if (enemies.Count > 0) await PowerCmd.Apply<VulnerablePower>(choiceContext, enemies, 2, p, null);
                                break;
                            case 2:
                                await CreatureCmd.GainBlock(p, 18m, ValueProp.Unpowered, null, fast: true);
                                break;
                            default:
                                await PlayerCmd.GainGold(20m, p.Player);
                                break;
                        }
                    }

                    maxStartVuln = Math.Max(maxStartVuln, col.CombatStartEnemyVulnerable);
                    maxStartWeak = Math.Max(maxStartWeak, col.CombatStartEnemyWeak);
                }

                // === ❄️ 銀凇止境 DLC 玩家側開戰機制（地圖國度節點、觸發性損傷、趨同護甲、密文板增益） ===
                if (contracts.Sami.Enabled)
                {
                    int domLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmDominion);
                    if (domLv > 0 &&
                        runState.CurrentMapCoord is { } mapCoord &&
                        contracts.Sami.IsDominionCoord(mapCoord.col, mapCoord.row))
                    {
                        foreach (Creature p in players)
                        {
                            await PowerCmd.Apply<SamiDominionHandPower>(choiceContext, p, domLv, null, null);
                        }
                    }

                    int trigLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmTriggerInjury);
                    if (trigLv > 0)
                    {
                        decimal lossFrac = trigLv >= 2 ? 0.10m : 0.05m;
                        foreach (Creature p in players)
                        {
                            int loss = Math.Min(Math.Max(0, p.CurrentHp - 1), Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(p.CurrentHp * lossFrac)));
                            if (loss > 0)
                            {
                                p.SetCurrentHpInternal(Math.Max(1, p.CurrentHp - loss));
                            }
                        }
                    }

                    if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e1", out bool singSyn) && singSyn)
                    {
                        foreach (Creature p in players)
                        {
                            if (p.Player != null) await PlayerCmd.GainEnergy(1m, p.Player);
                        }
                    }

                    if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e2", out bool silSyn))
                    {
                        foreach (Creature p in players)
                        {
                            await CreatureCmd.GainBlock(p, 15m, ValueProp.Unpowered, null, fast: true);
                            if (silSyn) await PowerCmd.Apply<ArtifactPower>(choiceContext, p, 2, null, null);
                        }
                    }
                }

                if (enemies.Count > 0)
                {
                    if (maxStartVuln > 0)
                    {
                        await PowerCmd.Apply<VulnerablePower>(choiceContext, enemies, maxStartVuln, null, null);
                    }

                    if (maxStartWeak > 0)
                    {
                        await PowerCmd.Apply<WeakPower>(choiceContext, enemies, maxStartWeak, null, null);
                    }
                }
            }
        }
    }

    // === 戰鬥結束：自動復原「源石環境：侵蝕」＋ 發放所有詞條與收藏品戰勝正回饋 ===
    public override async Task AfterCombatEnd(CombatRoom room)
    {
        IRunState? runState = CurrentRunState ?? RunManager.Instance?.DebugOnlyGetState();

        if (_erosionSnapshots.Count > 0 && runState != null)
        {
            foreach (Player player in runState.Players)
            {
                if (_erosionSnapshots.TryGetValue(player.NetId, out CombatErosionSnapshot? snap))
                {
                    Creature creature = player.Creature;
                    int maxHpDelta = creature.MaxHp - snap.AppliedMaxHp;
                    int restoredMax = Math.Max(1, snap.OriginalMaxHp + maxHpDelta);
                    creature.SetMaxHpInternal(restoredMax);

                    if (creature.IsAlive)
                    {
                        int restoredCur = Math.Clamp(creature.CurrentHp + snap.SuppressedHp, 1, restoredMax);
                        creature.SetCurrentHpInternal(restoredCur);
                    }
                }
            }
        }

        _erosionSnapshots.Clear();
        _checkingTerrainPlayers.Clear();
        _attacksPlayedThisCombat.Clear();
        _powersPlayedThisCombat.Clear();
        _squadBreachedPlayersThisTurn.Clear();
        _squadBreachedDazedThisTurn = false;
        _squadAnyBreachLastRound = false;
        _sharingPhalanxBlock = false;
        _exhaustTriggerCounter = 0;
        _zeroEnergyBonusDrawNextTurn.Clear();
        _contractBuffedEnemyIds.Clear();
        MechaLockdownCardTracker.Clear();
        MultiHitOverloadTracker.Clear();
        CommsJamRelayPatch.Reset();
        SamiCardEffectTracker.Clear();
        _handOfReturnUsedThisCombat.Clear();
        bool emotionalSpawned = _emotionalEntitySpawnedThisCombat;
        _emotionalEntitySpawnedThisCombat = false;
        _playerTurnActive = false;
        ResetTurnCardCounters();

        if (runState != null &&
            Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts != null &&
            runState.Players.Any(p => p.Creature.IsAlive))
        {
            // 整局戰鬥勝場統計（供「生還者合約」全場追溯計算：普通 +1% / 菁英 +3% / Boss +5%）
            if (runState is RunState concreteRun)
            {
                Entry.ContractState.Modify(concreteRun, s =>
                {
                    s.Normalize();
                    switch (room.RoomType)
                    {
                        case RoomType.Boss:
                            s.BossCombatWins++;
                            if (s.AbyssFinalBossInProgress)
                            {
                                s.AbyssFinalBossInProgress = false;
                                s.AbyssFinalBossCompleted = true;
                            }
                            if (s.Sami.EndingBossInProgress)
                            {
                                s.Sami.EndingBossInProgress = false;
                                s.Sami.EndingBossCompleted = true;
                            }
                            break;
                        case RoomType.Elite:
                            s.EliteCombatWins++;
                            break;
                        default:
                            s.NormalCombatWins++;
                            break;
                    }
                });
                Entry.TryGetContractState(runState, out contracts);
                contracts ??= new ContractRunState();
            }

            bool allSurvived = runState.Players.All(p => p.Creature.IsAlive);
            int sharedHeal = contracts.NutritiousVictoryHeal + contracts.VictoryBonusHeal + (allSurvived ? contracts.SurvivalVictoryBonusHeal : 0);
            int sharedGold = contracts.NutritiousVictoryGold + contracts.VictoryBonusGold + (allSurvived ? contracts.SurvivalVictoryBonusGold : 0);
            int sharedMaxHp = contracts.NutritiousVictoryMaxHp;

            // === ❄️ 銀凇止境 DLC 戰勝結算（捕獵密文、掉落新密文板、消耗戰鬥密文次數） ===
            bool huntSyn = false;
            bool huntActive = contracts.Sami.Enabled && SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_b_e3", out huntSyn);
            if (contracts.Sami.Enabled)
            {
                _ = emotionalSpawned;
                if (huntActive)
                {
                    sharedGold += 45;
                }

                if (runState is RunState concreteSamiWin && Entry.IsAuthoritativeHost())
                {
                    Entry.ContractState.Modify(concreteSamiWin, s =>
                    {
                        if (huntActive) s.BonusCollectiblePicks++;
                        SamiCollapseEngine.ConsumeBattleFoldartalCharges(s.Sami);
                        int dropSeed = HashCode.Combine(concreteSamiWin.Rng.StringSeed, "foldartal_drop", concreteSamiWin.TotalFloor, s.Sami.OwnedFoldartals.Count);
                        bool guarantee = room.RoomType is RoomType.Elite or RoomType.Boss;
                        if (guarantee || (new Random(dropSeed).Next(100) < 35))
                        {
                            SamiCollapseEngine.GrantRandomFoldartal(s.Sami, dropSeed ^ 0x51A7);
                        }
                    });
                    ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(concreteSamiWin));
                }
            }

            int totalSamiParaLevels = contracts.Sami.Enabled ? SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami) : 0;

            ContractRewardExecutor.IsGrantingReward = true;
            try
            {
                foreach (Player player in runState.Players)
                {
                    CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
                    int eliteBossHeal = (room.RoomType is RoomType.Elite or RoomType.Boss && col.EliteBossVictoryHealFraction > 0m)
                        ? Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * col.EliteBossVictoryHealFraction))
                        : 0;
                    int huntHeal = (huntActive && huntSyn)
                        ? Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * 0.15m))
                        : 0;
                    int ursusGold = totalSamiParaLevels > 0 ? col.SamiVictoryGoldPerParadigm * totalSamiParaLevels : 0;
                    int totalHeal = sharedHeal + col.VictoryHeal + eliteBossHeal + huntHeal;
                    int totalGold = sharedGold + col.VictoryGold + ursusGold;

                    if (sharedMaxHp > 0 && player.Creature.IsAlive)
                    {
                        await CreatureCmd.GainMaxHp(player.Creature, sharedMaxHp);
                    }

                    if (totalHeal > 0 && player.Creature.IsAlive)
                    {
                        await CreatureCmd.Heal(player.Creature, totalHeal);
                    }

                    if (totalGold > 0)
                    {
                        await PlayerCmd.GainGold(totalGold, player);
                    }
                }
            }
            finally
            {
                ContractRewardExecutor.IsGrantingReward = false;
            }
        }
    }

    // === 環境：險峻地勢 — 僅於玩家回合主動打牌／消耗操作後推至最左或最右時才自動消耗 ===
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        _playerTurnActive = true;
        if (player == null || !player.Creature.IsAlive) return;

        // 目標：違約金的花光能量抽牌獎勵已於本回合抽牌時套用，在此清除標記
        _zeroEnergyBonusDrawNextTurn.Remove(player.NetId);

        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        // === ❄️ 藏品「永夜的窺視」：每回合開始固定流失 2 血（不致死） ===
        CollectibleAggregate turnCol = contracts.GetPlayerCollectibles(player.NetId);
        if (turnCol.TurnStartSelfHpLoss > 0 && player.Creature.CurrentHp > 1)
        {
            int nextHp = Math.Max(1, player.Creature.CurrentHp - turnCol.TurnStartSelfHpLoss);
            player.Creature.SetCurrentHpInternal(nextHp);
        }

        // === ❄️ 坍縮範式「去量化 / 去量深化」：每回合隨機使手牌中 1 / 2 張牌本回合費用 +1（封頂 3 費，無正回饋） ===
        if (contracts.Sami.Enabled)
        {
            int dqLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmDequantization);
            SamiCardEffectTracker.ClearDequantForPlayer(player.NetId);
            if (dqLv > 0 && player.PlayerCombatState?.Hand != null)
            {
                List<CardModel> handCards = player.PlayerCombatState.Hand.Cards
                    .Where(c => c != null && c.IsMutable && !c.EnergyCost.CostsX && c.EnergyCost.GetResolved() >= 0 && c.EnergyCost.GetResolved() < 3)
                    .ToList();
                if (handCards.Count > 0)
                {
                    var rng = new Random(HashCode.Combine(runState.Rng.StringSeed, player.NetId, combatState.RoundNumber, handCards.Count, "sami_dq"));
                    int upCount = Math.Min(handCards.Count, dqLv >= 2 ? 2 : 1);
                    var shuffled = handCards.OrderBy(_ => rng.Next()).ToList();
                    for (int i = 0; i < upCount; i++)
                    {
                        CardModel c = shuffled[i];
                        int cur = c.EnergyCost.GetResolved();
                        c.EnergyCost.SetThisTurn(Math.Min(3, cur + 1), false);
                        SamiCardEffectTracker.MarkDequant(c, raised: true);
                    }
                }
            }
        }

        if (contracts.RuggedTerrainPerTurn <= 0)
        {
            return;
        }

        int count = contracts.RuggedTerrainPerTurn;
        if (contracts.RuggedTerrainExtraCycleBonus > 0 && (combatState.RoundNumber - 1) % 3 == 0)
        {
            count += contracts.RuggedTerrainExtraCycleBonus;
        }

        CardPile? hand = player.PlayerCombatState?.Hand;
        if (hand == null) return;

        for (int i = 0; i < count; i++)
        {
            if (hand.Cards.Count >= CardPile.MaxCardsInHand)
            {
                break;
            }

            RuggedTerrainCard card = combatState.CreateCard<RuggedTerrainCard>(player);
            await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, null, CardPilePosition.Random);
        }
        // 不在剛插入手牌當下立刻秒消，避免一開回合還沒操作就莫名觸發；須由玩家出牌或操作將其推至邊界！
    }

    public override Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        _playerTurnActive && cardPlay?.Card?.Owner != null
            ? CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, cardPlay.Card.Owner)
            : Task.CompletedTask;

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card == null || !card.IsMutable || card.Owner == null)
        {
            return;
        }

        Player owner = card.Owner;
        CombatState? cs = CurrentCombatState;
        IRunState? rs = owner.RunState ?? CurrentRunState;

        // 「苦痛的快樂」：每當消耗 1 張牌時，立刻獲得 3 護甲並對隨機 1 名存活敵人造成 4 點非攻擊傷害
        if (owner.Creature.IsAlive && rs != null &&
            Entry.TryGetContractState(rs, out ContractRunState? contracts) && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(owner.NetId);
            if (col.ExhaustGrantBlock > 0 || col.ExhaustRandomDamage > 0)
            {
                if (col.ExhaustGrantBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.ExhaustGrantBlock, ValueProp.Unpowered, null, fast: true);
                }

                if (col.ExhaustRandomDamage > 0 && cs != null)
                {
                    List<Creature> aliveEnemies = cs.HittableEnemies
                        .Where(e => e.IsAlive)
                        .OrderBy(e => e.CombatId)
                        .ToList();
                    if (aliveEnemies.Count > 0)
                    {
                        _exhaustTriggerCounter++;
                        int idx = Math.Abs(HashCode.Combine(cs.RoundNumber, owner.NetId, _exhaustTriggerCounter)) % aliveEnemies.Count;
                        await CreatureCmd.Damage(choiceContext, new[] { aliveEnemies[idx] }, col.ExhaustRandomDamage, ValueProp.Unpowered, owner.Creature);
                    }
                }
            }
        }

        if (_playerTurnActive && !causedByEthereal && card is not RuggedTerrainCard)
        {
            await CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, owner);
        }
    }

    private async Task CheckAndAutoExhaustEdgeTerrainAsync(PlayerChoiceContext choiceContext, Player player)
    {
        if (!_playerTurnActive || player == null || !player.Creature.IsAlive) return;
        if (CurrentCombatState?.CurrentSide != CombatSide.Player) return;
        CardPile? hand = player.PlayerCombatState?.Hand;
        if (hand == null || hand.Cards.Count == 0) return;

        ulong netId = player.NetId;
        if (!_checkingTerrainPlayers.Add(netId))
        {
            return;
        }

        try
        {
            while (player.Creature.IsAlive && hand.Cards.Count > 0)
            {
                RuggedTerrainCard? edgeCard = null;
                if (hand.Cards[0] is RuggedTerrainCard leftCard)
                {
                    edgeCard = leftCard;
                }
                else if (hand.Cards[hand.Cards.Count - 1] is RuggedTerrainCard rightCard)
                {
                    edgeCard = rightCard;
                }

                if (edgeCard == null)
                {
                    break;
                }

                await CardCmd.Exhaust(choiceContext, edgeCard);

                // 輕微正反饋：成功透過操作把險峻地塊推至邊緣清除時，給予 2 點護甲（絕境協議下取消此正收益）！
                bool abyssActive = player.Creature.CombatState?.RunState != null &&
                                   CustomPowerHelpers.IsAbyssModeActive(player.Creature.CombatState.RunState);
                if (player.Creature.IsAlive && !abyssActive)
                {
                    await CreatureCmd.GainBlock(player.Creature, 2m, ValueProp.Unpowered, null, fast: true);
                }
            }
        }
        finally
        {
            _checkingTerrainPlayers.Remove(netId);
        }
    }

    // === 回合開始：能量扣除（深度滲透 I/II） / 多人獵殺標記每回合輪換 / 敵方軟狂暴 ===
    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        IRunState? runState = combatState.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            ResetTurnCardCounters();

            // 支援合約「目標：經費充足」：每場戰鬥第 1 回合額外獲得 +2 能量
            if (combatState.RoundNumber == 1 &&
                Entry.TryGetRunConfig(runState, out DifficultyRunConfig runCfg) &&
                runCfg.HasSupport(SupportContractCatalog.FundingId))
            {
                foreach (Creature participant in participants)
                {
                    if (participant.Player != null && participant.IsAlive)
                    {
                        await PlayerCmd.GainEnergy(2m, participant.Player);
                    }
                }
            }

            int energyLoss = 0;
            if (combatState.RoundNumber == 1 && contracts.FirstTurnEnergyPenalty > 0)
            {
                energyLoss += contracts.FirstTurnEnergyPenalty;
            }

            if (combatState.RoundNumber == 4 && contracts.FourthTurnEnergyPenalty > 0)
            {
                energyLoss += contracts.FourthTurnEnergyPenalty;
            }

            int sharedEnergyGain = 0;
            if (combatState.RoundNumber == 1 && contracts.PlayerFirstTurnBonusEnergy > 0)
            {
                sharedEnergyGain += contracts.PlayerFirstTurnBonusEnergy;
            }

            if (combatState.RoundNumber == 2 && contracts.PlayerSecondTurnBonusEnergy > 0)
            {
                sharedEnergyGain += contracts.PlayerSecondTurnBonusEnergy;
            }

            // 協同：戰線連坐 — 上回合全員零破甲完美防禦時，本回合全隊額外 +1 能量！
            if (combatState.RoundNumber >= 2 &&
                combatState.PlayerCreatures.Count >= 2 &&
                contracts.SquadZeroBreachBonusEnergy > 0 &&
                !_squadAnyBreachLastRound)
            {
                sharedEnergyGain += contracts.SquadZeroBreachBonusEnergy;
            }
            _squadAnyBreachLastRound = false;
            _squadBreachedPlayersThisTurn.Clear();
            _squadBreachedDazedThisTurn = false;

            bool isEliteOrBoss = IsEliteOrBossCombat(runState);

            foreach (Creature participant in participants)
            {
                if (!participant.IsPlayer || participant.IsPet || participant.Player == null || !participant.IsAlive)
                {
                    continue;
                }

                CollectibleAggregate col = contracts.GetPlayerCollectibles(participant.Player.NetId);
                int eliteBossEnergy = (combatState.RoundNumber == 1 && isEliteOrBoss) ? col.EliteBossFirstTurnEnergy : 0;
                int personalEnergyGain = sharedEnergyGain + (combatState.RoundNumber == 1 ? col.FirstTurnEnergyBonus : 0) + eliteBossEnergy;
                int netEnergyDelta = personalEnergyGain - energyLoss;
                if (netEnergyDelta > 0)
                {
                    await PlayerCmd.GainEnergy(netEnergyDelta, participant.Player);
                }
                else if (netEnergyDelta < 0)
                {
                    await PlayerCmd.LoseEnergy(-netEnergyDelta, participant.Player);
                }

                int turnStartBlock = contracts.PlayerTurnStartBonusBlock +
                                     col.GetEffectiveTurnStartBlock(participant.CurrentHp, participant.MaxHp);
                if (turnStartBlock > 0)
                {
                    await CreatureCmd.GainBlock(participant, turnStartBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            // 多人「協同：火力輪換」：每回合確定性輪換 1 位主攻手（+25%/+35%），其餘支援位降攻（-30%/-45%）
            if (contracts.FireRotationSupportPenalty > 0m && combatState.PlayerCreatures.Count >= 2)
            {
                var alivePlayers = combatState.PlayerCreatures
                    .Where(c => c.IsAlive && !c.IsPet && c.Player != null)
                    .OrderBy(c => c.Player!.NetId)
                    .ToList();

                if (alivePlayers.Count >= 2)
                {
                    int primaryIdx = Math.Abs((combatState.RoundNumber - 1) + runState.TotalFloor + 1) % alivePlayers.Count;
                    Creature primary = alivePlayers[primaryIdx];
                    foreach (Creature p in alivePlayers)
                    {
                        FireRotationPower? fr = p.GetPower<FireRotationPower>();
                        if (fr == null)
                        {
                            fr = await PowerCmd.Apply<FireRotationPower>(new BlockingPlayerChoiceContext(), p, p == primary ? 1 : 0, null, null);
                        }
                        fr?.SetPrimaryRole(p == primary);
                    }
                }
            }

            // 多人「獵殺標記」：每回合確定性輪換標記 1 位存活玩家 ＋ 發放主坦紅利（能量與抽牌）
            if (contracts.HasFocusHunt && combatState.PlayerCreatures.Count >= 2)
            {
                var alivePlayers = combatState.PlayerCreatures
                    .Where(c => c.IsAlive && c.Player != null)
                    .OrderBy(c => c.Player!.NetId)
                    .ToList();

                if (alivePlayers.Count >= 2)
                {
                    int targetIdx = Math.Abs((combatState.RoundNumber - 1) + runState.TotalFloor) % alivePlayers.Count;
                    Creature chosen = alivePlayers[targetIdx];
                    _currentHuntedNetId = chosen.Player!.NetId;

                    foreach (Creature p in combatState.PlayerCreatures)
                    {
                        if (p != chosen && p.GetPower<HuntedTargetPower>() != null)
                        {
                            await PowerCmd.Remove<HuntedTargetPower>(p);
                        }
                    }

                    if (chosen.GetPower<HuntedTargetPower>() == null)
                    {
                        await PowerCmd.Apply<HuntedTargetPower>(new ThrowingPlayerChoiceContext(), chosen, 1, null, null);
                    }

                    if (contracts.FocusHuntTargetBonusEnergy > 0)
                    {
                        await PlayerCmd.GainEnergy(contracts.FocusHuntTargetBonusEnergy, chosen.Player);
                    }

                    if (contracts.FocusHuntTargetBonusDraw > 0)
                    {
                        await CardPileCmd.Draw(new ThrowingPlayerChoiceContext(), contracts.FocusHuntTargetBonusDraw, chosen.Player);
                    }
                }
                else
                {
                    _currentHuntedNetId = 0;
                    foreach (Creature p in combatState.PlayerCreatures)
                    {
                        if (p.GetPower<HuntedTargetPower>() != null)
                        {
                            await PowerCmd.Remove<HuntedTargetPower>(p);
                        }
                    }
                }
            }

            return;
        }

        if (side == CombatSide.Enemy)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            int enrageStr = contracts.GetEnemyEnrageStrengthForRound(combatState.RoundNumber);
            decimal enrageBlk = contracts.GetEnemyEnrageBlockForRound(combatState.RoundNumber, playerCount);
            if (enrageStr <= 0 && enrageBlk <= 0m) return;

            var enemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
            if (enemies.Count == 0) return;

            if (enrageStr > 0)
            {
                await PowerCmd.Apply<StrengthPower>(
                    new BlockingPlayerChoiceContext(),
                    enemies,
                    enrageStr,
                    null,
                    null);
            }

            if (enrageBlk > 0m)
            {
                foreach (Creature enemy in enemies)
                {
                    await CreatureCmd.GainBlock(enemy, enrageBlk, ValueProp.Unpowered, null, fast: true);
                }
            }
        }
    }

    // === 洗牌觸發：目標：效率低下（塞暈眩＋抽牌回能） ＋ 協同戰術：重部署 ＋ 收藏品「純白舞鞋」 ===
    public override async Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
    {
        if (shuffler?.Creature == null || !shuffler.Creature.IsAlive) return;

        IRunState? runState = shuffler.RunState ?? CurrentRunState;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        if (contracts != null)
        {
            if (contracts.ShuffleDazedCount > 0)
            {
                await CardPileCmd.AddToCombatAndPreview<Dazed>(
                    shuffler.Creature,
                    PileType.Discard,
                    contracts.ShuffleDazedCount,
                    null,
                    CardPilePosition.Bottom);
            }

            if (contracts.ShuffleBonusEnergy > 0)
            {
                await PlayerCmd.GainEnergy(contracts.ShuffleBonusEnergy, shuffler);
            }

            if (contracts.ShuffleBonusDraw > 0)
            {
                await CardPileCmd.Draw(choiceContext, contracts.ShuffleBonusDraw, shuffler);
            }

            CollectibleAggregate col = contracts.GetPlayerCollectibles(shuffler.NetId);
            if (col.ShuffleGrantBlock > 0)
            {
                await CreatureCmd.GainBlock(shuffler.Creature, col.ShuffleGrantBlock, ValueProp.Unpowered, null, fast: true);
            }
        }

        if (config != null && config.HasSupport(SupportContractCatalog.RedeployId))
        {
            await PlayerCmd.GainEnergy(1m, shuffler);
        }
    }

    // === 目標：反裝甲（雙面刃正回饋：打破敵方護甲時攻擊者獲護甲＋每回合首破回能量） ===
    public override async Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (target == null || target.Side != CombatSide.Enemy || breaker == null) return;

        Player? owner = ResolveOwningPlayer(breaker);
        if (owner == null || !owner.Creature.IsAlive) return;

        IRunState? runState = owner.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (contracts.EnemyBlockBrokenRewardBlock > 0)
        {
            await CreatureCmd.GainBlock(owner.Creature, contracts.EnemyBlockBrokenRewardBlock, ValueProp.Unpowered, null, fast: true);
        }

        if (contracts.EnemyBlockBrokenRewardEnergy > 0 && _enemyBreakEnergyUsedThisTurn.Add(owner.NetId))
        {
            await PlayerCmd.GainEnergy(contracts.EnemyBlockBrokenRewardEnergy, owner);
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

    // === 回合結束：敵方「目標：反裝甲」補甲 ＋ 玩家收藏品「騎士戒律」（剩餘能量轉護甲） ===
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        IRunState? runState = CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            _playerTurnActive = false;
            int playerCount = Math.Max(1, CurrentCombatState?.PlayerCreatures.Count ?? runState.Players.Count);
            var aliveEnemies = CurrentCombatState?.HittableEnemies.Where(e => e.IsAlive).ToList() ?? [];

            foreach (Creature p in participants)
            {
                if (!p.IsPlayer || p.IsPet || p.Player == null || !p.IsAlive) continue;
                int remainingEnergy = p.Player.PlayerCombatState?.Energy ?? 0;

                CollectibleAggregate col = contracts.GetPlayerCollectibles(p.Player.NetId);
                if (col.TurnEndHeal > 0)
                {
                    await CreatureCmd.Heal(p, col.TurnEndHeal);
                }

                if (col.UnspentEnergyToBlock > 0 && remainingEnergy > 0)
                {
                    decimal gain = remainingEnergy * col.UnspentEnergyToBlock;
                    await CreatureCmd.GainBlock(p, gain, ValueProp.Unpowered, null, fast: true);
                }

                // 目標：違約金 — 剩餘能量幫敵補甲；花光能量（剩 0）下回合開局多抽 1 牌
                if (contracts.BreachPenaltyEnemyBlockPerEnergy > 0 && remainingEnergy > 0 && aliveEnemies.Count > 0)
                {
                    decimal enemyGain = remainingEnergy * contracts.BreachPenaltyEnemyBlockPerEnergy * playerCount;
                    foreach (Creature enemy in aliveEnemies)
                    {
                        await CreatureCmd.GainBlock(enemy, enemyGain, ValueProp.Unpowered, null, fast: true);
                    }
                }
                else if (contracts.BreachPenaltyZeroEnergyBonusDraw > 0 && remainingEnergy == 0)
                {
                    _zeroEnergyBonusDrawNextTurn.Add(p.Player.NetId);
                }
            }

            return;
        }

        if (side == CombatSide.Enemy && contracts.EnemyEndTurnBlock > 0)
        {
            int playerCount = Math.Max(1, CurrentCombatState?.PlayerCreatures.Count ?? runState.Players.Count);
            int roundNum = Math.Max(1, CurrentCombatState?.RoundNumber ?? 1);
            decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNum - 1);
            decimal scaledEndBlock = Math.Max(1m, DifficultyMath.RoundAwayFromZero(contracts.EnemyEndTurnBlock * playerCount * decay));
            foreach (Creature enemy in participants.Where(c => c.Side == CombatSide.Enemy && c.IsAlive))
            {
                await CreatureCmd.GainBlock(enemy, scaledEndBlock, ValueProp.Unpowered, null, fast: true);
            }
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
                int seed = HashCode.Combine(concreteSamiHit.Rng.StringSeed, concreteSamiHit.TotalFloor, s.Sami.CollapseValue, s.Sami.DamageHitCounter, "hit_collapse");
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
        if (runState.CurrentRoom is CombatRoom cr && cr.RoomType == RoomType.Boss) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null) return;

        // 【異格】源石環境：超臨界活性 — 敵人首次跌破 50% 血量時立刻獲得 10×人數 護甲！
        if (contracts.Sami.IsAlterSigned("enemy_hp") &&
            target.CurrentHp * 2 <= target.MaxHp &&
            target.CombatId.HasValue &&
            _supercriticalShieldedEnemyIds.Add(target.CombatId.Value))
        {
            int pCount = Math.Max(1, runState.Players.Count);
            await CreatureCmd.GainBlock(target, 10 * pCount, ValueProp.Unpowered, null, fast: true);
        }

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

    // === 玩家抽牌調整（詞條雙面刃 ＋ 支援合約 ＋ 收藏品「國王的新槍 / 純白舞鞋」） ===
    public override decimal ModifyHandDraw(Player player, decimal count)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null) return count;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        decimal result = count;
        int roundNum = combatState?.RoundNumber ?? 1;

        if (contracts != null)
        {
            if (contracts.EveryTurnDrawPenalty > 0)
            {
                result = Math.Max(3m, result - contracts.EveryTurnDrawPenalty);
            }

            if (contracts.FirstTurnDrawPenalty > 0 && roundNum == 1)
            {
                result = Math.Max(1m, result - contracts.FirstTurnDrawPenalty);
            }

            if (contracts.PlayerFirstTurnBonusDraw > 0 && roundNum == 1)
            {
                result += contracts.PlayerFirstTurnBonusDraw;
            }

            if (contracts.PlayerSecondTurnBonusDraw > 0 && roundNum == 2)
            {
                result += contracts.PlayerSecondTurnBonusDraw;
            }

            if (contracts.BreachPenaltyZeroEnergyBonusDraw > 0 &&
                roundNum >= 2 &&
                _zeroEnergyBonusDrawNextTurn.Contains(player.NetId))
            {
                result += contracts.BreachPenaltyZeroEnergyBonusDraw;
            }

            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            int kingFirstDraw = col.GetEffectiveFirstTurnDrawBonus(player.Creature.CurrentHp, player.Creature.MaxHp);
            if (kingFirstDraw > 0 && roundNum == 1)
            {
                result += kingFirstDraw;
            }

            // ❄️ 藏品「永夜的窺視」：每回合額外抽 1 張牌
            if (col.EveryTurnExtraDraw > 0)
            {
                result += col.EveryTurnExtraDraw;
            }

            // ❄️ 銀凇止境 DLC 坍縮範式抽牌調整（氣壓異常每第 3 回合／氣壓失序每偶數回合少抽 1 牌，無正回饋）
            if (contracts.Sami.Enabled)
            {
                int pressLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmPressure);
                if ((pressLv == 1 && roundNum >= 3 && roundNum % 3 == 0) || (pressLv >= 2 && roundNum >= 2 && roundNum % 2 == 0))
                {
                    result = Math.Max(3m, result - 1m);
                }
            }

            if (col.EarlyTwoTurnsDrawBonus > 0 && (roundNum == 1 || roundNum == 2))
            {
                result += col.EarlyTwoTurnsDrawBonus;
            }
        }

        if (config != null)
        {
            if (config.HasSupport(SupportContractCatalog.AssaultId))
            {
                result += 2m;
            }

            if (config.HasSupport(SupportContractCatalog.RedeployId) && roundNum == 1)
            {
                result += 2m;
            }
        }

        return Math.Min(10m, result);
    }

    // === 營火回血倍率（醫療封鎖 ＋ 醫者仁心 ＋ 荒地茶壺） ===
    public override decimal ModifyRestSiteHealAmount(Creature creature, decimal amount)
    {
        IRunState? runState = creature.Player?.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            amount <= 0m)
        {
            return amount;
        }

        decimal mult = contracts.HealMultiplier;
        if (creature.Player != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(creature.Player.NetId);
            mult *= col.HealMultiplier * col.RestSiteHealMultiplier;
        }

        if (mult == 1m) return amount;
        return Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * mult));
    }

    // === 商店價格倍率（物資管制 ＋ 鏽蝕的鐵鎚） ===
    public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal cost)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            cost <= 0m)
        {
            return cost;
        }

        decimal mult = contracts.ShopPriceMultiplier * contracts.GetPlayerCollectibles(player.NetId).ShopPriceMultiplier;
        if (mult == 1m) return cost;
        return Math.Max(1m, DifficultyMath.RoundAwayFromZero(cost * mult));
    }

    // === 金幣倍率（預算緊縮 ＋ 古舊鑄幣） ===
    public override decimal ModifyGoldGained(Player player, decimal amount)
    {
        if (ContractRewardExecutor.IsGrantingReward) return amount;

        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            amount <= 0m)
        {
            return amount;
        }

        decimal mult = contracts.GoldMultiplier * contracts.GetPlayerCollectibles(player.NetId).GoldGainMultiplier;
        if (contracts.Sami.Enabled && SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_g_e5", out _))
        {
            mult *= 2.0m;
        }
        if (mult == 1m) return amount;
        return Math.Max(0m, DifficultyMath.RoundAwayFromZero(amount * mult));
    }

    // === 卡牌獎勵選項縮減 ===
    public override bool TryModifyCardRewardOptions(
        Player player,
        List<CardCreationResult> cardRewardOptions,
        CardCreationOptions creationOptions)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.RewardCardReduction <= 0 ||
            cardRewardOptions.Count <= 1)
        {
            return false;
        }

        int removeCount = Math.Min(contracts.RewardCardReduction, cardRewardOptions.Count - 1);
        for (int i = 0; i < removeCount; i++)
        {
            cardRewardOptions.RemoveAt(cardRewardOptions.Count - 1);
        }

        return removeCount > 0;
    }

    // === 進房檢查危機合約樓層 ＋ 支援合約「目標：經費充足」開局 +200 金幣（單局僅發一次） ===
    public override async Task AfterRoomEntered(AbstractRoom room)
    {
        if (CurrentRunState is RunState runState)
        {
            if (Entry.TryGetRunConfig(runState, out DifficultyRunConfig cfg) &&
                cfg.HasSupport(SupportContractCatalog.FundingId))
            {
                ContractRunState cState = Entry.GetOrCreateContractState(runState);
                if (!cState.SupportFundingGoldGranted)
                {
                    cState.SupportFundingGoldGranted = true;
                    Entry.ContractState.Set(runState, cState);

                    ContractRewardExecutor.IsGrantingReward = true;
                    try
                    {
                        foreach (Player p in runState.Players)
                        {
                            await PlayerCmd.GainGold(200m, p);
                        }
                    }
                    finally
                    {
                        ContractRewardExecutor.IsGrantingReward = false;
                    }
                }
            }

            // 幸運硬幣：每進入非戰鬥節點（商店／事件／營火／寶箱）且非讀檔已完成房間時額外獲金
            if (room is not CombatRoom && !room.IsPreFinished &&
                Entry.TryGetContractState(runState, out ContractRunState? roomContracts) &&
                roomContracts != null)
            {
                ContractRewardExecutor.IsGrantingReward = true;
                try
                {
                    foreach (Player p in runState.Players)
                    {
                        int roomGold = roomContracts.GetPlayerCollectibles(p.NetId).NonCombatRoomGold;
                        if (roomGold > 0)
                        {
                            await PlayerCmd.GainGold(roomGold, p);
                        }
                    }
                }
                finally
                {
                    ContractRewardExecutor.IsGrantingReward = false;
                }
            }

            // === ❄️ 探索者的銀凇止境 DLC：取消地圖選點殘留、觸發踏入節點已烙印的密文板、並推進樓層坍縮 ===
            SamiVisualsAndMapOverlay.CancelMapTargetingMode();
            if (Entry.IsAuthoritativeHost() &&
                Entry.TryGetContractState(runState, out ContractRunState? samiState) &&
                samiState != null &&
                samiState.Sami.Enabled)
            {
                if (runState.CurrentMapCoord is { } enteredCoord)
                {
                    List<string> nodeStamps = [];
                    Entry.ContractState.Modify(runState, s =>
                    {
                        nodeStamps = SamiCollapseEngine.ConsumeDeclaredNodeEffects(s.Sami, enteredCoord);
                    });
                    if (nodeStamps.Count > 0)
                    {
                        await SamiFoldartalOverlay.ApplyMapNodeFoldartalStampsAsync(runState, nodeStamps);
                    }
                }

                SamiCollapseTransition? floorTr = null;
                Entry.ContractState.Modify(runState, s =>
                {
                    int seed = HashCode.Combine(runState.Rng.StringSeed, runState.TotalFloor, runState.CurrentActIndex, s.Sami.CollapseValue, "floor_collapse");
                    floorTr = SamiCollapseEngine.ProcessFloorProgression(s.Sami, runState.TotalFloor, runState.CurrentActIndex, seed);
                    if (s.Sami.HasParadigm(SamiDlcCatalog.ParadigmDominion))
                    {
                        SamiCollapseEngine.EnsureDominionMapCoords(s.Sami, runState.Map, runState.CurrentActIndex, runState.CurrentMapCoord?.row ?? -1, seed ^ 0x6F11);
                    }
                });

                if (floorTr != null)
                {
                    ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
                    await SyncConvergenceMaxHpAsync(runState);
                    SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(floorTr);
                    SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                }
            }

            ContractSelectionOverlay.CheckAndTrigger(runState);
            DifficultyHudPanel.RefreshActive();
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyDamage))]
internal static class EnemyDamageRoundingPatch
{
    private static void Postfix(
        IRunState runState,
        Creature? target,
        Creature? dealer,
        decimal damage,
        ValueProp props,
        CardModel? cardSource,
        ModifyDamageHookType modifyDamageHookType,
        ref decimal __result)
    {
        if (!modifyDamageHookType.HasFlag(ModifyDamageHookType.Multiplicative)) return;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        // 玩家攻擊倍率四捨五入（詞條雙面刃 ＋ 支援合約 ＋ 集成戰略收藏品）
        if (dealer?.Side == CombatSide.Player && target?.Side == CombatSide.Enemy)
        {
            if (props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable))
            {
                decimal playerMult = DifficultyCombatModel.GetEffectivePlayerAttackMultiplier(config, contracts, dealer, target, dealer.CombatState);
                if (playerMult != 1m)
                {
                    __result = DifficultyMath.RoundAwayFromZero(__result);
                }

                return;
            }

            if (contracts != null)
            {
                Player? p = dealer.Player ?? dealer.PetOwner;
                bool hasNonAtkBonus = contracts.PlayerNonAttackDamageBonusFraction > 0m ||
                                      contracts.EnemyNonAttackDamageTakenMultiplier != 1m ||
                                      (p != null && contracts.GetPlayerCollectibles(p.NetId).AllDamageBonusFraction > 0m);
                if (hasNonAtkBonus)
                {
                    __result = DifficultyMath.RoundAwayFromZero(__result);
                }
            }

            return;
        }

        if (!DifficultyCombatModel.IsEnemyAttackDamage(target, props, dealer, cardSource)) return;

        decimal mult = DifficultyCombatModel.GetEffectiveAttackMultiplier(runState, config, contracts, target);
        bool hasPiercingBoost = dealer != null && target != null && target.IsPlayer && !target.IsPet && target.Block > 0 && dealer.GetPowerAmount<PiercingBoltsPower>() > 0;
        bool applyCap = DifficultyCombatModel.ShouldApplySingleHitCap(runState, config, contracts);
        if (mult == 1m && !applyCap && !hasPiercingBoost) return;

        if (mult != 1m || hasPiercingBoost)
        {
            __result = DifficultyMath.RoundAwayFromZero(__result);
        }

        bool hitCapped = false;
        if (applyCap && modifyDamageHookType.HasFlag(ModifyDamageHookType.Cap))
        {
            decimal effectiveCap = DifficultyCombatModel.GetEffectiveSingleHitCap(config, contracts, target);
            if (__result > effectiveCap)
            {
                hitCapped = true;
                __result = effectiveCap;
            }
            else if (__result == effectiveCap && damage * mult > effectiveCap)
            {
                hitCapped = true;
            }
        }

        if (__result != damage || hitCapped)
        {
            DifficultyHudPanel.RecordAttackChange(damage, __result, mult, hitCapped);
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyBlock))]
internal static class EnemyBlockRoundingPatch
{
    private static void Postfix(
        ICombatState combatState,
        Creature target,
        decimal block,
        CardModel? cardSource,
        ref decimal __result)
    {
        IRunState? runState = combatState?.RunState;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        if (DifficultyCombatModel.IsEnemyBlockGain(target, cardSource))
        {
            if (runState.CurrentActIndex <= 0 || config == null) return;

            decimal mult = config.GetBlockMultiplier(runState.CurrentActIndex);
            if (mult == 1m) return;

            __result = DifficultyMath.RoundAwayFromZero(__result);
            if (__result != block)
            {
                DifficultyHudPanel.RecordBlockChange(block, __result, mult);
            }

            return;
        }

        if (target?.Side == CombatSide.Player)
        {
            decimal playerBlockMult = DifficultyCombatModel.GetEffectivePlayerBlockMultiplier(config, contracts, target);
            if (playerBlockMult != 1m)
            {
                __result = DifficultyMath.RoundAwayFromZero(__result);
            }
        }
    }
}

/// <summary>
/// 多人「獵殺標記」全隊意圖同步：
/// 原版 AttackIntent.GetSingleDamage 只以本地玩家自己（LocalContext.GetMe）做傷害預覽；
/// 在「獵殺標記」生效時，統一改以「被標記的存活玩家」計算預覽傷害，讓所有隊友頭上看到的數字與實際集火傷害完全一致！
/// </summary>
[HarmonyPatch(typeof(AttackIntent), nameof(AttackIntent.GetSingleDamage))]
internal static class FocusHuntIntentPreviewPatch
{
    private static bool Prefix(
        AttackIntent __instance,
        Creature owner,
        ref int __result)
    {
        if (owner == null || owner.Side != CombatSide.Enemy)
        {
            return true;
        }

        ICombatState? combatState = owner.CombatState;
        IRunState? runState = combatState?.RunState;
        if (combatState == null || runState == null || combatState.PlayerCreatures.Count < 2)
        {
            return true;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts is not { HasFocusHunt: true })
        {
            return true;
        }

        Creature? hunted = combatState.PlayerCreatures
            .FirstOrDefault(c => c.IsAlive && c.GetPower<HuntedTargetPower>() != null);
        if (hunted == null)
        {
            return true;
        }

        Player? me = LocalContext.GetMe(combatState);
        if (me?.Creature == hunted)
        {
            return true;
        }

        Func<decimal>? calc = __instance.DamageCalc;
        if (calc == null)
        {
            return true;
        }

        decimal baseDamage = calc();
        decimal modified = Hook.ModifyDamage(
            runState,
            combatState,
            hunted,
            owner,
            baseDamage,
            ValueProp.Move,
            null,
            null,
            ModifyDamageHookType.All,
            CardPreviewMode.None,
            out _);

        __result = Math.Max(0, (int)modified);
        return false;
    }
}
