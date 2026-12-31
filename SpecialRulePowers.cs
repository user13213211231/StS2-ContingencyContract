using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Content.Patches;
using STS2RitsuLib.Utils;

namespace ActDifficultyScaler;

/// <summary>
/// 自訂狀態 14（可破解機制・套用於玩家）：神經損傷（Amount = 距離引爆的剩餘受擊次數：3 → 2 → 1 → 引爆並重置為 3）
/// 僅在承受敵方未被格擋的傷害時推進計數（完全格擋即可安全控條）；疊滿 3 次才爆發一次額外傷害並清空。
/// </summary>
public sealed class NervousImpairmentPower : ModPowerTemplate
{
    private static bool _bursting;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int _cooldownRound = -1;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_IMPAIRMENT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_IMPAIRMENT.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        // 新回合解除爆條冷卻（並確保計數回到 3）
        if (side == CombatSide.Player && _cooldownRound > 0 && combatState.RoundNumber > _cooldownRound)
        {
            _cooldownRound = -1;
            if (Amount <= 0)
            {
                SetAmount(3, silent: true);
                InvokeDisplayAmountChanged();
            }
        }

        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_bursting ||
            target != Owner ||
            Owner == null ||
            !Owner.IsAlive ||
            dealer?.Side != CombatSide.Enemy ||
            result.UnblockedDamage <= 0)
        {
            return;
        }

        int currentRound = Owner.CombatState?.RoundNumber ?? 0;

        // 爆條當回合已進入冷卻（CD），避免同一回合連續多段打擊重複觸發
        if (_cooldownRound == currentRound)
        {
            return;
        }

        if (Amount > 1)
        {
            SetAmount(Amount - 1, silent: true);
            InvokeDisplayAmountChanged();
            return;
        }

        // 累積滿 3 次：引爆神經損傷、進入本回合冷卻並附加【神經震盪（下／本回合限打 1 張攻擊牌）】
        _cooldownRound = currentRound;
        SetAmount(3, silent: true);
        InvokeDisplayAmountChanged();
        Flash();

        int burstDamage = 8;
        int burstWeak = 0;
        int burstFrail = 0;
        IRunState? runState = Owner.CombatState?.RunState;
        bool isAlterNervous = false;
        if (runState != null && Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts != null)
        {
            if (contracts.NervousImpairmentBurstDamage > 0) burstDamage = contracts.NervousImpairmentBurstDamage;
            burstWeak = contracts.NervousImpairmentBurstWeak;
            burstFrail = contracts.NervousImpairmentBurstFrail;
            isAlterNervous = contracts.Sami.IsAlterSigned("nervous_impairment");
        }

        // 【異格】深淵神經崩壞：開啟銀凇 DLC 時爆條同步推進坍縮值 +1！
        if (isAlterNervous && runState is RunState concreteNervous && Entry.IsAuthoritativeHost() &&
            Entry.TryGetContractState(concreteNervous, out ContractRunState? nSt) && nSt is { Sami.Enabled: true })
        {
            SamiCollapseTransition? tr = null;
            Entry.ContractState.Modify(concreteNervous, s =>
            {
                int seed = DeterministicHash.Combine(concreteNervous.Rng.StringSeed, "alter_nervous", concreteNervous.TotalFloor, s.Sami.CollapseValue);
                tr = SamiCollapseEngine.AdjustCollapse(s.Sami, +1, seed);
            });
            if (tr != null)
            {
                ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(concreteNervous));
                await DifficultyCombatModel.SyncConvergenceMaxHpAsync(concreteNervous);
                SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(tr);
                SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                DifficultyHudPanel.RefreshActive();
            }
        }

        _bursting = true;
        try
        {
            await CreatureCmd.Damage(
                choiceContext,
                Owner,
                burstDamage,
                ValueProp.Unblockable | ValueProp.Unpowered,
                null,
                null);

            if (Owner.IsAlive)
            {
                if (burstWeak > 0)
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, Owner, burstWeak, null, null);
                }

                if (burstFrail > 0)
                {
                    await PowerCmd.Apply<FrailPower>(choiceContext, Owner, burstFrail, null, null);
                }

                // 施加【神經震盪】：本／下個玩家回合內最多只能打出 1 張攻擊牌（原版暈眩削弱版）
                if (Owner.GetPower<NervousShockPower>() == null)
                {
                    await PowerCmd.Apply<NervousShockPower>(choiceContext, Owner, 1, null, null);
                }
            }
        }
        finally
        {
            _bursting = false;
        }
    }
}

