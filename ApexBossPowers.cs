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
/// 自訂狀態 6（傳奇詞條）：復仇：火與鋼（Amount = 半血以下減傷百分比，預設 45）
/// 1. 生命低於 50% 時觸發極限狂暴：立刻獲得 +8 力量並回復 15% 最大生命，且半血以下攻擊減傷 45%。
/// 2. 還原 CC#12 重生無敵：每隻敵人首次受到致命傷害時鎖血 1 HP，並免受所有攻擊傷害直到玩家下回合開始！
/// </summary>
public sealed class FireAndSteelPower : ModPowerTemplate
{
    private bool _enraged;
    private bool _reviveUsed;
    private bool _reviveInvulnerable;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_AND_STEEL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_AND_STEEL.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsBelowHalfHp =>
        Owner != null && Owner.IsAlive && Owner.MaxHp > 0 && Owner.CurrentHp * 2 <= Owner.MaxHp;

    public override bool ShouldDieLate(Creature creature)
    {
        if (creature != Owner)
        {
            return true;
        }

        // 首次致命傷或重生無敵持續期間（含回合結束傷害）皆不可死亡！
        if (!_reviveUsed || _reviveInvulnerable)
        {
            return false;
        }

        return true;
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Owner || Owner == null)
        {
            return;
        }

        if (_reviveInvulnerable)
        {
            if (Owner.CurrentHp < 1)
            {
                Owner.SetCurrentHpInternal(1m);
            }

            return;
        }

        if (_reviveUsed)
        {
            return;
        }

        _reviveUsed = true;
        _reviveInvulnerable = true;
        Flash();

        if (Owner.CurrentHp < 1)
        {
            Owner.SetCurrentHpInternal(1m);
        }

        // 若被直接滿血秒殺而跳過半血判定，此時補發狂暴力量（不額外回血，保持 1 血無敵威壓）
        if (!_enraged)
        {
            _enraged = true;
            int strengthGain = Amount >= 30 ? 5 : 3;
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), Owner, strengthGain, Owner, null);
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

        // 重生無敵期間：免疫「所有」類型傷害（含攻擊、毒、電球、能力、回合結束與無法格擋傷害）直到玩家下回合開始！
        if (_reviveInvulnerable)
        {
            return 0m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (!IsBelowHalfHp)
        {
            return 1m;
        }

        decimal clampedReduction = Math.Clamp(Amount, 0, 90);
        return (100m - clampedReduction) / 100m;
    }

    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == Owner && _reviveInvulnerable)
        {
            return 0m;
        }

        return amount;
    }

    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == Owner && _reviveInvulnerable)
        {
            return 0m;
        }

        return amount;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_enraged || target != Owner || Owner == null || !IsBelowHalfHp)
        {
            return;
        }

        _enraged = true;
        int strengthGain = Amount >= 30 ? 5 : 3;
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, strengthGain, Owner, null);

        if (Amount >= 30 && Owner.IsAlive)
        {
            decimal heal = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * 0.12m));
            await CreatureCmd.Heal(Owner, heal);
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _reviveInvulnerable)
        {
            _reviveInvulnerable = false;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 8B（終極協議・單一核心敵人）：自在・破桎而出（Amount = 單人基礎護甲 40）
/// <summary>
/// 自訂狀態 8B（終極協議・自在）：破桎而出（Amount = 基礎持久護甲係數，預設 20 × 玩家人數）
/// • 第 2 回合起獲得 20 × 玩家人數 點持久護甲（回合結束時護甲不再消失）。
/// • 護甲未被擊破時，敵方每回合結束獲得 +1 力量。
/// • 護甲被擊破後進入 1 回合冷卻，隔一回合再次獲得 20 × 玩家人數 點護甲！
/// • 當場上有其他存活敵方友軍時，頭頂附加護甲意圖並於敵方回合為所有存活友軍提供 15 × 玩家人數 點護甲！
/// </summary>
public sealed class ApexZizaiPower : ModPowerTemplate
{
    public const int UnbrokenStrengthGain = 1;
    public const int AllyShieldPerPlayer = 15;

    private bool _shieldActive;
    private int _nextShieldRound = 2;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int PreviewShieldAmount =>
        Amount * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    private int PreviewAllyShieldAmount =>
        AllyShieldPerPlayer * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    public static bool HasLivingEnemyAllies(Creature? owner) =>
        owner?.CombatState?.Enemies.Any(e => e.IsAlive && e != owner) == true;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "APEX_ZIZAI.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "APEX_ZIZAI.description");
            loc.Add("BlockAmount", PreviewShieldAmount);
            loc.Add("AllyBlockAmount", PreviewAllyShieldAmount);
            loc.Add("StrengthGain", UnbrokenStrengthGain);
            loc.Add("NextRound", _nextShieldRound);
            return loc;
        }
    }

    public override bool ShouldClearBlock(Creature creature) =>
        !(creature == Owner && _shieldActive);

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (!_shieldActive && combatState.RoundNumber >= _nextShieldRound)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            decimal shield = Amount * playerCount;
            await CreatureCmd.GainBlock(Owner, shield, ValueProp.Unpowered, null, fast: true);
            _shieldActive = true;
            Flash();
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        if (_shieldActive && Owner.Block > 0)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, UnbrokenStrengthGain, Owner, null);
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState != null)
        {
            List<Creature> allies = combatState.Enemies.Where(e => e.IsAlive && e != Owner).ToList();
            if (allies.Count > 0)
            {
                int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
                decimal allyShield = AllyShieldPerPlayer * playerCount;
                foreach (Creature ally in allies)
                {
                    await CreatureCmd.GainBlock(ally, allyShield, ValueProp.Unpowered, null, fast: true);
                }
                Flash();
            }
        }
    }

    public override Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (target == Owner && _shieldActive)
        {
            MarkBroken();
        }

        return Task.CompletedTask;
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && _shieldActive && Owner != null && Owner.Block <= 0)
        {
            MarkBroken();
        }

        return Task.CompletedTask;
    }

    private void MarkBroken()
    {
        _shieldActive = false;
        int curRound = Owner?.CombatState?.RoundNumber ?? 2;
        _nextShieldRound = curRound + 2; // 破甲後隔 1 回合再次獲得
        Flash();
    }
}

