using System.Diagnostics;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 絕境協議（A10+ 終極試煉）純邏輯引擎（供實戰與自動化測試共用）。
/// </summary>
public static class AbyssProtocolEngine
{
    public const int LockedAscensionLevel = 10;
    public const decimal PreBossHealFraction = 0.50m;
    public const decimal AbyssScoreMultiplier = ContractScoring.AbyssVictoryScoreMultiplier;

    /// <summary>
    /// 從尚未簽署的終極協議（Apex）家族中確定性隨機抽出 1 項強制套用（可突破一般模式 2 項上限）。
    /// </summary>
    public static (ContractDefinition? Chosen, List<ContractFamily> Candidates) RollUnsignedApexProtocol(
        IEnumerable<string>? selectedTagIds,
        Random rng,
        bool samiDlcEnabled = false)
    {
        var signedFamilies = new HashSet<string>(StringComparer.Ordinal);
        bool hasSignedDlcEnding = false;
        if (selectedTagIds != null)
        {
            foreach (string id in selectedTagIds)
            {
                if (ContractCatalog.TryGet(id, out ContractDefinition def))
                {
                    signedFamilies.Add(def.FamilyId);
                    if (def.Category == ContractCategory.DlcEnding)
                    {
                        hasSignedDlcEnding = true;
                    }
                }
            }
        }

        var candidates = ContractCatalog.Families
            .Where(f => f.IsApex &&
                        f.Tiers.Count > 0 &&
                        !signedFamilies.Contains(f.FamilyId) &&
                        (!f.SamiDlcOnly || samiDlcEnabled) &&
                        (!hasSignedDlcEnding || f.Category != ContractCategory.DlcEnding))
            .ToList();

        if (candidates.Count == 0)
        {
            return (null, candidates);
        }

        ContractFamily pickedFamily = candidates[rng.Next(candidates.Count)];
        return (pickedFamily.Tiers[^1], candidates);
    }

    /// <summary>
    /// 構造轉盤橫向長條的格子序列（無相鄰重複，並確保指定落點索引必為中獎的終極協議）。
    /// </summary>
    public static List<ContractFamily> BuildRouletteStrip(
        IReadOnlyList<ContractFamily> candidates,
        ContractFamily winner,
        Random rng,
        int totalSlots = 40,
        int winningIndex = 33)
    {
        int safeTotal = Math.Max(winningIndex + 5, totalSlots);
        var pool = candidates.Count > 0 ? candidates.ToList() : [winner];
        var strip = new List<ContractFamily>(safeTotal);

        for (int i = 0; i < safeTotal; i++)
        {
            if (i == winningIndex)
            {
                strip.Add(winner);
                continue;
            }

            ContractFamily pick;
            if (pool.Count == 1)
            {
                pick = pool[0];
            }
            else
            {
                int guard = 0;
                do
                {
                    pick = pool[rng.Next(pool.Count)];
                    guard++;
                }
                while (guard < 8 &&
                       ((i > 0 && strip[i - 1].FamilyId == pick.FamilyId) ||
                        (i == winningIndex - 1 && pick.FamilyId == winner.FamilyId) ||
                        (i == winningIndex + 1 && pick.FamilyId == winner.FamilyId)));
            }

            strip.Add(pick);
        }

        return strip;
    }

    /// <summary>
    /// 判斷是否為第三方模組註冊的 Boss（命名空間非原版 MegaCrit.Sts2.Core.Models.Encounters）。
    /// </summary>
    public static bool IsModBoss(EncounterModel enc)
    {
        string? ns = enc.GetType().Namespace;
        return string.IsNullOrEmpty(ns) || !ns.StartsWith("MegaCrit.Sts2.Core.Models.Encounters", StringComparison.Ordinal);
    }

