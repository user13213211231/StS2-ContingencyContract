using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace ActDifficultyScaler;

public enum ContractCategory
{
    DlcEnding,
    Apex,
    EnemyBuff,
    PlayerLimit,
    Economy,
    SpecialRule,
    Multiplayer
}

/// <summary>
/// 詞條來源分類（供遊戲內外圖鑑標註）：
/// - OfficialArknights：直接對應《明日方舟》危機合約／尖滅測試／全息模擬官方同名詞條
/// - ArknightsInspired：取材自《明日方舟》知名頭目／損傷／機制並進行尖塔化改編
/// - SpireOriginal：專為《殺戮尖塔 2》卡牌構築與多人聯機原創設計的詞條
/// </summary>
public enum ContractOriginKind
{
    OfficialArknights,
    ArknightsInspired,
    SpireOriginal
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
    public decimal EnemyBlockBonus { get; init; }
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

    /// <summary>源石環境：侵蝕 — 戰鬥中暫時降低玩家與敵方最大生命上限比例（敵方降幅較少，戰後恢復）。</summary>
    public decimal CombatMaxHpReductionFraction { get; init; }
    public decimal EnemyCombatMaxHpReductionFraction { get; init; }

    /// <summary>源石環境：神經損傷／深溟強化版 — 疊滿 3 次破甲命中時引爆的傷害、虛弱與脆弱層數（爆條附加單攻限制並當回合進 CD）。</summary>
    public int NervousImpairmentBurstDamage { get; init; }
    public int NervousImpairmentBurstWeak { get; init; }
    public int NervousImpairmentBurstFrail { get; init; }

    /// <summary>目標：戰略調度 — 每回合最多可打出的能力牌／技能牌數量（觸發限制時回能並抽牌）。</summary>
    public int MaxPowerCardsPerTurn { get; init; }
    public int MaxSkillCardsPerTurn { get; init; }
    public int StrategicDispatchTriggerEnergy { get; init; }
    public int StrategicDispatchTriggerDraw { get; init; }

    /// <summary>目標：效率低下 — 每次洗牌時往棄牌堆加入 N 張【暈眩（Dazed）】。</summary>
    public int ShuffleDazedCount { get; init; }

    /// <summary>環境：低能見度 — 隱藏所有敵人的行動意圖（顯示為 ?）。</summary>
    public bool HideEnemyIntents { get; init; }

    /// <summary>環境：險峻地勢 — 每回合隨機塞入 N 張保留且不可打出的【險峻地塊】，位於手牌最左或最右時自動消耗。</summary>
    public int RuggedTerrainPerTurn { get; init; }
    public int RuggedTerrainExtraCycleBonus { get; init; }

    /// <summary>復仇：火與鋼 — 每場戰鬥僅指定 1 隻核心敵人（血量最高者）獲得人工製品與火與鋼（避免小怪群全員鎖血）。</summary>
    public int FireAndSteelSingleTargetPercent { get; init; }

    /// <summary>自在：破桎而出 — 單一核心敵人第 2 回合起獲 40×人數持久護甲（回合結束不消失，未破每回合+3力，破甲後隔1回合再獲）。</summary>
    public int ApexZizaiSingleTargetBlock { get; init; }

    /// <summary>曼弗雷德：提卡茲新生 — 全體敵人每回合獲 50% 全傷閃避盾（1~2人 1層 / 3人+ 2層），破盾則下回合不恢復。</summary>
    public bool ManfredDodgeActive { get; init; }

    /// <summary>血騎士：沸血 — 每死去 1 名敵方友軍，其餘存活敵人獲得 +N 力量。</summary>
    public int EnemyDeathAllyStrength { get; init; }

    /// <summary>深溟：硬殼與利齒 — 敵方造成未被格擋（破甲）傷害時，攻擊者額外獲得 +N 層荊棘。</summary>
    public int EnemyUnblockedHitGainThorns { get; init; }

    /// <summary>霜星：永凍寒潮 — 單一核心敵人偶數回合獲 10×人數冰甲，破冰甲給全隊 1 層寒冷、破甲傷給目標 1 層寒冷（5 層轉凍結）。</summary>
    public int FrostNovaSingleTargetBlock { get; init; }

    /// <summary>愛國者：行軍姿態 — 單一核心敵人開戰擁 75% 免傷（每次受擊降 15%，每回合回升 15%）；半血後解除免傷轉毀滅姿態（+4 力、+25% 攻擊）。</summary>
    public int PatriotMarchSingleTargetPercent { get; init; }

    // === 探索者的銀凇止境 DLC：四大結局 Boss 終極協議 ===
    public bool SamiWillActive { get; init; }
    public bool SamiEntropyActive { get; init; }
    public bool SamiGardenerActive { get; init; }
    public bool SamiSandsActive { get; init; }

    /// <summary>目標：薩卡茲哨兵 — 多怪戰指定 1 隻敵人為哨兵，受傷未死立刻拉響警報令全體敵人獲力量與護甲。</summary>
    public int SarkazSentinelStrength { get; init; }
    public int SarkazSentinelBlock { get; init; }

    /// <summary>源石環境：凋亡損傷 — 破甲 3 次引爆傷害、2 層虛弱並使玩家下回合失去 1 點能量。</summary>
    public int NecrosisBurstDamage { get; init; }
    public int NecrosisBurstWeak { get; init; }

    /// <summary>目標：高能源石蟲 — 敵人死亡時自爆對全體玩家造成可格擋傷害。</summary>
    public int VolatileSlugDeathDamage { get; init; }

    /// <summary>尖滅測試：動力裝甲過載 — 每回合將全戰鬥牌組 N% 的牌附加【高壓鎖定】（每回合限打 2 張，打出使隨機敵人獲本回合 +10% 過載增傷）。</summary>
    public int MechaLockdownPercent { get; init; }

    /// <summary>源石環境：物理防護／法術防護 — 調整敵人承受攻擊傷害與非攻擊傷害倍率。</summary>
    public decimal EnemyAttackDamageTakenMultiplier { get; init; } = 1m;
    public decimal EnemyNonAttackDamageTakenMultiplier { get; init; } = 1m;

    /// <summary>目標：偏折力場 — 基礎層數與多人每額外 1 名玩家增加的層數（總次數耗盡即暈眩 1 回合）。</summary>
    public int DeflectionFieldBaseStacks { get; init; }
    public int DeflectionFieldPerExtraPlayer { get; init; }

    /// <summary>目標：戰場幽靈 — 多怪戰後排 1 隻敵人獲隱匿單體減傷比例（AOE 破隱並附 2 易傷）。</summary>
    public int BattlefieldGhostPercent { get; init; }

    /// <summary>環境：腐蝕氣體 — 玩家非攻擊傷害（毒／充能球／能力／藏品直傷）額外加成比例。</summary>
    public decimal PlayerNonAttackDamageBonusFraction { get; init; }

    /// <summary>目標：違約金 — 回合結束每 1 點未花能量給全體敵人補甲；花光能量（剩 0）下回合額外抽牌。</summary>
    public int BreachPenaltyEnemyBlockPerEnergy { get; init; }
    public int BreachPenaltyZeroEnergyBonusDraw { get; init; }

    /// <summary>源石環境：目的性侵蝕 — 打出能力牌時全體敵人獲甲與力量，玩家立刻回復能量。</summary>
    public int TargetedErosionEnemyBlock { get; init; }
    public int TargetedErosionEnemyStrength { get; init; }
    public int TargetedErosionPlayerEnergy { get; init; }

    /// <summary>目標：傳令兵指令 — 多怪戰隨機 1 隻敵人開全場光環，擊殺後令其餘敵人虛弱。</summary>
    public int HeraldAuraPercent { get; init; }

    /// <summary>目標：技術革新 — 指定 1 隻修復工程師每回合幫隊友回血補甲，擊殺後全隊奪取維修物資。</summary>
    public int RhineEngineerHealPercent { get; init; }

    /// <summary>目標：絕密作戰 — 卡牌獲得格擋固定 -N；但單卡原始格擋 ≥12（大盾）反而獲得 +N 重甲獎勵。</summary>
    public int TopSecretFlatBlockPenalty { get; init; }

    /// <summary>目標：營養工作餐 — 提高敵方血量，戰勝後給予全體玩家最大生命上限提升。</summary>
    public int NutritiousVictoryHeal { get; init; }
    public int NutritiousVictoryGold { get; init; }
    public int NutritiousVictoryMaxHp { get; init; }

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

    /// <summary>協同：火力輪換 — 每回合輪換 1 名主攻手（+PrimaryBonus），其餘支援位降攻（-SupportPenalty）。</summary>
    public decimal FireRotationPrimaryBonus { get; init; }
    public decimal FireRotationSupportPenalty { get; init; }

    /// <summary>協同：戰線連坐 — 任一玩家破甲時全敵獲力量（Lv.2 外加塞暈眩）；整回合全員 0 破甲則下回合全隊 +能量。</summary>
    public int SquadBreachEnemyStrength { get; init; }
    public int SquadBreachDazedCount { get; init; }
    public int SquadZeroBreachBonusEnergy { get; init; }

    /// <summary>協同：資源統籌 — 單人每回合最多打出 N 張牌；打滿上限時其他隊友回能＋抽牌。</summary>
    public int SharedLogisticsCardCap { get; init; }

    /// <summary>協同：盾陣聯防 — 玩家獲得護甲時，血量最低的其他存活隊友同步分得該比例護甲。</summary>
    public decimal PhalanxShareFraction { get; init; }

