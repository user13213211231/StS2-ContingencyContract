namespace ActDifficultyScaler;

/// <summary>
/// 多人詞條投票結算結果（純邏輯資料結構，不依賴 Godot，供實戰與千次模擬測試共用）。
/// </summary>
public sealed record ContractVoteResolution(
    string? WinningFamilyId,
    string? WinningTagId,
    int WinningVoteCount,
    bool WasTieBroken,
    IReadOnlyList<string> TiedChoices,
    IReadOnlyDictionary<string, int> VoteCounts)
{
    public bool IsSkipped => string.IsNullOrEmpty(WinningTagId);
}

/// <summary>
/// 多人詞條投票裁決引擎：
/// - 房主決定每張候選詞條卡片的等級（TierIndex），隊友與房主對「詞條家族 ID」或「放棄（__SKIP__）」進行投票。
/// - 房主中途調整某張卡片等級時，已投給該卡片的票數會完整保留且立即對應新等級。
/// - 結算採最高票多數決；若最高票平手，使用確定性隨機種子於所有平手選項中公平抽選。
/// </summary>
public static class ContractVoteEngine
{
    public const string SkipChoice = "__SKIP__";

    public static bool IsValidChoice(string? choice, IReadOnlyCollection<string> offerFamilyIds)
    {
        if (string.IsNullOrWhiteSpace(choice))
        {
            return false;
        }

        if (string.Equals(choice, SkipChoice, StringComparison.Ordinal))
        {
            return true;
        }

        return offerFamilyIds.Contains(choice, StringComparer.Ordinal) &&
               ContractCatalog.TryGetFamily(choice, out _);
    }

    public static int ClampTierIndex(string familyId, int requestedIndex)
    {
        if (!ContractCatalog.TryGetFamily(familyId, out ContractFamily family) || family.Tiers.Count == 0)
        {
            return 0;
        }

        return Math.Clamp(requestedIndex, 0, family.Tiers.Count - 1);
    }

    public static ContractDefinition? ResolveTierForFamily(
        string familyId,
        IReadOnlyDictionary<string, int>? offerTierIndices)
    {
        if (!ContractCatalog.TryGetFamily(familyId, out ContractFamily family) || family.Tiers.Count == 0)
        {
            return null;
        }

        int idx = 0;
        if (offerTierIndices != null && offerTierIndices.TryGetValue(familyId, out int stored))
        {
            idx = Math.Clamp(stored, 0, family.Tiers.Count - 1);
        }

        return family.Tiers[idx];
    }

    public static bool AreAllPlayersVoted(
        IReadOnlyCollection<ulong> playerNetIds,
        IReadOnlyCollection<string> offerFamilyIds,
        IReadOnlyDictionary<string, string>? votes)
    {
        if (playerNetIds.Count == 0 || votes == null)
        {
            return false;
        }

        foreach (ulong netId in playerNetIds)
        {
            string key = ContractRunState.PlayerKey(netId);
            if (!votes.TryGetValue(key, out string? choice) || !IsValidChoice(choice, offerFamilyIds))
            {
                return false;
            }
        }

        return true;
    }

    public static int CountValidVotes(
        IReadOnlyCollection<string> offerFamilyIds,
        IReadOnlyDictionary<string, string>? votes)
    {
        if (votes == null) return 0;
        return votes.Values.Count(c => IsValidChoice(c, offerFamilyIds));
    }

    public static ContractVoteResolution Resolve(
        IReadOnlyList<string> offerFamilyIds,
        IReadOnlyDictionary<string, int>? offerTierIndices,
        IReadOnlyDictionary<string, string>? votes,
        int tieBreakSeed)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string fid in offerFamilyIds)
        {
            if (ContractCatalog.TryGetFamily(fid, out _))
            {
                counts[fid] = 0;
            }
        }
        counts[SkipChoice] = 0;

        if (votes != null)
        {
            foreach (string choice in votes.Values)
            {
                if (IsValidChoice(choice, offerFamilyIds) && counts.ContainsKey(choice))
                {
                    counts[choice]++;
                }
            }
        }

        int maxVotes = counts.Values.DefaultIfEmpty(0).Max();
        if (maxVotes <= 0)
        {
            return new ContractVoteResolution(
                WinningFamilyId: null,
                WinningTagId: null,
                WinningVoteCount: 0,
                WasTieBroken: false,
                TiedChoices: [],
                VoteCounts: counts);
        }

        // 依固定字典序排列所有最高票選項，確保多人端確定性一致
        List<string> topChoices = counts
            .Where(kv => kv.Value == maxVotes)
            .Select(kv => kv.Key)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        bool wasTie = topChoices.Count > 1;
        string winnerChoice = wasTie
            ? topChoices[new Random(tieBreakSeed).Next(topChoices.Count)]
            : topChoices[0];

        if (string.Equals(winnerChoice, SkipChoice, StringComparison.Ordinal))
        {
            return new ContractVoteResolution(
                WinningFamilyId: null,
                WinningTagId: null,
                WinningVoteCount: maxVotes,
                WasTieBroken: wasTie,
                TiedChoices: wasTie ? topChoices : [],
                VoteCounts: counts);
        }

        ContractDefinition? chosenTier = ResolveTierForFamily(winnerChoice, offerTierIndices);
        return new ContractVoteResolution(
            WinningFamilyId: winnerChoice,
            WinningTagId: chosenTier?.Id,
            WinningVoteCount: maxVotes,
            WasTieBroken: wasTie,
            TiedChoices: wasTie ? topChoices : [],
            VoteCounts: counts);
    }
}