/// <summary>
/// 自訂狀態 20（神經損傷爆條減益）：神經震盪（Amount = 本回合剩餘可打出攻擊牌數，預設 1）
/// 玩家在該回合內最多只能打出 1 張攻擊牌，於玩家回合結束自動解除。
/// </summary>
public sealed class NervousShockPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_SHOCK.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_SHOCK.description");
            loc.Add("Amount", Math.Max(0, Amount));
            return loc;
        }
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner == null || card?.Owner?.Creature != Owner)
        {
            return true;
        }

        if (card.Type == CardType.Attack && Amount <= 0)
        {
            return false;
        }

        return true;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner != null && card?.Owner?.Creature == Owner && card.Type == CardType.Attack && Amount > 0)
        {
            SetAmount(Math.Max(0, Amount - 1), silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Owner != null)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 15（可破解＋破膜暈眩）：偏折力場（Amount = 整場戰鬥總剩餘偏折次數：3 或 5）
/// 總計前 N 次受到攻擊減傷 50%（不再每回合刷新）；最後 1 次力場被擊破歸零時，該敵人立刻陷入暈眩 1 回合！
/// </summary>
public sealed class DeflectionFieldPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "DEFLECTION_FIELD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "DEFLECTION_FIELD.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 0.50m;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || Amount <= 0)
        {
            return;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();

        if (next == 0)
        {
            Flash();
            if (Owner.IsAlive && Owner.Side == CombatSide.Enemy && !CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
            {
                await CreatureCmd.Stun(Owner);
                if (Entry.TryGetContractState(Owner.CombatState?.RunState, out ContractRunState? dfSt) &&
                    dfSt != null && dfSt.Sami.IsAlterSigned("deflection_field") && Owner.CombatState != null)
                {
                    foreach (Creature e in Owner.CombatState.HittableEnemies.Where(x => x.IsAlive).ToList())
                    {
                        await PowerCmd.Apply<VulnerablePower>(choiceContext, e, 2, Owner, null);
                    }
                }
            }

            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 16（尖滅測試・可破解＋正反饋）：游擊隊傳令兵（Amount = 全場光環增傷與減傷百分比：15 或 25）
/// 只要此敵人存活，場上所有敵人攻擊 +Amount%、受擊減傷 (Amount == 25 ? 20 : 15)%；
/// 優先擊殺此傳令兵時，光環立刻瓦解，且其餘所有存活敵人立刻獲得 2 層虛弱！
/// </summary>
public sealed class HeraldLeaderPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HERALD_LEADER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "HERALD_LEADER.description");
            loc.Add("Amount", Amount);
            loc.Add("Reduce", Amount >= 25 ? 20 : 15);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (dealer?.Side == CombatSide.Enemy)
        {
            return 1m + (Amount / 100m);
        }

        if (target?.Side == CombatSide.Enemy)
        {
            decimal reducePct = Amount >= 25 ? 20m : 15m;
            return (100m - reducePct) / 100m;
        }

        return 1m;
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var otherEnemies = combatState.HittableEnemies.Where(e => e != Owner && e.IsAlive).ToList();
        if (otherEnemies.Count > 0 && !CustomPowerHelpers.IsAbyssModeActive(combatState.RunState))
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, otherEnemies, 2, null, null);
        }
    }
}