    /// <summary>協同：通訊干擾 — 隊友結束回合時，尚未結束回合的其他隊友立刻抽牌（Lv.2 外加全隊護甲）。</summary>
    public int CommsJamRelayDraw { get; init; }
    public int CommsJamRelayBlock { get; init; }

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
        ContractCategory.DlcEnding => "DLC 結局",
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
    bool IsApex = false,
    ContractOriginKind OriginKind = ContractOriginKind.OfficialArknights,
    bool SamiDlcOnly = false)
{
    public string CategoryLabel => Category switch
    {
        ContractCategory.DlcEnding => "DLC 結局",
        ContractCategory.Apex => "終極協議",
        ContractCategory.EnemyBuff => "敵方強化",
        ContractCategory.PlayerLimit => "玩家限制",
        ContractCategory.Economy => "經濟緊縮",
        ContractCategory.SpecialRule => "特殊規則",
        ContractCategory.Multiplayer => "多人專屬",
        _ => "其他"
    };

    public string OriginLabel => OriginKind switch
    {
        ContractOriginKind.OfficialArknights => "📘 方舟原作詞條",
        ContractOriginKind.ArknightsInspired => "🎭 方舟主題改編",
        ContractOriginKind.SpireOriginal => "✦ 尖塔原創詞條",
        _ => "✦ 尖塔原創詞條"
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
        BuildFamily("apex_fire_and_steel", "復仇：火與鋼", "CC#12 起源行動：每場指定 1 隻敵人成為紅刀菁英（半血狂暴減傷＋致命傷重生無敵）", ContractCategory.Apex,
        [
            Tier("apex_fire_and_steel_3", "apex_fire_and_steel", "復仇：火與鋼",
                "全體敵人最大生命 +20%，並於每場戰鬥指定 1 隻核心敵人獲得 1 層人工製品與【復仇：火與鋼】（小怪群不再全員鎖血）：半血以下立刻 +5 力量、回復 12% 最大生命並獲 35% 攻擊減傷；首次受到致命傷害時鎖血 1 點並觸發【重生無敵】（至玩家下回合開始免疫所有傷害，含回合結束傷害）。",
                ContractCategory.Apex, 3, 1100,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    FireAndSteelSingleTargetPercent = 35
                },
                new ContractSignupReward { Gold = 150, HealPercent = 0.25m })
        ], PreviewIconFile: "power_fire_steel.png", IsApex: true),

        BuildFamily("apex_zizai", "自在：破桎而出", "CC#7 松煙行動：每場指定 1 隻敵人第 2 回合蓄 20×人數 持久護甲（未破 +1 力，破甲隔 1 回合再獲）且有隊友時附加護甲意圖給全體友軍補甲", ContractCategory.Apex,
        [
            Tier("apex_zizai_3", "apex_zizai", "自在：破桎而出",
                "全體敵人最大生命 +25%，並於每場戰鬥指定 1 隻核心敵人獲得【破桎而出】：第 2 回合獲得 20 × 玩家人數 點持久護甲（回合結束時護甲不再消失）；護甲未被擊破時每回合結束獲得 +1 力量；擊破後隔 1 回合再次獲得護甲。此外，只要場上有其他存活敵方友軍，頭頂會附加護甲意圖並於敵方回合為所有存活友軍施加 15 × 玩家人數 點護甲！",
                ContractCategory.Apex, 3, 1050,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    ApexZizaiSingleTargetBlock = 20
                },
                new ContractSignupReward { RandomRelics = 1, HealPercent = 0.20m })
        ], PreviewIconFile: "power_zizai_shield.png", IsApex: true),

        BuildFamily("apex_manfred", "曼弗雷德：提卡茲新生", "CC#10 塵環行動：全體獲 50% 全傷閃避盾（1~2 人 1 層／3 人+ 2 層），當回合打破則下回合不恢復", ContractCategory.Apex,
        [
            Tier("apex_manfred_3", "apex_manfred", "曼弗雷德：提卡茲新生",
                "全體敵人最大生命 +25%、開場獲得 1 層人工製品與【軍事訓練】：每回合獲得 50% 閃避全部傷害的護盾（1~2 人為 1 層，3 人以上為 2 層；單張多段牌每段皆各自消耗 1 層）。若玩家回合結束時護盾已被打破，則下回合不恢復護盾，下下回合才重新獲得！",
                ContractCategory.Apex, 3, 1060,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyStartPowers = [new(typeof(ArtifactPower), 1)],
                    ManfredDodgeActive = true
                },
                new ContractSignupReward { RandomUpgrades = 2, Gold = 100 })
        ], PreviewIconFile: "power_military_training.png", IsApex: true),

        BuildFamily("apex_faust", "浮士德：蛇眼", "CC#3 燃灰／歷史合約：每第 3 回合發動紫箭蓄力狙擊（可提前留盾應對）", ContractCategory.Apex,
        [
            Tier("apex_faust_3", "apex_faust", "浮士德：蛇眼",
                "全體敵人最大生命 +20%、攻擊傷害 +10%，且開場獲得【蛇眼狙擊】：每第 3 回合敵方發動蓄力紫箭，該回合攻擊傷害倍率額外 ×1.5（仍受單下上限保護），破甲命中時附加 1 層易傷。",
                ContractCategory.Apex, 3, 950,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyAttackBonus = 0.10m,
                    EnemyStartPowers = [new(typeof(FaustSnipePower), 3)]
                },
                new ContractSignupReward { RandomRelics = 1, HealPercent = 0.20m })
        ], PreviewIconFile: "power_faust_snipe.png", IsApex: true),

        BuildFamily("apex_sarkaz_knights", "薩卡茲騎士：個人訓練", "CC#5 光譜行動：雙騎士護甲 +35%、單段重擊強化、破甲吸血，且每陣亡 1 名敵友其餘敵人 +3 力量", ContractCategory.Apex,
        [
            Tier("apex_sarkaz_knights_3", "apex_sarkaz_knights", "薩卡茲騎士：個人訓練",
                "全體敵人最大生命 +25%、攻擊傷害 +12%、獲得護甲提升 +35%，開場獲得【嗜血反撲 35%】與【騎士個人訓練】（單段重擊傷害額外 +30%）；且每當場上有敵方友軍陣亡時，其餘存活敵人立刻獲得 +3 力量！",
                ContractCategory.Apex, 3, 1040,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyAttackBonus = 0.12m,
                    EnemyBlockBonus = 0.35m,
                    EnemyDeathAllyStrength = 3,
                    EnemyStartPowers =
                    [
                        new(typeof(BloodthirstPower), 35),
                        new(typeof(KnightTrainingPower), 30)
                    ]
                },
                new ContractSignupReward { MaxHpBonus = 10, Gold = 140 })
        ], PreviewIconFile: "power_knight_training.png", IsApex: true),

        BuildFamily("apex_shredding_blade", "利刃：絞碎利刃", "CC#2 利刃行動：血攻雙 +20% 並 +2 力量，低於 30% 血量再額外增傷 10%", ContractCategory.Apex,
        [
            Tier("apex_shredding_blade_3", "apex_shredding_blade", "利刃：絞碎利刃",
                "全體敵人最大生命 +20%、攻擊傷害 +20%（仍受上限保護），且戰鬥開始時獲得 +2 力量與【絞碎利刃】：當敵人生命值低於 30% 時，攻擊傷害額外再提升 +10%！",
                ContractCategory.Apex, 3, 960,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyAttackBonus = 0.20m,
                    EnemyStartPowers =
                    [
                        new(typeof(StrengthPower), 2),
                        new(typeof(ShreddingBladePower), 10)
                    ]
                },
                new ContractSignupReward { RandomRelics = 1 })
        ], PreviewIconFile: "power_shredding.png", IsApex: true),

        BuildFamily("apex_iron_carapace", "鉛封：堅甲隨身", "CC#4 鉛封行動：血量 +20%、首回合免傷與逐回合衰減重甲", ContractCategory.Apex,
        [
            Tier("apex_iron_carapace_3", "apex_iron_carapace", "鉛封：堅甲隨身",
                "全體敵人最大生命 +20%、開場獲得【鐵壁防禦】（第 1 回合攻擊免傷 55%）、每回合結束獲得 6 × 玩家人數 點護甲（每回合衰減 20%，最低 20%），且玩家所有攻擊傷害降低 10%。",
                ContractCategory.Apex, 3, 920,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 55)],
                    EnemyEndTurnBlock = 6,
                    PlayerAttackMultiplier = 0.90m
                },
                new ContractSignupReward { RandomUpgrades = 2 })
        ], PreviewIconFile: "power_iron_guard.png", IsApex: true),

        BuildFamily("apex_blood_knight", "血騎士：沸血", "卡西米爾競技場傳奇：血量 +25%、破甲吸血、長戰狂暴＋每陣亡 1 名敵友其餘敵人 +3 力量", ContractCategory.Apex,
        [
            Tier("apex_blood_knight_3", "apex_blood_knight", "血騎士：沸血",
                "全體敵人最大生命 +25%、開場獲得【嗜血反撲 70%】（破甲傷害回血 70%），第 5 回合起每回合開始獲得 +2 力量與 7 × 玩家人數 護甲（逐回合衰減 20%）；且每死去 1 名敵方友軍，場上其餘存活敵人立刻獲得 +3 力量！",
                ContractCategory.Apex, 3, 1080,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    EnemyStartPowers = [new(typeof(BloodthirstPower), 70)],
                    EnemyEnrageStartRound = 5,
                    EnemyEnrageStrength = 2,
                    EnemyEnrageBlock = 7,
                    EnemyDeathAllyStrength = 3
                },
                new ContractSignupReward { MaxHpBonus = 12 })
        ], PreviewIconFile: "power_bloodthirst.png", IsApex: true),

        BuildFamily("apex_deep_sea", "深溟：硬殼與利齒", "潮曦作戰終極指標：荊棘＋人工製品＋破甲長荊棘＋強化神經損傷爆條（14 貫穿傷／2 虛弱／2 脆弱＋單攻限制）", ContractCategory.Apex,
        [
            Tier("apex_deep_sea_3", "apex_deep_sea", "深溟：硬殼與利齒",
                "全體敵人最大生命 +20%、開場獲得 3 層荊棘與 1 層人工製品，玩家格擋降低 15%，敵方造成破甲傷害時再獲得 +1 層荊棘；同時全體玩家開戰獲得【深溟神經損傷 3】：每承受 3 次破甲傷害即引爆，造成 14 點貫穿傷害、附加 2 層虛弱、2 層脆弱與【神經震盪】（本／下回合限打 1 張攻擊牌，當回合進冷卻防連爆）！",
                ContractCategory.Apex, 3, 1120,
                new()
                {
                    EnemyHpBonus = 0.20m,
                    EnemyStartPowers =
                    [
                        new(typeof(ThornsPower), 3),
                        new(typeof(ArtifactPower), 1)
                    ],
                    PlayerBlockMultiplier = 0.85m,
                    EnemyUnblockedHitGainThorns = 1,
                    NervousImpairmentBurstDamage = 14,
                    NervousImpairmentBurstWeak = 2,
                    NervousImpairmentBurstFrail = 2
                },
                new ContractSignupReward { Gold = 180, RandomUpgrades = 1 })
        ], PreviewIconFile: "power_nervous.png", IsApex: true),

        BuildFamily("apex_mecha_overload", "尖滅測試：動力裝甲過載", "尖滅測試作戰終極指標：高血量裝甲核心、首回合免傷＋每回合 20% 全牌組【高壓鎖定】（限打 2 張、打出疊敵方過載）", ContractCategory.Apex,
        [
            Tier("apex_mecha_overload_3", "apex_mecha_overload", "尖滅測試：動力裝甲過載",
                "全體敵人最大生命額外 +45%、開場獲得【鐵壁防禦】（第 1 回合免傷 45%），且全體玩家開場獲得【高壓鎖定】：每回合開始將全戰鬥牌組 20% 的牌附加紅金【高壓鎖定】標記，帶標記的牌每回合最多只能打出 2 張，且每打出 1 張會使隨機 1 名存活敵人獲得【裝甲過載】（本回合攻擊傷害 +10%）！",
                ContractCategory.Apex, 3, 980,
                new()
                {
                    EnemyHpBonus = 0.45m,
                    EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 45)],
                    MechaLockdownPercent = 20
                },
                new ContractSignupReward { RandomRelics = 1, Gold = 100 })
        ], PreviewIconFile: "power_mecha_overload.png", IsApex: true),

        BuildFamily("apex_frostnova", "霜星：永凍寒潮", "雪怪小隊終極指標：每場指定 1 隻敵人偶數回合蓄「前一回合玩家總傷 20%」冰甲（保底 10×人數），破冰甲全隊寒冷（5 層凍結）", ContractCategory.Apex,
        [
            Tier("apex_frostnova_3", "apex_frostnova", "霜星：永凍寒潮",
                "全體敵人最大生命 +25%，並於每場戰鬥指定 1 隻核心敵人獲得【永凍寒潮】：每逢偶數回合（第 2、4、6…回合）獲得等同於「前一回合全體玩家對敵方造成總傷害 20%」的冰甲（保底至少 10 × 玩家人數）。冰甲被擊破時給予所有玩家 1 層【寒冷】，此敵人造成破甲傷害時亦賦予目標 1 層【寒冷】（【寒冷】永續 -10% 傷／層，滿 5 層轉【凍結】：本回合傷 -50% 且僅能打技能牌）！",
                ContractCategory.Apex, 3, 1120,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    FrostNovaSingleTargetBlock = 10
                },
                new ContractSignupReward { RandomRelics = 1, Gold = 100 })
        ], PreviewIconFile: "power_frostnova.png", IsApex: true),

        BuildFamily("apex_patriot", "愛國者：行軍姿態", "PRTS 苦難搖籃：開場 100% 全傷減免（受擊降 15%/12%/10%/8%，每回合回升至 50%），低於 30% 血回 20% 轉毀滅姿態（易傷 +20%｜全體 +4 力｜自傷 +30%）", ContractCategory.Apex,
        [
            Tier("apex_patriot_3", "apex_patriot", "愛國者：行軍姿態",
                "全體敵人最大生命 +25%，並於每場戰鬥指定 1 隻核心敵人獲得【行軍姿態】：開場擁有 100% 全傷害減免，每次受擊降低減免（1 人 -15%｜2 人 -12%｜3 人 -10%｜4 人+ -8%，最低 0%），每回合開始若低於 50% 則自動回升至 50%。生命值低於 30% 時立刻回復 20% 最大生命並進入【毀滅姿態】：解除減傷且承受傷害增加 +20%，同時全場敵人永久 +4 力量、自身攻擊傷害額外 +30%！",
                ContractCategory.Apex, 3, 1150,
                new()
                {
                    EnemyHpBonus = 0.25m,
                    PatriotMarchSingleTargetPercent = 100
                },
                new ContractSignupReward { RandomRelics = 1, Gold = 120 })
        ], PreviewIconFile: "power_patriot.png", IsApex: true),

        // === 0.5 銀凇止境 DLC 獨立類別【DLC 結局】：薩米四大結局（每局僅能觸發 1 個，原版結局名） ===
        BuildFamily(SamiDlcCatalog.ApexSamiWillId, "薩米的意志：巍峨銀凇", "❄️ 銀凇止境 DLC（每局唯一結局）：核心敵人每回合施加寒冷，半血展開 2 回合 45% 減傷冰壁，崩解時強制暈眩 1 回合＋2 易傷（不受絕境抹除）", ContractCategory.DlcEnding,
        [
            Tier("apex_sami_will_3", SamiDlcCatalog.ApexSamiWillId, "薩米的意志：巍峨銀凇",
                "全體敵人最大生命 +25%，並於每場戰鬥指定 1 隻核心敵人獲得【巍峨銀凇】：每回合結束對全體玩家施加 1 層【寒冷】；生命首次低於 50% 時展開 2 回合【冰壁形態】（全傷害減免 45%、攻傷 +20% 並獲得 15×人數 護甲）；冰壁崩解時強制【暈眩 1 回合】並陷入 2 層易傷（不受絕境協議抹除）！",
                ContractCategory.DlcEnding, 3, 1140,
                new() { EnemyHpBonus = 0.25m, SamiWillActive = true },
                new ContractSignupReward { RandomRelics = 1, MaxHpBonus = 6 })
        ], PreviewIconFile: "power_sami_will.png", IsApex: true, SamiDlcOnly: true),

        BuildFamily(SamiDlcCatalog.ApexSamiEntropyId, "「木裂」埃克提爾尼爾：薩米之熵", "❄️ 銀凇止境 DLC（每局唯一結局）：核心敵人開場厚甲＋力量，未掛 Debuff 每回合 +2 力且破甲附加寒冷（掛 Debuff 阻斷並 -20% 傷）", ContractCategory.DlcEnding,
        [
            Tier("apex_sami_entropy_3", SamiDlcCatalog.ApexSamiEntropyId, "「木裂」埃克提爾尼爾：薩米之熵",
                "全體敵人最大生命 +25%，並於每場戰鬥指定 1 隻核心敵人獲得【薩米之熵】：開場 +2 力量與 20×人數 護甲，每回合結束若未帶有負面狀態則再 +2 力量，破甲命中玩家附加 1 層【寒冷】；當回合對其施加任意負面狀態可阻斷加力並使其本回合傷害 -20%！",
                ContractCategory.DlcEnding, 3, 1120,
                new() { EnemyHpBonus = 0.25m, SamiEntropyActive = true },
                new ContractSignupReward { Gold = 120, RandomUpgrades = 1 })
        ], PreviewIconFile: "power_sami_entropy.png", IsApex: true, SamiDlcOnly: true),

        BuildFamily(SamiDlcCatalog.ApexSamiGardenerId, "無垠回蕩克雷松：園丁", "❄️ 銀凇止境 DLC（每局唯一結局）：5+(人數-1)×3 層 70% 減傷障壁＋強化【苗圃】手牌污染（打出 -20% 並疊污染傷／留手每張令克雷松 +20% 增傷），每 2 回合獲【空間穩定裝置】可自選 5 張免疫並減半污染", ContractCategory.DlcEnding,
        [
            Tier("apex_sami_gardener_3", SamiDlcCatalog.ApexSamiGardenerId, "無垠回蕩克雷松：園丁",
                "全體敵人最大生命 +20%，並於每場戰鬥指定 1 隻核心敵人獲得 5+(人數-1)×3 層【維度障壁】（障壁存在時承受攻擊傷害 -70%）；每回合將手中 2 張牌施加【苗圃污染】（打出攻防 -20% 並 +1 污染值，回合結束受污染值 ×1 傷；回合結束留手每張使克雷松 +20% 增傷）；每 2 回合提供 0 費【空間穩定裝置】（抽 1、剝 2 層障壁、自選全牌組 5 張免疫苗圃並減半污染值）；每打 4 張牌剝 1 層，破盾強制【暈眩 1 回合】＋2 易傷、重置敵增傷並減半全隊污染值！",
                ContractCategory.DlcEnding, 3, 1150,
                new() { EnemyHpBonus = 0.20m, SamiGardenerActive = true },
                new ContractSignupReward { RandomRelics = 1, Gold = 80 })
        ], PreviewIconFile: "power_sami_gardener.png", IsApex: true, SamiDlcOnly: true),

        BuildFamily(SamiDlcCatalog.ApexSamiSandsId, "歷法之王＆大地之鞭：時光之沙", "❄️ 銀凇止境 DLC（每局唯一結局）：雙核抗性分工（歷法抗非攻／大地抗攻擊），任一陣亡另一位進入【終始決戰】（+4 力、+25% 傷）", ContractCategory.DlcEnding,
        [
            Tier("apex_sami_sands_3", SamiDlcCatalog.ApexSamiSandsId, "歷法之王＆大地之鞭：時光之沙",
                "全體敵人最大生命 +25%，多怪戰開局指定 2 隻核心分別為【歷法之王】（非攻減傷 40%／攻擊受傷 +15%／每 3 回合敕令 ×1.4）與【大地之鞭】（攻擊減傷 35%／非攻受傷 +20%／每次攻擊 +1 力量）；任一核心陣亡時另一位立刻進入【終始決戰】（+4 力量、攻擊 +25%）！",
                ContractCategory.DlcEnding, 3, 1160,
                new() { EnemyHpBonus = 0.25m, SamiSandsActive = true },
                new ContractSignupReward { RandomRelics = 1, HealPercent = 0.25m })
        ], PreviewIconFile: "power_sami_sands.png", IsApex: true, SamiDlcOnly: true),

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

        BuildFamily("tech_innovation", "目標：技術革新", "可破解＋正回饋：修復工程師只幫其他敵方隊友回血補甲（不奶自己），擊殺後全隊奪取回血與能量", ContractCategory.EnemyBuff,
        [
            Tier("tech_innovation_1", "tech_innovation", "目標：技術革新 I",
                "多怪戰開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為其他血量最低友軍回復 8% 生命並補 5 × 玩家人數 護甲（絕不治療自己；單怪戰改獲 +1 力量）。擊殺工程師時，全體玩家立刻回復 4 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 1, 140,
                new() { RhineEngineerHealPercent = 8 },
                benefitSummary: "擊殺工程師：全隊回血 +4 並 +1 能量"),
            Tier("tech_innovation_2", "tech_innovation", "目標：技術革新 II",
                "多怪戰開局指定 1 隻敵人獲得【萊茵修復工程師】：每回合結束為其他血量最低友軍回復 14% 生命並補 9 × 玩家人數 護甲（絕不治療自己；單怪戰改獲 +2 力量）。擊殺工程師時，全體玩家立刻回復 6 點生命並獲得 +1 能量！",
                ContractCategory.EnemyBuff, 2, 320,
                new() { RhineEngineerHealPercent = 14 },
                benefitSummary: "擊殺工程師：全隊回血 +6 並 +1 能量")
        ], PreviewIconFile: "power_engineer.png"),

        BuildFamily("rapid_healing", "目標：急速癒合", "可破解＋正回饋：敵人每回合再生，需掛滿「玩家人數種」不同負面狀態才禁療且易傷", ContractCategory.EnemyBuff,
        [
            Tier("rapid_healing_1", "rapid_healing", "目標：急速癒合 I",
                "全體敵人開場獲得【急速癒合 6%】：每回合結束回復 6% 最大生命；當敵人身上同時帶有 ≥ 玩家人數 種不同負面狀態（Debuff）時，當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 6)] },
                benefitSummary: "掛滿人數種 Debuff：禁療且受傷 +10%"),
            Tier("rapid_healing_2", "rapid_healing", "目標：急速癒合 II",
                "全體敵人開場獲得【急速癒合 10%】：每回合結束回復 10% 最大生命；當敵人身上同時帶有 ≥ 玩家人數 種不同負面狀態（Debuff）時，當回合完全禁療且受到攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 2, 300,
                new() { EnemyStartPowers = [new(typeof(RapidHealingPower), 10)] },
                benefitSummary: "掛滿人數種 Debuff：禁療且受傷 +10%")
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

        BuildFamily("frontline_advance", "目標：陣地推進", "可破解＋微續航：敵人整回合未見血則加力量，戰勝後少量回復生命", ContractCategory.EnemyBuff,
        [
            Tier("frontline_advance_1", "frontline_advance", "目標：陣地推進 I",
                "全體敵人開場獲得【陣地推進 1】：整回合未受到生命傷害則其回合開始 +1 力量（打掉 ≥1 血即破解）。【正收益】每場戰勝全隊額外回復 2 HP。",
                ContractCategory.EnemyBuff, 1, 130,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 1)], VictoryBonusHeal = 2 },
                benefitSummary: "戰勝全隊額外回復 +2 HP"),
            Tier("frontline_advance_2", "frontline_advance", "目標：陣地推進 II",
                "全體敵人開場獲得【陣地推進 2】：整回合未受到生命傷害則其回合開始 +2 力量（打掉 ≥1 血即破解）。【正收益】每場戰勝全隊額外回復 3 HP。",
                ContractCategory.EnemyBuff, 2, 310,
                new() { EnemyStartPowers = [new(typeof(FrontlineAdvancePower), 2)], VictoryBonusHeal = 3 },
                benefitSummary: "戰勝全隊額外回復 +3 HP")
        ], PreviewIconFile: "power_frontline.png"),

        BuildFamily("deflection_field", "目標：偏折力場", "可破解＋破膜控場：整場總次數受擊減傷 50%（多人自動加層），耗盡次數後立刻擊暈敵人 1 回合", ContractCategory.EnemyBuff,
        [
            Tier("deflection_field_1", "deflection_field", "目標：偏折力場 I",
                "全體敵人開場獲得【偏折力場】（單人 5 層，每多 1 名玩家額外 +2 層）：該總次數內受到攻擊傷害降低 50%（不刷新）。【破膜回饋】最後 1 層力場耗盡時，該敵人立刻陷入暈眩 1 回合！",
                ContractCategory.EnemyBuff, 1, 130,
                new() { DeflectionFieldBaseStacks = 5, DeflectionFieldPerExtraPlayer = 2 },
                benefitSummary: "打破全部力場：立刻擊暈該敵人 1 回合"),
            Tier("deflection_field_2", "deflection_field", "目標：偏折力場 II",
                "全體敵人開場獲得【偏折力場】（單人 8 層，每多 1 名玩家額外 +3 層）：該總次數內受到攻擊傷害降低 50%（不刷新）。【破膜回饋】最後 1 層力場耗盡時，該敵人立刻陷入暈眩 1 回合！",
                ContractCategory.EnemyBuff, 2, 300,
                new() { DeflectionFieldBaseStacks = 8, DeflectionFieldPerExtraPlayer = 3 },
                benefitSummary: "打破全部力場：立刻擊暈該敵人 1 回合")
        ], PreviewIconFile: "power_deflection.png"),

        BuildFamily("battlefield_ghost", "目標：戰場幽靈", "尖滅測試無冑盟隱匿：多怪戰後排 1 隻敵人單體減傷，AOE 命中即破隱並附加 2 層易傷", ContractCategory.EnemyBuff,
        [
            Tier("battlefield_ghost_1", "battlefield_ghost", "目標：戰場幽靈 I",
                "多怪戰指定後排 1 隻敵人獲得【戰場幽靈 35%】：受到單體攻擊傷害降低 35%（單怪戰改獲 +1 力量）。【破解回饋】使用全體 AOE 攻擊命中立刻解除隱匿並施加 2 層易傷，或清光其餘敵人後自動顯形！",
                ContractCategory.EnemyBuff, 1, 130,
                new() { BattlefieldGhostPercent = 35 },
                benefitSummary: "AOE 破隱：立即顯形並附 2 層易傷"),
            Tier("battlefield_ghost_2", "battlefield_ghost", "目標：戰場幽靈 II",
                "多怪戰指定後排 1 隻敵人獲得【戰場幽靈 50%】：受到單體攻擊傷害降低 50%（單怪戰改獲 +2 力量）。【破解回饋】使用全體 AOE 攻擊命中立刻解除隱匿並施加 2 層易傷，或清光其餘敵人後自動顯形！",
                ContractCategory.EnemyBuff, 2, 300,
                new() { BattlefieldGhostPercent = 50 },
                benefitSummary: "AOE 破隱：立即顯形並附 2 層易傷")
        ], PreviewIconFile: "power_ghost.png"),

        BuildFamily("sarkaz_sentinel", "目標：薩卡茲哨兵", "PRTS 淬火塵霾：多怪戰 1 隻敵人沉睡警戒，受傷未死立刻拉響警報強化全場（考驗控 AOE 與斬殺）", ContractCategory.EnemyBuff,
        [
            Tier("sarkaz_sentinel_1", "sarkaz_sentinel", "目標：薩卡茲哨兵 I",
                "多怪戰指定 1 隻敵人獲【薩卡茲哨兵】：未受擊前保持靜默；一旦受傷且未被當場擊殺，立刻拉響警報令全體敵人獲 +2 力量、6 × 玩家人數 護甲，並將非攻擊意圖的敵人強制切換為攻擊意圖（單怪戰改獲 +1 力量）！【可破解】控管 AOE 並集中單回合秒殺或留到最後擊殺即可完全不觸發警報。",
                ContractCategory.EnemyBuff, 1, 170,
                new() { SarkazSentinelStrength = 2, SarkazSentinelBlock = 6 },
                benefitSummary: "單回合秒殺或最後擊殺：0 警報破解"),
            Tier("sarkaz_sentinel_2", "sarkaz_sentinel", "目標：薩卡茲哨兵 II",
                "多怪戰指定 1 隻敵人獲【薩卡茲哨兵】：未受擊前保持靜默；一旦受傷且未被當場擊殺，立刻拉響警報令全體敵人獲 +4 力量、10 × 玩家人數 護甲，並將非攻擊意圖的敵人強制切換為攻擊意圖（單怪戰改獲 +2 力量）！【可破解】控管 AOE 並集中單回合秒殺或留到最後擊殺即可完全不觸發警報。",
                ContractCategory.EnemyBuff, 2, 390,
                new() { SarkazSentinelStrength = 4, SarkazSentinelBlock = 10 },
                benefitSummary: "單回合秒殺或最後擊殺：0 警報破解")
        ], PreviewIconFile: "power_sentinel.png"),

        BuildFamily("physical_ward", "源石環境：物理防護", "PRTS 淬火塵霾：敵人降低受到的攻擊牌傷害，但對非攻擊傷害（毒／充能球／能力）更脆弱", ContractCategory.EnemyBuff,
        [
            Tier("physical_ward_1", "physical_ward", "源石環境：物理防護 I",
                "所有敵人受到的攻擊傷害降低 15%。【正收益】所有敵人受到的非攻擊傷害（毒／充能球／能力／藏品直傷）額外 +12%！",
                ContractCategory.EnemyBuff, 1, 120,
                new() { EnemyAttackDamageTakenMultiplier = 0.85m, EnemyNonAttackDamageTakenMultiplier = 1.12m },
                benefitSummary: "敵方受非攻擊傷害 +12%（攻擊 -15%）"),
            Tier("physical_ward_2", "physical_ward", "源石環境：物理防護 II",
                "所有敵人受到的攻擊傷害降低 25%。【正收益】所有敵人受到的非攻擊傷害（毒／充能球／能力／藏品直傷）額外 +20%！",
                ContractCategory.EnemyBuff, 2, 280,
                new() { EnemyAttackDamageTakenMultiplier = 0.75m, EnemyNonAttackDamageTakenMultiplier = 1.20m },
                benefitSummary: "敵方受非攻擊傷害 +20%（攻擊 -25%）")
        ], PreviewIconFile: "power_iron_guard.png"),

        BuildFamily("arts_ward", "源石環境：法術防護", "PRTS 淬火塵霾：敵人降低受到的非攻擊傷害，但受到直接攻擊牌傷害更高", ContractCategory.EnemyBuff,
        [
            Tier("arts_ward_1", "arts_ward", "源石環境：法術防護 I",
                "所有敵人受到的非攻擊傷害（毒／充能球／能力／藏品直傷）降低 20%。【正收益】所有敵人受到的直接攻擊傷害額外 +10%！",
                ContractCategory.EnemyBuff, 1, 120,
                new() { EnemyNonAttackDamageTakenMultiplier = 0.80m, EnemyAttackDamageTakenMultiplier = 1.10m },
                benefitSummary: "敵方受直接攻擊傷害 +10%（非攻 -20%）"),
            Tier("arts_ward_2", "arts_ward", "源石環境：法術防護 II",
                "所有敵人受到的非攻擊傷害（毒／充能球／能力／藏品直傷）降低 35%。【正收益】所有敵人受到的直接攻擊傷害額外 +16%！",
                ContractCategory.EnemyBuff, 2, 280,
                new() { EnemyNonAttackDamageTakenMultiplier = 0.65m, EnemyAttackDamageTakenMultiplier = 1.16m },
                benefitSummary: "敵方受直接攻擊傷害 +16%（非攻 -35%）")
        ], PreviewIconFile: "power_deflection.png"),

        BuildFamily("enemy_hp", "源石環境：活性", "方舟經典基礎指標：提升所有敵人的最大生命值", ContractCategory.EnemyBuff,
        [
            Tier("enemy_hp_1", "enemy_hp", "源石環境：活性 I",
                "所有敵人最大生命額外 +10%（可與章節倍率疊加）。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyHpBonus = 0.10m }),
            Tier("enemy_hp_2", "enemy_hp", "源石環境：活性 II",
                "所有敵人最大生命額外 +20%（可與章節倍率疊加）。",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyHpBonus = 0.20m }),
            Tier("enemy_hp_3", "enemy_hp", "源石環境：活性 III",
                "所有敵人最大生命額外 +35%（可與章節倍率疊加）。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyHpBonus = 0.35m })
        ], PreviewIconFile: "power_rapid_heal.png"),

        BuildFamily("enemy_atk", "源石環境：刺激", "方舟經典基礎指標：提升所有敵人的攻擊傷害", ContractCategory.EnemyBuff,
        [
            Tier("enemy_atk_1", "enemy_atk", "源石環境：刺激 I",
                "所有敵人攻擊傷害額外 +8%（仍受攻擊上限保護）。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyAttackBonus = 0.08m }),
            Tier("enemy_atk_2", "enemy_atk", "源石環境：刺激 II",
                "所有敵人攻擊傷害額外 +15%（仍受攻擊上限保護）。",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyAttackBonus = 0.15m }),
            Tier("enemy_atk_3", "enemy_atk", "源石環境：刺激 III",
                "所有敵人攻擊傷害額外 +25%（仍受攻擊上限保護）。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyAttackBonus = 0.25m })
        ], PreviewIconFile: "power_shredding.png"),

        BuildFamily("enemy_start_block", "目標：鐵壁防禦", "雙面刃：敵方首回合大幅免傷，我方開戰獲小幅護甲準備", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_block_1", "enemy_start_block", "目標：鐵壁防禦 I",
                "戰鬥第 1 回合所有敵人攻擊減傷 30%。【正收益】開戰全隊獲得 +5 護甲。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 30)], PlayerCombatStartBonusBlock = 5 },
                benefitSummary: "開戰全隊獲得 +5 護甲"),
            Tier("enemy_start_block_2", "enemy_start_block", "目標：鐵壁防禦 II",
                "戰鬥第 1 回合所有敵人攻擊減傷 50%。【正收益】開戰全隊獲得 +9 護甲。",
                ContractCategory.EnemyBuff, 2, 240,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 50)], PlayerCombatStartBonusBlock = 9 },
                benefitSummary: "開戰全隊獲得 +9 護甲"),
            Tier("enemy_start_block_3", "enemy_start_block", "目標：鐵壁防禦 III",
                "戰鬥第 1 回合所有敵人攻擊減傷 70%。【正收益】開戰全隊獲得 +13 護甲。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(FirstTurnGuardPower), 70)], PlayerCombatStartBonusBlock = 13 },
                benefitSummary: "開戰全隊獲得 +13 護甲")
        ], PreviewIconFile: "power_iron_guard.png"),

        BuildFamily("enemy_regen_block", "目標：反裝甲", "高壓破盾對策：敵軍每回合補厚甲（逐回合衰減），但擊破敵甲可獲護甲與回能", ContractCategory.EnemyBuff,
        [
            Tier("enemy_regen_block_1", "enemy_regen_block", "目標：反裝甲 I",
                "敵方每回合結束獲 6 × 人數 護甲（每回合衰減 20%）。【破盾回饋】擊破敵方護甲時，攻擊者獲 +4 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 1, 110,
                new() { EnemyEndTurnBlock = 6, EnemyBlockBrokenRewardBlock = 4, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+4 護甲、每回合首破 +1 能量"),
            Tier("enemy_regen_block_2", "enemy_regen_block", "目標：反裝甲 II",
                "敵方每回合結束獲 10 × 人數 護甲（每回合衰減 20%）。【破盾回饋】擊破敵方護甲時，攻擊者獲 +6 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 2, 260,
                new() { EnemyEndTurnBlock = 10, EnemyBlockBrokenRewardBlock = 6, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+6 護甲、每回合首破 +1 能量"),
            Tier("enemy_regen_block_3", "enemy_regen_block", "目標：反裝甲 III",
                "敵方每回合結束獲 15 × 人數 護甲（每回合衰減 20%）。【破盾回饋】擊破敵方護甲時，攻擊者獲 +9 護甲（每回合首破額外 +1 能量）！",
                ContractCategory.EnemyBuff, 3, 480,
                new() { EnemyEndTurnBlock = 15, EnemyBlockBrokenRewardBlock = 9, EnemyBlockBrokenRewardEnergy = 1 },
                benefitSummary: "破敵盾：+9 護甲、每回合首破 +1 能量")
        ], PreviewIconFile: "power_zizai_shield.png"),

        BuildFamily("enemy_start_str", "目標：淬火利刃", "雙面刃：敵方開場大幅獲得力量，我方僅獲少量力量補償", ContractCategory.EnemyBuff,
        [
            Tier("enemy_start_str_1", "enemy_start_str", "目標：淬火利刃 I",
                "開戰全體敵人獲得 +2 力量。【正收益】全體玩家開戰獲得 +1 力量。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 2)], PlayerStartPowers = [new(typeof(StrengthPower), 1)] },
                benefitSummary: "開戰全隊 +1 力量（敵 +2）"),
            Tier("enemy_start_str_2", "enemy_start_str", "目標：淬火利刃 II",
                "開戰全體敵人獲得 +4 力量。【正收益】全體玩家開戰獲得 +1 力量。",
                ContractCategory.EnemyBuff, 2, 250,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 4)], PlayerStartPowers = [new(typeof(StrengthPower), 1)] },
                benefitSummary: "開戰全隊 +1 力量（敵 +4）"),
            Tier("enemy_start_str_3", "enemy_start_str", "目標：淬火利刃 III",
                "開戰全體敵人獲得 +6 力量。【正收益】全體玩家開戰獲得 +2 力量。",
                ContractCategory.EnemyBuff, 3, 460,
                new() { EnemyStartPowers = [new(typeof(StrengthPower), 6)], PlayerStartPowers = [new(typeof(StrengthPower), 2)] },
                benefitSummary: "開戰全隊 +2 力量（敵 +6）")
        ], PreviewIconFile: "power_knight_training.png"),

        BuildFamily("enemy_enrage", "源石環境：沸騰", "雙面刃：長戰敵方狂暴，開戰給予全隊固定力量搶節奏（避免百分比乘算失衡）", ContractCategory.EnemyBuff,
        [
            Tier("enemy_enrage_1", "enemy_enrage", "源石環境：沸騰 I",
                "第 7 回合起敵人每回合 +1 力量。【正收益】每場戰鬥開始全體玩家獲得 +1 力量。",
                ContractCategory.EnemyBuff, 1, 100,
                new() { EnemyEnrageStartRound = 7, EnemyEnrageStrength = 1, PlayerStartPowers = [new(typeof(StrengthPower), 1)] },
                benefitSummary: "開戰全隊獲得 +1 力量"),
            Tier("enemy_enrage_2", "enemy_enrage", "源石環境：沸騰 II",
                "第 6 回合起敵人每回合 +1 力量。【正收益】每場戰鬥開始全體玩家獲得 +2 力量。",
                ContractCategory.EnemyBuff, 2, 220,
                new() { EnemyEnrageStartRound = 6, EnemyEnrageStrength = 1, PlayerStartPowers = [new(typeof(StrengthPower), 2)] },
                benefitSummary: "開戰全隊獲得 +2 力量"),
            Tier("enemy_enrage_3", "enemy_enrage", "源石環境：沸騰 III",
                "第 5 回合起敵人每回合 +2 力量。【正收益】每場戰鬥開始全體玩家獲得 +3 力量。",
                ContractCategory.EnemyBuff, 3, 450,
                new() { EnemyEnrageStartRound = 5, EnemyEnrageStrength = 2, PlayerStartPowers = [new(typeof(StrengthPower), 3)] },
                benefitSummary: "開戰全隊獲得 +3 力量")
        ], PreviewIconFile: "power_fire_steel.png"),

        // === 2. 玩家限制類（負面懲罰 ＞ 正面收益，靠策略與收藏品破局） ===
        BuildFamily("top_secret_ops", "目標：絕密作戰", "構築雙面刃：小盾牌格擋減低，但單卡基礎格擋 ≥ 9 反而獲得重甲加成", ContractCategory.PlayerLimit,
        [
            Tier("top_secret_ops_1", "top_secret_ops", "目標：絕密作戰 I",
                "卡牌獲得格擋固定 -2；【正收益】單張卡牌基礎格擋 ≥ 9（厚盾牌）反而額外獲得 +2 格擋！",
                ContractCategory.PlayerLimit, 1, 130,
                new() { TopSecretFlatBlockPenalty = 2 },
                benefitSummary: "厚盾牌（基礎 ≥9）反獲 +2 格擋"),
            Tier("top_secret_ops_2", "top_secret_ops", "目標：絕密作戰 II",
                "卡牌獲得格擋固定 -3；【正收益】單張卡牌基礎格擋 ≥ 9（厚盾牌）反而額外獲得 +3 格擋！",
                ContractCategory.PlayerLimit, 2, 300,
                new() { TopSecretFlatBlockPenalty = 3 },
                benefitSummary: "厚盾牌（基礎 ≥9）反獲 +3 格擋")
        ], PreviewIconFile: "power_iron_guard.png"),

        BuildFamily("nervous_impairment", "源石環境：神經損傷", "損傷條控管：破甲 3 次引爆傷害並限制本回合僅能打 1 張攻擊牌（爆條當回合進冷卻）", ContractCategory.PlayerLimit,
        [
            Tier("nervous_impairment_1", "nervous_impairment", "源石環境：神經損傷 I",
                "開局獲【神經損傷 3】：每次承受敵方破甲傷害計數 -1，歸零時爆發 8 點傷害並施加【神經震盪】（下/本回合最多只能打出 1 張攻擊牌）；爆條當回合進入冷卻不再重複觸發。",
                ContractCategory.PlayerLimit, 1, 160,
                new()
                {
                    NervousImpairmentBurstDamage = 8,
                    NervousImpairmentBurstWeak = 0
                }),
            Tier("nervous_impairment_2", "nervous_impairment", "源石環境：神經損傷 II",
                "開局獲【神經損傷 3】：每次承受敵方破甲傷害計數 -1，歸零時爆發 14 點傷害、1 層虛弱並施加【神經震盪】（下/本回合最多只能打出 1 張攻擊牌）；爆條當回合進入冷卻不再重複觸發。",
                ContractCategory.PlayerLimit, 2, 380,
                new()
                {
                    NervousImpairmentBurstDamage = 14,
                    NervousImpairmentBurstWeak = 1
                })
        ], PreviewIconFile: "power_nervous.png"),

        BuildFamily("necrosis_impairment", "源石環境：凋亡損傷", "PRTS 淬火塵霾：破甲 3 次引爆凋亡傷害、2 層虛弱並令下回合少 1 點能量（滿防即不推進）", ContractCategory.PlayerLimit,
        [
            Tier("necrosis_impairment_1", "necrosis_impairment", "源石環境：凋亡損傷 I",
                "開局獲【凋亡損傷 3】：每次承受敵方破甲傷害計數 -1，歸零時爆發 6 點傷害、施加 2 層虛弱並使下回合開始失去 1 點能量（爆條當回合進冷卻，完全格擋不推進損傷條）。",
                ContractCategory.PlayerLimit, 1, 170,
                new()
                {
                    PlayerStartPowers = [new(typeof(NecrosisImpairmentPower), 3)],
                    NecrosisBurstDamage = 6,
                    NecrosisBurstWeak = 2
                }),
            Tier("necrosis_impairment_2", "necrosis_impairment", "源石環境：凋亡損傷 II",
                "開局獲【凋亡損傷 3】：每次承受敵方破甲傷害計數 -1，歸零時爆發 10 點傷害、施加 2 層虛弱並使下回合開始失去 1 點能量（爆條當回合進冷卻，完全格擋不推進損傷條）。",
                ContractCategory.PlayerLimit, 2, 390,
                new()
                {
                    PlayerStartPowers = [new(typeof(NecrosisImpairmentPower), 3)],
                    NecrosisBurstDamage = 10,
                    NecrosisBurstWeak = 2
                })
        ], PreviewIconFile: "power_necrosis.png"),

        BuildFamily("originium_erosion", "源石環境：侵蝕", "雙面刃：戰鬥中敵我雙方血上限同時削減（我方降幅較高，敵方降幅較少）", ContractCategory.PlayerLimit,
        [
            Tier("originium_erosion_1", "originium_erosion", "源石環境：侵蝕 I",
                "戰鬥中所有玩家最大生命暫降 12%（戰後恢復）；【正收益】所有敵人戰鬥中最大生命同時降低 6%！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { CombatMaxHpReductionFraction = 0.12m, EnemyCombatMaxHpReductionFraction = 0.06m },
                benefitSummary: "敵方最大生命同步 -6%（我方 -12%）"),
            Tier("originium_erosion_2", "originium_erosion", "源石環境：侵蝕 II",
                "戰鬥中所有玩家最大生命暫降 20%（戰後恢復）；【正收益】所有敵人戰鬥中最大生命同時降低 10%！",
                ContractCategory.PlayerLimit, 2, 280,
                new() { CombatMaxHpReductionFraction = 0.20m, EnemyCombatMaxHpReductionFraction = 0.10m },
                benefitSummary: "敵方最大生命同步 -10%（我方 -20%）"),
            Tier("originium_erosion_3", "originium_erosion", "源石環境：侵蝕 III",
                "戰鬥中所有玩家最大生命暫降 30%（戰後恢復）；【正收益】所有敵人戰鬥中最大生命同時降低 15%！",
                ContractCategory.PlayerLimit, 3, 520,
                new() { CombatMaxHpReductionFraction = 0.30m, EnemyCombatMaxHpReductionFraction = 0.15m },
                benefitSummary: "敵方最大生命同步 -15%（我方 -30%）")
        ], PreviewIconFile: "power_necrosis.png"),

        BuildFamily("player_atk_cut", "環境：高價值目標", "雙面刃：大幅降低攻擊傷害，換取小幅格擋強化（負面 ＞ 正面）", ContractCategory.PlayerLimit,
        [
            Tier("player_atk_cut_1", "player_atk_cut", "環境：高價值目標 I",
                "玩家攻擊傷害降低 12%。【正收益】玩家所有格擋值提升 +8%。",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.88m, PlayerBlockMultiplier = 1.08m },
                benefitSummary: "全隊格擋 +8%（攻擊 -12%）"),
            Tier("player_atk_cut_2", "player_atk_cut", "環境：高價值目標 II",
                "玩家攻擊傷害降低 20%。【正收益】玩家所有格擋值提升 +12%。",
                ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerAttackMultiplier = 0.80m, PlayerBlockMultiplier = 1.12m },
                benefitSummary: "全隊格擋 +12%（攻擊 -20%）"),
            Tier("player_atk_cut_3", "player_atk_cut", "環境：高價值目標 III",
                "玩家攻擊傷害降低 28%。【正收益】玩家所有格擋值提升 +18%。",
                ContractCategory.PlayerLimit, 3, 500,
                new() { PlayerAttackMultiplier = 0.72m, PlayerBlockMultiplier = 1.18m },
                benefitSummary: "全隊格擋 +18%（攻擊 -28%）")
        ], PreviewIconFile: "power_hunted.png"),

        BuildFamily("player_block_cut", "目標：秘密作戰", "雙面刃：大幅降低格擋獲得，換取小幅攻擊增傷（負面 ＞ 正面）", ContractCategory.PlayerLimit,
        [
            Tier("player_block_cut_1", "player_block_cut", "目標：秘密作戰 I",
                "玩家獲得的格擋降低 12%。【正收益】玩家所有攻擊傷害提升 +8%。",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerBlockMultiplier = 0.88m, PlayerAttackMultiplier = 1.08m },
                benefitSummary: "全隊攻擊 +8%（格擋 -12%）"),
            Tier("player_block_cut_2", "player_block_cut", "目標：秘密作戰 II",
                "玩家獲得的格擋降低 20%。【正收益】玩家所有攻擊傷害提升 +12%。",
                ContractCategory.PlayerLimit, 2, 280,
                new() { PlayerBlockMultiplier = 0.80m, PlayerAttackMultiplier = 1.12m },
                benefitSummary: "全隊攻擊 +12%（格擋 -20%）"),
            Tier("player_block_cut_3", "player_block_cut", "目標：秘密作戰 III",
                "玩家獲得的格擋降低 30%。【正收益】玩家所有攻擊傷害提升 +18%。",
                ContractCategory.PlayerLimit, 3, 520,
                new() { PlayerBlockMultiplier = 0.70m, PlayerAttackMultiplier = 1.18m },
                benefitSummary: "全隊攻擊 +18%（格擋 -30%）")
        ], PreviewIconFile: "power_piercing.png"),

        BuildFamily("originium_fatigue", "源石環境：乏力", "節奏補償：首回合慢熱降攻，第 2 回合小幅補抽並附少量賞金", ContractCategory.PlayerLimit,
        [
            Tier("originium_fatigue_1", "originium_fatigue", "源石環境：乏力 I",
                "玩家攻擊降低 10% 且第 1 回合抽牌 -1。【正收益】第 2 回合額外抽 +1 張牌，且戰勝 +10 金幣。",
                ContractCategory.PlayerLimit, 1, 120,
                new() { PlayerAttackMultiplier = 0.90m, FirstTurnDrawPenalty = 1, PlayerSecondTurnBonusDraw = 1, VictoryBonusGold = 10 },
                benefitSummary: "第 2 回合抽 +1 牌、戰勝 +10 金"),
            Tier("originium_fatigue_2", "originium_fatigue", "源石環境：乏力 II",
                "玩家攻擊降低 18% 且第 1 回合抽牌 -2。【正收益】第 2 回合額外抽 +1 張牌，且戰勝 +18 金幣。",
                ContractCategory.PlayerLimit, 2, 290,
                new() { PlayerAttackMultiplier = 0.82m, FirstTurnDrawPenalty = 2, PlayerSecondTurnBonusDraw = 1, VictoryBonusGold = 18 },
                benefitSummary: "第 2 回合抽 +1 牌、戰勝 +18 金")
        ], PreviewIconFile: "power_chill.png"),

        BuildFamily("originium_degrade", "源石環境：分解", "雙面刃：降甲且開場易傷，僅換取首回合額外能量起動", ContractCategory.PlayerLimit,
        [
            Tier("originium_degrade_1", "originium_degrade", "源石環境：分解 I",
                "玩家格擋降低 12% 且開場獲 1 層易傷。【正收益】每場戰鬥第 1 回合全隊額外 +1 能量。",
                ContractCategory.PlayerLimit, 1, 130,
                new() { PlayerBlockMultiplier = 0.88m, PlayerStartPowers = [new(typeof(VulnerablePower), 1)], PlayerFirstTurnBonusEnergy = 1 },
                benefitSummary: "首回合全隊額外 +1 能量"),
            Tier("originium_degrade_2", "originium_degrade", "源石環境：分解 II",
                "玩家格擋降低 22% 且開場獲 2 層易傷。【正收益】每場戰鬥第 1 回合全隊額外 +1 能量。",
                ContractCategory.PlayerLimit, 2, 300,
                new() { PlayerBlockMultiplier = 0.78m, PlayerStartPowers = [new(typeof(VulnerablePower), 2)], PlayerFirstTurnBonusEnergy = 1 },
                benefitSummary: "首回合全隊額外 +1 能量")
        ], PreviewIconFile: "power_volatile.png"),

        BuildFamily("deep_infiltration", "目標：深度滲透", "節奏壓力：開戰延緩能量，第 2 回合給予少量過牌補償", ContractCategory.PlayerLimit,
        [
            Tier("deep_infiltration_1", "deep_infiltration", "目標：深度滲透 I",
                "第 1 回合全隊失去 1 點能量。【正收益】第 2 回合開始全隊額外多抽 1 張牌。",
                ContractCategory.PlayerLimit, 1, 130,
                new() { FirstTurnEnergyPenalty = 1, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合額外抽 +1 張牌"),
            Tier("deep_infiltration_2", "deep_infiltration", "目標：深度滲透 II",
                "第 1 與第 4 回合全隊各失去 1 點能量。【正收益】第 2 回合開始全隊額外獲得 +1 能量並多抽 1 張牌。",
                ContractCategory.PlayerLimit, 2, 290,
                new() { FirstTurnEnergyPenalty = 1, FourthTurnEnergyPenalty = 1, PlayerSecondTurnBonusEnergy = 1, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合補 +1 能量、+1 抽牌")
        ], PreviewIconFile: "power_ghost.png"),

        BuildFamily("strategic_dispatch", "目標：戰略調度", "上限回饋：單回合打滿能力／技能牌上限時，立刻回復 1 能量並抽 2 張牌", ContractCategory.PlayerLimit,
        [
            Tier("strategic_dispatch_1", "strategic_dispatch", "目標：戰略調度 I",
                "每回合最多打出 2 張能力牌（Power）。【觸發補償】當回合觸發上限（打滿第 2 張能力牌）時，立刻回復 +1 能量並抽 2 張牌（每回合限 1 次）！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { MaxPowerCardsPerTurn = 2, StrategicDispatchTriggerEnergy = 1, StrategicDispatchTriggerDraw = 2 },
                benefitSummary: "觸發限制時：立刻 +1 能量、抽 2 張牌"),
            Tier("strategic_dispatch_2", "strategic_dispatch", "目標：戰略調度 II",
                "每回合最多打出 2 張能力牌與 5 張技能牌。【觸發補償】當回合觸發任一上限時，立刻回復 +1 能量並抽 2 張牌（每回合限 1 次）！",
                ContractCategory.PlayerLimit, 2, 270,
                new() { MaxPowerCardsPerTurn = 2, MaxSkillCardsPerTurn = 5, StrategicDispatchTriggerEnergy = 1, StrategicDispatchTriggerDraw = 2 },
                benefitSummary: "觸發限制時：立刻 +1 能量、抽 2 張牌")
        ], PreviewIconFile: "power_card_cap.png"),

        BuildFamily("covert_ops", "目標：隱秘行動", "節奏補償：首回合少抽 1/2 張，第 2 回合小幅補抽 1 張", ContractCategory.PlayerLimit,
        [
            Tier("covert_ops_1", "covert_ops", "目標：隱秘行動 I",
                "戰鬥第 1 回合抽牌 -1。【正收益】第 2 回合全隊額外抽 +1 張牌。",
                ContractCategory.PlayerLimit, 1, 100,
                new() { FirstTurnDrawPenalty = 1, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合額外抽 +1 張牌"),
            Tier("covert_ops_2", "covert_ops", "目標：隱秘行動 II",
                "戰鬥第 1 回合抽牌 -2。【正收益】第 2 回合全隊額外抽 +1 張牌。",
                ContractCategory.PlayerLimit, 2, 240,
                new() { FirstTurnDrawPenalty = 2, PlayerSecondTurnBonusDraw = 1 },
                benefitSummary: "第 2 回合額外抽 +1 張牌")
        ], PreviewIconFile: "power_ghost.png"),

        BuildFamily("heal_reduce", "目標：醫療封鎖", "雙面刃：大幅降低治療效率，換取小幅格擋強化（負面 ＞ 正面）", ContractCategory.PlayerLimit,
        [
            Tier("heal_reduce_1", "heal_reduce", "目標：醫療封鎖 I",
                "營火與戰鬥中的所有治療降低 18%。【正收益】全體玩家格擋值提升 +8%。",
                ContractCategory.PlayerLimit, 1, 90,
                new() { HealMultiplier = 0.82m, PlayerBlockMultiplier = 1.08m },
                benefitSummary: "全隊格擋 +8%（治療 -18%）"),
            Tier("heal_reduce_2", "heal_reduce", "目標：醫療封鎖 II",
                "營火與戰鬥中的所有治療降低 30%。【正收益】全體玩家格擋值提升 +12%。",
                ContractCategory.PlayerLimit, 2, 210,
                new() { HealMultiplier = 0.70m, PlayerBlockMultiplier = 1.12m },
                benefitSummary: "全隊格擋 +12%（治療 -30%）"),
            Tier("heal_reduce_3", "heal_reduce", "目標：醫療封鎖 III",
                "營火與戰鬥中的所有治療降低 45%。【正收益】全體玩家格擋值提升 +18%。",
                ContractCategory.PlayerLimit, 3, 400,
                new() { HealMultiplier = 0.55m, PlayerBlockMultiplier = 1.18m },
                benefitSummary: "全隊格擋 +18%（治療 -45%）")
        ], PreviewIconFile: "power_bloodthirst.png"),

        // === 3. 經濟緊縮類（移除不平衡的戰勝回血，改為純經濟或成長型正回饋） ===
        BuildFamily("nutritious_ration", "目標：營養工作餐", "長線成長回饋：大幅強化敵人血量，每場戰勝永久增加全隊最大生命上限", ContractCategory.Economy,
        [
            Tier("nutritious_ration_1", "nutritious_ration", "目標：營養工作餐 I",
                "所有敵人最大生命額外 +18%；【成長收益】每場戰鬥勝利後，全體玩家最大生命上限永久 +1！",
                ContractCategory.Economy, 1, 130,
                new() { EnemyHpBonus = 0.18m, NutritiousVictoryMaxHp = 1 },
                benefitSummary: "戰勝後全隊最大生命上限 +1"),
            Tier("nutritious_ration_2", "nutritious_ration", "目標：營養工作餐 II",
                "所有敵人最大生命額外 +32%；【成長收益】每場戰鬥勝利後，全體玩家最大生命上限永久 +2！",
                ContractCategory.Economy, 2, 290,
                new() { EnemyHpBonus = 0.32m, NutritiousVictoryMaxHp = 2 },
                benefitSummary: "戰勝後全隊最大生命上限 +2")
        ], PreviewIconFile: "power_rapid_heal.png"),

        BuildFamily("shop_tax", "目標：物資管制", "方舟經濟指標：調漲商店內所有商品的售價", ContractCategory.Economy,
        [
            Tier("shop_tax_1", "shop_tax", "目標：物資管制 I",
                "商店中所有商品價格 +15%。",
                ContractCategory.Economy, 1, 80,
                new() { ShopPriceMultiplier = 1.15m }),
            Tier("shop_tax_2", "shop_tax", "目標：物資管制 II",
                "商店中所有商品價格 +30%。",
                ContractCategory.Economy, 2, 180,
                new() { ShopPriceMultiplier = 1.30m }),
            Tier("shop_tax_3", "shop_tax", "目標：物資管制 III",
                "商店中所有商品價格 +45%。",
                ContractCategory.Economy, 3, 350,
                new() { ShopPriceMultiplier = 1.45m })
        ], PreviewIconFile: "power_shared_logistics.png"),

        BuildFamily("gold_cut", "目標：預算緊縮", "方舟經濟指標：減少戰鬥與事件中獲得的金幣數量", ContractCategory.Economy,
        [
            Tier("gold_cut_1", "gold_cut", "目標：預算緊縮 I",
                "獲得的金幣減少 15%（四捨五入）。",
                ContractCategory.Economy, 1, 80,
                new() { GoldMultiplier = 0.85m }),
            Tier("gold_cut_2", "gold_cut", "目標：預算緊縮 II",
                "獲得的金幣減少 25%（四捨五入）。",
                ContractCategory.Economy, 2, 190,
                new() { GoldMultiplier = 0.75m }),
            Tier("gold_cut_3", "gold_cut", "目標：預算緊縮 III",
                "獲得的金幣減少 38%（四捨五入）。",
                ContractCategory.Economy, 3, 360,
                new() { GoldMultiplier = 0.62m })
        ], PreviewIconFile: "power_shared_logistics.png"),

        BuildFamily("reward_card_cut", "目標：情報封鎖", "雙面刃：戰利品選牌減少，改為發放戰勝現金賞金", ContractCategory.Economy,
        [
            Tier("reward_card_cut_2", "reward_card_cut", "目標：情報封鎖 II",
                "戰後卡牌獎勵選項 -1（至少 1 張）。【正收益】每場戰勝額外獲得 +16 金幣。",
                ContractCategory.Economy, 2, 260,
                new() { RewardCardReduction = 1, VictoryBonusGold = 16 },
                benefitSummary: "戰勝額外金幣 +16"),
            Tier("reward_card_cut_3", "reward_card_cut", "目標：情報封鎖 III",
                "戰後卡牌獎勵選項 -2（至少 1 張）。【正收益】每場戰勝額外獲得 +30 金幣。",
                ContractCategory.Economy, 3, 480,
                new() { RewardCardReduction = 2, VictoryBonusGold = 30 },
                benefitSummary: "戰勝額外金幣 +30")
        ], PreviewIconFile: "power_comms_jam.png"),

        // === 4. 特殊規則類 ===
        BuildFamily("rugged_terrain", "環境：險峻地勢", "手牌空間解謎＋正回饋：每回合塞入【險峻地塊】，出牌推至最左或最右即消耗補甲", ContractCategory.SpecialRule,
        [
            Tier("rugged_terrain_1", "rugged_terrain", "環境：險峻地勢 I",
                "每回合抽牌後於手牌插入 1 張【險峻地塊】（不可打出、保留）。於玩家回合打牌／操牌將其移至手牌最左或最右側時自動消耗並獲得 2 點護甲！",
                ContractCategory.SpecialRule, 1, 170,
                new() { RuggedTerrainPerTurn = 1 },
                benefitSummary: "打牌推至邊界自動消耗並 +2 護甲"),
            Tier("rugged_terrain_2", "rugged_terrain", "環境：險峻地勢 II",
                "每回合於手牌插入 1 張【險峻地塊】（第 1、4、7...回合額外多塞 1 張）。於玩家回合將其移至手牌最左或最右側時自動消耗，每消耗 1 張獲得 2 點護甲！",
                ContractCategory.SpecialRule, 2, 380,
                new() { RuggedTerrainPerTurn = 1, RuggedTerrainExtraCycleBonus = 1 },
                benefitSummary: "每消耗 1 張地塊即獲得 +2 護甲")
        ], PreviewIconFile: "power_terrain.png"),

        BuildFamily("piercing_bolts", "目標：穿甲弩箭", "破甲專精＋正回饋：敵方對帶有護甲的玩家傷害提高（意圖即時顯示），高單傷反擊可補甲", ContractCategory.SpecialRule,
        [
            Tier("piercing_bolts_1", "piercing_bolts", "目標：穿甲弩箭 I",
                "全體敵人開場獲【穿甲弩箭 +25%】：攻擊帶有護甲（Block > 0）的玩家時傷害提高 25%（敵方意圖即時顯示變化）；【正收益】玩家單次攻擊 ≥15 傷害時獲得 3 點護甲！",
                ContractCategory.SpecialRule, 1, 170,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 25)] },
                benefitSummary: "單傷 ≥15 反擊時 +3 護甲"),
            Tier("piercing_bolts_2", "piercing_bolts", "目標：穿甲弩箭 II",
                "全體敵人開場獲【穿甲弩箭 +40%】：攻擊帶有護甲（Block > 0）的玩家時傷害提高 40%（敵方意圖即時顯示變化）；【正收益】玩家單次攻擊 ≥15 傷害時獲得 5 點護甲！",
                ContractCategory.SpecialRule, 2, 390,
                new() { EnemyStartPowers = [new(typeof(PiercingBoltsPower), 40)] },
                benefitSummary: "單傷 ≥15 反擊時 +5 護甲")
        ], PreviewIconFile: "power_piercing.png"),

        BuildFamily("low_visibility", "環境：低能見度", "雙面刃：隱藏敵方意圖，換取全隊小幅防禦格擋加成", ContractCategory.SpecialRule,
        [
            Tier("low_visibility_3", "low_visibility", "環境：低能見度 III",
                "隱藏所有敵人的行動意圖（顯示為 ?）。【正收益】全隊卡牌格擋值 +15%。",
                ContractCategory.SpecialRule, 3, 640,
                new() { HideEnemyIntents = true, PlayerBlockMultiplier = 1.15m },
                benefitSummary: "全隊格擋 +15%")
        ], PreviewIconFile: "power_ghost.png"),

        BuildFamily("inefficiency", "目標：效率低下", "雙面刃：洗牌塞入【暈眩】，每次洗牌僅補償多抽 1 張牌", ContractCategory.SpecialRule,
        [
            Tier("inefficiency_1", "inefficiency", "目標：效率低下 I",
                "洗牌時往棄牌堆加入 1 張【暈眩】。【正收益】每次洗牌立刻多抽 1 張牌。",
                ContractCategory.SpecialRule, 1, 130,
                new() { ShuffleDazedCount = 1, ShuffleBonusDraw = 1 },
                benefitSummary: "洗牌立刻多抽 +1 張牌"),
            Tier("inefficiency_2", "inefficiency", "目標：效率低下 II",
                "洗牌時往棄牌堆加入 2 張【暈眩】。【正收益】每次洗牌立刻多抽 1 張牌。",
                ContractCategory.SpecialRule, 2, 300,
                new() { ShuffleDazedCount = 2, ShuffleBonusDraw = 1 },
                benefitSummary: "洗牌立刻多抽 +1 張牌")
        ], PreviewIconFile: "power_card_cap.png"),

        BuildFamily("card_play_cap", "環境：交戰區", "高報酬雙面刃：限制單回合出牌張數，大幅強化全隊攻擊與格擋（精銳重牌流）", ContractCategory.SpecialRule,
        [
            Tier("card_play_cap_1", "card_play_cap", "環境：交戰區 I",
                "每回合最多打出 10 張牌。【雙面刃收益】全體玩家攻擊與格擋皆提升 +12%！",
                ContractCategory.SpecialRule, 1, 130,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 10)], PlayerAttackMultiplier = 1.12m, PlayerBlockMultiplier = 1.12m },
                benefitSummary: "精銳重牌紅利：攻防雙加 +12%"),
            Tier("card_play_cap_2", "card_play_cap", "環境：交戰區 II",
                "每回合最多打出 8 張牌。【雙面刃收益】全體玩家攻擊與格擋皆提升 +22%！",
                ContractCategory.SpecialRule, 2, 300,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 8)], PlayerAttackMultiplier = 1.22m, PlayerBlockMultiplier = 1.22m },
                benefitSummary: "精銳重牌紅利：攻防雙加 +22%"),
            Tier("card_play_cap_3", "card_play_cap", "環境：交戰區 III",
                "每回合最多打出 6 張牌。【雙面刃收益】全體玩家攻擊與格擋皆提升 +35%！",
                ContractCategory.SpecialRule, 3, 550,
                new() { PlayerStartPowers = [new(typeof(TempoShacklePower), 6)], PlayerAttackMultiplier = 1.35m, PlayerBlockMultiplier = 1.35m },
                benefitSummary: "精銳重牌紅利：攻防雙加 +35%")
        ], PreviewIconFile: "power_card_cap.png"),

        BuildFamily("last_line", "目標：最後防線", "防線檢定：被破甲強化敵人；開局給予會隨回合遞減歸零的【覆甲】守護前期", ContractCategory.SpecialRule,
        [
            Tier("last_line_2", "last_line", "目標：最後防線 II",
                "受敵方破甲傷害時所有存活敵人 +1 力量。【正收益】開戰全隊獲得 8 層【覆甲】（每回合補甲並逐回合遞減歸零）。",
                ContractCategory.SpecialRule, 2, 290,
                new() { LastLinePenaltyStrength = 1, PlayerStartPowers = [new(typeof(PlatingPower), 8)] },
                benefitSummary: "開戰全隊獲得 8 層【覆甲】（遞減歸零）"),
            Tier("last_line_3", "last_line", "目標：最後防線 III",
                "受敵方破甲傷害時所有存活敵人 +1 力量與 4 × 人數 護甲。【正收益】開戰全隊獲得 8 層【覆甲】（每回合補甲並逐回合遞減歸零）。",
                ContractCategory.SpecialRule, 3, 540,
                new() { LastLinePenaltyStrength = 1, LastLinePenaltyBlock = 4, PlayerStartPowers = [new(typeof(PlatingPower), 8)] },
                benefitSummary: "開戰全隊獲得 8 層【覆甲】（遞減歸零）")
        ], PreviewIconFile: "power_phalanx_link.png"),

        BuildFamily("enemy_multihit", "目標：反集群", "雙面刃：敵方多段連擊段數增加，我方開場獲少量荊棘反傷", ContractCategory.SpecialRule,
        [
            Tier("enemy_multihit_1", "enemy_multihit", "目標：反集群 I",
                "敵人多段攻擊段數 +1（受【連擊過載】影響的多段攻擊單段傷害調整為原傷 70%）。【正收益】全體玩家開場獲得 1 層荊棘。",
                ContractCategory.SpecialRule, 1, 210,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)], PlayerStartPowers = [new(typeof(ThornsPower), 1)] },
                benefitSummary: "開戰全隊獲 1 層荊棘"),
            Tier("enemy_multihit_2", "enemy_multihit", "目標：反集群 II",
                "敵人多段攻擊段數 +2（受【連擊過載】影響的多段攻擊單段傷害調整為原傷 70%）。【正收益】全體玩家開場獲得 2 層荊棘。",
                ContractCategory.SpecialRule, 2, 460,
                new() { EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 2)], PlayerStartPowers = [new(typeof(ThornsPower), 2)] },
                benefitSummary: "開戰全隊獲 2 層荊棘")
        ], PreviewIconFile: "power_multi_hit.png"),

        BuildFamily("enemy_artifact", "目標：抗性塗層", "雙面刃：敵方開場獲人工製品，我方同步獲得 1 層人工製品", ContractCategory.SpecialRule,
        [
            Tier("enemy_artifact_1", "enemy_artifact", "目標：抗性塗層 I",
                "開戰全體敵人獲 1 層人工製品。【正收益】全體玩家開戰獲 1 層人工製品。",
                ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 1)], PlayerStartPowers = [new(typeof(ArtifactPower), 1)] },
                benefitSummary: "開戰全隊 +1 人工製品"),
            Tier("enemy_artifact_2", "enemy_artifact", "目標：抗性塗層 II",
                "開戰全體敵人獲 2 層人工製品。【正收益】全體玩家開戰獲 1 層人工製品。",
                ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ArtifactPower), 2)], PlayerStartPowers = [new(typeof(ArtifactPower), 1)] },
                benefitSummary: "開戰全隊 +1 人工製品（敵 +2）")
        ], PreviewIconFile: "power_deflection.png"),

        BuildFamily("enemy_thorns", "目標：荊棘裝甲", "基礎規則：敵人開場獲得荊棘反傷", ContractCategory.SpecialRule,
        [
            Tier("enemy_thorns_1", "enemy_thorns", "目標：荊棘裝甲 I",
                "每場戰鬥開始時，所有敵人獲得 1 層荊棘。",
                ContractCategory.SpecialRule, 1, 100,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 1)] }),
            Tier("enemy_thorns_2", "enemy_thorns", "目標：荊棘裝甲 II",
                "每場戰鬥開始時，所有敵人獲得 2 層荊棘。",
                ContractCategory.SpecialRule, 2, 240,
                new() { EnemyStartPowers = [new(typeof(ThornsPower), 2)] })
        ], PreviewIconFile: "power_piercing.png"),

        BuildFamily("enemy_bloodthirst", "目標：嗜血反撲", "雙面刃：敵人破甲吸血，我方戰勝後少量奪取回血", ContractCategory.SpecialRule,
        [
            Tier("enemy_bloodthirst_1", "enemy_bloodthirst", "目標：嗜血反撲 I",
                "敵人獲【嗜血反撲 35%】（破甲回血 35%）。【正收益】每場戰勝後全體玩家額外回復 +2 HP！",
                ContractCategory.SpecialRule, 1, 140,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 35)], VictoryBonusHeal = 2 },
                benefitSummary: "戰勝全隊回復 +2 HP"),
            Tier("enemy_bloodthirst_2", "enemy_bloodthirst", "目標：嗜血反撲 II",
                "敵人獲【嗜血反撲 70%】（破甲回血 70%）。【正收益】每場戰勝後全體玩家額外回復 +4 HP！",
                ContractCategory.SpecialRule, 2, 300,
                new() { EnemyStartPowers = [new(typeof(BloodthirstPower), 70)], VictoryBonusHeal = 4 },
                benefitSummary: "戰勝全隊回復 +4 HP")
        ], PreviewIconFile: "power_bloodthirst.png"),

        BuildFamily("volatile_slug", "目標：高能源石蟲", "PRTS 戰術演習：敵人死亡自爆對全隊造成可格擋傷害（擊殺前留盾防爆），戰勝獲額外賞金", ContractCategory.SpecialRule,
        [
            Tier("volatile_slug_1", "volatile_slug", "目標：高能源石蟲 I",
                "所有敵人開場獲【高能自爆 6】：死亡時發生自爆，對全體存活玩家造成 6 點傷害（可被護甲格擋）。【正收益】每場戰勝全隊額外獲得 +15 金幣！",
                ContractCategory.SpecialRule, 1, 160,
                new() { EnemyStartPowers = [new(typeof(VolatileSlugPower), 6)], VolatileSlugDeathDamage = 6, VictoryBonusGold = 15 },
                benefitSummary: "擊殺前留盾防爆 · 戰勝額外 +15 金幣"),
            Tier("volatile_slug_2", "volatile_slug", "目標：高能源石蟲 II",
                "所有敵人開場獲【高能自爆 10】：死亡時發生自爆，對全體存活玩家造成 10 點傷害（可被護甲格擋）。【正收益】每場戰勝全隊額外獲得 +28 金幣！",
                ContractCategory.SpecialRule, 2, 370,
                new() { EnemyStartPowers = [new(typeof(VolatileSlugPower), 10)], VolatileSlugDeathDamage = 10, VictoryBonusGold = 28 },
                benefitSummary: "擊殺前留盾防爆 · 戰勝額外 +28 金幣")
        ], PreviewIconFile: "power_volatile.png"),

        BuildFamily("corrosive_gas", "環境：腐蝕氣體", "PRTS 經典流派檢定：削弱攻擊牌傷害，大幅強化非攻擊傷害（毒／充能球／能力）", ContractCategory.SpecialRule,
        [
            Tier("corrosive_gas_3", "corrosive_gas", "環境：腐蝕氣體 III",
                "玩家所有攻擊牌傷害降低 25%。【正收益】玩家所有非攻擊傷害（中毒、充能球、能力與藏品直傷）額外提升 +35%！",
                ContractCategory.SpecialRule, 3, 520,
                new() { PlayerAttackMultiplier = 0.75m, PlayerNonAttackDamageBonusFraction = 0.35m },
                benefitSummary: "非攻擊傷害（毒／球／能力）+35%")
        ], PreviewIconFile: "power_necrosis.png"),

        BuildFamily("breach_penalty", "目標：違約金", "尖滅測試能量控管：回合結束剩餘未花能量會幫敵人補甲，徹底花光能量下回合多抽 1 牌", ContractCategory.PlayerLimit,
        [
            Tier("breach_penalty_1", "breach_penalty", "目標：違約金 I",
                "玩家回合結束時，每剩餘 1 點未使用能量使全體敵人獲得 4 × 人數 護甲。【正收益】若當回合能量完全花光（剩 0），下回合開局額外抽 +1 張牌！",
                ContractCategory.PlayerLimit, 1, 120,
                new() { BreachPenaltyEnemyBlockPerEnergy = 4, BreachPenaltyZeroEnergyBonusDraw = 1 },
                benefitSummary: "花光能量（剩 0）：下回合抽 +1 牌"),
            Tier("breach_penalty_2", "breach_penalty", "目標：違約金 II",
                "玩家回合結束時，每剩餘 1 點未使用能量使全體敵人獲得 7 × 人數 護甲。【正收益】若當回合能量完全花光（剩 0），下回合開局額外抽 +1 張牌！",
                ContractCategory.PlayerLimit, 2, 270,
                new() { BreachPenaltyEnemyBlockPerEnergy = 7, BreachPenaltyZeroEnergyBonusDraw = 1 },
                benefitSummary: "花光能量（剩 0）：下回合抽 +1 牌")
        ], PreviewIconFile: "power_mecha_overload.png"),

        BuildFamily("targeted_erosion", "源石環境：目的性侵蝕", "尖滅測試高風險換能：打出能力牌時強化敵方護甲與力量，但我方立刻回能起動", ContractCategory.SpecialRule,
        [
            Tier("targeted_erosion_1", "targeted_erosion", "源石環境：目的性侵蝕 I",
                "每當玩家打出 1 張能力牌（Power），全體敵人獲得 5 × 人數 護甲與 +1 力量。【正收益】打出能力牌時立刻回復 +1 點能量！",
                ContractCategory.SpecialRule, 1, 130,
                new() { TargetedErosionEnemyBlock = 5, TargetedErosionEnemyStrength = 1, TargetedErosionPlayerEnergy = 1 },
                benefitSummary: "打出能力牌：立刻回復 +1 能量"),
            Tier("targeted_erosion_2", "targeted_erosion", "源石環境：目的性侵蝕 II",
                "每當玩家打出 1 張能力牌（Power），全體敵人獲得 9 × 人數 護甲與 +1 力量。【正收益】打出能力牌時立刻回復 +1 點能量！",
                ContractCategory.SpecialRule, 2, 300,
                new() { TargetedErosionEnemyBlock = 9, TargetedErosionEnemyStrength = 1, TargetedErosionPlayerEnergy = 1 },
                benefitSummary: "打出能力牌：立刻回復 +1 能量")
        ], PreviewIconFile: "power_nervous.png"),

        BuildFamily("mutual_multihit", "協定：雙向過載", "雙面刃：敵我雙方同時獲得多段攻擊增段（高爽感互拚局）", ContractCategory.SpecialRule,
        [
            Tier("mutual_multihit_1", "mutual_multihit", "協定：雙向過載 I",
                "開戰敵我雙方皆獲得 1 層【連擊過載】（多段攻擊段數 +1，單段傷害調整為原傷 70%）。",
                ContractCategory.SpecialRule, 1, 120,
                new()
                {
                    EnemyStartPowers = [new(typeof(MultiHitOverloadPower), 1)],
                    PlayerStartPowers = [new(typeof(MultiHitOverloadPower), 1)]
                },
                benefitSummary: "我方多段攻擊同步 +1 段"),
            Tier("mutual_multihit_2", "mutual_multihit", "協定：雙向過載 II",
                "開戰敵我雙方皆獲得 2 層【連擊過載】（多段攻擊段數 +2，單段傷害調整為原傷 70%）。",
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
                ContractCategory.Multiplayer, 1, 230,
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
                ContractCategory.Multiplayer, 2, 500,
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
                ContractCategory.Multiplayer, 1, 210,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 20)], PlayerTurnStartBonusBlock = 5 },
                benefitSummary: "每回合全隊每人 +5 聯合護盾"),
            Tier("mp_fate_chain_2", "mp_fate_chain", "協同：命運鎖鏈 II",
                "開戰全隊獲【命運鎖鏈 35%】：破甲傷害連帶波及隊友 35%。【雙面刃收益】每回合開始全隊每人獲得 +8 聯合護盾！",
                ContractCategory.Multiplayer, 2, 460,
                new() { PlayerStartPowers = [new(typeof(FateChainPower), 35)], PlayerTurnStartBonusBlock = 8 },
                benefitSummary: "每回合全隊每人 +8 聯合護盾")
        ], PreviewIconFile: "power_fate_chain.png", MultiplayerOnly: true),

        BuildFamily("mp_death_frenzy", "協同：陣亡狂潮", "多人雙面刃：隊友陣亡觸發敵方狂暴，但全員生還通關獲獎金與微幅補血", ContractCategory.Multiplayer,
        [
            Tier("mp_death_frenzy_1", "mp_death_frenzy", "協同：陣亡狂潮 I",
                "任一隊友陣亡時敵人回血 20% 並 +2 力量。【雙面刃收益】全員存活贏得戰鬥時，全隊獲得 +25 金幣與回復 +2 HP！",
                ContractCategory.Multiplayer, 1, 190,
                new()
                {
                    TeammateDeathEnemyHealFraction = 0.20m,
                    TeammateDeathEnemyStrength = 2,
                    SurvivalVictoryBonusGold = 25,
                    SurvivalVictoryBonusHeal = 2
                },
                benefitSummary: "全員生還通關：+25 金幣、+2 HP"),
            Tier("mp_death_frenzy_2", "mp_death_frenzy", "協同：陣亡狂潮 II",
                "任一隊友陣亡時敵人回血 30% 並 +4 力量。【雙面刃收益】全員存活贏得戰鬥時，全隊獲得 +45 金幣與回復 +3 HP！",
                ContractCategory.Multiplayer, 2, 430,
                new()
                {
                    TeammateDeathEnemyHealFraction = 0.30m,
                    TeammateDeathEnemyStrength = 4,
                    SurvivalVictoryBonusGold = 45,
                    SurvivalVictoryBonusHeal = 3
                },
                benefitSummary: "全員生還通關：+45 金幣、+3 HP")
        ], PreviewIconFile: "power_bloodthirst.png", MultiplayerOnly: true),

        BuildFamily("mp_fire_rotation", "協同：火力輪換", "多人專屬（促融共競靈感）：每回合輪換 1 位「主攻手」增傷，其餘隊友降攻轉支援防禦", ContractCategory.Multiplayer,
        [
            Tier("mp_fire_rotation_1", "mp_fire_rotation", "協同：火力輪換 I",
                "每回合輪換指定 1 名隊友獲得【主攻手】（攻擊傷害 +25%），其餘支援位隊友本回合攻擊傷害 -30%（逼迫隊友輪流打爆發、支援位專注護盾與上易傷）！",
                ContractCategory.Multiplayer, 1, 190,
                new() { FireRotationPrimaryBonus = 0.25m, FireRotationSupportPenalty = 0.30m },
                benefitSummary: "輪值主攻手攻擊傷害 +25%"),
            Tier("mp_fire_rotation_2", "mp_fire_rotation", "協同：火力輪換 II",
                "每回合輪換指定 1 名隊友獲得【主攻手】（攻擊傷害 +35%），其餘支援位隊友本回合攻擊傷害 -45%！",
                ContractCategory.Multiplayer, 2, 430,
                new() { FireRotationPrimaryBonus = 0.35m, FireRotationSupportPenalty = 0.45m },
                benefitSummary: "輪值主攻手攻擊傷害 +35%")
        ], PreviewIconFile: "power_fire_rotation.png", MultiplayerOnly: true),

        BuildFamily("mp_squad_breach", "協同：戰線連坐", "多人專屬防線檢定：一人破甲強化全敵；整回合全員零破甲則下回合全隊 +1 能量", ContractCategory.Multiplayer,
        [
            Tier("mp_squad_breach_1", "mp_squad_breach", "協同：戰線連坐 I",
                "每當任一隊友承受敵方破甲傷害時，所有存活敵人立刻獲得 +1 力量（每回合每名隊友最多觸發 1 次）。【正收益】若整回合全隊全員「0 破甲」，下回合開始全隊每人額外 +1 能量！",
                ContractCategory.Multiplayer, 1, 190,
                new() { SquadBreachEnemyStrength = 1, SquadZeroBreachBonusEnergy = 1 },
                benefitSummary: "全員零破甲完美防禦：下回合全隊 +1 能量"),
            Tier("mp_squad_breach_2", "mp_squad_breach", "協同：戰線連坐 II",
                "每當任一隊友承受敵方破甲傷害時，所有存活敵人立刻獲得 +1 力量且往全隊棄牌堆塞入 1 張【暈眩】（每回合首次破甲觸發塞牌）。【正收益】若整回合全隊全員「0 破甲」，下回合開始全隊每人額外 +1 能量！",
                ContractCategory.Multiplayer, 2, 440,
                new() { SquadBreachEnemyStrength = 1, SquadBreachDazedCount = 1, SquadZeroBreachBonusEnergy = 1 },
                benefitSummary: "全員零破甲完美防禦：下回合全隊 +1 能量")
        ], PreviewIconFile: "power_squad_breach.png", MultiplayerOnly: true),

        BuildFamily("mp_shared_logistics", "協同：資源統籌", "多人專屬接力制：限制單人出牌上限，打滿上限立刻為其他隊友回能並抽牌", ContractCategory.Multiplayer,
        [
            Tier("mp_shared_logistics_1", "mp_shared_logistics", "協同：資源統籌 I",
                "單名玩家每回合最多只能打出 6 張牌。【雙面刃收益】每當一名隊友打滿 6 張上限時，場上其他所有存活隊友立刻回復 +1 能量並抽 1 張牌！",
                ContractCategory.Multiplayer, 1, 180,
                new() { SharedLogisticsCardCap = 6 },
                benefitSummary: "打滿 6 張上限：其他隊友立刻 +1 能量、抽 1 牌"),
            Tier("mp_shared_logistics_2", "mp_shared_logistics", "協同：資源統籌 II",
                "單名玩家每回合最多只能打出 5 張牌。【雙面刃收益】每當一名隊友打滿 5 張上限時，場上其他所有存活隊友立刻回復 +1 能量並抽 1 張牌！",
                ContractCategory.Multiplayer, 2, 420,
                new() { SharedLogisticsCardCap = 5 },
                benefitSummary: "打滿 5 張上限：其他隊友立刻 +1 能量、抽 1 牌")
        ], PreviewIconFile: "power_shared_logistics.png", MultiplayerOnly: true),

        BuildFamily("mp_phalanx_link", "協同：盾陣聯防", "多人專屬團隊護盾：敵攻上升且自身降盾，但護甲同步分攤給血量最低的隊友", ContractCategory.Multiplayer,
        [
            Tier("mp_phalanx_link_1", "mp_phalanx_link", "協同：盾陣聯防 I",
                "敵方攻擊傷害 +20%，且所有玩家自身格擋效率 -20%。【雙面刃收益】每當任一玩家透過卡牌或能力獲得護甲時，血量比例最低的 1 名其他存活隊友同步分得該護甲值的 30%！",
                ContractCategory.Multiplayer, 1, 200,
                new() { EnemyAttackBonus = 0.20m, PlayerBlockMultiplier = 0.80m, PhalanxShareFraction = 0.30m },
                benefitSummary: "獲得護甲時分給血最低隊友 30% 護甲"),
            Tier("mp_phalanx_link_2", "mp_phalanx_link", "協同：盾陣聯防 II",
                "敵方攻擊傷害 +35%，且所有玩家自身格擋效率 -20%。【雙面刃收益】每當任一玩家透過卡牌或能力獲得護甲時，血量比例最低的 1 名其他存活隊友同步分得該護甲值的 25%！",
                ContractCategory.Multiplayer, 2, 450,
                new() { EnemyAttackBonus = 0.35m, PlayerBlockMultiplier = 0.80m, PhalanxShareFraction = 0.25m },
                benefitSummary: "獲得護甲時分給血最低隊友 25% 護甲")
        ], PreviewIconFile: "power_phalanx_link.png", MultiplayerOnly: true),

        BuildFamily("mp_comms_jam", "協同：通訊干擾", "多人專屬回合接力：全隊少抽 1 牌，但先結束回合能幫尚未收尾的隊友即時抽牌補甲", ContractCategory.Multiplayer,
        [
            Tier("mp_comms_jam_1", "mp_comms_jam", "協同：通訊干擾 I",
                "全體玩家每回合基礎抽牌 -1。【雙面刃收益】每當任一隊友主動結束回合時，所有尚未結束回合的其他存活隊友立刻抽 1 張牌（每名隊友每回合限觸發 1 次）！",
                ContractCategory.Multiplayer, 1, 170,
                new() { EveryTurnDrawPenalty = 1, CommsJamRelayDraw = 1 },
                benefitSummary: "先結束回合：尚未收尾的隊友立刻抽 1 張牌"),
            Tier("mp_comms_jam_2", "mp_comms_jam", "協同：通訊干擾 II",
                "全體玩家每回合基礎抽牌 -1 且第 1 回合能量 -1。【雙面刃收益】每當任一隊友主動結束回合時，尚未結束回合的其他隊友立刻抽 1 張牌且全隊獲得 +6 護甲！",
                ContractCategory.Multiplayer, 2, 390,
                new() { EveryTurnDrawPenalty = 1, FirstTurnEnergyPenalty = 1, CommsJamRelayDraw = 1, CommsJamRelayBlock = 6 },
                benefitSummary: "先結束回合：隊友抽 1 張牌且全隊 +6 護甲")
        ], PreviewIconFile: "power_comms_jam.png", MultiplayerOnly: true)
    ];

    public static ContractOriginKind ResolveOriginKind(string familyId) => familyId switch
    {
        "apex_blood_knight" or "apex_frostnova" or "zizai_shield_check" or "nervous_impairment" or "enemy_enrage" or
        "mp_fire_rotation" or "mp_shared_logistics" =>
            ContractOriginKind.ArknightsInspired,

        "formation_synergy" or "frontline_advance" or "deflection_field" or "enemy_start_block" or
        "enemy_start_str" or "heal_reduce" or "shop_tax" or "gold_cut" or "reward_card_cut" or
        "enemy_artifact" or "enemy_thorns" or "enemy_bloodthirst" or "mutual_multihit" or
        "mp_focus_hunt" or "mp_fate_chain" or "mp_death_frenzy" or
        "mp_squad_breach" or "mp_phalanx_link" or "mp_comms_jam" =>
            ContractOriginKind.SpireOriginal,

        _ => ContractOriginKind.OfficialArknights
    };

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
        bool IsApex = false,
        bool SamiDlcOnly = false) =>
        new(familyId, name, summary, category, tiers, PreviewIconFile, MultiplayerOnly, IsApex, ResolveOriginKind(familyId), SamiDlcOnly);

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
        int count = 3,
        bool samiDlcEnabled = false)
    {
        var takenFamilies = new HashSet<string>(StringComparer.Ordinal);
        int signedApexCount = 0;
        int signedDlcEndingCount = 0;
        foreach (string tagId in alreadySelectedTagIds)
        {
            if (TryGet(tagId, out ContractDefinition def))
            {
                takenFamilies.Add(def.FamilyId);
                if (def.Category == ContractCategory.DlcEnding)
                {
                    signedDlcEndingCount++;
                }
                else if (def.Category == ContractCategory.Apex)
                {
                    signedApexCount++;
                }
            }
        }

        bool canRollDlcEnding = samiDlcEnabled && signedDlcEndingCount < 1; // 每局 DLC 結局嚴格限定最多 1 個！
        bool canRollApex = signedApexCount < MaxApexPerRun;
        var availableNormal = Families
            .Where(f => !f.IsApex && f.Category != ContractCategory.DlcEnding && !takenFamilies.Contains(f.FamilyId) && (!f.MultiplayerOnly || isMultiplayer) && (!f.SamiDlcOnly || samiDlcEnabled))
            .ToList();
        var availableDlcEndings = canRollDlcEnding
            ? Families.Where(f => f.Category == ContractCategory.DlcEnding && !takenFamilies.Contains(f.FamilyId) && (!f.MultiplayerOnly || isMultiplayer)).ToList()
            : [];
        var availableApex = canRollApex
            ? Families.Where(f => f.Category == ContractCategory.Apex && !takenFamilies.Contains(f.FamilyId) && (!f.MultiplayerOnly || isMultiplayer) && (!f.SamiDlcOnly || samiDlcEnabled)).ToList()
            : [];

        var chosen = new List<ContractFamily>(count);

        // 每輪 3 選 1 最多出現 1 張壓軸協議（若啟用銀凇 DLC 且尚未選定本局唯一結局，優先有機會抽出 1 項 DLC 結局）
        bool rollSpecial = availableNormal.Count < count || rng.Next(100) < (canRollDlcEnding ? 55 : 45);
        if (rollSpecial)
        {
            if (availableDlcEndings.Count > 0 && (availableApex.Count == 0 || rng.Next(100) < 55))
            {
                chosen.Add(availableDlcEndings[rng.Next(availableDlcEndings.Count)]);
            }
            else if (availableApex.Count > 0)
            {
                chosen.Add(availableApex[rng.Next(availableApex.Count)]);
            }
            else if (availableDlcEndings.Count > 0)
            {
                chosen.Add(availableDlcEndings[rng.Next(availableDlcEndings.Count)]);
            }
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

    /// <summary>整局已通關的普通／菁英／Boss 戰鬥場次（供「生還者合約」全場追溯計算）。</summary>
    public int NormalCombatWins { get; set; }
    public int EliteCombatWins { get; set; }
    public int BossCombatWins { get; set; }

    /// <summary>絕境協議（A10+ 模式）：取消一般詞條雙面刃正收益、第 3 幕關底轉盤追加終極協議與第 3 隻隨機 Boss。</summary>
    public bool AbyssModeActive { get; set; }
    public bool AbyssFinalBossTriggered { get; set; }
    public bool AbyssFinalBossInProgress { get; set; }
    public bool AbyssFinalBossCompleted { get; set; }
    public string? AbyssBonusApexTagId { get; set; }
    public string? AbyssBonusBossId { get; set; }
    public int BonusCollectiblePicks { get; set; }

    /// <summary>《探索者的銀凇止境》（IS#4 薩米肉鴿）DLC 狀態：坍縮值、生效範式、國度節點、密文板與異格蛻變。</summary>
    public SamiRunState Sami { get; set; } = new();

    public void Normalize()
    {
        if (SchemaVersion <= 0) SchemaVersion = 5;
        if (NormalCombatWins < 0) NormalCombatWins = 0;
        if (EliteCombatWins < 0) EliteCombatWins = 0;
        if (BossCombatWins < 0) BossCombatWins = 0;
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
        if (BonusCollectiblePicks < 0) BonusCollectiblePicks = 0;
        Sami ??= new SamiRunState();
        Sami.Normalize();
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
        Math.Max(0, TotalRiskLevel / CollectibleCatalog.RiskPerCollectible) + Math.Max(0, BonusCollectiblePicks);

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
    public IEnumerable<ContractEffectSpec> ActiveEffectSpecs
    {
        get
        {
            foreach (ContractDefinition def in ActiveDefinitions)
            {
                yield return def.Effects;
                if (Sami != null && Sami.IsAlterSigned(def.FamilyId) &&
                    SamiDlcCatalog.TryGetAlterVariant(def.FamilyId, out SamiAlterVariantDefinition alter))
                {
                    yield return alter.ExtraEffects;
                }
            }
        }
    }

    [JsonIgnore]
    public int TotalRiskLevel
    {
        get
        {
            int risk = ActiveDefinitions.Sum(d =>
            {
                int extra = Sami != null && Sami.IsAlterSigned(d.FamilyId) &&
                            SamiDlcCatalog.TryGetAlterVariant(d.FamilyId, out SamiAlterVariantDefinition alter)
                    ? alter.ExtraRisk
                    : 0;
                return d.RiskLevel + extra;
            });

            if (Sami is { Enabled: true })
            {
                foreach ((string pid, int lv) in Sami.ActiveParadigms)
                {
                    if (SamiDlcCatalog.TryGetParadigm(pid, out SamiParadigmDefinition pDef))
                    {
                        risk += lv * pDef.RiskPerLevel;
                    }
                }
            }

            return risk;
        }
    }

    [JsonIgnore]
    public int SignedApexCount => ActiveDefinitions.Count(d => d.Category == ContractCategory.Apex);

    [JsonIgnore]
    public int SignedDlcEndingCount => ActiveDefinitions.Count(d => d.Category == ContractCategory.DlcEnding);

    [JsonIgnore]
    public bool HasSignedDlcEnding => SignedDlcEndingCount > 0;

    [JsonIgnore]
    public int BaseContractScore
    {
        get
        {
            int score = ActiveDefinitions.Sum(d =>
            {
                if (Sami != null && Sami.IsAlterSigned(d.FamilyId) &&
                    SamiDlcCatalog.TryGetAlterVariant(d.FamilyId, out SamiAlterVariantDefinition alter))
                {
                    return (int)DifficultyMath.RoundAwayFromZero(d.ScorePoints * alter.ScoreMultiplier);
                }

                return d.ScorePoints;
            });

            if (Sami is { Enabled: true })
            {
                foreach ((string pid, int lv) in Sami.ActiveParadigms)
                {
                    if (SamiDlcCatalog.TryGetParadigm(pid, out SamiParadigmDefinition pDef))
                    {
                        score += lv >= 2 ? pDef.Level2Score : pDef.Level1Score;
                    }
                }
            }

            return score;
        }
    }

    [JsonIgnore]
    public decimal ExtraEnemyHpBonusFraction => ActiveEffectSpecs.Sum(e => e.EnemyHpBonus);

    [JsonIgnore]
    public decimal ExtraEnemyAttackBonusFraction => ActiveEffectSpecs.Sum(e => e.EnemyAttackBonus);

    [JsonIgnore]
    public decimal ExtraEnemyBlockBonusFraction => ActiveEffectSpecs.Sum(e => e.EnemyBlockBonus);

    [JsonIgnore]
    public int EnemyStartBlock => ActiveEffectSpecs.Sum(e => e.EnemyStartBlock);

    [JsonIgnore]
    public int EnemyEndTurnBlock => ActiveEffectSpecs.Sum(e => e.EnemyEndTurnBlock);

    public IEnumerable<ContractPowerGrant> GetEnemyStartPowers() =>
        ActiveEffectSpecs.SelectMany(e => e.EnemyStartPowers);

    private static bool IsPlayerNegativeDebuffPower(Type powerType) =>
        powerType == typeof(NervousImpairmentPower) ||
        powerType == typeof(NecrosisImpairmentPower) ||
        powerType == typeof(TempoShacklePower) ||
        powerType == typeof(FateChainPower) ||
        powerType == typeof(VulnerablePower) ||
        powerType == typeof(WeakPower) ||
        powerType == typeof(FrailPower);

    public IEnumerable<ContractPowerGrant> GetPlayerStartPowers()
    {
        IEnumerable<ContractPowerGrant> all = ActiveDefinitions.SelectMany(d => d.Effects.PlayerStartPowers);
        return AbyssModeActive
            ? all.Where(g => IsPlayerNegativeDebuffPower(g.PowerType))
            : all;
    }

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
        Math.Clamp(
            ActiveDefinitions.Aggregate(1m, (acc, d) =>
            {
                decimal m = d.Effects.PlayerAttackMultiplier;
                return AbyssModeActive && m > 1m ? acc : acc * m;
            }),
            0.25m,
            3.00m);

    [JsonIgnore]
    public decimal HealMultiplier =>
        Math.Clamp(ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.HealMultiplier), 0.20m, 2.50m);

    [JsonIgnore]
    public decimal PlayerBlockMultiplier =>
        Math.Clamp(
            ActiveDefinitions.Aggregate(1m, (acc, d) =>
            {
                decimal m = d.Effects.PlayerBlockMultiplier;
                return AbyssModeActive && m > 1m ? acc : acc * m;
            }),
            0.25m,
            3.00m);

    [JsonIgnore]
    public decimal ShopPriceMultiplier
    {
        get
        {
            decimal mult = ActiveEffectSpecs.Aggregate(1m, (acc, e) => acc * e.ShopPriceMultiplier);
            if (Sami is { Enabled: true })
            {
                int paradoxLv = Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmParadox);
                if (paradoxLv == 1) mult *= 1.30m;
                else if (paradoxLv >= 2) mult *= 1.50m;
            }

            return mult;
        }
    }

    [JsonIgnore]
    public decimal GoldMultiplier =>
        ActiveDefinitions.Aggregate(1m, (acc, d) => acc * d.Effects.GoldMultiplier);

    [JsonIgnore]
    public decimal CombatMaxHpReductionFraction =>
        Math.Clamp(ActiveDefinitions.Sum(d => d.Effects.CombatMaxHpReductionFraction), 0m, 0.75m);

    [JsonIgnore]
    public decimal EnemyCombatMaxHpReductionFraction =>
        AbyssModeActive ? 0m : Math.Clamp(ActiveDefinitions.Sum(d => d.Effects.EnemyCombatMaxHpReductionFraction), 0m, 0.50m);

    [JsonIgnore]
    public int StrategicDispatchTriggerEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.StrategicDispatchTriggerEnergy);

    [JsonIgnore]
    public int StrategicDispatchTriggerDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.StrategicDispatchTriggerDraw);

    [JsonIgnore]
    public int NutritiousVictoryMaxHp => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.NutritiousVictoryMaxHp);

    [JsonIgnore]
    public int NervousImpairmentBurstDamage => ActiveEffectSpecs.Max(e => (int?)e.NervousImpairmentBurstDamage) ?? 0;

    [JsonIgnore]
    public int NervousImpairmentBurstWeak => ActiveEffectSpecs.Max(e => (int?)e.NervousImpairmentBurstWeak) ?? 0;

    [JsonIgnore]
    public int NervousImpairmentBurstFrail => ActiveEffectSpecs.Max(e => (int?)e.NervousImpairmentBurstFrail) ?? 0;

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
    public int FireAndSteelSingleTargetPercent => ActiveDefinitions.Max(d => (int?)d.Effects.FireAndSteelSingleTargetPercent) ?? 0;

    [JsonIgnore]
    public int ApexZizaiSingleTargetBlock => ActiveDefinitions.Max(d => (int?)d.Effects.ApexZizaiSingleTargetBlock) ?? 0;

    [JsonIgnore]
    public bool ManfredDodgeActive => ActiveDefinitions.Any(d => d.Effects.ManfredDodgeActive);

    [JsonIgnore]
    public int EnemyDeathAllyStrength => ActiveDefinitions.Sum(d => d.Effects.EnemyDeathAllyStrength);

    [JsonIgnore]
    public int EnemyUnblockedHitGainThorns => ActiveDefinitions.Sum(d => d.Effects.EnemyUnblockedHitGainThorns);

    [JsonIgnore]
    public int FrostNovaSingleTargetBlock => ActiveDefinitions.Max(d => (int?)d.Effects.FrostNovaSingleTargetBlock) ?? 0;

    [JsonIgnore]
    public int PatriotMarchSingleTargetPercent => ActiveDefinitions.Max(d => (int?)d.Effects.PatriotMarchSingleTargetPercent) ?? 0;

    [JsonIgnore]
    public int SarkazSentinelStrength => ActiveEffectSpecs.Sum(e => e.SarkazSentinelStrength);

    [JsonIgnore]
    public int SarkazSentinelBlock => ActiveEffectSpecs.Sum(e => e.SarkazSentinelBlock);

    [JsonIgnore]
    public int NecrosisBurstDamage => ActiveEffectSpecs.Sum(e => e.NecrosisBurstDamage);

    [JsonIgnore]
    public int NecrosisBurstWeak => ActiveEffectSpecs.Sum(e => e.NecrosisBurstWeak);

    [JsonIgnore]
    public int VolatileSlugDeathDamage => ActiveEffectSpecs.Sum(e => e.VolatileSlugDeathDamage);

    [JsonIgnore]
    public bool SamiWillActive => ActiveEffectSpecs.Any(e => e.SamiWillActive);

    [JsonIgnore]
    public bool SamiEntropyActive => ActiveEffectSpecs.Any(e => e.SamiEntropyActive);

    [JsonIgnore]
    public bool SamiGardenerActive => ActiveEffectSpecs.Any(e => e.SamiGardenerActive);

    [JsonIgnore]
    public bool SamiSandsActive => ActiveEffectSpecs.Any(e => e.SamiSandsActive);

    [JsonIgnore]
    public int MechaLockdownPercent => ActiveDefinitions.Max(d => (int?)d.Effects.MechaLockdownPercent) ?? 0;

    [JsonIgnore]
    public decimal EnemyAttackDamageTakenMultiplier =>
        Math.Clamp(
            ActiveDefinitions.Aggregate(1m, (acc, d) =>
            {
                decimal m = d.Effects.EnemyAttackDamageTakenMultiplier;
                return AbyssModeActive && m > 1m ? acc : acc * m;
            }),
            0.35m,
            2.00m);

    [JsonIgnore]
    public decimal EnemyNonAttackDamageTakenMultiplier =>
        Math.Clamp(
            ActiveDefinitions.Aggregate(1m, (acc, d) =>
            {
                decimal m = d.Effects.EnemyNonAttackDamageTakenMultiplier;
                return AbyssModeActive && m > 1m ? acc : acc * m;
            }),
            0.35m,
            2.00m);

    [JsonIgnore]
    public int DeflectionFieldBaseStacks => ActiveEffectSpecs.Sum(e => e.DeflectionFieldBaseStacks);

    [JsonIgnore]
    public int DeflectionFieldPerExtraPlayer => ActiveEffectSpecs.Sum(e => e.DeflectionFieldPerExtraPlayer);

    public int GetEffectiveDeflectionFieldStacks(int playerCount)
    {
        if (DeflectionFieldBaseStacks <= 0) return 0;
        int extraPlayers = Math.Max(0, playerCount - 1);
        return DeflectionFieldBaseStacks + (extraPlayers * DeflectionFieldPerExtraPlayer);
    }

    [JsonIgnore]
    public int BattlefieldGhostPercent => ActiveDefinitions.Max(d => (int?)d.Effects.BattlefieldGhostPercent) ?? 0;

    [JsonIgnore]
    public decimal PlayerNonAttackDamageBonusFraction =>
        AbyssModeActive ? 0m : ActiveDefinitions.Sum(d => d.Effects.PlayerNonAttackDamageBonusFraction);

    [JsonIgnore]
    public int BreachPenaltyEnemyBlockPerEnergy => ActiveDefinitions.Sum(d => d.Effects.BreachPenaltyEnemyBlockPerEnergy);

    [JsonIgnore]
    public int BreachPenaltyZeroEnergyBonusDraw =>
        AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.BreachPenaltyZeroEnergyBonusDraw);

    [JsonIgnore]
    public int TargetedErosionEnemyBlock => ActiveDefinitions.Sum(d => d.Effects.TargetedErosionEnemyBlock);

    [JsonIgnore]
    public int TargetedErosionEnemyStrength => ActiveDefinitions.Sum(d => d.Effects.TargetedErosionEnemyStrength);

    [JsonIgnore]
    public int TargetedErosionPlayerEnergy =>
        AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.TargetedErosionPlayerEnergy);

    [JsonIgnore]
    public int HeraldAuraPercent => ActiveDefinitions.Max(d => (int?)d.Effects.HeraldAuraPercent) ?? 0;

    [JsonIgnore]
    public int RhineEngineerHealPercent => ActiveDefinitions.Max(d => (int?)d.Effects.RhineEngineerHealPercent) ?? 0;

    [JsonIgnore]
    public int TopSecretFlatBlockPenalty => ActiveDefinitions.Sum(d => d.Effects.TopSecretFlatBlockPenalty);

    [JsonIgnore]
    public int NutritiousVictoryHeal => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.NutritiousVictoryHeal);

    [JsonIgnore]
    public int NutritiousVictoryGold => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.NutritiousVictoryGold);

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

    [JsonIgnore]
    public decimal FireRotationPrimaryBonus => ActiveDefinitions.Max(d => (decimal?)d.Effects.FireRotationPrimaryBonus) ?? 0m;

    [JsonIgnore]
    public decimal FireRotationSupportPenalty => ActiveDefinitions.Max(d => (decimal?)d.Effects.FireRotationSupportPenalty) ?? 0m;

    [JsonIgnore]
    public int SquadBreachEnemyStrength => ActiveDefinitions.Sum(d => d.Effects.SquadBreachEnemyStrength);

    [JsonIgnore]
    public int SquadBreachDazedCount => ActiveDefinitions.Sum(d => d.Effects.SquadBreachDazedCount);

    [JsonIgnore]
    public int SquadZeroBreachBonusEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.SquadZeroBreachBonusEnergy);

    [JsonIgnore]
    public int SharedLogisticsCardCap
    {
        get
        {
            int min = int.MaxValue;
            foreach (ContractDefinition d in ActiveDefinitions)
            {
                if (d.Effects.SharedLogisticsCardCap > 0 && d.Effects.SharedLogisticsCardCap < min)
                {
                    min = d.Effects.SharedLogisticsCardCap;
                }
            }

            return min == int.MaxValue ? 0 : min;
        }
    }

    [JsonIgnore]
    public decimal PhalanxShareFraction => AbyssModeActive ? 0m : ActiveDefinitions.Max(d => (decimal?)d.Effects.PhalanxShareFraction) ?? 0m;

    [JsonIgnore]
    public int CommsJamRelayDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.CommsJamRelayDraw);

    [JsonIgnore]
    public int CommsJamRelayBlock => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.CommsJamRelayBlock);

    // === 階段 2：風險與收益並存正回饋聚合屬性（絕境協議模式下全數關閉） ===
    [JsonIgnore]
    public int VictoryBonusGold => AbyssModeActive ? 0 : ActiveEffectSpecs.Sum(e => e.VictoryBonusGold);

    [JsonIgnore]
    public int VictoryBonusHeal => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.VictoryBonusHeal);

    [JsonIgnore]
    public int SurvivalVictoryBonusGold => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.SurvivalVictoryBonusGold);

    [JsonIgnore]
    public int SurvivalVictoryBonusHeal => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.SurvivalVictoryBonusHeal);

    [JsonIgnore]
    public decimal EarlyThreeTurnsPlayerAttackBonus => AbyssModeActive ? 0m : ActiveDefinitions.Sum(d => d.Effects.EarlyThreeTurnsPlayerAttackBonus);

    [JsonIgnore]
    public int PlayerCombatStartBonusBlock => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerCombatStartBonusBlock);

    [JsonIgnore]
    public int PlayerFirstTurnBonusDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerFirstTurnBonusDraw);

    [JsonIgnore]
    public int PlayerFirstTurnBonusEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerFirstTurnBonusEnergy);

    [JsonIgnore]
    public int PlayerSecondTurnBonusDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerSecondTurnBonusDraw);

    [JsonIgnore]
    public int PlayerSecondTurnBonusEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerSecondTurnBonusEnergy);

    [JsonIgnore]
    public int PlayerTurnStartBonusBlock => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.PlayerTurnStartBonusBlock);

    [JsonIgnore]
    public int ShuffleBonusDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.ShuffleBonusDraw);

    [JsonIgnore]
    public int ShuffleBonusEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.ShuffleBonusEnergy);

    [JsonIgnore]
    public int EnemyBlockBrokenRewardBlock => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.EnemyBlockBrokenRewardBlock);

    [JsonIgnore]
    public int EnemyBlockBrokenRewardEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.EnemyBlockBrokenRewardEnergy);

    [JsonIgnore]
    public int FocusHuntTargetBonusEnergy => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.FocusHuntTargetBonusEnergy);

    [JsonIgnore]
    public int FocusHuntTargetBonusDraw => AbyssModeActive ? 0 : ActiveDefinitions.Sum(d => d.Effects.FocusHuntTargetBonusDraw);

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
        NormalCombatWins = other.NormalCombatWins;
        EliteCombatWins = other.EliteCombatWins;
        BossCombatWins = other.BossCombatWins;
        AbyssModeActive = other.AbyssModeActive;
        AbyssFinalBossTriggered = other.AbyssFinalBossTriggered;
        AbyssFinalBossInProgress = other.AbyssFinalBossInProgress;
        AbyssFinalBossCompleted = other.AbyssFinalBossCompleted;
        AbyssBonusApexTagId = other.AbyssBonusApexTagId;
        AbyssBonusBossId = other.AbyssBonusBossId;
        BonusCollectiblePicks = other.BonusCollectiblePicks;
        Sami = other.Sami != null ? other.Sami.Clone() : new SamiRunState();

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
    bool IsSupportMode = false,
    decimal AbyssBonusMultiplier = 1.0m);

