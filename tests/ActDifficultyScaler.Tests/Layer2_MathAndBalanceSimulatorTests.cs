using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 2 層：章節動態縮放公式、護甲逐回合衰減、多人集火縮放與極端詞條疊加數值模擬。
/// </summary>
public sealed class Layer2_MathAndBalanceSimulatorTests
{
    [Theory]
    [InlineData(0, 2000, 0, 1.00)] // 第 1 幕：原版 100%
    [InlineData(1, 2000, 0, 1.20)] // 第 2 幕：+20%
    [InlineData(2, 2000, 0, 1.50)] // 第 3 幕：+20% + 1.5*20% = +50%
    [InlineData(3, 2000, 0, 1.80)] // 第 4 幕：+80%
    [InlineData(4, 2000, 0, 2.10)] // 第 5 幕：+110%
    [InlineData(4, 2000, 16000, 1.60)] // 受 160% 攻擊倍率上限保護
    public void ActMultiplierFormula_MatchesExpectedProgressionAndCap(
        int actIndex,
        int bonusBp,
        int maxCapBp,
        double expectedDouble)
    {
        decimal actual = DifficultyMath.CalculateActMultiplier(actIndex, bonusBp, maxCapBp);
        Assert.Equal((decimal)expectedDouble, actual);
    }

