using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 4 層：千次抽卡隨機模擬驗證，並自動產出可讀的《平衡模擬報表 (BALANCE_REPORT.md)》。
/// </summary>
public sealed class Layer4_MonteCarloAndBalanceReportTests
{
    private readonly ITestOutputHelper _output;

    public Layer4_MonteCarloAndBalanceReportTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(false)] // 單人模式 1000 局模擬
    [InlineData(true)]  // 多人模式 1000 局模擬
    public void RollOfferFamilyIds_1000SimulatedRuns_PreserveAllInvariants(bool isMultiplayer)
    {
        var rng = new Random(isMultiplayer ? 20261229 : 19990101);
        int multiplayerOffersSeen = 0;
        int apexOffersSeen = 0;

        for (int run = 0; run < 1000; run++)
        {
            var selectedTags = new List<string>();
            var selectedFamilies = new HashSet<string>(StringComparer.Ordinal);
            int signedApex = 0;

            // 每局模擬經歷 8 次合約三選一里程碑
            for (int step = 0; step < 8; step++)
            {
                List<string> offers = ContractCatalog.RollOfferFamilyIds(selectedTags, rng, isMultiplayer, count: 3);

                Assert.NotEmpty(offers);
                Assert.True(offers.Count <= 3);
                Assert.Equal(offers.Count, offers.Distinct(StringComparer.Ordinal).Count());

                int apexInThisOffer = 0;
                for (int idx = 0; idx < offers.Count; idx++)
                {
                    string fid = offers[idx];
                    Assert.True(ContractCatalog.TryGetFamily(fid, out ContractFamily fam));
                    Assert.DoesNotContain(fid, selectedFamilies);

                    if (!isMultiplayer)
                    {
                        Assert.False(fam.MultiplayerOnly, $"單人模式不應抽出多人專屬詞條：{fid}");
                    }
                    else if (fam.MultiplayerOnly)
                    {
                        multiplayerOffersSeen++;
                    }

                    if (fam.IsApex)
                    {
                        apexInThisOffer++;
                        apexOffersSeen++;
                        // 終極協議若抽中必須排在最右側壓軸
                        Assert.Equal(offers.Count - 1, idx);
                    }
                }

                Assert.True(apexInThisOffer <= 1, "單次三選一不應同時出現 2 個以上終極協議");
                if (signedApex >= ContractCatalog.MaxApexPerRun)
                {
                    Assert.Equal(0, apexInThisOffer);
                }

                // 模擬玩家隨機挑選其中一張詞條家族與隨機等級
                string pickedFamilyId = offers[rng.Next(offers.Count)];
                ContractCatalog.TryGetFamily(pickedFamilyId, out ContractFamily pickedFam);
                ContractDefinition pickedTier = pickedFam.Tiers[rng.Next(pickedFam.Tiers.Count)];

                selectedTags.Add(pickedTier.Id);
                selectedFamilies.Add(pickedFamilyId);
                if (pickedFam.IsApex)
                {
                    signedApex++;
                }
            }

            Assert.True(signedApex <= ContractCatalog.MaxApexPerRun);
        }

        Assert.True(apexOffersSeen > 0, "千次模擬中應有出現終極協議");
        if (isMultiplayer)
        {
            Assert.True(multiplayerOffersSeen > 0, "多人千次模擬中應有出現多人專屬詞條");
        }
    }

    [Fact]
    public void GenerateBalanceSimulationReport_WritesReadableMarkdownSummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 危機合約：尖塔行動 — 自動化平衡模擬報表");
        sb.AppendLine();
        sb.AppendLine($"> 產出時間：{DateTime.Now:yyyy-MM-dd HH:mm:ss}｜詞條家族數：**{ContractCatalog.Families.Count}**（共 **{ContractCatalog.All.Count}** 個等級）｜支援合約：**{SupportContractCatalog.All.Count}** 項");
        sb.AppendLine();

        // 1. 分類統計
        sb.AppendLine("## 1. 詞條規模分布");
        sb.AppendLine("| 分類 | 家族數 | 總等級數 | 最高單項風險 |");
        sb.AppendLine("|---|---:|---:|---:|");
        foreach (ContractCategory cat in Enum.GetValues<ContractCategory>())
        {
            var fams = ContractCatalog.Families.Where(f => f.Category == cat).ToList();
            int tierCount = fams.Sum(f => f.Tiers.Count);
            int maxRisk = fams.SelectMany(f => f.Tiers).Select(t => t.RiskLevel).DefaultIfEmpty(0).Max();
            sb.AppendLine($"| {cat} | {fams.Count} | {tierCount} | Lv.{maxRisk} |");
        }
        sb.AppendLine();

        // 2. 標準動態配置第 1~5 幕數值曲線（基準：血 +20% / 攻 +15% / 擋 +15%，攻上限 180%，單下上限 45）
        var stdConfig = new DifficultyRunConfig
        {
            HpBonusBp = 2000,
            AttackBonusBp = 1500,
            BlockBonusBp = 1500,
            AttackMaxMultiplierBp = 18000,
            AttackMaxSingleHitDamage = 45
        };

        sb.AppendLine("## 2. 標準章節動態曲線（初始設定：血 +20% / 攻 +15% / 擋 +15%，攻上限 180%）");
        sb.AppendLine("| 幕數 | 血量倍率 | 攻擊倍率 | 格擋倍率 | 小怪 (50 HP) | 菁英 (140 HP) | Boss (300 HP) | 原傷 12 → 實際傷害 |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        for (int act = 0; act <= 4; act++)
        {
            decimal hpM = stdConfig.GetHpMultiplier(act);
            decimal atkM = stdConfig.GetAttackMultiplier(act);
            decimal blkM = stdConfig.GetBlockMultiplier(act);
            int mobHp = DifficultyMath.ScaleHpRound(50, hpM);
            int eliteHp = DifficultyMath.ScaleHpRound(140, hpM);
            int bossHp = DifficultyMath.ScaleHpRound(300, hpM);
            int dmg12 = (int)DifficultyMath.RoundAwayFromZero(12m * atkM);
            string capMark = stdConfig.IsAttackMultiplierCapped(act) ? " (封頂)" : "";
            sb.AppendLine($"| 第 {act + 1} 幕 | {hpM * 100m:0.#}% | {atkM * 100m:0.#}%{capMark} | {blkM * 100m:0.#}% | {mobHp} | {eliteHp} | {bossHp} | {dmg12} |");
        }
        sb.AppendLine();

        // 3. 典型風險組合壓力模擬（輕度 / 中度 / 高壓 4 人）
        sb.AppendLine("## 3. 典型危機組合壓力模擬（以第 3 幕為基準）");
        sb.AppendLine("| 模擬情境 | 危機等級 | 敵方血量倍率 | 敵方攻擊倍率 | 15 原傷實傷 | 4 人集火單下(獵殺) | 通關預估分數 / 評級 | 警戒標記 |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---|---|");

        var scenarios = new (string Name, string[] Tags, int Floors, int Players)[]
        {
            ("輕度挑戰（單人）", ["enemy_hp_1", "enemy_atk_1", "enemy_regen_block_1"], 35, 1),
            ("中度挑戰（雙人）", ["enemy_hp_2", "enemy_atk_2", "enemy_regen_block_2", "mp_focus_hunt_1"], 45, 2),
            ("高壓四人（含火與鋼終極協議）", ["apex_fire_and_steel_3", "enemy_hp_2", "enemy_atk_2", "enemy_regen_block_2", "mp_focus_hunt_2", "mp_death_frenzy_1"], 50, 4)
        };

        foreach (var sc in scenarios)
        {
            foreach (string tagId in sc.Tags)
            {
                Assert.True(ContractCatalog.TryGet(tagId, out _), $"模擬情境使用了無效詞條 ID：{tagId}");
            }

            var st = new ContractRunState { SelectedTagIds = [.. sc.Tags] };
            st.Normalize();

            decimal hpM = stdConfig.GetHpMultiplier(2, st.ExtraEnemyHpBonusFraction);
            decimal atkM = stdConfig.GetAttackMultiplier(2, st.ExtraEnemyAttackBonusFraction);
            int dmg15 = (int)DifficultyMath.RoundAwayFromZero(15m * atkM);

            string huntDmgStr = "-";
            int effectiveSingleHit = dmg15;
            if (st.HasFocusHunt && sc.Players >= 2)
            {
                decimal huntMult = atkM * sc.Players * st.FocusHuntDamageMultiplier;
                int rawHunt = (int)DifficultyMath.RoundAwayFromZero(15m * huntMult);
                int cap = stdConfig.AttackMaxSingleHitDamage * sc.Players;
                effectiveSingleHit = Math.Min(rawHunt, cap);
                huntDmgStr = $"{effectiveSingleHit} (上限 {cap})";
            }

            ContractScoreBreakdown score = ContractScoring.Calculate(stdConfig, st, sc.Floors, isVictory: true);
            string alert = effectiveSingleHit >= 75 ? "⚠️ 單下偏痛" : "✅ 正常區間";
            sb.AppendLine($"| {sc.Name} | Risk {st.TotalRiskLevel} | {hpM * 100m:0.#}% | {atkM * 100m:0.#}% | {dmg15} | {huntDmgStr} | {score.FinalScore} ({score.Grade}) | {alert} |");
        }
        sb.AppendLine();

        // 4. 每回合敵方護甲衰減表（模擬 4 人聯機、基礎 8 甲 × 4 人 = 32 甲）
        sb.AppendLine("## 4. 敵方每回合護甲衰減曲線（模擬 4 人聯機、基礎每回合 8 甲）");
        sb.AppendLine("| 生效次數 | 衰減倍率 | 單人每回合獲甲 | 4 人聯機每回合獲甲 |");
        sb.AppendLine("|---|---:|---:|---:|");
        for (int turn = 0; turn < 6; turn++)
        {
            decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(turn);
            decimal b1 = Math.Max(1m, DifficultyMath.RoundAwayFromZero(8m * 1 * decay));
            decimal b4 = Math.Max(1m, DifficultyMath.RoundAwayFromZero(8m * 4 * decay));
            sb.AppendLine($"| 第 {turn + 1} 次 | {decay * 100m:0}% | {b1} | {b4} |");
        }
        sb.AppendLine();

        // 5. 集成戰略收藏品正回饋倍率模擬
        sb.AppendLine($"## 5. 集成戰略收藏品正回饋模擬（共 {CollectibleCatalog.All.Count} 件經典藏品 · 每滿 {CollectibleCatalog.RiskPerCollectible} 危機點數三選一）");
        sb.AppendLine("| 藏品構築情境 | 玩家攻擊倍率 | 玩家格擋倍率 | 額外能量上限 | 商店價格倍率 |");
        sb.AppendLine("|---|---:|---:|---:|---:|");

        var colScenarios = new (string Name, string[] Ids, int Gold, int Contracts, int Round, bool LowHp, bool TargetBlocked, bool SkillReady)[]
        {
            ("開荒初期（折戟＋支柱）", ["broken_halberd", "pillar_aegis"], 120, 2, 2, false, false, false),
            ("中盤反盾爆發（裂岩＋綠葉菜＋研究資料）", ["hand_of_crushing", "canned_greens", "originium_research"], 250, 5, 2, false, true, true),
            ("富豪天胡（金酒之杯 500 金＋鏽蝕鐵鎚）", ["golden_chalice", "rusted_hammer"], 500, 6, 2, false, false, false),
            ("👑 國王套 2 件（滿血 80/80 · 未啟動）", ["king_new_lance", "king_extension"], 200, 6, 1, false, false, false),
            ("👑 國王套 2 件（壓血 35/80 · ≤50% 啟動）", ["king_new_lance", "king_extension"], 200, 6, 1, true, false, false)
        };

        foreach (var cs in colScenarios)
        {
            CollectibleAggregate agg = CollectibleCatalog.Aggregate(cs.Ids);
            int curHp = cs.LowHp ? 35 : 80;
            decimal atkM = agg.CalculateAttackMultiplier(cs.Round, curHp, 80, cs.Gold, cs.Contracts, cs.TargetBlocked, cs.SkillReady, 2);
            decimal blkM = agg.CalculateBlockMultiplier(cs.Contracts);
            int energyBonus = agg.GetEffectiveMaxEnergyBonus(curHp, 80);
            sb.AppendLine($"| {cs.Name} | {atkM * 100m:0.#}% | {blkM * 100m:0.#}% | +{energyBonus} | {agg.ShopPriceMultiplier * 100m:0.#}% |");
        }

        string reportPath = Path.Combine(TestRuntimeSetup.ModProjectRoot, "tests", "ActDifficultyScaler.Tests", "BALANCE_REPORT.md");
        File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Assert.True(File.Exists(reportPath));
        _output.WriteLine($"已更新平衡模擬報表：{reportPath}");
    }

    [Fact]
    public void SyncOfflineCodexHtml_UpdatesLatestContractsAndCollectibles()
    {
        string htmlPath = Path.Combine(TestRuntimeSetup.ModProjectRoot, "危機合約尖塔行動_詞條圖鑑.html");
        Assert.True(File.Exists(htmlPath), $"找不到離線詞條圖鑑 HTML：{htmlPath}");

        var jsonOpts = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false
        };

        var liveContracts = ContractCatalog.Families.ToDictionary(
            f => f.FamilyId,
            f => new
            {
                summary = f.Summary,
                originKind = f.OriginKind.ToString(),
                originLabel = f.OriginLabel,
                tiers = f.Tiers.ToDictionary(
                    t => t.Id,
                    t => new
                    {
                        r = t.RiskLevel,
                        pts = t.ScorePoints,
                        desc = t.Description,
                        benefit = t.BenefitSummary ?? string.Empty
                    })
            });

        var collectibles = CollectibleCatalog.All.Select(c => new
        {
            id = c.Id,
            name = c.Name,
            rarity = c.Rarity.ToString(),
            rarityLabel = CollectibleCatalog.GetRarityLabel(c.Rarity),
            catLabel = CollectibleCatalog.GetCategoryLabel(c.Category),
            isKing = c.IsKingPiece,
            lore = c.Lore,
            desc = c.Description,
            reward = c.ImmediateReward is { HasAnyReward: true } ? c.ImmediateReward.FormatSummary() : string.Empty
        }).ToList();

        string liveJson = JsonSerializer.Serialize(liveContracts, jsonOpts);
        string colJson = JsonSerializer.Serialize(collectibles, jsonOpts);

        string html = File.ReadAllText(htmlPath, Encoding.UTF8);
        // 同步單一版本號來源（Entry.Version）至離線圖鑑標題、徽章與狀態欄（保留歷史 PRTS 條目原始版號）
        string curVer = $"v{Entry.Version}";
        html = Regex.Replace(html, @"(<title>危機合約：尖塔行動 )v\d+\.\d+\.\d+", $"$1{curVer}");
        html = Regex.Replace(html, @"(CONTINGENCY CONTRACT: SPIRE // )v\d+\.\d+\.\d+", $"$1{curVer}");
        html = Regex.Replace(html, @"(模組詞條圖鑑 \()v\d+\.\d+\.\d+(\))", $"$1{curVer}$2");
        html = Regex.Replace(html, @"(<div class=""k"">)v\d+\.\d+\.\d+( 已收錄</div>)", $"$1{curVer}$2");
        html = Regex.Replace(html, @"(✅ 已實作 )v\d+\.\d+\.\d+(</button>)", $"$1{curVer}$2");
        html = Regex.Replace(html, @"(<th>)v\d+\.\d+\.\d+( 狀態</th>)", $"$1{curVer}$2");
        html = Regex.Replace(html, @"(【危機合約：尖塔行動 )v\d+\.\d+\.\d+( 模擬配裝】)", $"$1{curVer}$2");

        html = Regex.Replace(
            html,
            @"// __AUTO_LIVE_CONTRACTS_START__[\s\S]*?// __AUTO_LIVE_CONTRACTS_END__",
            $"// __AUTO_LIVE_CONTRACTS_START__\nconst LIVE_CONTRACTS = {liveJson};\n// __AUTO_LIVE_CONTRACTS_END__");
        html = Regex.Replace(
            html,
            @"// __AUTO_COLLECTIBLES_START__[\s\S]*?// __AUTO_COLLECTIBLES_END__",
            $"// __AUTO_COLLECTIBLES_START__\nconst COLLECTIBLES = {colJson};\n// __AUTO_COLLECTIBLES_END__");

        File.WriteAllText(htmlPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Assert.Contains("golden_chalice", html);
        Assert.Contains("king_new_lance", html);
        Assert.Contains("厚盾牌（基礎 ≥9）", html);
    }
}
