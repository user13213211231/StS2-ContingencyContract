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
/// 追蹤正在執行或預覽中的「連擊過載」多段攻擊，確保多段攻擊的單段傷害正確套用 70% 平衡縮放（單段攻擊不受影響）。
/// </summary>
internal static class MultiHitOverloadTracker
{
    public const decimal MultiHitDamageMultiplier = 0.70m;
    private static readonly HashSet<AttackCommand> OverloadedCommands = new(ReferenceEqualityComparer.Instance);
    private static readonly Stack<AttackCommand> ActiveCommands = new();
    private static readonly Stack<Creature> PreviewingAttackers = new();

    public static void MarkOverloaded(AttackCommand cmd) => OverloadedCommands.Add(cmd);

    public static void PushCommand(AttackCommand cmd) => ActiveCommands.Push(cmd);

    public static void PopCommand(AttackCommand cmd)
    {
        if (ActiveCommands.Count > 0 && ReferenceEquals(ActiveCommands.Peek(), cmd))
        {
            ActiveCommands.Pop();
        }

        OverloadedCommands.Remove(cmd);
    }

    public static void PushPreview(Creature attacker) => PreviewingAttackers.Push(attacker);

    public static void PopPreview(Creature attacker)
    {
        if (PreviewingAttackers.Count > 0 && ReferenceEquals(PreviewingAttackers.Peek(), attacker))
        {
            PreviewingAttackers.Pop();
        }
    }

    public static bool IsOverloadedMultiHitFor(Creature? dealer)
    {
        if (dealer == null) return false;
        if (PreviewingAttackers.Count > 0 && ReferenceEquals(PreviewingAttackers.Peek(), dealer))
        {
            return true;
        }

        if (ActiveCommands.Count > 0)
        {
            AttackCommand top = ActiveCommands.Peek();
            if (ReferenceEquals(top.Attacker, dealer) && OverloadedCommands.Contains(top))
            {
                return true;
            }
        }

        return false;
    }

    public static void Clear()
    {
        OverloadedCommands.Clear();
        ActiveCommands.Clear();
        PreviewingAttackers.Clear();
    }
}

/// <summary>
/// 自訂狀態 1：連擊過載（敵我皆可套用）
/// 凡是具有多段攻擊（原始段數 >= 2）的技能或卡牌，段數額外 +層數，且單段傷害調整為原本的 70%（例：11×2 → 8×4）。
/// </summary>
public sealed class MultiHitOverloadPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MULTI_HIT_OVERLOAD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MULTI_HIT_OVERLOAD.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task BeforeAttack(AttackCommand command)
    {
        if (command.Attacker == Owner && Amount > 0)
        {
            MultiHitOverloadTracker.PushCommand(command);
        }

        return Task.CompletedTask;
    }

    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (command.Attacker == Owner)
        {
            MultiHitOverloadTracker.PopCommand(command);
        }

        return Task.CompletedTask;
    }

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (attack.Attacker == Owner && hitCount > 1 && Amount > 0)
        {
            MultiHitOverloadTracker.MarkOverloaded(attack);
            return hitCount + Amount;
        }

        return hitCount;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return MultiHitOverloadTracker.IsOverloadedMultiHitFor(Owner)
            ? MultiHitOverloadTracker.MultiHitDamageMultiplier
            : 1m;
    }
}

/// <summary>
/// 自訂狀態 2：交戰區限制（套用於我方玩家血條下方）
/// 層數顯示本回合剩餘可打出牌數，每回合開始自動重置為上限值。
/// </summary>
public sealed class TempoShacklePower : ModPowerTemplate
{
    public const int DefaultTurnCardLimit = 6;
    private int _turnLimit = DefaultTurnCardLimit;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "TEMPO_SHACKLE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "TEMPO_SHACKLE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Amount > 0)
        {
            _turnLimit = Amount;
        }

        return Task.CompletedTask;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card.Owner != Owner.Player)
        {
            return true;
        }

        return Amount > 0;
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (Owner?.Player != null && cardPlay?.Card?.Owner == Owner.Player && Amount > 0)
        {
            SetAmount(Math.Max(0, Amount - 1), silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _turnLimit > 0)
        {
            SetAmount(_turnLimit, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 3：嗜血反撲（Amount = 吸血百分比，例如 50 代表 50%、100 代表 100%）
/// 每次造成未被格擋的傷害時，回復對應比例的生命（至少 1 點）。
/// </summary>
public sealed class BloodthirstPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BLOODTHIRST_PROTOCOL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BLOODTHIRST_PROTOCOL.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer != Owner || Owner == null || !Owner.IsAlive || Amount <= 0 || result.UnblockedDamage <= 0)
        {
            return;
        }

        decimal healAmount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(result.UnblockedDamage * Amount / 100m));
        await CreatureCmd.Heal(Owner, healAmount);
    }
}

