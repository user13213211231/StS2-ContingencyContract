using System.Text.Json;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 1 層：詞條資料完整性、三語系翻譯、圖示資源與存檔 JSON 序列化安全驗證。
/// </summary>
public sealed class Layer1_DataAndSerializationTests
{
    [Fact]
    public void AllContractFamiliesAndTiers_HaveValidIdsAndMonotonicProgression()
    {
        Assert.NotEmpty(ContractCatalog.Families);
        Assert.NotEmpty(ContractCatalog.All);

        var familyIds = new HashSet<string>(StringComparer.Ordinal);
        var tierIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (ContractFamily family in ContractCatalog.Families)
        {
            Assert.False(string.IsNullOrWhiteSpace(family.FamilyId));
            Assert.False(string.IsNullOrWhiteSpace(family.Name));
            Assert.False(string.IsNullOrWhiteSpace(family.Summary));
            Assert.True(familyIds.Add(family.FamilyId), $"重複的詞條家族 ID：{family.FamilyId}");
            Assert.NotEmpty(family.Tiers);

            // Apex 旗標與分類必須一致（終極協議與 DLC 結局皆為唯一 Lv.3 壓軸協議）
            Assert.Equal(family.Category is ContractCategory.Apex or ContractCategory.DlcEnding, family.IsApex);

            int prevRisk = -1;
            int prevScore = -1;
            foreach (ContractDefinition tier in family.Tiers)
            {
                Assert.False(string.IsNullOrWhiteSpace(tier.Id));
                Assert.True(tierIds.Add(tier.Id), $"重複的詞條 ID：{tier.Id}");
                Assert.Equal(family.FamilyId, tier.FamilyId);
                Assert.Equal(family.Category, tier.Category);
                Assert.False(string.IsNullOrWhiteSpace(tier.Name));
                Assert.False(string.IsNullOrWhiteSpace(tier.Description));

                Assert.True(tier.RiskLevel >= 1 && tier.RiskLevel <= 5, $"詞條 {tier.Id} 風險等級異常：{tier.RiskLevel}");
                Assert.True(tier.ScorePoints > 0, $"詞條 {tier.Id} 分數必須大於 0");
                Assert.True(tier.RiskLevel >= prevRisk, $"家族 {family.FamilyId} 風險等級倒退：{tier.Id}");
                Assert.True(tier.ScorePoints >= prevScore, $"家族 {family.FamilyId} 分數倒退：{tier.Id}");

                prevRisk = tier.RiskLevel;
                prevScore = tier.ScorePoints;
            }

            // 終極協議（Apex）設計規範：唯一高難度等級（Lv.3）且必帶即時簽署獎勵
            if (family.IsApex)
            {
                Assert.Single(family.Tiers);
                ContractDefinition apexTier = family.Tiers[0];
                Assert.Equal(3, apexTier.RiskLevel);
                Assert.NotNull(apexTier.SignupReward);
                Assert.True(apexTier.SignupReward!.HasAnyReward, $"終極協議 {apexTier.Id} 必須有實質簽署獎勵");
                Assert.False(string.IsNullOrWhiteSpace(apexTier.SignupReward.FormatSummary()));
            }
        }
    }