/// <summary>
/// 自訂狀態 8C（終極協議・利刃）：絞碎利刃瀕血斬殺（Amount = 血量低於 30% 時額外增傷百分比，預設 10%）
/// </summary>
public sealed class ShreddingBladePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SHREDDING_BLADE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SHREDDING_BLADE.description");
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
        if (dealer != Owner || Owner == null || Amount <= 0 || Owner.MaxHp <= 0)
        {
            return 1m;
        }

        if (Owner.CurrentHp * 100 >= Owner.MaxHp * 30)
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
/// 自訂狀態 9（傳奇詞條）：浮士德・蛇眼狙擊（Amount = 距離紫箭發射的倒數回合；1 代表本回合觸發紫箭！）
/// 每第 3 回合敵方發動蓄力紫箭：該回合攻擊傷害倍率 ×1.8，且破甲命中附加 2 層易傷。
/// </summary>
public sealed class FaustSnipePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FAUST_SNIPE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FAUST_SNIPE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSnipeRound =>
        Owner?.CombatState is { RoundNumber: > 0 } cs && cs.RoundNumber % 3 == 0;

    private static int GetCountdownForRound(int roundNumber)
    {
        int r = Math.Max(1, roundNumber);
        int mod = (r - 1) % 3;
        return 3 - mod; // Round 1 -> 3, Round 2 -> 2, Round 3 -> 1 (Snipe!)
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        int round = Owner?.CombatState?.RoundNumber ?? 1;
        SetAmount(GetCountdownForRound(round), silent: true);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            SetAmount(GetCountdownForRound(combatState.RoundNumber), silent: true);
            InvokeDisplayAmountChanged();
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
        if (dealer != Owner || !IsSnipeRound)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1.50m;
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer != Owner || !IsSnipeRound || result.UnblockedDamage <= 0 || target == null || !target.IsAlive)
        {
            return;
        }

        await PowerCmd.Apply<VulnerablePower>(choiceContext, target, 1, Owner, null);
    }
}

