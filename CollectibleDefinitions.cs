using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

public enum CollectibleRarity
{
    Common,
    Rare,
    Legendary
}

public enum CollectibleCategory
{
    King,
    Offense,
    Defense,
    Economy
}

/// <summary>
/// 集成戰略收藏品（仿明日方舟肉鴿）的宣告式數值效果規格。
/// 每位玩家各自持有獨立清單，多人聯機中各自觸發三選一並互不覆蓋。
/// </summary>
public sealed record CollectibleEffectSpec
{
    /// <summary>常駐所有攻擊傷害加成比例（例如 0.12 = +12%）。</summary>
    public decimal AttackBonusFraction { get; init; }

    /// <summary>第 1 回合額外攻擊傷害加成比例（壓血 ≤50% 時生效，國王的新槍）。</summary>
    public decimal FirstTurnAttackBonusFraction { get; init; }

    /// <summary>第 1 回合無條件常駐攻擊傷害加成比例（《光耀卡西米爾》+40%）。</summary>
    public decimal UnconditionalFirstTurnAttackBonusFraction { get; init; }

    /// <summary>血量 ≤ 50% 時額外攻擊傷害加成比例（國王的延伸）。</summary>
    public decimal LowHpAttackBonusFraction { get; init; }

    /// <summary>金酒之杯：每持有 100 金幣提供的攻擊加成比例。</summary>
    public decimal AttackBonusPer100Gold { get; init; }

    /// <summary>金酒之杯：金幣增傷上限比例（防刷錢溢位）。</summary>
    public decimal AttackBonusPer100GoldCap { get; init; }

    /// <summary>璀璨悲泣：敵人受到該玩家造成的所有傷害（含非攻擊傷害）額外加成比例。</summary>
    public decimal AllDamageBonusFraction { get; init; }

    /// <summary>綠葉菜罐頭：打出技能牌後本回合下一次攻擊額外傷害加成比例。</summary>
    public decimal SkillBoostNextAttackFraction { get; init; }

    /// <summary>裂岩之手：攻擊目前帶有格擋（Block > 0）的敵人時額外傷害比例。</summary>
    public decimal VsBlockedEnemyAttackBonusFraction { get; init; }

    /// <summary>轟鳴之手：每場戰鬥每打出 3 張攻擊牌獲得的力量層數。</summary>
    public int StrengthPer3Attacks { get; init; }

    /// <summary>老蒲扇：多人每多 1 名存活隊友（或單人每多 1 種已打牌類型）+10% 攻擊（上限 30%）。</summary>
    public decimal OldFanDiversityBonusPerStack { get; init; }

    /// <summary>源石環境研究資料：每簽署 1 個危機詞條提供的攻防雙加成比例。</summary>
    public decimal BonusPerSignedContractFraction { get; init; }

    /// <summary>常駐卡牌格擋加成比例（支柱·援護）。</summary>
    public decimal BlockBonusFraction { get; init; }

    /// <summary>騎士戒律·新編：每持有 100 金幣提供的格擋加成比例（最高 60%）。</summary>
    public decimal BlockBonusPer100Gold { get; init; }
    public decimal BlockBonusPer100GoldCap { get; init; }

    /// <summary>每場戰鬥開始時獲得的初始護甲（國王的鎧甲）。</summary>
    public int CombatStartBlock { get; init; }

    /// <summary>每回合開始時獲得的護甲（國王的鎧甲）。</summary>
    public int TurnStartBlock { get; init; }

    /// <summary>每回合第 1 次透過卡牌獲得格擋時額外附加的格擋（白英花）。</summary>
    public int FirstBlockPerTurnBonus { get; init; }

    /// <summary>第 1 回合每打出 1 張攻擊牌獲得的護甲（鏽刃·突襲）。</summary>
    public int FirstTurnAttackGrantBlock { get; init; }

    /// <summary>騎士戒律：回合結束時每 1 點剩餘未用能量轉化的護甲。</summary>
    public int UnspentEnergyToBlock { get; init; }

    /// <summary>國王的護戒：受到破甲傷害時（每回合限 1 次）立即獲得護甲並使攻擊者虛弱。</summary>
    public int GuardRingBlock { get; init; }
    public int GuardRingWeak { get; init; }

    /// <summary>文明的存續：開戰時賦予全場敵人易傷與虛弱層數。</summary>
    public int CombatStartEnemyVulnerable { get; init; }
    public int CombatStartEnemyWeak { get; init; }

    /// <summary>每回合基礎能量上限加成（國王的延伸）。</summary>
    public int MaxEnergyBonus { get; init; }

    /// <summary>每場戰鬥第 1 回合額外能量（支援補給站）。</summary>
    public int FirstTurnEnergyBonus { get; init; }

    /// <summary>第 1 回合額外抽牌（國王的新槍）。</summary>
    public int FirstTurnDrawBonus { get; init; }

    /// <summary>第 1 與第 2 回合額外抽牌（純白舞鞋）。</summary>
    public int EarlyTwoTurnsDrawBonus { get; init; }

    /// <summary>洗牌時獲得護甲（純白舞鞋）。</summary>
    public int ShuffleGrantBlock { get; init; }

    /// <summary>商店折扣倍率（例如 0.65 代表全面 -35%，鏽蝕的鐵鎚）。</summary>
    public decimal ShopPriceMultiplier { get; init; } = 1m;

    /// <summary>戰鬥金幣掉落倍率（例如 1.25 代表 +25%，古舊鑄幣）。</summary>
    public decimal GoldGainMultiplier { get; init; } = 1m;

    /// <summary>所有治療效果倍率（例如 1.35 代表 +35%，醫者仁心）。</summary>
    public decimal HealMultiplier { get; init; } = 1m;

    /// <summary>營火（休息處）額外回復倍率（例如 1.30 代表 +30%，荒地茶壺）。</summary>
    public decimal RestSiteHealMultiplier { get; init; } = 1m;

    /// <summary>每場戰鬥勝利後回復的生命值（生還者合約 / 醫者仁心）。</summary>
    public int VictoryHeal { get; init; }

    /// <summary>每場戰鬥勝利後額外獲得的金幣（生還者合約）。</summary>
    public int VictoryGold { get; init; }

    // === v0.14.0 新增 12 件藏品固定屬性與機制效果（避免無腦疊乘算百分比） ===
    /// <summary>諸王的冠冕：壓血 ≤50% 時開戰給予的力量與敏捷（集齊 ≥3 件國王藏品時翻倍）。</summary>
    public int KingCrownStrengthDex { get; init; }

    /// <summary>每場戰鬥開始常駐獲得的力量（「刀舞」）。</summary>
    public int CombatStartStrength { get; init; }

    /// <summary>每場戰鬥開始常駐獲得的敏捷（漆黑的舞鞋）。</summary>
    public int CombatStartDexterity { get; init; }

    /// <summary>每場戰鬥開始常駐獲得的人工製品（生命之水）。</summary>
    public int CombatStartArtifact { get; init; }

    /// <summary>《大靜謐》：每場戰鬥開始時所有敵人最大生命直接降低比例（例如 0.15 = -15%）。</summary>
    public decimal CombatStartEnemyMaxHpReductionFraction { get; init; }

    /// <summary>皇帝的收藏：每次打出能力牌對全體敵人造成的非攻擊傷害與獲得護甲。</summary>
    public int PowerPlayAoeDamage { get; init; }
    public int PowerPlayBlock { get; init; }

    /// <summary>敘拉古人的憤怒：每回合首次花費 ≥2 能量出牌時獲得的能量與抽牌。</summary>
    public int HighCostFirstCardEnergy { get; init; }
    public int HighCostFirstCardDraw { get; init; }

    /// <summary>漆黑的舞鞋：每打出 1 張攻擊牌獲得的護甲。</summary>
    public int AttackPlayGrantBlock { get; init; }

    /// <summary>投幣玩具：每持有 150 金幣開戰獲得的力量與敏捷（及上限）。</summary>
    public int StrengthDexPer150Gold { get; init; }
    public int StrengthDexPer150GoldCap { get; init; }

    /// <summary>無須壓血、每回合開始常駐獲得的護甲（生命之水）。</summary>
    public int UnconditionalTurnStartBlock { get; init; }

    /// <summary>無須壓血、第 1 回合常駐額外抽牌（皇家利口酒）。</summary>
    public int UnconditionalFirstTurnDrawBonus { get; init; }

    /// <summary>幸運硬幣：每次進入非戰鬥節點（商店／事件／營火／寶箱）額外獲得的金幣。</summary>
    public int NonCombatRoomGold { get; init; }

