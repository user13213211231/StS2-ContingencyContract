using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace ActDifficultyScaler;

public enum ContractCategory
{
    Apex,
    EnemyBuff,
    PlayerLimit,
    Economy,
    SpecialRule,
    Multiplayer
}

/// <summary>
/// 0 分正面「支援合約（協同戰術）」定義：仿明日方舟藍色支援指標，開局前於角色選擇面板勾選。
/// 啟用任一支援合約時，本局危機合約最終得分與評級固定計為 0 分（支援模式）。
/// </summary>
public sealed record SupportContractDefinition(
    string Id,
    string ShortLabel,
    string Name,
    string Description);

public static class SupportContractCatalog
{
    public const string PrepId = "support_prep";
    public const string OrdnanceId = "support_ordnance";
    public const string AssaultId = "support_assault";
    public const string TacticsId = "support_tactics";
    public const string RedeployId = "support_redeploy";
    public const string FundingId = "support_funding";

    public static readonly IReadOnlyList<SupportContractDefinition> All =
    [
        new(
            PrepId,
            "備戰",
            "協同戰術：備戰",
            "全體玩家獲得的所有格擋 +35%，且每場戰鬥開始時立刻獲得 15 點護甲。"),
        new(
            OrdnanceId,
            "軍械",
            "協同戰術：軍械",
            "全體玩家的所有攻擊傷害 +30%（四捨五入）。"),
        new(
            AssaultId,
            "突擊",
            "協同戰術：突擊",
            "戰鬥中所有玩家每回合額外抽 2 張牌。"),
        new(
            TacticsId,
            "技巧",
            "協同戰術：技巧",
            "戰鬥中所有玩家每回合基礎能量上限 +1。"),
        new(
            RedeployId,
            "重部署",
            "協同戰術：重部署",
            "每場戰鬥第 1 回合額外抽 2 張牌，且每次洗牌時立刻回復 1 點能量。"),
        new(
            FundingId,
            "經費",
            "目標：經費充足",
            "尖滅測試支援指標：開局立刻獲得 +200 金幣，且每場戰鬥第 1 回合所有玩家額外獲得 +2 點能量。")
    ];

    private static readonly Dictionary<string, SupportContractDefinition> ById =
        All.ToDictionary(s => s.Id, StringComparer.Ordinal);

    public static bool TryGet(string id, out SupportContractDefinition def) =>
        ById.TryGetValue(id, out def!);
}

/// <summary>
/// 宣告式「開戰賦予狀態」設定：可指定任何遊戲原版 Power 或本模組自訂 Power。
/// </summary>
public sealed record ContractPowerGrant(Type PowerType, int Amount);

/// <summary>
/// 宣告式詞條效果規格：所有數值與狀態效果皆集中於此。
/// </summary>
public sealed record ContractEffectSpec
{
    public decimal EnemyHpBonus { get; init; }
    public decimal EnemyAttackBonus { get; init; }
    public int EnemyStartBlock { get; init; }
    public int EnemyEndTurnBlock { get; init; }

    public IReadOnlyList<ContractPowerGrant> EnemyStartPowers { get; init; } = [];
    public IReadOnlyList<ContractPowerGrant> PlayerStartPowers { get; init; } = [];

    public int EnemyEnrageStartRound { get; init; }
    public int EnemyEnrageStrength { get; init; }
    public int EnemyEnrageBlock { get; init; }

    public int FirstTurnDrawPenalty { get; init; }
    public int EveryTurnDrawPenalty { get; init; }
    public int FirstTurnEnergyPenalty { get; init; }
    public int FourthTurnEnergyPenalty { get; init; }

    public decimal PlayerAttackMultiplier { get; init; } = 1m;
    public decimal HealMultiplier { get; init; } = 1m;
    public decimal PlayerBlockMultiplier { get; init; } = 1m;
    public decimal ShopPriceMultiplier { get; init; } = 1m;
    public decimal GoldMultiplier { get; init; } = 1m;

    /// <summary>源石環境：侵蝕 — 戰鬥中暫時降低玩家最大生命上限比例（戰後恢復）。</summary>
    public decimal CombatMaxHpReductionFraction { get; init; }

    /// <summary>源石環境：神經損傷 — 疊滿 3 次破甲命中時引爆的傷害與虛弱層數。</summary>
    public int NervousImpairmentBurstDamage { get; init; }
    public int NervousImpairmentBurstWeak { get; init; }

    /// <summary>目標：戰略調度 — 每回合最多可打出的能力牌／技能牌數量（0 = 不限）。</summary>
    public int MaxPowerCardsPerTurn { get; init; }
    public int MaxSkillCardsPerTurn { get; init; }

    /// <summary>目標：效率低下 — 每次洗牌時往棄牌堆加入 N 張【暈眩（Dazed）】。</summary>
    public int ShuffleDazedCount { get; init; }

    /// <summary>環境：低能見度 — 隱藏所有敵人的行動意圖（顯示為 ?）。</summary>
    public bool HideEnemyIntents { get; init; }

    /// <summary>環境：險峻地勢 — 每回合隨機塞入 N 張保留且不可打出的【險峻地塊】，位於手牌最左或最右時自動消耗。</summary>
    public int RuggedTerrainPerTurn { get; init; }
    public int RuggedTerrainExtraCycleBonus { get; init; }

    /// <summary>目標：傳令兵指令 — 多怪戰隨機 1 隻敵人開全場光環，擊殺後令其餘敵人虛弱。</summary>
    public int HeraldAuraPercent { get; init; }

    /// <summary>目標：技術革新 — 指定 1 隻修復工程師每回合幫隊友回血補甲，擊殺後全隊奪取維修物資。</summary>
    public int RhineEngineerHealPercent { get; init; }

    /// <summary>目標：絕密作戰 — 卡牌獲得格擋固定 -N；但單卡原始格擋 ≥12（大盾）反而獲得 +N 重甲獎勵。</summary>
    public int TopSecretFlatBlockPenalty { get; init; }

    /// <summary>目標：營養工作餐 — 提高敵方血量，但戰勝後給予全體玩家額外回血與金幣。</summary>
    public int NutritiousVictoryHeal { get; init; }
    public int NutritiousVictoryGold { get; init; }

    public int LastLinePenaltyStrength { get; init; }
    public int LastLinePenaltyBlock { get; init; }
    public int RewardCardReduction { get; init; }

    // === 多人模式專屬機制 ===
    public bool EnableFocusHunt { get; init; }
    public decimal FocusHuntDamageMultiplier { get; init; } = 1m;
    public int FocusHuntDeathEnemyStrength { get; init; }
    public int FocusHuntDeathEnemyBlock { get; init; }

    public decimal TeammateDeathEnemyHealFraction { get; init; }
    public int TeammateDeathEnemyStrength { get; init; }
}

public sealed record ContractDefinition(
    string Id,
    string FamilyId,
    string Name,
    string Description,
    ContractCategory Category,
    int RiskLevel,
    int ScorePoints,
    ContractEffectSpec Effects,
    ContractSignupReward? SignupReward = null)
{
    public string CategoryLabel => Category switch
    {
        ContractCategory.Apex => "終極協議",
        ContractCategory.EnemyBuff => "敵方強化",
        ContractCategory.PlayerLimit => "玩家限制",
        ContractCategory.Economy => "經濟緊縮",
        ContractCategory.SpecialRule => "特殊規則",
        ContractCategory.Multiplayer => "多人專屬",
        _ => "其他"
    };

    public string TierRoman => RiskLevel switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        _ => RiskLevel.ToString()
    };
}

public sealed record ContractFamily(
    string FamilyId,
    string Name,
    string Summary,
    ContractCategory Category,
    IReadOnlyList<ContractDefinition> Tiers,
    string? PreviewIconFile = null,
    bool MultiplayerOnly = false,
    bool IsApex = false)
{
    public string CategoryLabel => Category switch
    {
        ContractCategory.Apex => "終極協議",
        ContractCategory.EnemyBuff => "敵方強化",
        ContractCategory.PlayerLimit => "玩家限制",
        ContractCategory.Economy => "經濟緊縮",
        ContractCategory.SpecialRule => "特殊規則",
        ContractCategory.Multiplayer => "多人專屬",
        _ => "其他"
    };
}

/// <summary>
/// ============================================================================
/// 危機合約：尖塔行動 — 詞條家族目錄（v0.9.0 · 可破解機制導向＆全體平衡下調）
/// • 移除最傷牌組運轉的加費詞條（阻抑／重負／應急合約）
/// • 新增 5 種可透過操作破解的敵方戰術機制（破桎蓄盾、編隊協同、陣地推進、神經損傷條、偏折力場）
/// • 整體數值溫和下調約 25%~30%，兼具策略深度與破局空間
/// ============================================================================
/// </summary>
public static class ContractCatalog
{
    public static readonly IReadOnlyList<ContractFamily> Families =
    [
        // === 0. 終極協議（唯一 Lv.3 · 高危 · 附簽署獎勵 · 每局最多簽署 2 個） ===
        BuildFamily("apex_fire_and_steel", "復仇：火與鋼", "CC#12 起源行動：紅刀半血狂暴減傷與致命傷【重生無敵】", ContractCategory.Apex,
        [
            Tier("apex_fire_and_steel_3", "apex_fire_and_steel", "復仇：火與鋼",
                "全體敵人最大生命 +20%、開場獲得 1 層人工製品與【復仇：火與鋼】：半血以下立刻 +5 力量、回復 12% 最大生命並獲 35% 攻擊減傷；首次受到致命傷害時鎖血 1 點並觸發【重生無敵】（至玩家下回合開始免疫所有攻擊傷害）。",
                ContractCategory.Apex, 3, 940,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyStartPowers =
                    [
                        new(typeof(ArtifactPower), 1),
                        new(typeof(FireAndSteelPower), 35)
                    ]
                },
                new ContractSignupReward { Gold = 150, HealPercent = 0.25m })
        ], PreviewIconFile: "power_fire_steel.png", IsApex: true),

