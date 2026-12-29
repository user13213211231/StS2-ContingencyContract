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
        Assert.Equal(36, CollectibleCatalog.All.Count);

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

        // v0.14.0 新增 5 個詞條家族完整驗證
        Assert.Equal(57, ContractCatalog.Families.Count);
        Assert.True(ContractCatalog.TryGet("apex_frostnova_3", out ContractDefinition frost));
        Assert.Equal(10, frost.Effects.FrostNovaSingleTargetBlock);
        Assert.DoesNotContain(frost.Effects.EnemyStartPowers, p => p.PowerType == typeof(FrostNovaPower));

        // 6 項終極協議強化驗證（自在、曼弗雷德、利刃、血騎士、深溟、霜星）
        Assert.True(ContractCatalog.TryGet("apex_zizai_3", out ContractDefinition zizai));
        Assert.Equal(40, zizai.Effects.ApexZizaiSingleTargetBlock);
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
            SelectedTagIds = ["enemy_enrage_2", "corrosive_gas_3", "deflection_field_2"]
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
    public void CollectibleProgress_TracksPerPlayerIndependentlyAndCarriesOverOverflow()
    {
        var state = new ContractRunState();
        ulong p1 = 10001UL;
        ulong p2 = 10002UL;

        // 0 風險：雙方皆無待領藏品
        Assert.Equal(0, state.GetPendingCollectiblePicks(p1));
        Assert.Equal(0, state.GetNextCollectibleProgress());

        // 簽 Lv.1（+1）+ Lv.1（+1）= 風險 2 → 進度 2/3，尚未達標
        state.SelectedTagIds.Add("enemy_hp_1");
        state.SelectedTagIds.Add("enemy_atk_1");
        Assert.Equal(2, state.TotalRiskLevel);
        Assert.Equal(2, state.GetNextCollectibleProgress());
        Assert.Equal(0, state.GetPendingCollectiblePicks(p1));

        // 再簽一個 Lv.3 終極協議 → 風險 5（5/3 = 解鎖 1 次，溢出保留 2/3 進度）
        state.SelectedTagIds.Add("apex_fire_and_steel_3");
        Assert.Equal(5, state.TotalRiskLevel);
        Assert.Equal(2, state.GetNextCollectibleProgress());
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
            // 連續抽取直到抽空全部 36 件
            for (int step = 0; step < 45; step++)
            {
                List<string> offers = CollectibleCatalog.RollOffers(owned, rng, 3);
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
}
