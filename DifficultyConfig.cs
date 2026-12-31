using System.Globalization;
using System.Text.Json.Serialization;

namespace ActDifficultyScaler;

/// <summary>
/// 單局動態難度設定（會透過 RitsuLib 隨單局存檔保存，並在多人大廳自動由房主同步給隊友）。
/// 百分比以萬分比（bp，100 bp = 1%）儲存，避免浮點數誤差並方便未來擴充難度預設檔（Preset）。
/// </summary>
public sealed class DifficultyRunConfig
{
    public const int BpPerPercent = 100;
    public const int BaseMultiplierBp = 10000; // 100.0%

    public const int MinBonusBp = 0;           // +0.0%
    public const int MaxBonusBp = 100000;      // +1000.0%
    public const int AbyssMinBonusBp = 2000;   // 絕境協議強制最低基礎增幅：+20.0%（第 2 幕 120% / 第 3 幕 150%）

    public const int MinAttackCapBp = 10000;   // 100.0%（0 代表不設上限）
    public const int MaxAttackCapBp = 1000000; // 10000.0%

    public const int MaxSingleHitDamageCap = 999999;
    public const int DefaultContractIntervalFloors = 8;
    public const int MaxContractIntervalFloors = 50;

    public int SchemaVersion { get; set; } = 2;

    /// <summary>
    /// 預留欄位：目前為 "custom"，後續整合三個難度預設檔時可直接擴充。
    /// </summary>
    public string PresetId { get; set; } = "custom";

    /// <summary>敵方血量初始增幅（bp，例如 3000 = +30%）。</summary>
    public int HpBonusBp { get; set; }

    /// <summary>敵方攻擊初始增幅（bp，例如 2000 = +20%）。</summary>
    public int AttackBonusBp { get; set; }

    /// <summary>敵方格擋初始增幅（bp，例如 2000 = +20%）。</summary>
    public int BlockBonusBp { get; set; }

    /// <summary>
    /// 敵方攻擊總倍率上限（bp，例如 16000 = 160% 封頂；0 代表不設上限）。
    /// </summary>
    public int AttackMaxMultiplierBp { get; set; }

    /// <summary>
    /// 第 2 幕起敵方單下攻擊傷害上限（點數；0 代表不設上限）。
    /// </summary>
    public int AttackMaxSingleHitDamage { get; set; }

    /// <summary>
    /// 危機合約觸發間隔樓層（預設 8 層；設為 0 代表本局關閉危機合約）。
    /// </summary>
    public int ContractIntervalFloors { get; set; } = DefaultContractIntervalFloors;

    /// <summary>
    /// 已啟用的 0 分正面「支援合約（協同戰術）」ID 清單（啟用任一項時本局總分記為 0）。
    /// </summary>
    public List<string> EnabledSupportIds { get; set; } = [];

    /// <summary>開局後鎖定，避免中途意外修改。</summary>
    public bool Locked { get; set; }

    /// <summary>
    /// 絕境協議（A10+ 終極試煉模式）：
    /// 1. 強制鎖定進階 10（A10）並禁用 0 分支援合約；
    /// 2. 取消所有一般詞條的雙面刃正收益（保留終極協議簽署補償與集成戰略藏品）；
    /// 3. 第 3 幕雙重 Boss 擊破後，透過轉盤隨機強制追加 1 個未簽終極協議（可突破上限 2）與第 3 隻隨機 Boss，
    ///    開戰前提供全體回復 50% 最大生命＋額外 1 次收藏品三選一！
    /// </summary>
    public bool AbyssModeEnabled { get; set; }

    /// <summary>
    /// 已啟用的可選主題 DLC 擴充包 ID 清單（例如 "sami_is4" = 探索者的銀凇止境）。
    /// </summary>
    public List<string> EnabledDlcIds { get; set; } = [];

    [JsonIgnore]
    public bool SamiDlcEnabled =>
        EnabledDlcIds != null && EnabledDlcIds.Contains(SamiDlcCatalog.SamiDlcId, StringComparer.Ordinal);

    [JsonIgnore]
    public bool HasAnySupportContract => !AbyssModeEnabled && EnabledSupportIds is { Count: > 0 };

    [JsonIgnore]
    public bool HasAnyActiveRule =>
        AbyssModeEnabled ||
        SamiDlcEnabled ||
        HpBonusBp > 0 ||
        AttackBonusBp > 0 ||
        BlockBonusBp > 0 ||
        AttackMaxSingleHitDamage > 0 ||
        ContractIntervalFloors > 0 ||
        HasAnySupportContract;

