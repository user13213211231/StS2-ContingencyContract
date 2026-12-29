using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Models;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 第 3 層：程式碼靜態防呆掃描（專抓類似 Osty/Pet 誤判、遺漏 [JsonIgnore]、非法 Power 型別等高危漏洞）。
/// </summary>
public sealed class Layer3_CodeGuardrailAndEdgeCaseTests
{
    [Fact]
    public void SerializableStateTypes_AllReadOnlyComputedPropertiesMustHaveJsonIgnore()
    {
        // 防止重演「事件節點序列化 System.Type 導致遊戲卡死」事故
        Type[] persistentTypes =
        [
            typeof(DifficultyRunConfig),
            typeof(DifficultyDefaults),
            typeof(ContractRunState)
        ];

        var violations = new List<string>();
        foreach (Type type in persistentTypes)
        {
            foreach (PropertyInfo prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                bool hasSetter = prop.SetMethod != null && prop.SetMethod.IsPublic;
                bool hasJsonIgnore = prop.GetCustomAttribute<JsonIgnoreAttribute>() != null;

                if (!hasSetter && !hasJsonIgnore)
                {
                    violations.Add($"{type.Name}.{prop.Name} (getter-only 屬性缺少 [JsonIgnore])");
                }

                // 任何型別牽涉 System.Type 都絕不可被序列化
                if (!hasJsonIgnore && ReferencesSystemType(prop.PropertyType))
                {
                    violations.Add($"{type.Name}.{prop.Name} (含 System.Type 參考卻未標 [JsonIgnore])");
                }
            }
        }

        Assert.True(violations.Count == 0, "發現存檔序列化風險：\n" + string.Join("\n", violations));
    }

    [Fact]
    public void AllContractPowerGrants_ReferenceConcretePowerModels()
    {
        foreach (ContractDefinition def in ContractCatalog.All)
        {
            foreach (ContractPowerGrant grant in def.Effects.EnemyStartPowers.Concat(def.Effects.PlayerStartPowers))
            {
                Assert.NotNull(grant.PowerType);
                Assert.True(typeof(PowerModel).IsAssignableFrom(grant.PowerType),
                    $"詞條 {def.Id} 的 {grant.PowerType.FullName} 未繼承 PowerModel");
                Assert.False(grant.PowerType.IsAbstract,
                    $"詞條 {def.Id} 的 {grant.PowerType.Name} 是抽象類別，無法實例化");
                Assert.True(grant.Amount > 0,
                    $"詞條 {def.Id} 的 {grant.PowerType.Name} 層數必須大於 0");
            }
        }
    }

    [Fact]
    public void CriticalPlayerHooks_MustExcludePlayerPetsLikeOsty()
    {
        // 針對亡靈法師骨僕 Osty 等玩家側召喚物 (Pet) 寫成強制防呆守衛：
        // 檢查特定高危事件函式內絕不可單純用 Side == CombatSide.Player 而忘記檢查 IsPlayer / IsPet
        string combatModelPath = Path.Combine(TestRuntimeSetup.ModProjectRoot, "DifficultyCombatModel.cs");
        string combatModelSrc = File.ReadAllText(combatModelPath);

        string afterDeathBody = ExtractMethodBlock(combatModelSrc, "public override async Task AfterDeath(");
        Assert.Contains("!creature.IsPlayer", afterDeathBody);
        Assert.Contains("creature.IsPet", afterDeathBody);
        Assert.Contains("PlayerCreatures.Contains(creature)", afterDeathBody);

        string afterDamageBody = ExtractMethodBlock(combatModelSrc, "public override async Task AfterDamageReceived(");
        Assert.Contains("!target.IsPlayer", afterDamageBody);
        Assert.Contains("target.IsPet", afterDamageBody);

        string customPowersPath = Path.Combine(TestRuntimeSetup.ModProjectRoot, "CustomPowers.cs");
        string customPowersSrc = File.ReadAllText(customPowersPath);

        string blockTransferBlock = ExtractSectionAfter(customPowersSrc, "internal static class TeammateBlockTransferPatch", 900);
        Assert.Contains("!creature.IsPlayer", blockTransferBlock);
        Assert.Contains("creature.IsPet", blockTransferBlock);
    }

    [Fact]
    public void NoHardcodedPersonalPathsInSourceCode()
    {
        // 防止個人使用者路徑誤寫入公開開源程式碼
        string[] sourceFiles = Directory.GetFiles(TestRuntimeSetup.ModProjectRoot, "*.cs", SearchOption.TopDirectoryOnly);
        var regex = new Regex(@"C:\\Users\\[^\\]+\\", RegexOptions.IgnoreCase);

        foreach (string file in sourceFiles)
        {
            string text = File.ReadAllText(file);
            Assert.False(regex.IsMatch(text), $"原始碼含有本機個人路徑：{Path.GetFileName(file)}");
        }
    }

    private static bool ReferencesSystemType(Type t)
    {
        if (t == typeof(Type)) return true;
        if (t.IsGenericType)
        {
            return t.GetGenericArguments().Any(ReferencesSystemType);
        }

        return false;
    }

    private static string ExtractMethodBlock(string source, string signaturePrefix)
    {
        int start = source.IndexOf(signaturePrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, $"找不到函式簽名：{signaturePrefix}");
        int end = Math.Min(source.Length, start + 2400);
        return source[start..end];
    }

    private static string ExtractSectionAfter(string source, string marker, int length)
    {
        int start = source.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"找不到標記：{marker}");
        int end = Math.Min(source.Length, start + length);
        return source[start..end];
    }
}
