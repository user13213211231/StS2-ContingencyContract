using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 敵方怪物血量章節與危機合約縮放（採四捨五入），以及醫療封鎖詞條的戰鬥內回血縮減。
/// </summary>
[HarmonyPatch(typeof(CombatState), nameof(CombatState.CreateCreature))]
internal static class EnemyHpCreatePatch
{
    private sealed class AppliedHpRecord
    {
        public int BaseMaxHp;
        public int ScaledMaxHp;
        public bool InitialCurrentPending;
    }

    private static readonly ConditionalWeakTable<Creature, AppliedHpRecord> Applied = new();

    internal static decimal GetEffectiveHpMultiplier(IRunState runState)
    {
        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        decimal extraHp = contracts?.ExtraEnemyHpBonusFraction ?? 0m;
        if (runState.CurrentActIndex <= 0 && extraHp <= 0m)
        {
            return 1m;
        }

        return config.GetHpMultiplier(runState.CurrentActIndex, extraHp);
    }

    private static void Postfix(CombatState __instance, Creature __result, CombatSide side)
    {
        if (side != CombatSide.Enemy || __result?.Monster == null)
        {
            return;
        }

        IRunState? runState = __instance.RunState;
        if (runState == null)
        {
            return;
        }

        decimal hpMult = GetEffectiveHpMultiplier(runState);
        if (hpMult == 1m || Applied.TryGetValue(__result, out _))
        {
            return;
        }

        int baseMax = __result.MaxHp;
        int scaledMax = DifficultyMath.ScaleHpRound(baseMax, hpMult);
        if (scaledMax == baseMax)
        {
            return;
        }

        var record = new AppliedHpRecord
        {
            BaseMaxHp = baseMax,
            ScaledMaxHp = scaledMax,
            InitialCurrentPending = true
        };
        Applied.Add(__result, record);

        __result.SetMaxHpInternal(scaledMax);
        __result.SetCurrentHpInternal(scaledMax);

        DifficultyHudPanel.RecordHpChange(__result.Monster.Id.Entry, baseMax, scaledMax, hpMult);

        Entry.Logger.Info(
            $"[{Entry.ModId}] Act {runState.CurrentActIndex + 1} HP {__result.Monster.Id.Entry}: " +
            $"{baseMax} -> {scaledMax} ({DifficultyRunConfig.FormatMultiplierPercent(hpMult)})");
    }

    internal static bool TryScaleInitialCurrent(Creature creature, decimal amount, out decimal scaled)
    {
        scaled = amount;
        if (!Applied.TryGetValue(creature, out AppliedHpRecord? record) || !record.InitialCurrentPending)
        {
            return false;
        }

        ICombatState? combatState = creature.CombatState;
        if (combatState != null && combatState.Enemies.Contains(creature))
        {
            record.InitialCurrentPending = false;
            return false;
        }

        if (amount <= 0m || record.BaseMaxHp <= 0)
        {
            return false;
        }

        record.InitialCurrentPending = false;
        scaled = amount == record.BaseMaxHp
            ? record.ScaledMaxHp
            : Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * record.ScaledMaxHp / record.BaseMaxHp));

        return scaled != amount;
    }
}

[HarmonyPatch(typeof(Creature), nameof(Creature.SetCurrentHpInternal))]
internal static class EnemyInitialCurrentHpPatch
{
    private static void Postfix(Creature __instance, decimal amount)
    {
        if (EnemyHpCreatePatch.TryScaleInitialCurrent(__instance, amount, out decimal scaled))
        {
            __instance.SetCurrentHpInternal(scaled);
        }
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.SetMaxHp))]
internal static class EnemyPhaseHpPatch
{
    private sealed class PendingPhaseFill
    {
        public int ExpectedMaxHp;
    }

    private static readonly ConditionalWeakTable<Creature, PendingPhaseFill> Pending = new();

    private static void Postfix(Creature creature, ref Task __result)
    {
        __result = ScalePhaseHpAfterAsync(__result, creature);
    }