/// <summary>
/// 自訂狀態 17（尖滅測試・可破解＋正反饋）：萊茵修復工程師（Amount = 每次修復比例：8 或 14%）
/// 敵方每回合結束為血量比例最低的存活友軍回復 Amount% 生命並補甲（逐回合衰減 20%）；
/// 優先擊殺工程師時，全體玩家奪取維修物資：回復 4 / 6 點生命並獲得 1 點能量！
/// </summary>
public sealed class RhineEngineerPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "RHINE_ENGINEER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RHINE_ENGINEER.description");
            loc.Add("Amount", Amount);
            loc.Add("HealReward", Amount >= 14 ? 6 : 4);
            return loc;
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        // 絕不治療自己：僅修復其他血量比例最低的存活隊友；若場上只剩自己則不觸發
        var others = aliveEnemies.Where(e => e != Owner).ToList();
        if (others.Count == 0) return;

        Creature target = others
            .OrderBy(e => e.MaxHp > 0 ? (decimal)e.CurrentHp / e.MaxHp : 1m)
            .ThenBy(e => e.CurrentHp)
            .First();

        decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(target.MaxHp * Amount / 100m));
        await CreatureCmd.Heal(target, healAmt);

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        int roundNum = Math.Max(1, combatState.RoundNumber);
        decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNum - 1);
        int baseBlock = Amount >= 14 ? 9 : 5;
        decimal gainBlock = Math.Max(1m, DifficultyMath.RoundAwayFromZero(baseBlock * playerCount * decay));
        await CreatureCmd.GainBlock(target, gainBlock, ValueProp.Unpowered, null, fast: true);
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null || CustomPowerHelpers.IsAbyssModeActive(combatState.RunState)) return;

        decimal healReward = Amount >= 14 ? 6m : 4m;
        foreach (Creature p in combatState.PlayerCreatures.Where(c => c.IsAlive && c.Player != null))
        {
            await CreatureCmd.Heal(p, healReward);
            await PlayerCmd.GainEnergy(1m, p.Player!);
        }
    }
}

/// <summary>
/// 自訂狀態 18（尖滅測試・可破解＋正反饋）：宿主急速癒合（Amount = 每回合回血百分比：6 或 10%）
/// 敵方每回合結束回復 Amount% 最大生命；
/// 當此敵人身上帶有 ≥ 玩家人數 種不同負面狀態（Debuff）時，該回合完全禁療且受到攻擊傷害額外 +10%！
/// </summary>
public sealed class RapidHealingPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int RequiredDebuffCount =>
        Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "RAPID_HEALING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RAPID_HEALING.description");
            loc.Add("Amount", Amount);
            loc.Add("Required", RequiredDebuffCount);
            return loc;
        }
    }

    private bool IsSuppressedByDebuffs =>
        Owner != null && Owner.Powers.Count(p => p.Type == PowerType.Debuff) >= RequiredDebuffCount;

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target == Owner && IsSuppressedByDebuffs && props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable) &&
            !CustomPowerHelpers.IsAbyssModeActive(Owner?.CombatState?.RunState))
        {
            return 1.10m;
        }

        return 1m;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (IsSuppressedByDebuffs)
        {
            return;
        }

        decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * Amount / 100m));
        await CreatureCmd.Heal(Owner, healAmt);
    }
}

/// <summary>
/// 自訂狀態 19（破甲專精＋正反饋）：穿甲弩箭（Amount = 對有護甲玩家的攻擊增傷百分比：25 或 40%）
/// 當目標玩家帶有護甲（Block > 0）時，敵方攻擊傷害提高 Amount%（直接反映在敵方頭上攻擊意圖數字！）；
/// 正反饋：每當玩家單次攻擊對其造成 ≥15 點傷害，攻擊者立刻獲得 3 / 5 點護甲（以攻代守）！
/// </summary>
public sealed class PiercingBoltsPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "PIERCING_BOLTS.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "PIERCING_BOLTS.description");
            loc.Add("Amount", Amount);
            loc.Add("CounterBlock", Amount >= 40 ? 5 : 3);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target == null || Amount <= 0)
        {
            return 1m;
        }

        if (!target.IsPlayer || target.IsPet || target.Block <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount / 100m);
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || dealer == null || dealer.Side != CombatSide.Player || !dealer.IsAlive)
        {
            return;
        }

        if (!props.HasFlag(ValueProp.Move) || result.TotalDamage < 15 || CustomPowerHelpers.IsAbyssModeActive(Owner?.CombatState?.RunState))
        {
            return;
        }

        decimal counterBlock = Amount >= 40 ? 5m : 3m;
        await CreatureCmd.GainBlock(dealer, counterBlock, ValueProp.Unpowered, null, fast: true);
    }
}