/// <summary>
/// 自訂狀態 4（多人專屬）：獵殺標記
/// 標記本回合敵方全體集火的目標玩家；其餘隊友獲得護甲時自動轉移給此目標。
/// </summary>
public sealed class HuntedTargetPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HUNTED_TARGET.title");

    public override LocString Description =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HUNTED_TARGET.description");
}

/// <summary>
/// 自訂狀態 5（多人專屬）：命運鎖鏈（Amount = 連帶傷害百分比，例如 25 或 50）
/// 任一玩家受到未被格擋的傷害時，所有其他存活隊友承受對應比例的連帶生命流失。
/// </summary>
public sealed class FateChainPower : ModPowerTemplate
{
    private static bool _propagating;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FATE_CHAIN.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FATE_CHAIN.description");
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
        if (_propagating || target != Owner || Owner == null || Amount <= 0 || result.UnblockedDamage <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null)
        {
            return;
        }

        var teammates = combatState.PlayerCreatures
            .Where(c => c != Owner && c.IsAlive)
            .OrderBy(c => c.Player?.NetId ?? 0UL)
            .ToList();

        if (teammates.Count == 0)
        {
            return;
        }

        decimal sharedLoss = Math.Max(1m, DifficultyMath.RoundAwayFromZero(result.UnblockedDamage * Amount / 100m));

        _propagating = true;
        try
        {
            foreach (Creature mate in teammates)
            {
                if (mate.IsAlive)
                {
                    await CreatureCmd.Damage(
                        choiceContext,
                        mate,
                        sharedLoss,
                        ValueProp.Unblockable | ValueProp.Unpowered,
                        null,
                        null);
                }
            }
        }
        finally
        {
            _propagating = false;
        }
    }
}

/// <summary>
/// 自訂狀態 7：鐵壁防禦（Amount = 第 1 回合攻擊免傷百分比，例如 30 / 55 / 80）
/// 涵蓋整個第 1 回合（包含玩家第 1 回合與敵方第 1 回合），第 2 回合玩家回合開始時自動移除。
/// </summary>
public sealed class FirstTurnGuardPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRST_TURN_GUARD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRST_TURN_GUARD.description");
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

        decimal clampedReduction = Math.Clamp(Amount, 0, 100);
        return (100m - clampedReduction) / 100m;
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && combatState.RoundNumber >= 2 && Owner != null && Owner.IsAlive)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 8（傳奇終極協議）：曼弗雷德・提卡茲新生（Amount = 本回合剩餘閃避護盾層數；1~2 人為 1 層，3 人以上為 2 層）
/// • 護盾存在時，所有傷害（含攻擊、能力、非攻擊）均閃避降低 50%；單張多段牌的每段攻擊皆各自消耗 1 層。
/// • 若玩家回合結束時護盾已被打空（0 層），下回合不恢復護盾，須待下下回合（隔 1 回合）才重新恢復！
/// </summary>
public sealed class MilitaryTrainingPower : ModPowerTemplate
{
    private int _chargesPerTurn = 1;
    private int _nextRestoreRound = 1;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MILITARY_TRAINING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MILITARY_TRAINING.description");
            loc.Add("Amount", Amount);
            loc.Add("MaxLayers", _chargesPerTurn);
            return loc;
        }
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Amount > 0)
        {
            _chargesPerTurn = Amount;
        }

        _nextRestoreRound = (Owner?.CombatState?.RoundNumber ?? 1) + 1;
        return Task.CompletedTask;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        return 0.50m;
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Amount <= 0)
        {
            return Task.CompletedTask;
        }

        if (result.TotalDamage <= 0 && !props.HasFlag(ValueProp.Move))
        {
            return Task.CompletedTask;
        }

        SetAmount(Math.Max(0, Amount - 1), silent: true);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive)
        {
            return Task.CompletedTask;
        }

        int round = Owner.CombatState?.RoundNumber ?? 1;
        if (Amount <= 0)
        {
            // 本回合盾被打空且不在冷卻期 → 下回合不恢復，下下回合才恢復
            if (_nextRestoreRound <= round)
            {
                _nextRestoreRound = round + 2;
            }
        }
        else
        {
            // 本回合結束仍有盾存在 → 下回合照常補滿
            _nextRestoreRound = round + 1;
        }

        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _chargesPerTurn > 0 && combatState.RoundNumber >= _nextRestoreRound)
        {
            SetAmount(_chargesPerTurn, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 10（傳奇詞條）：薩卡茲騎士・個人訓練（Amount = 單段重擊額外增傷百分比，預設 45%）
/// 敵方發動單段攻擊（非多段攻擊）時，傷害額外提升 Amount%。
/// </summary>
public sealed class KnightTrainingPower : ModPowerTemplate
{
    private bool? _executingSingleHit;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "KNIGHT_TRAINING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "KNIGHT_TRAINING.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSingleHitContext()
    {
        if (_executingSingleHit.HasValue)
        {
            return _executingSingleHit.Value;
        }

        IReadOnlyList<AbstractIntent>? intents = Owner?.Monster?.NextMove?.Intents;
        if (intents == null)
        {
            return false;
        }

        bool hasAttack = false;
        foreach (AbstractIntent intent in intents)
        {
            if (intent is AttackIntent attackIntent)
            {
                hasAttack = true;
                if (attackIntent.Repeats > 1)
                {
                    return false;
                }
            }
        }

        return hasAttack;
    }

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (attack.Attacker == Owner)
        {
            _executingSingleHit = hitCount <= 1;
        }

        return hitCount;
    }

    public override Task BeforeAttack(AttackCommand command)
    {
        if (command.Attacker == Owner && !_executingSingleHit.HasValue)
        {
            int hits = Traverse.Create(command).Field<int>("_hitCount").Value;
            _executingSingleHit = hits <= 1;
        }

        return Task.CompletedTask;
    }

    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (command.Attacker == Owner)
        {
            _executingSingleHit = null;
        }

        return Task.CompletedTask;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Amount <= 0 || !IsSingleHitContext())
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount / 100m);
    }
}

