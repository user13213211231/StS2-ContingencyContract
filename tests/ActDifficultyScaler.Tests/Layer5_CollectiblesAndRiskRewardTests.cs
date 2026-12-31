using System.Text.Json;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 5 層：階段 2 專屬驗證 — 24 件集成戰略收藏品、國王套裝聯動、
/// 52 個詞條「風險與收益並存」完整性、進度結轉與千次三選一隨機模擬。
/// </summary>
public sealed class Layer5_CollectiblesAndRiskRewardTests
{
    [Fact]
    public void AllCollectibles_HaveUniqueIdsValidTextAndExpectedCount()
    {
        Assert.Equal(52, CollectibleCatalog.All.Count);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        int kingPieces = 0;

        foreach (CollectibleDefinition col in CollectibleCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(col.Id));
            Assert.True(ids.Add(col.Id), $"重複的收藏品 ID：{col.Id}");
            Assert.False(string.IsNullOrWhiteSpace(col.Name));
            Assert.False(string.IsNullOrWhiteSpace(col.Lore));
            Assert.False(string.IsNullOrWhiteSpace(col.Description));
            Assert.True(CollectibleCatalog.TryGet(col.Id, out _));

            if (col.IsKingPiece)
            {
                kingPieces++;
            }

            // 檢驗數值安全邊界
            Assert.True(col.Effects.ShopPriceMultiplier > 0m && col.Effects.ShopPriceMultiplier <= 1m);
            Assert.True(col.Effects.GoldGainMultiplier >= 1m);
            Assert.True(col.Effects.HealMultiplier >= 1m);
            Assert.True(col.Effects.RestSiteHealMultiplier >= 1m);
        }