    /// <summary>生還者合約：採算整局戰鬥勝場（普通 +1% / 菁英 +3% / Boss +5%），上限 35%；達上限時每回合額外 +1 能量。</summary>
    public bool HasSurvivorContractScaling { get; init; }
    public decimal SurvivorContractDamageCap { get; init; }

    /// <summary>「刀舞」：開戰賦予【刀舞】狀態（每打 1 張攻擊牌 +1 臨時力量，每連續打 3 張攻擊牌 +1 永久力量並 +10% 傷害，上限 50%）。</summary>
    public bool HasBladeDancePower { get; init; }

    // === v0.16.0 新增 8 件經典方舟集成戰略藏品效果 ===
    /// <summary>「復仇者」：承受敵方破甲傷害時本場永久獲得的力量（每回合最多觸發 2 次）。</summary>
    public int AvengerHitGainStrength { get; init; }

    /// <summary>「法術殺手」：所有非攻擊傷害加成比例與每回合第 2 張技能牌全體傷害。</summary>
    public decimal NonAttackDamageBonusFraction { get; init; }
    public int SecondSkillAoeDamage { get; init; }

    /// <summary>斷杖·織法者：每回合每打出 3 張技能牌獲得的護甲與抽牌。</summary>
    public int Every3SkillsBlock { get; init; }
    public int Every3SkillsDraw { get; init; }

    /// <summary>「苦痛的快樂」：每消耗 1 張牌獲得的護甲與對隨機敵人傷害。</summary>
    public int ExhaustGrantBlock { get; init; }
    public int ExhaustRandomDamage { get; init; }

    /// <summary>赤金的遠征：每持有 100 金幣開戰獲得的護甲（及上限）。</summary>
    public int CombatStartBlockPer100Gold { get; init; }
    public int CombatStartBlockPer100GoldCap { get; init; }

    /// <summary>「聖城之擁」：每場戰鬥前 2 張能力牌賦予的人工製品與護甲。</summary>
    public int FirstTwoPowersArtifact { get; init; }
    public int FirstTwoPowersBlock { get; init; }

    /// <summary>「討魔義旗」：面對菁英／Boss 房的全傷害加成、首回合額外能量與勝後最大生命回復比例。</summary>
    public decimal EliteBossDamageBonusFraction { get; init; }
    public int EliteBossFirstTurnEnergy { get; init; }
    public decimal EliteBossVictoryHealFraction { get; init; }

    // === v0.17.0 探索者的銀凇止境 DLC 專屬 8 件藏品效果 ===
    public int TurnStartSelfHpLoss { get; init; }
    public int EveryTurnExtraDraw { get; init; }
    public int TurnEndHeal { get; init; }
    public decimal CombatStartMaxHpBlockFraction { get; init; }
    public decimal LowHpTargetBonusDamageFraction { get; init; }
    public decimal ExecuteNonBossHpFraction { get; init; }
    public decimal CheatDeathHealFraction { get; init; }
    public decimal SamiBonusPerParadigmFraction { get; init; }
    public bool SamiDominionPenaltyHalved { get; init; }
    public int SamiStrengthPerParadigm { get; init; }
    public int SamiVictoryGoldPerParadigm { get; init; }
    public bool HasAnmaWonder { get; init; }
}

public sealed record CollectibleDefinition(
    string Id,
    string Name,
    CollectibleRarity Rarity,
    CollectibleCategory Category,
    string Lore,
    string Description,
    CollectibleEffectSpec Effects,
    ContractSignupReward? ImmediateReward = null,
    bool SamiDlcOnly = false)
{
    public bool IsKingPiece => Category == CollectibleCategory.King;
}

/// <summary>
/// 單一玩家持有收藏品後的聚合效果快照（純計算，供戰鬥邏輯與自動化模擬器共用）。
/// </summary>
public sealed class CollectibleAggregate
{
    public int OwnedCount { get; init; }
    public int KingPieceCount { get; init; }
    public bool HasKingSetBonus => KingPieceCount >= CollectibleCatalog.KingSetThreshold;

    public decimal AttackBonusFraction { get; init; }
    public decimal FirstTurnAttackBonusFraction { get; init; }
    public decimal UnconditionalFirstTurnAttackBonusFraction { get; init; }
    public decimal LowHpAttackBonusFraction { get; init; }
    public decimal AttackBonusPer100Gold { get; init; }
    public decimal AttackBonusPer100GoldCap { get; init; }
    public decimal AllDamageBonusFraction { get; init; }
    public decimal SkillBoostNextAttackFraction { get; init; }
    public decimal VsBlockedEnemyAttackBonusFraction { get; init; }
    public int StrengthPer3Attacks { get; init; }
    public decimal OldFanDiversityBonusPerStack { get; init; }
    public decimal BonusPerSignedContractFraction { get; init; }

    public decimal BlockBonusFraction { get; init; }
    public decimal BlockBonusPer100Gold { get; init; }
    public decimal BlockBonusPer100GoldCap { get; init; }
    public int CombatStartBlock { get; init; }
    public int TurnStartBlock { get; init; }
    public int FirstBlockPerTurnBonus { get; init; }
    public int FirstTurnAttackGrantBlock { get; init; }
    public int UnspentEnergyToBlock { get; init; }
    public int GuardRingBlock { get; init; }
    public int GuardRingWeak { get; init; }

    public int CombatStartEnemyVulnerable { get; init; }
    public int CombatStartEnemyWeak { get; init; }

    public int MaxEnergyBonus { get; init; }
    public int FirstTurnEnergyBonus { get; init; }
    public int FirstTurnDrawBonus { get; init; }
    public int EarlyTwoTurnsDrawBonus { get; init; }
    public int ShuffleGrantBlock { get; init; }

    public decimal ShopPriceMultiplier { get; init; } = 1m;
    public decimal GoldGainMultiplier { get; init; } = 1m;
    public decimal HealMultiplier { get; init; } = 1m;
    public decimal RestSiteHealMultiplier { get; init; } = 1m;
    public int VictoryHeal { get; init; }
    public int VictoryGold { get; init; }

    public int KingCrownStrengthDex { get; init; }
    public int CombatStartStrength { get; init; }
    public int CombatStartDexterity { get; init; }
    public int CombatStartArtifact { get; init; }
    public decimal CombatStartEnemyMaxHpReductionFraction { get; init; }
    public int PowerPlayAoeDamage { get; init; }
    public int PowerPlayBlock { get; init; }
    public int HighCostFirstCardEnergy { get; init; }
    public int HighCostFirstCardDraw { get; init; }
    public int AttackPlayGrantBlock { get; init; }
    public int StrengthDexPer150Gold { get; init; }
    public int StrengthDexPer150GoldCap { get; init; }
    public int UnconditionalTurnStartBlock { get; init; }
    public int UnconditionalFirstTurnDrawBonus { get; init; }
    public int NonCombatRoomGold { get; init; }
    public bool HasSurvivorContractScaling { get; init; }
    public decimal SurvivorContractDamageCap { get; init; }
    public bool HasBladeDancePower { get; init; }

    public int AvengerHitGainStrength { get; init; }
    public decimal NonAttackDamageBonusFraction { get; init; }
    public int SecondSkillAoeDamage { get; init; }
    public int Every3SkillsBlock { get; init; }
    public int Every3SkillsDraw { get; init; }
    public int ExhaustGrantBlock { get; init; }
    public int ExhaustRandomDamage { get; init; }
    public int CombatStartBlockPer100Gold { get; init; }
    public int CombatStartBlockPer100GoldCap { get; init; }
    public int FirstTwoPowersArtifact { get; init; }
    public int FirstTwoPowersBlock { get; init; }
    public decimal EliteBossDamageBonusFraction { get; init; }
    public int EliteBossFirstTurnEnergy { get; init; }
    public decimal EliteBossVictoryHealFraction { get; init; }

    public int TurnStartSelfHpLoss { get; init; }
    public int EveryTurnExtraDraw { get; init; }
    public int TurnEndHeal { get; init; }
    public decimal CombatStartMaxHpBlockFraction { get; init; }
    public decimal LowHpTargetBonusDamageFraction { get; init; }
    public decimal ExecuteNonBossHpFraction { get; init; }
    public decimal CheatDeathHealFraction { get; init; }
    public decimal SamiBonusPerParadigmFraction { get; init; }
    public bool SamiDominionPenaltyHalved { get; init; }
    public int SamiStrengthPerParadigm { get; init; }
    public int SamiVictoryGoldPerParadigm { get; init; }
    public bool HasAnmaWonder { get; init; }

    public bool HasKingThreePieceBonus => KingPieceCount >= 3;