/// <summary>
/// 自訂狀態 11（可破解機制）：破桎蓄盾（Amount = 單人基礎蓄盾值：8 / 12 / 14）
/// 每逢奇數回合（第 1、3、5...回合）玩家回合開始時，敵人獲得 Amount × 玩家人數（逐週期衰減 20%，最低 20%）護甲。
/// • 破解解法：若玩家在該回合成功擊破該敵人的護甲，蓄力被打斷且敵人立刻獲得 2 層易傷！
/// • 未破解懲罰：若敵方回合開始時護盾仍未被擊破，敵人獲得 +1 / +2 / +3 力量。
/// </summary>
public sealed class ZizaiShieldPower : ModPowerTemplate
{
    private bool _shieldActiveThisTurn;
    private bool _shieldBrokenThisTurn;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "ZIZAI_SHIELD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "ZIZAI_SHIELD.description");
            loc.Add("Amount", Amount);
            loc.Add("Strength", GetStrengthPenalty());
            return loc;
        }
    }

    private int GetStrengthPenalty() => Amount >= 14 ? 3 : (Amount >= 12 ? 2 : 1);

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            _shieldActiveThisTurn = false;
            _shieldBrokenThisTurn = false;

            if (combatState.RoundNumber % 2 == 1)
            {
                int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
                int cycleIndex = Math.Max(0, (combatState.RoundNumber - 1) / 2);
                decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(cycleIndex);
                decimal shield = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Amount * playerCount * decay));

                await CreatureCmd.GainBlock(Owner, shield, ValueProp.Unpowered, null, fast: true);
                _shieldActiveThisTurn = true;
            }

            return;
        }

        if (side == CombatSide.Enemy && _shieldActiveThisTurn && !_shieldBrokenThisTurn)
        {
            _shieldActiveThisTurn = false;
            int strGain = GetStrengthPenalty();
            await PowerCmd.Apply<StrengthPower>(new BlockingPlayerChoiceContext(), Owner, strGain, Owner, null);
        }
    }

    public override async Task AfterBlockBroken(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature? breaker)
    {
        if (target != Owner || !_shieldActiveThisTurn || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        _shieldActiveThisTurn = false;
        _shieldBrokenThisTurn = true;
        Flash();

        if (!CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
        {
            await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, 2, breaker, null);
        }
    }
}

/// <summary>
/// 自訂狀態 21（終極協議 Lv.3・霜星・單一核心敵人）：永凍寒潮（Amount = 單人基礎冰甲 10）
/// • 每逢偶數回合（第 2、4、6…回合）玩家回合開始時獲得 10 × 玩家人數 點冰甲。
/// • 偶數回合（第 2、4、6…回合）獲得「前一回合玩家對敵方造成總傷害的 20%」冰甲（保底至少 10 × 玩家人數）。
/// • 冰甲被擊破時，給予全體玩家 1 層【寒冷】；此敵人造成未被格擋（破甲）傷害時，亦給予受擊玩家 1 層【寒冷】。
/// • 【寒冷】永續使傷害降低 10%／層；疊滿 5 層立刻轉化為【凍結】（本回合傷害 -50% 且只能打出技能牌）！
/// </summary>
public sealed class FrostNovaPower : ModPowerTemplate
{
    public const decimal PreviousTurnDamageRatio = 0.20m;

    private bool _iceShieldActiveThisRound;
    private int _currentRoundPlayerDamage;
    private int _previousRoundPlayerDamage;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public static int CalculateIceBlock(int baseMinPerPlayer, int playerCount, int prevTurnDamage)
    {
        int minFloor = Math.Max(1, baseMinPerPlayer) * Math.Max(1, playerCount);
        int fromDamage = (int)DifficultyMath.RoundAwayFromZero(Math.Max(0, prevTurnDamage) * PreviousTurnDamageRatio);
        return Math.Max(minFloor, fromDamage);
    }