    [Fact]
    public void SupportContracts_HaveUniqueIdsAndCompleteDescriptions()
    {
        Assert.NotEmpty(SupportContractCatalog.All);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (SupportContractDefinition support in SupportContractCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(support.Id));
            Assert.False(string.IsNullOrWhiteSpace(support.ShortLabel));
            Assert.False(string.IsNullOrWhiteSpace(support.Name));
            Assert.False(string.IsNullOrWhiteSpace(support.Description));
            Assert.True(ids.Add(support.Id), $"重複的支援合約 ID：{support.Id}");
            Assert.True(SupportContractCatalog.TryGet(support.Id, out _));
        }
    }

    [Fact]
    public void AllReferencedIconAssets_ExistAndAreNonEmptyPngs()
    {
        string assetsDir = Path.Combine(TestRuntimeSetup.ModProjectRoot, "assets");
        Assert.True(Directory.Exists(assetsDir), $"找不到 assets 目錄：{assetsDir}");

        // 確認主徽章圖示存在
        string emblem = Path.Combine(assetsDir, "cc_emblem.png");
        Assert.True(File.Exists(emblem) && new FileInfo(emblem).Length > 0, "缺少 cc_emblem.png");

        foreach (ContractFamily family in ContractCatalog.Families)
        {
            if (string.IsNullOrWhiteSpace(family.PreviewIconFile))
            {
                continue;
            }

            string iconPath = Path.Combine(assetsDir, family.PreviewIconFile);
            Assert.True(File.Exists(iconPath), $"家族 {family.FamilyId} 參照的圖示不存在：{family.PreviewIconFile}");
            Assert.True(new FileInfo(iconPath).Length > 0, $"圖示檔案為空：{family.PreviewIconFile}");
        }
    }

    [Fact]
    public void LocalizationFiles_AreValidJsonWithAlignedKeysAcrossAllLanguages()
    {
        string locDir = Path.Combine(TestRuntimeSetup.ModProjectRoot, "localization");
        string[] files = ["zht.json", "zhs.json", "eng.json"];
        var maps = new Dictionary<string, Dictionary<string, string>>();

        foreach (string file in files)
        {
            string fullPath = Path.Combine(locDir, file);
            Assert.True(File.Exists(fullPath), $"缺少翻譯檔：{file}");

            string raw = File.ReadAllText(fullPath);
            Dictionary<string, string>? parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(raw);
            Assert.NotNull(parsed);
            Assert.NotEmpty(parsed!);

            foreach ((string key, string val) in parsed!)
            {
                Assert.False(string.IsNullOrWhiteSpace(key), $"{file} 含有空白 key");
                Assert.False(string.IsNullOrWhiteSpace(val), $"{file} 的 key '{key}' 翻譯內容為空");
            }

            maps[file] = parsed;
        }

        HashSet<string> baseKeys = maps["zht.json"].Keys.ToHashSet(StringComparer.Ordinal);
        foreach (string other in new[] { "zhs.json", "eng.json" })
        {
            HashSet<string> otherKeys = maps[other].Keys.ToHashSet(StringComparer.Ordinal);
            var missing = baseKeys.Except(otherKeys).ToList();
            var extra = otherKeys.Except(baseKeys).ToList();

            Assert.True(missing.Count == 0, $"{other} 缺少 key：{string.Join(", ", missing)}");
            Assert.True(extra.Count == 0, $"{other} 多出未定義 key：{string.Join(", ", extra)}");
        }
    }

    [Fact]
    public void ModManifest_IsValidJsonWithRequiredDependency()
    {
        string path = Path.Combine(TestRuntimeSetup.ModProjectRoot, "mod_manifest.json");
        Assert.True(File.Exists(path));

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = doc.RootElement;
        Assert.Equal("ActDifficultyScaler", root.GetProperty("id").GetString());
        Assert.True(root.GetProperty("has_dll").GetBoolean());

        var deps = root.GetProperty("dependencies").EnumerateArray()
            .Select(d => d.GetProperty("id").GetString())
            .ToList();
        Assert.Contains("STS2-RitsuLib", deps);
    }

    [Fact]
    public void RunConfigAndContractState_RoundTripJsonSerializationSafely()
    {
        // 模擬選滿所有詞條家族最高等級與全部支援合約，確認絕不觸發 System.Type 等序列化例外
        var config = new DifficultyRunConfig
        {
            HpBonusBp = 2500,
            AttackBonusBp = 2000,
            BlockBonusBp = 1500,
            AttackMaxMultiplierBp = 18000,
            AttackMaxSingleHitDamage = 45,
            ContractIntervalFloors = 6,
            EnabledSupportIds = SupportContractCatalog.All.Select(s => s.Id).ToList(),
            Locked = true
        };
        config.Normalize();

        var state = new ContractRunState
        {
            SelectedTagIds = ContractCatalog.Families.Select(f => f.Tiers[^1].Id).ToList(),
            SkippedCount = 2,
            LastProcessedMilestone = 5,
            PendingMilestone = 6,
            PendingOfferFamilyIds = [],
            SupportFundingGoldGranted = true
        };
        state.Normalize();

        string configJson = JsonSerializer.Serialize(config);
        DifficultyRunConfig? restoredConfig = JsonSerializer.Deserialize<DifficultyRunConfig>(configJson);
        Assert.NotNull(restoredConfig);
        Assert.Equal(config.HpBonusBp, restoredConfig!.HpBonusBp);
        Assert.Equal(config.EnabledSupportIds.Count, restoredConfig.EnabledSupportIds.Count);

        string stateJson = JsonSerializer.Serialize(state);
        ContractRunState? restoredState = JsonSerializer.Deserialize<ContractRunState>(stateJson);
        Assert.NotNull(restoredState);
        Assert.Equal(state.SelectedTagIds.Count, restoredState!.SelectedTagIds.Count);
        Assert.Equal(state.TotalRiskLevel, restoredState.TotalRiskLevel);
    }

    [Fact]
    public void ContractRunStateNormalize_DeduplicatesSameFamilyAndStripsInvalidIds()
    {
        ContractFamily multiTierFamily = ContractCatalog.Families.First(f => f.Tiers.Count >= 2);
        var state = new ContractRunState
        {
            SelectedTagIds =
            [
                multiTierFamily.Tiers[0].Id,
                multiTierFamily.Tiers[1].Id, // 同家族重複
                "invalid_nonexistent_tag",
                ""
            ],
            PendingOfferFamilyIds =
            [
                multiTierFamily.FamilyId, // 已選家族不該留在待選清單
                "invalid_family"
            ],
            SkippedCount = -5,
            LastProcessedMilestone = -1,
            PendingMilestone = -3
        };

        state.Normalize();

        Assert.Single(state.SelectedTagIds);
        Assert.Equal(multiTierFamily.Tiers[0].Id, state.SelectedTagIds[0]);
        Assert.Empty(state.PendingOfferFamilyIds);
        Assert.Equal(0, state.SkippedCount);
        Assert.Equal(0, state.LastProcessedMilestone);
        Assert.Equal(0, state.PendingMilestone);
    }
}