    /// <summary>國王套裝壓血判定（生命值 ≤ 50% 最大生命時啟動）。</summary>
    public static bool IsLowHpActive(int currentHp, int maxHp) =>
        maxHp > 0 && currentHp > 0 && currentHp * 2 <= maxHp;

    /// <summary>生還者合約整局戰勝累攻（普 +1% / 菁 +3% / 王 +5%，上限 35%）。</summary>
    public decimal CalculateSurvivorAttackBonus(int normalWins, int eliteWins, int bossWins)
    {
        if (!HasSurvivorContractScaling) return 0m;
        decimal raw = (Math.Max(0, normalWins) * 0.01m)
                    + (Math.Max(0, eliteWins) * 0.03m)
                    + (Math.Max(0, bossWins) * 0.05m);
        decimal cap = SurvivorContractDamageCap > 0m ? SurvivorContractDamageCap : 0.35m;
        return Math.Min(cap, raw);
    }

    public bool IsSurvivorContractCapped(int normalWins, int eliteWins, int bossWins)
    {
        if (!HasSurvivorContractScaling) return false;
        decimal cap = SurvivorContractDamageCap > 0m ? SurvivorContractDamageCap : 0.35m;
        return CalculateSurvivorAttackBonus(normalWins, eliteWins, bossWins) >= cap;
    }

    /// <summary>壓血狀態下國王的延伸 +1 與王者威儀（≥2 件）+1 能量；生還者合約達 35% 上限時常駐額外 +1 能量。</summary>
    public int GetEffectiveMaxEnergyBonus(
        int currentHp,
        int maxHp,
        int normalWins = 0,
        int eliteWins = 0,
        int bossWins = 0)
    {
        int bonus = 0;
        if (IsLowHpActive(currentHp, maxHp))
        {
            bonus += MaxEnergyBonus + (HasKingSetBonus ? 1 : 0);
        }

        if (IsSurvivorContractCapped(normalWins, eliteWins, bossWins))
        {
            bonus += 1;
        }

        return bonus;
    }

    public int GetEffectiveCombatStartBlock(int currentHp, int maxHp, int currentGold = 0)
    {
        int total = IsLowHpActive(currentHp, maxHp) ? CombatStartBlock : 0;
        if (CombatStartBlockPer100Gold > 0 && currentGold >= 100)
        {
            int raw = (currentGold / 100) * CombatStartBlockPer100Gold;
            total += CombatStartBlockPer100GoldCap > 0 ? Math.Min(CombatStartBlockPer100GoldCap, raw) : raw;
        }
        return total;
    }

    public int GetEffectiveTurnStartBlock(int currentHp, int maxHp) =>
        UnconditionalTurnStartBlock + (IsLowHpActive(currentHp, maxHp) ? TurnStartBlock : 0);

    public int GetEffectiveFirstTurnDrawBonus(int currentHp, int maxHp) =>
        UnconditionalFirstTurnDrawBonus + (IsLowHpActive(currentHp, maxHp) ? FirstTurnDrawBonus : 0);

    public int CalculateGoldStrengthDexBonus(int currentGold)
    {
        if (StrengthDexPer150Gold <= 0 || currentGold < 150)
        {
            return 0;
        }

        int stacks = currentGold / 150;
        int raw = stacks * StrengthDexPer150Gold;
        return StrengthDexPer150GoldCap > 0 ? Math.Min(raw, StrengthDexPer150GoldCap) : raw;
    }

    public int GetEffectiveKingCrownStrengthDex(int currentHp, int maxHp)
    {
        if (KingCrownStrengthDex <= 0 || !IsLowHpActive(currentHp, maxHp))
        {
            return 0;
        }

        return HasKingThreePieceBonus ? KingCrownStrengthDex * 2 : KingCrownStrengthDex;
    }

    public int GetEffectiveCombatStartStrength(int currentHp, int maxHp, int currentGold) =>
        CombatStartStrength + GetEffectiveKingCrownStrengthDex(currentHp, maxHp) + CalculateGoldStrengthDexBonus(currentGold);

    public int GetEffectiveCombatStartDexterity(int currentHp, int maxHp, int currentGold) =>
        CombatStartDexterity + GetEffectiveKingCrownStrengthDex(currentHp, maxHp) + CalculateGoldStrengthDexBonus(currentGold);

    public decimal CalculateGoldAttackBonus(int currentGold)
    {
        if (AttackBonusPer100Gold <= 0m || currentGold < 100)
        {
            return 0m;
        }

        int stacks = currentGold / 100;
        decimal raw = stacks * AttackBonusPer100Gold;
        return AttackBonusPer100GoldCap > 0m ? Math.Min(raw, AttackBonusPer100GoldCap) : raw;
    }

    public decimal CalculateAttackMultiplier(
        int roundNumber,
        int currentHp,
        int maxHp,
        int currentGold,
        int signedContractCount,
        bool targetHasBlock,
        bool skillBoostReady,
        int oldFanStacks,
        int normalWins = 0,
        int eliteWins = 0,
        int bossWins = 0)
    {
        decimal bonus = AttackBonusFraction;
        bool lowHp = IsLowHpActive(currentHp, maxHp);

        if (HasKingSetBonus && lowHp)
        {
            bonus += 0.10m;
        }

        if (roundNumber == 1)
        {
            bonus += UnconditionalFirstTurnAttackBonusFraction;
            if (lowHp)
            {
                bonus += FirstTurnAttackBonusFraction;
            }
        }

        if (lowHp)
        {
            bonus += LowHpAttackBonusFraction;
        }

        bonus += CalculateGoldAttackBonus(currentGold);
        bonus += CalculateSurvivorAttackBonus(normalWins, eliteWins, bossWins);

        if (signedContractCount > 0 && BonusPerSignedContractFraction > 0m)
        {
            bonus += Math.Min(0.45m, signedContractCount * BonusPerSignedContractFraction);
        }

        if (targetHasBlock)
        {
            bonus += VsBlockedEnemyAttackBonusFraction;
        }

        if (skillBoostReady)
        {
            bonus += SkillBoostNextAttackFraction;
        }

        if (OldFanDiversityBonusPerStack > 0m && oldFanStacks > 0)
        {
            bonus += Math.Min(0.30m, oldFanStacks * OldFanDiversityBonusPerStack);
        }

        return Math.Max(1m, 1m + bonus);
    }

    public decimal CalculateGoldBlockBonus(int currentGold)
    {
        if (BlockBonusPer100Gold <= 0m || currentGold < 100)
        {
            return 0m;
        }

        int stacks = currentGold / 100;
        decimal raw = stacks * BlockBonusPer100Gold;
        return BlockBonusPer100GoldCap > 0m ? Math.Min(raw, BlockBonusPer100GoldCap) : raw;
    }

    public decimal CalculateBlockMultiplier(int signedContractCount, int currentGold = 0)
    {
        decimal bonus = BlockBonusFraction + CalculateGoldBlockBonus(currentGold);
        if (signedContractCount > 0 && BonusPerSignedContractFraction > 0m)
        {
            bonus += Math.Min(0.45m, signedContractCount * BonusPerSignedContractFraction);
        }

        return Math.Max(1m, 1m + bonus);
    }
}

/// <summary>
/// 36 件致敬《明日方舟》集成戰略（肉鴿）的經典收藏品目錄。
/// 每累計 4 點危機等級觸發一次「集成戰略補給：收藏品三選一」。
/// </summary>
public static class CollectibleCatalog
{
    public const int RiskPerCollectible = 4;
    public const int KingSetThreshold = 2;