        BuildFamily("apex_zizai", "自在：破桎而出", "CC#7 松煙行動：奇數回合蓄盾強化，當回合破盾可打斷並附加易傷", ContractCategory.Apex,
        [
            Tier("apex_zizai_3", "apex_zizai", "自在：破桎而出",
                "全體敵人最大生命 +25%、開場獲得【破桎蓄盾】：每逢奇數回合開局獲得 14 × 玩家人數 點護甲（每週期衰減 20%，最低 20%）。若該回合成功擊破護甲，立刻打斷強化並令其獲得 2 層易傷；未破盾則敵方回合 +3 力量。",
                ContractCategory.Apex, 3, 900,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyStartPowers = [new(typeof(ZizaiShieldPower), 14)]
                },
                new ContractSignupReward { RandomRelics = 1, HealPercent = 0.20m })
        ], PreviewIconFile: "power_zizai_shield.png", IsApex: true),

        BuildFamily("apex_manfred", "曼弗雷德：提卡茲新生", "CC#10 塵環行動：軍事訓練高頻閃避（用低費小牌先破閃避再爆發）", ContractCategory.Apex,
        [
            Tier("apex_manfred_3", "apex_manfred", "曼弗雷德：提卡茲新生",
                "全體敵人最大生命 +25%、開場獲得 1 層人工製品與【軍事訓練 2】：每回合前 2 次受到的攻擊傷害大幅閃避降低 60%（每回合開始自動刷新）。",
                ContractCategory.Apex, 3, 920,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyStartPowers =
                    [
                        new(typeof(ArtifactPower), 1),
                        new(typeof(MilitaryTrainingPower), 2)
                    ]
                },
                new ContractSignupReward { RandomUpgrades = 2, Gold = 100 })
        ], PreviewIconFile: "power_military_training.png", IsApex: true),

        BuildFamily("apex_faust", "浮士德：蛇眼", "CC#3 燃灰／歷史合約：每第 3 回合發動紫箭蓄力狙擊（可提前留盾應對）", ContractCategory.Apex,
        [
            Tier("apex_faust_3", "apex_faust", "浮士德：蛇眼",
                "全體敵人最大生命 +20%、攻擊傷害 +10%，且開場獲得【蛇眼狙擊】：每第 3 回合敵方發動蓄力紫箭，該回合攻擊傷害倍率額外 ×1.5（仍受單下上限保護），破甲命中時附加 1 層易傷。",
                ContractCategory.Apex, 3, 900,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyAttackBonus = 0.10m,
                    EnemyStartPowers = [new(typeof(FaustSnipePower), 3)]
                },
                new ContractSignupReward { RandomRelics = 1, HealPercent = 0.20m })
        ], PreviewIconFile: "power_faust_snipe.png", IsApex: true),

        BuildFamily("apex_sarkaz_knights", "薩卡茲騎士：個人訓練", "CC#5 光譜行動：腐敗與凋零騎士單段重擊全面強化", ContractCategory.Apex,
        [
            Tier("apex_sarkaz_knights_3", "apex_sarkaz_knights", "薩卡茲騎士：個人訓練",
                "全體敵人最大生命 +25%、攻擊傷害 +12%、開場獲得【嗜血反撲 35%】與【騎士個人訓練】：敵方單段重擊（非多段攻擊）造成的傷害額外提升 30%。",
                ContractCategory.Apex, 3, 910,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyAttackBonus = 0.12m,
                    EnemyStartPowers =
                    [
                        new(typeof(BloodthirstPower), 35),
                        new(typeof(KnightTrainingPower), 30)
                    ]
                },
                new ContractSignupReward { MaxHpBonus = 10, Gold = 140 })
        ], PreviewIconFile: "power_knight_training.png", IsApex: true),

        BuildFamily("apex_shredding_blade", "利刃：絞碎利刃", "CC#2 利刃行動：敵方進攻火力與多段連擊全面強化", ContractCategory.Apex,
        [
            Tier("apex_shredding_blade_3", "apex_shredding_blade", "利刃：絞碎利刃",
                "全體敵人攻擊傷害額外 +15%（仍受上限保護），且戰鬥開始時所有敵人獲得 +1 力量與 1 層【連擊過載】（多段攻擊段數 +1）。",
                ContractCategory.Apex, 3, 860,
                new()
                {
                    EnemyAttackBonus = 0.15m,
                    EnemyStartPowers =
                    [
                        new(typeof(StrengthPower), 1),
                        new(typeof(MultiHitOverloadPower), 1)
                    ]
                },
                new ContractSignupReward { RandomRelics = 1 })
        ], PreviewIconFile: "power_multi_hit.png", IsApex: true),

        BuildFamily("apex_iron_carapace", "鉛封：堅甲隨身", "CC#4 鉛封行動：首回合免傷與逐回合衰減重甲", ContractCategory.Apex,
        [
            Tier("apex_iron_carapace_3", "apex_iron_carapace", "鉛封：堅甲隨身",
                "全體敵人開場獲得【鐵壁防禦】（第 1 回合攻擊免傷 55%）、每回合結束獲得 6 × 玩家人數 點護甲（每回合衰減 20%，最低 20%），且玩家所有攻擊傷害降低 10%。",
                ContractCategory.Apex, 3, 850,
                new()
                {
                    EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 55)],
                    EnemyEndTurnBlock = 6,
                    PlayerAttackMultiplier = 0.90m
                },
                new ContractSignupReward { RandomUpgrades = 2 })
        ], PreviewIconFile: "power_iron_guard.png", IsApex: true),

        BuildFamily("apex_blood_knight", "血騎士：沸血", "卡西米爾競技場傳奇：破甲吸血與長戰狂暴", ContractCategory.Apex,
        [
            Tier("apex_blood_knight_3", "apex_blood_knight", "血騎士：沸血",
                "全體敵人開場獲得【嗜血反撲 70%】（破甲傷害回血 70%），且第 5 回合起每回合開始獲得 +2 力量與 7 × 玩家人數 點護甲（該護甲自第 5 回合起每回合衰減 20%，最低 20%）。",
                ContractCategory.Apex, 3, 890,
                new()
                {
                    EnemyStartPowers = [new(typeof(BloodthirstPower), 70)],
                    EnemyEnrageStartRound = 5,
                    EnemyEnrageStrength = 2,
                    EnemyEnrageBlock = 7
                },
                new ContractSignupReward { MaxHpBonus = 12 })
        ], PreviewIconFile: "power_bloodthirst.png", IsApex: true),

        BuildFamily("apex_deep_sea", "深溟：硬殼與利齒", "潮曦作戰終極指標：荊棘反傷、抵抗與我方防禦壓制", ContractCategory.Apex,
        [
            Tier("apex_deep_sea_3", "apex_deep_sea", "深溟：硬殼與利齒",
                "全體敵人開場獲得 2 層荊棘與 1 層人工製品，且玩家獲得的所有格擋值降低 15%（四捨五入）。",
                ContractCategory.Apex, 3, 870,
                new()
                {
                    EnemyStartPowers =
                    [
                        new(typeof(ThornsPower), 2),
                        new(typeof(ArtifactPower), 1)
                    ],
                    PlayerBlockMultiplier = 0.85m
                },
                new ContractSignupReward { Gold = 180, RandomUpgrades = 1 })
        ], IsApex: true),

        BuildFamily("apex_mecha_overload", "尖滅測試：動力裝甲過載", "尖滅測試作戰終極指標：高血量裝甲核心與出牌節拍限制", ContractCategory.Apex,
        [
            Tier("apex_mecha_overload_3", "apex_mecha_overload", "尖滅測試：動力裝甲過載",
                "全體敵人最大生命額外 +45%、開場獲得【鐵壁防禦】（第 1 回合免傷 45%），且全體玩家開場獲得【交戰區限制】（每回合最多打出 8 張牌）。",
                ContractCategory.Apex, 3, 940,
                new()
                {
                    EnemyHpBonus = 0.45m,
                    EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 45)],
                    PlayerStartPowers = [new(typeof(TempoShacklePower), 8)]
                },
                new ContractSignupReward { RandomRelics = 1, Gold = 100 })
        ], PreviewIconFile: "power_mecha_overload.png", IsApex: true),

        // === 1. 敵方強化與戰術機制類（主打可破解機制 ＋ 溫和數值） ===
        BuildFamily("herald_command", "目標：傳令兵指令", "尖滅測試可破解＋正反饋：1 隻傳令兵開全場光環，擊殺後其餘敵人全體虛弱", ContractCategory.EnemyBuff,
        [
            Tier("herald_command_1", "herald_command", "目標：傳令兵指令 I",
                "多怪戰開局指定 1 隻敵人獲得【傳令兵 15%】：存活時全場敵人攻擊 +15% 且減傷 15%（單怪戰則改獲 +1 力量）。擊殺傳令兵立刻解除光環並令其餘所有敵人陷入 2 層虛弱！",
                ContractCategory.EnemyBuff, 1, 140,
                new() { HeraldAuraPercent = 15 }),
            Tier("herald_command_2", "herald_command", "目標：傳令兵指令 II",
                "多怪戰開局指定 1 隻敵人獲得【傳令兵 25%】：存活時全場敵人攻擊 +25% 且減傷 20%（單怪戰則改獲 +2 力量）。擊殺傳令兵立刻解除光環並令其餘所有敵人陷入 2 層虛弱！",
                ContractCategory.EnemyBuff, 2, 320,
                new() { HeraldAuraPercent = 25 })
        ], PreviewIconFile: "power_herald.png"),

        BuildFamily("tech_innovation", "目標：技術革新", "尖滅測試可破解＋正反饋：修復工程師幫隊友回血補甲，擊殺後全隊奪取回血與能量", ContractCategory.EnemyBuff,
        [
            Tier("tech_innovation_1", "tech_innovation", "目標：技術革新 I",
                "開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為血量最低友軍回復 8% 生命並補 5 × 玩家人數 護甲（逐回合衰減）。擊殺它時，全體玩家立刻回復 4 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 1, 140,
                new() { RhineEngineerHealPercent = 8 }),
            Tier("tech_innovation_2", "tech_innovation", "目標：技術革新 II",
                "開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為血量最低友軍回復 14% 生命並補 9 × 玩家人數 護甲（逐回合衰減）。擊殺它時，全體玩家立刻回復 6 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 2, 320,
                new() { RhineEngineerHealPercent = 14 })
        ], PreviewIconFile: "power_engineer.png"),

        BuildFamily("rapid_healing", "目標：急速癒合", "尖滅測試可破解＋正反饋：敵人每回合再生，但附帶任意負面狀態時禁療且易受額外傷", ContractCategory.EnemyBuff,
        [
            Tier("rapid_healing_1", "rapid_healing", "目標：急速癒合 I",
                "全體敵人開場獲得【急速癒合 6%】：每回合結束回復 6% 最大生命；但若其身上帶有任意負面狀態（Debuff），當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 6)] }),
            Tier("rapid_healing_2", "rapid_healing", "目標：急速癒合 II",
                "全體敵人開場獲得【急速癒合 10%】：每回合結束回復 10% 最大生命；但若其身上帶有任意負面狀態（Debuff），當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 10)] })
        ], PreviewIconFile: "power_rapid_heal.png"),

        BuildFamily("zizai_shield_check", "目標：破盾檢定", "可破解機制：敵人奇數回合蓄盾，當回合破盾可打斷強化並令其易傷", ContractCategory.EnemyBuff,
        [
            Tier("zizai_shield_check_1", "zizai_shield_check", "目標：破盾檢定 I",
                "全體敵人開場獲得【破桎蓄盾】：每逢奇數回合開局獲得 8 × 玩家人數 點護甲（每週期衰減 20%）。當回合擊破護甲則打斷強化並附加 2 層易傷；未破盾則敵人 +1 力量。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(ZizaiShieldPower), 8)] }),
            Tier("zizai_shield_check_2", "zizai_shield_check", "目標：破盾檢定 II",
                "全體敵人開場獲得【破桎蓄盾】：每逢奇數回合開局獲得 12 × 玩家人數 點護甲（每週期衰減 20%）。當回合擊破護甲則打斷強化並附加 2 層易傷；未破盾則敵人 +2 力量。",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(ZizaiShieldPower), 12)] })
        ], PreviewIconFile: "power_zizai_shield.png"),

        BuildFamily("formation_synergy", "目標：編隊協同", "可破解機制：多怪共存時攻防強化，優先秒雜剩最後 1 隻立刻解除", ContractCategory.EnemyBuff,
        [
            Tier("formation_synergy_1", "formation_synergy", "目標：編隊協同 I",
                "全體敵人開場獲得【編隊協同 15%】：場上有 ≥2 隻敵人存活時，敵方攻擊傷害 +15% 且受到攻擊減傷 15%；擊殺至僅剩 1 隻敵人時效果立刻解除。",
                ContractCategory.EnemyBuff, 1, 140,
                new() { EnemyStartPowers = [new(typeof(FormationSynergyPower), 15)] }),
            Tier("formation_synergy_2", "formation_synergy", "目標：編隊協同 II",
                "全體敵人開場獲得【編隊協同 25%】：場上有 ≥2 隻敵人存活時，敵方攻擊傷害 +25% 且受到攻擊減傷 25%；擊殺至僅剩 1 隻敵人時效果立刻解除。",
                ContractCategory.EnemyBuff, 2, 320,
                new() { EnemyStartPowers = [new(typeof(FormationSynergyPower), 25)] })
        ], PreviewIconFile: "power_formation.png"),

        BuildFamily("frontline_advance", "目標：陣地推進", "可破解機制：敵人當回合未見血則加力量，每回合打掉 ≥1 點血即破解", ContractCategory.EnemyBuff,
        [
            Tier("frontline_advance_1", "frontline_advance", "目標：陣地推進 I",
                "全體敵人開場獲得【陣地推進 1】：若某敵人整回合未受到任何生命傷害（未破甲見血），其回合開始獲得 +1 力量；每回合至少打掉 1 點血即不觸發。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 1)] }),
            Tier("frontline_advance_2", "frontline_advance", "目標：陣地推進 II",
                "全體敵人開場獲得【陣地推進 2】：若某敵人整回合未受到任何生命傷害（未破甲見血），其回合開始獲得 +2 力量；每回合至少打掉 1 點血即不觸發。",
                ContractCategory.EnemyBuff, 2, 310,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 2)] })
        ], PreviewIconFile: "power_frontline.png"),

        BuildFamily("deflection_field", "目標：偏折力場", "可破解機制：敵人每回合前 1~2 次受擊減傷 50%，用小牌先破膜即可", ContractCategory.EnemyBuff,
        [
            Tier("deflection_field_1", "deflection_field", "目標：偏折力場 I",
                "全體敵人開場獲得【偏折力場 1】：每回合第 1 次受到的攻擊傷害降低 50%（每回合刷新，先以低費牌破膜即可全力輸出）。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(DeflectionFieldPower), 1)] }),
            Tier("deflection_field_2", "deflection_field", "目標：偏折力場 II",
                "全體敵人開場獲得【偏折力場 2】：每回合前 2 次受到的攻擊傷害降低 50%（每回合刷新，先以小牌／多段破膜再爆發）。",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(DeflectionFieldPower), 2)] })
        ], PreviewIconFile: "power_deflection.png"),

        BuildFamily("enemy_hp", "源石環境：活性", "方舟經典：溫和提升所有敵人的最大生命值", ContractCategory.EnemyBuff,
        [
            Tier("enemy_hp_1", "enemy_hp", "源石環境：活性 I", "所有敵人最大生命額外 +10%（可與章節倍率疊加）。", ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyHpBonus = 0.10m }),
            Tier("enemy_hp_2", "enemy_hp", "源石環境：活性 II", "所有敵人最大生命額外 +20%（可與章節倍率疊加）。", ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyHpBonus = 0.20m }),
            Tier("enemy_hp_3", "enemy_hp", "源石環境：活性 III", "所有敵人最大生命額外 +35%（可與章節倍率疊加）。", ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyHpBonus = 0.35m })
        ]),

        BuildFamily("enemy_atk", "源石環境：刺激", "方舟經典：溫和提升所有敵人的攻擊力", ContractCategory.EnemyBuff,
        [
            Tier("enemy_atk_1", "enemy_atk", "源石環境：刺激 I", "所有敵人攻擊傷害額外 +8%（仍受攻擊上限保護）。", ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyAttackBonus = 0.08m }),
            Tier("enemy_atk_2", "enemy_atk", "源石環境：刺激 II", "所有敵人攻擊傷害額外 +15%（仍受攻擊上限保護）。", ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyAttackBonus = 0.15m }),
            Tier("enemy_atk_3", "enemy_atk", "源石環境：刺激 III", "所有敵人攻擊傷害額外 +25%（仍受攻擊上限保護）。", ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyAttackBonus = 0.25m })
        ]),

        BuildFamily("enemy_start_block", "目標：鐵壁防禦", "戰鬥第 1 回合賦予所有敵人免傷狀態（第 2 回合自動解除）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_block_1", "enemy_start_block", "目標：鐵壁防禦 I", "每場戰鬥開始時所有敵人獲得【鐵壁防禦】：第 1 回合受到的所有攻擊傷害降低 25%。", ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 25)] }),
            Tier("enemy_start_block_2", "enemy_start_block", "目標：鐵壁防禦 II", "每場戰鬥開始時所有敵人獲得【鐵壁防禦】：第 1 回合受到的所有攻擊傷害降低 45%。", ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 45)] }),
            Tier("enemy_start_block_3", "enemy_start_block", "目標：鐵壁防禦 III", "每場戰鬥開始時所有敵人獲得【鐵壁防禦】：第 1 回合受到的所有攻擊傷害降低 65%。", ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 65)] })
        ], PreviewIconFile: "power_iron_guard.png"),

        BuildFamily("enemy_regen_block", "目標：反裝甲", "方舟經典：敵軍每回合補充護甲（隨人數倍增，每回合衰減 20%）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_regen_block_1", "enemy_regen_block", "目標：反裝甲 I", "敵方每回合結束時，所有存活敵人獲得 4 × 玩家人數 點護甲（自第 2 回合起每回合衰減 20%，最低維持 20%）。", ContractCategory.EnemyBuff, 1, 110,
                new() { EnemyEndTurnBlock = 4 }),
            Tier("enemy_regen_block_2", "enemy_regen_block", "目標：反裝甲 II", "敵方每回合結束時，所有存活敵人獲得 7 × 玩家人數 點護甲（自第 2 回合起每回合衰減 20%，最低維持 20%）。", ContractCategory.EnemyBuff, 2, 260,
                new() { EnemyEndTurnBlock = 7 }),
            Tier("enemy_regen_block_3", "enemy_regen_block", "目標：反裝甲 III", "敵方每回合結束時，所有存活敵人獲得 10 × 玩家人數 點護甲（自第 2 回合起每回合衰減 20%，最低維持 20%）。", ContractCategory.EnemyBuff, 3, 480,
                new() { EnemyEndTurnBlock = 10 })
        ]),

        BuildFamily("enemy_start_str", "目標：淬火利刃", "戰鬥開始時賦予所有敵人額外力量", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_str_1", "enemy_start_str", "目標：淬火利刃 I", "每場戰鬥開始時，所有敵人獲得 1 點力量。", ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 1)] }),
            Tier("enemy_start_str_2", "enemy_start_str", "目標：淬火利刃 II", "每場戰鬥開始時，所有敵人獲得 2 點力量。", ContractCategory.EnemyBuff, 2, 250,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 2)] }),
            Tier("enemy_start_str_3", "enemy_start_str", "目標：淬火利刃 III", "每場戰鬥開始時，所有敵人獲得 3 點力量。", ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 3)] })
        ]),

        BuildFamily("enemy_enrage", "源石環境：沸騰", "拖長戰局後敵人每回合持續獲得力量（軟狂暴）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_enrage_1", "enemy_enrage", "源石環境：沸騰 I", "戰鬥第 7 回合起，敵人每回合開始獲得 1 點力量。", ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyEnrageStartRound = 7, EnemyEnrageStrength = 1 }),
            Tier("enemy_enrage_2", "enemy_enrage", "源石環境：沸騰 II", "戰鬥第 6 回合起，敵人每回合開始獲得 1 點力量。", ContractCategory.EnemyBuff, 2, 220,
                new() { EnemyEnrageStartRound = 6, EnemyEnrageStrength = 1 }),
            Tier("enemy_enrage_3", "enemy_enrage", "源石環境：沸騰 III", "戰鬥第 5 回合起，敵人每回合開始獲得 2 點力量。", ContractCategory.EnemyBuff, 3, 450,
                new() { EnemyEnrageStartRound = 5, EnemyEnrageStrength = 2 })
        ]),

        // === 2. 玩家限制類（移除最卡手的加費詞條，全面溫和化並加入控條機制） ===
        BuildFamily("top_secret_ops", "目標：絕密作戰", "尖滅測試構築對策＋正反饋：小盾牌格擋固定減低，但重甲大盾（≥12）反獲加成", ContractCategory.PlayerLimit,
        [
            Tier("top_secret_ops_1", "top_secret_ops", "目標：絕密作戰 I",
                "玩家透過卡牌獲得格擋時固定 -2（專克 0 費小盾刷牌）；但若單張卡牌基礎格擋 ≥ 12（大盾），反而觸發重甲穩固額外獲得 +2 格擋！",
                ContractCategory.PlayerLimit, 1, 130,
                new() { TopSecretFlatBlockPenalty = 2 }),
            Tier("top_secret_ops_2", "top_secret_ops", "目標：絕密作戰 II",
                "玩家透過卡牌獲得格擋時固定 -3（專克 0 費小盾刷牌）；但若單張卡牌基礎格擋 ≥ 12（大盾），反而觸發重甲穩固額外獲得 +3 格擋！",
                ContractCategory.PlayerLimit, 2, 300,
                new() { TopSecretFlatBlockPenalty = 3 })
        ]),

        BuildFamily("nervous_impairment", "源石環境：神經損傷", "可破解損傷條：被敵方破甲命中累計 3 次才爆發，完全格擋可安全控條", ContractCategory.PlayerLimit,
        [
            Tier("nervous_impairment_1", "nervous_impairment", "源石環境：神經損傷 I",
                "全體玩家開場獲得【神經損傷 3】：每當承受敵方破甲傷害時計數 -1，歸零時爆發 8 點額外傷害並重置為 3（完全格擋不推進損傷條）。",
                ContractCategory.PlayerLimit, 1, 130,
                new()
                {
                    PlayerStartPowers = [new(typeof(NervousImpairmentPower), 3)],
                    NervousImpairmentBurstDamage = 8,
                    NervousImpairmentBurstWeak = 0
                }),
            Tier("nervous_impairment_2", "nervous_impairment", "源石環境：神經損傷 II",
                "全體玩家開場獲得【神經損傷 3】：每當承受敵方破甲傷害時計數 -1，歸零時爆發 14 點額外傷害、附加 1 層虛弱並重置為 3（完全格擋不推進損傷條）。",
                ContractCategory.PlayerLimit, 2, 310,
                new()
                {
                    PlayerStartPowers = [new(typeof(NervousImpairmentPower), 3)],
                    NervousImpairmentBurstDamage = 14,
                    NervousImpairmentBurstWeak = 1
                })
        ], PreviewIconFile: "power_nervous.png"),

        BuildFamily("originium_erosion", "源石環境：侵蝕", "方舟經典：戰鬥中暫時壓低我方全體最大生命上限（戰後恢復）", ContractCategory.PlayerLimit,
        [
            Tier("originium_erosion_1", "originium_erosion", "源石環境：侵蝕 I", "戰鬥中所有玩家的最大生命上限暫時降低 10%（戰後恢復原上限與未損耗生命）。", ContractCategory.PlayerLimit, 1, 120,
                new() { CombatMaxHpReductionFraction = 0.10m }),
            Tier("originium_erosion_2", "originium_erosion", "源石環境：侵蝕 II", "戰鬥中所有玩家的最大生命上限暫時降低 18%（戰後恢復原上限與未損耗生命）。", ContractCategory.PlayerLimit, 2, 280,
                new() { CombatMaxHpReductionFraction = 0.18m }),
            Tier("originium_erosion_3", "originium_erosion", "源石環境：侵蝕 III", "戰鬥中所有玩家的最大生命上限暫時降低 28%（戰後恢復原上限與未損耗生命）。", ContractCategory.PlayerLimit, 3, 520,
                new() { CombatMaxHpReductionFraction = 0.28m })
        ]),

        BuildFamily("player_atk_cut", "環境：高價值目標", "方舟經典：降低我方所有單位的攻擊傷害", ContractCategory.PlayerLimit,
        [
            Tier("player_atk_cut_1", "player_atk_cut", "環境：高價值目標 I", "玩家所有攻擊傷害降低 10%（四捨五入）。", ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.90m }),
            Tier("player_atk_cut_2", "player_atk_cut", "環境：高價值目標 II", "玩家所有攻擊傷害降低 18%（四捨五入）。", ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerAttackMultiplier = 0.82m }),
            Tier("player_atk_cut_3", "player_atk_cut", "環境：高價值目標 III", "玩家所有攻擊傷害降低 25%（四捨五入）。", ContractCategory.PlayerLimit, 3, 500,
                new() { PlayerAttackMultiplier = 0.75m })
        ]),

        BuildFamily("player_block_cut", "目標：秘密作戰", "方舟經典：降低我方透過卡牌或能力獲得的格擋值", ContractCategory.PlayerLimit,
        [
            Tier("player_block_cut_1", "player_block_cut", "目標：秘密作戰 I", "玩家獲得的所有格擋值降低 10%（四捨五入）。", ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerBlockMultiplier = 0.90m }),
            Tier("player_block_cut_2", "player_block_cut", "目標：秘密作戰 II", "玩家獲得的所有格擋值降低 18%（四捨五入）。", ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerBlockMultiplier = 0.82m }),
            Tier("player_block_cut_3", "player_block_cut", "目標：秘密作戰 III", "玩家獲得的所有格擋值降低 28%（四捨五入）。", ContractCategory.PlayerLimit, 3, 520,
                new() { PlayerBlockMultiplier = 0.72m })
        ]),

        BuildFamily("originium_fatigue", "源石環境：乏力", "方舟經典：溫和降低攻擊力與首回合起手抽牌", ContractCategory.PlayerLimit,
        [
            Tier("originium_fatigue_1", "originium_fatigue", "源石環境：乏力 I", "玩家攻擊傷害降低 8%（四捨五入），且第 1 回合抽牌 -1。", ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.92m, FirstTurnDrawPenalty = 1 }),
            Tier("originium_fatigue_2", "originium_fatigue", "源石環境：乏力 II", "玩家攻擊傷害降低 15%（四捨五入），且第 1 回合抽牌 -2。", ContractCategory.PlayerLimit, 2, 290,
                new() { PlayerAttackMultiplier = 0.85m, FirstTurnDrawPenalty = 2 })
        ]),

        BuildFamily("originium_degrade", "源石環境：分解", "方舟經典：降低格擋獲得並於戰鬥開場施加短暫易傷", ContractCategory.PlayerLimit,
        [
            Tier("originium_degrade_1", "originium_degrade", "源石環境：分解 I", "玩家獲得格擋降低 10%（四捨五入），且每場戰鬥開始所有玩家獲得 1 層易傷。", ContractCategory.PlayerLimit, 1, 130,
                new() { PlayerBlockMultiplier = 0.90m, PlayerStartPowers = [new(typeof(VulnerablePower), 1)] }),
            Tier("originium_degrade_2", "originium_degrade", "源石環境：分解 II", "玩家獲得格擋降低 20%（四捨五入），且每場戰鬥開始所有玩家獲得 2 層易傷。", ContractCategory.PlayerLimit, 2, 300,
                new() { PlayerBlockMultiplier = 0.80m, PlayerStartPowers = [new(typeof(VulnerablePower), 2)] })
        ]),

        BuildFamily("deep_infiltration", "目標：深度滲透", "方舟經典（溫和版）：僅於開戰與中盤節點小幅延緩能量啟動", ContractCategory.PlayerLimit,
        [
            Tier("deep_infiltration_1", "deep_infiltration", "目標：深度滲透 I", "每場戰鬥第 1 回合，所有玩家失去 1 點能量（後續回合完全正常）。", ContractCategory.PlayerLimit, 1, 130,
                new() { FirstTurnEnergyPenalty = 1 }),
            Tier("deep_infiltration_2", "deep_infiltration", "目標：深度滲透 II", "每場戰鬥第 1 回合與第 4 回合開始時，所有玩家各失去 1 點能量。", ContractCategory.PlayerLimit, 2, 290,
                new() { FirstTurnEnergyPenalty = 1, FourthTurnEnergyPenalty = 1 })
        ]),

        BuildFamily("strategic_dispatch", "目標：戰略調度", "方舟經典（溫和版）：限制單回合極端疊能力／刷技能次數", ContractCategory.PlayerLimit,
        [
            Tier("strategic_dispatch_1", "strategic_dispatch", "目標：戰略調度 I", "每回合每位玩家最多只能打出 2 張能力牌（Power）。", ContractCategory.PlayerLimit, 1, 120,
                new() { MaxPowerCardsPerTurn = 2 }),
            Tier("strategic_dispatch_2", "strategic_dispatch", "目標：戰略調度 II", "每回合每位玩家最多只能打出 2 張能力牌，且最多打出 5 張技能牌（Skill）。", ContractCategory.PlayerLimit, 2, 270,
                new() { MaxPowerCardsPerTurn = 2, MaxSkillCardsPerTurn = 5 })
        ]),

        BuildFamily("covert_ops", "目標：隱秘行動", "方舟經典：壓縮戰鬥第 1 回合的起手抽牌（不影響後續回合）", ContractCategory.PlayerLimit,
        [
            Tier("covert_ops_1", "covert_ops", "目標：隱秘行動 I", "每場戰鬥第 1 回合，所有玩家抽牌數 -1。", ContractCategory.PlayerLimit, 1, 100,
                new() { FirstTurnDrawPenalty = 1 }),
            Tier("covert_ops_2", "covert_ops", "目標：隱秘行動 II", "每場戰鬥第 1 回合，所有玩家抽牌數 -2。", ContractCategory.PlayerLimit, 2, 240,
                new() { FirstTurnDrawPenalty = 2 })
        ]),

        BuildFamily("heal_reduce", "目標：醫療封鎖", "降低營火休息與戰鬥中的所有治療效率", ContractCategory.PlayerLimit,
        [
            Tier("heal_reduce_1", "heal_reduce", "目標：醫療封鎖 I", "營火與戰鬥中的所有治療效果降低 15%（至少回復 1 點）。", ContractCategory.PlayerLimit, 1, 100,
                new() { HealMultiplier = 0.85m }),
            Tier("heal_reduce_2", "heal_reduce", "目標：醫療封鎖 II", "營火與戰鬥中的所有治療效果降低 25%（至少回復 1 點）。", ContractCategory.PlayerLimit, 2, 230,
                new() { HealMultiplier = 0.75m }),
            Tier("heal_reduce_3", "heal_reduce", "目標：醫療封鎖 III", "營火與戰鬥中的所有治療效果降低 40%（至少回復 1 點）。", ContractCategory.PlayerLimit, 3, 440,
                new() { HealMultiplier = 0.60m })
        ]),

        // === 3. 經濟緊縮類 ===
        BuildFamily("nutritious_ration", "目標：營養工作餐", "尖滅測試高正反饋詞條：大幅強化敵人血量，但戰勝後全體玩家獲額外回血與金幣", ContractCategory.Economy,
        [
            Tier("nutritious_ration_1", "nutritious_ration", "目標：營養工作餐 I",
                "所有敵人最大生命額外 +18%；但每場戰鬥勝利後，全體玩家額外回復 6 點生命並獲得 +15 金幣！",
                ContractCategory.Economy, 1, 130,
                new() { EnemyHpBonus = 0.18m, NutritiousVictoryHeal = 6, NutritiousVictoryGold = 15 }),
            Tier("nutritious_ration_2", "nutritious_ration", "目標：營養工作餐 II",
                "所有敵人最大生命額外 +32%；但每場戰鬥勝利後，全體玩家額外回復 10 點生命並獲得 +30 金幣！",
                ContractCategory.Economy, 2, 290,
                new() { EnemyHpBonus = 0.32m, NutritiousVictoryHeal = 10, NutritiousVictoryGold = 30 })
        ]),

        BuildFamily("shop_tax", "目標：物資管制", "調漲商店內所有商品的售價", ContractCategory.Economy,
        [
            Tier("shop_tax_1", "shop_tax", "目標：物資管制 I", "商店中所有商品價格 +15%。", ContractCategory.Economy, 1, 100,
                new() { ShopPriceMultiplier = 1.15m }),
            Tier("shop_tax_2", "shop_tax", "目標：物資管制 II", "商店中所有商品價格 +30%。", ContractCategory.Economy, 2, 220,
                new() { ShopPriceMultiplier = 1.30m }),
            Tier("shop_tax_3", "shop_tax", "目標：物資管制 III", "商店中所有商品價格 +45%。", ContractCategory.Economy, 3, 420,
                new() { ShopPriceMultiplier = 1.45m })
        ]),

        BuildFamily("gold_cut", "目標：預算緊縮", "減少戰鬥與事件中獲得的金幣數量", ContractCategory.Economy,
        [
            Tier("gold_cut_1", "gold_cut", "目標：預算緊縮 I", "獲得的金幣減少 15%（四捨五入）。", ContractCategory.Economy, 1, 100,
                new() { GoldMultiplier = 0.85m }),
            Tier("gold_cut_2", "gold_cut", "目標：預算緊縮 II", "獲得的金幣減少 25%（四捨五入）。", ContractCategory.Economy, 2, 230,
                new() { GoldMultiplier = 0.75m }),
            Tier("gold_cut_3", "gold_cut", "目標：預算緊縮 III", "獲得的金幣減少 38%（四捨五入）。", ContractCategory.Economy, 3, 430,
                new() { GoldMultiplier = 0.62m })
        ]),

        BuildFamily("reward_card_cut", "目標：情報封鎖", "縮減戰鬥結束時的卡牌獎勵選牌數量", ContractCategory.Economy,
        [
            Tier("reward_card_cut_2", "reward_card_cut", "目標：情報封鎖 II", "戰鬥結束時的卡牌獎勵選項數量 -1（至少保留 1 張）。", ContractCategory.Economy, 2, 260,
                new() { RewardCardReduction = 1 }),
            Tier("reward_card_cut_3", "reward_card_cut", "目標：情報封鎖 III", "戰鬥結束時的卡牌獎勵選項數量 -2（至少保留 1 張）。", ContractCategory.Economy, 3, 480,
                new() { RewardCardReduction = 2 })
        ]),

        // === 4. 特殊規則類 ===
        BuildFamily("rugged_terrain", "環境：險峻地勢", "手牌空間解謎＋正反饋：每回合隨機塞入【險峻地塊】，推至最左或最右即自動消耗並補甲", ContractCategory.SpecialRule,
        [
            Tier("rugged_terrain_1", "rugged_terrain", "環境：險峻地勢 I",
                "每回合抽完手牌後，於手牌隨機位置塞入 1 張【險峻地塊】（不可打出、保留）。只要該牌位於手牌最左側或最右側就會立刻自動消耗，並賦予玩家 2 點護甲！",
                ContractCategory.SpecialRule, 1, 150,
                new() { RuggedTerrainPerTurn = 1 }),
            Tier("rugged_terrain_2", "rugged_terrain", "環境：險峻地勢 II",
                "每回合於手牌隨機位置塞入 1 張【險峻地塊】（第 1、4、7...回合額外多塞 1 張）。位於手牌最左或最右時自動消耗，每消耗 1 張賦予玩家 2 點護甲！",
                ContractCategory.SpecialRule, 2, 330,
                new() { RuggedTerrainPerTurn = 1, RuggedTerrainExtraCycleBonus = 1 })
        ], PreviewIconFile: "power_terrain.png"),

        BuildFamily("piercing_bolts", "目標：穿甲弩箭", "尖滅測試可破解＋正反饋：敵方攻擊穿透部分格擋，但高單傷反擊可為我方補甲", ContractCategory.SpecialRule,
        [
            Tier("piercing_bolts_1", "piercing_bolts", "目標：穿甲弩箭 I",
                "全體敵人開場獲得【穿甲弩箭 15%】：攻擊被格擋時，被擋下傷害的 15%（至少 1 點）穿透護甲扣血；玩家單次攻擊造成 ≥15 傷害時獲得 3 點護甲（以攻代守）！",
                ContractCategory.SpecialRule, 1, 150,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 15)] }),
            Tier("piercing_bolts_2", "piercing_bolts", "目標：穿甲弩箭 II",
                "全體敵人開場獲得【穿甲弩箭 25%】：攻擊被格擋時，被擋下傷害的 25%（至少 1 點）穿透護甲扣血；玩家單次攻擊造成 ≥15 傷害時獲得 5 點護甲（以攻代守）！",
                ContractCategory.SpecialRule, 2, 340,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 25)] })
        ], PreviewIconFile: "power_piercing.png"),

        BuildFamily("low_visibility", "環境：低能見度", "方舟經典 Lv.3 環境：隱藏所有敵人的行動意圖（顯示為 ?）", ContractCategory.SpecialRule,
        [
            Tier("low_visibility_3", "low_visibility", "環境：低能見度 III", "戰鬥中所有敵人的行動意圖隱藏為未知（?），需依敵人行動規律判斷攻防時機。", ContractCategory.SpecialRule, 3, 560,
                new() { HideEnemyIntents = true })
        ]),

        BuildFamily("inefficiency", "目標：效率低下", "方舟經典：再部署時間延長 → 每次洗牌塞入【暈眩】拖慢循環", ContractCategory.SpecialRule,
        [
            Tier("inefficiency_1", "inefficiency", "目標：效率低下 I", "每當玩家洗牌時，往棄牌堆加入 1 張【暈眩（Dazed）】。", ContractCategory.SpecialRule, 1, 130,
                new() { ShuffleDazedCount = 1 }),
            Tier("inefficiency_2", "inefficiency", "目標：效率低下 II", "每當玩家洗牌時，往棄牌堆加入 2 張【暈眩（Dazed）】。", ContractCategory.SpecialRule, 2, 300,
                new() { ShuffleDazedCount = 2 })
        ]),

        BuildFamily("card_play_cap", "環境：交戰區", "方舟經典：限制單回合極限出牌張數（10 / 8 / 6 張）", ContractCategory.SpecialRule,
        [
            Tier("card_play_cap_1", "card_play_cap", "環境：交戰區 I", "玩家開場獲得【交戰區限制】：每回合最多只能打出 10 張牌。", ContractCategory.SpecialRule, 1, 130,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 10)] }),
            Tier("card_play_cap_2", "card_play_cap", "環境：交戰區 II", "玩家開場獲得【交戰區限制】：每回合最多只能打出 8 張牌。", ContractCategory.SpecialRule, 2, 300,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 8)] }),
            Tier("card_play_cap_3", "card_play_cap", "環境：交戰區 III", "玩家開場獲得【交戰區限制】：每回合最多只能打出 6 張牌。", ContractCategory.SpecialRule, 3, 550,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 6)] })
        ], PreviewIconFile: "power_card_cap.png"),

        BuildFamily("last_line", "目標：最後防線", "防線檢定：玩家承受敵方破甲傷害時，敵方獲得強化（滿防即可破解）", ContractCategory.SpecialRule,
        [
            Tier("last_line_2", "last_line", "目標：最後防線 II", "戰鬥中玩家每次受到敵方未被格擋的傷害時，所有存活敵人立刻獲得 +1 力量。", ContractCategory.SpecialRule, 2, 290,
                new() { LastLinePenaltyStrength = 1 }),
            Tier("last_line_3", "last_line", "目標：最後防線 III", "戰鬥中玩家每次受到敵方未被格擋的傷害時，所有存活敵人立刻獲得 +1 力量並獲得 4 × 玩家人數 點護甲。", ContractCategory.SpecialRule, 3, 540,
                new() { LastLinePenaltyStrength = 1, LastLinePenaltyBlock = 4 })
        ]),

        BuildFamily("enemy_multihit", "目標：反集群", "方舟經典：敵軍攻速與連擊強化（多段攻擊段數 +1/+2）", ContractCategory.SpecialRule,
        [
            Tier("enemy_multihit_1", "enemy_multihit", "目標：反集群 I", "戰鬥開始時所有敵人獲得 1 層【連擊過載】：多段攻擊（≥2段）段數 +1。", ContractCategory.SpecialRule, 1, 190,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)] }),
            Tier("enemy_multihit_2", "enemy_multihit", "目標：反集群 II", "戰鬥開始時所有敵人獲得 2 層【連擊過載】：多段攻擊（≥2段）段數 +2。", ContractCategory.SpecialRule, 2, 420,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 2)] })
        ], PreviewIconFile: "power_multi_hit.png"),

        BuildFamily("enemy_artifact", "目標：抗性塗層", "敵人開場獲得人工製品抵擋負面狀態", ContractCategory.SpecialRule,
        [
            Tier("enemy_artifact_1", "enemy_artifact", "目標：抗性塗層 I", "每場戰鬥開始時，所有敵人獲得 1 層人工製品。", ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 1)] }),
            Tier("enemy_artifact_2", "enemy_artifact", "目標：抗性塗層 II", "每場戰鬥開始時，所有敵人獲得 2 層人工製品。", ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 2)] })
        ]),

        BuildFamily("enemy_thorns", "目標：荊棘裝甲", "敵人開場獲得荊棘反傷", ContractCategory.SpecialRule,
        [
            Tier("enemy_thorns_1", "enemy_thorns", "目標：荊棘裝甲 I", "每場戰鬥開始時，所有敵人獲得 1 層荊棘。", ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 1)] }),
            Tier("enemy_thorns_2", "enemy_thorns", "目標：荊棘裝甲 II", "每場戰鬥開始時，所有敵人獲得 2 層荊棘。", ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 2)] })
        ]),

        BuildFamily("enemy_bloodthirst", "目標：嗜血反撲", "敵人造成破甲傷害時按比例回血（完全格擋即可阻斷回血）", ContractCategory.SpecialRule,
        [
            Tier("enemy_bloodthirst_1", "enemy_bloodthirst", "目標：嗜血反撲 I", "戰鬥開始時敵人獲得【嗜血反撲 35%】：造成未被格擋傷害時回復 35% 生命。", ContractCategory.SpecialRule, 1, 140,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 35)] }),
            Tier("enemy_bloodthirst_2", "enemy_bloodthirst", "目標：嗜血反撲 II", "戰鬥開始時敵人獲得【嗜血反撲 70%】：造成未被格擋傷害時回復 70% 生命。", ContractCategory.SpecialRule, 2, 300,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 70)] })
        ], PreviewIconFile: "power_bloodthirst.png"),

        BuildFamily("mutual_multihit", "協定：雙向過載", "敵我雙方同時獲得多段攻擊增段（高風險高回報互拚局）", ContractCategory.SpecialRule,
        [
            Tier("mutual_multihit_1", "mutual_multihit", "協定：雙向過載 I", "戰鬥開始時，敵我雙方皆獲得 1 層【連擊過載】（多段攻擊段數 +1）。", ContractCategory.SpecialRule, 1, 120,
                new()
                {
                    EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)],
                    PlayerStartPowers = [new(typeof(MultiHitOverloadPower), 1)]
                }),
            Tier("mutual_multihit_2", "mutual_multihit", "協定：雙向過載 II", "戰鬥開始時，敵我雙方皆獲得 2 層【連擊過載】（多段攻擊段數 +2）。", ContractCategory.SpecialRule, 2, 250,
                new()
                {
                    EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 2)],
                    PlayerStartPowers = [new(typeof(MultiHitOverloadPower), 2)]
                })
        ], PreviewIconFile: "power_multi_hit.png"),

        // === 5. 多人專屬詞條類（僅在 2 人以上聯機局抽出） ===
        BuildFamily("mp_focus_hunt", "協同：獵殺標記", "全體敵怪集火標記玩家（傷害 × 存活人數並削弱），隊友護甲自動轉移保護", ContractCategory.Multiplayer,
        [
            Tier("mp_focus_hunt_1", "mp_focus_hunt", "協同：獵殺標記 I",
                "每回合輪換標記 1 位玩家【獵殺標記】：全體敵方攻擊集中打向目標，傷害變為 原傷 × 存活人數 × 70%（單下上限同步 × 存活人數），其餘隊友獲得的護甲自動轉移給目標；若目標陣亡，全體敵怪立刻獲得 +3 力量與 12 × 玩家人數 點護甲。",
                ContractCategory.Multiplayer, 1, 210,
                new()
                {
                    EnableFocusHunt = true,
                    FocusHuntDamageMultiplier = 0.70m,
                    FocusHuntDeathEnemyStrength = 3,
                    FocusHuntDeathEnemyBlock = 12
                }),
            Tier("mp_focus_hunt_2", "mp_focus_hunt", "協同：獵殺標記 II",
                "每回合輪換標記 1 位玩家【獵殺標記】：全體敵方攻擊集中打向目標，傷害變為 原傷 × 存活人數 × 80%（單下上限同步 × 存活人數），其餘隊友獲得的護甲自動轉移給目標；若目標陣亡，全體敵怪立刻獲得 +5 力量與 20 × 玩家人數 點護甲。",
                ContractCategory.Multiplayer, 2, 450,
                new()
                {
                    EnableFocusHunt = true,
                    FocusHuntDamageMultiplier = 0.80m,
                    FocusHuntDeathEnemyStrength = 5,
                    FocusHuntDeathEnemyBlock = 20
                })
        ], PreviewIconFile: "power_hunted.png", MultiplayerOnly: true),

        BuildFamily("mp_fate_chain", "協同：命運鎖鏈", "任一玩家受到破甲傷害時，其餘隊友同步承受連帶傷害（自訂狀態）", ContractCategory.Multiplayer,
        [
            Tier("mp_fate_chain_1", "mp_fate_chain", "協同：命運鎖鏈 I",
                "戰鬥開始時全體玩家獲得【命運鎖鏈 20%】：任一玩家受到未被格擋的傷害時，所有其他存活隊友同步失去 20% 等量生命（至少 1 點）。",
                ContractCategory.Multiplayer, 1, 190,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 20)] }),
            Tier("mp_fate_chain_2", "mp_fate_chain", "協同：命運鎖鏈 II",
                "戰鬥開始時全體玩家獲得【命運鎖鏈 35%】：任一玩家受到未被格擋的傷害時，所有其他存活隊友同步失去 35% 等量生命（至少 1 點）。",
                ContractCategory.Multiplayer, 2, 420,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 35)] })
        ], PreviewIconFile: "power_fate_chain.png", MultiplayerOnly: true),

        BuildFamily("mp_death_frenzy", "協同：陣亡狂潮", "任一隊友陣亡時，全場敵人立刻回血並獲得力量強化", ContractCategory.Multiplayer,
        [
            Tier("mp_death_frenzy_1", "mp_death_frenzy", "協同：陣亡狂潮 I",
                "每當任一隊友陣亡時，所有存活敵人立刻回復 20% 最大生命並獲得 +2 力量。",
                ContractCategory.Multiplayer, 1, 170,
                new() { TeammateDeathEnemyHealFraction = 0.20m, TeammateDeathEnemyStrength = 2 }),
            Tier("mp_death_frenzy_2", "mp_death_frenzy", "協同：陣亡狂潮 II",
                "每當任一隊友陣亡時，所有存活敵人立刻回復 30% 最大生命並獲得 +4 力量。",
                ContractCategory.Multiplayer, 2, 390,
                new() { TeammateDeathEnemyHealFraction = 0.30m, TeammateDeathEnemyStrength = 4 })
        ], MultiplayerOnly: true)
    ];

    public static readonly IReadOnlyList<ContractDefinition> All =
        Families.SelectMany(f => f.Tiers).ToList();

    private static readonly Dictionary<string, ContractFamily> FamilyById =
        Families.ToDictionary(f => f.FamilyId, StringComparer.Ordinal);

    private static readonly Dictionary<string, ContractDefinition> TagById =
        All.ToDictionary(c => c.Id, StringComparer.Ordinal);

    public const int MaxApexPerRun = 2;

    private static ContractFamily BuildFamily(
        string familyId,
        string name,
        string summary,
        ContractCategory category,
        IReadOnlyList<ContractDefinition> tiers,
        string? PreviewIconFile = null,
        bool MultiplayerOnly = false,
        bool IsApex = false) =>
        new(familyId, name, summary, category, tiers, PreviewIconFile, MultiplayerOnly, IsApex);

    private static ContractDefinition Tier(
        string id,
        string familyId,
        string name,
        string desc,
        ContractCategory category,
        int riskLevel,
        int scorePoints,
        ContractEffectSpec effects,
        ContractSignupReward? signupReward = null) =>
        new(id, familyId, name, desc, category, riskLevel, scorePoints, effects, signupReward);

    public static bool TryGet(string tagId, out ContractDefinition definition) =>
        TagById.TryGetValue(tagId, out definition!);

    public static bool TryGetFamily(string familyId, out ContractFamily family) =>
        FamilyById.TryGetValue(familyId, out family!);

    public static List<string> RollOfferFamilyIds(
        IReadOnlyCollection<string> alreadySelectedTagIds,
        Random rng,
        bool isMultiplayer,
        int count = 3)
    {
        var takenFamilies = new HashSet<string>(StringComparer.Ordinal);
        int signedApexCount = 0;
        foreach (string tagId in alreadySelectedTagIds)
        {
            if (TryGet(tagId, out ContractDefinition def))
            {
                takenFamilies.Add(def.FamilyId);
                if (def.Category == ContractCategory.Apex)
                {
                    signedApexCount++;
                }
            }
        }

        bool canRollApex = signedApexCount < MaxApexPerRun;
        var availableNormal = Families
            .Where(f => !f.IsApex && !takenFamilies.Contains(f.FamilyId) && (!f.MultiplayerOnly || isMultiplayer))
            .ToList();
        var availableApex = canRollApex
            ? Families.Where(f => f.IsApex && !takenFamilies.Contains(f.FamilyId) && (!f.MultiplayerOnly || isMultiplayer)).ToList()
            : [];

        var chosen = new List<ContractFamily>(count);

        // 每輪 3 選 1 最多出現 1 張終極協議（約 45% 機率出現 1 張，整局簽滿 2 個後不再抽出）
        if (availableApex.Count > 0 && (availableNormal.Count < count || rng.Next(100) < 45))
        {
            chosen.Add(availableApex[rng.Next(availableApex.Count)]);
        }

        // 其餘槽位從一般詞條家族中盡量挑不同分類
        var categories = availableNormal.Select(f => f.Category).Distinct().OrderBy(_ => rng.Next()).ToList();
        foreach (ContractCategory cat in categories)
        {
            if (chosen.Count >= count) break;
            var pool = availableNormal.Where(f => f.Category == cat && !chosen.Contains(f)).ToList();
            if (pool.Count > 0)
            {
                chosen.Add(pool[rng.Next(pool.Count)]);
            }
        }

        while (chosen.Count < count)
        {
            var remaining = availableNormal.Where(f => !chosen.Contains(f)).ToList();
            if (remaining.Count == 0) break;
            chosen.Add(remaining[rng.Next(remaining.Count)]);
        }

        // 終極協議若抽中，排在最右側當壓軸選項
        return chosen
            .OrderBy(f => f.IsApex ? 1 : 0)
            .Select(f => f.FamilyId)
            .ToList();
    }
}