/// <summary>
/// 自訂狀態 20（尖滅測試・無冑盟隱匿）：戰場幽靈（Amount = 單體減傷百分比：35 或 50%）
/// 受到單體攻擊傷害降低 Amount%；受到全體 AOE 攻擊命中立刻解除隱匿並施加 2 層易傷，或場上只剩自己時自動顯形！
/// </summary>
public sealed class BattlefieldGhostPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BATTLEFIELD_GHOST.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BATTLEFIELD_GHOST.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Owner == null || Amount <= 0) return 1m;
        if (dealer?.Side != CombatSide.Player) return 1m;
        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable)) return 1m;

        // 全體 AOE 攻擊不受單體隱匿減傷
        if (cardSource?.TargetType == TargetType.AllEnemies)
        {
            return 1m;
        }

        return Math.Max(0.10m, 1m - (Amount / 100m));
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsAlive) return;
        if (dealer?.Side != CombatSide.Player) return;

        if (cardSource?.TargetType == TargetType.AllEnemies && props.HasFlag(ValueProp.Move))
        {
            await PowerCmd.Remove<BattlefieldGhostPower>(Owner);
            if (!CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
            {
                await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, 2, dealer, null);
            }
        }
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || Owner == null || !Owner.IsAlive || creature == Owner) return;
        if (creature.Side != CombatSide.Enemy) return;

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        bool anyOtherAlive = combatState.HittableEnemies.Any(e => e != Owner && e.IsAlive);
        if (!anyOtherAlive)
        {
            await PowerCmd.Remove<BattlefieldGhostPower>(Owner);
        }
    }
}

/// <summary>
/// 自訂狀態 25（PRTS 淬火塵霾・可破解機制）：薩卡茲哨兵（Amount = 警報給予全體敵人的力量：2 或 4）
/// 未受擊前保持靜默；一旦受到傷害且未被當場擊殺，立刻拉響警報（移除自身哨兵狀態）並給予全場存活敵人 +Amount 力量與 6/10 × 玩家人數 護甲！
/// </summary>
public sealed class SarkazSentinelPower : ModPowerTemplate
{
    private bool _alarmTriggered;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int BaseBlock
    {
        get
        {
            IRunState? runState = Owner?.CombatState?.RunState;
            if (runState != null &&
                Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
                contracts is { SarkazSentinelBlock: > 0 })
            {
                return contracts.SarkazSentinelBlock;
            }

            return Amount >= 4 ? 10 : 6;
        }
    }

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SARKAZ_SENTINEL.title");

    public override LocString Description
    {
        get
        {
            int players = Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SARKAZ_SENTINEL.description");
            loc.Add("Amount", Amount);
            loc.Add("BlockAmount", BaseBlock * players);
            return loc;
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_alarmTriggered || target != Owner || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        if (result.TotalDamage <= 0 && result.UnblockedDamage <= 0)
        {
            return;
        }

        _alarmTriggered = true;
        int strGain = Math.Max(1, Amount);
        int blkBase = BaseBlock;
        ICombatState? combatState = Owner.CombatState;

        await PowerCmd.Remove(this);

        if (combatState == null) return;
        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        decimal blkGain = blkBase * playerCount;
        await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, strGain, Owner, null);
        bool isAlterSentinel = Entry.TryGetContractState(combatState.RunState, out ContractRunState? senSt) &&
                               senSt != null && senSt.Sami.IsAlterSigned("sarkaz_sentinel");
        if (isAlterSentinel)
        {
            await PowerCmd.Apply<ArtifactPower>(choiceContext, aliveEnemies, 1, Owner, null);
        }
        foreach (Creature enemy in aliveEnemies)
        {
            await CreatureCmd.GainBlock(enemy, blkGain, ValueProp.Unpowered, null, fast: true);
            await TrySwitchEnemyToAttackIntentAsync(enemy);
        }
    }

