using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models.Powers;

namespace ActDifficultyScaler;

public enum FoldartalColor
{
    Red,    // 族群
    Green,  // 靈魂
    Blue,   // 自然
    Wild    // 特例（到來：必觸發協語）
}

public enum FoldartalSlot
{
    Layout, // 艾塔布局（上板）
    Effect  // 法瑪謀篇（下板）
}

public sealed record SamiParadigmDefinition(
    string Id,
    string Level1Name,
    string Level2Name,
    string ChaosIconFile,
    string Level1Description,
    string Level2Description,
    string BenefitSummary,
    int RiskPerLevel = 1,
    int Level1Score = 150,
    int Level2Score = 340);

public sealed record SamiFoldartalDefinition(
    string Id,
    string Name,
    FoldartalSlot Slot,
    FoldartalColor Color,
    string IconFile,
    string BgFile,
    string Description,
    string SynergyDescription);

public sealed record SamiAlterVariantDefinition(
    string BaseFamilyId,
    string AlterName,
    string AlterSummary,
    string AlterExtraDesc,
    int ExtraRisk,
    decimal ScoreMultiplier,
    ContractEffectSpec ExtraEffects,
    int BonusFoldartalsOnSign = 1);

public sealed record SamiCollapseTransition(
    int OldCollapseValue,
    int NewCollapseValue,
    int OldLevel,
    int NewLevel,
    string? ChangedParadigmId,
    int ChangedParadigmLevel,
    bool WasDeepened,
    bool WasRemoved);

public sealed record SamiFoldartalDeclareResult(
    bool Success,
    bool TriggeredSynergy,
    string Summary,
    int ImmediateGold,
    decimal ImmediateHealFraction,
    int ImmediateMaxHpBonus,
    int CollapseDelta,
    int ClearedDominionNodes,
    SamiCollapseTransition? CollapseTransition);

/// <summary>
/// 探索者的銀凇止境（IS#4 薩米肉鴿）DLC 狀態：掛載於 ContractRunState，隨存檔與聯機自動同步。
/// </summary>
public sealed class SamiRunState
{
    public bool Enabled { get; set; }
    public int CollapseValue { get; set; }
    public int DamageHitCounter { get; set; }
    public int LastCollapseFloorProcessed { get; set; }
    public int LastCollapseActProcessed { get; set; }
    public int LastDominionActIndex { get; set; } = -1;
    public bool EndingBossSuppliesGranted { get; set; }
    public bool EndingBossInProgress { get; set; }
    public bool EndingBossCompleted { get; set; }

    /// <summary>目前生效中的坍縮範式（ID -> 1 初始 / 2 深化，最多 4 種）。</summary>
    public Dictionary<string, int> ActiveParadigms { get; set; } = new(StringComparer.Ordinal);

    /// <summary>本幕地圖被「國度」紫黑扭曲包覆的節點座標（格式 "col,row"）。</summary>
    public List<string> DominionMapCoords { get; set; } = [];

    /// <summary>於地圖路徑上已烙印的密文板宣告（key = "col,row"，value = 宣告效果代碼清單，如 "totem_r_e1_syn"）。</summary>
    public Dictionary<string, List<string>> DeclaredMapNodes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>趨同性消耗已對每位玩家扣除的最大生命上限（歷史相容欄位；實際回補以 ConvergenceActualLossByPlayer 為準）。</summary>
    public int ConvergenceAppliedMaxHpLoss { get; set; }

    /// <summary>趨同性消耗對每位玩家「實際」扣除的最大生命上限（PlayerNetId 字串 -> 實際已扣值，防止保底 10 時歸還倒賺上限）。</summary>
    public Dictionary<string, int> ConvergenceActualLossByPlayer { get; set; } = new(StringComparer.Ordinal);

    /// <summary>密文板「憧憬」戰勝金幣 ×2 緩衝旗標：戰勝當下扣減密文次數後保留至進入下一房間前，確保戰利品畫面領金確實翻倍。</summary>
    public bool LongingGoldDoublePending { get; set; }

    /// <summary>隊伍持有的密文板 ID 清單（最多 8 塊）。</summary>
    public List<string> OwnedFoldartals { get; set; } = [];

    /// <summary>已宣告生效中的戰鬥型密文增益剩餘場數（效果 ID -> 剩餘場數，附 "_syn" 代表含協語強化）。</summary>
    public Dictionary<string, int> ActiveFoldartalBuffCharges { get; set; } = new(StringComparer.Ordinal);

    /// <summary>本局以【異格蛻變】高危變體簽署的詞條家族 ID 集合。</summary>
    public List<string> SignedAlterFamilyIds { get; set; } = [];

    /// <summary>目前三選一候選中已觸發【異格蛻變】的家族 ID 集合（多人聯機同步顯示同一張異格卡）。</summary>
    public List<string> PendingOfferAlterFamilyIds { get; set; } = [];

    public int CollapseLevel => Math.Clamp(CollapseValue / SamiDlcCatalog.CollapsePointsPerLevel, 0, SamiDlcCatalog.MaxCollapseLevel);

    public int GetParadigmLevel(string paradigmId) =>
        ActiveParadigms != null && ActiveParadigms.TryGetValue(paradigmId, out int lv) ? lv : 0;

    public bool HasParadigm(string paradigmId) => GetParadigmLevel(paradigmId) > 0;

    public bool IsAlterSigned(string familyId) =>
        SignedAlterFamilyIds != null && SignedAlterFamilyIds.Contains(familyId, StringComparer.Ordinal);

    public bool IsOfferAlter(string familyId) =>
        PendingOfferAlterFamilyIds != null && PendingOfferAlterFamilyIds.Contains(familyId, StringComparer.Ordinal);

    public bool IsDominionCoord(int col, int row) =>
        DominionMapCoords != null && DominionMapCoords.Contains($"{col},{row}", StringComparer.Ordinal);