public static class ContractScoring
{
    public const int FloorProgressWeightPerRisk = 5;
    public const decimal AbyssVictoryScoreMultiplier = 1.30m;

    public static readonly (string Grade, int MinScore)[] GradeThresholds =
    [
        ("EX", 25000),
        ("SSS", 18000),
        ("SS", 12000),
        ("S", 7500),
        ("A", 4000),
        ("B", 1800),
        ("C", 1)
    ];

    public static string EvaluateGrade(int finalScore)
    {
        foreach ((string grade, int minScore) in GradeThresholds)
        {
            if (finalScore >= minScore)
            {
                return grade;
            }
        }

        return "-";
    }

    public static (string? NextGrade, int RemainingPoints, int NextThreshold, float SegmentProgress) GetNextGradeInfo(int finalScore)
    {
        int score = Math.Max(0, finalScore);
        // 由低往高尋找第一個尚未達標的評級
        for (int i = GradeThresholds.Length - 1; i >= 0; i--)
        {
            (string grade, int threshold) = GradeThresholds[i];
            if (score < threshold)
            {
                int prevThreshold = i + 1 < GradeThresholds.Length ? GradeThresholds[i + 1].MinScore : 0;
                int span = Math.Max(1, threshold - prevThreshold);
                float progress = Math.Clamp((score - prevThreshold) / (float)span, 0f, 1f);
                return (grade, threshold - score, threshold, progress);
            }
        }

        return (null, 0, GradeThresholds[0].MinScore, 1f);
    }