    private static async Task TrySwitchEnemyToAttackIntentAsync(Creature enemy)
    {
        MonsterModel? monster = enemy.Monster;
        if (monster == null || !enemy.IsAlive) return;

        // 若原本已經是攻擊意圖則維持不變
        if (monster.NextMove?.Intents != null && monster.NextMove.Intents.Any(i => i is AttackIntent))
        {
            return;
        }

        MonsterMoveStateMachine? sm = monster.MoveStateMachine;
        if (sm?.States == null || sm.States.Count == 0) return;

        var attackMoves = sm.States.Values
            .OfType<MoveState>()
            .Where(ms => ms.Intents != null && ms.Intents.Any(i => i is AttackIntent))
            .OrderBy(ms => ms.StateId, StringComparer.Ordinal)
            .ToList();

        if (attackMoves.Count == 0) return;

        int pickIdx = (int)(Math.Abs((long)(enemy.CombatId ?? 0u)) % attackMoves.Count);
        MoveState chosenMove = attackMoves[pickIdx];
        try
        {
            monster.SetMoveImmediate(chosenMove, forceTransition: true);
            NCreature? node = NCombatRoom.Instance?.GetCreatureNode(enemy);
            if (node != null)
            {
                await node.RefreshIntents();
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] SarkazSentinel failed switching intent for {enemy.Name}: {ex.Message}");
        }
    }
}

/// <summary>
/// 自訂狀態 26（PRTS 淬火塵霾）：凋亡損傷（Amount = 距離爆發剩餘破甲次數，滿 3 次爆發）
/// 每次承受敵方破甲傷害計數 -1；歸零爆發傷害、2 層虛弱並使下回合開始失去 1 點能量（爆條當回合進冷卻）。
/// </summary>
public sealed class NecrosisImpairmentPower : ModPowerTemplate
{
    private const int Threshold = 3;
    private int _cooldownRound = -1;
    private bool _loseEnergyNextTurn;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NECROSIS_IMPAIRMENT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NECROSIS_IMPAIRMENT.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsPlayer || Owner.IsPet || !Owner.IsAlive) return;
        if (dealer?.Side != CombatSide.Enemy || result.UnblockedDamage <= 0) return;

        int curRound = Owner.CombatState?.RoundNumber ?? 0;
        if (_cooldownRound == curRound) return;

        int remaining = Amount - 1;
        if (remaining > 0)
        {
            SetAmount(remaining, silent: true);
            InvokeDisplayAmountChanged();
            return;
        }

        _cooldownRound = curRound;
        _loseEnergyNextTurn = true;
        SetAmount(Threshold, silent: true);
        InvokeDisplayAmountChanged();
        Flash();

        IRunState? runState = Owner.CombatState?.RunState;
        int burstDmg = 6;
        int burstWeak = 2;
        if (runState != null && Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts != null)
        {
            if (contracts.NecrosisBurstDamage > 0) burstDmg = contracts.NecrosisBurstDamage;
            if (contracts.NecrosisBurstWeak > 0) burstWeak = contracts.NecrosisBurstWeak;
        }

        await CreatureCmd.Damage(choiceContext, Owner, burstDmg, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        if (Owner.IsAlive && burstWeak > 0)
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, Owner, burstWeak, null, null);
        }
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _loseEnergyNextTurn && Owner?.Player != null && Owner.IsAlive)
        {
            _loseEnergyNextTurn = false;
            await PlayerCmd.LoseEnergy(1m, Owner.Player);
        }
    }
}

/// <summary>
/// 自訂狀態 27（PRTS 戰術演習）：高能源石蟲・高能自爆（Amount = 死亡自爆傷害：6 或 10，可被護甲格擋）
/// </summary>
public sealed class VolatileSlugPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "VOLATILE_SLUG.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "VOLATILE_SLUG.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null || Amount <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var alivePlayers = combatState.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet).ToList();
        if (alivePlayers.Count > 0)
        {
            await CreatureCmd.Damage(choiceContext, alivePlayers, Amount, ValueProp.Unpowered, Owner);
            if (Entry.TryGetContractState(combatState.RunState, out ContractRunState? slugSt) &&
                slugSt != null && slugSt.Sami.IsAlterSigned("volatile_slug"))
            {
                foreach (Creature p in alivePlayers.Where(x => x.IsAlive))
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, p, 1, Owner, null);
                }
            }
        }
    }
}