public sealed class ContractRunState
{
    public int SchemaVersion { get; set; } = 4;
    public List<string> SelectedTagIds { get; set; } = [];
    public int SkippedCount { get; set; }
    public int LastProcessedMilestone { get; set; }
    public int PendingMilestone { get; set; }
    public List<string> PendingOfferFamilyIds { get; set; } = [];
    public bool SupportFundingGoldGranted { get; set; }

    public void Normalize()
    {
        if (SchemaVersion <= 0) SchemaVersion = 4;
        SelectedTagIds ??= [];
        PendingOfferFamilyIds ??= [];

        var seenFamilies = new HashSet<string>(StringComparer.Ordinal);
        var cleanTags = new List<string>();
        foreach (string id in SelectedTagIds)
        {
            if (!string.IsNullOrWhiteSpace(id) &&
                ContractCatalog.TryGet(id, out ContractDefinition def) &&
                seenFamilies.Add(def.FamilyId))
            {
                cleanTags.Add(id);
            }
        }

        SelectedTagIds = cleanTags;

        PendingOfferFamilyIds = PendingOfferFamilyIds
            .Where(fid => !string.IsNullOrWhiteSpace(fid) &&
                          ContractCatalog.TryGetFamily(fid, out _) &&
                          !seenFamilies.Contains(fid))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (SkippedCount < 0) SkippedCount = 0;
        if (LastProcessedMilestone < 0) LastProcessedMilestone = 0;
        if (PendingMilestone < 0) PendingMilestone = 0;
    }