        Assert.Equal(5, kingPieces);
    }

    [Fact]
    public void AllCollectibles_HaveUniqueNativeRelicAndVanillaIconMappings()
    {
        var mappings = CollectibleRelicRegistry.AllMappings;
        Assert.Equal(CollectibleCatalog.All.Count, mappings.Count);

        var relicTypes = new HashSet<Type>();
        var vanillaIconTypes = new HashSet<Type>();

        string zhtJson = File.ReadAllText(Path.Combine(TestRuntimeSetup.ModProjectRoot, "localization", "zht.json"));

        foreach (var (collectibleId, relicType, vanillaIconType) in mappings)
        {
            Assert.True(CollectibleCatalog.TryGet(collectibleId, out _), $"遺物映射指向不存在的藏品 ID：{collectibleId}");
            Assert.True(typeof(CollectibleRelicBase).IsAssignableFrom(relicType), $"{relicType.Name} 必須繼承 CollectibleRelicBase");
            Assert.False(relicType.IsAbstract);
            Assert.True(relicTypes.Add(relicType), $"重複的遺物類別：{relicType.Name}");
            Assert.True(vanillaIconTypes.Add(vanillaIconType), $"重複借用官方遺物貼圖：{vanillaIconType.Name}");

            // 驗證三語系皆有註冊該遺物的 title / description / flavor
            string prefix = $"COLLECTIBLE_{collectibleId.ToUpperInvariant()}";
            Assert.Contains($"\"{prefix}.title\"", zhtJson);
            Assert.Contains($"\"{prefix}.description\"", zhtJson);
            Assert.Contains($"\"{prefix}.flavor\"", zhtJson);
        }
    }

    [Fact]
    public void AllCollectibles_HaveValidSquareArknightsPngIconsOnDisk()
    {
        string dir = Path.Combine(TestRuntimeSetup.ModProjectRoot, "assets", "collectibles");
        Assert.True(Directory.Exists(dir), $"找不到藏品圖示資料夾：{dir}");

        byte[] pngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        foreach (CollectibleDefinition col in CollectibleCatalog.All)
        {
            string file = Path.Combine(dir, $"{col.Id}.png");
            Assert.True(File.Exists(file), $"缺少藏品官方 PNG 圖示：{file}");

            byte[] bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length >= 4096, $"藏品 PNG 檔案異常過小：{file} ({bytes.Length} bytes)");
            Assert.Equal(pngMagic, bytes[..8]);

            // 解析 PNG IHDR 寬高（Big-Endian），確認已補齊為正方形避免遺物列變形
            int width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            int height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            Assert.True(width >= 128 && width == height, $"藏品 PNG 應為 >=128 正方形貼圖：{col.Id} 實測 {width}x{height}");
        }
    }

    [Fact]
    public void FireAndSteel_TargetsSingleCoreEnemyInsteadOfAllEnemies()
    {
        Assert.True(ContractCatalog.TryGet("apex_fire_and_steel_3", out ContractDefinition fireSteel));
        Assert.Equal(35, fireSteel.Effects.FireAndSteelSingleTargetPercent);
        Assert.DoesNotContain(fireSteel.Effects.EnemyStartPowers, p => p.PowerType == typeof(FireAndSteelPower));
    }

    [Fact]
    public void TradeoffContracts_KeepNegativePenaltyStrongerThanPositiveBenefit()
    {
        // 驗證「負面懲罰 ＞ 正面收益」設計準則
        foreach (string id in new[] { "player_atk_cut_1", "player_atk_cut_2", "player_atk_cut_3" })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition d));
            decimal atkLoss = 1m - d.Effects.PlayerAttackMultiplier;
            decimal blkGain = d.Effects.PlayerBlockMultiplier - 1m;
            Assert.True(atkLoss > blkGain, $"{id} 降攻幅度 ({atkLoss}) 應大於加盾收益 ({blkGain})");
        }

        foreach (string id in new[] { "player_block_cut_1", "player_block_cut_2", "player_block_cut_3" })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition d));
            decimal blkLoss = 1m - d.Effects.PlayerBlockMultiplier;
            decimal atkGain = d.Effects.PlayerAttackMultiplier - 1m;
            Assert.True(blkLoss > atkGain, $"{id} 降盾幅度 ({blkLoss}) 應大於加攻收益 ({atkGain})");
        }

        foreach (string id in new[] { "originium_erosion_1", "originium_erosion_2", "originium_erosion_3" })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition d));
            Assert.True(d.Effects.CombatMaxHpReductionFraction > d.Effects.EnemyCombatMaxHpReductionFraction);
            Assert.True(d.Effects.EnemyCombatMaxHpReductionFraction > 0m);
        }

        foreach (string id in new[] { "enemy_start_str_1", "enemy_start_str_2", "enemy_start_str_3" })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition d));
            int enemyStr = d.Effects.EnemyStartPowers.Sum(p => p.Amount);
            int playerStr = d.Effects.PlayerStartPowers.Sum(p => p.Amount);
            Assert.True(enemyStr > playerStr, $"{id} 敵方力量 ({enemyStr}) 應大於玩家力量 ({playerStr})");
        }
    }

    [Fact]
    public void TargetedContractReworks_v012_MatchExactSpecifications()
    {
        // 活性、刺激、物資管制、預算緊縮、荊棘裝甲：回歸純基礎詞條，無免費正面收益或戰勝回血
        foreach (string id in new[] { "enemy_hp_1", "enemy_atk_1", "shop_tax_1", "gold_cut_1", "enemy_thorns_1" })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition d));
            Assert.Null(d.BenefitSummary);
            Assert.Equal(0, d.Effects.VictoryBonusHeal);
            Assert.Equal(0, d.Effects.VictoryBonusGold);
        }

        // 營養工作餐：僅加血量上限（+1 / +2），不回血不給金
        Assert.True(ContractCatalog.TryGet("nutritious_ration_1", out ContractDefinition nut1));
        Assert.Equal(1, nut1.Effects.NutritiousVictoryMaxHp);
        Assert.Equal(0, nut1.Effects.NutritiousVictoryHeal);
        Assert.Equal(0, nut1.Effects.NutritiousVictoryGold);

        // 效率低下：不回能量，僅多抽 1 張
        Assert.True(ContractCatalog.TryGet("inefficiency_1", out ContractDefinition ineff));
        Assert.Equal(0, ineff.Effects.ShuffleBonusEnergy);
        Assert.Equal(1, ineff.Effects.ShuffleBonusDraw);

        // 交戰區：攻防雙加且數值提高
        Assert.True(ContractCatalog.TryGet("card_play_cap_3", out ContractDefinition cap3));
        Assert.Equal(1.35m, cap3.Effects.PlayerAttackMultiplier);
        Assert.Equal(1.35m, cap3.Effects.PlayerBlockMultiplier);

        // 戰略調度：觸發限制時回 1 能量抽 2 張
        Assert.True(ContractCatalog.TryGet("strategic_dispatch_1", out ContractDefinition sd1));
        Assert.Equal(1, sd1.Effects.StrategicDispatchTriggerEnergy);
        Assert.Equal(2, sd1.Effects.StrategicDispatchTriggerDraw);

        // 最後防線：開戰 8 層原版覆甲 (PlatingPower)
        Assert.True(ContractCatalog.TryGet("last_line_2", out ContractDefinition ll2));
        Assert.Contains(ll2.Effects.PlayerStartPowers, p => p.PowerType.Name == "PlatingPower" && p.Amount == 8);

        // 偏折力場：基礎 5 / 8 層，多人每多 1 名玩家額外 +2 / +3 層
        var stDf1 = new ContractRunState { SelectedTagIds = ["deflection_field_1"] };
        Assert.Equal(5, stDf1.GetEffectiveDeflectionFieldStacks(1));
        Assert.Equal(7, stDf1.GetEffectiveDeflectionFieldStacks(2));
        Assert.Equal(11, stDf1.GetEffectiveDeflectionFieldStacks(4));

        var stDf2 = new ContractRunState { SelectedTagIds = ["deflection_field_2"] };
        Assert.Equal(8, stDf2.GetEffectiveDeflectionFieldStacks(1));
        Assert.Equal(11, stDf2.GetEffectiveDeflectionFieldStacks(2));
        Assert.Equal(17, stDf2.GetEffectiveDeflectionFieldStacks(4));

        // 源石環境：沸騰改為開戰給予固定力量（+1 / +2 / +3），不再疊乘算攻擊百分比
        foreach (var (id, expectedStr) in new[] { ("enemy_enrage_1", 1), ("enemy_enrage_2", 2), ("enemy_enrage_3", 3) })
        {
            Assert.True(ContractCatalog.TryGet(id, out ContractDefinition enrage));
            Assert.Equal(0m, enrage.Effects.EarlyThreeTurnsPlayerAttackBonus);
            Assert.Contains(enrage.Effects.PlayerStartPowers, p => p.PowerType.Name == "StrengthPower" && p.Amount == expectedStr);
        }

        // v0.14.0 ~ v0.17.0 詞條家族總數與核心機制驗證（72 家族 / 139 階，含 4 銀凇 DLC 終極協議）
        Assert.Equal(72, ContractCatalog.Families.Count);
        Assert.Equal(139, ContractCatalog.All.Count);
        Assert.True(ContractCatalog.TryGet("apex_frostnova_3", out ContractDefinition frost));
        Assert.Equal(10, frost.Effects.FrostNovaSingleTargetBlock);
        Assert.DoesNotContain(frost.Effects.EnemyStartPowers, p => p.PowerType == typeof(FrostNovaPower));

        // 6 項終極協議強化驗證（自在、曼弗雷德、利刃、血騎士、深溟、霜星）
        Assert.True(ContractCatalog.TryGet("apex_zizai_3", out ContractDefinition zizai));
        Assert.Equal(20, zizai.Effects.ApexZizaiSingleTargetBlock);
        Assert.Equal(1, ApexZizaiPower.UnbrokenStrengthGain);
        Assert.Equal(15, ApexZizaiPower.AllyShieldPerPlayer);
        Assert.DoesNotContain(zizai.Effects.EnemyStartPowers, p => p.PowerType == typeof(ZizaiShieldPower));

        Assert.True(ContractCatalog.TryGet("apex_manfred_3", out ContractDefinition manfred));
        Assert.True(manfred.Effects.ManfredDodgeActive);
        Assert.DoesNotContain(manfred.Effects.EnemyStartPowers, p => p.PowerType == typeof(MilitaryTrainingPower));

        Assert.True(ContractCatalog.TryGet("apex_shredding_blade_3", out ContractDefinition blade));
        Assert.Equal(0.20m, blade.Effects.EnemyHpBonus);
        Assert.Equal(0.20m, blade.Effects.EnemyAttackBonus);
        Assert.Contains(blade.Effects.EnemyStartPowers, p => p.PowerType.Name == "StrengthPower" && p.Amount == 2);
        Assert.Contains(blade.Effects.EnemyStartPowers, p => p.PowerType == typeof(ShreddingBladePower) && p.Amount == 10);
        Assert.DoesNotContain(blade.Effects.EnemyStartPowers, p => p.PowerType == typeof(MultiHitOverloadPower));

        Assert.True(ContractCatalog.TryGet("apex_blood_knight_3", out ContractDefinition bloodKnight));
        Assert.Equal(3, bloodKnight.Effects.EnemyDeathAllyStrength);

        Assert.True(ContractCatalog.TryGet("apex_deep_sea_3", out ContractDefinition deepSea));
        Assert.Contains(deepSea.Effects.EnemyStartPowers, p => p.PowerType.Name == "ThornsPower" && p.Amount == 3);
        Assert.Equal(1, deepSea.Effects.EnemyUnblockedHitGainThorns);

        Assert.True(ContractCatalog.TryGet("battlefield_ghost_2", out ContractDefinition ghost));
        Assert.Equal(50, ghost.Effects.BattlefieldGhostPercent);
        Assert.True(ContractCatalog.TryGet("corrosive_gas_3", out ContractDefinition gas));
        Assert.Equal(0.75m, gas.Effects.PlayerAttackMultiplier);
        Assert.Equal(0.35m, gas.Effects.PlayerNonAttackDamageBonusFraction);
        Assert.True(ContractCatalog.TryGet("breach_penalty_2", out ContractDefinition breach));
        Assert.Equal(7, breach.Effects.BreachPenaltyEnemyBlockPerEnergy);
        Assert.Equal(1, breach.Effects.BreachPenaltyZeroEnergyBonusDraw);
        Assert.True(ContractCatalog.TryGet("targeted_erosion_2", out ContractDefinition erosion));
        Assert.Equal(9, erosion.Effects.TargetedErosionEnemyBlock);
        Assert.Equal(1, erosion.Effects.TargetedErosionPlayerEnergy);
    }

    [Fact]
    public void PlayerTacticalStatsSnapshot_ComputesCombinedMultipliersAndKingCrownScaling()
    {
        var cfg = new DifficultyRunConfig
        {
            HpBonusBp = 2000,
            AttackBonusBp = 1500,
            BlockBonusBp = 1000,
            AttackMaxMultiplierBp = 18000,
            AttackMaxSingleHitDamage = 45
        };
        var state = new ContractRunState
        {
            SelectedTagIds = ["enemy_enrage_2", "corrosive_gas_3", "deflection_field_2"],
            BonusCollectiblePicks = 6
        };
        ulong p1 = 999UL;
        state.TryRecordPlayerCollectible(p1, "crown_of_kings");
        state.TryRecordPlayerCollectible(p1, "king_new_lance");
        state.TryRecordPlayerCollectible(p1, "king_armor");
        state.TryRecordPlayerCollectible(p1, "coin_operated_toy");
        state.TryRecordPlayerCollectible(p1, "the_great_silence");
        state.TryRecordPlayerCollectible(p1, "radiant_lament");

        // 滿血 (80/80)：國王件不啟動，但沸騰 (+2力) 與投幣玩具 (450G -> +3力/+3敏) 正常啟動
        PlayerTacticalStatsSnapshot highHp = PlayerTacticalStatsSnapshot.Build(cfg, state, 1, 20, 80, 80, 450, p1, 4);
        Assert.False(highHp.IsLowHpActive);
        Assert.Equal(3, highHp.KingPieceCount);
        Assert.Equal(0, highHp.KingCrownCurrentStrengthDex);
        Assert.Equal(3, highHp.ToyCurrentStrengthDex);
        Assert.Equal(5, highHp.TotalStartStrength); // 沸騰 +2 + 投幣玩具 +3
        Assert.Equal(3, highHp.CombatStartDexterity);
        Assert.Equal(1.35m * 1.20m, highHp.TotalNonAttackDamageMultiplier); // 腐蝕氣體 +35% × 璀璨悲泣 +20%
        Assert.Equal(0.15m, highHp.EnemyStartMaxHpReduction); // 《大靜謐》
        Assert.Equal(17, highHp.DeflectionFieldTotalStacks); // 4 人偏折 II = 8 + 3*3 = 17

        // 壓血 (35/80 ≤50%)：3 件國王套全啟，諸王冠冕翻倍至 +6力/+6敏，總力量 = 2 + 3 + 6 = 11！
        PlayerTacticalStatsSnapshot lowHp = PlayerTacticalStatsSnapshot.Build(cfg, state, 1, 20, 35, 80, 450, p1, 4);
        Assert.True(lowHp.IsLowHpActive);
        Assert.Equal(6, lowHp.KingCrownCurrentStrengthDex);
        Assert.Equal(11, lowHp.TotalStartStrength);
        Assert.Equal(9, lowHp.CombatStartDexterity);
        Assert.Equal(1, lowHp.MaxEnergyDelta); // 王者威儀 +1 能量
    }

    [Fact]
    public void V015_SurvivorContractRework_VictoryHealNerfs_AndSixPrtsContracts()
    {
        // 1. 集成戰略藏品門檻改為每滿 4 點危機等級觸發一次
        Assert.Equal(4, CollectibleCatalog.RiskPerCollectible);

        // 2. 生還者合約改版：攻擊成長型藏品（普通 +1% / 菁英 +3% / Boss +5%，上限 35%，達上限每回合 +1 能量）
        Assert.True(CollectibleCatalog.TryGet("survivor_contract", out CollectibleDefinition survivor));
        Assert.Equal(CollectibleCategory.Offense, survivor.Category);
        Assert.Null(survivor.ImmediateReward);
        Assert.Equal(0, survivor.Effects.VictoryHeal);
        Assert.Equal(0, survivor.Effects.VictoryGold);
        Assert.True(survivor.Effects.HasSurvivorContractScaling);
        Assert.Equal(0.35m, survivor.Effects.SurvivorContractDamageCap);

        CollectibleAggregate survAgg = CollectibleCatalog.Aggregate(["survivor_contract"]);
        Assert.Equal(0.21m, survAgg.CalculateSurvivorAttackBonus(10, 2, 1)); // 10% + 6% + 5% = 21%
        Assert.False(survAgg.IsSurvivorContractCapped(10, 2, 1));
        Assert.Equal(0, survAgg.GetEffectiveMaxEnergyBonus(80, 80, 10, 2, 1));
        Assert.Equal(1.21m, survAgg.CalculateAttackMultiplier(2, 80, 80, 0, 0, false, false, 0, 10, 2, 1));

        // 達到並超過 35% 上限時嚴格封頂 35%，並永久啟動每回合 +1 能量上限
        Assert.Equal(0.35m, survAgg.CalculateSurvivorAttackBonus(15, 5, 2)); // 15+15+10=40% -> cap 35%
        Assert.True(survAgg.IsSurvivorContractCapped(15, 5, 2));
        Assert.Equal(1, survAgg.GetEffectiveMaxEnergyBonus(80, 80, 15, 5, 2));
        Assert.Equal(1.35m, survAgg.CalculateAttackMultiplier(2, 80, 80, 0, 0, false, false, 0, 15, 5, 2));

        // 數值總覽快照同步呈現生還者合約加成與 +1 能量
        var state = new ContractRunState
        {
            NormalCombatWins = 14,
            EliteCombatWins = 4,
            BossCombatWins = 2,
            BonusCollectiblePicks = 3
        };
        ulong pid = 777UL;
        state.TryRecordPlayerCollectible(pid, "survivor_contract");
        var snap = PlayerTacticalStatsSnapshot.Build(new DifficultyRunConfig(), state, 2, 35, 80, 80, 100, pid, 1);
        Assert.Equal(0.35m, snap.SurvivorContractCurrentBonus);
        Assert.True(snap.SurvivorContractEnergyActive);
        Assert.Equal(1, snap.MaxEnergyDelta);
        Assert.Equal(1.35m, snap.TotalAttackMultiplier);

        // 3. 戰勝回血削弱驗證（保留一次性收錄回血/上限，下修每戰勝回血）
        Assert.True(CollectibleCatalog.TryGet("healers_grace", out CollectibleDefinition healer));
        Assert.Equal(1.25m, healer.Effects.HealMultiplier);
        Assert.Equal(2, healer.Effects.VictoryHeal);

        Assert.True(CollectibleCatalog.TryGet("originium_iris", out CollectibleDefinition iris));
        Assert.Equal(0, iris.Effects.VictoryHeal);
        Assert.Equal(10, iris.ImmediateReward?.MaxHpBonus);
        Assert.Equal(1, iris.ImmediateReward?.ChooseUpgrades);
        Assert.Equal(0, iris.ImmediateReward?.RandomUpgrades);

        // 3b. 「刀舞」與「騎士戒律·新編」改版驗證
        Assert.True(CollectibleCatalog.TryGet("blade_dance", out CollectibleDefinition bladeDance));
        Assert.True(bladeDance.Effects.HasBladeDancePower);
        Assert.Equal(1, bladeDance.Effects.FirstTurnEnergyBonus);
        Assert.Equal(0, bladeDance.Effects.CombatStartStrength);

        Assert.True(CollectibleCatalog.TryGet("knight_precepts", out CollectibleDefinition knight));
        Assert.Equal(0, knight.Effects.UnspentEnergyToBlock);
        Assert.Equal(0.10m, knight.Effects.BlockBonusPer100Gold);
        Assert.Equal(0.60m, knight.Effects.BlockBonusPer100GoldCap);

        CollectibleAggregate kpAgg = CollectibleCatalog.Aggregate(["knight_precepts"]);
        Assert.Equal(0.00m, kpAgg.CalculateGoldBlockBonus(99));
        Assert.Equal(0.10m, kpAgg.CalculateGoldBlockBonus(100));
        Assert.Equal(0.30m, kpAgg.CalculateGoldBlockBonus(350));
        Assert.Equal(0.60m, kpAgg.CalculateGoldBlockBonus(600));
        Assert.Equal(0.60m, kpAgg.CalculateGoldBlockBonus(9999));
        Assert.Equal(1.30m, kpAgg.CalculateBlockMultiplier(0, 350));

        state.TryRecordPlayerCollectible(pid, "knight_precepts");
        state.TryRecordPlayerCollectible(pid, "blade_dance");
        var snap2 = PlayerTacticalStatsSnapshot.Build(new DifficultyRunConfig(), state, 2, 35, 80, 80, 450, pid, 1);
        Assert.Equal(0.40m, snap2.KnightPreceptsCurrentBonus);
        Assert.Equal(1.40m, snap2.TotalBlockMultiplier);
        Assert.True(snap2.Collectibles.HasBladeDancePower);

        Assert.True(ContractCatalog.TryGet("frontline_advance_1", out ContractDefinition fa1));
        Assert.True(ContractCatalog.TryGet("frontline_advance_2", out ContractDefinition fa2));
        Assert.Equal(2, fa1.Effects.VictoryBonusHeal);
        Assert.Equal(3, fa2.Effects.VictoryBonusHeal);

        Assert.True(ContractCatalog.TryGet("enemy_bloodthirst_1", out ContractDefinition bt1));
        Assert.True(ContractCatalog.TryGet("enemy_bloodthirst_2", out ContractDefinition bt2));
        Assert.Equal(2, bt1.Effects.VictoryBonusHeal);
        Assert.Equal(4, bt2.Effects.VictoryBonusHeal);

        Assert.True(ContractCatalog.TryGet("mp_death_frenzy_1", out ContractDefinition df1));
        Assert.True(ContractCatalog.TryGet("mp_death_frenzy_2", out ContractDefinition df2));
        Assert.Equal(2, df1.Effects.SurvivalVictoryBonusHeal);
        Assert.Equal(3, df2.Effects.SurvivalVictoryBonusHeal);

        // 4. 新增 6 組 PRTS 危機合約詞條與來源三級標註驗證
        Assert.True(ContractCatalog.TryGet("apex_patriot_3", out ContractDefinition patriot));
        Assert.Equal(100, patriot.Effects.PatriotMarchSingleTargetPercent);
        Assert.Equal(0.25m, patriot.Effects.EnemyHpBonus);

        Assert.True(ContractCatalog.TryGet("sarkaz_sentinel_2", out ContractDefinition sentinel2));
        Assert.Equal(4, sentinel2.Effects.SarkazSentinelStrength);

        Assert.True(ContractCatalog.TryGet("necrosis_impairment_2", out ContractDefinition necrosis2));
        Assert.Equal(10, necrosis2.Effects.NecrosisBurstDamage);
        Assert.Equal(2, necrosis2.Effects.NecrosisBurstWeak);

        Assert.True(ContractCatalog.TryGet("volatile_slug_2", out ContractDefinition slug2));
        Assert.Equal(10, slug2.Effects.VolatileSlugDeathDamage);
        Assert.Equal(28, slug2.Effects.VictoryBonusGold);

        Assert.True(ContractCatalog.TryGet("physical_ward_2", out ContractDefinition phys2));
        Assert.Equal(0.75m, phys2.Effects.EnemyAttackDamageTakenMultiplier);
        Assert.Equal(1.20m, phys2.Effects.EnemyNonAttackDamageTakenMultiplier);

        Assert.True(ContractCatalog.TryGet("arts_ward_2", out ContractDefinition arts2));
        Assert.Equal(0.65m, arts2.Effects.EnemyNonAttackDamageTakenMultiplier);
        Assert.Equal(1.16m, arts2.Effects.EnemyAttackDamageTakenMultiplier);

        int officialCount = ContractCatalog.Families.Count(f => f.OriginKind == ContractOriginKind.OfficialArknights);
        int inspiredCount = ContractCatalog.Families.Count(f => f.OriginKind == ContractOriginKind.ArknightsInspired);
        int originalCount = ContractCatalog.Families.Count(f => f.OriginKind == ContractOriginKind.SpireOriginal);
        Assert.True(officialCount > 0 && inspiredCount > 0 && originalCount > 0);
        Assert.Equal(ContractCatalog.Families.Count, officialCount + inspiredCount + originalCount);
        Assert.All(ContractCatalog.Families, f => Assert.False(string.IsNullOrWhiteSpace(f.OriginLabel)));
    }

    [Fact]
    public void CollectibleProgress_TracksPerPlayerIndependentlyAndCarriesOverOverflow()
    {
        var state = new ContractRunState();
        ulong p1 = 10001UL;
        ulong p2 = 10002UL;

        // 0 風險：雙方皆無待領藏品
        Assert.Equal(0, state.GetPendingCollectiblePicks(p1));
        Assert.Equal(0, state.GetNextCollectibleProgress());

        // 簽 Lv.1（+1）+ Lv.1（+1）= 風險 2 → 進度 2/4，尚未達標
        state.SelectedTagIds.Add("enemy_hp_1");
        state.SelectedTagIds.Add("enemy_atk_1");
        Assert.Equal(2, state.TotalRiskLevel);
        Assert.Equal(2, state.GetNextCollectibleProgress());
        Assert.Equal(0, state.GetPendingCollectiblePicks(p1));

        // 再簽一個 Lv.3 終極協議 → 風險 5（5/4 = 解鎖 1 次，溢出保留 1/4 進度）
        state.SelectedTagIds.Add("apex_fire_and_steel_3");
        Assert.Equal(5, state.TotalRiskLevel);
        Assert.Equal(1, state.GetNextCollectibleProgress());
        Assert.Equal(1, state.GetPendingCollectiblePicks(p1));
        Assert.Equal(1, state.GetPendingCollectiblePicks(p2));

        // 玩家 1 先領走「金酒之杯」，玩家 2 仍保留待領次數（各自獨立互不干擾）
        Assert.True(state.TryRecordPlayerCollectible(p1, "golden_chalice"));
        Assert.Equal(0, state.GetPendingCollectiblePicks(p1));
        Assert.Equal(1, state.GetPendingCollectiblePicks(p2));
        Assert.Single(state.GetPlayerCollectibleIds(p1));
        Assert.Empty(state.GetPlayerCollectibleIds(p2));

        // 玩家 2 領走「國王的新槍」
        Assert.True(state.TryRecordPlayerCollectible(p2, "king_new_lance"));
        Assert.Equal(0, state.GetPendingCollectiblePicks(p2));

        // JSON 往返序列化後，兩位玩家的獨立藏品與領取計數必須完全保留
        string json = JsonSerializer.Serialize(state);
        ContractRunState? restored = JsonSerializer.Deserialize<ContractRunState>(json);
        Assert.NotNull(restored);
        restored!.Normalize();
        Assert.Contains("golden_chalice", restored.GetPlayerCollectibleIds(p1));
        Assert.Contains("king_new_lance", restored.GetPlayerCollectibleIds(p2));
        Assert.Equal(0, restored.GetPendingCollectiblePicks(p1));
        Assert.Equal(0, restored.GetPendingCollectiblePicks(p2));
    }

    [Fact]
    public void KingSetBonus_RequiresLowHp50PercentToActivateAllPiecesAndSetBonus()
    {
        CollectibleAggregate allKing = CollectibleCatalog.Aggregate(["king_new_lance", "king_armor", "king_extension", "king_guard_ring"]);
        Assert.Equal(4, allKing.KingPieceCount);
        Assert.True(allKing.HasKingSetBonus);

        // 滿血 (80/80) 與 51% 血 (41/80)：全部國王效果與王者威儀套裝皆不可啟動！
        foreach (int highHp in new[] { 80, 41 })
        {
            Assert.Equal(0, allKing.GetEffectiveMaxEnergyBonus(highHp, 80));
            Assert.Equal(0, allKing.GetEffectiveCombatStartBlock(highHp, 80));
            Assert.Equal(0, allKing.GetEffectiveTurnStartBlock(highHp, 80));
            Assert.Equal(0, allKing.GetEffectiveFirstTurnDrawBonus(highHp, 80));

            decimal atkHighHp = allKing.CalculateAttackMultiplier(
                roundNumber: 1, currentHp: highHp, maxHp: 80, currentGold: 0,
                signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);
            Assert.Equal(1.00m, atkHighHp);
        }

        // 壓血至 ≤50% (40/80 或 25/80)：全套國王效果與王者威儀立刻全面啟動！
        foreach (int lowHp in new[] { 40, 25 })
        {
            Assert.Equal(2, allKing.GetEffectiveMaxEnergyBonus(lowHp, 80));
            Assert.Equal(20, allKing.GetEffectiveCombatStartBlock(lowHp, 80));
            Assert.Equal(6, allKing.GetEffectiveTurnStartBlock(lowHp, 80));
            Assert.Equal(2, allKing.GetEffectiveFirstTurnDrawBonus(lowHp, 80));

            decimal atkLowHp = allKing.CalculateAttackMultiplier(
                roundNumber: 1, currentHp: lowHp, maxHp: 80, currentGold: 0,
                signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);
            // 王者威儀 +10% + 國王的新槍首回合 +40% + 國王的延伸 +25% = +75% (1.75x)
            Assert.Equal(1.75m, atkLowHp);
        }
    }

    [Fact]
    public void GoldenChalice_ScalesWithGoldAndCapsSafelyAt60Percent()
    {
        CollectibleAggregate chalice = CollectibleCatalog.Aggregate(["golden_chalice"]);

        Assert.Equal(0.00m, chalice.CalculateGoldAttackBonus(99));
        Assert.Equal(0.10m, chalice.CalculateGoldAttackBonus(100));
        Assert.Equal(0.30m, chalice.CalculateGoldAttackBonus(350));
        Assert.Equal(0.60m, chalice.CalculateGoldAttackBonus(600));
        Assert.Equal(0.60m, chalice.CalculateGoldAttackBonus(999999)); // 嚴格封頂防刷錢溢位
    }

    [Fact]
    public void RollOffers_1000Trials_NeverDuplicatesOwnedOrWithinSameOffer()
    {
        var rng = new Random(20261229);

        for (int trial = 0; trial < 1000; trial++)
        {
            var owned = new List<string>();
            // 連續抽取直到抽空全部 52 件（含開啟銀凇 DLC）
            for (int step = 0; step < 55; step++)
            {
                List<string> offers = CollectibleCatalog.RollOffers(owned, rng, 3, samiDlcEnabled: true);
                if (owned.Count >= CollectibleCatalog.All.Count)
                {
                    Assert.Empty(offers);
                    break;
                }

                Assert.NotEmpty(offers);
                Assert.True(offers.Count <= 3);
                Assert.Equal(offers.Count, offers.Distinct(StringComparer.Ordinal).Count());
                foreach (string cid in offers)
                {
                    Assert.DoesNotContain(cid, owned);
                    Assert.True(CollectibleCatalog.TryGet(cid, out _));
                }

                owned.Add(offers[rng.Next(offers.Count)]);
            }

            Assert.Equal(CollectibleCatalog.All.Count, owned.Count);
        }
    }

    [Fact]
    public void AbyssMode_LocksConfigSuppressesNormalBenefitsRollsUnsignedApexAndBoostsScore()
    {
        // 1. 絕境模式設定正規化：強制清空支援合約、維持危機合約間隔 > 0、完整保留預設檔往返
        var cfg = new DifficultyRunConfig
        {
            AbyssModeEnabled = true,
            ContractIntervalFloors = 0,
            EnabledSupportIds = [SupportContractCatalog.PrepId, SupportContractCatalog.OrdnanceId]
        };
        cfg.Normalize();
        Assert.True(cfg.AbyssModeEnabled);
        Assert.Empty(cfg.EnabledSupportIds);
        Assert.False(cfg.HasAnySupportContract);
        Assert.Equal(DifficultyRunConfig.DefaultContractIntervalFloors, cfg.ContractIntervalFloors);

        var defaults = new DifficultyDefaults();
        defaults.CopyFrom(cfg);
        DifficultyRunConfig restored = defaults.ToRunConfig();
        Assert.True(restored.AbyssModeEnabled);
        Assert.Empty(restored.EnabledSupportIds);

        // 2. 絕境模式屏蔽全部一般詞條雙面刃正收益，但嚴格保留所有負面懲罰與藏品收益
        var state = new ContractRunState
        {
            AbyssModeActive = true,
            BonusCollectiblePicks = 1,
            SelectedTagIds =
            [
                "card_play_cap_3",       // 正常會送攻防 +35%，絕境應歸 1.0x
                "corrosive_gas_3",       // 正常降攻 25%＋非攻 +35%，絕境應只剩降攻 0.75x、非攻 0%
                "physical_ward_2",       // 正常敵減攻傷 25%＋非攻 +20%，絕境應只剩敵減攻傷 0.75x、非攻 1.0x
                "arts_ward_2",           // 正常敵減非攻 35%＋攻傷 +16%，絕境應只剩敵減非攻 0.65x、攻傷 1.0x
                "originium_erosion_3",   // 正常我方 -30% 血、敵方 -15% 血，絕境應只剩我方 -30% 血、敵方 0%
                "enemy_enrage_3",        // 正常開戰玩家 +3 力，絕境應為空
                "frontline_advance_2",   // 正常戰勝回血，絕境應為 0
                "nutritious_ration_2",   // 正常戰勝加血上限，絕境應為 0
                "volatile_slug_2",       // 正常戰勝 +28 金，絕境應為 0
                "enemy_regen_block_2",   // 正常破甲回盾回能，絕境應為 0
                "strategic_dispatch_2",  // 正常觸發回能抽牌，絕境應為 0
                "apex_fire_and_steel_3", // 已簽終極協議 #1
                "apex_zizai_3"           // 已簽終極協議 #2（達一般上限 2）
            ]
        };
        state.Normalize();

        Assert.Equal(0.75m, state.PlayerAttackMultiplier);         // 僅保留腐蝕氣體 -25%，屏蔽交戰區 +35%
        Assert.Equal(1.00m, state.PlayerBlockMultiplier);          // 屏蔽交戰區 +35%
        Assert.Equal(0m, state.PlayerNonAttackDamageBonusFraction); // 屏蔽腐蝕氣體 +35% 非攻
        Assert.Equal(0.75m, state.EnemyAttackDamageTakenMultiplier);    // 保留物理防護 0.75x，屏蔽法術防護 1.16x
        Assert.Equal(0.65m, state.EnemyNonAttackDamageTakenMultiplier); // 保留法術防護 0.65x，屏蔽物理防護 1.20x
        Assert.Equal(0.30m, state.CombatMaxHpReductionFraction);   // 保留我方侵蝕 -30%
        Assert.Equal(0m, state.EnemyCombatMaxHpReductionFraction); // 屏蔽敵方侵蝕 -15%
        // 屏蔽沸騰開戰力量（正面 Buff），但必須保留交戰區的負面限制 TempoShacklePower！
        Assert.DoesNotContain(state.GetPlayerStartPowers(), p => p.PowerType.Name == "StrengthPower");
        Assert.Contains(state.GetPlayerStartPowers(), p => p.PowerType == typeof(TempoShacklePower));
        Assert.Equal(0, state.VictoryBonusHeal);
        Assert.Equal(0, state.VictoryBonusGold);
        Assert.Equal(0, state.NutritiousVictoryMaxHp);
        Assert.Equal(0, state.EnemyBlockBrokenRewardBlock);
        Assert.Equal(0, state.EnemyBlockBrokenRewardEnergy);
        Assert.Equal(0, state.StrategicDispatchTriggerEnergy);
        Assert.Equal(0, state.StrategicDispatchTriggerDraw);

        // 額外戰前藏品三選一正常計入總解鎖次數
        Assert.Equal((state.TotalRiskLevel / CollectibleCatalog.RiskPerCollectible) + 1, state.GetTotalUnlockedCollectiblePicks());

        // 3. 關底終極協議轉盤：即使已簽滿 2 個終極協議，仍可突破上限抽出第 3 個未簽終極協議！
        Assert.Equal(2, state.SignedApexCount);
        var rng = new Random(20261230);
        var (chosenApex, candidates) = AbyssProtocolEngine.RollUnsignedApexProtocol(state.SelectedTagIds, rng);
        Assert.NotNull(chosenApex);
        Assert.Equal(ContractCategory.Apex, chosenApex!.Category);
        Assert.DoesNotContain(chosenApex.Id, state.SelectedTagIds);
        Assert.Equal(10, candidates.Count); // 12 - 2 = 10 個候選

        Assert.True(ContractCatalog.TryGetFamily(chosenApex.FamilyId, out ContractFamily winFam));
        List<ContractFamily> strip = AbyssProtocolEngine.BuildRouletteStrip(candidates, winFam, rng, totalSlots: 40, winningIndex: 33);
        Assert.Equal(40, strip.Count);
        Assert.Equal(winFam.FamilyId, strip[33].FamilyId);
        for (int i = 1; i < strip.Count; i++)
        {
            Assert.NotEqual(strip[i - 1].FamilyId, strip[i].FamilyId);
        }

        // 4. 絕境協議強制基礎三維至少 +20%，且最終結算分數享受 ×1.30 加成
        Assert.True(cfg.HpBonusBp >= DifficultyRunConfig.AbyssMinBonusBp);
        Assert.True(cfg.AttackBonusBp >= DifficultyRunConfig.AbyssMinBonusBp);
        Assert.True(cfg.BlockBonusBp >= DifficultyRunConfig.AbyssMinBonusBp);

        var normalCfg = new DifficultyRunConfig
        {
            AbyssModeEnabled = false,
            HpBonusBp = cfg.HpBonusBp,
            AttackBonusBp = cfg.AttackBonusBp,
            BlockBonusBp = cfg.BlockBonusBp
        };
        var normalState = new ContractRunState { SelectedTagIds = [.. state.SelectedTagIds], AbyssModeActive = false };
        ContractScoreBreakdown normalScore = ContractScoring.Calculate(normalCfg, normalState, 51, isVictory: true);
        ContractScoreBreakdown abyssScore = ContractScoring.Calculate(cfg, state, 51, isVictory: true);
        Assert.Equal(1.0m, normalScore.AbyssBonusMultiplier);
        Assert.Equal(ContractScoring.AbyssVictoryScoreMultiplier, abyssScore.AbyssBonusMultiplier);
        int expectedAbyssScore = (int)DifficultyMath.RoundAwayFromZero(normalScore.FinalScore * ContractScoring.AbyssVictoryScoreMultiplier);
        Assert.InRange(abyssScore.FinalScore, expectedAbyssScore - 1, expectedAbyssScore + 1);

        // 5. 驗證「尖滅測試：動力裝甲過載」調整為 20% 高壓鎖定＋裝甲過載（絕境模式下亦持續生效）與連擊過載 70% 係數
        Assert.True(ContractCatalog.TryGet("apex_mecha_overload_3", out ContractDefinition mecha));
        Assert.Equal(20, mecha.Effects.MechaLockdownPercent);
        Assert.Empty(mecha.Effects.PlayerStartPowers);
        var mechaAbyssState = new ContractRunState { AbyssModeActive = true, SelectedTagIds = ["apex_mecha_overload_3"] };
        Assert.Equal(20, mechaAbyssState.MechaLockdownPercent);
        Assert.Equal(0.70m, MultiHitOverloadTracker.MultiHitDamageMultiplier);
    }

    [Fact]
    public void V016_SixApexReworks_AbyssFloor_RecalibratedScoringAndExGrade()
    {
        // 1. 深溟：硬殼與利齒 — 加入強化神經損傷爆條（14 貫穿傷 / 2 虛弱 / 2 脆弱）
        Assert.True(ContractCatalog.TryGet("apex_deep_sea_3", out ContractDefinition deepSea));
        Assert.Equal(14, deepSea.Effects.NervousImpairmentBurstDamage);
        Assert.Equal(2, deepSea.Effects.NervousImpairmentBurstWeak);
        Assert.Equal(2, deepSea.Effects.NervousImpairmentBurstFrail);
        var deepSeaState = new ContractRunState { SelectedTagIds = ["apex_deep_sea_3", "nervous_impairment_1"] };
        Assert.Equal(14, deepSeaState.NervousImpairmentBurstDamage); // Max 合併避免異常疊爆
        Assert.Equal(2, deepSeaState.NervousImpairmentBurstWeak);
        Assert.Equal(2, deepSeaState.NervousImpairmentBurstFrail);

        // 2. 尖滅測試：動力裝甲過載 — 下調為全卡組 20%
        Assert.True(ContractCatalog.TryGet("apex_mecha_overload_3", out ContractDefinition mecha));
        Assert.Equal(20, mecha.Effects.MechaLockdownPercent);

        // 3. 霜星：永凍寒潮 — 冰甲改為前一回合玩家總傷 20%（保底 10 × 玩家人數）
        Assert.Equal(20, FrostNovaPower.CalculateIceBlock(10, playerCount: 2, prevTurnDamage: 50));   // 50×20%=10 < 保底 20
        Assert.Equal(40, FrostNovaPower.CalculateIceBlock(10, playerCount: 2, prevTurnDamage: 200));  // 200×20%=40 > 保底 20
        Assert.Equal(80, FrostNovaPower.CalculateIceBlock(10, playerCount: 4, prevTurnDamage: 400));  // 400×20%=80 > 保底 40

        // 4. 薩卡茲騎士：個人訓練 — 敵方護甲 +35% 且隊友陣亡 +3 力量
        Assert.True(ContractCatalog.TryGet("apex_sarkaz_knights_3", out ContractDefinition knight));
        Assert.Equal(0.35m, knight.Effects.EnemyBlockBonus);
        Assert.Equal(3, knight.Effects.EnemyDeathAllyStrength);
        var knightState = new ContractRunState { SelectedTagIds = ["apex_sarkaz_knights_3"] };
        Assert.Equal(0.35m, knightState.ExtraEnemyBlockBonusFraction);

        // 5. 自在：破桎而出 — 20×人數持久護甲、+1 力量、15×人數隊友護甲
        Assert.True(ContractCatalog.TryGet("apex_zizai_3", out ContractDefinition zizai));
        Assert.Equal(20, zizai.Effects.ApexZizaiSingleTargetBlock);
        Assert.Equal(1, ApexZizaiPower.UnbrokenStrengthGain);
        Assert.Equal(15, ApexZizaiPower.AllyShieldPerPlayer);

        // 6. 愛國者：行軍姿態 — 100% 起跳、多人階梯降盾、每回合回升至 50%、<30% 回 20% 血進毀滅（受擊 +20%、群體 +4 力、自傷 +30%）
        Assert.True(ContractCatalog.TryGet("apex_patriot_3", out ContractDefinition patriot));
        Assert.Equal(100, patriot.Effects.PatriotMarchSingleTargetPercent);
        Assert.Equal(15, PatriotMarchPower.GetHitReductionStep(1));
        Assert.Equal(12, PatriotMarchPower.GetHitReductionStep(2));
        Assert.Equal(10, PatriotMarchPower.GetHitReductionStep(3));
        Assert.Equal(8, PatriotMarchPower.GetHitReductionStep(4));
        Assert.Equal(50, PatriotMarchPower.GetNextTurnReduction(20)); // 低於 50% 回升至 50%
        Assert.Equal(70, PatriotMarchPower.GetNextTurnReduction(70)); // 高於 50% 維持原值
        Assert.Equal(30, PatriotMarchPower.RuinHpThresholdPercent);
        Assert.Equal(0.20m, PatriotMarchPower.RuinHealFraction);
        Assert.Equal(1.20m, PatriotMarchPower.RuinDamageTakenMultiplier);
        Assert.Equal(1.30m, PatriotMarchPower.RuinAttackMultiplier);
        Assert.Equal(4, PatriotMarchPower.RuinTeamStrengthGain);

        // 7. 絕境協議最低基礎增幅下限（不能設成 0% 全原版 100%）
        var abyssZero = new DifficultyRunConfig { AbyssModeEnabled = true, HpBonusBp = 0, AttackBonusBp = 1000, BlockBonusBp = 3500 };
        abyssZero.Normalize();
        Assert.Equal(2000, abyssZero.HpBonusBp);
        Assert.Equal(2000, abyssZero.AttackBonusBp);
        Assert.Equal(3500, abyssZero.BlockBonusBp);

        // 8. 評分系統重校與 EX 頂階驗證：普通 Risk 7 通關不應直接拿 SSS！
        var stdCfg = new DifficultyRunConfig { HpBonusBp = 1500, AttackBonusBp = 1000, BlockBonusBp = 1000 };
        var midState = new ContractRunState { SelectedTagIds = ["enemy_hp_2", "enemy_atk_2", "shop_tax_2", "enemy_thorns_1"] }; // Risk 7
        ContractScoreBreakdown midScore = ContractScoring.Calculate(stdCfg, midState, totalFloors: 50, isVictory: true);
        Assert.True(midScore.Grade is "A" or "S", $"Expected Risk 7 normal win to be A or S, got {midScore.Grade} ({midScore.FinalScore})");
        Assert.NotEqual("SSS", midScore.Grade);

        Assert.Equal("EX", ContractScoring.EvaluateGrade(25000));
        Assert.Equal("SSS", ContractScoring.EvaluateGrade(18000));
        Assert.Equal("SS", ContractScoring.EvaluateGrade(12000));
        Assert.Equal("S", ContractScoring.EvaluateGrade(7500));
        var (nextGrade, rem, threshold, prog) = ContractScoring.GetNextGradeInfo(10000);
        Assert.Equal("SS", nextGrade);
        Assert.Equal(2000, rem);
        Assert.Equal(12000, threshold);
        Assert.InRange(prog, 0.5f, 0.6f);

        // 9. HUD 三段式偏好序列化防呆
        var defs = new DifficultyDefaults { HudDockRight = false, HudExpandStage = 99 };
        defs.Normalize();
        Assert.False(defs.HudDockRight);
        Assert.Equal(2, defs.HudExpandStage);
    }

    [Fact]
    public void V016_BladeDanceRework_FiveNewMultiplayerContracts_AndEightNewCollectibles()
    {
        // 1. 「刀舞」重製：每連續 3 攻擊牌 +1 永久力量與 +10% 傷害（上限 50%），且第 1 回合 +1 能量
        Assert.Equal(10, BladeDancePower.DamageBonusPerTriggerPercent);
        Assert.Equal(50, BladeDancePower.MaxDamageBonusPercent);
        Assert.True(CollectibleCatalog.TryGet("blade_dance", out CollectibleDefinition bd));
        Assert.True(bd.Effects.HasBladeDancePower);
        Assert.Equal(1, bd.Effects.FirstTurnEnergyBonus);

        // 2. 5 個全新多人專屬詞條（多人分類共 8 個家族 / 16 階）
        var mpFamilies = ContractCatalog.Families.Where(f => f.Category == ContractCategory.Multiplayer).ToList();
        Assert.Equal(8, mpFamilies.Count);
        Assert.All(mpFamilies, f => Assert.True(f.MultiplayerOnly));

        string[] newMpIds =
        [
            "mp_fire_rotation_1", "mp_fire_rotation_2",
            "mp_squad_breach_1", "mp_squad_breach_2",
            "mp_shared_logistics_1", "mp_shared_logistics_2",
            "mp_phalanx_link_1", "mp_phalanx_link_2",
            "mp_comms_jam_1", "mp_comms_jam_2"
        ];
        foreach (string id in newMpIds)
        {
            Assert.True(ContractCatalog.TryGet(id, out _), $"Missing new MP contract: {id}");
        }

        var mpState = new ContractRunState
        {
            SelectedTagIds = ["mp_fire_rotation_2", "mp_squad_breach_2", "mp_shared_logistics_2", "mp_phalanx_link_1", "mp_comms_jam_2"]
        };
        Assert.Equal(0.35m, mpState.FireRotationPrimaryBonus);
        Assert.Equal(0.45m, mpState.FireRotationSupportPenalty);
        Assert.Equal(1, mpState.SquadBreachEnemyStrength);
        Assert.Equal(1, mpState.SquadBreachDazedCount);
        Assert.Equal(1, mpState.SquadZeroBreachBonusEnergy);
        Assert.Equal(5, mpState.SharedLogisticsCardCap);
        Assert.Equal(0.30m, mpState.PhalanxShareFraction);
        Assert.Equal(1, mpState.CommsJamRelayDraw);
        Assert.Equal(6, mpState.CommsJamRelayBlock);

        // 絕境模式下多人雙面刃正面收益應被屏蔽
        mpState.AbyssModeActive = true;
        Assert.Equal(0, mpState.SquadZeroBreachBonusEnergy);
        Assert.Equal(0m, mpState.PhalanxShareFraction);
        Assert.Equal(0, mpState.CommsJamRelayDraw);
        Assert.Equal(0, mpState.CommsJamRelayBlock);

        // 3. 8 件新藏品聚合與邊界驗證
        string[] newCols =
        [
            "avenger_emblem", "arts_killer", "broken_wand_weaver", "joy_of_pain",
            "pure_gold_expedition", "radiant_kazimierz", "embrace_of_laterano", "demon_slayer_banner"
        ];
        CollectibleAggregate agg = CollectibleCatalog.Aggregate(newCols);
        Assert.Equal(8, agg.OwnedCount);
        Assert.Equal(1, agg.AvengerHitGainStrength);
        Assert.Equal(0.20m, agg.LowHpAttackBonusFraction);
        Assert.Equal(0.35m, agg.NonAttackDamageBonusFraction);
        Assert.Equal(6, agg.SecondSkillAoeDamage);
        Assert.Equal(8, agg.Every3SkillsBlock);
        Assert.Equal(1, agg.Every3SkillsDraw);
        Assert.Equal(3, agg.ExhaustGrantBlock);
        Assert.Equal(4, agg.ExhaustRandomDamage);
        Assert.Equal(24, agg.GetEffectiveCombatStartBlock(80, 80, currentGold: 900)); // 上限 24
        Assert.Equal(12, agg.GetEffectiveCombatStartBlock(80, 80, currentGold: 350)); // 3×4=12
        Assert.Equal(0.40m, agg.UnconditionalFirstTurnAttackBonusFraction);
        Assert.Equal(2, agg.UnconditionalFirstTurnDrawBonus);
        Assert.Equal(1, agg.FirstTwoPowersArtifact);
        Assert.Equal(8, agg.FirstTwoPowersBlock);
        Assert.Equal(0.25m, agg.EliteBossDamageBonusFraction);
        Assert.Equal(1, agg.EliteBossFirstTurnEnergy);
        Assert.Equal(0.10m, agg.EliteBossVictoryHealFraction);
    }

    [Fact]
    public void V017_SamiIs4Dlc_CollapseParadigms_FoldartalSynergy_AlterVariants_AndAssets()
    {
        // 1. 驗證全部官方 IS#4 貼圖已下載存在且為有效 PNG
        string assetsDir = Path.Combine(TestRuntimeSetup.ModProjectRoot, "assets");
        foreach (SamiParadigmDefinition p in SamiDlcCatalog.Paradigms)
        {
            string full = Path.Combine(assetsDir, p.ChaosIconFile.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"缺少坍縮範式官方圖示：{full}");
        }
        foreach (SamiFoldartalDefinition f in SamiDlcCatalog.Foldartals)
        {
            string full = Path.Combine(assetsDir, f.IconFile.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"缺少密文板官方圖示：{full}");
        }

        // 2. DLC 隔離驗證：關閉銀凇 DLC 時絕不抽出 4 大薩米終極協議與 8 件薩米藏品
        var rng = new Random(20261231);
        for (int i = 0; i < 120; i++)
        {
            var offersOff = ContractCatalog.RollOfferFamilyIds([], rng, isMultiplayer: true, count: 3, samiDlcEnabled: false);
            Assert.All(offersOff, fid => Assert.False(SamiDlcCatalog.IsSamiDlcContractFamily(fid)));

            var colOff = CollectibleCatalog.RollOffers([], rng, count: 3, samiDlcEnabled: false);
            Assert.All(colOff, cid =>
            {
                Assert.True(CollectibleCatalog.TryGet(cid, out CollectibleDefinition d));
                Assert.False(d.SamiDlcOnly);
            });
        }

        // 3. 坍縮值循環：開局初始化、戰鬥損血累積、自動抽取／深化至上限（4 種 × Lv.2 = 8 階）與趨同性生命連動
        var state = new ContractRunState();
        SamiCollapseEngine.InitializeForNewRun(state.Sami);
        Assert.True(state.Sami.Enabled);
        Assert.Contains("totem_a_l1", state.Sami.OwnedFoldartals);
        Assert.Contains("totem_b_e1", state.Sami.OwnedFoldartals);

        // 單人每承受 5 次破甲損血推 1 點坍縮值
        for (int hit = 1; hit <= 15; hit++)
        {
            SamiCollapseEngine.RecordPlayerUnblockedHit(state.Sami, playerCount: 1, seed: hit * 101);
        }
        Assert.Equal(3, state.Sami.CollapseValue);
        Assert.Equal(1, state.Sami.CollapseLevel);
        Assert.Equal(1, SamiCollapseEngine.GetTotalParadigmLevels(state.Sami));

        // 推滿 24 點（8 級）：最多同時 4 種、全部深化至 Lv.2
        SamiCollapseEngine.AdjustCollapse(state.Sami, +21, seed: 777);
        Assert.Equal(24, state.Sami.CollapseValue);
        Assert.Equal(8, state.Sami.CollapseLevel);
        Assert.Equal(4, state.Sami.ActiveParadigms.Count);
        Assert.Equal(8, SamiCollapseEngine.GetTotalParadigmLevels(state.Sami));

        // 4. 密文板「到來 ＋ 巡視」必觸發柯瓦狄協語：降坍縮值 -5、清國度並自動消退範式！
        state.Sami.DominionMapCoords.AddRange(["0,1", "1,2", "2,3", "3,4", "4,5"]);
        SamiFoldartalDeclareResult decl = SamiCollapseEngine.DeclareFoldartal(state.Sami, "totem_a_l1", "totem_b_e1", seed: 999);
        Assert.True(decl.Success);
        Assert.True(decl.TriggeredSynergy);
        Assert.Equal(-5, decl.CollapseDelta);
        Assert.Equal(19, state.Sami.CollapseValue);
        Assert.Equal(6, state.Sami.CollapseLevel);
        Assert.Equal(6, SamiCollapseEngine.GetTotalParadigmLevels(state.Sami));
        Assert.Single(state.Sami.DominionMapCoords);

        // 趨同性消耗扣血上限隨坍縮值上升與下降正確加減（每 3 點扣 4 / 7）
        state.Sami.ActiveParadigms[SamiDlcCatalog.ParadigmConvergence] = 2;
        int lossAt19 = SamiCollapseEngine.CalculateDesiredConvergenceMaxHpLoss(state.Sami);
        Assert.Equal((19 / 3) * 7, lossAt19);
        SamiCollapseEngine.AdjustCollapse(state.Sami, -19, seed: 555);
        Assert.Equal(0, SamiCollapseEngine.CalculateDesiredConvergenceMaxHpLoss(state.Sami));

        // 4b. 坍縮增速驗證：5N 破甲、無每 5 層自然推進、進入新幕必 +3
        Assert.Equal(5, SamiCollapseEngine.GetDamageHitsPerCollapse(1));
        Assert.Equal(10, SamiCollapseEngine.GetDamageHitsPerCollapse(2));
        Assert.Equal(15, SamiCollapseEngine.GetDamageHitsPerCollapse(3));
        Assert.Equal(20, SamiCollapseEngine.GetDamageHitsPerCollapse(4));
        var paceSami = new SamiRunState();
        SamiCollapseEngine.InitializeForNewRun(paceSami);
        Assert.Null(SamiCollapseEngine.ProcessFloorProgression(paceSami, totalFloor: 5, actIndex: 0, seed: 11));
        Assert.Null(SamiCollapseEngine.ProcessFloorProgression(paceSami, totalFloor: 15, actIndex: 0, seed: 12));
        Assert.Equal(0, paceSami.CollapseValue);
        var act2Tr = SamiCollapseEngine.ProcessFloorProgression(paceSami, totalFloor: 18, actIndex: 1, seed: 13);
        Assert.NotNull(act2Tr);
        Assert.Equal(3, paceSami.CollapseValue);
        Assert.Equal(1, paceSami.CollapseLevel);

        // 4c. 全數 8 項坍縮範式已移除正面增益
        Assert.All(SamiDlcCatalog.Paradigms, p => Assert.True(string.IsNullOrEmpty(p.BenefitSummary)));

        // 4d. DLC 結局獨立分類（ContractCategory.DlcEnding）且每局嚴格唯一互斥
        foreach (string endId in new[] { SamiDlcCatalog.ApexSamiWillId, SamiDlcCatalog.ApexSamiEntropyId, SamiDlcCatalog.ApexSamiGardenerId, SamiDlcCatalog.ApexSamiSandsId })
        {
            Assert.True(ContractCatalog.TryGetFamily(endId, out ContractFamily fam));
            Assert.Equal(ContractCategory.DlcEnding, fam.Category);
        }
        for (int i = 0; i < 80; i++)
        {
            var offersWithEnding = ContractCatalog.RollOfferFamilyIds(["apex_sami_will_3"], rng, isMultiplayer: true, count: 3, samiDlcEnabled: true);
            Assert.All(offersWithEnding, fid => Assert.False(SamiDlcCatalog.IsSamiDlcContractFamily(fid)));

            (ContractDefinition? abyssPick, List<ContractFamily> abyssCands) =
                AbyssProtocolEngine.RollUnsignedApexProtocol(["apex_sami_will_3"], rng, samiDlcEnabled: true);
            Assert.All(abyssCands, f => Assert.NotEqual(ContractCategory.DlcEnding, f.Category));
            if (abyssPick != null) Assert.NotEqual(ContractCategory.DlcEnding, abyssPick.Category);
        }

        // 5. 異格蛻變（含 4 大薩米 Boss）：簽署異格後風險 +1、分數 ×1.6 並自動疊加額外效果！
        Assert.Equal(10, SamiDlcCatalog.AlterVariants.Count);
        foreach (string bossId in new[] { SamiDlcCatalog.ApexSamiWillId, SamiDlcCatalog.ApexSamiEntropyId, SamiDlcCatalog.ApexSamiGardenerId, SamiDlcCatalog.ApexSamiSandsId })
        {
            Assert.True(SamiDlcCatalog.TryGetAlterVariant(bossId, out _), $"缺少 Boss 異格定義：{bossId}");
        }

        var alterState = new ContractRunState
        {
            SelectedTagIds = ["apex_sami_will_3"]
        };
        int normalRisk = alterState.TotalRiskLevel;
        int normalScore = alterState.BaseContractScore;
        decimal normalHp = alterState.ExtraEnemyHpBonusFraction;

        alterState.Sami.SignedAlterFamilyIds.Add(SamiDlcCatalog.ApexSamiWillId);
        Assert.Equal(normalRisk + 1, alterState.TotalRiskLevel);
        Assert.Equal((int)DifficultyMath.RoundAwayFromZero(normalScore * 1.60m), alterState.BaseContractScore);
        Assert.Equal(normalHp + 0.15m, alterState.ExtraEnemyHpBonusFraction);

        // 6. 8 件薩米藏品聚合檢驗
        string[] samiCols =
        [
            "sami_night_gaze", "sami_deadwood_echo", "sami_living_wood", "sami_hand_of_rupture",
            "sami_hand_of_return", "sami_paradigm_neutralizer", "sami_ursus_blade", "sami_anma_love"
        ];
        CollectibleAggregate sAgg = CollectibleCatalog.Aggregate(samiCols);
        Assert.Equal(8, sAgg.OwnedCount);
        Assert.Equal(2, sAgg.TurnStartSelfHpLoss);
        Assert.Equal(1, sAgg.EveryTurnExtraDraw);
        Assert.Equal(4, sAgg.TurnEndHeal);
        Assert.Equal(0.25m, sAgg.CombatStartMaxHpBlockFraction);
        Assert.Equal(0.30m, sAgg.LowHpTargetBonusDamageFraction);
        Assert.Equal(0.15m, sAgg.ExecuteNonBossHpFraction);
        Assert.Equal(0.35m, sAgg.CheatDeathHealFraction);
        Assert.Equal(0.08m, sAgg.SamiBonusPerParadigmFraction);
        Assert.True(sAgg.SamiDominionPenaltyHalved);
        Assert.Equal(1, sAgg.SamiStrengthPerParadigm);
        Assert.Equal(8, sAgg.SamiVictoryGoldPerParadigm);
        Assert.True(sAgg.HasAnmaWonder);

        // 7. 次數盾與受擊門檻依玩家人數動態縮放驗證
        Assert.Equal(5, SamiCollapseEngine.GetGardenerBarrierStacks(1, isAlter: false));
        Assert.Equal(14, SamiCollapseEngine.GetGardenerBarrierStacks(4, isAlter: false));
        Assert.Equal(7, SamiCollapseEngine.GetGardenerBarrierStacks(1, isAlter: true));
        Assert.Equal(19, SamiCollapseEngine.GetGardenerBarrierStacks(4, isAlter: true));
        Assert.Equal(4, SamiCollapseEngine.GetNonlinearHitThreshold(1));
        Assert.Equal(10, SamiCollapseEngine.GetNonlinearHitThreshold(4));
        Assert.Equal(4, SamiCollapseEngine.GetEntropyAlterHitThreshold(1));
        Assert.Equal(10, SamiCollapseEngine.GetEntropyAlterHitThreshold(4));

        var dfAlterState = new ContractRunState { SelectedTagIds = ["deflection_field_1"] };
        dfAlterState.Sami.SignedAlterFamilyIds.Add("deflection_field");
        Assert.Equal(8, dfAlterState.GetEffectiveDeflectionFieldStacks(1));  // 5 + 3
        Assert.Equal(20, dfAlterState.GetEffectiveDeflectionFieldStacks(4)); // (5+6) + (3+6)

        // 8. 地圖路徑直接烙印密文板與節點消費驗證
        var mapSami = new SamiRunState();
        SamiCollapseEngine.InitializeForNewRun(mapSami);
        mapSami.DominionMapCoords.Add("2,5");
        var mapRes = SamiCollapseEngine.DeclareFoldartalOnMap(
            mapSami, map: null, layoutId: "totem_a_l1", effectId: "totem_b_e1",
            pickedCoord: new MegaCrit.Sts2.Core.Map.MapCoord { col = 2, row = 5 }, currentRow: 1, seed: 123);
        Assert.True(mapRes.Success);
        Assert.True(mapRes.TriggeredSynergy);
        Assert.Equal(1, mapRes.ClearedDominionNodes);
        Assert.DoesNotContain("2,5", mapSami.DominionMapCoords);
        List<string> consumed = SamiCollapseEngine.ConsumeDeclaredNodeEffects(mapSami, new MegaCrit.Sts2.Core.Map.MapCoord { col = 2, row = 5 });
        Assert.Single(consumed);
        Assert.Equal("totem_b_e1_syn", consumed[0]);
        Assert.Empty(SamiCollapseEngine.ConsumeDeclaredNodeEffects(mapSami, new MegaCrit.Sts2.Core.Map.MapCoord { col = 2, row = 5 }));
    }

    [Fact]
    public void AllContractCollectibleAndSamiAssets_ExistPhysicallyOnDisk()
    {
        // 從測試組件位置向上定位專案根目錄的 assets/
        string dir = AppContext.BaseDirectory;
        string? assetsDir = null;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            string candidate = Path.Combine(dir, "assets");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "cc_emblem.png")))
            {
                assetsDir = candidate;
                break;
            }
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        Assert.NotNull(assetsDir);

        string Resolve(string rel) =>
            Path.Combine(assetsDir!, rel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));

        // 1. 全部 72 個詞條家族皆必須有 PreviewIconFile 且實體存在
        foreach (ContractFamily fam in ContractCatalog.Families)
        {
            Assert.False(string.IsNullOrWhiteSpace(fam.PreviewIconFile), $"Family '{fam.FamilyId}' missing PreviewIconFile");
            Assert.True(File.Exists(Resolve(fam.PreviewIconFile!)), $"Missing contract icon for '{fam.FamilyId}': {fam.PreviewIconFile}");
        }

        // 2. 全部 52 件收藏品 PNG 實體存在
        foreach (CollectibleDefinition col in CollectibleCatalog.All)
        {
            string rel = Path.Combine("collectibles", $"{col.Id}.png");
            Assert.True(File.Exists(Resolve(rel)), $"Missing collectible PNG: {rel}");
        }

        // 3. 薩米 DLC 全部範式、密文板（原圖＋背景）、視界紋章、上下板徽章、協語貼圖實體存在
        foreach (SamiParadigmDefinition p in SamiDlcCatalog.Paradigms)
        {
            Assert.True(File.Exists(Resolve(p.ChaosIconFile)), $"Missing paradigm chaos icon: {p.ChaosIconFile}");
        }

        foreach (SamiFoldartalDefinition f in SamiDlcCatalog.Foldartals)
        {
            Assert.True(File.Exists(Resolve(f.IconFile)), $"Missing foldartal icon: {f.IconFile}");
            Assert.True(File.Exists(Resolve(f.BgFile)), $"Missing foldartal bg: {f.BgFile}");
        }

        for (int lv = 0; lv <= SamiDlcCatalog.MaxCollapseLevel; lv++)
        {
            Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetSightIconFile(lv))));
            Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetSightEmblemFile(lv))));
        }

        Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetSlotHeaderIconFile(FoldartalSlot.Layout))));
        Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetSlotHeaderIconFile(FoldartalSlot.Effect))));
        Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetBossCrestFile())));
        Assert.True(File.Exists(Resolve("sami/ui_totem_select.png")));
        foreach (FoldartalColor color in Enum.GetValues<FoldartalColor>())
        {
            Assert.True(File.Exists(Resolve(SamiDlcCatalog.GetSynergyEnchantIconFile(color))));
        }

        // 4. Nano Banana 專屬卡牌 VFX、地圖國度漩渦、薩米介面背景與衍生卡面插圖存在
        string[] nanoBananaAssets =
        [
            "sami/vfx_card_dominion.png",
            "sami/vfx_card_dequant.png",
            "sami/vfx_card_lockdown.png",
            "sami/vfx_dominion_vortex.png",
            "sami/ui_altar_bg.png",
            "sami/ui_header_aurora_bg.png",
            "sami/portrait_sami_nursery.png",
            "sami/portrait_sami_stabilizer.png",
            "sami/portrait_sami_frost_vine.png",
            "sami/bosses/sami_will_idle.png",
            "sami/bosses/sami_will_attack.png",
            "sami/bosses/sami_will_skill.png",
            "sami/bosses/sami_will_skill_loop.png",
            "sami/bosses/sami_will_cast.png",
            "sami/bosses/sami_will_die.png",
            "sami/bosses/sami_will_icon.png",
            "sami/bosses/sami_ice_crystal.png",
            "sami/bosses/bg_sami_glacier.png",
            "sami/bosses/bg_sami_glacier_alter.png"
        ];
        foreach (string rel in nanoBananaAssets)
        {
            Assert.True(File.Exists(Resolve(rel)), $"Missing Nano Banana/Boss VFX asset: {rel}");
        }

        // 5. 薩米的意志 Boss 與召喚物基礎數值驗證（血量 560 / 冰晶 48 / 反噬 34 / 寒冷 5 層）
        var willBoss = new SamiWillBossMonster();
        Assert.Equal(560, willBoss.MinInitialHp);
        Assert.Equal(560, willBoss.MaxInitialHp);
        var crystal = new SamiIceCrystalMinion();
        Assert.Equal(48, crystal.MinInitialHp);
        Assert.Equal(48, crystal.MaxInitialHp);
        Assert.Equal(34, SamiWillBossCorePower.CrystalBacklashDamage);
        Assert.Equal(5, ChillPower.FreezeThreshold);
    }
}