    public static readonly IReadOnlyList<CollectibleDefinition> All =
    [
        // === 👑 國王套裝（4 件；全部需壓血至生命 ≤50% 生效；集齊 ≥2 件於 ≤50% 血量解鎖【王者威儀】：能量 +1、攻擊 +10%） ===
        new(
            "king_new_lance",
            "國王的新槍",
            CollectibleRarity.Legendary,
            CollectibleCategory.King,
            "「它曾屬於一位不願低頭的君王，只在浴血瀕危的破曉第一擊展現鋒芒。」",
            "【需生命 ≤50% 生效】每場戰鬥第 1 回合攻擊傷害 +40%，且額外抽 2 張牌。【國王套裝 ≥2 件且生命 ≤50%：每回合能量 +1、攻擊 +10%】",
            new() { FirstTurnAttackBonusFraction = 0.40m, FirstTurnDrawBonus = 2 }),
        new(
            "king_armor",
            "國王的鎧甲",
            CollectibleRarity.Legendary,
            CollectibleCategory.King,
            "「沉重得幾乎壓垮肩骨，唯有身陷絕境時方能喚醒它的鐵壁庇護。」",
            "【需生命 ≤50% 生效】每場戰鬥開始獲得 20 點護甲，且每回合開始額外獲得 6 點護甲。【國王套裝 ≥2 件且生命 ≤50%：每回合能量 +1、攻擊 +10%】",
            new() { CombatStartBlock = 20, TurnStartBlock = 6 }),
        new(
            "king_extension",
            "國王的延伸",
            CollectibleRarity.Legendary,
            CollectibleCategory.King,
            "「當王權陷入絕境，殘破的旗幟反而燃起最熾烈的反擊。」",
            "【需生命 ≤50% 生效】每回合基礎能量上限 +1，且所有攻擊傷害額外 +25%。【國王套裝 ≥2 件且生命 ≤50%：每回合能量 +1、攻擊 +10%】",
            new() { MaxEnergyBonus = 1, LowHpAttackBonusFraction = 0.25m }),
        new(
            "king_guard_ring",
            "「國王的護戒」",
            CollectibleRarity.Rare,
            CollectibleCategory.King,
            "「最後一道防線破碎之際，戒環會為瀕危的王者承擔餘波。」",
            "【需生命 ≤50% 生效】每回合首次受到敵方破甲傷害時，立刻獲得 12 點護甲並對攻擊者施加 2 層虛弱。【國王套裝 ≥2 件且生命 ≤50%：每回合能量 +1、攻擊 +10%】",
            new() { GuardRingBlock = 12, GuardRingWeak = 2 }),
        new(
            "crown_of_kings",
            "諸王的冠冕",
            CollectibleRarity.Legendary,
            CollectibleCategory.King,
            "「它輕若無物，卻壓垮了無數自詡為王的背脊。」",
            "【需生命 ≤50% 生效】每場戰鬥開始獲得 +3 力量與 +3 敏捷；若已集齊 ≥3 件國王藏品，壓血時改為獲得 +6 力量與 +6 敏捷！【國王套裝 ≥2 件且生命 ≤50%：每回合能量 +1、攻擊 +10%】",
            new() { KingCrownStrengthDex = 3 }),

        // === 🏆 超稀有傳說藏品（5 件） ===
        new(
            "golden_chalice",
            "金酒之杯",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「聖人、騎士、虔信之徒，無人不為之瘋狂。老天啊，連杯子本身都是純金的！」",
            "每持有 100 金幣，所有攻擊傷害 +10%（最高疊加至 +60%）。",
            new() { AttackBonusPer100Gold = 0.10m, AttackBonusPer100GoldCap = 0.60m }),
        new(
            "civilight_eterna",
            "「文明的存續」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「小小的黑色王冠。」",
            "每場戰鬥開始對全場敵人施加 2 層易傷與 2 層虛弱，且自身所有攻擊傷害 +15%。",
            new() { CombatStartEnemyVulnerable = 2, CombatStartEnemyWeak = 2, AttackBonusFraction = 0.15m }),
        new(
            "radiant_lament",
            "「璀璨悲泣」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「他的血液仍在流淌，他從不曾真正離開這裡。」",
            "你對敵人造成的所有傷害（包含攻擊、能力與非攻擊傷害）額外 +20%。",
            new() { AllDamageBonusFraction = 0.20m }),
        new(
            "rusted_hammer",
            "鏽蝕的鐵鎚",
            CollectibleRarity.Legendary,
            CollectibleCategory.Economy,
            "「詭意行商看到這柄老鐵鎚時，臉上的笑容僵了一瞬，默默把標價劃掉三分之一。」",
            "商店內所有商品價格 -35%（可有效抵消物價膨脹類危機詞條）。",
            new() { ShopPriceMultiplier = 0.65m }),
        new(
            "survivor_contract",
            "生還者合約",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「一本包含海量條目的合約書。書中記錄的每一項條款都是拋棄感性與運氣的經驗結晶，逐一履行，便能成為倖存的最後一人。」",
            "採算整局戰果（含先前已勝場）：每通過 1 場普通戰鬥攻擊傷害 +1%、菁英 +3%、Boss +5%（最高 +35%）；達成 35% 上限時，每回合基礎能量上限額外 +1！",
            new() { HasSurvivorContractScaling = true, SurvivorContractDamageCap = 0.35m }),

        // === ⚔️ 經典輸出與手感藏品（6 件） ===
        new(
            "canned_greens",
            "綠葉菜罐頭",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「雖然口感一言難盡，但開罐瞬間臂力確實暴漲了一截。」",
            "每打出 1 張技能牌後，本回合內你的下一次攻擊傷害 +35%。",
            new() { SkillBoostNextAttackFraction = 0.35m }),
        new(
            "hand_of_crushing",
            "裂岩之手",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「再厚重的裝甲，在這雙鐵拳面前都只是待碎的脆殼。」",
            "對目前帶有護甲（Block > 0）的敵人造成攻擊傷害時，傷害額外 +30%（破盾利器）。",
            new() { VsBlockedEnemyAttackBonusFraction = 0.30m }),
        new(
            "hand_of_rumble",
            "轟鳴之手",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「連綿不斷的砲火會讓每一次後續打擊都更具毀滅性。」",
            "每場戰鬥中每打出 3 張攻擊牌，立刻獲得 +2 力量（可重複疊加）。",
            new() { StrengthPer3Attacks = 2 }),
        new(
            "old_palm_fan",
            "老蒲扇",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「大炎老天師隨手一揮蒲扇，漫天陰雨便雲開霧散。」",
            "多人時每有 1 名存活隊友（單人時每打出 1 種不同牌型），攻擊傷害 +10%（最高 +30%）。",
            new() { OldFanDiversityBonusPerStack = 0.10m }),
        new(
            "broken_halberd",
            "折戟-鋒刃",
            CollectibleRarity.Common,
            CollectibleCategory.Offense,
            "「『這是你這個月砍壞的第七把刀了。』『但是我這個月砍了八個敵人。』」",
            "你的所有攻擊傷害常駐 +12%。",
            new() { AttackBonusFraction = 0.12m }),
        new(
            "rusted_blade",
            "鏽刃-神力",
            CollectibleRarity.Common,
            CollectibleCategory.Offense,
            "「地形是作戰的一環……只能說這麼多了。」",
            "每場戰鬥第 1 回合每打出 1 張攻擊牌，立刻獲得 4 點護甲。",
            new() { FirstTurnAttackGrantBlock = 4 }),

        // === 🛡️ 防禦、節奏與輔助藏品（5 件） ===
        new(
            "pillar_aegis",
            "支柱-突破",
            CollectibleRarity.Common,
            CollectibleCategory.Defense,
            "「當『差一點完成任務』的時候，你需要的正是那個幫你補上『差一點』的人。」",
            "你的所有卡牌格擋效果常駐 +15%。",
            new() { BlockBonusFraction = 0.15m }),
        new(
            "knight_precepts",
            "騎士戒律·新編",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「莊嚴宣誓那是過去的事兒了，現代騎士精神需要更加靈活的展現方式。在聯絡裝置上輸入你的編號，你便是名光榮的騎士。」",
            "每持有 100 金幣，你的所有格擋效果 +10%（最高疊加至 +60%）。",
            new() { BlockBonusPer100Gold = 0.10m, BlockBonusPer100GoldCap = 0.60m }),
        new(
            "white_flower",
            "「白英花」",
            CollectibleRarity.Common,
            CollectibleCategory.Defense,
            "「『猩紅劇團』成員的遺物，藝名屬於一位著名的萊塔尼亞歌劇演員。」",
            "每回合第 1 次透過卡牌獲得格擋時，額外再獲得 +5 點格擋。",
            new() { FirstBlockPerTurnBonus = 5 }),
        new(
            "healers_grace",
            "醫者-妙手",
            CollectibleRarity.Common,
            CollectibleCategory.Defense,
            "「比起從死亡手裡多搶回一條命的偉業，事後昏睡個三天算什麼？」",
            "你的所有治療效果 +25%，且每場戰鬥勝利額外回復 2 HP。",
            new() { HealMultiplier = 1.25m, VictoryHeal = 2 }),
        new(
            "pure_white_shoes",
            "潔白的舞鞋",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「烏薩斯的舞者輕盈靈動，於天地間盡情舒展身姿。」",
            "每場戰鬥第 1、2 回合各額外抽 1 張牌，且每次洗牌時立刻獲得 6 點護甲。",
            new() { EarlyTwoTurnsDrawBonus = 1, ShuffleGrantBlock = 6 }),

        // === 💰 經濟與危機聯動藏品（4 件） ===
        new(
            "ancient_coin",
            "古舊錢幣",
            CollectibleRarity.Common,
            CollectibleCategory.Economy,
            "「生鏽的古代錢幣，已經無法辨認年代，這東西在泰拉荒地上隨處可見。」",
            "立刻獲得 120 金幣，且之後所有戰鬥金幣掉落額外 +25%。",
            new() { GoldGainMultiplier = 1.25m },
            new ContractSignupReward { Gold = 120 }),
        new(
            "supply_station",
            "支援補給站",
            CollectibleRarity.Rare,
            CollectibleCategory.Economy,
            "「緊急提供給外勤幹員的便攜式補給站。」",
            "立刻隨機升級 2 張牌，且每場戰鬥第 1 回合額外獲得 +1 點能量。",
            new() { FirstTurnEnergyBonus = 1 },
            new ContractSignupReward { RandomUpgrades = 2 }),
        new(
            "originium_research",
            "主教的研究",
            CollectibleRarity.Rare,
            CollectibleCategory.Economy,
            "「這位主教畢生的研究幾乎都留在了這些文件和筆記裡，其中涉及了諸多逾越倫理道德的實驗。」",
            "本局每簽署 1 個危機詞條（含已簽與後續新簽），你的攻擊與格擋各 +3%（最高 +45%）。",
            new() { BonusPerSignedContractFraction = 0.03m }),
        new(
            "wasteland_kettle",
            "熱水壺",
            CollectibleRarity.Common,
            CollectibleCategory.Economy,
            "「羅德島辦公室裡的同款熱水壺，有人經常大半夜用熱水壺煮泡麵吃，這種生活習慣不是很健康……」",
            "立刻回復 15% 最大生命，且在營火（休息處）的回血量額外 +30%。",
            new() { RestSiteHealMultiplier = 1.30m },
            new ContractSignupReward { HealPercent = 0.15m }),

        // === 🌟 v0.14.0 擴充 11 件經典方舟肉鴿藏品（合計 36 件：強調固定屬性、資源與機制聯動） ===
        new(
            "blade_dance",
            "「刀舞」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「舞台上的刀光轉瞬即逝，只有最敏捷的舞者能接住它的節拍。」",
            "每場戰鬥開始獲得【刀舞】（每回合每打出 1 張攻擊牌獲得 +1 臨時力量，每連續打出 3 張攻擊牌獲得 +1 永久力量與 +10% 傷害，上限 +50%），且第 1 回合額外獲得 +1 點能量。",
            new() { HasBladeDancePower = true, FirstTurnEnergyBonus = 1 }),
        new(
            "the_great_silence",
            "《大靜謐》",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「一幅描繪伊比利亞黃金時代驟然崩塌的畫作，令所有目擊者陷入深沉的死寂。」",
            "每場戰鬥開始時，所有敵人的最大生命值直接降低 15%（戰場壓制，無須疊乘算傷害）。",
            new() { CombatStartEnemyMaxHpReductionFraction = 0.15m }),
        new(
            "emperors_collection",
            "皇帝的收藏",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「高盧皇室曾經引以為傲的戰利品盒，如今只剩下冷冽的金屬寒芒。」",
            "每場戰鬥中你每打出 1 張能力牌（Power），立刻對全體敵人造成 12 點非攻擊傷害並獲得 6 點護甲。",
            new() { PowerPlayAoeDamage = 12, PowerPlayBlock = 6 }),
        new(
            "wrath_of_siracusans",
            "敘拉古人的憤怒",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「這道巧克力義大利麵足以讓任何一位純正的敘拉古人瞬間暴走。」",
            "每回合你首次實際花費 ≥2 點能量打出卡牌後，立刻回復 +1 點能量並抽 1 張牌。",
            new() { HighCostFirstCardEnergy = 1, HighCostFirstCardDraw = 1 }),
        new(
            "pitch_black_shoes",
            "漆黑的舞鞋",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「與潔白舞鞋成對的黑曜石舞鞋，沉穩的舞步讓攻防化為一體。」",
            "每場戰鬥開始常駐獲得 +2 敏捷，且每打出 1 張攻擊牌立刻獲得 2 點護甲。",
            new() { CombatStartDexterity = 2, AttackPlayGrantBlock = 2 }),
        new(
            "water_of_life",
            "生命之水",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「純度高達 96% 的烏薩斯烈酒，喝下一口便再也感覺不到任何負面狀態。」",
            "每場戰鬥開始獲得 1 層人工製品（Artifact），且每回合開始常駐獲得 4 點護甲。",
            new() { CombatStartArtifact = 1, UnconditionalTurnStartBlock = 4 }),
        new(
            "royal_liqueur",
            "皇家利口酒",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「封存於高盧王宮地窖的珍釀，開瓶即能喚醒全身戰意。」",
            "每場戰鬥第 1 回合額外獲得 +1 點能量並多抽 1 張牌，且你的所有治療效果額外 +20%。",
            new() { FirstTurnEnergyBonus = 1, UnconditionalFirstTurnDrawBonus = 1, HealMultiplier = 1.20m }),
        new(
            "coin_operated_toy",
            "投幣玩具",
            CollectibleRarity.Rare,
            CollectibleCategory.Economy,
            "「只要往底座投進足夠的金幣，這尊發條騎士就會永不知疲倦地揮舞長槍。」",
            "每持有 150 金幣，每場戰鬥開始常駐獲得 +1 力量與 +1 敏捷（最高各疊加至 +4）。",
            new() { StrengthDexPer150Gold = 1, StrengthDexPer150GoldCap = 4 }),
        new(
            "lucky_coin",
            "幸運硬幣",
            CollectibleRarity.Common,
            CollectibleCategory.Economy,
            "「正面代表好運，反面也是好運——前提是你別讓人檢查這枚籌碼。」",
            "立刻獲得 80 金幣；之後每進入 1 個非戰鬥節點（商店／事件／營火／寶箱），額外獲得 +15 金幣。",
            new() { NonCombatRoomGold = 15 },
            new ContractSignupReward { Gold = 80 }),
        new(
            "originium_iris",
            "源石鳶尾花",
            CollectibleRarity.Common,
            CollectibleCategory.Economy,
            "「在災變廢墟中綻放的金色源石花束，既是警示也是希望的象徵。」",
            "立刻獲得最大生命 +10，並自選升級 1 張牌。",
            new(),
            new ContractSignupReward { MaxHpBonus = 10, ChooseUpgrades = 1 }),
        new(
            "gaul_bank_cheque",
            "高盧銀行支票",
            CollectibleRarity.Rare,
            CollectibleCategory.Economy,
            "「雖然帝國早已傾覆，但在黑市裡這張支票依然擁有驚人的購買力。」",
            "立刻獲得 220 金幣，且商店內所有商品價格額外 -15%。",
            new() { ShopPriceMultiplier = 0.85m },
            new ContractSignupReward { Gold = 220 }),

        // === 🌟 v0.16.0 新增 8 件經典方舟集成戰略藏品（合計 44 件） ===
        new(
            "avenger_emblem",
            "「復仇者」",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「復仇者從不會遺忘身上的每一道傷痕，它們終將化為炙熱的刀刃。」",
            "每場戰鬥承受敵方破甲傷害時永久獲得 +1 力量（每回合最多觸發 2 次）；生命值 ≤50% 時所有攻擊傷害額外 +20%。",
            new() { AvengerHitGainStrength = 1, LowHpAttackBonusFraction = 0.20m }),
        new(
            "arts_killer",
            "「法術殺手」",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「專為撕裂高魔抗目標打造的源石增幅器，連最微弱的法術餘波都足以致命。」",
            "你的所有非攻擊傷害（毒／充能球／能力／藏品直傷）額外 +35%，且每回合打出第 2 張技能牌時對全體敵人造成 6 點非攻擊傷害。",
            new() { NonAttackDamageBonusFraction = 0.35m, SecondSkillAoeDamage = 6 }),
        new(
            "broken_wand_weaver",
            "斷杖·織法者",
            CollectibleRarity.Common,
            CollectibleCategory.Defense,
            "「雖然杖身早已斷裂，但殘留的織法紋路仍在指引著穩定的法術節拍。」",
            "每回合每打出 3 張技能牌，立刻獲得 8 點護甲並抽 1 張牌。",
            new() { Every3SkillsBlock = 8, Every3SkillsDraw = 1 }),
        new(
            "joy_of_pain",
            "「苦痛的快樂」",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「唯有在燃盡一切的痛楚之中，劇團的演出才真正抵達高潮。」",
            "每當你消耗（Exhaust）1 張牌時，立刻獲得 3 點護甲並對隨機 1 名敵人造成 4 點傷害。",
            new() { ExhaustGrantBlock = 3, ExhaustRandomDamage = 4 }),
        new(
            "pure_gold_expedition",
            "赤金的遠征",
            CollectibleRarity.Common,
            CollectibleCategory.Economy,
            "「沉甸甸的赤金箱子既是商隊的財富，必要時也能充當最可靠的掩體。」",
            "立刻獲得 120 金幣；每持有 100 金幣，戰鬥開始時獲得 +4 點護甲（上限 +24），且之後所有戰鬥金幣掉落額外 +20%。",
            new() { CombatStartBlockPer100Gold = 4, CombatStartBlockPer100GoldCap = 24, GoldGainMultiplier = 1.20m },
            new ContractSignupReward { Gold = 120 }),
        new(
            "radiant_kazimierz",
            "《光耀卡西米爾》",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「記載著騎士競技場黃金時代的輝煌典籍，翻開扉頁便彷彿聽見衝鋒號角。」",
            "每場戰鬥第 1 回合所有攻擊傷害額外 +40%，且第 1 回合額外抽 2 張牌。",
            new() { UnconditionalFirstTurnAttackBonusFraction = 0.40m, UnconditionalFirstTurnDrawBonus = 2 }),
        new(
            "embrace_of_laterano",
            "「聖城之擁」",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「來自拉特蘭聖城的加護印記，為築起陣線的守衛披上神聖光環。」",
            "每場戰鬥你打出的前 2 張能力牌（Power），每張皆立刻賦予你 1 層人工製品與 +8 點護甲。",
            new() { FirstTwoPowersArtifact = 1, FirstTwoPowersBlock = 8 }),
        new(
            "demon_slayer_banner",
            "「討魔義旗」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「曾在薩卡茲戰場上獵獵作響的旗幟，越是面對強敵越顯鋒芒。」",
            "面對菁英或 Boss 戰鬥時，你的所有傷害額外 +25%、第 1 回合額外獲得 +1 點能量，且擊敗菁英／Boss 後額外回復 10% 最大生命。",
            new() { EliteBossDamageBonusFraction = 0.25m, EliteBossFirstTurnEnergy = 1, EliteBossVictoryHealFraction = 0.10m }),

        // === ❄️ v0.17.0 探索者的銀凇止境 DLC 專屬 8 件藏品（合計 52 件，僅開啟銀凇 DLC 時加入抽池） ===
        new(
            "sami_night_gaze",
            "「永夜的窺視」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「她轉身走向北地的那一刻，黑色的群山鋪陳於眼前，如她多年前所見的預兆。」",
            "❄️ 銀凇 DLC：你的攻擊傷害 +30% 且每回合額外抽 1 張牌；代價是每回合開始固定流失 2 點生命（不致死，天然聯動國王套壓血！）。",
            new() { AttackBonusFraction = 0.30m, EveryTurnExtraDraw = 1, TurnStartSelfHpLoss = 2 },
            SamiDlcOnly: true),
        new(
            "sami_deadwood_echo",
            "「枯木的回聲」",
            CollectibleRarity.Legendary,
            CollectibleCategory.Defense,
            "「擊鼓喚先靈，擊鼓通草木，擊鼓驅邪祟。一位又一位薩滿巫醫接過獸骨錘。」",
            "❄️ 銀凇 DLC：每回合結束回復 4 點生命，且所有治療效果 +25%！",
            new() { TurnEndHeal = 4, HealMultiplier = 1.25m },
            SamiDlcOnly: true),
        new(
            "sami_living_wood",
            "活木甲",
            CollectibleRarity.Common,
            CollectibleCategory.Defense,
            "「薩滿們知曉樹木對於生存的執著，便會邀請樹木成為戰士的甲冑。」",
            "❄️ 銀凇 DLC：每場戰鬥開始時，獲得等同於自身最大生命 25% 的厚重護甲！",
            new() { CombatStartMaxHpBlockFraction = 0.25m },
            SamiDlcOnly: true),
        new(
            "sami_hand_of_rupture",
            "潰決之手",
            CollectibleRarity.Legendary,
            CollectibleCategory.Offense,
            "「砸開每一道裂痕，或者製造第一道裂痕。」",
            "❄️ 銀凇 DLC：攻擊生命值 ≤50% 的敵人傷害 +30%；若受攻擊的非 Boss 敵人生命值 ≤15% 直接強制斬殺！",
            new() { LowHpTargetBonusDamageFraction = 0.30m, ExecuteNonBossHpFraction = 0.15m },
            SamiDlcOnly: true),
        new(
            "sami_hand_of_return",
            "復還之手",
            CollectibleRarity.Legendary,
            CollectibleCategory.Defense,
            "「抑制死亡，喚醒生命。」",
            "❄️ 銀凇 DLC：每場戰鬥首次承受致命傷害時免死鎖血，立刻回復 35% 最大生命並獲得 +15 護甲（每戰限 1 次）！",
            new() { CheatDeathHealFraction = 0.35m },
            SamiDlcOnly: true),
        new(
            "sami_paradigm_neutralizer",
            "范式中和儀",
            CollectibleRarity.Rare,
            CollectibleCategory.Defense,
            "「事關對邪魔源頭的探索，各國終究交出了與內衛相關的穩定研究。」",
            "❄️ 銀凇 DLC：本局每有 1 階生效中的坍縮範式，全隊攻擊與格擋各 +8%，且【國度】手牌減益效果減半！",
            new() { SamiBonusPerParadigmFraction = 0.08m, SamiDominionPenaltyHalved = true },
            SamiDlcOnly: true),
        new(
            "sami_ursus_blade",
            "烏薩斯斷刃",
            CollectibleRarity.Rare,
            CollectibleCategory.Offense,
            "「他並非缺乏決心，只是在自決那一瞬間，身體的本能反應鑄成了不可挽回的裂口。」",
            "❄️ 銀凇 DLC：本局每有 1 階生效中的坍縮範式，開戰獲得 +1 力量，且每場戰勝額外獲得 +8 金幣！",
            new() { SamiStrengthPerParadigm = 1, SamiVictoryGoldPerParadigm = 8 },
            SamiDlcOnly: true),
        new(
            "sami_anma_love",
            "安瑪的愛",
            CollectibleRarity.Legendary,
            CollectibleCategory.Economy,
            "「祂確是愛你的，口袋裡那份重量便是佐證；可祂的愛飄忽又無常。」",
            "❄️ 銀凇 DLC：收錄立即最大生命 +5，攻擊與格擋 +6%；每場戰鬥第 1 回合隨機觸發「安瑪的奇妙眷顧」（送額外能量／全敵易傷／厚甲／金幣）！",
            new() { AttackBonusFraction = 0.06m, BlockBonusFraction = 0.06m, HasAnmaWonder = true },
            ImmediateReward: new ContractSignupReward { MaxHpBonus = 5 },
            SamiDlcOnly: true)
    ];