    public void Normalize()
    {
        CollapseValue = Math.Clamp(CollapseValue, 0, SamiDlcCatalog.MaxCollapseValue);
        DamageHitCounter = Math.Max(0, DamageHitCounter);
        LastCollapseFloorProcessed = Math.Max(0, LastCollapseFloorProcessed);
        LastCollapseActProcessed = Math.Max(0, LastCollapseActProcessed);
        ConvergenceAppliedMaxHpLoss = Math.Max(0, ConvergenceAppliedMaxHpLoss);
        ConvergenceActualLossByPlayer = (ConvergenceActualLossByPlayer ?? new Dictionary<string, int>(StringComparer.Ordinal))
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

        ActiveParadigms = (ActiveParadigms ?? new Dictionary<string, int>(StringComparer.Ordinal))
            .Where(kv => SamiDlcCatalog.TryGetParadigm(kv.Key, out _) && kv.Value >= 1)
            .Take(SamiDlcCatalog.MaxActiveParadigms)
            .ToDictionary(kv => kv.Key, kv => Math.Clamp(kv.Value, 1, 2), StringComparer.Ordinal);

        DominionMapCoords = (DominionMapCoords ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var cleanDeclared = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (DeclaredMapNodes != null)
        {
            foreach ((string coordKey, List<string>? effs) in DeclaredMapNodes)
            {
                if (string.IsNullOrWhiteSpace(coordKey) || effs == null) continue;
                var valid = effs.Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
                if (valid.Count > 0) cleanDeclared[coordKey] = valid;
            }
        }
        DeclaredMapNodes = cleanDeclared;

        OwnedFoldartals = (OwnedFoldartals ?? [])
            .Where(id => SamiDlcCatalog.TryGetFoldartal(id, out _))
            .Take(SamiDlcCatalog.MaxOwnedFoldartals)
            .ToList();

        ActiveFoldartalBuffCharges = (ActiveFoldartalBuffCharges ?? new Dictionary<string, int>(StringComparer.Ordinal))
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

        SignedAlterFamilyIds = (SignedAlterFamilyIds ?? [])
            .Where(id => SamiDlcCatalog.TryGetAlterVariant(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        PendingOfferAlterFamilyIds = (PendingOfferAlterFamilyIds ?? [])
            .Where(id => SamiDlcCatalog.TryGetAlterVariant(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public SamiRunState Clone()
    {
        Normalize();
        return new SamiRunState
        {
            Enabled = Enabled,
            CollapseValue = CollapseValue,
            DamageHitCounter = DamageHitCounter,
            LastCollapseFloorProcessed = LastCollapseFloorProcessed,
            LastCollapseActProcessed = LastCollapseActProcessed,
            LastDominionActIndex = LastDominionActIndex,
            EndingBossSuppliesGranted = EndingBossSuppliesGranted,
            EndingBossInProgress = EndingBossInProgress,
            EndingBossCompleted = EndingBossCompleted,
            ActiveParadigms = new Dictionary<string, int>(ActiveParadigms, StringComparer.Ordinal),
            DominionMapCoords = [.. DominionMapCoords],
            DeclaredMapNodes = DeclaredMapNodes.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value), StringComparer.Ordinal),
            ConvergenceAppliedMaxHpLoss = ConvergenceAppliedMaxHpLoss,
            ConvergenceActualLossByPlayer = new Dictionary<string, int>(ConvergenceActualLossByPlayer, StringComparer.Ordinal),
            LongingGoldDoublePending = LongingGoldDoublePending,
            OwnedFoldartals = [.. OwnedFoldartals],
            ActiveFoldartalBuffCharges = new Dictionary<string, int>(ActiveFoldartalBuffCharges, StringComparer.Ordinal),
            SignedAlterFamilyIds = [.. SignedAlterFamilyIds],
            PendingOfferAlterFamilyIds = [.. PendingOfferAlterFamilyIds]
        };
    }
}

public static class SamiDlcCatalog
{
    public const string SamiDlcId = "sami_is4";

    public const int CollapsePointsPerLevel = 3;
    public const int MaxCollapseLevel = 8;
    public const int MaxCollapseValue = CollapsePointsPerLevel * MaxCollapseLevel; // 24
    public const int MaxActiveParadigms = 4;
    public const int MaxOwnedFoldartals = 8;

    // 坍縮範式 ID
    public const string ParadigmDominion = "sami_dominion";
    public const string ParadigmEmotional = "sami_emotional_entity";
    public const string ParadigmNonlinear = "sami_nonlinear";
    public const string ParadigmPressure = "sami_pressure";
    public const string ParadigmDequantization = "sami_dequantization";
    public const string ParadigmConvergence = "sami_convergence";
    public const string ParadigmParadox = "sami_paradox";
    public const string ParadigmTriggerInjury = "sami_trigger_injury";

    // 四大結局 Boss 終極協議家族 ID
    public const string ApexSamiWillId = "apex_sami_will";
    public const string ApexSamiEntropyId = "apex_sami_entropy";
    public const string ApexSamiGardenerId = "apex_sami_gardener";
    public const string ApexSamiSandsId = "apex_sami_sands";

    public static bool IsSamiDlcContractFamily(string familyId) =>
        familyId is ApexSamiWillId or ApexSamiEntropyId or ApexSamiGardenerId or ApexSamiSandsId;

    public static readonly IReadOnlyList<SamiParadigmDefinition> Paradigms =
    [
        new(
            ParadigmDominion,
            "實質性坍縮",
            "蔓延性坍縮",
            "sami/chaos_2.png",
            "於本幕地圖隨機標記 3 處尚未行經的戰鬥節點並以【國度】紫黑扭曲包裹；進入國度節點戰鬥時，每回合隨機 1 張手牌受【國度】污染，打出時傷害與格擋降低 20%。",
            "於本幕地圖標記 5 處戰鬥節點並以【國度】包裹；進入國度節點戰鬥時，每回合隨機 2 張手牌受【國度】污染，打出時傷害與格擋降低 35%。",
            ""),
        new(
            ParadigmEmotional,
            "情緒實體",
            "恐怖實體",
            "sami/chaos_4.png",
            "每場戰鬥中，每隻登場敵人各自有 10% 機率異化為【情緒實體】（最大生命 +45%、開場 +1 力量），每場戰鬥最多出現 1 隻。",
            "每場戰鬥中，每隻登場敵人各自有 15% 機率異化為【恐怖實體】（最大生命 +70%、開場 +2 力量），每場戰鬥最多出現 1 隻。",
            ""),
        new(
            ParadigmNonlinear,
            "非線性移動",
            "非線性行動",
            "sami/chaos_3.png",
            "敵人每回合累計受到傷害達 4 次（多人動態增加：4 + (人數-1)×2）時，立即觸發【非線性加速】：本回合攻擊傷害 +18% 並獲得 4 × 人數 護甲。",
            "敵人每回合累計受到傷害達 4 次（多人動態增加：4 + (人數-1)×2）時，立即觸發【非線性行動】：本回合攻擊傷害 +28%、獲得 6 × 人數 護甲且多段攻擊段數 +1。",
            ""),
        new(
            ParadigmPressure,
            "氣壓異常",
            "氣壓失序",
            "sami/chaos_6.png",
            "戰鬥中每第 3 回合（第 3、6、9…回合）抽牌減少 1 張。",
            "戰鬥中每偶數回合（第 2、4、6…回合）抽牌減少 1 張。",
            ""),
        new(
            ParadigmDequantization,
            "去量化",
            "去量深化",
            "sami/chaos_1.png",
            "每回合開始從手牌中隨機抽取 1 張牌附加【去量化】（本回合費用 +1，封頂不超過 3 費），下回合自動還原。",
            "每回合開始從手牌中隨機抽取 2 張牌附加【去量深化】（本回合費用 +1，封頂不超過 3 費），下回合自動還原。",
            ""),
        new(
            ParadigmConvergence,
            "趨同性消耗",
            "趨同性缺失",
            "sami/chaos_8.png",
            "連動坍縮值：本局坍縮值每累積 3 點（每升 1 坍縮等級），暫時扣除全隊 4 點最大生命上限；使用密文板降低坍縮值時立即等額回補。",
            "連動坍縮值：本局坍縮值每累積 3 點（每升 1 坍縮等級），暫時扣除全隊 7 點最大生命上限；使用密文板降低坍縮值時立即等額回補。",
            ""),
        new(
            ParadigmParadox,
            "泛社會悖論",
            "泛文明悖論",
            "sami/chaos_5.png",
            "商店所有商品售價提升 +30%。",
            "商店所有商品售價提升 +50%。",
            ""),
        new(
            ParadigmTriggerInjury,
            "觸發性損傷",
            "觸發性危殆",
            "sami/chaos_7.png",
            "每場戰鬥開始時，全體玩家直接失去當前生命的 5%（不致死，最低保留 1 HP）。",
            "每場戰鬥開始時，全體玩家直接失去當前生命的 10%（不致死，最低保留 1 HP）。",
            "")
    ];

    private static readonly Dictionary<string, SamiParadigmDefinition> ParadigmById =
        Paradigms.ToDictionary(p => p.Id, StringComparer.Ordinal);

    public static bool TryGetParadigm(string id, out SamiParadigmDefinition def) =>
        ParadigmById.TryGetValue(id, out def!);

    public static string GetSightIconFile(int collapseLevel) => collapseLevel switch
    {
        <= 0 => "sami/sight_zero.png",
        <= 2 => "sami/sight_low.png",
        <= 4 => "sami/sight_normal.png",
        <= 6 => "sami/sight_high.png",
        _ => "sami/sight_full.png"
    };

    /// <summary>高解析薩米視界／坍縮之眼紋章（199×199 官方原圖）。</summary>
    public static string GetSightEmblemFile(int collapseLevel) =>
        collapseLevel >= 5 ? "sami/ui_relic_curse.png" : "sami/ui_vision.png";

    public static string GetSlotHeaderIconFile(FoldartalSlot slot) =>
        slot == FoldartalSlot.Layout ? "sami/ui_totem_upper.png" : "sami/ui_totem_lower.png";

    public static string GetSynergyEnchantIconFile(FoldartalColor color) => color switch
    {
        FoldartalColor.Red => "sami/totem_enchant_1.png",
        FoldartalColor.Green => "sami/totem_enchant_2.png",
        FoldartalColor.Blue => "sami/totem_enchant_3.png",
        _ => "sami/totem_enchant_4.png"
    };

    public static string GetBossCrestFile() => "sami/bg_boss.png";

    public static readonly IReadOnlyList<SamiFoldartalDefinition> Foldartals =
    [
        // === 布局（上板）===
        new("totem_r_l2", "獵手", FoldartalSlot.Layout, FoldartalColor.Red, "sami/rogue_3_totem_R_L2.png", "sami/bg_red.png",
            "戰鬥布局：令本因效果生效於「下一場戰鬥」（1 場）。", "🔴 族群協語：搭配紅色本因時觸發強力協語加成！"),
        new("totem_r_l6", "英雄", FoldartalSlot.Layout, FoldartalColor.Red, "sami/rogue_3_totem_R_L6.png", "sami/bg_red.png",
            "強效戰鬥布局：令本因效果持續生效於「接下來 2 場戰鬥」！", "🔴 族群協語：搭配紅色本因時觸發強力協語加成！"),
        new("totem_g_l2", "水面", FoldartalSlot.Layout, FoldartalColor.Green, "sami/rogue_3_totem_G_L2.png", "sami/bg_green.png",
            "靈魂布局：立即觸發資源／宣告效果。", "🟢 靈魂協語：搭配綠色本因時觸發強力協語加成！"),
        new("totem_g_l6", "大地", FoldartalSlot.Layout, FoldartalColor.Green, "sami/rogue_3_totem_G_L6.png", "sami/bg_green.png",
            "廣袤靈魂布局：立即觸發宣告效果，且金幣／回復類數值額外 +50%！", "🟢 靈魂協語：搭配綠色本因時觸發強力協語加成！"),
        new("totem_b_l1", "源石", FoldartalSlot.Layout, FoldartalColor.Blue, "sami/rogue_3_totem_B_L1.png", "sami/bg_blue.png",
            "自然布局：作用於本局坍縮環境與危機狀態。", "🔵 自然協語：搭配藍色本因時觸發強力協語加成！"),
        new("totem_b_l4", "灌木", FoldartalSlot.Layout, FoldartalColor.Blue, "sami/rogue_3_totem_B_L4.png", "sami/bg_blue.png",
            "自然清除布局：宣告時額外淨化 2 處地圖【國度】污染節點！", "🔵 自然協語：搭配藍色本因時觸發強力協語加成！"),
        new("totem_a_l1", "到來", FoldartalSlot.Layout, FoldartalColor.Wild, "sami/rogue_3_totem_A_L1.png", "sami/bg_all.png",
            "萬能特例布局：可與任意顏色本因組合，並「必定觸發柯瓦狄協語」！", "⭐ 必定觸發柯瓦狄協語強化！"),

        // === 本因（下板）===
        new("totem_r_e1", "歌唱", FoldartalSlot.Effect, FoldartalColor.Red, "sami/rogue_3_totem_R_E1.png", "sami/bg_red.png",
            "目標戰鬥中我方全體攻擊傷害 +25%。", "【協語強化】目標戰鬥第 1 回合再額外 +1 能量！"),
        new("totem_r_e2", "沉默", FoldartalSlot.Effect, FoldartalColor.Red, "sami/rogue_3_totem_R_E2.png", "sami/bg_red.png",
            "目標戰鬥中我方全體格擋 +30%，且開戰獲得 +15 護甲。", "【協語強化】目標戰鬥開戰再額外 +2 人工製品！"),
        new("totem_g_e1", "喜悅", FoldartalSlot.Effect, FoldartalColor.Green, "sami/rogue_3_totem_G_E1.png", "sami/bg_green.png",
            "立即使全體玩家獲得 +45 金幣。", "【協語強化】再額外 +25 金幣（共 +70 金幣）！"),
        new("totem_g_e5", "憧憬", FoldartalSlot.Effect, FoldartalColor.Green, "sami/rogue_3_totem_G_E5.png", "sami/bg_green.png",
            "目標戰鬥勝利時獲得的金幣翻倍（×2.0）。", "【協語強化】宣告當下再立即贈送 +25 金幣！"),
        new("totem_b_e1", "巡視", FoldartalSlot.Effect, FoldartalColor.Blue, "sami/rogue_3_totem_B_E1.png", "sami/bg_blue.png",
            "立即降低坍縮值 -3（同步弱化／消除坍縮範式並回補趨同性血上限），並清 2 處地圖國度！", "【協語強化】改為降低坍縮值 -5 並清 4 處地圖國度！"),
        new("totem_b_e3", "捕獵", FoldartalSlot.Effect, FoldartalColor.Blue, "sami/rogue_3_totem_B_E3.png", "sami/bg_blue.png",
            "目標戰鬥敵方血攻 +15%，但戰勝後全隊立即獲得 +45 金幣與額外 +1 次藏品進度！", "【協語強化】戰勝再額外回復全隊 15% 最大生命！"),
        new("totem_b_e7", "歇息", FoldartalSlot.Effect, FoldartalColor.Blue, "sami/rogue_3_totem_B_E7.png", "sami/bg_blue.png",
            "立即回復全隊 20% 最大生命，並降低坍縮值 -2。", "【協語強化】全隊最大生命再永久 +4，且降坍縮值 -3！")
    ];

    private static readonly Dictionary<string, SamiFoldartalDefinition> FoldartalById =
        Foldartals.ToDictionary(f => f.Id, StringComparer.Ordinal);

    public static bool TryGetFoldartal(string id, out SamiFoldartalDefinition def) =>
        FoldartalById.TryGetValue(id, out def!);

    /// <summary>
    /// 詞條三選一低機率【異格蛻變】清單（含 4 大薩米結局 Boss 終極協議 ＋ 6 項主線人氣詞條）。
    /// </summary>
    public static readonly IReadOnlyList<SamiAlterVariantDefinition> AlterVariants =
    [
        // === 4 大薩米結局 Boss 異格蛻變（真正機制變化，還原方舟高難變體！）===
        new(
            ApexSamiWillId,
            "【異格】薩米的意志：永恆冰穹",
            "異格機制變化：66% 與 33% 血量各展開 1 次【雙階段冰穹】（55% 減傷＋每回合 +2 寒冷）；每次崩解皆強制暈眩 1 回合＋3 易傷！",
            "【異格機制變化】敵血 +15%；於 66% 與 33% 血量各自觸發 1 次 2 回合【冰穹形態】（全傷減免 55%、每回合全隊 +2 層寒冷），且每次崩解皆強制【暈眩 1 回合】並陷入 3 層易傷（不受絕境抹除）！簽署額外獲贈 1 塊密文板。",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.15m }),
        new(
            ApexSamiEntropyId,
            "【異格】「木裂」埃克提爾尼爾：終焉樹痕",
            "異格機制變化：每 2 回合自動淨化自身 1 層 Debuff，受擊達 4+(人數-1)×2 次觸發樹痕蓄甲，且破甲附加 2 層寒冷！",
            "【異格機制變化】敵血 +15%、攻 +12%、開場額外 +2 力量；每 2 回合自動淨化 1 層負面狀態，每累計受擊 4+(人數-1)×2 次立刻獲得 15×人數 護甲，破甲命中附加 2 層【寒冷】！簽署額外獲贈 1 塊密文板。",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.15m, EnemyAttackBonus = 0.12m, EnemyStartPowers = [new(typeof(StrengthPower), 2)] }),
        new(
            ApexSamiGardenerId,
            "【異格】無垠回蕩克雷松：維度哨兵",
            "異格機制變化（原版哨兵）：維度障壁升至 7+(人數-1)×4 層且減傷 -90%；每回合污染 3 張手牌為強化【苗圃】（打出 -30%、疊污染值每回合 ×2 傷；留手每張令克雷松 +30% 增傷）；每 2 回合發放【空間穩定裝置】可自選全牌組 5 張免疫苗圃並減半污染值！",
            "【異格機制變化】還原方舟高難【哨兵】：維度障壁升至 7+(人數-1)×4 層且存在時承受攻擊傷害 -90%（近乎無敵）；每回合污染 3 張手牌為【苗圃】（打出攻防 -30% 並 +1 污染值，回合結束受污染值 ×2 傷；留手每張使克雷松 +30% 增傷）；每 2 回合發放 0 費【空間穩定裝置】（抽 1、剝 2 層障壁、自選全牌組 5 張永久免疫苗圃並減半污染值）；破盾強制【暈眩 1 回合】＋3 易傷、重置敵增傷並減半全隊污染值！簽署額外獲贈 1 塊密文板。",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.15m }),
        new(
            ApexSamiSandsId,
            "【異格】歷法之王＆大地之鞭：邁入永恆",
            "異格機制變化：每 3 回合雙王發動【敕令×征服】全場聯動（全隊虛弱＋全敵補甲加力），任一陣亡另一位回血 25% 轉【永恆決戰】！",
            "【異格機制變化】敵血 +15%、攻 +10%；雙王每逢第 3 回合發動聯動技【敕令×征服】（全隊 1 層虛弱、全敵 10×人數 護甲與 +2 力量），且任一核心陣亡時另一位立刻回復 25% 最大生命並進入【永恆決戰】（+6 力量、攻擊 +40%）！簽署額外獲贈 1 塊密文板。",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.15m, EnemyAttackBonus = 0.10m }),

        // === 6 項主線人氣詞條異格蛻變（含人數縮放與實質機制變化）===
        new(
            "enemy_hp",
            "【異格】源石環境：超臨界活性",
            "異格機制變化：敵方最大生命 +20%、開戰 2 層人工製品，且敵人首次低於 50% 血時補 10×人數 護甲！",
            "【異格機制變化】額外敵血 +20%、開戰 +2 人工製品，且任一敵人首次跌破 50% 血量時立刻獲得 10×人數 護甲！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.20m, EnemyStartPowers = [new(typeof(ArtifactPower), 2)] }),
        new(
            "enemy_start_str",
            "【異格】目標：赤紅鋒刃",
            "異格機制變化：全體敵人開戰額外 +2 力量、攻 +10%，且敵方造成破甲傷害時附加 1 層易傷！",
            "【異格機制變化】全體敵人開戰再 +2 力量與 +10% 攻擊，且造成破甲傷害時賦予目標 1 層易傷！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyAttackBonus = 0.10m, EnemyStartPowers = [new(typeof(StrengthPower), 2)] }),
        new(
            "deflection_field",
            "【異格】目標：超頻偏折力場",
            "異格人數縮放強化：偏折力場額外 +3 層（多人每多 1 人再 +2 層）且敵血 +10%，破膜暈眩同步令全場敵人 2 易傷！",
            "【異格人數縮放】偏折力場額外 +3 層（每多 1 名玩家再 +2 層）與敵血 +10%！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.10m, DeflectionFieldBaseStacks = 3, DeflectionFieldPerExtraPlayer = 2 }),
        new(
            "nervous_impairment",
            "【異格】源石環境：深淵神經崩壞",
            "異格機制變化：神經爆條傷害 +6、虛弱 +1、脆弱 +1，且開啟銀凇 DLC 時爆條同步推進坍縮值 +1！",
            "【異格機制變化】神經損傷爆條額外 +6 傷、+1 虛弱與 +1 脆弱；開啟銀凇 DLC 時爆條還會推進坍縮值 +1！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { NervousImpairmentBurstDamage = 6, NervousImpairmentBurstWeak = 1, NervousImpairmentBurstFrail = 1 }),
        new(
            "volatile_slug",
            "【異格】目標：高能連鎖原石蟲",
            "異格機制變化：敵人死亡自爆傷害額外 +6 且附帶全隊 1 層虛弱，但戰勝賞金再額外 +25 金幣！",
            "【異格機制變化】自爆傷害額外 +6 點並施加 1 層虛弱，戰勝再額外 +25 金幣！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { VolatileSlugDeathDamage = 6, VictoryBonusGold = 25 }),
        new(
            "sarkaz_sentinel",
            "【異格】目標：王庭哨兵隊長",
            "異格機制變化：哨兵拉響警報時額外給予全場敵人 +2 力量、6×人數 護甲與 1 層人工製品！",
            "【異格機制變化】哨兵敵血 +12%，拉響警報時全體敵人額外再獲 +2 力量、6 × 人數 護甲與 1 層人工製品！",
            ExtraRisk: 1,
            ScoreMultiplier: 1.60m,
            new ContractEffectSpec { EnemyHpBonus = 0.12m, SarkazSentinelStrength = 2, SarkazSentinelBlock = 6 })
    ];

    private static readonly Dictionary<string, SamiAlterVariantDefinition> AlterByFamilyId =
        AlterVariants.ToDictionary(a => a.BaseFamilyId, StringComparer.Ordinal);

    public static bool TryGetAlterVariant(string familyId, out SamiAlterVariantDefinition def) =>
        AlterByFamilyId.TryGetValue(familyId, out def!);
}

/// <summary>
/// 薩米坍縮循環、地圖國度抽取、密文板宣告與異格蛻變純計算引擎（供實戰與單元測試共用）。
/// </summary>
public static class SamiCollapseEngine
{
    public static int GetDamageHitsPerCollapse(int playerCount)
    {
        int p = Math.Max(1, playerCount);
        return 5 * p; // 全隊累計承受 5N 次破甲傷害提升 1 點坍縮值（1p=5, 2p=10, 3p=15, 4p=20）
    }

    public static int GetNonlinearHitThreshold(int playerCount)
    {
        int p = Math.Max(1, playerCount);
        return 4 + ((p - 1) * 2); // 1p=4, 2p=6, 3p=8, 4p=10
    }

    /// <summary>克雷松「維度障壁」次數盾依玩家人數動態縮放（不易秒破）。</summary>
    public static int GetGardenerBarrierStacks(int playerCount, bool isAlter)
    {
        int p = Math.Max(1, playerCount);
        return isAlter
            ? 7 + ((p - 1) * 4) // 1p=7, 2p=11, 3p=15, 4p=19
            : 5 + ((p - 1) * 3); // 1p=5, 2p=8, 3p=11, 4p=14
    }

    /// <summary>異格木裂「終焉樹痕」受擊蓄甲次數門檻依玩家人數縮放。</summary>
    public static int GetEntropyAlterHitThreshold(int playerCount)
    {
        int p = Math.Max(1, playerCount);
        return 4 + ((p - 1) * 2); // 1p=4, 2p=6, 3p=8, 4p=10
    }

    public static int CalculateDesiredConvergenceMaxHpLoss(SamiRunState sami)
    {
        if (!sami.Enabled) return 0;
        int lv = sami.GetParadigmLevel(SamiDlcCatalog.ParadigmConvergence);
        if (lv <= 0) return 0;
        int stacks = sami.CollapseValue / SamiDlcCatalog.CollapsePointsPerLevel; // 每 3 點（每升 1 坍縮等級）扣 4 / 7
        return stacks * (lv >= 2 ? 7 : 4);
    }

    /// <summary>
    /// 計算單一玩家在「趨同性消耗／缺失」下的實際最大生命調整：
    /// 扣除時尊重最低下限（max(10, currentMaxHp/5)）並只記錄實際扣除額；回補時絕不超過曾實際扣除的總額。
    /// </summary>
    public static (int NextMaxHp, int NewActualLoss, int AppliedMaxHpChange) ComputeConvergenceHpAdjustment(
        int currentMaxHp,
        int currentActualLoss,
        int desiredTotalLoss)
    {
        int safeActual = Math.Max(0, currentActualLoss);
        int safeDesired = Math.Max(0, desiredTotalLoss);
        int diff = safeDesired - safeActual;
        if (diff == 0 || currentMaxHp <= 0)
        {
            return (currentMaxHp, safeActual, 0);
        }

        if (diff > 0)
        {
            int minFloor = Math.Max(10, currentMaxHp / 5);
            int nextMax = Math.Max(minFloor, currentMaxHp - diff);
            // 若原最大生命本身已低於 minFloor，不可反向加血
            if (nextMax > currentMaxHp)
            {
                nextMax = currentMaxHp;
            }

            int actualDeducted = currentMaxHp - nextMax;
            return (nextMax, safeActual + actualDeducted, -actualDeducted);
        }
        else
        {
            int actualRestored = Math.Min(safeActual, -diff);
            int nextMax = currentMaxHp + actualRestored;
            return (nextMax, safeActual - actualRestored, actualRestored);
        }
    }

    public static void InitializeForNewRun(SamiRunState sami)
    {
        sami.Enabled = true;
        sami.CollapseValue = 0;
        sami.DamageHitCounter = 0;
        sami.LastCollapseFloorProcessed = 0;
        sami.LastCollapseActProcessed = 0;
        sami.LastDominionActIndex = -1;
        sami.EndingBossSuppliesGranted = false;
        sami.EndingBossInProgress = false;
        sami.EndingBossCompleted = false;
        sami.ActiveParadigms.Clear();
        sami.DominionMapCoords.Clear();
        sami.DeclaredMapNodes.Clear();
        sami.ConvergenceAppliedMaxHpLoss = 0;
        sami.ConvergenceActualLossByPlayer.Clear();
        sami.LongingGoldDoublePending = false;
        sami.ActiveFoldartalBuffCharges.Clear();
        // 開局贈送 1 組新手密文板（萬能「到來」＋ 藍色「巡視」），讓玩家一開局就能體驗協語降坍縮！
        if (sami.OwnedFoldartals.Count == 0)
        {
            sami.OwnedFoldartals.Add("totem_a_l1");
            sami.OwnedFoldartals.Add("totem_b_e1");
        }
    }

    /// <summary>
    /// 推進或降低坍縮值，並依最新坍縮等級自動抽取／深化／消退坍縮範式。
    /// </summary>
    public static SamiCollapseTransition AdjustCollapse(SamiRunState sami, int delta, int seed)
    {
        sami.Normalize();
        int oldVal = sami.CollapseValue;
        int oldLv = sami.CollapseLevel;
        int newVal = Math.Clamp(oldVal + delta, 0, SamiDlcCatalog.MaxCollapseValue);
        sami.CollapseValue = newVal;
        int newLv = sami.CollapseLevel;

        string? changedId = null;
        int changedLv = 0;
        bool wasDeepened = false;
        bool wasRemoved = false;

        var rng = new Random(seed);

        // 升階：補齊 ActiveParadigms 總階數至 newLv（最多 4 種 × Lv.2 = 8 階）
        while (GetTotalParadigmLevels(sami) < newLv)
        {
            List<string> unowned = SamiDlcCatalog.Paradigms
                .Select(p => p.Id)
                .Where(id => !sami.ActiveParadigms.ContainsKey(id))
                .ToList();
            List<string> deepenCandidates = sami.ActiveParadigms
                .Where(kv => kv.Value == 1)
                .Select(kv => kv.Key)
                .ToList();

            bool canAddNew = sami.ActiveParadigms.Count < SamiDlcCatalog.MaxActiveParadigms && unowned.Count > 0;
            bool shouldDeepen = !canAddNew || (deepenCandidates.Count > 0 && rng.NextDouble() < 0.28);

            if (shouldDeepen && deepenCandidates.Count > 0)
            {
                string pick = deepenCandidates[rng.Next(deepenCandidates.Count)];
                sami.ActiveParadigms[pick] = 2;
                changedId = pick;
                changedLv = 2;
                wasDeepened = true;
                wasRemoved = false;
            }
            else if (canAddNew)
            {
                string pick = unowned[rng.Next(unowned.Count)];
                sami.ActiveParadigms[pick] = 1;
                changedId = pick;
                changedLv = 1;
                wasDeepened = false;
                wasRemoved = false;
            }
            else
            {
                break;
            }
        }

        // 降階：透過密文板降低坍縮值時，消退（Lv.2→1）或移除（Lv.1→0）範式
        while (GetTotalParadigmLevels(sami) > newLv && sami.ActiveParadigms.Count > 0)
        {
            List<string> keys = sami.ActiveParadigms.Keys.ToList();
            string pick = keys[rng.Next(keys.Count)];
            int cur = sami.ActiveParadigms[pick];
            if (cur >= 2)
            {
                sami.ActiveParadigms[pick] = 1;
                changedId = pick;
                changedLv = 1;
                wasDeepened = false;
                wasRemoved = false;
            }
            else
            {
                sami.ActiveParadigms.Remove(pick);
                changedId = pick;
                changedLv = 0;
                wasDeepened = false;
                wasRemoved = true;
            }
        }

        sami.Normalize();
        return new SamiCollapseTransition(oldVal, newVal, oldLv, newLv, changedId, changedLv, wasDeepened, wasRemoved);
    }

    public static int GetTotalParadigmLevels(SamiRunState sami)
    {
        int sum = 0;
        if (sami?.ActiveParadigms == null || sami.ActiveParadigms.Count == 0) return 0;
        foreach (int lv in sami.ActiveParadigms.Values) sum += lv;
        return sum;
    }

    /// <summary>
    /// 記錄戰鬥中一次玩家破甲損血；達門檻時自動推進坍縮值 +1。
    /// </summary>
    public static SamiCollapseTransition? RecordPlayerUnblockedHit(SamiRunState sami, int playerCount, int seed)
    {
        if (!sami.Enabled) return null;
        sami.DamageHitCounter++;
        int threshold = GetDamageHitsPerCollapse(playerCount);
        if (sami.DamageHitCounter < threshold)
        {
            return null;
        }

        sami.DamageHitCounter -= threshold;
        return AdjustCollapse(sami, +1, seed);
    }

    /// <summary>
    /// 進入下一大層（換幕 Act 1→2、Act 2→3…）時推進坍縮值 +3（必定推進 1 級坍縮）；不再每 5 層自然遞增。
    /// </summary>
    public static SamiCollapseTransition? ProcessFloorProgression(SamiRunState sami, int totalFloor, int actIndex, int seed)
    {
        if (!sami.Enabled)
        {
            return null;
        }

        if (totalFloor > sami.LastCollapseFloorProcessed)
        {
            sami.LastCollapseFloorProcessed = totalFloor;
        }

        if (actIndex <= sami.LastCollapseActProcessed)
        {
            return null;
        }

        int actsAdvanced = actIndex - sami.LastCollapseActProcessed;
        sami.LastCollapseActProcessed = actIndex;
        int delta = actsAdvanced * SamiDlcCatalog.CollapsePointsPerLevel; // 每進新幕 +3（必升 1 級）
        return delta > 0 ? AdjustCollapse(sami, delta, seed) : null;
    }

    /// <summary>
    /// 為「實質性坍縮 / 蔓延性坍縮」隨機抽取本幕尚未行經的戰鬥節點座標（3 / 5 處）。
    /// </summary>
    public static void EnsureDominionMapCoords(SamiRunState sami, ActMap? map, int actIndex, int currentRow, int seed)
    {
        if (!sami.Enabled || map == null) return;
        int lv = sami.GetParadigmLevel(SamiDlcCatalog.ParadigmDominion);
        if (lv <= 0)
        {
            sami.DominionMapCoords.Clear();
            return;
        }

        int targetCount = lv >= 2 ? 5 : 3;
        if (sami.LastDominionActIndex != actIndex)
        {
            sami.DominionMapCoords.Clear();
            sami.DeclaredMapNodes.Clear();
            sami.LastDominionActIndex = actIndex;
        }

        if (sami.DominionMapCoords.Count >= targetCount)
        {
            return;
        }

        List<MapPoint> candidates = map.GetAllMapPoints()
            .Where(p => p != null &&
                        p.coord.row > currentRow &&
                        (p.PointType == MapPointType.Monster || p.PointType == MapPointType.Elite) &&
                        !sami.IsDominionCoord(p.coord.col, p.coord.row))
            .OrderBy(p => p.coord.row)
            .ThenBy(p => p.coord.col)
            .ToList();

        var rng = new Random(seed);
        while (sami.DominionMapCoords.Count < targetCount && candidates.Count > 0)
        {
            int idx = rng.Next(candidates.Count);
            MapPoint picked = candidates[idx];
            candidates.RemoveAt(idx);
            sami.DominionMapCoords.Add($"{picked.coord.col},{picked.coord.row}");
        }
    }

    /// <summary>
    /// 詞條三選一低機率【異格蛻變】判定（每次三選一最多觸發 1 張，確定性種子保證聯機全隊一致）。
    /// </summary>
    public static List<string> RollAlterOfferFamilyIds(
        IReadOnlyList<string> offerFamilyIds,
        SamiRunState sami,
        bool isAbyssMode,
        int seed)
    {
        var result = new List<string>();
        if (offerFamilyIds.Count == 0) return result;

        double chance = 0.10;
        if (isAbyssMode) chance += 0.04;
        if (sami.Enabled && sami.CollapseLevel >= 4) chance += 0.04;

        var rng = new Random(seed);
        foreach (string fid in offerFamilyIds)
        {
            if (!SamiDlcCatalog.TryGetAlterVariant(fid, out _)) continue;
            if (rng.NextDouble() < chance)
            {
                result.Add(fid);
                break; // 單次三選一最多 1 張蛻變，保持驚喜感與平衡
            }
        }

        return result;
    }

    /// <summary>
    /// 隨機發放 1 塊密文板（保持布局／本因數量平衡）。
    /// </summary>
    public static string? GrantRandomFoldartal(SamiRunState sami, int seed)
    {
        if (!sami.Enabled || sami.OwnedFoldartals.Count >= SamiDlcCatalog.MaxOwnedFoldartals)
        {
            return null;
        }

        int layoutCount = sami.OwnedFoldartals.Count(id => SamiDlcCatalog.TryGetFoldartal(id, out var d) && d.Slot == FoldartalSlot.Layout);
        int effectCount = sami.OwnedFoldartals.Count - layoutCount;
        FoldartalSlot preferredSlot = layoutCount <= effectCount ? FoldartalSlot.Layout : FoldartalSlot.Effect;

        List<SamiFoldartalDefinition> pool = SamiDlcCatalog.Foldartals.Where(f => f.Slot == preferredSlot).ToList();
        var rng = new Random(seed);
        string picked = pool[rng.Next(pool.Count)].Id;
        sami.OwnedFoldartals.Add(picked);
        return picked;
    }

    /// <summary>
    /// 執行密文板宣告（1 布局 ＋ 1 本因），回傳需由 UI／宿主套用的即時資源變化與坍縮過渡結果。
    /// </summary>
    public static SamiFoldartalDeclareResult DeclareFoldartal(
        SamiRunState sami,
        string layoutId,
        string effectId,
        int seed)
    {
        if (!sami.Enabled ||
            !SamiDlcCatalog.TryGetFoldartal(layoutId, out SamiFoldartalDefinition layout) ||
            !SamiDlcCatalog.TryGetFoldartal(effectId, out SamiFoldartalDefinition effect) ||
            layout.Slot != FoldartalSlot.Layout ||
            effect.Slot != FoldartalSlot.Effect)
        {
            return new SamiFoldartalDeclareResult(false, false, "無效的密文板組合", 0, 0m, 0, 0, 0, null);
        }

        int lIdx = sami.OwnedFoldartals.IndexOf(layoutId);
        int eIdx = sami.OwnedFoldartals.IndexOf(effectId);
        if (lIdx < 0 || eIdx < 0)
        {
            return new SamiFoldartalDeclareResult(false, false, "密文板數量不足", 0, 0m, 0, 0, 0, null);
        }

        // 先移除索引較大者避免位移
        if (lIdx > eIdx)
        {
            sami.OwnedFoldartals.RemoveAt(lIdx);
            sami.OwnedFoldartals.RemoveAt(eIdx);
        }
        else
        {
            sami.OwnedFoldartals.RemoveAt(eIdx);
            sami.OwnedFoldartals.RemoveAt(lIdx);
        }

        bool synergy = layout.Color == FoldartalColor.Wild || layout.Color == effect.Color;
        int charges = layoutId == "totem_r_l6" ? 2 : 1;
        decimal resourceMult = layoutId == "totem_g_l6" ? 1.5m : 1.0m;

        int gold = 0;
        decimal healFrac = 0m;
        int maxHpBonus = 0;
        int collapseDelta = 0;
        int clearDominion = layoutId == "totem_b_l4" ? 2 : 0;

        string key = synergy ? $"{effectId}_syn" : effectId;
        string summary;

        switch (effectId)
        {
            case "totem_r_e1": // 歌唱
                sami.ActiveFoldartalBuffCharges[key] = sami.ActiveFoldartalBuffCharges.GetValueOrDefault(key) + charges;
                summary = synergy
                    ? $"【柯瓦狄協語】接下來 {charges} 場戰鬥全隊攻擊 +25% 且首回合 +1 能量！"
                    : $"接下來 {charges} 場戰鬥全隊攻擊 +25%！";
                break;

            case "totem_r_e2": // 沉默
                sami.ActiveFoldartalBuffCharges[key] = sami.ActiveFoldartalBuffCharges.GetValueOrDefault(key) + charges;
                summary = synergy
                    ? $"【柯瓦狄協語】接下來 {charges} 場戰鬥全隊格擋 +30%、開戰 +15 甲與 +2 人工製品！"
                    : $"接下來 {charges} 場戰鬥全隊格擋 +30% 且開戰 +15 護甲！";
                break;

            case "totem_g_e1": // 喜悅
                gold = (int)Math.Round((synergy ? 70 : 45) * resourceMult, MidpointRounding.AwayFromZero);
                summary = synergy
                    ? $"【柯瓦狄協語】全體玩家立即獲得 +{gold} 金幣！"
                    : $"全體玩家立即獲得 +{gold} 金幣！";
                break;

            case "totem_g_e5": // 憧憬
                sami.ActiveFoldartalBuffCharges[key] = sami.ActiveFoldartalBuffCharges.GetValueOrDefault(key) + charges;
                gold = synergy ? (int)Math.Round(25 * resourceMult, MidpointRounding.AwayFromZero) : 0;
                summary = synergy
                    ? $"【柯瓦狄協語】接下來 {charges} 場戰鬥戰勝金幣翻倍，並立即贈送 +{gold} 金幣！"
                    : $"接下來 {charges} 場戰鬥戰勝金幣翻倍！";
                break;

            case "totem_b_e1": // 巡視
                collapseDelta = synergy ? -5 : -3;
                clearDominion += synergy ? 4 : 2;
                summary = synergy
                    ? $"【柯瓦狄協語】坍縮值 {collapseDelta}，並淨化 {clearDominion} 處地圖國度！"
                    : $"坍縮值 {collapseDelta}，並淨化 {clearDominion} 處地圖國度！";
                break;

            case "totem_b_e3": // 捕獵
                sami.ActiveFoldartalBuffCharges[key] = sami.ActiveFoldartalBuffCharges.GetValueOrDefault(key) + charges;
                summary = synergy
                    ? $"【柯瓦狄協語】接下來 {charges} 場高危捕獵：戰勝獲得 +45 金、+1 藏品進度與回復 15% 生命！"
                    : $"接下來 {charges} 場高危捕獵：戰勝獲得 +45 金與額外 +1 藏品進度！";
                break;

            case "totem_b_e7": // 歇息
                healFrac = 0.20m * resourceMult;
                collapseDelta = synergy ? -3 : -2;
                maxHpBonus = synergy ? 4 : 0;
                summary = synergy
                    ? $"【柯瓦狄協語】全隊回復 {(int)(healFrac * 100)}%、最大生命 +{maxHpBonus}，坍縮值 {collapseDelta}！"
                    : $"全隊回復 {(int)(healFrac * 100)}%，坍縮值 {collapseDelta}！";
                break;

            default:
                summary = "密文宣告已生效！";
                break;
        }

        int actualCleared = 0;
        while (actualCleared < clearDominion && sami.DominionMapCoords.Count > 0)
        {
            sami.DominionMapCoords.RemoveAt(0);
            actualCleared++;
        }

        SamiCollapseTransition? transition = collapseDelta != 0
            ? AdjustCollapse(sami, collapseDelta, seed)
            : null;

        return new SamiFoldartalDeclareResult(
            true,
            synergy,
            $"【{layout.Name} · {effect.Name}】{summary}",
            gold,
            healFrac,
            maxHpBonus,
            collapseDelta,
            actualCleared,
            transition);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> SynKeyCache = new(StringComparer.Ordinal);

    public static bool HasActiveFoldartalEffect(SamiRunState sami, string baseEffectId, out bool hasSynergy)
    {
        if (sami?.ActiveFoldartalBuffCharges == null || sami.ActiveFoldartalBuffCharges.Count == 0)
        {
            hasSynergy = false;
            return false;
        }

        string synKey = SynKeyCache.GetOrAdd(baseEffectId, static id => id + "_syn");
        hasSynergy = sami.ActiveFoldartalBuffCharges.TryGetValue(synKey, out int synC) && synC > 0;
        bool hasNormal = sami.ActiveFoldartalBuffCharges.TryGetValue(baseEffectId, out int normC) && normC > 0;
        return hasSynergy || hasNormal;
    }

    public static void ConsumeBattleFoldartalCharges(SamiRunState sami)
    {
        List<string> keys = sami.ActiveFoldartalBuffCharges.Keys.ToList();
        foreach (string k in keys)
        {
            int next = sami.ActiveFoldartalBuffCharges[k] - 1;
            if (next <= 0) sami.ActiveFoldartalBuffCharges.Remove(k);
            else sami.ActiveFoldartalBuffCharges[k] = next;
        }
    }

    // === 🗺️ 地圖路徑直接宣告密文板（仿原版 IS#4 選取前方節點烙印！）===
    public static bool IsLayoutTargetEligible(string layoutId, MapPoint point)
    {
        if (point == null) return false;
        bool isCombat = point.PointType is MapPointType.Monster or MapPointType.Elite or MapPointType.Boss;
        return layoutId switch
        {
            "totem_r_l2" or "totem_r_l6" => isCombat,
            "totem_g_l2" or "totem_g_l6" => !isCombat,
            _ => true // 源石 / 灌木 / 到來 皆可指定任意前方節點
        };
    }

    public static List<MapCoord> ResolveLayoutTargets(ActMap map, string layoutId, MapCoord pickedCoord, int currentRow, int seed)
    {
        var targets = new List<MapCoord> { pickedCoord };
        if (map == null) return targets;

        var rng = new Random(seed);
        if (layoutId == "totem_b_l4") // 灌木：同列整排所有未走節點！
        {
            foreach (MapPoint p in map.GetAllMapPoints())
            {
                if (p != null && p.coord.row == pickedCoord.row && p.coord.row > currentRow && !targets.Contains(p.coord))
                {
                    targets.Add(p.coord);
                }
            }
        }
        else if (layoutId is "totem_r_l6" or "totem_g_l6") // 英雄 / 大地：額外再隨機附著 1 處同類前方節點！
        {
            List<MapPoint> extras = map.GetAllMapPoints()
                .Where(p => p != null && p.coord.row > currentRow && !p.coord.Equals(pickedCoord) && IsLayoutTargetEligible(layoutId, p))
                .OrderBy(p => p.coord.row).ThenBy(p => p.coord.col)
                .ToList();
            if (extras.Count > 0)
            {
                targets.Add(extras[rng.Next(extras.Count)].coord);
            }
        }

        return targets;
    }

    /// <summary>
    /// 直接在地圖路徑指定節點（與布局附帶節點）烙印密文板宣告！
    /// 經過該節點時自動觸發對應密文增益、賞金、治療或坍縮淨化。
    /// </summary>
    public static SamiFoldartalDeclareResult DeclareFoldartalOnMap(
        SamiRunState sami,
        ActMap? map,
        string layoutId,
        string effectId,
        MapCoord pickedCoord,
        int currentRow,
        int seed)
    {
        if (!sami.Enabled ||
            !SamiDlcCatalog.TryGetFoldartal(layoutId, out SamiFoldartalDefinition layout) ||
            !SamiDlcCatalog.TryGetFoldartal(effectId, out SamiFoldartalDefinition effect) ||
            layout.Slot != FoldartalSlot.Layout ||
            effect.Slot != FoldartalSlot.Effect)
        {
            return new SamiFoldartalDeclareResult(false, false, "無效的密文板組合", 0, 0m, 0, 0, 0, null);
        }

        int lIdx = sami.OwnedFoldartals.IndexOf(layoutId);
        int eIdx = sami.OwnedFoldartals.IndexOf(effectId);
        if (lIdx < 0 || eIdx < 0)
        {
            return new SamiFoldartalDeclareResult(false, false, "密文板數量不足", 0, 0m, 0, 0, 0, null);
        }

        if (lIdx > eIdx)
        {
            sami.OwnedFoldartals.RemoveAt(lIdx);
            sami.OwnedFoldartals.RemoveAt(eIdx);
        }
        else
        {
            sami.OwnedFoldartals.RemoveAt(eIdx);
            sami.OwnedFoldartals.RemoveAt(lIdx);
        }

        bool synergy = layout.Color == FoldartalColor.Wild || layout.Color == effect.Color;
        List<MapCoord> coords = map != null
            ? ResolveLayoutTargets(map, layoutId, pickedCoord, currentRow, seed)
            : [pickedCoord];

        string stampKey = synergy ? $"{effectId}_syn" : effectId;
        if (layoutId == "totem_g_l6") stampKey += "_boost";

        int clearedDom = 0;
        foreach (MapCoord c in coords)
        {
            string k = $"{c.col},{c.row}";
            if (!sami.DeclaredMapNodes.TryGetValue(k, out List<string>? list))
            {
                list = [];
                sami.DeclaredMapNodes[k] = list;
            }
            list.Add(stampKey);

            // 灌木或巡視烙印於國度節點時，直接當場淨化該節點的國度污染！
            if ((layoutId == "totem_b_l4" || effectId == "totem_b_e1") && sami.DominionMapCoords.Remove(k))
            {
                clearedDom++;
            }
        }

        string synPrefix = synergy ? "★ 柯瓦狄協語 · " : "";
        string domNote = clearedDom > 0 ? $"（已淨化 {clearedDom} 處國度）" : "";
        return new SamiFoldartalDeclareResult(
            true,
            synergy,
            $"{synPrefix}已於地圖路徑烙印 {coords.Count} 處節點【{layout.Name} · {effect.Name}】{domNote}！經過該節點時自動觸發。",
            0, 0m, 0, 0, clearedDom, null);
    }

    /// <summary>
    /// 隊伍踏上指定地圖節點時取出並消耗所有已烙印的密文板效果鍵。
    /// </summary>
    public static List<string> ConsumeDeclaredNodeEffects(SamiRunState sami, MapCoord coord)
    {
        string k = $"{coord.col},{coord.row}";
        if (sami.DeclaredMapNodes.TryGetValue(k, out List<string>? list))
        {
            sami.DeclaredMapNodes.Remove(k);
            return [.. list];
        }

        return [];
    }
}