/// <summary>
/// 自訂狀態 12（可破解機制）：編隊協同（Amount = 減傷與增傷百分比，如 15 或 25）
/// 場上有 2 隻以上存活敵人時，攻防同步提升 Amount%；只要優先擊殺小怪至場上僅剩最後 1 隻，效果立刻解除！
/// </summary>
public sealed class FormationSynergyPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FORMATION_SYNERGY.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FORMATION_SYNERGY.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSynergyActive =>
        Owner?.CombatState != null && Owner.CombatState.HittableEnemies.Count(e => e.IsAlive) >= 2;

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (!IsSynergyActive || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (target == Owner)
        {
            decimal clamped = Math.Clamp(Amount, 0, 75);
            return (100m - clamped) / 100m;
        }

        if (dealer == Owner)
        {
            return 1m + (Amount / 100m);
        }

        return 1m;
    }
}

/// <summary>
/// 自訂狀態 13（可破解機制）：陣地推進（Amount = 未受血量傷害時獲得的力量，1 或 2）
/// 只要玩家在該回合對這隻敵人造成至少 1 點生命傷害（破甲見血），敵方回合就不會觸發強化！
/// </summary>
public sealed class FrontlineAdvancePower : ModPowerTemplate
{
    private bool _tookHpDamageThisTurn;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FRONTLINE_ADVANCE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FRONTLINE_ADVANCE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && result.UnblockedDamage > 0)
        {
            _tookHpDamageThisTurn = true;
        }

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            _tookHpDamageThisTurn = false;
            return;
        }

        if (side == CombatSide.Enemy && !_tookHpDamageThisTurn && Owner != null && Owner.IsAlive && Amount > 0)
        {
            Flash();
            await PowerCmd.Apply<StrengthPower>(new BlockingPlayerChoiceContext(), Owner, Amount, Owner, null);
        }
    }
}

/// <summary>
/// 自訂狀態 28（集成戰略藏品「刀舞」專屬狀態）：
/// <summary>
/// 自訂狀態 28（集成戰略藏品「刀舞」）：
/// 每回合每打出 1 張攻擊牌獲得 +1 臨時力量（回合結束時解除）；
/// 每連續打出 3 張攻擊牌獲得 +1 永久力量並額外 +10% 傷害（上限 +50%，打出非攻擊牌時重置連續計數）。
/// 顯示數值 Amount = 當前連續攻擊進度（0～2）。
/// </summary>
public sealed class BladeDancePower : ModPowerTemplate
{
    public const int DamageBonusPerTriggerPercent = 10;
    public const int MaxDamageBonusPercent = 50;

