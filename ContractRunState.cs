using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace ActDifficultyScaler;

/// <summary>
/// 單局危機合約狀態（含零分配指紋驗證快取快照 `ContractCompiledSnapshot` 與每位玩家藏品聚合快取）：
/// • 戰鬥熱路徑（傷害／格擋／上限／意圖預覽）直接讀取 O(1) 預計算欄位，完全零 LINQ 與零 GC 分配。
/// • 任何修改（簽署詞條、切換絕境、坍縮範式或異格變更、領取藏品）皆會由 O(N) 零分配指紋自動偵測並即時重建快照，100% 無過期快取風險。
/// </summary>
public sealed class ContractRunState
{
    private static readonly ConcurrentDictionary<ulong, string> PlayerKeyCache = new();
    private static readonly CollectibleAggregate EmptyCollectibles = new();

    private sealed class ContractCompiledSnapshot
    {
        public int TotalRiskLevel;
        public int SignedApexCount;
        public int SignedDlcEndingCount;
        public int BaseContractScore;

        public decimal ExtraEnemyHpBonusFraction;
        public decimal ExtraEnemyAttackBonusFraction;
        public decimal ExtraEnemyBlockBonusFraction;
        public int EnemyStartBlock;
        public int EnemyEndTurnBlock;

        public ContractPowerGrant[] EnemyStartPowers = [];
        public ContractPowerGrant[] PlayerStartPowers = [];

        public int FirstTurnDrawPenalty;
        public int EveryTurnDrawPenalty;
        public int FirstTurnEnergyPenalty;
        public int FourthTurnEnergyPenalty;

        public decimal PlayerAttackMultiplier = 1m;
        public decimal HealMultiplier = 1m;
        public decimal PlayerBlockMultiplier = 1m;
        public decimal ShopPriceMultiplier = 1m;
        public decimal GoldMultiplier = 1m;

        public decimal CombatMaxHpReductionFraction;
        public decimal EnemyCombatMaxHpReductionFraction;
        public int StrategicDispatchTriggerEnergy;
        public int StrategicDispatchTriggerDraw;
        public int NutritiousVictoryMaxHp;
        public int NervousImpairmentBurstDamage;
        public int NervousImpairmentBurstWeak;
        public int NervousImpairmentBurstFrail;
        public int MaxPowerCardsPerTurn;
        public int MaxSkillCardsPerTurn;
        public int ShuffleDazedCount;
        public bool HideEnemyIntents;
        public int RuggedTerrainPerTurn;
        public int RuggedTerrainExtraCycleBonus;
        public int FireAndSteelSingleTargetPercent;
        public int ApexZizaiSingleTargetBlock;
        public bool ManfredDodgeActive;
        public int EnemyDeathAllyStrength;
        public int EnemyUnblockedHitGainThorns;
        public int FrostNovaSingleTargetBlock;
        public int PatriotMarchSingleTargetPercent;
        public int SarkazSentinelStrength;
        public int SarkazSentinelBlock;
        public int NecrosisBurstDamage;
        public int NecrosisBurstWeak;
        public int VolatileSlugDeathDamage;
        public bool SamiWillActive;
        public bool SamiEntropyActive;
        public bool SamiGardenerActive;
        public bool SamiSandsActive;
        public int MechaLockdownPercent;
        public decimal EnemyAttackDamageTakenMultiplier = 1m;
        public decimal EnemyNonAttackDamageTakenMultiplier = 1m;
        public int DeflectionFieldBaseStacks;
        public int DeflectionFieldPerExtraPlayer;
        public int BattlefieldGhostPercent;
        public decimal PlayerNonAttackDamageBonusFraction;
        public int BreachPenaltyEnemyBlockPerEnergy;
        public int BreachPenaltyZeroEnergyBonusDraw;
        public int TargetedErosionEnemyBlock;
        public int TargetedErosionEnemyStrength;
        public int TargetedErosionPlayerEnergy;
        public int HeraldAuraPercent;
        public int RhineEngineerHealPercent;
        public int TopSecretFlatBlockPenalty;
        public int NutritiousVictoryHeal;
        public int NutritiousVictoryGold;
        public int LastLinePenaltyStrength;
        public int LastLinePenaltyBlock;
        public int RewardCardReduction;
        public bool HasFocusHunt;
        public decimal FocusHuntDamageMultiplier = 1m;
        public int FocusHuntDeathEnemyStrength;
        public int FocusHuntDeathEnemyBlock;
        public decimal TeammateDeathEnemyHealFraction;
        public int TeammateDeathEnemyStrength;
        public decimal FireRotationPrimaryBonus;
        public decimal FireRotationSupportPenalty;
        public int SquadBreachEnemyStrength;
        public int SquadBreachDazedCount;
        public int SquadZeroBreachBonusEnergy;
        public int SharedLogisticsCardCap;
        public decimal PhalanxShareFraction;
        public int CommsJamRelayDraw;
        public int CommsJamRelayBlock;

        public int VictoryBonusGold;
        public int VictoryBonusHeal;
        public int SurvivalVictoryBonusGold;
        public int SurvivalVictoryBonusHeal;
        public decimal EarlyThreeTurnsPlayerAttackBonus;
        public int PlayerCombatStartBonusBlock;
        public int PlayerFirstTurnBonusDraw;
        public int PlayerFirstTurnBonusEnergy;
        public int PlayerSecondTurnBonusDraw;
        public int PlayerSecondTurnBonusEnergy;
        public int PlayerTurnStartBonusBlock;
        public int ShuffleBonusDraw;
        public int ShuffleBonusEnergy;
        public int EnemyBlockBrokenRewardBlock;
        public int EnemyBlockBrokenRewardEnergy;
        public int FocusHuntTargetBonusEnergy;
        public int FocusHuntTargetBonusDraw;