    private int PreviewScaledBlock =>
        CalculateIceBlock(
            Math.Max(1, Amount),
            Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1),
            Math.Max(_previousRoundPlayerDamage, _currentRoundPlayerDamage));

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROST_NOVA.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FROST_NOVA.description");
            loc.Add("BlockAmount", PreviewScaledBlock);
            loc.Add("MinBlock", Math.Max(1, Amount) * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1));
            loc.Add("TrackedDamage", _currentRoundPlayerDamage);
            return loc;
        }
    }

    public static async Task ApplyChillAsync(PlayerChoiceContext choiceContext, Creature target, Creature? applier)
    {
        if (target == null || !target.IsPlayer || target.IsPet || !target.IsAlive)
        {
            return;
        }

        // ChillPower 本體已於 AfterApplied / AfterPowerAmountChanged 自動判定滿 5 層轉化【凍結】，全來源統一生效！
        await PowerCmd.Apply<ChillPower>(choiceContext, target, 1, applier, null);
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || Amount <= 0) return;

        if (combatState.RoundNumber >= 2)
        {
            _previousRoundPlayerDamage = _currentRoundPlayerDamage;
            _currentRoundPlayerDamage = 0;
        }

        if (combatState.RoundNumber % 2 == 0)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            decimal iceBlock = CalculateIceBlock(Amount, playerCount, _previousRoundPlayerDamage);
            await CreatureCmd.GainBlock(Owner, iceBlock, ValueProp.Unpowered, null, fast: true);
            _iceShieldActiveThisRound = true;
            Flash();
        }
        else
        {
            _iceShieldActiveThisRound = false;
        }
    }

    public override async Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (!_iceShieldActiveThisRound || target != Owner || Owner == null) return;

        _iceShieldActiveThisRound = false;
        Flash();
        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        foreach (Creature p in combatState.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet))
        {
            await ApplyChillAsync(choiceContext, p, Owner);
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
        if (Owner == null) return;

        // 統計玩家本回合對所有敵方造成的總傷害（供下一偶數回合換算 20% 冰甲）
        if (target != null && target.Side == CombatSide.Enemy && dealer != null && dealer.Side == CombatSide.Player && result.TotalDamage > 0)
        {
            _currentRoundPlayerDamage += result.TotalDamage;
        }

        // 保底偵測冰甲歸零
        if (target == Owner && _iceShieldActiveThisRound && Owner.Block <= 0)
        {
            _iceShieldActiveThisRound = false;
            ICombatState? cs = Owner.CombatState;
            if (cs != null)
            {
                foreach (Creature p in cs.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet))
                {
                    await ApplyChillAsync(choiceContext, p, Owner);
                }
            }
        }

        // 霜星造成未被格擋的破甲傷害時，賦予受擊玩家 1 層【寒冷】
        if (dealer == Owner && target != null && target.IsPlayer && !target.IsPet && target.IsAlive && result.UnblockedDamage > 0)
        {
            await ApplyChillAsync(choiceContext, target, Owner);
        }
    }
}

/// <summary>
/// 自訂狀態 22（霜星／薩米共用負面）：寒冷（永續；每層使玩家造成傷害降低 10%，任何來源疊滿 5 層立刻自動轉化為【凍結】）
/// </summary>
public sealed class ChillPower : ModPowerTemplate
{
    public const int FreezeThreshold = 5;
    private bool _convertingToFrozen;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "CHILL_EFFECT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "CHILL_EFFECT.description");
            loc.Add("Amount", Amount);
            loc.Add("Percent", Math.Min(90, Amount * 10));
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
        if (dealer != Owner || Owner == null || Amount <= 0 || target?.Side != CombatSide.Enemy)
        {
            return 1m;
        }

        return Math.Max(0.10m, 1m - (Amount * 0.10m));
    }

    public override async Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        await TryConvertToFrozenAsync(new BlockingPlayerChoiceContext(), applier);
    }

    public override async Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext,
        PowerModel power,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (ReferenceEquals(power, this) && amount > 0m)
        {
            await TryConvertToFrozenAsync(choiceContext, applier);
        }
    }

    private async Task TryConvertToFrozenAsync(PlayerChoiceContext choiceContext, Creature? applier)
    {
        if (_convertingToFrozen || Owner == null || !Owner.IsAlive || Amount < FreezeThreshold)
        {
            return;
        }

        _convertingToFrozen = true;
        try
        {
            Flash();
            int remaining = Amount - FreezeThreshold;
            if (remaining <= 0)
            {
                await PowerCmd.Remove(this);
            }
            else
            {
                SetAmount(remaining);
                InvokeDisplayAmountChanged();
            }

            await PowerCmd.Apply<FrozenPower>(choiceContext, Owner, 1, applier, null);
        }
        finally
        {
            _convertingToFrozen = false;
        }
    }
}

/// <summary>
/// 自訂狀態 23（霜星衍生負面）：凍結（持續 1 個玩家回合：傷害降低 50%，且本回合只能打出技能牌！）
/// </summary>
public sealed class FrozenPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROZEN_EFFECT.title");

    public override LocString Description =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROZEN_EFFECT.description");

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target?.Side != CombatSide.Enemy)
        {
            return 1m;
        }

        return 0.50m;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (card?.Owner?.Creature != Owner)
        {
            return true;
        }

        return card.Type == CardType.Skill;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Owner != null && Owner.IsAlive)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 24（終極協議 Lv.3・PRTS 苦難搖籃）：愛國者・行軍姿態（Amount = 當前減傷百分比，初始 100%）