    private int _consecutiveAttacks;
    private int _tempStrengthThisTurn;
    private int _bonusDamagePercent;

    public int BonusDamagePercent => _bonusDamagePercent;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BLADE_DANCE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BLADE_DANCE.description");
            loc.Add("Amount", _consecutiveAttacks);
            loc.Add("TempStr", _tempStrengthThisTurn);
            loc.Add("DmgBonus", _bonusDamagePercent);
            return loc;
        }
    }

    public void ResetInitialDisplay()
    {
        _consecutiveAttacks = 0;
        _tempStrengthThisTurn = 0;
        _bonusDamagePercent = 0;
        SetAmount(0, silent: true);
        InvokeDisplayAmountChanged();
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer == Owner && Owner != null && target?.Side == CombatSide.Enemy && _bonusDamagePercent > 0 && amount > 0m)
        {
            return 1m + (_bonusDamagePercent / 100m);
        }

        return 1m;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner == null || !Owner.IsAlive || card == null || !card.IsMutable || card.Owner?.Creature != Owner)
        {
            return;
        }

        if (card.Type == CardType.Attack)
        {
            _tempStrengthThisTurn++;
            _consecutiveAttacks++;

            bool gainedPermanent = _consecutiveAttacks >= 3;
            if (gainedPermanent)
            {
                _consecutiveAttacks = 0;
                _bonusDamagePercent = Math.Min(MaxDamageBonusPercent, _bonusDamagePercent + DamageBonusPerTriggerPercent);
                Flash();
            }

            SetAmount(_consecutiveAttacks, silent: true);
            InvokeDisplayAmountChanged();

            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, gainedPermanent ? 2m : 1m, Owner, null);
        }
        else if (_consecutiveAttacks > 0)
        {
            _consecutiveAttacks = 0;
            SetAmount(0, silent: true);
            InvokeDisplayAmountChanged();
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || _tempStrengthThisTurn <= 0)
        {
            return;
        }

        int toRemove = _tempStrengthThisTurn;
        _tempStrengthThisTurn = 0;
        InvokeDisplayAmountChanged();

        StrengthPower? str = Owner.GetPower<StrengthPower>();
        if (str != null)
        {
            await PowerCmd.ModifyAmount(choiceContext, str, -toRemove, Owner, null, silent: true);
        }
    }
}

/// <summary>
/// 多人「獵殺標記」隊友傳盾機制：
/// 當場上有玩家帶有【獵殺標記】時，未標記的存活隊友獲得護甲會自動轉移並疊加到被集火的目標身上！
/// </summary>
[HarmonyPatch(
    typeof(CreatureCmd),
    nameof(CreatureCmd.GainBlock),

    [typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool)])]
internal static class TeammateBlockTransferPatch
{
    private static void Prefix(ref Creature creature, decimal amount)
    {
        if (creature == null || !creature.IsPlayer || creature.IsPet || !creature.IsAlive || amount <= 0m)
        {
            return;
        }

        ICombatState? combatState = creature.CombatState;
        if (combatState == null || combatState.PlayerCreatures.Count < 2)
        {
            return;
        }

        if (creature.GetPower<HuntedTargetPower>() != null)
        {
            return;
        }

        Creature? huntedTarget = combatState.PlayerCreatures
            .FirstOrDefault(c => c.IsAlive && c.GetPower<HuntedTargetPower>() != null);

        if (huntedTarget != null && huntedTarget != creature)
        {
            creature = huntedTarget;
        }
    }
}

/// <summary>
/// 環境：低能見度 III — 隱藏所有敵方行動意圖（替換為原生 UnknownIntent '?'）。
/// </summary>
[HarmonyPatch(typeof(NIntent), nameof(NIntent.UpdateIntent))]
internal static class LowVisibilityIntentPatch
{
    private static readonly UnknownIntent SharedUnknownIntent = new();

    private static void Prefix(ref AbstractIntent intent, Creature owner)
    {
        if (owner == null || owner.Side != CombatSide.Enemy)
        {
            return;
        }

        IRunState? runState = owner.CombatState?.RunState;
        if (runState == null)
        {
            return;
        }

        if (Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts is { HideEnemyIntents: true })
        {
            intent = SharedUnknownIntent;
        }
    }
}