    [JsonIgnore]
    public IEnumerable<ContractDefinition> ActiveDefinitions
    {
        get
        {
            foreach (string id in SelectedTagIds)
            {
                if (ContractCatalog.TryGet(id, out ContractDefinition def))
                {
                    yield return def;
                }
            }
        }
    }

    [JsonIgnore]
    public int TotalRiskLevel => ActiveDefinitions.Sum(d => d.RiskLevel);

    [JsonIgnore]
    public int SignedApexCount => ActiveDefinitions.Count(d => d.Category == ContractCategory.Apex);

    [JsonIgnore]
    public int BaseContractScore => ActiveDefinitions.Sum(d => d.ScorePoints);

    [JsonIgnore]
    public decimal ExtraEnemyHpBonusFraction => ActiveDefinitions.Sum(d => d.Effects.EnemyHpBonus);

    [JsonIgnore]
    public decimal ExtraEnemyAttackBonusFraction => ActiveDefinitions.Sum(d => d.Effects.EnemyAttackBonus);

    [JsonIgnore]
    public int EnemyStartBlock => ActiveDefinitions.Sum(d => d.Effects.EnemyStartBlock);

    [JsonIgnore]
    public int EnemyEndTurnBlock => ActiveDefinitions.Sum(d => d.Effects.EnemyEndTurnBlock);

