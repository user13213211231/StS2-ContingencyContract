using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 簽署終極協議（唯一 Lv.3）時立即發放給全體玩家的戰術補償獎勵。
/// </summary>
public sealed record ContractSignupReward
{
    public int Gold { get; init; }
    public decimal HealPercent { get; init; }
    public int MaxHpBonus { get; init; }
    public int RandomUpgrades { get; init; }
    public int ChooseUpgrades { get; init; }
    public int RandomRelics { get; init; }

    public bool HasAnyReward =>
        Gold > 0 || HealPercent > 0m || MaxHpBonus > 0 || RandomUpgrades > 0 || ChooseUpgrades > 0 || RandomRelics > 0;

    public string FormatSummary()
    {
        var parts = new List<string>();
        if (RandomRelics > 0) parts.Add($"隨機遺物 ×{RandomRelics}");
        if (ChooseUpgrades > 0) parts.Add($"選擇升級 {ChooseUpgrades} 張牌");
        if (RandomUpgrades > 0) parts.Add($"隨機升級 {RandomUpgrades} 張牌");
        if (MaxHpBonus > 0) parts.Add($"最大生命 +{MaxHpBonus}");
        if (Gold > 0) parts.Add($"金幣 +{Gold}");
        if (HealPercent > 0m) parts.Add($"回復 {(int)Math.Round(HealPercent * 100m)}% 最大生命");
        return string.Join(" ＋ ", parts);
    }
}

/// <summary>
/// 確定性發放簽署獎勵（主機與多人隊友皆依相同種子執行，確保聯機狀態完全一致）。
/// 發放期間暫時免除財政緊縮／醫療封鎖的扣減，確保補償足額到手。
/// </summary>
internal static class ContractRewardExecutor
{
    private static int _grantingRewardDepth;

    /// <summary>
    /// 參考計數的獎勵發放狀態：支援多段非同步獎勵重疊，確保直到最後一段結束前皆免除金幣／治療懲罰。
    /// </summary>
    public static bool IsGrantingReward => Volatile.Read(ref _grantingRewardDepth) > 0;

    public static IDisposable BeginRewardGrantScope() => new RewardGrantScope();

    private sealed class RewardGrantScope : IDisposable
    {
        private int _disposed;

        public RewardGrantScope()
        {
            Interlocked.Increment(ref _grantingRewardDepth);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Interlocked.Decrement(ref _grantingRewardDepth);
            }
        }
    }

    public static void GrantFireAndForget(RunState runState, ContractDefinition def, int milestone)
    {
        if (def.SignupReward == null || !def.SignupReward.HasAnyReward)
        {
            return;
        }

        ContractMultiplayerSync.EnqueueOrRunGrant(
            runState,
            $"apex_reward:{def.Id}:{milestone}",
            rs => GrantAsync(rs, def, milestone));
    }

    public static async Task GrantAsync(RunState runState, ContractDefinition def, int milestone)
    {
        ContractSignupReward? reward = def.SignupReward;
        if (reward == null || !reward.HasAnyReward)
        {
            return;
        }

        using (BeginRewardGrantScope())
        {
            try
            {
                var players = runState.Players
                    .Where(p => p.Creature != null && p.Creature.IsAlive)
                    .OrderBy(p => p.NetId)
                    .ToList();

                foreach (Player player in players)
                {
                    int seed = DeterministicHash.Combine(runState.Rng.StringSeed, def.Id, milestone, player.NetId);
                    var rng = new Random(seed);

                    if (reward.MaxHpBonus > 0)
                    {
                        await CreatureCmd.GainMaxHp(player.Creature, reward.MaxHpBonus);
                    }

                    if (reward.HealPercent > 0m)
                    {
                        decimal healAmount = Math.Max(
                            1m,
                            DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * reward.HealPercent));
                        await CreatureCmd.Heal(player.Creature, healAmount);
                    }

                    if (reward.Gold > 0)
                    {
                        await PlayerCmd.GainGold(reward.Gold, player);
                    }

                    if (reward.RandomUpgrades > 0)
                    {
                        var upgradable = player.Deck.Cards
                            .Where(c => c.IsUpgradable)
                            .ToList();

                        var picked = new List<CardModel>();
                        for (int i = 0; i < reward.RandomUpgrades && upgradable.Count > 0; i++)
                        {
                            int idx = rng.Next(upgradable.Count);
                            picked.Add(upgradable[idx]);
                            upgradable.RemoveAt(idx);
                        }

                        if (picked.Count > 0)
                        {
                            CardCmd.Upgrade(picked, CardPreviewStyle.HorizontalLayout);
                        }
                    }

                    if (reward.RandomRelics > 0)
                    {
                        for (int i = 0; i < reward.RandomRelics; i++)
                        {
                            RelicRarity rarity = RollDeterministicRarity(rng);
                            RelicModel canonical = RelicFactory.PullNextRelicFromFront(player, rarity);
                            RelicModel mutable = canonical.ToMutable();
                            await RelicCmd.Obtain(mutable, player);
                        }
                    }
                }

                Entry.Logger.Info(
                    $"[{Entry.ModId}] Granted Apex signup reward for {def.Id} ({reward.FormatSummary()}) to {players.Count} player(s).");
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] Failed granting signup reward for {def.Id}: {ex.Message}");
            }
        }
    }

    private static RelicRarity RollDeterministicRarity(Random rng)
    {
        int roll = rng.Next(100);
        if (roll < 50) return RelicRarity.Common;
        if (roll < 85) return RelicRarity.Uncommon;
        return RelicRarity.Rare;
    }
}