    /// <summary>
    /// 收集第 3 隻絕境 Boss 的轉盤候選池：
    /// 嚴格限定從第 3 幕（currentAct）的 Boss 池抽取（自動包含原版第 3 幕 Boss 與掛載於第 3 幕的第三方模組 Boss），
    /// 排除已在本局打過的 Boss；若第 3 幕所有 Boss 皆已打過，才回退至第 3 幕全體 Boss，絕不混入第 1／2 幕 Boss。
    /// </summary>
    public static List<EncounterModel> CollectThirdBossCandidates(RunState runState)
    {
        ActModel currentAct = runState.Act;
        var foughtIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (ActModel act in runState.Acts)
        {
            if (act.BossEncounter != null) foughtIds.Add(act.BossEncounter.Id.ToString());
            if (act.SecondBossEncounter != null) foughtIds.Add(act.SecondBossEncounter.Id.ToString());
        }

        var byId = new Dictionary<string, EncounterModel>(StringComparer.Ordinal);

        // 僅掃描當前第 3 幕的 Boss 池（含掛入第 3 幕的模組 Boss）
        foreach (EncounterModel enc in currentAct.AllBossEncounters)
        {
            if (enc == null) continue;
            string typeName = enc.GetType().Name;
            if (typeName.Contains("Mock", StringComparison.OrdinalIgnoreCase) ||
                typeName.Contains("Deprecated", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string id = enc.Id.ToString();
            if (!foughtIds.Contains(id))
            {
                byId[id] = enc;
            }
        }

        // 若第 3 幕未打過候選為空（例如該幕總計只有 2 隻 Boss 且雙重 Boss 已打完），則僅回退至第 3 幕所有 Boss
        if (byId.Count == 0)
        {
            foreach (EncounterModel enc in currentAct.AllBossEncounters)
            {
                if (enc == null) continue;
                string typeName = enc.GetType().Name;
                if (typeName.Contains("Mock", StringComparison.OrdinalIgnoreCase) ||
                    typeName.Contains("Deprecated", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                byId[enc.Id.ToString()] = enc;
            }
        }

        return byId.Values
            .OrderBy(e => e.Id.ToString(), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 構造 Boss 轉盤橫向長條格子序列（無相鄰重複，並確保指定落點索引必為中獎 Boss）。
    /// </summary>
    public static List<EncounterModel> BuildBossRouletteStrip(
        IReadOnlyList<EncounterModel> candidates,
        EncounterModel winner,
        Random rng,
        int totalSlots = 36,
        int winningIndex = 29)
    {
        int safeTotal = Math.Max(winningIndex + 5, totalSlots);
        var pool = candidates.Count > 0 ? candidates.ToList() : [winner];
        var strip = new List<EncounterModel>(safeTotal);
        string winId = winner.Id.ToString();

        for (int i = 0; i < safeTotal; i++)
        {
            if (i == winningIndex)
            {
                strip.Add(winner);
                continue;
            }

            EncounterModel pick;
            if (pool.Count == 1)
            {
                pick = pool[0];
            }
            else
            {
                int guard = 0;
                do
                {
                    pick = pool[rng.Next(pool.Count)];
                    guard++;
                }
                while (guard < 8 &&
                       ((i > 0 && string.Equals(strip[i - 1].Id.ToString(), pick.Id.ToString(), StringComparison.Ordinal)) ||
                        (i == winningIndex - 1 && string.Equals(pick.Id.ToString(), winId, StringComparison.Ordinal)) ||
                        (i == winningIndex + 1 && string.Equals(pick.Id.ToString(), winId, StringComparison.Ordinal))));
            }

            strip.Add(pick);
        }

        return strip;
    }

    /// <summary>
    /// 為第 3 幕關底追加的第 3 隻 Boss 選出未打過的隨機 Boss（第 3 幕剩餘 Boss ＋ 所有模組 Boss）。
    /// </summary>
    public static EncounterModel? PickThirdBossEncounter(RunState runState)
    {
        List<EncounterModel> pool = CollectThirdBossCandidates(runState);
        if (pool.Count == 0)
        {
            return null;
        }

        int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "abyss_third_boss", runState.CurrentActIndex);
        var rng = new Random(seed);
        return pool[rng.Next(pool.Count)];
    }

    public static EncounterModel? FindBossById(RunState runState, string? bossId)
    {
        if (string.IsNullOrWhiteSpace(bossId)) return null;
        foreach (ActModel act in runState.Acts)
        {
            foreach (EncounterModel enc in act.AllBossEncounters)
            {
                if (enc != null && string.Equals(enc.Id.ToString(), bossId, StringComparison.Ordinal))
                {
                    return enc;
                }
            }
        }

        try
        {
            foreach (EncounterModel enc in ModelDb.AllEncounters)
            {
                if (enc != null && string.Equals(enc.Id.ToString(), bossId, StringComparison.Ordinal))
                {
                    return enc;
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ResolveEncounterById fallback scan failed for '{bossId}': {ex.Message}");
        }

        return null;
    }
}

/// <summary>
/// 絕境協議：強制鎖定進階 10（A10）的開局與大廳安全網補丁。
/// </summary>
[HarmonyPatch]
internal static class AbyssAscensionLockPatches
{
    [HarmonyPatch(typeof(RunState), nameof(RunState.CreateForNewRun))]
    [HarmonyPrefix]
    private static void ForceA10OnCreateForNewRun(ref int ascensionLevel)
    {
        if (Entry.IsLobbyAbyssModeEnabled())
        {
            ascensionLevel = AbyssProtocolEngine.LockedAscensionLevel;
        }
    }

    [HarmonyPatch(typeof(RunState), "CreateShared")]
    [HarmonyPrefix]
    private static void ForceA10OnCreateShared(ref int ascensionLevel)
    {
        if (Entry.IsLobbyAbyssModeEnabled())
        {
            ascensionLevel = AbyssProtocolEngine.LockedAscensionLevel;
        }
    }

    [HarmonyPatch(typeof(NAscensionPanel), "IncrementAscension")]
    [HarmonyPrefix]
    private static bool BlockIncrementWhenAbyssLocked(NAscensionPanel __instance)
    {
        if (!Entry.IsLobbyAbyssModeEnabled())
        {
            return true;
        }

        __instance.SetMaxAscension(Math.Max(AbyssProtocolEngine.LockedAscensionLevel, __instance.Ascension));
        __instance.SetAscensionLevel(AbyssProtocolEngine.LockedAscensionLevel);
        return false;
    }

    [HarmonyPatch(typeof(NAscensionPanel), "DecrementAscension")]
    [HarmonyPrefix]
    private static bool BlockDecrementWhenAbyssLocked(NAscensionPanel __instance)
    {
        if (!Entry.IsLobbyAbyssModeEnabled())
        {
            return true;
        }

        __instance.SetMaxAscension(Math.Max(AbyssProtocolEngine.LockedAscensionLevel, __instance.Ascension));
        __instance.SetAscensionLevel(AbyssProtocolEngine.LockedAscensionLevel);
        return false;
    }
}

/// <summary>
/// 絕境協議核心攔截點：第 3 幕 A10 雙重 Boss 皆擊破後，於切入勝利房間前攔截 RunManager.EnterNextAct，
/// 啟動終極協議戰術轉盤、戰前 50% 回血＋藏品三選一，隨後進入第 3 隻隨機 Boss 連戰！
/// </summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
internal static class AbyssFinalBossInterceptPatch
{
    private static readonly System.Reflection.FieldInfo? LastTransitioningActIndexField =
        AccessTools.Field(typeof(ActChangeSynchronizer), "_lastTransitioningActIndex");

    private static bool Prefix(RunManager __instance, ref Task __result)
    {
        RunState? runState = __instance.DebugOnlyGetState();
        if (runState == null)
        {
            return true;
        }

        if (!Entry.TryGetRunConfig(runState, out DifficultyRunConfig config) || !config.AbyssModeEnabled)
        {
            return true;
        }

        ContractRunState contracts = Entry.GetOrCreateContractState(runState);
        contracts.Normalize();
        if (!contracts.AbyssModeActive)
        {
            return true;
        }

        // 僅在最後一幕（第 3 幕）且尚未完成絕境第 3 隻 Boss、且當前不是勝利房間時觸發
        bool isLastAct = runState.CurrentActIndex >= runState.Acts.Count - 1;
        if (!isLastAct || contracts.AbyssFinalBossCompleted || runState.CurrentRoom is { IsVictoryRoom: true })
        {
            return true;
        }

        // 重設 ActChangeSynchronizer._lastTransitioningActIndex，確保擊敗第 3 隻 Boss 後按下繼續能正常通關！
        try
        {
            LastTransitioningActIndexField?.SetValue(__instance.ActChangeSynchronizer, -1);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not reset ActChangeSynchronizer index: {ex.Message}");
        }

        __result = Task.CompletedTask;
        Callable.From(() => AbyssProtocolRouletteOverlay.TriggerAct3Endgame(runState)).CallDeferred();
        return false;
    }
}