    public IEnumerable<ContractPowerGrant> GetEnemyStartPowers() =>
        ActiveDefinitions.SelectMany(d => d.Effects.EnemyStartPowers);

    public IEnumerable<ContractPowerGrant> GetPlayerStartPowers() =>
        ActiveDefinitions.SelectMany(d => d.Effects.PlayerStartPowers);

    public int GetEnemyEnrageStrengthForRound(int roundNumber) =>
        ActiveDefinitions
            .Where(d => d.Effects.EnemyEnrageStartRound > 0 && roundNumber >= d.Effects.EnemyEnrageStartRound)
            .Sum(d => d.Effects.EnemyEnrageStrength);

    public decimal GetEnemyEnrageBlockForRound(int roundNumber, int playerCount)
    {
        decimal total = 0m;
        int scaledPlayers = Math.Max(1, playerCount);
        foreach (ContractDefinition d in ActiveDefinitions)
        {
            if (d.Effects.EnemyEnrageStartRound > 0 &&
                d.Effects.EnemyEnrageBlock > 0 &&
                roundNumber >= d.Effects.EnemyEnrageStartRound)
            {
                decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNumber - d.Effects.EnemyEnrageStartRound);
                decimal gained = Math.Max(1m, DifficultyMath.RoundAwayFromZero(d.Effects.EnemyEnrageBlock * scaledPlayers * decay));
                total += gained;
            }
        }

