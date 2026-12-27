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
    }

    private void ResetTurnCardCounters()
    {
        _powerCardsPlayedThisTurn.Clear();
        _skillCardsPlayedThisTurn.Clear();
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
        ContractRunState? contracts)
    {
        decimal mult = contracts?.PlayerAttackMultiplier ?? 1m;
        if (config != null && config.HasSupport(SupportContractCatalog.OrdnanceId))
        {
            mult *= 1.30m;
        }

        return mult;
    }

    internal static decimal GetEffectivePlayerBlockMultiplier(
        DifficultyRunConfig? config,
        ContractRunState? contracts)
    {
        decimal mult = contracts?.PlayerBlockMultiplier ?? 1m;
        if (config != null && config.HasSupport(SupportContractCatalog.PrepId))
        {
            mult *= 1.35m;
        }

        return mult;
    }

    internal static bool ShouldApplySingleHitCap(
        IRunState runState,
        DifficultyRunConfig config,
        ContractRunState? contracts)
    {
        if (config.AttackMaxSingleHitDamage <= 0) return false;
        return runState.CurrentActIndex >= 1 ||
               (contracts?.ExtraEnemyAttackBonusFraction ?? 0m) > 0m ||
               (contracts?.HasFocusHunt ?? false);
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

        if (dealer?.Side == CombatSide.Player &&
            props.HasFlag(ValueProp.Move) &&
            !props.HasFlag(ValueProp.Unblockable))
        {
            return GetEffectivePlayerAttackMultiplier(config, contracts);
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
            if (runState.CurrentActIndex <= 0) return 1m;
            return config.GetBlockMultiplier(runState.CurrentActIndex);
        }

        if (target?.Side == CombatSide.Player)
        {
            return GetEffectivePlayerBlockMultiplier(config, contracts);
        }

        return 1m;
    }

    // === 目標：絕密作戰（小盾卡牌固定減格擋，但基礎格擋 >= 12 的大盾牌反而獲得重甲補償！） ===
    public override decimal ModifyBlockAdditive(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target?.Side != CombatSide.Player || cardSource == null || block <= 0m)
        {
            return 0m;
        }

        IRunState? runState = target.CombatState?.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts is not { TopSecretFlatBlockPenalty: > 0 })
        {
            return 0m;
        }

        return block >= 12m
            ? contracts.TopSecretFlatBlockPenalty
            : -contracts.TopSecretFlatBlockPenalty;
    }

    // === 目標：戰略調度（限制每回合可打出的能力牌 / 技能牌次數） ===
    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (card?.Owner == null) return true;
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

    // === 紀錄本回合能力／技能牌出牌次數（供目標：戰略調度使用） ===
    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card?.Owner == null) return Task.CompletedTask;

        ulong netId = card.Owner.NetId;

        if (card.Type == CardType.Power)
        {
            _powerCardsPlayedThisTurn[netId] = _powerCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }
        else if (card.Type == CardType.Skill)
        {
            _skillCardsPlayedThisTurn[netId] = _skillCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }

        return Task.CompletedTask;
    }

    // === 每回合基礎能量上限：協同戰術：技巧（+1） ===
    public override decimal ModifyMaxEnergy(Player player, decimal amount)
    {
        IRunState? runState = player?.RunState ?? CurrentRunState;
        if (runState == null) return amount;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);

        decimal result = amount;
        if (config != null && config.HasSupport(SupportContractCatalog.TacticsId))
        {
            result += 1m;
        }

        return result;
    }

    // === 戰鬥開場：敵我狀態、源石環境：侵蝕（暫時壓低生命上限）、協同戰術：備戰 ===
    public override async Task BeforeCombatStartLate()
    {
        _currentHuntedNetId = 0;
        _erosionSnapshots.Clear();
        ResetTurnCardCounters();

        IRunState? runState = CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        var choiceContext = new ThrowingPlayerChoiceContext();

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        var enemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (enemies.Count > 0 && contracts != null)
        {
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
                var engCandidates = enemies.Where(e => e != heraldTarget).ToList();
                Creature engTarget = engCandidates.Count > 0
                    ? engCandidates[pickRng.Next(engCandidates.Count)]
                    : enemies[0];
                await PowerCmd.Apply<RhineEngineerPower>(choiceContext, engTarget, contracts.RhineEngineerHealPercent, null, null);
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
                foreach (ContractPowerGrant grant in contracts.GetPlayerStartPowers())
                {
                    await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, players, grant.Amount);
                }
            }
        }
    }

    // === 戰鬥結束：自動復原「源石環境：侵蝕」＋ 發放「目標：營養工作餐」戰勝補給 ===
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
        ResetTurnCardCounters();

        // 目標：營養工作餐（戰勝正反饋：全體存活玩家回復生命並獲額外金幣，不受醫療封鎖與預算緊縮扣減）
        if (runState != null &&
            Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts != null &&
            (contracts.NutritiousVictoryHeal > 0 || contracts.NutritiousVictoryGold > 0) &&
            runState.Players.Any(p => p.Creature.IsAlive))
        {
            ContractRewardExecutor.IsGrantingReward = true;
            try
            {
                foreach (Player player in runState.Players)
                {
                    if (contracts.NutritiousVictoryHeal > 0 && player.Creature.IsAlive)
                    {
                        await CreatureCmd.Heal(player.Creature, contracts.NutritiousVictoryHeal);
                    }

                    if (contracts.NutritiousVictoryGold > 0)
                    {
                        await PlayerCmd.GainGold(contracts.NutritiousVictoryGold, player);
                    }
                }
            }
            finally
            {
                ContractRewardExecutor.IsGrantingReward = false;
            }
        }
    }

    // === 環境：險峻地勢 — 每回合抽牌後隨機塞入【險峻地塊】並檢查左右邊緣自動消耗 ===
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == null || !player.Creature.IsAlive) return;

        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.RuggedTerrainPerTurn <= 0)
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

        await CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, player);
    }

    public override Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        cardPlay?.Card?.Owner != null
            ? CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, cardPlay.Card.Owner)
            : Task.CompletedTask;

    public override Task AfterCardDiscarded(PlayerChoiceContext choiceContext, CardModel card) =>
        card?.Owner != null
            ? CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, card.Owner)
            : Task.CompletedTask;

    public override Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal) =>
        card?.Owner != null
            ? CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, card.Owner)
            : Task.CompletedTask;

    public override Task AfterCardChangedPilesLate(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (card?.Owner != null && (oldPileType == PileType.Hand || card.Pile?.Type == PileType.Hand))
        {
            return CheckAndAutoExhaustEdgeTerrainAsync(new ThrowingPlayerChoiceContext(), card.Owner);
        }

        return Task.CompletedTask;
    }

    private async Task CheckAndAutoExhaustEdgeTerrainAsync(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == null || !player.Creature.IsAlive) return;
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

                // 輕微正反饋：成功透過操作把險峻地塊推至邊緣清除時，給予 2 點護甲！
                if (player.Creature.IsAlive)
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

            if (energyLoss > 0)
            {
                foreach (Creature participant in participants)
                {
                    if (participant.Player != null && participant.IsAlive)
                    {
                        await PlayerCmd.LoseEnergy(energyLoss, participant.Player);
                    }
                }
            }

            // 多人「獵殺標記」：每回合確定性輪換標記 1 位存活玩家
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

    // === 洗牌觸發：目標：效率低下（塞入暈眩） ＋ 協同戰術：重部署（回復 1 能量） ===
    public override async Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
    {
        if (shuffler?.Creature == null || !shuffler.Creature.IsAlive) return;

        IRunState? runState = shuffler.RunState ?? CurrentRunState;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        if (contracts is { ShuffleDazedCount: > 0 })
        {
            await CardPileCmd.AddToCombatAndPreview<Dazed>(
                shuffler.Creature,
                PileType.Discard,
                contracts.ShuffleDazedCount,
                null,
                CardPilePosition.Bottom);
        }

        if (config != null && config.HasSupport(SupportContractCatalog.RedeployId))
        {
            await PlayerCmd.GainEnergy(1m, shuffler);
        }
    }

    // === 隊友陣亡觸發：獵殺標記暴走獎勵 ＋ 陣亡狂潮 ===
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature == null || creature.Side != CombatSide.Player)
        {
            return;
        }

        ICombatState? combatState = creature.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null) return;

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

    // === 回合結束：敵方「目標：反裝甲」補充護甲 ===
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

    // === 目標：最後防線（玩家受到敵方破甲傷害時，全場敵人立刻獲得力量） ===
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == null || target.Side != CombatSide.Player || dealer?.Side != CombatSide.Enemy || result.UnblockedDamage <= 0)
        {
            return;
        }

        ICombatState? combatState = target.CombatState ?? CurrentCombatState;
        IRunState? runState = combatState?.RunState ?? CurrentRunState;
        if (combatState == null || runState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            (contracts.LastLinePenaltyStrength <= 0 && contracts.LastLinePenaltyBlock <= 0))
        {
            return;
        }

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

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
    }

    // === 玩家抽牌調整（隱秘行動 / 乏力 / 協同戰術：突擊 & 重部署） ===
    public override decimal ModifyHandDraw(Player player, decimal count)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null) return count;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        decimal result = count;

        if (contracts != null)
        {
            if (contracts.EveryTurnDrawPenalty > 0)
            {
                result = Math.Max(3m, result - contracts.EveryTurnDrawPenalty);
            }

            if (contracts.FirstTurnDrawPenalty > 0 && combatState != null && combatState.RoundNumber == 1)
            {
                result = Math.Max(1m, result - contracts.FirstTurnDrawPenalty);
            }
        }

        if (config != null)
        {
            if (config.HasSupport(SupportContractCatalog.AssaultId))
            {
                result += 2m;
            }

            if (config.HasSupport(SupportContractCatalog.RedeployId) &&
                combatState != null &&
                combatState.RoundNumber == 1)
            {
                result += 2m;
            }
        }

        return Math.Min(10m, result);
    }

    // === 營火回血倍率 ===
    public override decimal ModifyRestSiteHealAmount(Creature creature, decimal amount)
    {
        IRunState? runState = creature.Player?.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.HealMultiplier == 1m ||
            amount <= 0m)
        {
            return amount;
        }

        return Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * contracts.HealMultiplier));
    }

    // === 商店價格倍率 ===
    public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal cost)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.ShopPriceMultiplier == 1m ||
            cost <= 0m)
        {
            return cost;
        }

        return DifficultyMath.RoundAwayFromZero(cost * contracts.ShopPriceMultiplier);
    }

    // === 金幣倍率（簽署終極協議發放的戰術補償不受扣減） ===
    public override decimal ModifyGoldGained(Player player, decimal amount)
    {
        if (ContractRewardExecutor.IsGrantingReward) return amount;

        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.GoldMultiplier == 1m ||
            amount <= 0m)
        {
            return amount;
        }

        return Math.Max(0m, DifficultyMath.RoundAwayFromZero(amount * contracts.GoldMultiplier));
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

        // 玩家攻擊倍率四捨五入（高價值目標 / 乏力 / 協同戰術：軍械）
        if (dealer?.Side == CombatSide.Player &&
            props.HasFlag(ValueProp.Move) &&
            !props.HasFlag(ValueProp.Unblockable))
        {
            decimal playerMult = DifficultyCombatModel.GetEffectivePlayerAttackMultiplier(config, contracts);
            if (playerMult != 1m)
            {
                __result = DifficultyMath.RoundAwayFromZero(__result);
            }

            return;
        }

        if (!DifficultyCombatModel.IsEnemyAttackDamage(target, props, dealer, cardSource)) return;

        decimal mult = DifficultyCombatModel.GetEffectiveAttackMultiplier(runState, config, contracts, target);
        bool applyCap = DifficultyCombatModel.ShouldApplySingleHitCap(runState, config, contracts);
        if (mult == 1m && !applyCap) return;

        if (mult != 1m)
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
            decimal playerBlockMult = DifficultyCombatModel.GetEffectivePlayerBlockMultiplier(config, contracts);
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