    private static readonly Dictionary<string, CollectibleDefinition> ById =
        All.ToDictionary(c => c.Id, StringComparer.Ordinal);

    public static bool TryGet(string id, out CollectibleDefinition definition) =>
        ById.TryGetValue(id, out definition!);

    public static CollectibleAggregate Aggregate(IEnumerable<string>? ownedIds)
    {
        if (ownedIds == null)
        {
            return new CollectibleAggregate();
        }

        int ownedCount = 0;
        int kingCount = 0;
        decimal atk = 0m, firstTurnAtk = 0m, uncondFirstTurnAtk = 0m, lowHpAtk = 0m, goldAtk = 0m, goldAtkCap = 0m;
        decimal allDmg = 0m, skillBoost = 0m, vsBlock = 0m, oldFan = 0m, perContract = 0m;
        decimal blk = 0m, goldBlk = 0m, goldBlkCap = 0m, shopMult = 1m, goldMult = 1m, healMult = 1m, restMult = 1m;
        int strPer3 = 0, startBlk = 0, turnBlk = 0, firstBlk = 0, firstAtkBlk = 0;
        int unspentToBlk = 0, ringBlk = 0, ringWeak = 0, startVuln = 0, startWeak = 0;
        int maxEnergy = 0, firstEnergy = 0, firstDraw = 0, earlyDraw = 0, shuffleBlk = 0;
        int vicHeal = 0, vicGold = 0;
        int kingCrownStrDex = 0, startStr = 0, startDex = 0, startArt = 0;
        decimal enemyMaxHpCut = 0m;
        int pwrAoe = 0, pwrBlk = 0, hiEnergy = 0, hiDraw = 0, atkBlk = 0;
        int goldStrDex = 0, goldStrDexCap = 0, uncondTurnBlk = 0, uncondFirstDraw = 0, nonCombatGold = 0;
        bool hasSurvivor = false;
        decimal survivorCap = 0m;
        bool hasBladeDance = false;
        int avengerHitStr = 0, secondSkillAoe = 0, every3SkillsBlk = 0, every3SkillsDraw = 0;
        int exhaustBlk = 0, exhaustDmg = 0, goldStartBlk = 0, goldStartBlkCap = 0;
        int first2PwrArt = 0, first2PwrBlk = 0, eliteBossEnergy = 0;
        decimal nonAtkBonus = 0m, eliteBossDmg = 0m, eliteBossHeal = 0m;
        int turnSelfHpLoss = 0, everyTurnExtraDraw = 0, turnEndHeal = 0;
        decimal startMaxHpBlkFrac = 0m, lowHpTargetDmg = 0m, execFrac = 0m, cheatDeathHeal = 0m, samiPerPara = 0m;
        bool samiDomHalved = false, hasAnmaWonder = false;
        int samiStrPerPara = 0, samiGoldPerPara = 0;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ownedIds)
        {
            if (!seen.Add(id) || !TryGet(id, out CollectibleDefinition def))
            {
                continue;
            }

            ownedCount++;
            if (def.IsKingPiece) kingCount++;

            CollectibleEffectSpec e = def.Effects;
            atk += e.AttackBonusFraction;
            firstTurnAtk += e.FirstTurnAttackBonusFraction;
            uncondFirstTurnAtk += e.UnconditionalFirstTurnAttackBonusFraction;
            lowHpAtk += e.LowHpAttackBonusFraction;
            goldAtk += e.AttackBonusPer100Gold;
            goldAtkCap += e.AttackBonusPer100GoldCap;
            allDmg += e.AllDamageBonusFraction;
            skillBoost += e.SkillBoostNextAttackFraction;
            vsBlock += e.VsBlockedEnemyAttackBonusFraction;
            strPer3 += e.StrengthPer3Attacks;
            oldFan += e.OldFanDiversityBonusPerStack;
            perContract += e.BonusPerSignedContractFraction;

            blk += e.BlockBonusFraction;
            goldBlk += e.BlockBonusPer100Gold;
            goldBlkCap += e.BlockBonusPer100GoldCap;
            startBlk += e.CombatStartBlock;
            turnBlk += e.TurnStartBlock;
            firstBlk += e.FirstBlockPerTurnBonus;
            firstAtkBlk += e.FirstTurnAttackGrantBlock;
            unspentToBlk += e.UnspentEnergyToBlock;
            ringBlk += e.GuardRingBlock;
            ringWeak += e.GuardRingWeak;

            startVuln += e.CombatStartEnemyVulnerable;
            startWeak += e.CombatStartEnemyWeak;

            maxEnergy += e.MaxEnergyBonus;
            firstEnergy += e.FirstTurnEnergyBonus;
            firstDraw += e.FirstTurnDrawBonus;
            earlyDraw += e.EarlyTwoTurnsDrawBonus;
            shuffleBlk += e.ShuffleGrantBlock;

            shopMult *= e.ShopPriceMultiplier;
            goldMult *= e.GoldGainMultiplier;
            healMult *= e.HealMultiplier;
            restMult *= e.RestSiteHealMultiplier;
            vicHeal += e.VictoryHeal;
            vicGold += e.VictoryGold;

            kingCrownStrDex += e.KingCrownStrengthDex;
            startStr += e.CombatStartStrength;
            startDex += e.CombatStartDexterity;
            startArt += e.CombatStartArtifact;
            enemyMaxHpCut = Math.Min(0.40m, enemyMaxHpCut + e.CombatStartEnemyMaxHpReductionFraction);
            pwrAoe += e.PowerPlayAoeDamage;
            pwrBlk += e.PowerPlayBlock;
            hiEnergy += e.HighCostFirstCardEnergy;
            hiDraw += e.HighCostFirstCardDraw;
            atkBlk += e.AttackPlayGrantBlock;
            goldStrDex += e.StrengthDexPer150Gold;
            goldStrDexCap += e.StrengthDexPer150GoldCap;
            uncondTurnBlk += e.UnconditionalTurnStartBlock;
            uncondFirstDraw += e.UnconditionalFirstTurnDrawBonus;
            nonCombatGold += e.NonCombatRoomGold;
            if (e.HasSurvivorContractScaling)
            {
                hasSurvivor = true;
                survivorCap = Math.Max(survivorCap, e.SurvivorContractDamageCap);
            }
            if (e.HasBladeDancePower)
            {
                hasBladeDance = true;
            }

            avengerHitStr += e.AvengerHitGainStrength;
            nonAtkBonus += e.NonAttackDamageBonusFraction;
            secondSkillAoe += e.SecondSkillAoeDamage;
            every3SkillsBlk += e.Every3SkillsBlock;
            every3SkillsDraw += e.Every3SkillsDraw;
            exhaustBlk += e.ExhaustGrantBlock;
            exhaustDmg += e.ExhaustRandomDamage;
            goldStartBlk += e.CombatStartBlockPer100Gold;
            goldStartBlkCap += e.CombatStartBlockPer100GoldCap;
            first2PwrArt += e.FirstTwoPowersArtifact;
            first2PwrBlk += e.FirstTwoPowersBlock;
            eliteBossDmg += e.EliteBossDamageBonusFraction;
            eliteBossEnergy += e.EliteBossFirstTurnEnergy;
            eliteBossHeal += e.EliteBossVictoryHealFraction;
            turnSelfHpLoss += e.TurnStartSelfHpLoss;
            everyTurnExtraDraw += e.EveryTurnExtraDraw;
            turnEndHeal += e.TurnEndHeal;
            startMaxHpBlkFrac += e.CombatStartMaxHpBlockFraction;
            lowHpTargetDmg += e.LowHpTargetBonusDamageFraction;
            execFrac = Math.Max(execFrac, e.ExecuteNonBossHpFraction);
            cheatDeathHeal = Math.Max(cheatDeathHeal, e.CheatDeathHealFraction);
            samiPerPara += e.SamiBonusPerParadigmFraction;
            if (e.SamiDominionPenaltyHalved) samiDomHalved = true;
            samiStrPerPara += e.SamiStrengthPerParadigm;
            samiGoldPerPara += e.SamiVictoryGoldPerParadigm;
            if (e.HasAnmaWonder) hasAnmaWonder = true;
        }

