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
        Assert.Equal(24, CollectibleCatalog.All.Count);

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

        Assert.Equal(4, kingPieces);
    }

    [Fact]
    public void AllNonApexContracts_MustProvideExplicitRiskRewardBenefitSummary()
    {
        // 強制把關階段 2 核心設計：每一個一般詞條等級都必須有明確的正回饋或雙面刃收益，不再出現純坐牢詞條
        foreach (ContractDefinition tier in ContractCatalog.All)
        {
            if (tier.Category == ContractCategory.Apex)
            {
                Assert.NotNull(tier.SignupReward);
                Assert.True(tier.SignupReward!.HasAnyReward);
                continue;
            }

            Assert.False(
                string.IsNullOrWhiteSpace(tier.BenefitSummary),
                $"一般詞條 {tier.Id} ({tier.Name}) 缺少 BenefitSummary 正收益說明");
        }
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
    public void KingSetBonus_ActivatesAtTwoPiecesAndGrantsEnergyAndAttack()
    {
        CollectibleAggregate onePiece = CollectibleCatalog.Aggregate(["king_armor"]);
        Assert.Equal(1, onePiece.KingPieceCount);
        Assert.False(onePiece.HasKingSetBonus);
        Assert.Equal(0, onePiece.EffectiveMaxEnergyBonus);

        CollectibleAggregate twoPieces = CollectibleCatalog.Aggregate(["king_armor", "king_extension"]);
        Assert.Equal(2, twoPieces.KingPieceCount);
        Assert.True(twoPieces.HasKingSetBonus);
        // 國王的延伸自身 +1 能量 ＋ 王者威儀套裝額外 +1 能量 = +2 能量
        Assert.Equal(2, twoPieces.EffectiveMaxEnergyBonus);

        decimal atkFullHp = twoPieces.CalculateAttackMultiplier(
            roundNumber: 2, currentHp: 80, maxHp: 80, currentGold: 0,
            signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);
        Assert.Equal(1.10m, atkFullHp); // 僅王者威儀 +10%

        decimal atkLowHp = twoPieces.CalculateAttackMultiplier(
            roundNumber: 2, currentHp: 35, maxHp: 80, currentGold: 0,
            signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);
        Assert.Equal(1.35m, atkLowHp); // 王者威儀 +10% ＋ 國王的延伸半血以下 +25%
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
            // 連續抽取直到抽空全部 24 件
            for (int step = 0; step < 30; step++)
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
