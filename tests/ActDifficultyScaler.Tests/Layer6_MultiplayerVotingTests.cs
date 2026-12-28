using System.Text.Json;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 6 層：多人詞條即時投票與平手隨機抽選邏輯驗證（含 1,000 次平手公平性模擬）。
/// </summary>
public sealed class Layer6_MultiplayerVotingTests
{
    private static readonly string[] SampleOffers = ["enemy_hp", "enemy_atk", "mp_focus_hunt"];

    [Fact]
    public void ClearMajority_SelectsHighestVotedFamilyAtHostSelectedTier()
    {
        // 房主將 enemy_hp 設為 Lv.3 (index 2)，enemy_atk 設為 Lv.1 (index 0)
        var tiers = new Dictionary<string, int>
        {
            ["enemy_hp"] = 2,
            ["enemy_atk"] = 0,
            ["mp_focus_hunt"] = 1
        };

        var votes = new Dictionary<string, string>
        {
            ["101"] = "enemy_hp",
            ["102"] = "enemy_hp",
            ["103"] = "enemy_atk",
            ["104"] = ContractVoteEngine.SkipChoice
        };

        ContractVoteResolution res = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: 42);

        Assert.False(res.IsSkipped);
        Assert.False(res.WasTieBroken);
        Assert.Equal("enemy_hp", res.WinningFamilyId);
        Assert.Equal("enemy_hp_3", res.WinningTagId); // 精準對應房主選擇的 Lv.3
        Assert.Equal(2, res.WinningVoteCount);
    }

    [Fact]
    public void MajoritySkip_ResolvesAsSkipped()
    {
        var tiers = new Dictionary<string, int> { ["enemy_hp"] = 1 };
        var votes = new Dictionary<string, string>
        {
            ["101"] = ContractVoteEngine.SkipChoice,
            ["102"] = ContractVoteEngine.SkipChoice,
            ["103"] = "enemy_hp"
        };

        ContractVoteResolution res = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: 7);

        Assert.True(res.IsSkipped);
        Assert.Null(res.WinningTagId);
        Assert.False(res.WasTieBroken);
        Assert.Equal(2, res.WinningVoteCount);
    }

    [Fact]
    public void ZeroVotes_ResolvesSafelyAsSkipped()
    {
        ContractVoteResolution res = ContractVoteEngine.Resolve(
            SampleOffers,
            new Dictionary<string, int>(),
            new Dictionary<string, string>(),
            tieBreakSeed: 99);

        Assert.True(res.IsSkipped);
        Assert.Equal(0, res.WinningVoteCount);
        Assert.False(res.WasTieBroken);
    }

    [Fact]
    public void TieBreak_2v2Over1000Seeds_IsDeterministicAndStatisticallyFair()
    {
        var tiers = new Dictionary<string, int>
        {
            ["enemy_hp"] = 1, // enemy_hp_2
            ["enemy_atk"] = 2 // enemy_atk_3
        };

        var votes = new Dictionary<string, string>
        {
            ["101"] = "enemy_hp",
            ["102"] = "enemy_hp",
            ["103"] = "enemy_atk",
            ["104"] = "enemy_atk"
        };

        // 同一隨機種子必出完全一致結果（確保多人端確定性）
        ContractVoteResolution a = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: 12345);
        ContractVoteResolution b = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: 12345);
        Assert.True(a.WasTieBroken);
        Assert.Equal(a.WinningTagId, b.WinningTagId);
        Assert.Equal(2, a.TiedChoices.Count);

        // 1,000 次不同種子統計公平性：兩邊勝率應各落在 44% ~ 56%
        int hpWins = 0;
        int atkWins = 0;
        for (int seed = 1; seed <= 1000; seed++)
        {
            ContractVoteResolution r = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: seed * 7919);
            Assert.True(r.WasTieBroken);
            if (r.WinningTagId == "enemy_hp_2") hpWins++;
            else if (r.WinningTagId == "enemy_atk_3") atkWins++;
            else Assert.Fail($"非平手候選項不應勝出：{r.WinningTagId}");
        }

        Assert.InRange(hpWins, 440, 560);
        Assert.InRange(atkWins, 440, 560);
    }

    [Fact]
    public void TieBetweenContractAndSkip_CanResolveToEitherOption()
    {
        var tiers = new Dictionary<string, int> { ["enemy_hp"] = 0 };
        var votes = new Dictionary<string, string>
        {
            ["101"] = "enemy_hp",
            ["102"] = ContractVoteEngine.SkipChoice
        };

        bool sawContract = false;
        bool sawSkip = false;
        for (int seed = 1; seed <= 50; seed++)
        {
            ContractVoteResolution r = ContractVoteEngine.Resolve(SampleOffers, tiers, votes, tieBreakSeed: seed * 31);
            Assert.True(r.WasTieBroken);
            if (r.IsSkipped) sawSkip = true;
            else if (r.WinningTagId == "enemy_hp_1") sawContract = true;
        }

        Assert.True(sawContract && sawSkip, "平手於『詞條 vs 不選』時，雙方皆應有機會被抽中");
    }

    [Fact]
    public void HostChangingTier_PreservesExistingVotesAndNormalizesOutOfRangeIndex()
    {
        var state = new ContractRunState
        {
            PendingMilestone = 2,
            PendingOfferFamilyIds = [.. SampleOffers],
            PendingOfferTierIndices = new Dictionary<string, int>
            {
                ["enemy_hp"] = 99,  // 刻意超界，Normalize 應夾回 2 (Lv.3)
                ["enemy_atk"] = -5  // 刻意負數，Normalize 應夾回 0 (Lv.1)
            },
            PendingVotes = new Dictionary<string, string>
            {
                ["101"] = "enemy_hp",
                ["102"] = "invalid_family_should_be_removed"
            }
        };

        state.Normalize();

        Assert.Equal(2, state.PendingOfferTierIndices["enemy_hp"]);
        Assert.Equal(0, state.PendingOfferTierIndices["enemy_atk"]);
        Assert.Single(state.PendingVotes);
        Assert.Equal("enemy_hp", state.PendingVotes["101"]);

        // 驗證全員已投判定
        Assert.True(ContractVoteEngine.AreAllPlayersVoted([101UL], state.PendingOfferFamilyIds, state.PendingVotes));
        Assert.False(ContractVoteEngine.AreAllPlayersVoted([101UL, 102UL], state.PendingOfferFamilyIds, state.PendingVotes));

        // 驗證 JSON 往返序列化完整無誤
        string json = JsonSerializer.Serialize(state);
        ContractRunState? restored = JsonSerializer.Deserialize<ContractRunState>(json);
        Assert.NotNull(restored);
        restored!.Normalize();
        Assert.Equal(2, restored.PendingOfferTierIndices["enemy_hp"]);
        Assert.Equal("enemy_hp", restored.PendingVotes["101"]);
    }
}