        return new CollectibleAggregate
        {
            OwnedCount = ownedCount,
            KingPieceCount = kingCount,
            AttackBonusFraction = atk,
            FirstTurnAttackBonusFraction = firstTurnAtk,
            UnconditionalFirstTurnAttackBonusFraction = uncondFirstTurnAtk,
            LowHpAttackBonusFraction = lowHpAtk,
            AttackBonusPer100Gold = goldAtk,
            AttackBonusPer100GoldCap = goldAtkCap,
            AllDamageBonusFraction = allDmg,
            SkillBoostNextAttackFraction = skillBoost,
            VsBlockedEnemyAttackBonusFraction = vsBlock,
            StrengthPer3Attacks = strPer3,
            OldFanDiversityBonusPerStack = oldFan,
            BonusPerSignedContractFraction = perContract,
            BlockBonusFraction = blk,
            BlockBonusPer100Gold = goldBlk,
            BlockBonusPer100GoldCap = goldBlkCap,
            CombatStartBlock = startBlk,
            TurnStartBlock = turnBlk,
            FirstBlockPerTurnBonus = firstBlk,
            FirstTurnAttackGrantBlock = firstAtkBlk,
            UnspentEnergyToBlock = unspentToBlk,
            GuardRingBlock = ringBlk,
            GuardRingWeak = ringWeak,
            CombatStartEnemyVulnerable = startVuln,
            CombatStartEnemyWeak = startWeak,
            MaxEnergyBonus = maxEnergy,
            FirstTurnEnergyBonus = firstEnergy,
            FirstTurnDrawBonus = firstDraw,
            EarlyTwoTurnsDrawBonus = earlyDraw,
            ShuffleGrantBlock = shuffleBlk,
            ShopPriceMultiplier = shopMult,
            GoldGainMultiplier = goldMult,
            HealMultiplier = healMult,
            RestSiteHealMultiplier = restMult,
            VictoryHeal = vicHeal,
            VictoryGold = vicGold,
            KingCrownStrengthDex = kingCrownStrDex,
            CombatStartStrength = startStr,
            CombatStartDexterity = startDex,
            CombatStartArtifact = startArt,
            CombatStartEnemyMaxHpReductionFraction = enemyMaxHpCut,
            PowerPlayAoeDamage = pwrAoe,
            PowerPlayBlock = pwrBlk,
            HighCostFirstCardEnergy = hiEnergy,
            HighCostFirstCardDraw = hiDraw,
            AttackPlayGrantBlock = atkBlk,
            StrengthDexPer150Gold = goldStrDex,
            StrengthDexPer150GoldCap = goldStrDexCap,
            UnconditionalTurnStartBlock = uncondTurnBlk,
            UnconditionalFirstTurnDrawBonus = uncondFirstDraw,
            NonCombatRoomGold = nonCombatGold,
            HasSurvivorContractScaling = hasSurvivor,
            SurvivorContractDamageCap = survivorCap,
            HasBladeDancePower = hasBladeDance,
            AvengerHitGainStrength = avengerHitStr,
            NonAttackDamageBonusFraction = nonAtkBonus,
            SecondSkillAoeDamage = secondSkillAoe,
            Every3SkillsBlock = every3SkillsBlk,
            Every3SkillsDraw = every3SkillsDraw,
            ExhaustGrantBlock = exhaustBlk,
            ExhaustRandomDamage = exhaustDmg,
            CombatStartBlockPer100Gold = goldStartBlk,
            CombatStartBlockPer100GoldCap = goldStartBlkCap,
            FirstTwoPowersArtifact = first2PwrArt,
            FirstTwoPowersBlock = first2PwrBlk,
            EliteBossDamageBonusFraction = eliteBossDmg,
            EliteBossFirstTurnEnergy = eliteBossEnergy,
            EliteBossVictoryHealFraction = eliteBossHeal,
            TurnStartSelfHpLoss = turnSelfHpLoss,
            EveryTurnExtraDraw = everyTurnExtraDraw,
            TurnEndHeal = turnEndHeal,
            CombatStartMaxHpBlockFraction = startMaxHpBlkFrac,
            LowHpTargetBonusDamageFraction = lowHpTargetDmg,
            ExecuteNonBossHpFraction = execFrac,
            CheatDeathHealFraction = cheatDeathHeal,
            SamiBonusPerParadigmFraction = samiPerPara,
            SamiDominionPenaltyHalved = samiDomHalved,
            SamiStrengthPerParadigm = samiStrPerPara,
            SamiVictoryGoldPerParadigm = samiGoldPerPara,
            HasAnmaWonder = hasAnmaWonder
        };
    }

    public static List<string> RollOffers(IReadOnlyCollection<string> ownedIds, Random rng, int count = 3, bool samiDlcEnabled = false)
    {
        var ownedSet = new HashSet<string>(ownedIds ?? [], StringComparer.Ordinal);
        bool hasOneKing = ownedSet.Any(id => TryGet(id, out CollectibleDefinition d) && d.IsKingPiece);

        var pool = All.Where(c => !ownedSet.Contains(c.Id) && (!c.SamiDlcOnly || samiDlcEnabled)).ToList();
        var chosen = new List<CollectibleDefinition>(count);

        while (chosen.Count < count && pool.Count > 0)
        {
            int totalWeight = 0;
            foreach (CollectibleDefinition item in pool)
            {
                totalWeight += GetWeight(item, hasOneKing, samiDlcEnabled);
            }

            int roll = rng.Next(totalWeight);
            int acc = 0;
            CollectibleDefinition picked = pool[^1];
            foreach (CollectibleDefinition item in pool)
            {
                acc += GetWeight(item, hasOneKing, samiDlcEnabled);
                if (roll < acc)
                {
                    picked = item;
                    break;
                }
            }

            chosen.Add(picked);
            pool.Remove(picked);
        }

        return chosen
            .OrderBy(c => c.Rarity)
            .Select(c => c.Id)
            .ToList();
    }

    private static int GetWeight(CollectibleDefinition item, bool hasOneKing, bool samiDlcEnabled)
    {
        int w = item.Rarity switch
        {
            CollectibleRarity.Common => 48,
            CollectibleRarity.Rare => 34,
            CollectibleRarity.Legendary => 18,
            _ => 30
        };

        if (hasOneKing && item.IsKingPiece)
        {
            w += 18;
        }

        if (samiDlcEnabled && item.SamiDlcOnly)
        {
            w += 24;
        }

        return w;
    }

    public static string GetRarityLabel(CollectibleRarity rarity) => rarity switch
    {
        CollectibleRarity.Common => "普通藏品",
        CollectibleRarity.Rare => "稀有藏品",
        CollectibleRarity.Legendary => "傳說藏品",
        _ => "藏品"
    };

    public static string GetCategoryLabel(CollectibleCategory category) => category switch
    {
        CollectibleCategory.King => "國王套裝",
        CollectibleCategory.Offense => "進攻輸出",
        CollectibleCategory.Defense => "防禦輔助",
        CollectibleCategory.Economy => "經濟營運",
        _ => "藏品"
    };
}

