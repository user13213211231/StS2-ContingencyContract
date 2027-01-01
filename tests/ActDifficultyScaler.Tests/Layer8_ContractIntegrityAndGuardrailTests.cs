using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第八層：結構與契約防呆守衛（用自動檢查代替人工記憶）。
/// 涵蓋五大防線：
/// 1. ContractEffectSpec 每個規格欄位必有寫入與實際消費讀取（禁幽靈欄位）。
/// 2. 異格詞條實際生效數值必等於基礎值加上說明加成（禁 Max 覆寫或遺漏）。
/// 3. 藏品／規則行為與說明一致（如《光耀卡西米爾》滿血首回合生效、高能源石蟲不漏不重）。
/// 4. 連線與狀態更新冪等性（重複送同一藏品領取或無額度領取不可多扣次數或非法寫入）。
/// 5. 工程紅線與版本單一來源（禁讀取時 Normalize、禁 async Finalizer、禁空 catch、版本號與前置版本對齊）。
/// </summary>
public sealed class Layer8_ContractIntegrityAndGuardrailTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // 少數規格欄位在 ContractRunState 中有具名聚合屬性／方法，映射為實際實戰消費符號避免誤報
    private static readonly Dictionary<string, string[]> SpecConsumerAliases = new(StringComparer.Ordinal)
    {
        ["EnemyHpBonus"] = ["ExtraEnemyHpBonusFraction"],
        ["EnemyAttackBonus"] = ["ExtraEnemyAttackBonusFraction"],
        ["EnemyBlockBonus"] = ["ExtraEnemyBlockBonusFraction"],
        ["EnemyStartPowers"] = ["GetEnemyStartPowers"],
        ["PlayerStartPowers"] = ["GetPlayerStartPowers"],
        ["EnemyEnrageStartRound"] = ["GetEnemyEnrageStrengthForRound", "GetEnemyEnrageBlockForRound"],
        ["EnemyEnrageStrength"] = ["GetEnemyEnrageStrengthForRound"],
        ["EnemyEnrageBlock"] = ["GetEnemyEnrageBlockForRound"],
        ["DeflectionFieldBaseStacks"] = ["GetEffectiveDeflectionFieldStacks"],
        ["DeflectionFieldPerExtraPlayer"] = ["GetEffectiveDeflectionFieldStacks"],
        ["EnableFocusHunt"] = ["HasFocusHunt"]
    };

    // 既有平衡重製保留為 0 的相容欄位（由 Layer5 回歸測試明確驗證為 0，待 v0.18.0 Core 重構統一移除）
    private static readonly HashSet<string> LegacyZeroRegressionFields = new(StringComparer.Ordinal)
    {
        "EnemyStartBlock",
        "NutritiousVictoryHeal",
        "NutritiousVictoryGold",
        "EarlyThreeTurnsPlayerAttackBonus",
        "PlayerFirstTurnBonusDraw",
        "ShuffleBonusEnergy"
    };

    [Fact]
    public void SpecGuardrail_EveryContractEffectSpecPropertyMustBeWrittenAndConsumed()
    {
        PropertyInfo[] specProps = typeof(ContractEffectSpec)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance);
        Assert.NotEmpty(specProps);

        string[] sourceFiles = GetModSourceFiles();
        var fileContents = sourceFiles.ToDictionary(
            f => Path.GetFileName(f),
            f => File.ReadAllText(f),
            StringComparer.OrdinalIgnoreCase);

        var unwrittten = new List<string>();
        var unconsumed = new List<string>();

        foreach (PropertyInfo prop in specProps)
        {
            string name = prop.Name;
            var writeRx = new Regex($@"\b{Regex.Escape(name)}\s*=", RegexOptions.Compiled);
            string[] consumerSymbols = SpecConsumerAliases.TryGetValue(name, out string[]? aliases)
                ? [name, .. aliases]
                : [name];
            Regex[] consumerRegexes = consumerSymbols
                .Select(sym => new Regex($@"\b{Regex.Escape(sym)}\b", RegexOptions.Compiled))
                .ToArray();

            bool hasWrite = fileContents.Any(kv =>
                !kv.Key.Equals("ContractRunState.cs", StringComparison.OrdinalIgnoreCase) &&
                writeRx.IsMatch(kv.Value));

            // 必須在定義／快照搬運檔之外的實際邏輯或 UI 檔至少出現 1 次，避免「算完沒人讀」的幽靈欄位
            bool hasRuntimeConsumer = fileContents.Any(kv =>
                !kv.Key.Equals("ContractDefinitions.cs", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("ContractRunState.cs", StringComparison.OrdinalIgnoreCase) &&
                !kv.Key.Equals("SamiDlcSystem.cs", StringComparison.OrdinalIgnoreCase) &&
                consumerRegexes.Any(rx => rx.IsMatch(kv.Value)));

            if (!hasWrite && !LegacyZeroRegressionFields.Contains(name))
            {
                unwrittten.Add(name);
            }

            if (!hasRuntimeConsumer)
            {
                unconsumed.Add(name);
            }
        }

        Assert.True(
            unwrittten.Count == 0 && unconsumed.Count == 0,
            $"ContractEffectSpec 存在只寫不讀或未使用欄位：\n" +
            $"  未寫入 ({unwrittten.Count}): {string.Join(", ", unwrittten)}\n" +
            $"  無實戰讀取點 ({unconsumed.Count}): {string.Join(", ", unconsumed)}");
    }

    [Fact]
    public void AlterVariants_MustAddExtraStatsOnTopOfBaseContract()
    {
        // 1. 神經損傷異格：I 階原 8 傷 / 0 弱 → 異格應為 14 傷 / 1 弱 / 1 脆；II 階原 14 傷 / 1 弱 → 異格應為 20 傷 / 2 弱 / 1 脆
        var nervous1 = CreateAlterState("nervous_impairment_1", "nervous_impairment");
        Assert.Equal(14, nervous1.NervousImpairmentBurstDamage);
        Assert.Equal(1, nervous1.NervousImpairmentBurstWeak);
        Assert.Equal(1, nervous1.NervousImpairmentBurstFrail);

        var nervous2 = CreateAlterState("nervous_impairment_2", "nervous_impairment");
        Assert.Equal(20, nervous2.NervousImpairmentBurstDamage);
        Assert.Equal(2, nervous2.NervousImpairmentBurstWeak);
        Assert.Equal(1, nervous2.NervousImpairmentBurstFrail);

        // 2. 高能源石蟲異格：I 階 6+6=12，II 階 10+6=16
        var slug1 = CreateAlterState("volatile_slug_1", "volatile_slug");
        Assert.Equal(12, slug1.VolatileSlugDeathDamage);

        var slug2 = CreateAlterState("volatile_slug_2", "volatile_slug");
        Assert.Equal(16, slug2.VolatileSlugDeathDamage);

        // 3. 薩卡茲哨兵異格：I 階力 2+2=4、甲 6+6=12；II 階力 4+2=6、甲 10+6=16
        var sentinel1 = CreateAlterState("sarkaz_sentinel_1", "sarkaz_sentinel");
        Assert.Equal(4, sentinel1.SarkazSentinelStrength);
        Assert.Equal(12, sentinel1.SarkazSentinelBlock);

        var sentinel2 = CreateAlterState("sarkaz_sentinel_2", "sarkaz_sentinel");
        Assert.Equal(6, sentinel2.SarkazSentinelStrength);
        Assert.Equal(16, sentinel2.SarkazSentinelBlock);

        // 4. 偏折力場異格：基礎與多人加層須疊加
        var baseDeflection = new ContractRunState { SelectedTagIds = ["deflection_field_1"] };
        var alterDeflection = CreateAlterState("deflection_field_1", "deflection_field");
        Assert.Equal(baseDeflection.DeflectionFieldBaseStacks + 3, alterDeflection.DeflectionFieldBaseStacks);
        Assert.Equal(baseDeflection.DeflectionFieldPerExtraPlayer + 2, alterDeflection.DeflectionFieldPerExtraPlayer);

        // 5. 高能源石蟲不可同時放進 EnemyStartPowers（避免召喚物雙倍套用、開場漏異格）
        Assert.True(ContractCatalog.TryGet("volatile_slug_1", out ContractDefinition vs1));
        Assert.True(ContractCatalog.TryGet("volatile_slug_2", out ContractDefinition vs2));
        Assert.DoesNotContain(vs1.Effects.EnemyStartPowers, p => p.PowerType == typeof(VolatileSlugPower));
        Assert.DoesNotContain(vs2.Effects.EnemyStartPowers, p => p.PowerType == typeof(VolatileSlugPower));
    }

    [Fact]
    public void EdgeCases_ConvergenceHpFloor_DrawPenaltyFloor_AndLongingPending()
    {
        // 趨同性消耗保底 10 歸還驗證：14 扣 7 僅實扣 4 → 10；歸還只補 4 → 14（絕不倒賺變 17）
        (int nextAfterDeduct, int actualLoss, int delta1) = SamiCollapseEngine.ComputeConvergenceHpAdjustment(14, 0, 7);
        Assert.Equal(10, nextAfterDeduct);
        Assert.Equal(4, actualLoss);
        Assert.Equal(-4, delta1);

        (int nextAfterRestore, int remainingLoss, int delta2) = SamiCollapseEngine.ComputeConvergenceHpAdjustment(10, actualLoss, 0);
        Assert.Equal(14, nextAfterRestore);
        Assert.Equal(0, remainingLoss);
        Assert.Equal(4, delta2);

        // 抽牌懲罰下限保底不可把原本只抽 1 張反向加抽成 3 張
        Assert.Equal(1m, DifficultyMath.ApplyDrawPenaltyWithFloor(1m, 1, 3m));
        Assert.Equal(3m, DifficultyMath.ApplyDrawPenaltyWithFloor(3m, 1, 3m));
        Assert.Equal(3m, DifficultyMath.ApplyDrawPenaltyWithFloor(4m, 2, 3m));
        Assert.Equal(4m, DifficultyMath.ApplyDrawPenaltyWithFloor(5m, 1, 3m));

        // 密文板「憧憬」：戰後消耗次數後仍保留 LongingGoldDoublePending 旗標供領取戰利品金幣翻倍
        var sami = new SamiRunState { Enabled = true };
        sami.ActiveFoldartalBuffCharges["totem_g_e5"] = 1;
        bool wasActive = SamiCollapseEngine.HasActiveFoldartalEffect(sami, "totem_g_e5", out _);
        Assert.True(wasActive);
        sami.LongingGoldDoublePending = wasActive;
        SamiCollapseEngine.ConsumeBattleFoldartalCharges(sami);
        Assert.False(SamiCollapseEngine.HasActiveFoldartalEffect(sami, "totem_g_e5", out _));
        Assert.True(sami.LongingGoldDoublePending);
    }

    [Fact]
    public void RadiantKazimierz_FirstTurnAttackBonusMustApplyAtFullHp()
    {
        CollectibleAggregate kazimierz = CollectibleCatalog.Aggregate(["radiant_kazimierz"]);

        // 滿血（80 / 80）第 1 回合必須吃到 +40% 攻擊（不可與國王的新槍共用壓血判斷）
        decimal fullHpRound1 = kazimierz.CalculateAttackMultiplier(
            roundNumber: 1,
            currentHp: 80,
            maxHp: 80,
            currentGold: 0,
            signedContractCount: 0,
            targetHasBlock: false,
            skillBoostReady: false,
            oldFanStacks: 0);

        Assert.Equal(1.40m, fullHpRound1);

        // 第 2 回合不應再觸發第 1 回合加成
        decimal fullHpRound2 = kazimierz.CalculateAttackMultiplier(
            roundNumber: 2,
            currentHp: 80,
            maxHp: 80,
            currentGold: 0,
            signedContractCount: 0,
            targetHasBlock: false,
            skillBoostReady: false,
            oldFanStacks: 0);

        Assert.Equal(1.00m, fullHpRound2);

        // 對照驗證：國王的新槍仍維持「必須壓血 ≤ 50%」才生效
        CollectibleAggregate kingLance = CollectibleCatalog.Aggregate(["king_new_lance"]);
        decimal kingFullHp = kingLance.CalculateAttackMultiplier(
            roundNumber: 1, currentHp: 80, maxHp: 80, currentGold: 0,
            signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);
        decimal kingLowHp = kingLance.CalculateAttackMultiplier(
            roundNumber: 1, currentHp: 40, maxHp: 80, currentGold: 0,
            signedContractCount: 0, targetHasBlock: false, skillBoostReady: false, oldFanStacks: 0);

        Assert.Equal(1.00m, kingFullHp);
        Assert.Equal(1.40m, kingLowHp);
    }

    [Fact]
    public void CollectibleClaims_MustBeIdempotentAndRespectQuota()
    {
        // 無任何可用額度時，不可接受領取且不可增加已領次數
        var noQuotaState = new ContractRunState();
        bool addedWithoutQuota = noQuotaState.TryRecordPlayerCollectible(1001UL, "radiant_kazimierz");
        Assert.False(addedWithoutQuota);
        Assert.Equal(0, noQuotaState.PlayerCollectibleClaimedCount.GetValueOrDefault(ContractRunState.PlayerKey(1001UL)));
        Assert.Empty(noQuotaState.GetPlayerCollectibleIds(1001UL));

        // 給予 2 次額度後，同一藏品重複送兩次（模擬連線重送），只能消耗 1 次額度
        var quotaState = new ContractRunState { BonusCollectiblePicks = 2 };
        Assert.True(quotaState.TryRecordPlayerCollectible(1001UL, "radiant_kazimierz", expectedPickIndex: 0));
        Assert.False(quotaState.TryRecordPlayerCollectible(1001UL, "radiant_kazimierz", expectedPickIndex: 0));
        Assert.False(quotaState.TryRecordPlayerCollectible(1001UL, "king_new_lance", expectedPickIndex: 0)); // 過期 PickIndex 拒絕

        Assert.Equal(1, quotaState.PlayerCollectibleClaimedCount[ContractRunState.PlayerKey(1001UL)]);
        Assert.Equal(1, quotaState.GetPendingCollectiblePicks(1001UL));

        // 房主端驗證發送者身份與確定性三選一清單
        Assert.True(ContractMultiplayerSync.IsValidSenderForClaimedPlayer(1001UL, 1001UL, isHostIngest: true));
        Assert.False(ContractMultiplayerSync.IsValidSenderForClaimedPlayer(2002UL, 1001UL, isHostIngest: true));
        Assert.False(ContractMultiplayerSync.IsValidSenderForClaimedPlayer(0UL, 1001UL, isHostIngest: true));

        int offerSeed = DeterministicHash.Combine("SEED_VERIFY", "collectible_offer", 1001UL, 1);
        List<string> expectedOffers = CollectibleCatalog.RollOffers(quotaState.GetPlayerCollectibleIds(1001UL), new Random(offerSeed), 3, false);
        Assert.NotEmpty(expectedOffers);
        Assert.True(ContractMultiplayerSync.IsCollectibleInDeterministicOffer(quotaState, "SEED_VERIFY", 1001UL, 1, expectedOffers[0]));
        Assert.False(ContractMultiplayerSync.IsCollectibleInDeterministicOffer(quotaState, "SEED_VERIFY", 1001UL, 1, "not_a_real_collectible"));
    }

    [Fact]
    public void SourceGuardrail_BossLaunchMustNotResetGuardFlagViaCloseActive()
    {
        string abyssCode = File.ReadAllText(Path.Combine(RepoRoot, "AbyssProtocolRouletteOverlay.cs"));
        Assert.Contains("CloseActive(resetLaunchState: false);", abyssCode, StringComparison.Ordinal);

        string samiCode = File.ReadAllText(Path.Combine(RepoRoot, "SamiWillBossEncounter.cs"));
        Assert.Contains("CloseActive(resetLaunchState: false);", samiCode, StringComparison.Ordinal);

        // 薩米的意志 Boss 遭遇戰必須維持 ShouldGiveRewards => true，否則戰勝後會走 ProceedWithoutRewards 只開地圖而不進勝利結算
        Assert.DoesNotContain("public override bool ShouldGiveRewards => false;", samiCode, StringComparison.Ordinal);
        Assert.Contains("public override bool ShouldGiveRewards => true;", samiCode, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceGuardrail_TryGetStateMustNotCallNormalizeOnRead()
    {
        string entryCode = File.ReadAllText(Path.Combine(RepoRoot, "Entry.cs"));
        Match match = Regex.Match(
            entryCode,
            @"public static bool TryGetContractState\b[\s\S]*?(?=\n    public static|\n\})",
            RegexOptions.Multiline);

        Assert.True(match.Success, "找不到 Entry.TryGetContractState 方法。");
        Assert.DoesNotContain("Normalize()", match.Value, StringComparison.Ordinal);

        Match cfgMatch = Regex.Match(
            entryCode,
            @"public static bool TryGetRunConfig\b[\s\S]*?(?=\n    public static|\n\})",
            RegexOptions.Multiline);
        Assert.True(cfgMatch.Success, "找不到 Entry.TryGetRunConfig 方法。");
        Assert.DoesNotContain("Normalize()", cfgMatch.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void RewardGrantScope_NestedOverlapMustStayActiveUntilAllScopesDispose()
    {
        Assert.False(ContractRewardExecutor.IsGrantingReward);
        using (IDisposable outer = ContractRewardExecutor.BeginRewardGrantScope())
        {
            Assert.True(ContractRewardExecutor.IsGrantingReward);
            using (IDisposable inner = ContractRewardExecutor.BeginRewardGrantScope())
            {
                Assert.True(ContractRewardExecutor.IsGrantingReward);
                // 重複 Dispose 同一個 scope 不可多扣計數
                inner.Dispose();
                Assert.True(ContractRewardExecutor.IsGrantingReward);
            }

            // 內層結束後，外層尚未結束時仍須保持 true
            Assert.True(ContractRewardExecutor.IsGrantingReward);
        }

        Assert.False(ContractRewardExecutor.IsGrantingReward);
    }

    [Fact]
    public void SourceGuardrail_NoHarmonyFinalizerOnAsyncAttackExecuteInternal()
    {
        var patchBlockRx = new Regex(
            @"\[HarmonyPatch\([^\]]*ExecuteInternal[^\]]*\)\][\s\S]*?(?=\n///|\n\[HarmonyPatch|\z)",
            RegexOptions.Compiled);
        var finalizerRx = new Regex(@"(\[HarmonyFinalizer\]|\bvoid\s+Finalizer\s*\(|\bException\??\s+Finalizer\s*\()", RegexOptions.Compiled);
        var violations = new List<string>();

        foreach (string file in GetModSourceFiles())
        {
            string code = File.ReadAllText(file);
            foreach (Match m in patchBlockRx.Matches(code))
            {
                if (finalizerRx.IsMatch(m.Value))
                {
                    violations.Add(Path.GetFileName(file));
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "禁止對 async 方法 AttackCommand.ExecuteInternal 使用 Harmony Finalizer（會在第一個 await 就提前執行）：" +
            string.Join(", ", violations));
    }

    [Fact]
    public void SourceGuardrail_NoEmptyCatchBlocksInModSource()
    {
        var emptyCatchRx = new Regex(@"catch\s*(\([^)]*\))?\s*\{\s*\}", RegexOptions.Compiled);
        var violations = new List<string>();

        foreach (string file in GetModSourceFiles())
        {
            string code = File.ReadAllText(file);
            foreach (Match m in emptyCatchRx.Matches(code))
            {
                int line = code.Take(m.Index).Count(c => c == '\n') + 1;
                violations.Add($"{Path.GetFileName(file)}:{line}");
            }
        }

        Assert.True(
            violations.Count == 0,
            $"正式程式碼禁止空的 catch 區塊（至少應記錄警告日誌），發現 {violations.Count} 處：\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void VersionSingleSource_ManifestAssemblyHtmlAndRitsuLibMustAlign()
    {
        string expectedVersion = Entry.Version;
        Assert.False(string.IsNullOrWhiteSpace(expectedVersion));

        // 1. mod_manifest.json 版本與 RitsuLib 最低版本對齊
        string manifestPath = Path.Combine(RepoRoot, "mod_manifest.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        string? manifestVersion = doc.RootElement.GetProperty("version").GetString();
        Assert.Equal(expectedVersion, manifestVersion);

        string? ritsuMin = null;
        foreach (JsonElement dep in doc.RootElement.GetProperty("dependencies").EnumerateArray())
        {
            if (string.Equals(dep.GetProperty("id").GetString(), "STS2-RitsuLib", StringComparison.OrdinalIgnoreCase))
            {
                ritsuMin = dep.GetProperty("min_version").GetString();
            }
        }

        Assert.NotNull(ritsuMin);
        Assert.True(
            Version.Parse(ritsuMin!) >= new Version(0, 6, 28),
            $"mod_manifest.json 宣告 RitsuLib min_version={ritsuMin}，但 DLL 依 0.6.28 編譯，應對齊至 >= 0.6.28。");

        // 2. ActDifficultyScaler.csproj 組件版本號需與 Entry.Version 對齊
        string csprojText = File.ReadAllText(Path.Combine(RepoRoot, "ActDifficultyScaler.csproj"));
        Match csprojVer = Regex.Match(csprojText, @"<Version>([^<]+)</Version>");
        Assert.True(csprojVer.Success, "ActDifficultyScaler.csproj 缺少 <Version> 屬性（目前組件會預設為 1.0.0.0）。");
        Assert.Equal(expectedVersion, csprojVer.Groups[1].Value.Trim());

        // 3. 離線圖鑑 HTML 版本須一致
        string htmlPath = Path.Combine(RepoRoot, "危機合約尖塔行動_詞條圖鑑.html");
        if (File.Exists(htmlPath))
        {
            string html = File.ReadAllText(htmlPath);
            Assert.Contains($"v{expectedVersion}", html, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static ContractRunState CreateAlterState(string tagId, string familyId)
    {
        var state = new ContractRunState
        {
            SelectedTagIds = [tagId],
            Sami = new SamiRunState
            {
                Enabled = true,
                SignedAlterFamilyIds = [familyId]
            }
        };
        state.Normalize();
        return state;
    }

    private static string[] GetModSourceFiles() =>
        Directory.GetFiles(RepoRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
                !path.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "ActDifficultyScaler.csproj")))
            {
                return dir;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new InvalidOperationException("找不到 ActDifficultyScaler.csproj 根目錄。");
    }
}
