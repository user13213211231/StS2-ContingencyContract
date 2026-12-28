using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace ActDifficultyScaler.Tests;

/// <summary>
/// 測試環境初始化器：
/// 1. 在測試執行前註冊組件解析器，自動從本機《殺戮尖塔 2》與 RitsuLib 目錄載入非複製的遊戲 DLL。
/// 2. 提供專案根目錄路徑，供靜態資源檢查、翻譯檔驗證與程式碼防呆掃描使用。
/// </summary>
internal static class TestRuntimeSetup
{
    private static int _initialized;

    public static string ModProjectRoot => GetMetadata("ModProjectRoot");
    public static string Sts2DataDir => GetMetadata("Sts2DataDir");
    public static string RitsuLibDir => GetMetadata("RitsuLibDir");
    public static string RitsuLibReferenceTarget => GetMetadata("RitsuLibReferenceTarget");

    [ModuleInitializer]
    internal static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
        {
            return;
        }

        string[] searchDirs = BuildSearchDirectories();
        AssemblyLoadContext.Default.Resolving += (_, assemblyName) =>
        {
            string? simpleName = assemblyName.Name;
            if (string.IsNullOrWhiteSpace(simpleName))
            {
                return null;
            }

            foreach (string dir in searchDirs)
            {
                string candidate = Path.Combine(dir, $"{simpleName}.dll");
                if (File.Exists(candidate))
                {
                    return AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
                }
            }

            return null;
        };
    }

    private static string[] BuildSearchDirectories()
    {
        var dirs = new List<string>();
        AddIfExists(dirs, Sts2DataDir);
        AddIfExists(dirs, Path.Combine(RitsuLibDir, "compat", RitsuLibReferenceTarget));
        AddIfExists(dirs, RitsuLibDir);
        return dirs.ToArray();
    }

    private static void AddIfExists(List<string> dirs, string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            dirs.Add(path);
        }
    }

    private static string GetMetadata(string key)
    {
        Assembly asm = typeof(TestRuntimeSetup).Assembly;
        return asm.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.Ordinal))
            ?.Value ?? string.Empty;
    }
}