/// <summary>
/// 針對領取收藏品的單一玩家確定性發放即時獎勵（古舊鑄幣、生還者合約、支援補給站、荒地茶壺）。
/// 發放期間暫時免除財政緊縮／醫療封鎖的扣減，確保全額到手。
/// </summary>
internal static class CollectibleRewardExecutor
{
    public static void GrantImmediateForPlayerFireAndForget(
        RunState runState,
        ulong playerNetId,
        CollectibleDefinition def,
        int pickIndex,
        Action? onCompleted = null)
    {
        if (def.ImmediateReward is not { HasAnyReward: true })
        {
            onCompleted?.Invoke();
            return;
        }

        ContractMultiplayerSync.EnqueueOrRunGrant(
            runState,
            $"collectible_reward:{playerNetId}:{def.Id}:{pickIndex}",
            rs => GrantImmediateForPlayerAsync(rs, playerNetId, def, pickIndex, onCompleted));
    }

    private static async Task GrantImmediateForPlayerAsync(
        RunState runState,
        ulong playerNetId,
        CollectibleDefinition def,
        int pickIndex,
        Action? onCompleted)
    {
        ContractSignupReward reward = def.ImmediateReward!;
        Player? player = runState.Players.FirstOrDefault(p => p.NetId == playerNetId);
        if (player == null)
        {
            onCompleted?.Invoke();
            return;
        }

        using (ContractRewardExecutor.BeginRewardGrantScope())
        {
            try
            {
                int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "collectible_reward", def.Id, pickIndex, player.NetId);
                var rng = new Random(seed);

                if (reward.MaxHpBonus > 0)
                {
                    await CreatureCmd.GainMaxHp(player.Creature, reward.MaxHpBonus);
                }

                if (reward.Gold > 0)
                {
                    await PlayerCmd.GainGold(reward.Gold, player);
                }

                if (reward.HealPercent > 0m && player.Creature.IsAlive)
                {
                    decimal healAmount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * reward.HealPercent));
                    await CreatureCmd.Heal(player.Creature, healAmount);
                }