/// <summary>
/// 同步敵方多段攻擊的圖標標籤（4x4）、總傷判定與懸停說明文字（造成 4 點傷害 4 次）。
/// </summary>
[HarmonyPatch(typeof(MultiAttackIntent))]
internal static class MultiAttackIntentSyncPatch
{
    internal static int GetTotalMultiHitBonus(Creature owner)
    {
        int bonus = owner.GetPowerAmount<MultiHitOverloadPower>();
        if (owner.GetPower<SamiNonlinearAccelPower>() is { IsMultiHitBoostActive: true })
        {
            bonus += 1;
        }

        return bonus;
    }

    [HarmonyPatch(nameof(MultiAttackIntent.GetTotalDamage))]
    [HarmonyPostfix]
    private static void GetTotalDamagePostfix(
        MultiAttackIntent __instance,
        IEnumerable<Creature> targets,
        Creature owner,
        ref int __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = GetTotalMultiHitBonus(owner);
        if (bonusHits <= 0)
        {
            return;
        }

        int single = __instance.GetSingleDamage(targets, owner);
        __result = single * (__instance.Repeats + bonusHits);
    }

    [HarmonyPatch(nameof(MultiAttackIntent.GetIntentLabel))]
    [HarmonyPostfix]
    private static void GetIntentLabelPostfix(
        MultiAttackIntent __instance,
        Creature owner,
        ref LocString __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = GetTotalMultiHitBonus(owner);
        if (bonusHits <= 0)
        {
            return;
        }

        __result.Add("Repeat", __instance.Repeats + bonusHits);
    }
}

[HarmonyPatch(typeof(AttackIntent), nameof(AttackIntent.GetSingleDamage))]
internal static class MultiHitIntentSingleDamagePreviewPatch
{
    private static void Prefix(AttackIntent __instance, Creature owner, out bool __state)
    {
        __state = __instance is MultiAttackIntent &&
                  __instance.Repeats > 1 &&
                  owner != null &&
                  owner.GetPowerAmount<MultiHitOverloadPower>() > 0;
        if (__state)
        {
            MultiHitOverloadTracker.PushPreview(owner!);
        }
    }

    private static void Finalizer(Creature owner, bool __state)
    {
        if (__state && owner != null)
        {
            MultiHitOverloadTracker.PopPreview(owner);
        }
    }
}

[HarmonyPatch(typeof(AttackIntent), "GetIntentDescription")]
internal static class AttackIntentDescriptionSyncPatch
{
    private static void Postfix(
        AttackIntent __instance,
        Creature owner,
        ref LocString __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = MultiAttackIntentSyncPatch.GetTotalMultiHitBonus(owner);
        if (bonusHits <= 0)
        {
            return;
        }

        __result.Add("Repeat", __instance.Repeats + bonusHits);
    }
}

/// <summary>
/// 自訂狀態 31（多人專屬・協同：火力輪換）：Amount = 1 表示本回合「主攻手」，0 表示「支援位」。
/// 主攻手攻擊傷害提升（絕境模式下屏蔽正面增傷），其餘支援位攻擊傷害降低，每回合輪換！
/// </summary>
public sealed class FireRotationPower : ModPowerTemplate
{
    public override PowerType Type => Amount > 0 ? PowerType.Buff : PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_ROTATION.title");

    public override LocString Description
    {
        get
        {
            decimal bonus = 0.25m;
            decimal penalty = 0.30m;
            bool abyss = false;
            IRunState? rs = Owner?.CombatState?.RunState;
            if (rs != null && Entry.TryGetContractState(rs, out ContractRunState? contracts) && contracts != null)
            {
                bonus = contracts.FireRotationPrimaryBonus;
                penalty = contracts.FireRotationSupportPenalty;
                abyss = contracts.AbyssModeActive;
            }

            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_ROTATION.description");
            loc.Add("Role", Amount > 0
                ? (abyss ? "主攻手（絕境模式無增傷，維持 100% 輸出）" : $"主攻手（攻擊 +{(int)(bonus * 100m)}%）")
                : $"支援位（攻擊 -{(int)(penalty * 100m)}%）");
            return loc;
        }
    }

    public void SetPrimaryRole(bool isPrimary)
    {
        SetAmount(isPrimary ? 1 : 0, silent: true);
        InvokeDisplayAmountChanged();
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target?.Side != CombatSide.Enemy || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        IRunState? rs = Owner.CombatState?.RunState;
        if (rs == null || !Entry.TryGetContractState(rs, out ContractRunState? contracts) || contracts == null)
        {
            return 1m;
        }

        if (Amount > 0)
        {
            return contracts.AbyssModeActive ? 1m : 1m + contracts.FireRotationPrimaryBonus;
        }

        return Math.Max(0.20m, 1m - contracts.FireRotationSupportPenalty);
    }
}