        return total;
    }

    [JsonIgnore]
    public int FirstTurnDrawPenalty => ActiveDefinitions.Sum(d => d.Effects.FirstTurnDrawPenalty);

    [JsonIgnore]
    public int EveryTurnDrawPenalty => ActiveDefinitions.Sum(d => d.Effects.EveryTurnDrawPenalty);

    [JsonIgnore]
    public int FirstTurnEnergyPenalty => ActiveDefinitions.Sum(d => d.Effects.FirstTurnEnergyPenalty);

    [JsonIgnore]
    public int FourthTurnEnergyPenalty => ActiveDefinitions.Sum(d => d.Effects.FourthTurnEnergyPenalty);

    [JsonIgnore]
    public decimal PlayerAttackMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.PlayerAttackMultiplier);

    [JsonIgnore]
    public decimal HealMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.HealMultiplier);

    [JsonIgnore]
    public decimal PlayerBlockMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.PlayerBlockMultiplier);

    [JsonIgnore]
    public decimal ShopPriceMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.ShopPriceMultiplier);

    [JsonIgnore]
    public decimal GoldMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.GoldMultiplier);

    [JsonIgnore]
    public decimal CombatMaxHpReductionFraction =>
        Math.Clamp(ActiveDefinitions.Sum(d => d.Effects.CombatMaxHpReductionFraction), 0m, 0.75m);

    [JsonIgnore]
    public int NervousImpairmentBurstDamage => ActiveDefinitions.Sum(d => d.Effects.NervousImpairmentBurstDamage);

    [JsonIgnore]
    public int NervousImpairmentBurstWeak => ActiveDefinitions.Sum(d => d.Effects.NervousImpairmentBurstWeak);

    [JsonIgnore]
    public int MaxPowerCardsPerTurn
    {
        get
        {
            int min = int.MaxValue;
            foreach (ContractDefinition d in ActiveDefinitions)
            {
                if (d.Effects.MaxPowerCardsPerTurn > 0 && d.Effects.MaxPowerCardsPerTurn < min)
                {
                    min = d.Effects.MaxPowerCardsPerTurn;
                }
            }

            return min == int.MaxValue ? 0 : min;
        }
    }

    [JsonIgnore]
    public int MaxSkillCardsPerTurn
    {
        get
        {
            int min = int.MaxValue;
            foreach (ContractDefinition d in ActiveDefinitions)
            {
                if (d.Effects.MaxSkillCardsPerTurn > 0 && d.Effects.MaxSkillCardsPerTurn < min)
                {
                    min = d.Effects.MaxSkillCardsPerTurn;
                }
            }

            return min == int.MaxValue ? 0 : min;
        }
    }

    [JsonIgnore]
    public int ShuffleDazedCount => ActiveDefinitions.Sum(d => d.Effects.ShuffleDazedCount);

    [JsonIgnore]
    public bool HideEnemyIntents => ActiveDefinitions.Any(d => d.Effects.HideEnemyIntents);

    [JsonIgnore]
    public int RuggedTerrainPerTurn => ActiveDefinitions.Sum(d => d.Effects.RuggedTerrainPerTurn);

    [JsonIgnore]
    public int RuggedTerrainExtraCycleBonus => ActiveDefinitions.Sum(d => d.Effects.RuggedTerrainExtraCycleBonus);

    [JsonIgnore]
    public int HeraldAuraPercent => ActiveDefinitions.Max(d => (int?)d.Effects.HeraldAuraPercent) ?? 0;

    [JsonIgnore]
    public int RhineEngineerHealPercent => ActiveDefinitions.Max(d => (int?)d.Effects.RhineEngineerHealPercent) ?? 0;

    [JsonIgnore]
    public int TopSecretFlatBlockPenalty => ActiveDefinitions.Sum(d => d.Effects.TopSecretFlatBlockPenalty);

    [JsonIgnore]
    public int NutritiousVictoryHeal => ActiveDefinitions.Sum(d => d.Effects.NutritiousVictoryHeal);

    [JsonIgnore]
    public int NutritiousVictoryGold => ActiveDefinitions.Sum(d => d.Effects.NutritiousVictoryGold);

    [JsonIgnore]
    public int LastLinePenaltyStrength => ActiveDefinitions.Sum(d => d.Effects.LastLinePenaltyStrength);

    [JsonIgnore]
    public int LastLinePenaltyBlock => ActiveDefinitions.Sum(d => d.Effects.LastLinePenaltyBlock);

    [JsonIgnore]
    public int RewardCardReduction => ActiveDefinitions.Sum(d => d.Effects.RewardCardReduction);

    [JsonIgnore]
    public bool HasFocusHunt => ActiveDefinitions.Any(d => d.Effects.EnableFocusHunt);

    [JsonIgnore]
    public decimal FocusHuntDamageMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.FocusHuntDamageMultiplier);

    [JsonIgnore]
    public int FocusHuntDeathEnemyStrength => ActiveDefinitions.Sum(d => d.Effects.FocusHuntDeathEnemyStrength);

    [JsonIgnore]
    public int FocusHuntDeathEnemyBlock => ActiveDefinitions.Sum(d => d.Effects.FocusHuntDeathEnemyBlock);

    [JsonIgnore]
    public decimal TeammateDeathEnemyHealFraction => ActiveDefinitions.Sum(d => d.Effects.TeammateDeathEnemyHealFraction);

    [JsonIgnore]
    public int TeammateDeathEnemyStrength => ActiveDefinitions.Sum(d => d.Effects.TeammateDeathEnemyStrength);

    public void CopyFrom(ContractRunState other)
    {
        other.Normalize();
        SchemaVersion = other.SchemaVersion;
        SelectedTagIds = [.. other.SelectedTagIds];
        SkippedCount = other.SkippedCount;
        LastProcessedMilestone = other.LastProcessedMilestone;
        PendingMilestone = other.PendingMilestone;
        PendingOfferFamilyIds = [.. other.PendingOfferFamilyIds];
        SupportFundingGoldGranted = other.SupportFundingGoldGranted;
    }
}