    private static async Task ScalePhaseHpAfterAsync(Task originalTask, Creature creature)
    {
        await originalTask;
        if (creature == null || creature.Side != CombatSide.Enemy || creature.Monster == null || creature.CurrentHp > 0)
        {
            return;
        }

        IRunState? runState = creature.CombatState?.RunState;
        if (runState == null)
        {
            return;
        }

        decimal hpMult = EnemyHpCreatePatch.GetEffectiveHpMultiplier(runState);
        if (hpMult == 1m)
        {
            return;
        }

        int baseMax = creature.MaxHp;
        if (baseMax <= 0 || baseMax >= 100000000)
        {
            return;
        }

        int scaledMax = DifficultyMath.ScaleHpRound(baseMax, hpMult);
        if (scaledMax == baseMax)
        {
            return;
        }

        creature.SetMaxHpInternal(scaledMax);
        Pending.Remove(creature);
        Pending.Add(creature, new PendingPhaseFill { ExpectedMaxHp = scaledMax });
        DifficultyHudPanel.RecordHpChange(creature.Monster.Id.Entry, baseMax, scaledMax, hpMult);

        Entry.Logger.Info(
            $"[{Entry.ModId}] Act {runState.CurrentActIndex + 1} Phase HP {creature.Monster.Id.Entry}: " +
            $"{baseMax} -> {scaledMax} ({DifficultyRunConfig.FormatMultiplierPercent(hpMult)})");
    }

    internal static bool TryConsumePending(Creature creature, out int expectedMaxHp)
    {
        if (Pending.TryGetValue(creature, out PendingPhaseFill? pending) && creature.CurrentHp > 0)
        {
            Pending.Remove(creature);
            expectedMaxHp = pending.ExpectedMaxHp;
            return true;
        }

        expectedMaxHp = 0;
        return false;
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Heal))]
internal static class CreatureHealPatch
{
    /// <summary>
    /// 醫療封鎖詞條：降低戰鬥中的玩家治療量 30%（營火治療已由 ModifyRestSiteHealAmount 處理，避免重複扣除）。
    /// </summary>
    private static void Prefix(Creature creature, ref decimal amount)
    {
        if (ContractRewardExecutor.IsGrantingReward)
        {
            return;
        }

        if (creature == null || !creature.IsPlayer || creature.IsPet || amount <= 0m)
        {
            return;
        }

        // 只在戰鬥內套用；營火等非戰鬥回血由 ModifyRestSiteHealAmount 處理
        if (creature.CombatState == null)
        {
            return;
        }

        IRunState? runState = creature.CombatState.RunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        decimal mult = contracts.HealMultiplier;
        if (creature.Player != null)
        {
            mult *= contracts.GetPlayerCollectibles(creature.Player.NetId).HealMultiplier;
        }

        if (mult == 1m)
        {
            return;
        }

        amount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * mult));
    }

    private static void Postfix(Creature creature, ref Task __result)
    {
        __result = ApplyPendingPhaseFillAfterAsync(__result, creature);
    }

    private static async Task ApplyPendingPhaseFillAfterAsync(Task originalTask, Creature creature)
    {
        await originalTask;
        if (creature != null && EnemyPhaseHpPatch.TryConsumePending(creature, out int expectedMaxHp))
        {
            creature.SetCurrentHpInternal(expectedMaxHp);
        }
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.SetCurrentHp))]
internal static class EnemyPhaseSetCurrentHpPatch
{
    private static void Postfix(Creature creature, ref Task __result)
    {
        __result = ApplyPendingPhaseFillAfterAsync(__result, creature);
    }

    private static async Task ApplyPendingPhaseFillAfterAsync(Task originalTask, Creature creature)
    {
        await originalTask;
        if (creature != null && EnemyPhaseHpPatch.TryConsumePending(creature, out int expectedMaxHp))
        {
            creature.SetCurrentHpInternal(expectedMaxHp);
        }
    }
}