        public ContractDefinition[] ActiveDefinitionsArray = [];
        public ContractEffectSpec[] ActiveEffectSpecsArray = [];
    }

    private sealed class CollectibleCacheEntry
    {
        public int Fingerprint;
        public int Count;
        public CollectibleAggregate Aggregate = EmptyCollectibles;
    }

    [JsonIgnore]
    private ContractCompiledSnapshot? _cachedSnapshot;
    [JsonIgnore]
    private long _cachedSnapshotFingerprint;
    [JsonIgnore]
    private Dictionary<ulong, CollectibleCacheEntry>? _collectibleCache;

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

    private void InvalidateCaches()
    {
        _cachedSnapshot = null;
        _collectibleCache?.Clear();
    }

    private long ComputeSnapshotFingerprint()
    {
        unchecked
        {
            long h = 17L;
            h = (h * 31L) + (AbyssModeActive ? 1L : 0L);

            List<string>? tags = SelectedTagIds;
            if (tags != null)
            {
                int tagCount = tags.Count;
                h = (h * 31L) + tagCount;
                for (int i = 0; i < tagCount; i++)
                {
                    h = (h * 31L) + RuntimeHelpers.GetHashCode(tags[i]);
                }
            }

            SamiRunState? sami = Sami;
            if (sami != null)
            {
                h = (h * 31L) + (sami.Enabled ? 7L : 3L);
                List<string>? alters = sami.SignedAlterFamilyIds;
                if (alters != null)
                {
                    int ac = alters.Count;
                    h = (h * 31L) + ac;
                    for (int i = 0; i < ac; i++)
                    {
                        h = (h * 31L) + RuntimeHelpers.GetHashCode(alters[i]);
                    }
                }

                Dictionary<string, int>? paradigms = sami.ActiveParadigms;
                if (paradigms != null)
                {
                    h = (h * 31L) + paradigms.Count;
                    if (sami.Enabled && paradigms.Count > 0)
                    {
                        long pXor = 0L;
                        foreach (KeyValuePair<string, int> kv in paradigms)
                        {
                            pXor ^= ((long)RuntimeHelpers.GetHashCode(kv.Key) << 4) ^ kv.Value;
                        }
                        h = (h * 31L) + pXor;
                    }
                }
            }

            return h;
        }
    }

    private ContractCompiledSnapshot GetSnapshot()
    {
        long fp = ComputeSnapshotFingerprint();
        if (_cachedSnapshot != null && _cachedSnapshotFingerprint == fp)
        {
            return _cachedSnapshot;
        }

        ContractCompiledSnapshot snap = CompileSnapshot();
        _cachedSnapshot = snap;
        _cachedSnapshotFingerprint = fp;
        return snap;
    }

