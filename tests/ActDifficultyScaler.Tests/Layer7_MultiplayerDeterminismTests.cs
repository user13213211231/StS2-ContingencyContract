using System.Text.RegularExpressions;
using Xunit;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 驗證多人聯機確定性（跨進程雜湊一致、無 System.HashCode.Combine 非確定性種子殘留）。
/// </summary>
public sealed class Layer7_MultiplayerDeterminismTests
{
    [Fact]
    public void DeterministicHash_ProducesStableCrossProcessValues()
    {
        int h1 = DeterministicHash.Combine("F3NR15TMC76T", "apex_mecha_overload_3", 7, 76561199869800587UL);
        int h2 = DeterministicHash.Combine("F3NR15TMC76T", "apex_mecha_overload_3", 7, 76561199869800587UL);
        int hDifferent = DeterministicHash.Combine("F3NR15TMC76T", "apex_mecha_overload_3", 7, 76561198787759770UL);

        Assert.Equal(h1, h2);
        Assert.NotEqual(h1, hDifferent);

        // 驗證非負變體永不回傳負數（避免 Math.Abs(int.MinValue) 溢位）
        int nonNeg = DeterministicHash.CombineNonNegative("F3NR15TMC76T", 42, 76561199869800587UL, "anma");
        Assert.True(nonNeg >= 0);

        // 驗證同種子 new Random(h1) 產出完全一致的序列
        var rngA = new Random(h1);
        var rngB = new Random(h2);
        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(rngA.Next(100), rngB.Next(100));
        }
    }

    [Fact]
    public void SourceCodeGuardrail_NoNonDeterministicHashCodeCombineInModSource()
    {
        string repoRoot = FindRepoRoot();
        string[] csFiles = Directory.GetFiles(repoRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
                !path.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(csFiles);

        var violations = new List<string>();
        var rx = new Regex(@"\bHashCode\.Combine\s*\(", RegexOptions.Compiled);
        foreach (string file in csFiles)
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                if (rx.IsMatch(lines[i]))
                {
                    violations.Add($"{Path.GetFileName(file)}:{i + 1}: {trimmed}");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "禁止在正式模組程式碼中使用跨進程不確定的 HashCode.Combine，請改用 DeterministicHash.Combine：\n" +
            string.Join("\n", violations));
    }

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