    public bool HasSupport(string supportId) =>
        EnabledSupportIds != null && EnabledSupportIds.Contains(supportId, StringComparer.Ordinal);

    public void Normalize()
    {
        if (SchemaVersion <= 0)
        {
            SchemaVersion = 2;
        }

        if (string.IsNullOrWhiteSpace(PresetId))
        {
            PresetId = "custom";
        }

        HpBonusBp = ClampBonusBp(HpBonusBp);
        AttackBonusBp = ClampBonusBp(AttackBonusBp);
        BlockBonusBp = ClampBonusBp(BlockBonusBp);
        if (AbyssModeEnabled)
        {
            HpBonusBp = Math.Max(AbyssMinBonusBp, HpBonusBp);
            AttackBonusBp = Math.Max(AbyssMinBonusBp, AttackBonusBp);
            BlockBonusBp = Math.Max(AbyssMinBonusBp, BlockBonusBp);
        }
        AttackMaxMultiplierBp = ClampAttackCapBp(AttackMaxMultiplierBp);
        AttackMaxSingleHitDamage = ClampSingleHitCap(AttackMaxSingleHitDamage);
        ContractIntervalFloors = ClampContractInterval(ContractIntervalFloors);

        EnabledSupportIds = AbyssModeEnabled
            ? []
            : (EnabledSupportIds ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id) && SupportContractCatalog.TryGet(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();

        EnabledDlcIds = (EnabledDlcIds ?? [])
            .Where(id => string.Equals(id, SamiDlcCatalog.SamiDlcId, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (AbyssModeEnabled && ContractIntervalFloors <= 0)
        {
            ContractIntervalFloors = DefaultContractIntervalFloors;
        }
    }

    public DifficultyRunConfig Clone()
    {
        return new DifficultyRunConfig
        {
            SchemaVersion = SchemaVersion,
            PresetId = PresetId,
            HpBonusBp = HpBonusBp,
            AttackBonusBp = AttackBonusBp,
            BlockBonusBp = BlockBonusBp,
            AttackMaxMultiplierBp = AttackMaxMultiplierBp,
            AttackMaxSingleHitDamage = AttackMaxSingleHitDamage,
            ContractIntervalFloors = ContractIntervalFloors,
            EnabledSupportIds = [.. EnabledSupportIds],
            EnabledDlcIds = [.. EnabledDlcIds],
            Locked = Locked,
            AbyssModeEnabled = AbyssModeEnabled
        };
    }

    public decimal GetHpMultiplier(int actIndex, decimal extraContractBonus = 0m) =>
        DifficultyMath.CalculateActMultiplier(actIndex, HpBonusBp, maxMultiplierBp: 0, extraContractBonus);

    public decimal GetBlockMultiplier(int actIndex) =>
        DifficultyMath.CalculateActMultiplier(actIndex, BlockBonusBp, maxMultiplierBp: 0);

    public decimal GetAttackMultiplier(int actIndex, decimal extraContractBonus = 0m) =>
        DifficultyMath.CalculateActMultiplier(actIndex, AttackBonusBp, AttackMaxMultiplierBp, extraContractBonus);

    public bool IsAttackMultiplierCapped(int actIndex, decimal extraContractBonus = 0m) =>
        DifficultyMath.IsMultiplierCapped(actIndex, AttackBonusBp, AttackMaxMultiplierBp, extraContractBonus);

    public static int ClampBonusBp(int bp) => Math.Clamp(bp, MinBonusBp, MaxBonusBp);

    public static int ClampAttackCapBp(int bp) =>
        bp <= 0 ? 0 : Math.Clamp(bp, MinAttackCapBp, MaxAttackCapBp);

    public static int ClampSingleHitCap(int damage) =>
        damage <= 0 ? 0 : Math.Clamp(damage, 1, MaxSingleHitDamageCap);

    public static int ClampContractInterval(int floors) =>
        floors <= 0 ? 0 : Math.Clamp(floors, 1, MaxContractIntervalFloors);

    public static int PercentToBp(decimal percent) =>
        (int)Math.Round(percent * BpPerPercent, 0, MidpointRounding.AwayFromZero);

    public static string FormatPercentNumber(int bp)
    {
        decimal percent = bp / (decimal)BpPerPercent;
        return percent == decimal.Truncate(percent)
            ? ((int)percent).ToString(CultureInfo.InvariantCulture)
            : percent.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public static string FormatMultiplierPercent(decimal multiplier)
    {
        decimal percent = multiplier * 100m;
        return percent == decimal.Truncate(percent)
            ? $"{(int)percent}%"
            : $"{percent.ToString("0.#", CultureInfo.InvariantCulture)}%";
    }
}

/// <summary>
/// 玩家上次在角色選擇介面輸入的預設設定（全域保存）。
/// </summary>
public sealed class DifficultyDefaults
{
    public int HpBonusBp { get; set; }
    public int AttackBonusBp { get; set; }
    public int BlockBonusBp { get; set; }
    public int AttackMaxMultiplierBp { get; set; }
    public int AttackMaxSingleHitDamage { get; set; }
    public int ContractIntervalFloors { get; set; } = DifficultyRunConfig.DefaultContractIntervalFloors;
    public List<string> EnabledSupportIds { get; set; } = [];
    public List<string> EnabledDlcIds { get; set; } = [];
    public bool AbyssModeEnabled { get; set; }
    /// <summary>局內戰術 HUD 貼邊方向（true = 右側貼邊，false = 左側貼邊）。</summary>
    public bool HudDockRight { get; set; } = true;
    /// <summary>局內戰術 HUD 三段式展開狀態（0 = 側邊極簡耳標，1 = 精簡摘要抽屜，2 = 完整戰術面板）。</summary>
    public int HudExpandStage { get; set; } = 1;

    public void Normalize()
    {
        HpBonusBp = DifficultyRunConfig.ClampBonusBp(HpBonusBp);
        AttackBonusBp = DifficultyRunConfig.ClampBonusBp(AttackBonusBp);
        BlockBonusBp = DifficultyRunConfig.ClampBonusBp(BlockBonusBp);
        if (AbyssModeEnabled)
        {
            HpBonusBp = Math.Max(DifficultyRunConfig.AbyssMinBonusBp, HpBonusBp);
            AttackBonusBp = Math.Max(DifficultyRunConfig.AbyssMinBonusBp, AttackBonusBp);
            BlockBonusBp = Math.Max(DifficultyRunConfig.AbyssMinBonusBp, BlockBonusBp);
        }
        HudExpandStage = Math.Clamp(HudExpandStage, 0, 2);
        AttackMaxMultiplierBp = DifficultyRunConfig.ClampAttackCapBp(AttackMaxMultiplierBp);
        AttackMaxSingleHitDamage = DifficultyRunConfig.ClampSingleHitCap(AttackMaxSingleHitDamage);
        ContractIntervalFloors = DifficultyRunConfig.ClampContractInterval(ContractIntervalFloors);
        EnabledSupportIds = AbyssModeEnabled
            ? []
            : (EnabledSupportIds ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id) && SupportContractCatalog.TryGet(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        EnabledDlcIds = (EnabledDlcIds ?? [])
            .Where(id => string.Equals(id, SamiDlcCatalog.SamiDlcId, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (AbyssModeEnabled && ContractIntervalFloors <= 0)
        {
            ContractIntervalFloors = DifficultyRunConfig.DefaultContractIntervalFloors;
        }
    }

    public DifficultyRunConfig ToRunConfig()
    {
        Normalize();
        return new DifficultyRunConfig
        {
            SchemaVersion = 2,
            PresetId = AbyssModeEnabled ? "abyss_a10" : "custom",
            HpBonusBp = HpBonusBp,
            AttackBonusBp = AttackBonusBp,
            BlockBonusBp = BlockBonusBp,
            AttackMaxMultiplierBp = AttackMaxMultiplierBp,
            AttackMaxSingleHitDamage = AttackMaxSingleHitDamage,
            ContractIntervalFloors = ContractIntervalFloors,
            EnabledSupportIds = [.. EnabledSupportIds],
            EnabledDlcIds = [.. EnabledDlcIds],
            Locked = false,
            AbyssModeEnabled = AbyssModeEnabled
        };
    }

    public void CopyFrom(DifficultyRunConfig config)
    {
        HpBonusBp = DifficultyRunConfig.ClampBonusBp(config.HpBonusBp);
        AttackBonusBp = DifficultyRunConfig.ClampBonusBp(config.AttackBonusBp);
        BlockBonusBp = DifficultyRunConfig.ClampBonusBp(config.BlockBonusBp);
        AttackMaxMultiplierBp = DifficultyRunConfig.ClampAttackCapBp(config.AttackMaxMultiplierBp);
        AttackMaxSingleHitDamage = DifficultyRunConfig.ClampSingleHitCap(config.AttackMaxSingleHitDamage);
        ContractIntervalFloors = DifficultyRunConfig.ClampContractInterval(config.ContractIntervalFloors);
        AbyssModeEnabled = config.AbyssModeEnabled;
        EnabledSupportIds = AbyssModeEnabled
            ? []
            : (config.EnabledSupportIds ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id) && SupportContractCatalog.TryGet(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        EnabledDlcIds = (config.EnabledDlcIds ?? [])
            .Where(id => string.Equals(id, SamiDlcCatalog.SamiDlcId, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>
/// 章節動態縮放與四捨五入計算工具。
/// 公式：
/// - 第 1 幕 (actIndex = 0)：100%（不加成）
/// - 第 2 幕 (actIndex = 1)：100% + 1.0 * X%
/// - 第 3 幕 (actIndex = 2)：100% + 1.0 * X% + 1.5 * X% = 100% + 2.5 * X%
/// - 第 N 幕 (actIndex >= 1)：100% + (1 + 1.5 * (actIndex - 1)) * X%
/// 危機合約的額外敵方血量／攻擊加成於所有幕數皆會生效（但攻擊仍受倍率上限保護）。
/// </summary>
public static class DifficultyMath
{
    public const decimal ExtraActStepFactor = 1.5m;

    public static decimal GetActBonusWeight(int actIndex)
    {
        if (actIndex <= 0)
        {
            return 0m;
        }

        return 1m + ExtraActStepFactor * (actIndex - 1);
    }

    public static decimal CalculateRawActMultiplier(int actIndex, int bonusBp, decimal extraContractBonus = 0m)
    {
        decimal actBonus = (actIndex > 0 && bonusBp > 0)
            ? (bonusBp / (decimal)DifficultyRunConfig.BaseMultiplierBp) * GetActBonusWeight(actIndex)
            : 0m;

        return Math.Max(0.1m, 1m + actBonus + Math.Max(0m, extraContractBonus));
    }

    public static decimal CalculateActMultiplier(
        int actIndex,
        int bonusBp,
        int maxMultiplierBp,
        decimal extraContractBonus = 0m)
    {
        decimal raw = CalculateRawActMultiplier(actIndex, bonusBp, extraContractBonus);
        if (maxMultiplierBp <= 0 || raw <= 1m)
        {
            return raw;
        }

        decimal cap = maxMultiplierBp / (decimal)DifficultyRunConfig.BaseMultiplierBp;
        return Math.Min(raw, cap);
    }

    public static bool IsMultiplierCapped(
        int actIndex,
        int bonusBp,
        int maxMultiplierBp,
        decimal extraContractBonus = 0m)
    {
        if (maxMultiplierBp <= 0)
        {
            return false;
        }

        decimal raw = CalculateRawActMultiplier(actIndex, bonusBp, extraContractBonus);
        if (raw <= 1m)
        {
            return false;
        }

        decimal cap = maxMultiplierBp / (decimal)DifficultyRunConfig.BaseMultiplierBp;
        return raw > cap;
    }

    public static decimal RoundAwayFromZero(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// 套用抽牌減少懲罰並保留下限保底：若原抽牌數本身已低於或等於保底值，維持原值絕不反向加抽。
    /// </summary>
    public static decimal ApplyDrawPenaltyWithFloor(decimal currentDraw, int penalty, decimal floor)
    {
        if (penalty <= 0 || currentDraw <= floor)
        {
            return currentDraw;
        }

        return Math.Max(floor, currentDraw - penalty);
    }

    /// <summary>
    /// 敵方每回合護甲逐回合衰減倍率：第 1 次生效（activeTurnIndex = 0）為 100%，
    /// 之後每回合衰減 20%，最低維持 20%（100% → 80% → 60% → 40% → 20%）。
    /// </summary>
    public static decimal GetTurnBlockDecayMultiplier(int activeTurnIndex)
    {
        int steps = Math.Max(0, activeTurnIndex);
        decimal mult = 1.0m - (steps * 0.20m);
        return Math.Max(0.20m, mult);
    }

    public static int ScaleHpRound(int baseMaxHp, decimal multiplier)
    {
        if (baseMaxHp <= 0 || multiplier == 1m)
        {
            return Math.Max(0, baseMaxHp);
        }

        decimal scaled = RoundAwayFromZero(baseMaxHp * multiplier);
        return Math.Clamp((int)scaled, 1, 999999999);
    }
}
