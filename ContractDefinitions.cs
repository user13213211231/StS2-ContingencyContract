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

    // === 階段 2：風險與收益並存（詞條正回饋與雙面刃效果） ===
    /// <summary>每場戰鬥勝利後全體玩家額外獲得的金幣。</summary>
    public int VictoryBonusGold { get; init; }

    /// <summary>每場戰鬥勝利後全體玩家額外回復的生命值。</summary>
    public int VictoryBonusHeal { get; init; }

    /// <summary>全員存活通關戰鬥時的額外獎金與回血（協同：陣亡狂潮）。</summary>
    public int SurvivalVictoryBonusGold { get; init; }
    public int SurvivalVictoryBonusHeal { get; init; }

    /// <summary>戰鬥前 3 回合玩家額外攻擊增幅比例（源石環境：沸騰速殺紅利）。</summary>
    public decimal EarlyThreeTurnsPlayerAttackBonus { get; init; }

    /// <summary>每場戰鬥第 1 回合全體玩家額外護甲／抽牌／能量。</summary>
    public int PlayerCombatStartBonusBlock { get; init; }
    public int PlayerFirstTurnBonusDraw { get; init; }
    public int PlayerFirstTurnBonusEnergy { get; init; }

    /// <summary>第 2 回合全體玩家額外抽牌／能量（蓄力爆發補償）。</summary>
    public int PlayerSecondTurnBonusDraw { get; init; }
    public int PlayerSecondTurnBonusEnergy { get; init; }

    /// <summary>每回合開始全體玩家獲得的護甲（命運鎖鏈／最後防線）。</summary>
    public int PlayerTurnStartBonusBlock { get; init; }

    /// <summary>洗牌時額外抽牌與回復能量（效率低下雙面刃）。</summary>
    public int ShuffleBonusDraw { get; init; }
    public int ShuffleBonusEnergy { get; init; }

    /// <summary>目標：反裝甲破敵盾回饋（擊破敵方護甲時攻擊者獲護甲＋每回合首破回 1 能量）。</summary>
    public int EnemyBlockBrokenRewardBlock { get; init; }
    public int EnemyBlockBrokenRewardEnergy { get; init; }

    /// <summary>協同：獵殺標記主坦紅利（被標記玩家每回合額外能量與抽牌）。</summary>
    public int FocusHuntTargetBonusEnergy { get; init; }
    public int FocusHuntTargetBonusDraw { get; init; }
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
    ContractSignupReward? SignupReward = null,
    string? BenefitSummary = null)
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

        // === 1. 敵方強化與戰術機制類（風險與收益並存：破招回饋 ＋ 雙面刃紅利） ===
        BuildFamily("herald_command", "目標：傳令兵指令", "可破解＋正回饋：1 隻傳令兵開全場光環，擊殺後其餘敵人全體虛弱", ContractCategory.EnemyBuff,
        [
            Tier("herald_command_1", "herald_command", "目標：傳令兵指令 I",
                "多怪戰開局指定 1 隻敵人獲得【傳令兵 15%】：存活時全場敵人攻擊 +15% 且減傷 15%（單怪戰則改獲 +1 力量）。擊殺傳令兵立刻解除光環並令其餘所有敵人陷入 2 層虛弱！",
                ContractCategory.EnemyBuff, 1, 140,
                new() { HeraldAuraPercent = 15 },
                benefitSummary: "擊殺傳令兵：其餘敵人全體 2 層虛弱"),
            Tier("herald_command_2", "herald_command", "目標：傳令兵指令 II",
                "多怪戰開局指定 1 隻敵人獲得【傳令兵 25%】：存活時全場敵人攻擊 +25% 且減傷 20%（單怪戰則改獲 +2 力量）。擊殺傳令兵立刻解除光環並令其餘所有敵人陷入 2 層虛弱！",
                ContractCategory.EnemyBuff, 2, 320,
                new() { HeraldAuraPercent = 25 },
                benefitSummary: "擊殺傳令兵：其餘敵人全體 2 層虛弱")
        ], PreviewIconFile: "power_herald.png"),

        BuildFamily("tech_innovation", "目標：技術革新", "可破解＋正回饋：修復工程師幫隊友回血補甲，擊殺後全隊奪取回血與能量", ContractCategory.EnemyBuff,
        [
            Tier("tech_innovation_1", "tech_innovation", "目標：技術革新 I",
                "開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為血量最低友軍回復 8% 生命並補 5 × 玩家人數 護甲（逐回合衰減）。擊殺它時，全體玩家立刻回復 4 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 1, 140,
                new() { RhineEngineerHealPercent = 8 },
                benefitSummary: "擊殺工程師：全隊回血 +4 並 +1 能量"),
            Tier("tech_innovation_2", "tech_innovation", "目標：技術革新 II",
                "開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為血量最低友軍回復 14% 生命並補 9 × 玩家人數 護甲（逐回合衰減）。擊殺它時，全體玩家立刻回復 6 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 2, 320,
                new() { RhineEngineerHealPercent = 14 },
                benefitSummary: "擊殺工程師：全隊回血 +6 並 +1 能量")
        ], PreviewIconFile: "power_engineer.png"),

        BuildFamily("rapid_healing", "目標：急速癒合", "可破解＋正回饋：敵人每回合再生，但附帶負面狀態時禁療且易受額外傷", ContractCategory.EnemyBuff,
        [
            Tier("rapid_healing_1", "rapid_healing", "目標：急速癒合 I",
                "全體敵人開場獲得【急速癒合 6%】：每回合結束回復 6% 最大生命；但若其身上帶有任意負面狀態（Debuff），當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 6)] },
                benefitSummary: "上 Debuff：敵人禁療且受傷 +10%"),
            Tier("rapid_healing_2", "rapid_healing", "目標：急速癒合 II",
                "全體敵人開場獲得【急速癒合 10%】：每回合結束回復 10% 最大生命；但若其身上帶有任意負面狀態（Debuff），當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 10)] },
                benefitSummary: "上 Debuff：敵人禁療且受傷 +10%")
        ], PreviewIconFile: "power_rapid_heal.png"),

        BuildFamily("zizai_shield_check", "目標：破盾檢定", "可破解＋正回饋：敵人奇數回合蓄盾，當回合破盾可打斷強化並令其易傷", ContractCategory.EnemyBuff,
        [
            Tier("zizai_shield_check_1", "zizai_shield_check", "目標：破盾檢定 I",
                "全體敵人開場獲得【破桎蓄盾】：每逢奇數回合開局獲得 8 × 玩家人數 點護甲（每週期衰減 20%）。當回合擊破護甲則打斷強化並附加 2 層易傷；未破盾則敵人 +1 力量。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(ZizaiShieldPower), 8)] },
                benefitSummary: "當回合破盾：打斷並賦予敵人 2 層易傷"),
            Tier("zizai_shield_check_2", "zizai_shield_check", "目標：破盾檢定 II",
                "全體敵人開場獲得【破桎蓄盾】：每逢奇數回合開局獲得 12 × 玩家人數 點護甲（每週期衰減 20%）。當回合擊破護甲則打斷強化並附加 2 層易傷；未破盾則敵人 +2 力量。",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(ZizaiShieldPower), 12)] },
                benefitSummary: "當回合破盾：打斷並賦予敵人 2 層易傷")
        ], PreviewIconFile: "power_zizai_shield.png"),

        BuildFamily("formation_synergy", "目標：編隊協同", "可破解＋戰利回饋：多怪共存時攻防強化，擊破戰勝後獲額外賞金", ContractCategory.EnemyBuff,
        [
            Tier("formation_synergy_1", "formation_synergy", "目標：編隊協同 I",
                "全體敵人開場獲得【編隊協同 15%】：場上有 ≥2 隻敵人存活時，敵方攻防 +15%（剩 1 隻立刻解除）。【正收益】每場戰勝額外獲得 +15 金幣。",
                ContractCategory.EnemyBuff, 1, 140,
                new() { EnemyStartPowers = [new(typeof(FormationSynergyPower), 15)], VictoryBonusGold = 15 },
                benefitSummary: "戰勝額外金幣 +15"),
            Tier("formation_synergy_2", "formation_synergy", "目標：編隊協同 II",
                "全體敵人開場獲得【編隊協同 25%】：場上有 ≥2 隻敵人存活時，敵方攻防 +25%（剩 1 隻立刻解除）。【正收益】每場戰勝額外獲得 +28 金幣。",
                ContractCategory.EnemyBuff, 2, 320,
                new() { EnemyStartPowers = [new(typeof(FormationSynergyPower), 25)], VictoryBonusGold = 28 },
                benefitSummary: "戰勝額外金幣 +28")
        ], PreviewIconFile: "power_formation.png"),

        BuildFamily("frontline_advance", "目標：陣地推進", "可破解＋續航回饋：敵人整回合未見血則加力量，戰勝後回復生命", ContractCategory.EnemyBuff,
        [
            Tier("frontline_advance_1", "frontline_advance", "目標：陣地推進 I",
                "全體敵人開場獲得【陣地推進 1】：整回合未受到生命傷害則其回合開始 +1 力量（打掉 ≥1 血即破解）。【正收益】每場戰勝全隊額外回復 4 HP。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 1)], VictoryBonusHeal = 4 },
                benefitSummary: "戰勝全隊額外回復 +4 HP"),
            Tier("frontline_advance_2", "frontline_advance", "目標：陣地推進 II",
                "全體敵人開場獲得【陣地推進 2】：整回合未受到生命傷害則其回合開始 +2 力量（打掉 ≥1 血即破解）。【正收益】每場戰勝全隊額外回復 7 HP。",
                ContractCategory.EnemyBuff, 2, 310,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 2)], VictoryBonusHeal = 7 },
                benefitSummary: "戰勝全隊額外回復 +7 HP")
        ], PreviewIconFile: "power_frontline.png"),

        BuildFamily("deflection_field", "目標：偏折力場", "可破解＋過牌回饋：敵人每回合前 1~2 次受擊減傷 50%，但我方首回合多抽牌", ContractCategory.EnemyBuff,
        [
            Tier("deflection_field_1", "deflection_field", "目標：偏折力場 I",
                "全體敵人開場獲得【偏折力場 1】：每回合第 1 次受擊傷害降低 50%。【正收益】每場戰鬥第 1 回合全體玩家額外抽 1 張牌。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(DeflectionFieldPower), 1)], PlayerFirstTurnBonusDraw = 1 },
                benefitSummary: "首回合全隊額外抽 +1 張牌"),
            Tier("deflection_field_2", "deflection_field", "目標：偏折力場 II",
                "全體敵人開場獲得【偏折力場 2】：每回合前 2 次受擊傷害降低 50%。【正收益】每場戰鬥第 1 回合全體玩家額外抽 1 張牌並獲得 +1 能量。",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(DeflectionFieldPower), 2)], PlayerFirstTurnBonusDraw = 1, PlayerFirstTurnBonusEnergy = 1 },
                benefitSummary: "首回合全隊抽 +1 牌、+1 能量")
        ], PreviewIconFile: "power_deflection.png"),

        BuildFamily("enemy_hp", "源石環境：活性", "雙面刃：提高敵人血量，但每場戰勝給予高額懸賞金幣", ContractCategory.EnemyBuff,
        [
            Tier("enemy_hp_1", "enemy_hp", "源石環境：活性 I",
                "所有敵人最大生命額外 +10%。【雙面刃收益】每場戰勝後全體玩家額外獲得 +15 金幣。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyHpBonus = 0.10m, VictoryBonusGold = 15 },
                benefitSummary: "戰勝額外懸賞 +15 金幣"),
            Tier("enemy_hp_2", "enemy_hp", "源石環境：活性 II",
                "所有敵人最大生命額外 +20%。【雙面刃收益】每場戰勝後全體玩家額外獲得 +28 金幣。",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyHpBonus = 0.20m, VictoryBonusGold = 28 },
                benefitSummary: "戰勝額外懸賞 +28 金幣"),
            Tier("enemy_hp_3", "enemy_hp", "源石環境：活性 III",
                "所有敵人最大生命額外 +35%。【雙面刃收益】每場戰勝後全體玩家額外獲得 +45 金幣。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyHpBonus = 0.35m, VictoryBonusGold = 45 },
                benefitSummary: "戰勝額外懸賞 +45 金幣")
        ]),

        BuildFamily("enemy_atk", "源石環境：刺激", "雙面刃：敵我雙方攻擊傷害同步激增（高風險狂戰互拚）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_atk_1", "enemy_atk", "源石環境：刺激 I",
                "所有敵人攻擊傷害額外 +8%（受上限保護）。【雙面刃收益】全體玩家攻擊傷害同步 +8%！",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyAttackBonus = 0.08m, PlayerAttackMultiplier = 1.08m },
                benefitSummary: "全隊攻擊傷害同步 +8%"),
            Tier("enemy_atk_2", "enemy_atk", "源石環境：刺激 II",
                "所有敵人攻擊傷害額外 +15%（受上限保護）。【雙面刃收益】全體玩家攻擊傷害同步 +14%！",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyAttackBonus = 0.15m, PlayerAttackMultiplier = 1.14m },
                benefitSummary: "全隊攻擊傷害同步 +14%"),
            Tier("enemy_atk_3", "enemy_atk", "源石環境：刺激 III",
                "所有敵人攻擊傷害額外 +25%（受上限保護）。【雙面刃收益】全體玩家攻擊傷害同步 +22%！",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyAttackBonus = 0.25m, PlayerAttackMultiplier = 1.22m },
                benefitSummary: "全隊攻擊傷害同步 +22%")
        ]),

        BuildFamily("enemy_start_block", "目標：鐵壁防禦", "雙面刃：敵方首回合免傷，但我方開局同獲重盾與額外抽牌", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_block_1", "enemy_start_block", "目標：鐵壁防禦 I",
                "戰鬥第 1 回合所有敵人攻擊減傷 25%。【雙面刃收益】開戰全隊獲得 +8 護甲並首回合多抽 1 張牌。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 25)], PlayerCombatStartBonusBlock = 8, PlayerFirstTurnBonusDraw = 1 },
                benefitSummary: "開戰 +8 護甲、首回合抽 +1 牌"),
            Tier("enemy_start_block_2", "enemy_start_block", "目標：鐵壁防禦 II",
                "戰鬥第 1 回合所有敵人攻擊減傷 45%。【雙面刃收益】開戰全隊獲得 +14 護甲並首回合多抽 1 張牌。",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 45)], PlayerCombatStartBonusBlock = 14, PlayerFirstTurnBonusDraw = 1 },
                benefitSummary: "開戰 +14 護甲、首回合抽 +1 牌"),
            Tier("enemy_start_block_3", "enemy_start_block", "目標：鐵壁防禦 III",
                "戰鬥第 1 回合所有敵人攻擊減傷 65%。【雙面刃收益】開戰全隊獲得 +20 護甲並首回合多抽 1 張牌。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 65)], PlayerCombatStartBonusBlock = 20, PlayerFirstTurnBonusDraw = 1 },
                benefitSummary: "開戰 +20 護甲、首回合抽 +1 牌")
        ], PreviewIconFile: "power_iron_guard.png"),

        BuildFamily("enemy_regen_block", "目標：反裝甲", "雙面刃：敵軍每回合補甲（逐回合衰減），但擊破敵甲可獲護甲與回能", ContractCategory.EnemyBuff,
        [
            Tier("enemy_regen_block_1", "enemy_regen_block", "目標：反裝甲 I",
                "敵方每回合結束獲 4 × 人數 護甲（每回合衰減 20%）。【雙面刃收益】擊破敵方護甲時，攻擊者獲 +5 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 1, 110,
                new() { EnemyEndTurnBlock = 4, EnemyBlockBrokenRewardBlock = 5, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+5 護甲、首破 +1 能量"),
            Tier("enemy_regen_block_2", "enemy_regen_block", "目標：反裝甲 II",
                "敵方每回合結束獲 7 × 人數 護甲（每回合衰減 20%）。【雙面刃收益】擊破敵方護甲時，攻擊者獲 +8 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 2, 260,
                new() { EnemyEndTurnBlock = 7, EnemyBlockBrokenRewardBlock = 8, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+8 護甲、首破 +1 能量"),
            Tier("enemy_regen_block_3", "enemy_regen_block", "目標：反裝甲 III",
                "敵方每回合結束獲 10 × 人數 護甲（每回合衰減 20%）。【雙面刃收益】擊破敵方護甲時，攻擊者獲 +12 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 3, 480,
                new() { EnemyEndTurnBlock = 10, EnemyBlockBrokenRewardBlock = 12, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+12 護甲、首破 +1 能量")
        ]),

        BuildFamily("enemy_start_str", "目標：淬火利刃", "雙面刃：開戰敵我雙方同時獲得力量（硬碰硬決鬥）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_str_1", "enemy_start_str", "目標：淬火利刃 I",
                "開戰全體敵人獲得 +1 力量。【雙面刃收益】全體玩家開戰同時獲得 +1 力量！",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 1)], PlayerStartPowers = [new(typeof(StrengthPower), 1)] },
                benefitSummary: "開戰全隊同步 +1 力量"),
            Tier("enemy_start_str_2", "enemy_start_str", "目標：淬火利刃 II",
                "開戰全體敵人獲得 +2 力量。【雙面刃收益】全體玩家開戰同時獲得 +2 力量！",
                ContractCategory.EnemyBuff, 2, 250,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 2)], PlayerStartPowers = [new(typeof(StrengthPower), 2)] },
                benefitSummary: "開戰全隊同步 +2 力量"),
            Tier("enemy_start_str_3", "enemy_start_str", "目標：淬火利刃 III",
                "開戰全體敵人獲得 +3 力量。【雙面刃收益】全體玩家開戰同時獲得 +3 力量！",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 3)], PlayerStartPowers = [new(typeof(StrengthPower), 3)] },
                benefitSummary: "開戰全隊同步 +3 力量")
        ]),

        BuildFamily("enemy_enrage", "源石環境：沸騰", "雙面刃：長戰敵方狂暴，但前 3 回合我方享速殺增傷紅利", ContractCategory.EnemyBuff,
        [
            Tier("enemy_enrage_1", "enemy_enrage", "源石環境：沸騰 I",
                "第 7 回合起敵人每回合 +1 力量。【雙面刃收益】戰鬥第 1～3 回合，全體玩家攻擊傷害 +12%！",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyEnrageStartRound = 7, EnemyEnrageStrength = 1, EarlyThreeTurnsPlayerAttackBonus = 0.12m },
                benefitSummary: "前 3 回合全隊攻擊 +12%"),
            Tier("enemy_enrage_2", "enemy_enrage", "源石環境：沸騰 II",
                "第 6 回合起敵人每回合 +1 力量。【雙面刃收益】戰鬥第 1～3 回合，全體玩家攻擊傷害 +18%！",
                ContractCategory.EnemyBuff, 2, 220,
                new() { EnemyEnrageStartRound = 6, EnemyEnrageStrength = 1, EarlyThreeTurnsPlayerAttackBonus = 0.18m },
                benefitSummary: "前 3 回合全隊攻擊 +18%"),
            Tier("enemy_enrage_3", "enemy_enrage", "源石環境：沸騰 III",
                "第 5 回合起敵人每回合 +2 力量。【雙面刃收益】戰鬥第 1～3 回合，全體玩家攻擊傷害 +25%！",
                ContractCategory.EnemyBuff, 3, 450,
                new() { EnemyEnrageStartRound = 5, EnemyEnrageStrength = 2, EarlyThreeTurnsPlayerAttackBonus = 0.25m },
                benefitSummary: "前 3 回合全隊攻擊 +25%")
        ]),

        // === 2. 玩家限制類（全面改為「取捨型雙面刃」與「節奏補償」） ===
        BuildFamily("top_secret_ops", "目標：絕密作戰", "構築雙面刃：小盾牌格擋減低，但重甲大盾（≥12）反獲重甲加成", ContractCategory.PlayerLimit,
        [
            Tier("top_secret_ops_1", "top_secret_ops", "目標：絕密作戰 I",
                "卡牌獲得格擋固定 -2；【正收益】單張卡牌基礎格擋 ≥ 12（大盾）反而額外獲得 +2 格擋！",
                ContractCategory.PlayerLimit, 1, 130,
                new() { TopSecretFlatBlockPenalty = 2 },
                benefitSummary: "大盾牌（≥12）反獲 +2 格擋"),
            Tier("top_secret_ops_2", "top_secret_ops", "目標：絕密作戰 II",
                "卡牌獲得格擋固定 -3；【正收益】單張卡牌基礎格擋 ≥ 12（大盾）反而額外獲得 +3 格擋！",
                ContractCategory.PlayerLimit, 2, 300,
                new() { TopSecretFlatBlockPenalty = 3 },
                benefitSummary: "大盾牌（≥12）反獲 +3 格擋")
        ]),

        BuildFamily("nervous_impairment", "源石環境：神經損傷", "雙面刃控條：破甲 3 次才引爆損傷，但我方格擋全面強化", ContractCategory.PlayerLimit,
        [
            Tier("nervous_impairment_1", "nervous_impairment", "源石環境：神經損傷 I",
                "開局獲得【神經損傷 3】：受破甲傷害計數 -1，歸零爆發 8 傷並重置。【雙面刃收益】全體玩家卡牌格擋 +10%！",
                ContractCategory.PlayerLimit, 1, 130,
                new()
                {
                    PlayerStartPowers = [new(typeof(NervousImpairmentPower), 3)],
                    NervousImpairmentBurstDamage = 8,
                    NervousImpairmentBurstWeak = 0,
                    PlayerBlockMultiplier = 1.10m
                },
                benefitSummary: "全隊卡牌格擋 +10%"),
            Tier("nervous_impairment_2", "nervous_impairment", "源石環境：神經損傷 II",
                "開局獲得【神經損傷 3】：受破甲傷害計數 -1，歸零爆發 14 傷＋1 層虛弱並重置。【雙面刃收益】全體玩家卡牌格擋 +18%！",
                ContractCategory.PlayerLimit, 2, 310,
                new()
                {
                    PlayerStartPowers = [new(typeof(NervousImpairmentPower), 3)],
                    NervousImpairmentBurstDamage = 14,
                    NervousImpairmentBurstWeak = 1,
                    PlayerBlockMultiplier = 1.18m
                },
                benefitSummary: "全隊卡牌格擋 +18%")
        ], PreviewIconFile: "power_nervous.png"),

        BuildFamily("originium_erosion", "源石環境：侵蝕", "雙面刃：戰中暫降最大生命，但換取高額攻擊力與戰後回血", ContractCategory.PlayerLimit,
        [
            Tier("originium_erosion_1", "originium_erosion", "源石環境：侵蝕 I",
                "戰鬥中最大生命暫降 10%（戰後恢復）。【雙面刃收益】全隊攻擊傷害 +10%，且戰勝回復 +4 HP！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { CombatMaxHpReductionFraction = 0.10m, PlayerAttackMultiplier = 1.10m, VictoryBonusHeal = 4 },
                benefitSummary: "全隊攻擊 +10%、戰勝 +4 HP"),
            Tier("originium_erosion_2", "originium_erosion", "源石環境：侵蝕 II",
                "戰鬥中最大生命暫降 18%（戰後恢復）。【雙面刃收益】全隊攻擊傷害 +16%，且戰勝回復 +6 HP！",
                ContractCategory.PlayerLimit, 2, 280,
                new() { CombatMaxHpReductionFraction = 0.18m, PlayerAttackMultiplier = 1.16m, VictoryBonusHeal = 6 },
                benefitSummary: "全隊攻擊 +16%、戰勝 +6 HP"),
            Tier("originium_erosion_3", "originium_erosion", "源石環境：侵蝕 III",
                "戰鬥中最大生命暫降 28%（戰後恢復）。【雙面刃收益】全隊攻擊傷害 +24%，且戰勝回復 +8 HP！",
                ContractCategory.PlayerLimit, 3, 520,
                new() { CombatMaxHpReductionFraction = 0.28m, PlayerAttackMultiplier = 1.24m, VictoryBonusHeal = 8 },
                benefitSummary: "全隊攻擊 +24%、戰勝 +8 HP")
        ]),

        BuildFamily("player_atk_cut", "環境：高價值目標", "雙面刃：以攻換守，降低攻擊傷害但大幅強化格擋護盾", ContractCategory.PlayerLimit,
        [
            Tier("player_atk_cut_1", "player_atk_cut", "環境：高價值目標 I",
                "玩家攻擊傷害降低 10%。【雙面刃收益】玩家所有格擋值提升 +15%！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.90m, PlayerBlockMultiplier = 1.15m },
                benefitSummary: "以攻換守：全隊格擋 +15%"),
            Tier("player_atk_cut_2", "player_atk_cut", "環境：高價值目標 II",
                "玩家攻擊傷害降低 18%。【雙面刃收益】玩家所有格擋值提升 +25%！",
                ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerAttackMultiplier = 0.82m, PlayerBlockMultiplier = 1.25m },
                benefitSummary: "以攻換守：全隊格擋 +25%"),
            Tier("player_atk_cut_3", "player_atk_cut", "環境：高價值目標 III",
                "玩家攻擊傷害降低 25%。【雙面刃收益】玩家所有格擋值提升 +35%！",
                ContractCategory.PlayerLimit, 3, 500,
                new() { PlayerAttackMultiplier = 0.75m, PlayerBlockMultiplier = 1.35m },
                benefitSummary: "以攻換守：全隊格擋 +35%")
        ]),

        BuildFamily("player_block_cut", "目標：秘密作戰", "雙面刃：棄盾強攻，降低格擋獲得但大幅提升攻擊傷害", ContractCategory.PlayerLimit,
        [
            Tier("player_block_cut_1", "player_block_cut", "目標：秘密作戰 I",
                "玩家獲得的格擋降低 10%。【雙面刃收益】玩家所有攻擊傷害提升 +12%！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerBlockMultiplier = 0.90m, PlayerAttackMultiplier = 1.12m },
                benefitSummary: "棄盾強攻：全隊攻擊 +12%"),
            Tier("player_block_cut_2", "player_block_cut", "目標：秘密作戰 II",
                "玩家獲得的格擋降低 18%。【雙面刃收益】玩家所有攻擊傷害提升 +20%！",
                ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerBlockMultiplier = 0.82m, PlayerAttackMultiplier = 1.20m },
                benefitSummary: "棄盾強攻：全隊攻擊 +20%"),
            Tier("player_block_cut_3", "player_block_cut", "目標：秘密作戰 III",
                "玩家獲得的格擋降低 28%。【雙面刃收益】玩家所有攻擊傷害提升 +30%！",
                ContractCategory.PlayerLimit, 3, 520,
                new() { PlayerBlockMultiplier = 0.72m, PlayerAttackMultiplier = 1.30m },
                benefitSummary: "棄盾強攻：全隊攻擊 +30%")
        ]),

        BuildFamily("originium_fatigue", "源石環境：乏力", "節奏補償：首回合慢熱降攻，但第 2 回合大過牌並附戰勝賞金", ContractCategory.PlayerLimit,
        [
            Tier("originium_fatigue_1", "originium_fatigue", "源石環境：乏力 I",
                "玩家攻擊降低 8% 且第 1 回合抽牌 -1。【正收益】第 2 回合額外抽 +2 張牌，且戰勝 +15 金幣。",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.92m, FirstTurnDrawPenalty = 1, PlayerSecondTurnBonusDraw = 2, VictoryBonusGold = 15 },
                benefitSummary: "第 2 回合抽 +2 牌、戰勝 +15 金"),
            Tier("originium_fatigue_2", "originium_fatigue", "源石環境：乏力 II",
                "玩家攻擊降低 15% 且第 1 回合抽牌 -2。【正收益】第 2 回合額外抽 +2 張牌，且戰勝 +28 金幣。",
                ContractCategory.PlayerLimit, 2, 290,
                new() { PlayerAttackMultiplier = 0.85m, FirstTurnDrawPenalty = 2, PlayerSecondTurnBonusDraw = 2, VictoryBonusGold = 28 },
                benefitSummary: "第 2 回合抽 +2 牌、戰勝 +28 金")
        ]),

        BuildFamily("originium_degrade", "源石環境：分解", "雙面刃：開場易傷降甲，但首回合額外回能並附戰後治療", ContractCategory.PlayerLimit,
        [
            Tier("originium_degrade_1", "originium_degrade", "源石環境：分解 I",
                "玩家格擋降低 10% 且開場獲 1 層易傷。【雙面刃收益】第 1 回合全隊額外 +1 能量，且戰勝回復 +5 HP！",
                ContractCategory.PlayerLimit, 1, 130,
                new() { PlayerBlockMultiplier = 0.90m, PlayerStartPowers = [new(typeof(VulnerablePower), 1)], PlayerFirstTurnBonusEnergy = 1, VictoryBonusHeal = 5 },
                benefitSummary: "首回合 +1 能量、戰勝 +5 HP"),
            Tier("originium_degrade_2", "originium_degrade", "源石環境：分解 II",
                "玩家格擋降低 20% 且開場獲 2 層易傷。【雙面刃收益】第 1 回合全隊額外 +1 能量，且戰勝回復 +9 HP！",
                ContractCategory.PlayerLimit, 2, 300,
                new() { PlayerBlockMultiplier = 0.80m, PlayerStartPowers = [new(typeof(VulnerablePower), 2)], PlayerFirstTurnBonusEnergy = 1, VictoryBonusHeal = 9 },
                benefitSummary: "首回合 +1 能量、戰勝 +9 HP")
        ]),

        BuildFamily("deep_infiltration", "目標：深度滲透", "節奏雙面刃：首回合延緩啟動，但第 2 回合爆發充能", ContractCategory.PlayerLimit,
        [
            Tier("deep_infiltration_1", "deep_infiltration", "目標：深度滲透 I",
                "第 1 回合全隊失去 1 點能量。【雙面刃收益】第 2 回合開始全隊額外獲得 +1 點能量並多抽 1 張牌！",
                ContractCategory.PlayerLimit, 1, 130,
                new() { FirstTurnEnergyPenalty = 1, PlayerSecondTurnBonusEnergy = 1, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合爆發 +1 能量、+1 抽牌"),
            Tier("deep_infiltration_2", "deep_infiltration", "目標：深度滲透 II",
                "第 1 與第 4 回合全隊各失去 1 點能量。【雙面刃收益】第 2 回合開始全隊額外獲得 +2 點能量並多抽 1 張牌！",
                ContractCategory.PlayerLimit, 2, 290,
                new() { FirstTurnEnergyPenalty = 1, FourthTurnEnergyPenalty = 1, PlayerSecondTurnBonusEnergy = 2, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合爆發 +2 能量、+1 抽牌")
        ]),

        BuildFamily("strategic_dispatch", "目標：戰略調度", "雙面刃：限制疊能力／刷技能次數，但全面提升攻擊輸出", ContractCategory.PlayerLimit,
        [
            Tier("strategic_dispatch_1", "strategic_dispatch", "目標：戰略調度 I",
                "每回合最多打出 2 張能力牌（Power）。【雙面刃收益】全體玩家攻擊傷害 +10%！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { MaxPowerCardsPerTurn = 2, PlayerAttackMultiplier = 1.10m },
                benefitSummary: "全隊攻擊傷害 +10%"),
            Tier("strategic_dispatch_2", "strategic_dispatch", "目標：戰略調度 II",
                "每回合最多打出 2 張能力牌與 5 張技能牌。【雙面刃收益】全體玩家攻擊傷害 +18%！",
                ContractCategory.PlayerLimit, 2, 270,
                new() { MaxPowerCardsPerTurn = 2, MaxSkillCardsPerTurn = 5, PlayerAttackMultiplier = 1.18m },
                benefitSummary: "全隊攻擊傷害 +18%")
        ]),

        BuildFamily("covert_ops", "目標：隱秘行動", "節奏雙面刃：首回合藏鋒少抽，第 2 回合大爆發抽牌", ContractCategory.PlayerLimit,
        [
            Tier("covert_ops_1", "covert_ops", "目標：隱秘行動 I",
                "戰鬥第 1 回合抽牌 -1。【雙面刃收益】第 2 回合全隊額外抽 +2 張牌！",
                ContractCategory.PlayerLimit, 1, 100,
                new() { FirstTurnDrawPenalty = 1, PlayerSecondTurnBonusDraw = 2 },
                benefitSummary: "第 2 回合額外抽 +2 張牌"),
            Tier("covert_ops_2", "covert_ops", "目標：隱秘行動 II",
                "戰鬥第 1 回合抽牌 -2。【雙面刃收益】第 2 回合全隊額外抽 +3 張牌！",
                ContractCategory.PlayerLimit, 2, 240,
                new() { FirstTurnDrawPenalty = 2, PlayerSecondTurnBonusDraw = 3 },
                benefitSummary: "第 2 回合額外抽 +3 張牌")
        ]),

        BuildFamily("heal_reduce", "目標：醫療封鎖", "雙面刃：治療效率降低，但換取更厚實的戰鬥格擋護盾", ContractCategory.PlayerLimit,
        [
            Tier("heal_reduce_1", "heal_reduce", "目標：醫療封鎖 I",
                "營火與戰鬥中的所有治療降低 15%。【雙面刃收益】全體玩家格擋值提升 +12%！",
                ContractCategory.PlayerLimit, 1, 100,
                new() { HealMultiplier = 0.85m, PlayerBlockMultiplier = 1.12m },
                benefitSummary: "棄療換盾：全隊格擋 +12%"),
            Tier("heal_reduce_2", "heal_reduce", "目標：醫療封鎖 II",
                "營火與戰鬥中的所有治療降低 25%。【雙面刃收益】全體玩家格擋值提升 +20%！",
                ContractCategory.PlayerLimit, 2, 230,
                new() { HealMultiplier = 0.75m, PlayerBlockMultiplier = 1.20m },
                benefitSummary: "棄療換盾：全隊格擋 +20%"),
            Tier("heal_reduce_3", "heal_reduce", "目標：醫療封鎖 III",
                "營火與戰鬥中的所有治療降低 40%。【雙面刃收益】全體玩家格擋值提升 +30%！",
                ContractCategory.PlayerLimit, 3, 440,
                new() { HealMultiplier = 0.60m, PlayerBlockMultiplier = 1.30m },
                benefitSummary: "棄療換盾：全隊格擋 +30%")
        ]),

        // === 3. 經濟緊縮類（全數補齊補償與資源交換收益） ===
        BuildFamily("nutritious_ration", "目標：營養工作餐", "高正回饋詞條：大幅強化敵人血量，但戰勝後全隊高額回血與金幣", ContractCategory.Economy,
        [
            Tier("nutritious_ration_1", "nutritious_ration", "目標：營養工作餐 I",
                "所有敵人最大生命額外 +18%；【高正收益】每場戰鬥勝利後，全體玩家額外回復 6 點生命並獲得 +15 金幣！",
                ContractCategory.Economy, 1, 130,
                new() { EnemyHpBonus = 0.18m, NutritiousVictoryHeal = 6, NutritiousVictoryGold = 15 },
                benefitSummary: "戰勝全隊 +6 HP、+15 金幣"),
            Tier("nutritious_ration_2", "nutritious_ration", "目標：營養工作餐 II",
                "所有敵人最大生命額外 +32%；【高正收益】每場戰鬥勝利後，全體玩家額外回復 10 點生命並獲得 +30 金幣！",
                ContractCategory.Economy, 2, 290,
                new() { EnemyHpBonus = 0.32m, NutritiousVictoryHeal = 10, NutritiousVictoryGold = 30 },
                benefitSummary: "戰勝全隊 +10 HP、+30 金幣")
        ]),

        BuildFamily("shop_tax", "目標：物資管制", "戰備補償：商店變貴，但改發前線開戰護甲與戰勝補給回血", ContractCategory.Economy,
        [
            Tier("shop_tax_1", "shop_tax", "目標：物資管制 I",
                "商店商品價格 +15%。【正收益】每場開戰全隊獲得 +5 護甲，戰勝回復 +4 HP。",
                ContractCategory.Economy, 1, 100,
                new() { ShopPriceMultiplier = 1.15m, PlayerCombatStartBonusBlock = 5, VictoryBonusHeal = 4 },
                benefitSummary: "開戰 +5 護甲、戰勝 +4 HP"),
            Tier("shop_tax_2", "shop_tax", "目標：物資管制 II",
                "商店商品價格 +30%。【正收益】每場開戰全隊獲得 +9 護甲，戰勝回復 +7 HP。",
                ContractCategory.Economy, 2, 220,
                new() { ShopPriceMultiplier = 1.30m, PlayerCombatStartBonusBlock = 9, VictoryBonusHeal = 7 },
                benefitSummary: "開戰 +9 護甲、戰勝 +7 HP"),
            Tier("shop_tax_3", "shop_tax", "目標：物資管制 III",
                "商店商品價格 +45%。【正收益】每場開戰全隊獲得 +14 護甲，戰勝回復 +10 HP。",
                ContractCategory.Economy, 3, 420,
                new() { ShopPriceMultiplier = 1.45m, PlayerCombatStartBonusBlock = 14, VictoryBonusHeal = 10 },
                benefitSummary: "開戰 +14 護甲、戰勝 +10 HP")
        ]),

        BuildFamily("gold_cut", "目標：預算緊縮", "戰備補償：金幣收入縮減，但開戰額外過牌並附戰勝續航", ContractCategory.Economy,
        [
            Tier("gold_cut_1", "gold_cut", "目標：預算緊縮 I",
                "獲得金幣減少 15%。【正收益】首回合全隊多抽 1 張牌，且戰勝回復 +4 HP。",
                ContractCategory.Economy, 1, 100,
                new() { GoldMultiplier = 0.85m, PlayerFirstTurnBonusDraw = 1, VictoryBonusHeal = 4 },
                benefitSummary: "首回合抽 +1 牌、戰勝 +4 HP"),
            Tier("gold_cut_2", "gold_cut", "目標：預算緊縮 II",
                "獲得金幣減少 25%。【正收益】首回合全隊多抽 1 張牌，且戰勝回復 +7 HP。",
                ContractCategory.Economy, 2, 230,
                new() { GoldMultiplier = 0.75m, PlayerFirstTurnBonusDraw = 1, VictoryBonusHeal = 7 },
                benefitSummary: "首回合抽 +1 牌、戰勝 +7 HP"),
            Tier("gold_cut_3", "gold_cut", "目標：預算緊縮 III",
                "獲得金幣減少 38%。【正收益】首回合全隊多抽 2 張牌，且戰勝回復 +10 HP。",
                ContractCategory.Economy, 3, 430,
                new() { GoldMultiplier = 0.62m, PlayerFirstTurnBonusDraw = 2, VictoryBonusHeal = 10 },
                benefitSummary: "首回合抽 +2 牌、戰勝 +10 HP")
        ]),

        BuildFamily("reward_card_cut", "目標：情報封鎖", "雙面刃：戰利品選牌減少，改為發放高額戰勝現金賞金", ContractCategory.Economy,
        [
            Tier("reward_card_cut_2", "reward_card_cut", "目標：情報封鎖 II",
                "戰後卡牌獎勵選項 -1（至少 1 張）。【雙面刃收益】每場戰勝額外獲得 +22 金幣！",
                ContractCategory.Economy, 2, 260,
                new() { RewardCardReduction = 1, VictoryBonusGold = 22 },
                benefitSummary: "戰勝額外金幣 +22"),
            Tier("reward_card_cut_3", "reward_card_cut", "目標：情報封鎖 III",
                "戰後卡牌獎勵選項 -2（至少 1 張）。【雙面刃收益】每場戰勝額外獲得 +40 金幣！",
                ContractCategory.Economy, 3, 480,
                new() { RewardCardReduction = 2, VictoryBonusGold = 40 },
                benefitSummary: "戰勝額外金幣 +40")
        ]),

        // === 4. 特殊規則類 ===
        BuildFamily("rugged_terrain", "環境：險峻地勢", "手牌空間解謎＋正回饋：每回合塞入【險峻地塊】，推至最左或最右即消耗補甲", ContractCategory.SpecialRule,
        [
            Tier("rugged_terrain_1", "rugged_terrain", "環境：險峻地勢 I",
                "每回合於手牌隨機位置塞入 1 張【險峻地塊】（不可打出、保留）。位於手牌最左或最右時自動消耗並賦予玩家 2 點護甲！",
                ContractCategory.SpecialRule, 1, 150,
                new() { RuggedTerrainPerTurn = 1 },
                benefitSummary: "地塊推至邊界自動消耗並 +2 護甲"),
            Tier("rugged_terrain_2", "rugged_terrain", "環境：險峻地勢 II",
                "每回合於手牌隨機位置塞入 1 張【險峻地塊】（第 1、4、7...回合額外多塞 1 張）。位於手牌最左或最右時自動消耗並賦予玩家 2 點護甲！",
                ContractCategory.SpecialRule, 2, 330,
                new() { RuggedTerrainPerTurn = 1, RuggedTerrainExtraCycleBonus = 1 },
                benefitSummary: "每消耗 1 張地塊即獲得 +2 護甲")
        ], PreviewIconFile: "power_terrain.png"),

        BuildFamily("piercing_bolts", "目標：穿甲弩箭", "可破解＋正回饋：敵方攻擊穿透部分格擋，但高單傷反擊可補甲", ContractCategory.SpecialRule,
        [
            Tier("piercing_bolts_1", "piercing_bolts", "目標：穿甲弩箭 I",
                "全體敵人開場獲【穿甲弩箭 15%】：被擋傷害的 15% 穿透扣血；【正收益】玩家單次攻擊 ≥15 傷害時獲得 3 點護甲！",
                ContractCategory.SpecialRule, 1, 150,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 15)] },
                benefitSummary: "單傷 ≥15 反擊時 +3 護甲"),
            Tier("piercing_bolts_2", "piercing_bolts", "目標：穿甲弩箭 II",
                "全體敵人開場獲【穿甲弩箭 25%】：被擋傷害的 25% 穿透扣血；【正收益】玩家單次攻擊 ≥15 傷害時獲得 5 點護甲！",
                ContractCategory.SpecialRule, 2, 340,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 25)] },
                benefitSummary: "單傷 ≥15 反擊時 +5 護甲")
        ], PreviewIconFile: "power_piercing.png"),

        BuildFamily("low_visibility", "環境：低能見度", "雙面刃：隱藏敵方意圖，但大幅強化我方防禦與戰後回復", ContractCategory.SpecialRule,
        [
            Tier("low_visibility_3", "low_visibility", "環境：低能見度 III",
                "隱藏所有敵人的行動意圖（顯示為 ?）。【雙面刃收益】全隊格擋值 +25%，且每場戰勝額外回復 +8 HP！",
                ContractCategory.SpecialRule, 3, 560,
                new() { HideEnemyIntents = true, PlayerBlockMultiplier = 1.25m, VictoryBonusHeal = 8 },
                benefitSummary: "全隊格擋 +25%、戰勝 +8 HP")
        ]),

        BuildFamily("inefficiency", "目標：效率低下", "雙面刃：洗牌塞入【暈眩】，但每次洗牌立刻抽牌並回復能量", ContractCategory.SpecialRule,
        [
            Tier("inefficiency_1", "inefficiency", "目標：效率低下 I",
                "洗牌時往棄牌堆加入 1 張【暈眩】。【雙面刃收益】每次洗牌立刻抽 1 張牌並回復 +1 能量！",
                ContractCategory.SpecialRule, 1, 130,
                new() { ShuffleDazedCount = 1, ShuffleBonusDraw = 1, ShuffleBonusEnergy = 1 },
                benefitSummary: "洗牌立刻抽 +1 牌、回 +1 能量"),
            Tier("inefficiency_2", "inefficiency", "目標：效率低下 II",
                "洗牌時往棄牌堆加入 2 張【暈眩】。【雙面刃收益】每次洗牌立刻抽 2 張牌並回復 +1 能量！",
                ContractCategory.SpecialRule, 2, 300,
                new() { ShuffleDazedCount = 2, ShuffleBonusDraw = 2, ShuffleBonusEnergy = 1 },
                benefitSummary: "洗牌立刻抽 +2 牌、回 +1 能量")
        ]),

        BuildFamily("card_play_cap", "環境：交戰區", "雙面刃：限制單回合出牌張數，但單張攻擊傷害大幅強化（重牌流）", ContractCategory.SpecialRule,
        [
            Tier("card_play_cap_1", "card_play_cap", "環境：交戰區 I",
                "每回合最多打出 10 張牌。【雙面刃收益】全體玩家攻擊傷害 +8%！",
                ContractCategory.SpecialRule, 1, 130,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 10)], PlayerAttackMultiplier = 1.08m },
                benefitSummary: "重牌紅利：全隊攻擊 +8%"),
            Tier("card_play_cap_2", "card_play_cap", "環境：交戰區 II",
                "每回合最多打出 8 張牌。【雙面刃收益】全體玩家攻擊傷害 +14%！",
                ContractCategory.SpecialRule, 2, 300,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 8)], PlayerAttackMultiplier = 1.14m },
                benefitSummary: "重牌紅利：全隊攻擊 +14%"),
            Tier("card_play_cap_3", "card_play_cap", "環境：交戰區 III",
                "每回合最多打出 6 張牌。【雙面刃收益】全體玩家攻擊傷害 +22%！",
                ContractCategory.SpecialRule, 3, 550,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 6)], PlayerAttackMultiplier = 1.22m },
                benefitSummary: "重牌紅利：全隊攻擊 +22%")
        ], PreviewIconFile: "power_card_cap.png"),

        BuildFamily("last_line", "目標：最後防線", "雙面刃防線檢定：被破甲會強化敵人，但每回合自動補給防線護甲", ContractCategory.SpecialRule,
        [
            Tier("last_line_2", "last_line", "目標：最後防線 II",
                "受敵方破甲傷害時所有存活敵人 +1 力量。【雙面刃收益】全體玩家每回合開始自動獲得 +5 護甲！",
                ContractCategory.SpecialRule, 2, 290,
                new() { LastLinePenaltyStrength = 1, PlayerTurnStartBonusBlock = 5 },
                benefitSummary: "每回合開始全隊自動 +5 護甲"),
            Tier("last_line_3", "last_line", "目標：最後防線 III",
                "受敵方破甲傷害時所有存活敵人 +1 力量與 4 × 人數 護甲。【雙面刃收益】全體玩家每回合開始自動獲得 +8 護甲！",
                ContractCategory.SpecialRule, 3, 540,
                new() { LastLinePenaltyStrength = 1, LastLinePenaltyBlock = 4, PlayerTurnStartBonusBlock = 8 },
                benefitSummary: "每回合開始全隊自動 +8 護甲")
        ]),

        BuildFamily("enemy_multihit", "目標：反集群", "雙面刃：敵方多段連擊段數增加，但我方開場自動披上荊棘反傷", ContractCategory.SpecialRule,
        [
            Tier("enemy_multihit_1", "enemy_multihit", "目標：反集群 I",
                "敵人多段攻擊段數 +1。【雙面刃收益】全體玩家開場獲得 2 層荊棘（反制連擊）！",
                ContractCategory.SpecialRule, 1, 190,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)], PlayerStartPowers = [new(typeof(ThornsPower), 2)] },
                benefitSummary: "開戰全隊獲 2 層荊棘反傷"),
            Tier("enemy_multihit_2", "enemy_multihit", "目標：反集群 II",
                "敵人多段攻擊段數 +2。【雙面刃收益】全體玩家開場獲得 4 層荊棘（反制連擊）！",
                ContractCategory.SpecialRule, 2, 420,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 2)], PlayerStartPowers = [new(typeof(ThornsPower), 4)] },
                benefitSummary: "開戰全隊獲 4 層荊棘反傷")
        ], PreviewIconFile: "power_multi_hit.png"),

        BuildFamily("enemy_artifact", "目標：抗性塗層", "雙面刃：敵我雙方開戰同時獲得人工製品免疫負面狀態", ContractCategory.SpecialRule,
        [
            Tier("enemy_artifact_1", "enemy_artifact", "目標：抗性塗層 I",
                "開戰全體敵人獲 1 層人工製品。【雙面刃收益】全體玩家開戰同時獲得 1 層人工製品！",
                ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 1)], PlayerStartPowers = [new(typeof(ArtifactPower), 1)] },
                benefitSummary: "開戰全隊同步 +1 人工製品"),
            Tier("enemy_artifact_2", "enemy_artifact", "目標：抗性塗層 II",
                "開戰全體敵人獲 2 層人工製品。【雙面刃收益】全體玩家開戰同時獲得 2 層人工製品！",
                ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 2)], PlayerStartPowers = [new(typeof(ArtifactPower), 2)] },
                benefitSummary: "開戰全隊同步 +2 人工製品")
        ]),

        BuildFamily("enemy_thorns", "目標：荊棘裝甲", "戰備補償：敵人開場獲荊棘反傷，但我方開局加盾並附戰勝賞金", ContractCategory.SpecialRule,
        [
            Tier("enemy_thorns_1", "enemy_thorns", "目標：荊棘裝甲 I",
                "開戰全體敵人獲 1 層荊棘。【正收益】全體玩家開戰 +8 護甲，且戰勝額外獲得 +12 金幣。",
                ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 1)], PlayerCombatStartBonusBlock = 8, VictoryBonusGold = 12 },
                benefitSummary: "開戰 +8 護甲、戰勝 +12 金幣"),
            Tier("enemy_thorns_2", "enemy_thorns", "目標：荊棘裝甲 II",
                "開戰全體敵人獲 2 層荊棘。【正收益】全體玩家開戰 +14 護甲，且戰勝額外獲得 +22 金幣。",
                ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 2)], PlayerCombatStartBonusBlock = 14, VictoryBonusGold = 22 },
                benefitSummary: "開戰 +14 護甲、戰勝 +22 金幣")
        ]),

        BuildFamily("enemy_bloodthirst", "目標：嗜血反撲", "雙面刃：敵人破甲吸血，但我方戰勝後同樣奪取回血續航", ContractCategory.SpecialRule,
        [
            Tier("enemy_bloodthirst_1", "enemy_bloodthirst", "目標：嗜血反撲 I",
                "敵人獲【嗜血反撲 35%】（破甲回血 35%）。【正收益】每場戰勝後全體玩家額外回復 +5 HP！",
                ContractCategory.SpecialRule, 1, 140,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 35)], VictoryBonusHeal = 5 },
                benefitSummary: "戰勝全隊回復 +5 HP"),
            Tier("enemy_bloodthirst_2", "enemy_bloodthirst", "目標：嗜血反撲 II",
                "敵人獲【嗜血反撲 70%】（破甲回血 70%）。【正收益】每場戰勝後全體玩家額外回復 +9 HP！",
                ContractCategory.SpecialRule, 2, 300,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 70)], VictoryBonusHeal = 9 },
                benefitSummary: "戰勝全隊回復 +9 HP")
        ], PreviewIconFile: "power_bloodthirst.png"),

        BuildFamily("mutual_multihit", "協定：雙向過載", "雙面刃：敵我雙方同時獲得多段攻擊增段（高爽感互拚局）", ContractCategory.SpecialRule,
        [
            Tier("mutual_multihit_1", "mutual_multihit", "協定：雙向過載 I",
                "開戰敵我雙方皆獲得 1 層【連擊過載】（多段攻擊段數 +1）。",
                ContractCategory.SpecialRule, 1, 120,
                new()
                {
                    EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)],
                    PlayerStartPowers = [new(typeof(MultiHitOverloadPower), 1)]
                },
                benefitSummary: "我方多段攻擊同步 +1 段"),
            Tier("mutual_multihit_2", "mutual_multihit", "協定：雙向過載 II",
                "開戰敵我雙方皆獲得 2 層【連擊過載】（多段攻擊段數 +2）。",
                ContractCategory.SpecialRule, 2, 250,
                new()
                {
                    EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 2)],
                    PlayerStartPowers = [new(typeof(MultiHitOverloadPower), 2)]
                },
                benefitSummary: "我方多段攻擊同步 +2 段")
        ], PreviewIconFile: "power_multi_hit.png"),

        // === 5. 多人專屬詞條類（僅在 2 人以上聯機局抽出） ===
        BuildFamily("mp_focus_hunt", "協同：獵殺標記", "多人雙面刃：敵怪集火主坦並轉移隊友護甲，被標記者每回合獲能量與抽牌", ContractCategory.Multiplayer,
        [
            Tier("mp_focus_hunt_1", "mp_focus_hunt", "協同：獵殺標記 I",
                "每回合輪換標記 1 人【獵殺標記】：全體敵怪集火目標（原傷 × 存活人數 × 70%），隊友護甲轉移保護；陣亡則敵方 +3 力量與 12 × 人數 護甲。【雙面刃收益】被標記主坦每回合額外 +1 能量並多抽 1 張牌！",
                ContractCategory.Multiplayer, 1, 210,
                new()
                {
                    EnableFocusHunt = true,
                    FocusHuntDamageMultiplier = 0.70m,
                    FocusHuntDeathEnemyStrength = 3,
                    FocusHuntDeathEnemyBlock = 12,
                    FocusHuntTargetBonusEnergy = 1,
                    FocusHuntTargetBonusDraw = 1
                },
                benefitSummary: "被標記主坦：每回合 +1 能量、+1 抽牌"),
            Tier("mp_focus_hunt_2", "mp_focus_hunt", "協同：獵殺標記 II",
                "每回合輪換標記 1 人【獵殺標記】：全體敵怪集火目標（原傷 × 存活人數 × 80%），隊友護甲轉移保護；陣亡則敵方 +5 力量與 20 × 人數 護甲。【雙面刃收益】被標記主坦每回合額外 +1 能量並多抽 2 張牌！",
                ContractCategory.Multiplayer, 2, 450,
                new()
                {
                    EnableFocusHunt = true,
                    FocusHuntDamageMultiplier = 0.80m,
                    FocusHuntDeathEnemyStrength = 5,
                    FocusHuntDeathEnemyBlock = 20,
                    FocusHuntTargetBonusEnergy = 1,
                    FocusHuntTargetBonusDraw = 2
                },
                benefitSummary: "被標記主坦：每回合 +1 能量、+2 抽牌")
        ], PreviewIconFile: "power_hunted.png", MultiplayerOnly: true),

        BuildFamily("mp_fate_chain", "協同：命運鎖鏈", "多人雙面刃：破甲傷害連帶分攤，但全隊每回合共享聯合護盾", ContractCategory.Multiplayer,
        [
            Tier("mp_fate_chain_1", "mp_fate_chain", "協同：命運鎖鏈 I",
                "開戰全隊獲【命運鎖鏈 20%】：破甲傷害連帶波及隊友 20%。【雙面刃收益】每回合開始全隊每人獲得 +5 聯合護盾！",
                ContractCategory.Multiplayer, 1, 190,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 20)], PlayerTurnStartBonusBlock = 5 },
                benefitSummary: "每回合全隊每人 +5 聯合護盾"),
            Tier("mp_fate_chain_2", "mp_fate_chain", "協同：命運鎖鏈 II",
                "開戰全隊獲【命運鎖鏈 35%】：破甲傷害連帶波及隊友 35%。【雙面刃收益】每回合開始全隊每人獲得 +8 聯合護盾！",
                ContractCategory.Multiplayer, 2, 420,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 35)], PlayerTurnStartBonusBlock = 8 },
                benefitSummary: "每回合全隊每人 +8 聯合護盾")
        ], PreviewIconFile: "power_fate_chain.png", MultiplayerOnly: true),

        BuildFamily("mp_death_frenzy", "協同：陣亡狂潮", "多人雙面刃：隊友陣亡觸發敵方狂暴，但全員生還通關獲豐厚獎金與補血", ContractCategory.Multiplayer,
        [
            Tier("mp_death_frenzy_1", "mp_death_frenzy", "協同：陣亡狂潮 I",
                "任一隊友陣亡時敵人回血 20% 並 +2 力量。【雙面刃收益】全員存活贏得戰鬥時，全隊獲得 +25 金幣與回復 +5 HP！",
                ContractCategory.Multiplayer, 1, 170,
                new()
                {
                    TeammateDeathEnemyHealFraction = 0.20m,
                    TeammateDeathEnemyStrength = 2,
                    SurvivalVictoryBonusGold = 25,
                    SurvivalVictoryBonusHeal = 5
                },
                benefitSummary: "全員生還通關：+25 金幣、+5 HP"),
            Tier("mp_death_frenzy_2", "mp_death_frenzy", "協同：陣亡狂潮 II",
                "任一隊友陣亡時敵人回血 30% 並 +4 力量。【雙面刃收益】全員存活贏得戰鬥時，全隊獲得 +45 金幣與回復 +7 HP！",
                ContractCategory.Multiplayer, 2, 390,
                new()
                {
                    TeammateDeathEnemyHealFraction = 0.30m,
                    TeammateDeathEnemyStrength = 4,
                    SurvivalVictoryBonusGold = 45,
                    SurvivalVictoryBonusHeal = 7
                },
                benefitSummary: "全員生還通關：+45 金幣、+7 HP")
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
        ContractSignupReward? signupReward = null,
        string? benefitSummary = null) =>
        new(id, familyId, name, desc, category, riskLevel, scorePoints, effects, signupReward, benefitSummary);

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
    public int SchemaVersion { get; set; } = 5;
    public List<string> SelectedTagIds { get; set; } = [];
    public int SkippedCount { get; set; }
    public int LastProcessedMilestone { get; set; }
    public int PendingMilestone { get; set; }
    public List<string> PendingOfferFamilyIds { get; set; } = [];
    public Dictionary<string, int> PendingOfferTierIndices { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> PendingVotes { get; set; } = new(StringComparer.Ordinal);
    public bool SupportFundingGoldGranted { get; set; }

    /// <summary>每位玩家各自持有的集成戰略收藏品 ID 清單（key = player.NetId.ToString()）。</summary>
    public Dictionary<string, List<string>> PlayerCollectibles { get; set; } = new(StringComparer.Ordinal);

    /// <summary>每位玩家已完成的收藏品三選一次數（key = player.NetId.ToString()）。</summary>
    public Dictionary<string, int> PlayerCollectibleClaimedCount { get; set; } = new(StringComparer.Ordinal);

    public void Normalize()
    {
        if (SchemaVersion <= 0) SchemaVersion = 5;
        SelectedTagIds ??= [];
        PendingOfferFamilyIds ??= [];
        PendingOfferTierIndices ??= new(StringComparer.Ordinal);
        PendingVotes ??= new(StringComparer.Ordinal);
        PlayerCollectibles ??= new(StringComparer.Ordinal);
        PlayerCollectibleClaimedCount ??= new(StringComparer.Ordinal);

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

        var cleanTierIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string fid in PendingOfferFamilyIds)
        {
            int rawIdx = PendingOfferTierIndices.TryGetValue(fid, out int stored) ? stored : 0;
            cleanTierIndices[fid] = ContractVoteEngine.ClampTierIndex(fid, rawIdx);
        }
        PendingOfferTierIndices = cleanTierIndices;

        var cleanVotes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string pKey, string choice) in PendingVotes)
        {
            if (!string.IsNullOrWhiteSpace(pKey) && ContractVoteEngine.IsValidChoice(choice, PendingOfferFamilyIds))
            {
                cleanVotes[pKey] = choice;
            }
        }
        PendingVotes = cleanVotes;

        var cleanCollectibles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((string key, List<string>? list) in PlayerCollectibles)
        {
            if (string.IsNullOrWhiteSpace(key) || list == null) continue;
            cleanCollectibles[key] = list
                .Where(cid => !string.IsNullOrWhiteSpace(cid) && CollectibleCatalog.TryGet(cid, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
        PlayerCollectibles = cleanCollectibles;

        var cleanClaimed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string key, int cnt) in PlayerCollectibleClaimedCount)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            int owned = PlayerCollectibles.TryGetValue(key, out List<string>? ownedList) ? ownedList.Count : 0;
            cleanClaimed[key] = Math.Max(Math.Max(0, cnt), owned);
        }
        foreach ((string key, List<string> ownedList) in PlayerCollectibles)
        {
            if (!cleanClaimed.ContainsKey(key))
            {
                cleanClaimed[key] = ownedList.Count;
            }
        }
        PlayerCollectibleClaimedCount = cleanClaimed;

        if (SkippedCount < 0) SkippedCount = 0;
        if (LastProcessedMilestone < 0) LastProcessedMilestone = 0;
        if (PendingMilestone < 0) PendingMilestone = 0;
    }

    public static string PlayerKey(ulong netId) => netId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public IReadOnlyList<string> GetPlayerCollectibleIds(ulong netId)
    {
        string key = PlayerKey(netId);
        return PlayerCollectibles.TryGetValue(key, out List<string>? list) ? list : Array.Empty<string>();
    }

    public CollectibleAggregate GetPlayerCollectibles(ulong netId) =>
        CollectibleCatalog.Aggregate(GetPlayerCollectibleIds(netId));

    public int GetTotalUnlockedCollectiblePicks() =>
        Math.Max(0, TotalRiskLevel / CollectibleCatalog.RiskPerCollectible);

    public int GetPendingCollectiblePicks(ulong netId)
    {
        string key = PlayerKey(netId);
        int claimed = PlayerCollectibleClaimedCount.TryGetValue(key, out int c) ? c : 0;
        int owned = PlayerCollectibles.TryGetValue(key, out List<string>? list) ? list.Count : 0;
        if (owned >= CollectibleCatalog.All.Count)
        {
            return 0;
        }

        return Math.Max(0, GetTotalUnlockedCollectiblePicks() - Math.Max(claimed, owned));
    }

    public int GetNextCollectibleProgress() =>
        TotalRiskLevel % CollectibleCatalog.RiskPerCollectible;

    public bool TryRecordPlayerCollectible(ulong netId, string? collectibleId)
    {
        string key = PlayerKey(netId);
        if (!PlayerCollectibles.TryGetValue(key, out List<string>? list))
        {
            list = [];
            PlayerCollectibles[key] = list;
        }

        int claimed = PlayerCollectibleClaimedCount.TryGetValue(key, out int c) ? c : list.Count;
        bool added = false;

        if (!string.IsNullOrWhiteSpace(collectibleId) &&
            CollectibleCatalog.TryGet(collectibleId, out _) &&
            !list.Contains(collectibleId, StringComparer.Ordinal))
        {
            list.Add(collectibleId);
            added = true;
        }

        PlayerCollectibleClaimedCount[key] = Math.Max(claimed + 1, list.Count);
        return added;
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
        Math.Clamp(ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.PlayerAttackMultiplier), 0.25m, 3.00m);

    [JsonIgnore]
    public decimal HealMultiplier =>
        Math.Clamp(ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.HealMultiplier), 0.20m, 2.50m);

    [JsonIgnore]
    public decimal PlayerBlockMultiplier =>
        Math.Clamp(ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.PlayerBlockMultiplier), 0.25m, 3.00m);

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

    // === 階段 2：風險與收益並存正回饋聚合屬性 ===
    [JsonIgnore]
    public int VictoryBonusGold => ActiveDefinitions.Sum(d => d.Effects.VictoryBonusGold);

    [JsonIgnore]
    public int VictoryBonusHeal => ActiveDefinitions.Sum(d => d.Effects.VictoryBonusHeal);

    [JsonIgnore]
    public int SurvivalVictoryBonusGold => ActiveDefinitions.Sum(d => d.Effects.SurvivalVictoryBonusGold);

    [JsonIgnore]
    public int SurvivalVictoryBonusHeal => ActiveDefinitions.Sum(d => d.Effects.SurvivalVictoryBonusHeal);

    [JsonIgnore]
    public decimal EarlyThreeTurnsPlayerAttackBonus => ActiveDefinitions.Sum(d => d.Effects.EarlyThreeTurnsPlayerAttackBonus);

    [JsonIgnore]
    public int PlayerCombatStartBonusBlock => ActiveDefinitions.Sum(d => d.Effects.PlayerCombatStartBonusBlock);

    [JsonIgnore]
    public int PlayerFirstTurnBonusDraw => ActiveDefinitions.Sum(d => d.Effects.PlayerFirstTurnBonusDraw);

    [JsonIgnore]
    public int PlayerFirstTurnBonusEnergy => ActiveDefinitions.Sum(d => d.Effects.PlayerFirstTurnBonusEnergy);

    [JsonIgnore]
    public int PlayerSecondTurnBonusDraw => ActiveDefinitions.Sum(d => d.Effects.PlayerSecondTurnBonusDraw);

    [JsonIgnore]
    public int PlayerSecondTurnBonusEnergy => ActiveDefinitions.Sum(d => d.Effects.PlayerSecondTurnBonusEnergy);

    [JsonIgnore]
    public int PlayerTurnStartBonusBlock => ActiveDefinitions.Sum(d => d.Effects.PlayerTurnStartBonusBlock);

    [JsonIgnore]
    public int ShuffleBonusDraw => ActiveDefinitions.Sum(d => d.Effects.ShuffleBonusDraw);

    [JsonIgnore]
    public int ShuffleBonusEnergy => ActiveDefinitions.Sum(d => d.Effects.ShuffleBonusEnergy);

    [JsonIgnore]
    public int EnemyBlockBrokenRewardBlock => ActiveDefinitions.Sum(d => d.Effects.EnemyBlockBrokenRewardBlock);

    [JsonIgnore]
    public int EnemyBlockBrokenRewardEnergy => ActiveDefinitions.Sum(d => d.Effects.EnemyBlockBrokenRewardEnergy);

    [JsonIgnore]
    public int FocusHuntTargetBonusEnergy => ActiveDefinitions.Sum(d => d.Effects.FocusHuntTargetBonusEnergy);

    [JsonIgnore]
    public int FocusHuntTargetBonusDraw => ActiveDefinitions.Sum(d => d.Effects.FocusHuntTargetBonusDraw);

    public void CopyFrom(ContractRunState other)
    {
        other.Normalize();
        SchemaVersion = other.SchemaVersion;
        SelectedTagIds = [.. other.SelectedTagIds];
        SkippedCount = other.SkippedCount;
        LastProcessedMilestone = other.LastProcessedMilestone;
        PendingMilestone = other.PendingMilestone;
        PendingOfferFamilyIds = [.. other.PendingOfferFamilyIds];
        PendingOfferTierIndices = new Dictionary<string, int>(other.PendingOfferTierIndices, StringComparer.Ordinal);
        PendingVotes = new Dictionary<string, string>(other.PendingVotes, StringComparer.Ordinal);
        SupportFundingGoldGranted = other.SupportFundingGoldGranted;

        PlayerCollectibles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((string k, List<string> v) in other.PlayerCollectibles)
        {
            PlayerCollectibles[k] = [.. v];
        }

        PlayerCollectibleClaimedCount = new Dictionary<string, int>(other.PlayerCollectibleClaimedCount, StringComparer.Ordinal);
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