    private ContractCompiledSnapshot CompileSnapshot()
    {
        var s = new ContractCompiledSnapshot();
        bool abyss = AbyssModeActive;
        SamiRunState? sami = Sami;
        List<string>? tags = SelectedTagIds;
        int tagCount = tags?.Count ?? 0;

        var defs = new List<ContractDefinition>(tagCount);
        var specs = new List<ContractEffectSpec>(tagCount + 4);
        List<ContractPowerGrant>? enemyPowers = null;
        List<ContractPowerGrant>? playerPowers = null;

        int minPowerCap = int.MaxValue;
        int minSkillCap = int.MaxValue;
        int minLogisticsCap = int.MaxValue;

        if (tags != null)
        {
            for (int i = 0; i < tagCount; i++)
            {
                if (!ContractCatalog.TryGet(tags[i], out ContractDefinition def)) continue;
                defs.Add(def);

                if (def.Category == ContractCategory.Apex) s.SignedApexCount++;
                else if (def.Category == ContractCategory.DlcEnding) s.SignedDlcEndingCount++;

                ContractEffectSpec d = def.Effects;
                specs.Add(d);

                bool isAlter = sami != null &&
                               sami.IsAlterSigned(def.FamilyId) &&
                               SamiDlcCatalog.TryGetAlterVariant(def.FamilyId, out _);

                // 先累積基礎詞條（競合上限類取 Max），再疊加異格額外加成（異格加成一律累加 +=）
                AccumulateEffectSpec(s, d, abyss, isAlterBonus: false, ref enemyPowers);

                if (isAlter && SamiDlcCatalog.TryGetAlterVariant(def.FamilyId, out SamiAlterVariantDefinition alter))
                {
                    s.TotalRiskLevel += def.RiskLevel + alter.ExtraRisk;
                    s.BaseContractScore += (int)DifficultyMath.RoundAwayFromZero(def.ScorePoints * alter.ScoreMultiplier);
                    specs.Add(alter.ExtraEffects);
                    AccumulateEffectSpec(s, alter.ExtraEffects, abyss, isAlterBonus: true, ref enemyPowers);
                }
                else
                {
                    s.TotalRiskLevel += def.RiskLevel;
                    s.BaseContractScore += def.ScorePoints;
                }

                // 僅來自 ActiveDefinitions 的欄位（維持與原先 100% 相同語意）
                if (d.PlayerStartPowers.Count > 0)
                {
                    playerPowers ??= [];
                    for (int pi = 0; pi < d.PlayerStartPowers.Count; pi++)
                    {
                        ContractPowerGrant g = d.PlayerStartPowers[pi];
                        if (!abyss || IsPlayerNegativeDebuffPower(g.PowerType))
                        {
                            playerPowers.Add(g);
                        }
                    }
                }

                s.FirstTurnDrawPenalty += d.FirstTurnDrawPenalty;
                s.EveryTurnDrawPenalty += d.EveryTurnDrawPenalty;
                s.FirstTurnEnergyPenalty += d.FirstTurnEnergyPenalty;
                s.FourthTurnEnergyPenalty += d.FourthTurnEnergyPenalty;

                if (!(abyss && d.PlayerAttackMultiplier > 1m)) s.PlayerAttackMultiplier *= d.PlayerAttackMultiplier;
                s.HealMultiplier *= d.HealMultiplier;
                if (!(abyss && d.PlayerBlockMultiplier > 1m)) s.PlayerBlockMultiplier *= d.PlayerBlockMultiplier;
                s.GoldMultiplier *= d.GoldMultiplier;

                s.CombatMaxHpReductionFraction += d.CombatMaxHpReductionFraction;
                if (!abyss)
                {
                    s.EnemyCombatMaxHpReductionFraction += d.EnemyCombatMaxHpReductionFraction;
                    s.StrategicDispatchTriggerEnergy += d.StrategicDispatchTriggerEnergy;
                    s.StrategicDispatchTriggerDraw += d.StrategicDispatchTriggerDraw;
                    s.NutritiousVictoryMaxHp += d.NutritiousVictoryMaxHp;
                    s.PlayerNonAttackDamageBonusFraction += d.PlayerNonAttackDamageBonusFraction;
                    s.BreachPenaltyZeroEnergyBonusDraw += d.BreachPenaltyZeroEnergyBonusDraw;
                    s.TargetedErosionPlayerEnergy += d.TargetedErosionPlayerEnergy;
                    s.NutritiousVictoryHeal += d.NutritiousVictoryHeal;
                    s.NutritiousVictoryGold += d.NutritiousVictoryGold;
                    s.SquadZeroBreachBonusEnergy += d.SquadZeroBreachBonusEnergy;
                    if (d.PhalanxShareFraction > s.PhalanxShareFraction) s.PhalanxShareFraction = d.PhalanxShareFraction;
                    s.CommsJamRelayDraw += d.CommsJamRelayDraw;
                    s.CommsJamRelayBlock += d.CommsJamRelayBlock;
                    s.VictoryBonusHeal += d.VictoryBonusHeal;
                    s.SurvivalVictoryBonusGold += d.SurvivalVictoryBonusGold;
                    s.SurvivalVictoryBonusHeal += d.SurvivalVictoryBonusHeal;
                    s.EarlyThreeTurnsPlayerAttackBonus += d.EarlyThreeTurnsPlayerAttackBonus;
                    s.PlayerCombatStartBonusBlock += d.PlayerCombatStartBonusBlock;
                    s.PlayerFirstTurnBonusDraw += d.PlayerFirstTurnBonusDraw;
                    s.PlayerFirstTurnBonusEnergy += d.PlayerFirstTurnBonusEnergy;
                    s.PlayerSecondTurnBonusDraw += d.PlayerSecondTurnBonusDraw;
                    s.PlayerSecondTurnBonusEnergy += d.PlayerSecondTurnBonusEnergy;
                    s.PlayerTurnStartBonusBlock += d.PlayerTurnStartBonusBlock;
                    s.ShuffleBonusDraw += d.ShuffleBonusDraw;
                    s.ShuffleBonusEnergy += d.ShuffleBonusEnergy;
                    s.EnemyBlockBrokenRewardBlock += d.EnemyBlockBrokenRewardBlock;
                    s.EnemyBlockBrokenRewardEnergy += d.EnemyBlockBrokenRewardEnergy;
                    s.FocusHuntTargetBonusEnergy += d.FocusHuntTargetBonusEnergy;
                    s.FocusHuntTargetBonusDraw += d.FocusHuntTargetBonusDraw;
                }

                if (d.MaxPowerCardsPerTurn > 0 && d.MaxPowerCardsPerTurn < minPowerCap) minPowerCap = d.MaxPowerCardsPerTurn;
                if (d.MaxSkillCardsPerTurn > 0 && d.MaxSkillCardsPerTurn < minSkillCap) minSkillCap = d.MaxSkillCardsPerTurn;
                if (d.SharedLogisticsCardCap > 0 && d.SharedLogisticsCardCap < minLogisticsCap) minLogisticsCap = d.SharedLogisticsCardCap;

                s.ShuffleDazedCount += d.ShuffleDazedCount;
                if (d.HideEnemyIntents) s.HideEnemyIntents = true;
                s.RuggedTerrainPerTurn += d.RuggedTerrainPerTurn;
                s.RuggedTerrainExtraCycleBonus += d.RuggedTerrainExtraCycleBonus;
                if (d.FireAndSteelSingleTargetPercent > s.FireAndSteelSingleTargetPercent) s.FireAndSteelSingleTargetPercent = d.FireAndSteelSingleTargetPercent;
                if (d.ApexZizaiSingleTargetBlock > s.ApexZizaiSingleTargetBlock) s.ApexZizaiSingleTargetBlock = d.ApexZizaiSingleTargetBlock;
                if (d.ManfredDodgeActive) s.ManfredDodgeActive = true;
                s.EnemyDeathAllyStrength += d.EnemyDeathAllyStrength;
                s.EnemyUnblockedHitGainThorns += d.EnemyUnblockedHitGainThorns;
                if (d.FrostNovaSingleTargetBlock > s.FrostNovaSingleTargetBlock) s.FrostNovaSingleTargetBlock = d.FrostNovaSingleTargetBlock;
                if (d.PatriotMarchSingleTargetPercent > s.PatriotMarchSingleTargetPercent) s.PatriotMarchSingleTargetPercent = d.PatriotMarchSingleTargetPercent;
                if (d.MechaLockdownPercent > s.MechaLockdownPercent) s.MechaLockdownPercent = d.MechaLockdownPercent;

                if (!(abyss && d.EnemyAttackDamageTakenMultiplier > 1m)) s.EnemyAttackDamageTakenMultiplier *= d.EnemyAttackDamageTakenMultiplier;
                if (!(abyss && d.EnemyNonAttackDamageTakenMultiplier > 1m)) s.EnemyNonAttackDamageTakenMultiplier *= d.EnemyNonAttackDamageTakenMultiplier;

                if (d.BattlefieldGhostPercent > s.BattlefieldGhostPercent) s.BattlefieldGhostPercent = d.BattlefieldGhostPercent;
                s.BreachPenaltyEnemyBlockPerEnergy += d.BreachPenaltyEnemyBlockPerEnergy;
                s.TargetedErosionEnemyBlock += d.TargetedErosionEnemyBlock;
                s.TargetedErosionEnemyStrength += d.TargetedErosionEnemyStrength;
                if (d.HeraldAuraPercent > s.HeraldAuraPercent) s.HeraldAuraPercent = d.HeraldAuraPercent;
                if (d.RhineEngineerHealPercent > s.RhineEngineerHealPercent) s.RhineEngineerHealPercent = d.RhineEngineerHealPercent;
                s.TopSecretFlatBlockPenalty += d.TopSecretFlatBlockPenalty;
                s.LastLinePenaltyStrength += d.LastLinePenaltyStrength;
                s.LastLinePenaltyBlock += d.LastLinePenaltyBlock;
                s.RewardCardReduction += d.RewardCardReduction;
                if (d.EnableFocusHunt) s.HasFocusHunt = true;
                s.FocusHuntDamageMultiplier *= d.FocusHuntDamageMultiplier;
                s.FocusHuntDeathEnemyStrength += d.FocusHuntDeathEnemyStrength;
                s.FocusHuntDeathEnemyBlock += d.FocusHuntDeathEnemyBlock;
                s.TeammateDeathEnemyHealFraction += d.TeammateDeathEnemyHealFraction;
                s.TeammateDeathEnemyStrength += d.TeammateDeathEnemyStrength;
                if (d.FireRotationPrimaryBonus > s.FireRotationPrimaryBonus) s.FireRotationPrimaryBonus = d.FireRotationPrimaryBonus;
                if (d.FireRotationSupportPenalty > s.FireRotationSupportPenalty) s.FireRotationSupportPenalty = d.FireRotationSupportPenalty;
                s.SquadBreachEnemyStrength += d.SquadBreachEnemyStrength;
                s.SquadBreachDazedCount += d.SquadBreachDazedCount;
            }
        }

        if (sami is { Enabled: true })
        {
            foreach (KeyValuePair<string, int> kv in sami.ActiveParadigms)
            {
                if (SamiDlcCatalog.TryGetParadigm(kv.Key, out SamiParadigmDefinition pDef))
                {
                    s.TotalRiskLevel += kv.Value * pDef.RiskPerLevel;
                    s.BaseContractScore += kv.Value >= 2 ? pDef.Level2Score : pDef.Level1Score;
                }
            }

            int paradoxLv = sami.GetParadigmLevel(SamiDlcCatalog.ParadigmParadox);
            if (paradoxLv == 1) s.ShopPriceMultiplier *= 1.30m;
            else if (paradoxLv >= 2) s.ShopPriceMultiplier *= 1.50m;
        }

        s.PlayerAttackMultiplier = Math.Clamp(s.PlayerAttackMultiplier, 0.25m, 3.00m);
        s.HealMultiplier = Math.Clamp(s.HealMultiplier, 0.20m, 2.50m);
        s.PlayerBlockMultiplier = Math.Clamp(s.PlayerBlockMultiplier, 0.25m, 3.00m);
        s.CombatMaxHpReductionFraction = Math.Clamp(s.CombatMaxHpReductionFraction, 0m, 0.75m);
        s.EnemyCombatMaxHpReductionFraction = Math.Clamp(s.EnemyCombatMaxHpReductionFraction, 0m, 0.50m);
        s.EnemyAttackDamageTakenMultiplier = Math.Clamp(s.EnemyAttackDamageTakenMultiplier, 0.35m, 2.00m);
        s.EnemyNonAttackDamageTakenMultiplier = Math.Clamp(s.EnemyNonAttackDamageTakenMultiplier, 0.35m, 2.00m);
        s.MaxPowerCardsPerTurn = minPowerCap == int.MaxValue ? 0 : minPowerCap;
        s.MaxSkillCardsPerTurn = minSkillCap == int.MaxValue ? 0 : minSkillCap;
        s.SharedLogisticsCardCap = minLogisticsCap == int.MaxValue ? 0 : minLogisticsCap;

        s.ActiveDefinitionsArray = defs.ToArray();
        s.ActiveEffectSpecsArray = specs.ToArray();
        s.EnemyStartPowers = enemyPowers != null ? enemyPowers.ToArray() : [];
        s.PlayerStartPowers = playerPowers != null ? playerPowers.ToArray() : [];
        return s;
    }