public sealed record ContractScoreBreakdown(
    int TotalRiskLevel,
    int BaseContractScore,
    int FloorProgressScore,
    decimal ActDifficultyBonusMultiplier,
    decimal VictoryMultiplier,
    int FinalScore,
    string Grade,
    bool IsSupportMode = false);

public static class ContractScoring
{
    public static ContractScoreBreakdown Calculate(
        DifficultyRunConfig difficultyConfig,
        ContractRunState contractState,
        int totalFloors,
        bool isVictory)
    {
        int risk = contractState.TotalRiskLevel;
        int baseScore = contractState.BaseContractScore;
        int floorScore = Math.Max(0, totalFloors) * risk * 10;

        decimal totalInitialBonusPercent =
            (difficultyConfig.HpBonusBp + difficultyConfig.AttackBonusBp + difficultyConfig.BlockBonusBp) / 100m;
        decimal actDiffMult = 1m + (totalInitialBonusPercent * 0.005m);
        decimal victoryMult = isVictory ? 1.5m : 1.0m;

        // 比照方舟原作：啟用任一 0 分支援合約（協同戰術）時，結算分數歸零並標記為支援模式
        if (difficultyConfig.HasAnySupportContract)
        {
            return new ContractScoreBreakdown(
                risk,
                baseScore,
                floorScore,
                actDiffMult,
                victoryMult,
                FinalScore: 0,
                Grade: "支援",
                IsSupportMode: true);
        }

        decimal rawTotal = (baseScore + floorScore) * actDiffMult * victoryMult;
        int finalScore = (int)DifficultyMath.RoundAwayFromZero(rawTotal);

        string grade = finalScore switch
        {
            >= 8000 => "SSS",
            >= 5500 => "SS",
            >= 3500 => "S",
            >= 2000 => "A",
            >= 900 => "B",
            > 0 => "C",
            _ => "-"
        };

        return new ContractScoreBreakdown(
            risk,
            baseScore,
            floorScore,
            actDiffMult,
            victoryMult,
            finalScore,
            grade,
            IsSupportMode: false);
    }
}