/// • 行軍姿態：開場擁有 100% 全傷害減免；每次受擊減免降低（1 人 -15%｜2 人 -12%｜3 人 -10%｜4 人+ -8%，最低 0%），每回合開始若低於 50% 則自動回升至 50%。
/// • 毀滅姿態：當生命值低於 30% 時立刻回復 20% 最大生命、永久解除減傷並改為受到傷害 +20%，同時全體敵方永久 +4 力量且自身攻擊傷害額外 +30%！
/// </summary>
public sealed class PatriotMarchPower : ModPowerTemplate
{
    public const int InitialReductionPercent = 100;
    public const int TurnRestoreFloorPercent = 50;
    public const int RuinHpThresholdPercent = 30;
    public const decimal RuinHealFraction = 0.20m;
    public const decimal RuinDamageTakenMultiplier = 1.20m;
    public const decimal RuinAttackMultiplier = 1.30m;
    public const int RuinTeamStrengthGain = 4;

    private bool _ruinPhase;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public static int GetHitReductionStep(int playerCount) => Math.Max(1, playerCount) switch
    {
        1 => 15,
        2 => 12,
        3 => 10,
        _ => 8
    };

    public static int GetNextTurnReduction(int currentPercent) =>
        currentPercent < TurnRestoreFloorPercent ? TurnRestoreFloorPercent : currentPercent;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "PATRIOT_MARCH.title");

    public override LocString Description
    {
        get
        {
            int players = Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);
            int step = GetHitReductionStep(players);
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "PATRIOT_MARCH.description");
            loc.Add("Amount", _ruinPhase ? 0 : Amount);
            loc.Add("HitStep", step);
            loc.Add("Phase", _ruinPhase ? "毀滅姿態（易傷 +20%｜攻擊 +30%）" : $"行軍姿態（減傷 {Amount}%｜受擊 -{step}%）");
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
        if (Owner == null) return 1m;

        if (!_ruinPhase && target == Owner && Amount > 0 && amount > 0m)
        {
            return Math.Max(0m, 1m - (Amount / 100m));
        }

        if (_ruinPhase && target == Owner && amount > 0m)
        {
            return RuinDamageTakenMultiplier;
        }

        if (_ruinPhase && dealer == Owner && props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable))
        {
            return RuinAttackMultiplier;
        }

        return 1m;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsAlive || _ruinPhase)
        {
            return;
        }

        if (Owner.MaxHp > 0 && Owner.CurrentHp * 100 < Owner.MaxHp * RuinHpThresholdPercent)
        {
            _ruinPhase = true;
            SetAmount(30, silent: true);
            InvokeDisplayAmountChanged();
            Flash();

            decimal healAmount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * RuinHealFraction));
            await CreatureCmd.Heal(Owner, healAmount);

            List<Creature> livingEnemies = Owner.CombatState?.Enemies.Where(e => e.IsAlive).ToList() ?? [Owner];
            await PowerCmd.Apply<StrengthPower>(choiceContext, livingEnemies, RuinTeamStrengthGain, Owner, null);
            return;
        }

        if (result.TotalDamage > 0 || props.HasFlag(ValueProp.Move) || dealer?.Side == CombatSide.Player)
        {
            int players = Math.Max(1, Owner.CombatState?.PlayerCreatures.Count ?? 1);
            int step = GetHitReductionStep(players);
            int next = Math.Max(0, Amount - step);
            if (next != Amount)
            {
                SetAmount(next, silent: true);
                InvokeDisplayAmountChanged();
            }
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && !_ruinPhase && Owner != null && Owner.IsAlive)
        {
            int restored = GetNextTurnReduction(Amount);
            if (restored != Amount)
            {
                SetAmount(restored, silent: true);
                InvokeDisplayAmountChanged();
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 追蹤受「尖滅測試：動力裝甲過載」標記為【高壓鎖定】的卡牌，並即時同步 NCard 紅金戰術卡牌特效。
/// </summary>
internal static class MechaLockdownCardTracker
{
    private static readonly Dictionary<ulong, HashSet<CardModel>> LockedByPlayer = new();
    private static readonly Dictionary<ulong, int> RemainingByPlayer = new();

    public static void Clear()
    {
        LockedByPlayer.Clear();
        RemainingByPlayer.Clear();
    }

    public static void SetPlayerLockedCards(ulong playerNetId, IEnumerable<CardModel> cards, int remainingPlays)
    {
        LockedByPlayer[playerNetId] = new HashSet<CardModel>(cards, ReferenceEqualityComparer.Instance);
        RemainingByPlayer[playerNetId] = Math.Max(0, remainingPlays);
        RefreshAllCardVisuals();
    }

    public static void SetPlayerRemainingPlays(ulong playerNetId, int remainingPlays)
    {
        RemainingByPlayer[playerNetId] = Math.Max(0, remainingPlays);
        RefreshAllCardVisuals();
    }

    public static bool IsLocked(CardModel? card)
    {
        if (LockedByPlayer.Count == 0 || card == null || !card.IsMutable || card.Owner == null) return false;
        return LockedByPlayer.TryGetValue(card.Owner.NetId, out HashSet<CardModel>? set) && set.Contains(card);
    }

    public static bool IsPlayerCapReached(CardModel? card)
    {
        if (RemainingByPlayer.Count == 0 || card == null || !card.IsMutable || card.Owner == null) return false;
        return RemainingByPlayer.TryGetValue(card.Owner.NetId, out int rem) && rem <= 0;
    }

    public static int GetLockedCount(ulong playerNetId) =>
        LockedByPlayer.TryGetValue(playerNetId, out HashSet<CardModel>? set) ? set.Count : 0;

    public static void RefreshAllCardVisuals()
    {
        try
        {
            // 僅掃描戰鬥手牌節點，避免從 SceneTree.Root 遞迴遍歷整棵場景樹造成掉幀
            Node? handRoot = MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.Ui?.Hand;
            if (handRoot == null || !GodotObject.IsInstanceValid(handRoot)) return;
            RefreshSubtree(handRoot);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] MechaLockdownCardTracker.RefreshAllCardVisuals failed: {ex.Message}");
        }
    }

    private static void RefreshSubtree(Node node)
    {
        if (node is NCard ncard && GodotObject.IsInstanceValid(ncard))
        {
            MechaLockdownCardVisualPatch.ApplyVisualOverlay(ncard);
        }

        int count = node.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            RefreshSubtree(node.GetChild(i));
        }
    }
}