    public static ContractScoreBreakdown Calculate(
        DifficultyRunConfig difficultyConfig,
        ContractRunState contractState,
        int totalFloors,
        bool isVictory)
    {
        int risk = contractState.TotalRiskLevel;
        int baseScore = contractState.BaseContractScore;
        int floorScore = Math.Max(0, totalFloors) * risk * FloorProgressWeightPerRisk;

        decimal totalInitialBonusPercent =
            (difficultyConfig.HpBonusBp + difficultyConfig.AttackBonusBp + difficultyConfig.BlockBonusBp) / 100m;
        decimal actDiffMult = 1m + (totalInitialBonusPercent * 0.004m);
        decimal victoryMult = isVictory ? 1.5m : 1.0m;
        bool isAbyss = difficultyConfig.AbyssModeEnabled || contractState.AbyssModeActive;
        decimal abyssMult = isAbyss ? AbyssVictoryScoreMultiplier : 1.0m;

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
                IsSupportMode: true,
                AbyssBonusMultiplier: 1.0m);
        }

        decimal rawTotal = (baseScore + floorScore) * actDiffMult * victoryMult * abyssMult;
        int finalScore = (int)DifficultyMath.RoundAwayFromZero(rawTotal);
        string grade = EvaluateGrade(finalScore);

        return new ContractScoreBreakdown(
            risk,
            baseScore,
            floorScore,
            actDiffMult,
            victoryMult,
            finalScore,
            grade,
            IsSupportMode: false,
            AbyssBonusMultiplier: abyssMult);
    }
}