    [Fact]
    public void TurnBlockDecayCurve_Decays20PercentPerStepAndFloorsAt20Percent()
    {
        decimal[] expected = [1.00m, 0.80m, 0.60m, 0.40m, 0.20m, 0.20m, 0.20m];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], DifficultyMath.GetTurnBlockDecayMultiplier(i));
        }

        // 負數防呆
        Assert.Equal(1.00m, DifficultyMath.GetTurnBlockDecayMultiplier(-3));
    }

    [Fact]
    public void MultiRoundEnemyEnrageBlock_DecaysOverTimeAndScalesCleanlyWithPlayerCount()
    {
        // 尋找具備 EnemyEnrageBlock 的詞條（例如血騎士／破桎蓄盾）進行 15 回合模擬
        var enrageBlockTiers = ContractCatalog.All
            .Where(t => t.Effects.EnemyEnrageBlock > 0 && t.Effects.EnemyEnrageStartRound > 0)
            .GroupBy(t => t.FamilyId)
            .Select(g => g.Last())
            .ToList();

        if (enrageBlockTiers.Count == 0)
        {
            return;
        }

        var state = new ContractRunState
        {
            SelectedTagIds = enrageBlockTiers.Select(t => t.Id).ToList()
        };
        state.Normalize();

        int firstStartRound = enrageBlockTiers.Min(t => t.Effects.EnemyEnrageStartRound);
        foreach (int playerCount in new[] { 1, 2, 4 })
        {
            decimal peakBlock = 0m;
            decimal lateRoundBlock = 0m;
            for (int round = 1; round <= 15; round++)
            {
                decimal block = state.GetEnemyEnrageBlockForRound(round, playerCount);
                Assert.True(block >= 0m, $"第 {round} 回合不應出現負數護甲");
                if (round >= firstStartRound)
                {
                    peakBlock = Math.Max(peakBlock, block);
                }

                if (round == 15)
                {
                    lateRoundBlock = block;
                }
            }

            // 確認後段回合因 20% 衰減機制確實大幅低於高峰值
            Assert.True(peakBlock > 0m);
            Assert.True(lateRoundBlock < peakBlock, $"4 人/單人護甲未有效衰減：peak={peakBlock}, round15={lateRoundBlock}");
        }
    }

    [Fact]
    public void ExtremeStackAllMaxContracts_NeverProducesNegativeZeroOrOverflow()
    {
        var config = new DifficultyRunConfig
        {
            HpBonusBp = 3000,
            AttackBonusBp = 2500,
            BlockBonusBp = 2500,
            AttackMaxMultiplierBp = 25000,
            AttackMaxSingleHitDamage = 60,
            ContractIntervalFloors = 5
        };
        config.Normalize();

        var extremeState = new ContractRunState
        {
            SelectedTagIds = ContractCatalog.Families.Select(f => f.Tiers[^1].Id).ToList()
        };
        extremeState.Normalize();

        // 檢驗玩家關鍵倍率與血量上限扣減都有安全下限／上限保護（含雙面刃正收益封頂）
        Assert.InRange(extremeState.CombatMaxHpReductionFraction, 0m, 0.75m);
        Assert.InRange(extremeState.PlayerAttackMultiplier, 0.25m, 3.00m);
        Assert.InRange(extremeState.PlayerBlockMultiplier, 0.25m, 3.00m);
        Assert.InRange(extremeState.HealMultiplier, 0.20m, 2.50m);
        Assert.True(extremeState.ShopPriceMultiplier >= 1m);
        Assert.True(extremeState.GoldMultiplier > 0m && extremeState.GoldMultiplier <= 1m);
        Assert.True(extremeState.MaxPowerCardsPerTurn >= 0);
        Assert.True(extremeState.MaxSkillCardsPerTurn >= 0);

        // 驗證第 1~5 幕高血量 Boss 縮放不會溢位或變成 <= 0
        for (int act = 0; act <= 4; act++)
        {
            decimal hpMult = config.GetHpMultiplier(act, extremeState.ExtraEnemyHpBonusFraction);
            decimal atkMult = config.GetAttackMultiplier(act, extremeState.ExtraEnemyAttackBonusFraction);
            int scaledBossHp = DifficultyMath.ScaleHpRound(450, hpMult);

            Assert.True(hpMult >= 1m);
            Assert.True(atkMult >= 1m && atkMult <= 2.5m); // 受 250% 封頂保護
            Assert.True(scaledBossHp >= 450 && scaledBossHp < 100000);
        }

        // 驗證極端結算不溢位且可達最高評級 EX（絕境巔峰）
        ContractScoreBreakdown score = ContractScoring.Calculate(config, extremeState, totalFloors: 55, isVictory: true);
        Assert.False(score.IsSupportMode);
        Assert.True(score.FinalScore >= 25000);
        Assert.Equal("EX", score.Grade);
    }

    [Fact]
    public void FocusHuntMultiplier_ScalesWithLivingPlayersAndRespectsTierReduction()
    {
        Assert.True(ContractCatalog.TryGetFamily("mp_focus_hunt", out ContractFamily huntFamily));
        Assert.True(huntFamily.Tiers.Count >= 2);

        foreach (ContractDefinition tier in huntFamily.Tiers)
        {
            Assert.True(tier.Effects.EnableFocusHunt);
            Assert.InRange(tier.Effects.FocusHuntDamageMultiplier, 0.50m, 0.95m);

            // 模擬 2~4 人存活時集火單人倍率：人數 × 係數
            for (int alive = 2; alive <= 4; alive++)
            {
                decimal combined = alive * tier.Effects.FocusHuntDamageMultiplier;
                Assert.True(combined > 1.0m, $"集火倍率不應低於單人原傷：{tier.Id} @ {alive}p");
                Assert.True(combined < alive, $"集火應帶有削弱係數（小於純人數倍）：{tier.Id} @ {alive}p");
            }
        }
    }

    [Fact]
    public void ContractScoring_SupportModeZeroesFinalScoreAndNormalVictoryBeatsDefeat()
    {
        var baseConfig = new DifficultyRunConfig
        {
            HpBonusBp = 2000,
            AttackBonusBp = 1500,
            BlockBonusBp = 1500
        };

        var state = new ContractRunState
        {
            SelectedTagIds = ContractCatalog.Families.Take(5).Select(f => f.Tiers[0].Id).ToList()
        };
        state.Normalize();

        ContractScoreBreakdown defeat = ContractScoring.Calculate(baseConfig, state, totalFloors: 35, isVictory: false);
        ContractScoreBreakdown victory = ContractScoring.Calculate(baseConfig, state, totalFloors: 35, isVictory: true);

        Assert.False(victory.IsSupportMode);
        Assert.True(victory.FinalScore > defeat.FinalScore);
        Assert.True(defeat.FinalScore > 0);

        // 啟用任一藍色支援合約時，分數必歸零並標記支援模式
        var supportConfig = baseConfig.Clone();
        supportConfig.EnabledSupportIds.Add(SupportContractCatalog.PrepId);

        ContractScoreBreakdown supportResult = ContractScoring.Calculate(supportConfig, state, totalFloors: 50, isVictory: true);
        Assert.True(supportResult.IsSupportMode);
        Assert.Equal(0, supportResult.FinalScore);
        Assert.Equal("支援", supportResult.Grade);
    }
}