/// <summary>
/// 自訂狀態 29（尖滅測試：動力裝甲過載・玩家側）：高壓鎖定（Amount = 本回合剩餘可打出標記牌數，上限 2 張）
/// 每回合開始將全戰鬥牌組 40% 的牌附加【高壓鎖定】卡牌特效；
/// 帶有標記的牌本回合最多打出 2 張，且每打出 1 張會使隨機 1 名存活敵人獲得【裝甲過載】（本回合攻擊 +10%）！
/// </summary>
public sealed class MechaLockdownPower : ModPowerTemplate
{
    public const int DefaultTurnCap = 2;
    public int LockPercent { get; set; } = 20;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_LOCKDOWN.title");

    public override LocString Description
    {
        get
        {
            ulong netId = Owner?.Player?.NetId ?? 0UL;
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_LOCKDOWN.description");
            loc.Add("Percent", LockPercent);
            loc.Add("Amount", Math.Max(0, Amount));
            loc.Add("Tagged", MechaLockdownCardTracker.GetLockedCount(netId));
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner?.Player == null || !Owner.IsAlive)
        {
            return Task.CompletedTask;
        }

        SetAmount(DefaultTurnCap, silent: true);
        RollTurnLockedCards(Owner.Player, combatState.RoundNumber);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public void RollTurnLockedCards(Player player, int roundNumber)
    {
        PlayerCombatState? pcs = player.PlayerCombatState;
        if (pcs == null) return;

        var allCards = new List<CardModel>();
        if (pcs.Hand?.Cards != null) allCards.AddRange(pcs.Hand.Cards);
        if (pcs.DrawPile?.Cards != null) allCards.AddRange(pcs.DrawPile.Cards);
        if (pcs.DiscardPile?.Cards != null) allCards.AddRange(pcs.DiscardPile.Cards);

        if (allCards.Count == 0)
        {
            MechaLockdownCardTracker.SetPlayerLockedCards(player.NetId, Array.Empty<CardModel>(), Amount);
            return;
        }

        int pct = Math.Clamp(LockPercent, 10, 100);
        int targetCount = Math.Clamp((int)DifficultyMath.RoundAwayFromZero(allCards.Count * (pct / 100m)), 1, allCards.Count);

        int seed = DeterministicHash.Combine(player.NetId, roundNumber, allCards.Count, 0x4D3C);
        var rng = new Random(seed);
        var pool = new List<CardModel>(allCards);
        var chosen = new List<CardModel>(targetCount);

        for (int i = 0; i < targetCount && pool.Count > 0; i++)
        {
            int idx = rng.Next(pool.Count);
            chosen.Add(pool[idx]);
            pool.RemoveAt(idx);
        }

        MechaLockdownCardTracker.SetPlayerLockedCards(player.NetId, chosen, Amount);
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return true;
        }

        if (MechaLockdownCardTracker.IsLocked(card) && Amount <= 0)
        {
            return false;
        }

        return true;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player || !MechaLockdownCardTracker.IsLocked(card))
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();
        MechaLockdownCardTracker.SetPlayerRemainingPlays(Owner.Player.NetId, next);

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