    private static void AccumulateEffectSpec(
        ContractCompiledSnapshot s,
        ContractEffectSpec e,
        bool abyss,
        bool isAlterBonus,
        ref List<ContractPowerGrant>? enemyPowers)
    {
        s.ExtraEnemyHpBonusFraction += e.EnemyHpBonus;
        s.ExtraEnemyAttackBonusFraction += e.EnemyAttackBonus;
        s.ExtraEnemyBlockBonusFraction += e.EnemyBlockBonus;
        s.EnemyStartBlock += e.EnemyStartBlock;
        s.EnemyEndTurnBlock += e.EnemyEndTurnBlock;

        if (e.EnemyStartPowers.Count > 0)
        {
            enemyPowers ??= [];
            for (int i = 0; i < e.EnemyStartPowers.Count; i++)
            {
                enemyPowers.Add(e.EnemyStartPowers[i]);
            }
        }

        s.ShopPriceMultiplier *= e.ShopPriceMultiplier;
        if (isAlterBonus)
        {
            s.NervousImpairmentBurstDamage += e.NervousImpairmentBurstDamage;
            s.NervousImpairmentBurstWeak += e.NervousImpairmentBurstWeak;
            s.NervousImpairmentBurstFrail += e.NervousImpairmentBurstFrail;
        }
        else
        {
            if (e.NervousImpairmentBurstDamage > s.NervousImpairmentBurstDamage) s.NervousImpairmentBurstDamage = e.NervousImpairmentBurstDamage;
            if (e.NervousImpairmentBurstWeak > s.NervousImpairmentBurstWeak) s.NervousImpairmentBurstWeak = e.NervousImpairmentBurstWeak;
            if (e.NervousImpairmentBurstFrail > s.NervousImpairmentBurstFrail) s.NervousImpairmentBurstFrail = e.NervousImpairmentBurstFrail;
        }

        s.SarkazSentinelStrength += e.SarkazSentinelStrength;
        s.SarkazSentinelBlock += e.SarkazSentinelBlock;
        s.NecrosisBurstDamage += e.NecrosisBurstDamage;
        s.NecrosisBurstWeak += e.NecrosisBurstWeak;
        s.VolatileSlugDeathDamage += e.VolatileSlugDeathDamage;
        if (e.SamiWillActive) s.SamiWillActive = true;
        if (e.SamiEntropyActive) s.SamiEntropyActive = true;
        if (e.SamiGardenerActive) s.SamiGardenerActive = true;
        if (e.SamiSandsActive) s.SamiSandsActive = true;
        s.DeflectionFieldBaseStacks += e.DeflectionFieldBaseStacks;
        s.DeflectionFieldPerExtraPlayer += e.DeflectionFieldPerExtraPlayer;
        if (!abyss) s.VictoryBonusGold += e.VictoryBonusGold;
    }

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
        var cleanTags = new List<string>(SelectedTagIds.Count);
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
        InvalidateCaches();
    }

    public static string PlayerKey(ulong netId) =>
        PlayerKeyCache.GetOrAdd(netId, static id => id.ToString(CultureInfo.InvariantCulture));

    public IReadOnlyList<string> GetPlayerCollectibleIds(ulong netId)
    {
        if (PlayerCollectibles == null || PlayerCollectibles.Count == 0)
        {
            return Array.Empty<string>();
        }

        string key = PlayerKey(netId);
        return PlayerCollectibles.TryGetValue(key, out List<string>? list) ? list : Array.Empty<string>();
    }

    public CollectibleAggregate GetPlayerCollectibles(ulong netId)
    {
        if (PlayerCollectibles == null || PlayerCollectibles.Count == 0)
        {
            return EmptyCollectibles;
        }

        string key = PlayerKey(netId);
        if (!PlayerCollectibles.TryGetValue(key, out List<string>? list) || list == null || list.Count == 0)
        {
            return EmptyCollectibles;
        }

        int fp = ComputeListFingerprint(list);
        _collectibleCache ??= new Dictionary<ulong, CollectibleCacheEntry>(4);
        if (_collectibleCache.TryGetValue(netId, out CollectibleCacheEntry? entry) &&
            entry.Count == list.Count &&
            entry.Fingerprint == fp)
        {
            return entry.Aggregate;
        }

        CollectibleAggregate agg = CollectibleCatalog.Aggregate(list);
        _collectibleCache[netId] = new CollectibleCacheEntry
        {
            Count = list.Count,
            Fingerprint = fp,
            Aggregate = agg
        };
        return agg;
    }

    private static int ComputeListFingerprint(List<string> list)
    {
        unchecked
        {
            int h = 17;
            int n = list.Count;
            for (int i = 0; i < n; i++)
            {
                h = (h * 31) + RuntimeHelpers.GetHashCode(list[i]);
            }
            return h;
        }
    }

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

    public bool TryRecordPlayerCollectible(ulong netId, string? collectibleId, int? expectedPickIndex = null)
    {
        if (string.IsNullOrWhiteSpace(collectibleId) || !CollectibleCatalog.TryGet(collectibleId, out _))
        {
            return false;
        }

        if (GetPendingCollectiblePicks(netId) <= 0)
        {
            return false;
        }

        string key = PlayerKey(netId);
        if (!PlayerCollectibles.TryGetValue(key, out List<string>? list))
        {
            list = [];
            PlayerCollectibles[key] = list;
        }

        int claimed = PlayerCollectibleClaimedCount.TryGetValue(key, out int c) ? c : list.Count;

        // 若指定 PickIndex（多人連線領取），必須與當前已領次數嚴格對齊，防止重複封包重放或多扣次數
        if (expectedPickIndex.HasValue && expectedPickIndex.Value != claimed)
        {
            return false;
        }

        if (list.Contains(collectibleId, StringComparer.Ordinal))
        {
            return false;
        }

        list.Add(collectibleId);
        _collectibleCache?.Remove(netId);
        PlayerCollectibleClaimedCount[key] = Math.Max(claimed + 1, list.Count);
        return true;
    }

    private static bool IsPlayerNegativeDebuffPower(Type powerType) =>
        powerType == typeof(NervousImpairmentPower) ||
        powerType == typeof(NecrosisImpairmentPower) ||
        powerType == typeof(TempoShacklePower) ||
        powerType == typeof(FateChainPower) ||
        powerType == typeof(VulnerablePower) ||
        powerType == typeof(WeakPower) ||
        powerType == typeof(FrailPower);

    [JsonIgnore] public IEnumerable<ContractDefinition> ActiveDefinitions => GetSnapshot().ActiveDefinitionsArray;
    [JsonIgnore] public IEnumerable<ContractEffectSpec> ActiveEffectSpecs => GetSnapshot().ActiveEffectSpecsArray;
    [JsonIgnore] public int TotalRiskLevel => GetSnapshot().TotalRiskLevel;
    [JsonIgnore] public int SignedApexCount => GetSnapshot().SignedApexCount;
    [JsonIgnore] public int SignedDlcEndingCount => GetSnapshot().SignedDlcEndingCount;
    [JsonIgnore] public bool HasSignedDlcEnding => GetSnapshot().SignedDlcEndingCount > 0;
    [JsonIgnore] public int BaseContractScore => GetSnapshot().BaseContractScore;

    [JsonIgnore] public decimal ExtraEnemyHpBonusFraction => GetSnapshot().ExtraEnemyHpBonusFraction;
    [JsonIgnore] public decimal ExtraEnemyAttackBonusFraction => GetSnapshot().ExtraEnemyAttackBonusFraction;
    [JsonIgnore] public decimal ExtraEnemyBlockBonusFraction => GetSnapshot().ExtraEnemyBlockBonusFraction;
    [JsonIgnore] public int EnemyStartBlock => GetSnapshot().EnemyStartBlock;
    [JsonIgnore] public int EnemyEndTurnBlock => GetSnapshot().EnemyEndTurnBlock;

    public IEnumerable<ContractPowerGrant> GetEnemyStartPowers() => GetSnapshot().EnemyStartPowers;
    public IEnumerable<ContractPowerGrant> GetPlayerStartPowers() => GetSnapshot().PlayerStartPowers;

    public int GetEnemyEnrageStrengthForRound(int roundNumber)
    {
        ContractDefinition[] defs = GetSnapshot().ActiveDefinitionsArray;
        int sum = 0;
        for (int i = 0; i < defs.Length; i++)
        {
            ContractEffectSpec e = defs[i].Effects;
            if (e.EnemyEnrageStartRound > 0 && roundNumber >= e.EnemyEnrageStartRound)
            {
                sum += e.EnemyEnrageStrength;
            }
        }
        return sum;
    }

    public decimal GetEnemyEnrageBlockForRound(int roundNumber, int playerCount)
    {
        decimal total = 0m;
        int scaledPlayers = Math.Max(1, playerCount);
        ContractDefinition[] defs = GetSnapshot().ActiveDefinitionsArray;
        for (int i = 0; i < defs.Length; i++)
        {
            ContractEffectSpec e = defs[i].Effects;
            if (e.EnemyEnrageStartRound > 0 &&
                e.EnemyEnrageBlock > 0 &&
                roundNumber >= e.EnemyEnrageStartRound)
            {
                decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNumber - e.EnemyEnrageStartRound);
                decimal gained = Math.Max(1m, DifficultyMath.RoundAwayFromZero(e.EnemyEnrageBlock * scaledPlayers * decay));
                total += gained;
            }
        }
        return total;
    }

    [JsonIgnore] public int FirstTurnDrawPenalty => GetSnapshot().FirstTurnDrawPenalty;
    [JsonIgnore] public int EveryTurnDrawPenalty => GetSnapshot().EveryTurnDrawPenalty;
    [JsonIgnore] public int FirstTurnEnergyPenalty => GetSnapshot().FirstTurnEnergyPenalty;
    [JsonIgnore] public int FourthTurnEnergyPenalty => GetSnapshot().FourthTurnEnergyPenalty;
    [JsonIgnore] public decimal PlayerAttackMultiplier => GetSnapshot().PlayerAttackMultiplier;
    [JsonIgnore] public decimal HealMultiplier => GetSnapshot().HealMultiplier;
    [JsonIgnore] public decimal PlayerBlockMultiplier => GetSnapshot().PlayerBlockMultiplier;
    [JsonIgnore] public decimal ShopPriceMultiplier => GetSnapshot().ShopPriceMultiplier;
    [JsonIgnore] public decimal GoldMultiplier => GetSnapshot().GoldMultiplier;
    [JsonIgnore] public decimal CombatMaxHpReductionFraction => GetSnapshot().CombatMaxHpReductionFraction;
    [JsonIgnore] public decimal EnemyCombatMaxHpReductionFraction => GetSnapshot().EnemyCombatMaxHpReductionFraction;
    [JsonIgnore] public int StrategicDispatchTriggerEnergy => GetSnapshot().StrategicDispatchTriggerEnergy;
    [JsonIgnore] public int StrategicDispatchTriggerDraw => GetSnapshot().StrategicDispatchTriggerDraw;
    [JsonIgnore] public int NutritiousVictoryMaxHp => GetSnapshot().NutritiousVictoryMaxHp;
    [JsonIgnore] public int NervousImpairmentBurstDamage => GetSnapshot().NervousImpairmentBurstDamage;
    [JsonIgnore] public int NervousImpairmentBurstWeak => GetSnapshot().NervousImpairmentBurstWeak;
    [JsonIgnore] public int NervousImpairmentBurstFrail => GetSnapshot().NervousImpairmentBurstFrail;
    [JsonIgnore] public int MaxPowerCardsPerTurn => GetSnapshot().MaxPowerCardsPerTurn;
    [JsonIgnore] public int MaxSkillCardsPerTurn => GetSnapshot().MaxSkillCardsPerTurn;
    [JsonIgnore] public int ShuffleDazedCount => GetSnapshot().ShuffleDazedCount;
    [JsonIgnore] public bool HideEnemyIntents => GetSnapshot().HideEnemyIntents;
    [JsonIgnore] public int RuggedTerrainPerTurn => GetSnapshot().RuggedTerrainPerTurn;
    [JsonIgnore] public int RuggedTerrainExtraCycleBonus => GetSnapshot().RuggedTerrainExtraCycleBonus;
    [JsonIgnore] public int FireAndSteelSingleTargetPercent => GetSnapshot().FireAndSteelSingleTargetPercent;
    [JsonIgnore] public int ApexZizaiSingleTargetBlock => GetSnapshot().ApexZizaiSingleTargetBlock;
    [JsonIgnore] public bool ManfredDodgeActive => GetSnapshot().ManfredDodgeActive;
    [JsonIgnore] public int EnemyDeathAllyStrength => GetSnapshot().EnemyDeathAllyStrength;
    [JsonIgnore] public int EnemyUnblockedHitGainThorns => GetSnapshot().EnemyUnblockedHitGainThorns;
    [JsonIgnore] public int FrostNovaSingleTargetBlock => GetSnapshot().FrostNovaSingleTargetBlock;
    [JsonIgnore] public int PatriotMarchSingleTargetPercent => GetSnapshot().PatriotMarchSingleTargetPercent;
    [JsonIgnore] public int SarkazSentinelStrength => GetSnapshot().SarkazSentinelStrength;
    [JsonIgnore] public int SarkazSentinelBlock => GetSnapshot().SarkazSentinelBlock;
    [JsonIgnore] public int NecrosisBurstDamage => GetSnapshot().NecrosisBurstDamage;
    [JsonIgnore] public int NecrosisBurstWeak => GetSnapshot().NecrosisBurstWeak;
    [JsonIgnore] public int VolatileSlugDeathDamage => GetSnapshot().VolatileSlugDeathDamage;
    [JsonIgnore] public bool SamiWillActive => GetSnapshot().SamiWillActive;
    [JsonIgnore] public bool SamiEntropyActive => GetSnapshot().SamiEntropyActive;
    [JsonIgnore] public bool SamiGardenerActive => GetSnapshot().SamiGardenerActive;
    [JsonIgnore] public bool SamiSandsActive => GetSnapshot().SamiSandsActive;
    [JsonIgnore] public int MechaLockdownPercent => GetSnapshot().MechaLockdownPercent;
    [JsonIgnore] public decimal EnemyAttackDamageTakenMultiplier => GetSnapshot().EnemyAttackDamageTakenMultiplier;
    [JsonIgnore] public decimal EnemyNonAttackDamageTakenMultiplier => GetSnapshot().EnemyNonAttackDamageTakenMultiplier;
    [JsonIgnore] public int DeflectionFieldBaseStacks => GetSnapshot().DeflectionFieldBaseStacks;
    [JsonIgnore] public int DeflectionFieldPerExtraPlayer => GetSnapshot().DeflectionFieldPerExtraPlayer;

    public int GetEffectiveDeflectionFieldStacks(int playerCount)
    {
        ContractCompiledSnapshot s = GetSnapshot();
        if (s.DeflectionFieldBaseStacks <= 0) return 0;
        int extraPlayers = Math.Max(0, playerCount - 1);
        return s.DeflectionFieldBaseStacks + (extraPlayers * s.DeflectionFieldPerExtraPlayer);
    }

    [JsonIgnore] public int BattlefieldGhostPercent => GetSnapshot().BattlefieldGhostPercent;
    [JsonIgnore] public decimal PlayerNonAttackDamageBonusFraction => GetSnapshot().PlayerNonAttackDamageBonusFraction;
    [JsonIgnore] public int BreachPenaltyEnemyBlockPerEnergy => GetSnapshot().BreachPenaltyEnemyBlockPerEnergy;
    [JsonIgnore] public int BreachPenaltyZeroEnergyBonusDraw => GetSnapshot().BreachPenaltyZeroEnergyBonusDraw;
    [JsonIgnore] public int TargetedErosionEnemyBlock => GetSnapshot().TargetedErosionEnemyBlock;
    [JsonIgnore] public int TargetedErosionEnemyStrength => GetSnapshot().TargetedErosionEnemyStrength;
    [JsonIgnore] public int TargetedErosionPlayerEnergy => GetSnapshot().TargetedErosionPlayerEnergy;
    [JsonIgnore] public int HeraldAuraPercent => GetSnapshot().HeraldAuraPercent;
    [JsonIgnore] public int RhineEngineerHealPercent => GetSnapshot().RhineEngineerHealPercent;
    [JsonIgnore] public int TopSecretFlatBlockPenalty => GetSnapshot().TopSecretFlatBlockPenalty;
    [JsonIgnore] public int NutritiousVictoryHeal => GetSnapshot().NutritiousVictoryHeal;
    [JsonIgnore] public int NutritiousVictoryGold => GetSnapshot().NutritiousVictoryGold;
    [JsonIgnore] public int LastLinePenaltyStrength => GetSnapshot().LastLinePenaltyStrength;
    [JsonIgnore] public int LastLinePenaltyBlock => GetSnapshot().LastLinePenaltyBlock;
    [JsonIgnore] public int RewardCardReduction => GetSnapshot().RewardCardReduction;
    [JsonIgnore] public bool HasFocusHunt => GetSnapshot().HasFocusHunt;
    [JsonIgnore] public decimal FocusHuntDamageMultiplier => GetSnapshot().FocusHuntDamageMultiplier;
    [JsonIgnore] public int FocusHuntDeathEnemyStrength => GetSnapshot().FocusHuntDeathEnemyStrength;
    [JsonIgnore] public int FocusHuntDeathEnemyBlock => GetSnapshot().FocusHuntDeathEnemyBlock;
    [JsonIgnore] public decimal TeammateDeathEnemyHealFraction => GetSnapshot().TeammateDeathEnemyHealFraction;
    [JsonIgnore] public int TeammateDeathEnemyStrength => GetSnapshot().TeammateDeathEnemyStrength;
    [JsonIgnore] public decimal FireRotationPrimaryBonus => GetSnapshot().FireRotationPrimaryBonus;
    [JsonIgnore] public decimal FireRotationSupportPenalty => GetSnapshot().FireRotationSupportPenalty;
    [JsonIgnore] public int SquadBreachEnemyStrength => GetSnapshot().SquadBreachEnemyStrength;
    [JsonIgnore] public int SquadBreachDazedCount => GetSnapshot().SquadBreachDazedCount;
    [JsonIgnore] public int SquadZeroBreachBonusEnergy => GetSnapshot().SquadZeroBreachBonusEnergy;
    [JsonIgnore] public int SharedLogisticsCardCap => GetSnapshot().SharedLogisticsCardCap;
    [JsonIgnore] public decimal PhalanxShareFraction => GetSnapshot().PhalanxShareFraction;
    [JsonIgnore] public int CommsJamRelayDraw => GetSnapshot().CommsJamRelayDraw;
    [JsonIgnore] public int CommsJamRelayBlock => GetSnapshot().CommsJamRelayBlock;

    [JsonIgnore] public int VictoryBonusGold => GetSnapshot().VictoryBonusGold;
    [JsonIgnore] public int VictoryBonusHeal => GetSnapshot().VictoryBonusHeal;
    [JsonIgnore] public int SurvivalVictoryBonusGold => GetSnapshot().SurvivalVictoryBonusGold;
    [JsonIgnore] public int SurvivalVictoryBonusHeal => GetSnapshot().SurvivalVictoryBonusHeal;
    [JsonIgnore] public decimal EarlyThreeTurnsPlayerAttackBonus => GetSnapshot().EarlyThreeTurnsPlayerAttackBonus;
    [JsonIgnore] public int PlayerCombatStartBonusBlock => GetSnapshot().PlayerCombatStartBonusBlock;
    [JsonIgnore] public int PlayerFirstTurnBonusDraw => GetSnapshot().PlayerFirstTurnBonusDraw;
    [JsonIgnore] public int PlayerFirstTurnBonusEnergy => GetSnapshot().PlayerFirstTurnBonusEnergy;
    [JsonIgnore] public int PlayerSecondTurnBonusDraw => GetSnapshot().PlayerSecondTurnBonusDraw;
    [JsonIgnore] public int PlayerSecondTurnBonusEnergy => GetSnapshot().PlayerSecondTurnBonusEnergy;
    [JsonIgnore] public int PlayerTurnStartBonusBlock => GetSnapshot().PlayerTurnStartBonusBlock;
    [JsonIgnore] public int ShuffleBonusDraw => GetSnapshot().ShuffleBonusDraw;
    [JsonIgnore] public int ShuffleBonusEnergy => GetSnapshot().ShuffleBonusEnergy;
    [JsonIgnore] public int EnemyBlockBrokenRewardBlock => GetSnapshot().EnemyBlockBrokenRewardBlock;
    [JsonIgnore] public int EnemyBlockBrokenRewardEnergy => GetSnapshot().EnemyBlockBrokenRewardEnergy;
    [JsonIgnore] public int FocusHuntTargetBonusEnergy => GetSnapshot().FocusHuntTargetBonusEnergy;
    [JsonIgnore] public int FocusHuntTargetBonusDraw => GetSnapshot().FocusHuntTargetBonusDraw;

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
        Normalize();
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