                if (reward.RandomUpgrades > 0)
                {
                    var upgradable = player.Deck.Cards
                        .Where(c => c.IsUpgradable)
                        .OrderBy(c => c.Id.ToString(), StringComparer.Ordinal)
                        .ToList();

                    int count = Math.Min(reward.RandomUpgrades, upgradable.Count);
                    for (int i = 0; i < count; i++)
                    {
                        int idx = rng.Next(upgradable.Count);
                        CardModel card = upgradable[idx];
                        upgradable.RemoveAt(idx);
                        CardCmd.Upgrade(card);
                    }
                }

                if (reward.ChooseUpgrades > 0)
                {
                    ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
                    if (playerNetId == localNetId)
                    {
                        int upgradableCount = player.Deck.Cards.Count(c => c.IsUpgradable);
                        if (upgradableCount > 0)
                        {
                            int pickLimit = Math.Min(reward.ChooseUpgrades, upgradableCount);
                            var prefs = new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, pickLimit);
                            IEnumerable<CardModel> picked = await CardSelectCmd.FromDeckForUpgrade(player, prefs);
                            var chosenCards = picked.ToList();
                            if (chosenCards.Count > 0)
                            {
                                CardCmd.Upgrade(chosenCards, CardPreviewStyle.HorizontalLayout);
                                IReadOnlyList<CardModel> deckCards = player.Deck.Cards;
                                foreach (CardModel card in chosenCards)
                                {
                                    int deckIdx = -1;
                                    for (int i = 0; i < deckCards.Count; i++)
                                    {
                                        if (ReferenceEquals(deckCards[i], card))
                                        {
                                            deckIdx = i;
                                            break;
                                        }
                                    }

                                    ContractMultiplayerSync.SyncChosenCardUpgrade(runState, player.NetId, deckIdx, card.Id.ToString());
                                }
                            }
                        }
                    }
                }

                Entry.Logger.Info($"[{Entry.ModId}] Granted collectible reward '{def.Id}' to player {playerNetId}: {reward.FormatSummary()}");
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] Failed to grant collectible reward '{def.Id}': {ex.Message}");
            }
            finally
            {
                onCompleted?.Invoke();
            }
        }
    }
}