/// <summary>
/// 自訂狀態 32（多人專屬・協同：資源統籌）：Amount = 本回合剩餘可出牌張數（6 或 5 張）。
/// 打滿上限後禁止再出牌，並立刻觸發接力補給：其餘存活隊友各回 +1 能量並抽 1 張牌（絕境模式關閉正收益）。
/// </summary>
public sealed class SharedLogisticsPower : ModPowerTemplate
{
    public int TurnCardCap { get; set; } = 6;
    private bool _relayedThisTurn;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SHARED_LOGISTICS.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SHARED_LOGISTICS.description");
            loc.Add("Amount", Math.Max(0, Amount));
            loc.Add("Cap", TurnCardCap);
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && Owner != null && Owner.IsAlive)
        {
            _relayedThisTurn = false;
            SetAmount(TurnCardCap, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return true;
        }

        return Amount > 0;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();

        if (next == 0 && !_relayedThisTurn)
        {
            _relayedThisTurn = true;
            ICombatState? cs = Owner.CombatState;
            IRunState? rs = cs?.RunState;
            if (cs == null || rs == null || CustomPowerHelpers.IsAbyssModeActive(rs))
            {
                return;
            }

            Flash();
            List<Player> teammates = cs.Players
                .Where(p => p != Owner.Player && p.Creature.IsAlive)
                .OrderBy(p => p.NetId)
                .ToList();
            foreach (Player mate in teammates)
            {
                await PlayerCmd.GainEnergy(1m, mate);
                await CardPileCmd.Draw(choiceContext, 1m, mate);
            }
        }
    }
}

/// <summary>
/// 多人專屬・協同：通訊干擾 — 隊友主動結束回合時，令其餘尚未結束回合的存活隊友立刻抽 1 張牌（Lv.2 外加全隊 +6 護甲）。
/// </summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetReadyToEndTurn))]
internal static class CommsJamRelayPatch
{
    private static readonly HashSet<ulong> TriggeredThisTurn = [];
    private static int _trackedRound = -1;

    public static void Reset()
    {
        TriggeredThisTurn.Clear();
        _trackedRound = -1;
    }

    private static void Postfix(CombatManager __instance, Player player)
    {
        if (player == null || !player.Creature.IsAlive) return;
        ICombatState? cs = player.Creature.CombatState;
        IRunState? rs = cs?.RunState;
        if (cs == null || rs == null || cs.Players.Count < 2) return;

        if (!Entry.TryGetContractState(rs, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.AbyssModeActive ||
            contracts.CommsJamRelayDraw <= 0)
        {
            return;
        }

        if (_trackedRound != cs.RoundNumber)
        {
            _trackedRound = cs.RoundNumber;
            TriggeredThisTurn.Clear();
        }

        if (!TriggeredThisTurn.Add(player.NetId))
        {
            return;
        }

        List<Player> waitingTeammates = cs.Players
            .Where(p => p != player && p.Creature.IsAlive && !__instance.IsPlayerReadyToEndTurn(p))
            .OrderBy(p => p.NetId)
            .ToList();

        if (waitingTeammates.Count == 0)
        {
            return;
        }

        int drawCount = contracts.CommsJamRelayDraw;
        int bonusBlock = contracts.CommsJamRelayBlock;
        List<Creature> livingAllies = cs.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet).ToList();

        _ = ExecuteRelayAsync(waitingTeammates, livingAllies, drawCount, bonusBlock);
    }

    private static async Task ExecuteRelayAsync(
        List<Player> waitingTeammates,
        List<Creature> livingAllies,
        int drawCount,
        int bonusBlock)
    {
        try
        {
            var ctx = new BlockingPlayerChoiceContext();
            foreach (Player mate in waitingTeammates)
            {
                if (mate.Creature.IsAlive)
                {
                    await CardPileCmd.Draw(ctx, drawCount, mate);
                }
            }

            if (bonusBlock > 0)
            {
                foreach (Creature ally in livingAllies)
                {
                    if (ally.IsAlive)
                    {
                        await CreatureCmd.GainBlock(ally, bonusBlock, ValueProp.Unpowered, null, fast: true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] CommsJamRelay failed: {ex.Message}");
        }
    }
}