        int seed = DeterministicHash.Combine(Owner.Player.NetId, combatState.RoundNumber, next, aliveEnemies.Count, card.Id.ToString());
        Creature target = aliveEnemies[new Random(seed).Next(aliveEnemies.Count)];
        await PowerCmd.Apply<MechaOverloadPower>(choiceContext, target, 1, Owner, null);
    }
}

/// <summary>
/// 自訂狀態 30（尖滅測試：動力裝甲過載・敵方側）：裝甲過載（Amount = 層數，每層本回合傷害 +10%）
/// 玩家每打出 1 張【高壓鎖定】牌即隨機賦予敵人 1 層，於敵方回合結束自動解除！
/// </summary>
public sealed class MechaOverloadPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_OVERLOAD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_OVERLOAD.description");
            loc.Add("Amount", Amount);
            loc.Add("Percent", Amount * 10);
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
        if (dealer != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount * 0.10m);
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy && Owner != null)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 為受【高壓鎖定】標記的卡牌加上 Nano Banana 專屬紅金戰術準星發光外框與頂端徽章特效。
/// </summary>
[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class MechaLockdownCardVisualPatch
{
    private const string VfxNodeName = "ActDiffMechaLockVfx";
    private static Shader? _lockAuraShader;

    private static Shader GetLockAuraShader()
    {
        if (_lockAuraShader != null) return _lockAuraShader;
        _lockAuraShader = new Shader
        {
            Code = """
shader_type canvas_item;
render_mode blend_add;

uniform vec4 tint_color : source_color = vec4(1.0, 0.95, 0.90, 1.0);
uniform float pulse_speed = 3.2;

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    float pulse = 0.82 + 0.24 * sin(TIME * pulse_speed);
    COLOR = vec4(tex.rgb * tint_color.rgb * pulse, clamp(tex.a * tint_color.a, 0.0, 1.0));
}
"""
        };
        return _lockAuraShader;
    }

    private static void Postfix(NCard __instance)
    {
        ApplyVisualOverlay(__instance);
    }

    internal static void ApplyVisualOverlay(NCard cardNode)
    {
        if (!GodotObject.IsInstanceValid(cardNode)) return;

        CardModel? model = cardNode.Model;
        bool locked = model is { IsMutable: true } && MechaLockdownCardTracker.IsLocked(model);
        Control? existing = cardNode.GetNodeOrNull<Control>(VfxNodeName);

        if (!locked)
        {
            if (existing != null) existing.Visible = false;
            return;
        }

        bool capReached = MechaLockdownCardTracker.IsPlayerCapReached(model);
        if (existing == null)
        {
            existing = CreateVfxOverlay();
            cardNode.AddChild(existing);
        }

        existing.Visible = true;
        existing.MoveToFront();

        PanelContainer? dimOverlay = existing.GetNodeOrNull<PanelContainer>("LockDim");
        TextureRect? frameTex = existing.GetNodeOrNull<TextureRect>("LockAuraTex");
        Label? badge = existing.GetNodeOrNull<Label>("LockBadge/LockBadgeText");
        PanelContainer? badgeBox = existing.GetNodeOrNull<PanelContainer>("LockBadge");

        if (dimOverlay != null)
        {
            dimOverlay.Visible = capReached;
        }

        if (frameTex != null)
        {
            Texture2D? tex = TacticalAssetLoader.LoadTexture("sami/vfx_card_lockdown.png");
            frameTex.Texture = tex;
            frameTex.Visible = tex != null;
            if (frameTex.Material is ShaderMaterial mat)
            {
                mat.SetShaderParameter("tint_color", capReached
                    ? new Color(1.30f, 0.42f, 0.42f, 1.0f)
                    : new Color(1.12f, 0.98f, 0.90f, 0.96f));
                mat.SetShaderParameter("pulse_speed", capReached ? 5.2f : 2.8f);
            }
        }

        if (badgeBox != null)
        {
            badgeBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = capReached ? new Color(0.45f, 0.05f, 0.08f, 0.96f) : new Color(0.14f, 0.05f, 0.06f, 0.94f),
                BorderColor = capReached ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                CornerRadiusTopLeft = 5,
                CornerRadiusTopRight = 5,
                CornerRadiusBottomLeft = 5,
                CornerRadiusBottomRight = 5
            });
        }

        if (badge != null)
        {
            badge.Text = capReached ? "⛔ 高壓鎖定 (已滿 2/2)" : "⚡ 高壓鎖定 · 打出疊過載";
            badge.AddThemeColorOverride("font_color", capReached ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright);
        }
    }

    private static Control CreateVfxOverlay()
    {
        var root = new Control
        {
            Name = VfxNodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 12
        };

        // 達上限時的微暗警示遮罩
        var dim = new PanelContainer
        {
            Name = "LockDim",
            Position = new Vector2(-152f, -214f),
            Size = new Vector2(304f, 428f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        dim.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.28f, 0.03f, 0.05f, 0.34f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14
        });
        root.AddChild(dim);

        // Nano Banana 紅金戰術高壓鎖定外框（Additive 發光脈動）
        var mat = new ShaderMaterial { Shader = GetLockAuraShader() };
        var auraTex = new TextureRect
        {
            Name = "LockAuraTex",
            Position = new Vector2(-164f, -226f),
            Size = new Vector2(328f, 452f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Material = mat,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.AddChild(auraTex);

        var badge = new PanelContainer
        {
            Name = "LockBadge",
            Position = new Vector2(-118f, -236f),
            Size = new Vector2(236f, 28f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var badgeLbl = new Label
        {
            Name = "LockBadgeText",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        badgeLbl.AddThemeFontSizeOverride("font_size", 15);
        badge.AddChild(badgeLbl);
        root.AddChild(badge);

        return root;
    }
}

/// <summary>
/// 自在：破桎而出 — 當持有者場上存在其他存活敵方友軍時，在怪物頭頂意圖列額外附加原生護甲意圖（DefendIntent），
/// 提示玩家本回合會為全體存活友軍施加 15 × 玩家人數 護甲，且完全不干擾怪物原有行動狀態機。
/// </summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature.UpdateIntent))]
internal static class ApexZizaiAllyDefendIntentPatch
{
    private static readonly DefendIntent SharedAllyDefendIntent = new();

    private static void Postfix(NCreature __instance, IEnumerable<Creature> targets)
    {
        if (!GodotObject.IsInstanceValid(__instance) ||
            __instance.Entity == null ||
            !__instance.Entity.IsAlive ||
            __instance.Entity.Monster == null ||
            __instance.IntentContainer == null)
        {
            return;
        }

        if (__instance.Entity.GetPower<ApexZizaiPower>() == null ||
            !ApexZizaiPower.HasLivingEnemyAllies(__instance.Entity))
        {
            return;
        }

        IReadOnlyList<AbstractIntent>? intents = __instance.Entity.Monster.NextMove?.Intents;
        if (intents != null && intents.Any(i => i is DefendIntent))
        {
            return;
        }

        try
        {
            float phase = (float)__instance.GetHashCode() * 0.01f + (__instance.IntentContainer.GetChildCount() * 0.3f);
            NIntent extraIntent = NIntent.Create(phase);
            __instance.IntentContainer.AddChild(extraIntent);
            extraIntent.UpdateIntent(SharedAllyDefendIntent, targets, __instance.Entity);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ApexZizai ally defend intent overlay failed: {ex.Message}");
        }
    }
}
