using System.Diagnostics;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 絕境協議（A10+ 終極試煉）純邏輯引擎（供實戰與自動化測試共用）。
/// </summary>
public static class AbyssProtocolEngine
{
    public const int LockedAscensionLevel = 10;
    public const decimal PreBossHealFraction = 0.50m;
    public const decimal AbyssScoreMultiplier = 1.25m;

    /// <summary>
    /// 從尚未簽署的終極協議（Apex）家族中確定性隨機抽出 1 項強制套用（可突破一般模式 2 項上限）。
    /// </summary>
    public static (ContractDefinition? Chosen, List<ContractFamily> Candidates) RollUnsignedApexProtocol(
        IEnumerable<string>? selectedTagIds,
        Random rng)
    {
        var signedFamilies = new HashSet<string>(StringComparer.Ordinal);
        if (selectedTagIds != null)
        {
            foreach (string id in selectedTagIds)
            {
                if (ContractCatalog.TryGet(id, out ContractDefinition def))
                {
                    signedFamilies.Add(def.FamilyId);
                }
            }
        }

        var candidates = ContractCatalog.Families
            .Where(f => f.IsApex && f.Tiers.Count > 0 && !signedFamilies.Contains(f.FamilyId))
            .ToList();

        if (candidates.Count == 0)
        {
            return (null, candidates);
        }

        ContractFamily pickedFamily = candidates[rng.Next(candidates.Count)];
        return (pickedFamily.Tiers[^1], candidates);
    }

    /// <summary>
    /// 構造轉盤橫向長條的格子序列（無相鄰重複，並確保指定落點索引必為中獎的終極協議）。
    /// </summary>
    public static List<ContractFamily> BuildRouletteStrip(
        IReadOnlyList<ContractFamily> candidates,
        ContractFamily winner,
        Random rng,
        int totalSlots = 40,
        int winningIndex = 33)
    {
        int safeTotal = Math.Max(winningIndex + 5, totalSlots);
        var pool = candidates.Count > 0 ? candidates.ToList() : [winner];
        var strip = new List<ContractFamily>(safeTotal);

        for (int i = 0; i < safeTotal; i++)
        {
            if (i == winningIndex)
            {
                strip.Add(winner);
                continue;
            }

            ContractFamily pick;
            if (pool.Count == 1)
            {
                pick = pool[0];
            }
            else
            {
                int guard = 0;
                do
                {
                    pick = pool[rng.Next(pool.Count)];
                    guard++;
                }
                while (guard < 8 &&
                       ((i > 0 && strip[i - 1].FamilyId == pick.FamilyId) ||
                        (i == winningIndex - 1 && pick.FamilyId == winner.FamilyId) ||
                        (i == winningIndex + 1 && pick.FamilyId == winner.FamilyId)));
            }

            strip.Add(pick);
        }

        return strip;
    }

    /// <summary>
    /// 判斷是否為第三方模組註冊的 Boss（命名空間非原版 MegaCrit.Sts2.Core.Models.Encounters）。
    /// </summary>
    public static bool IsModBoss(EncounterModel enc)
    {
        string? ns = enc.GetType().Namespace;
        return string.IsNullOrEmpty(ns) || !ns.StartsWith("MegaCrit.Sts2.Core.Models.Encounters", StringComparison.Ordinal);
    }

    /// <summary>
    /// 收集第 3 隻絕境 Boss 的轉盤候選池：
    /// 第 3 幕未打過的 Boss ＋ 所有模組註冊的 Boss（RoomType.Boss，自動排除已打過與測試/廢棄遭遇）。
    /// </summary>
    public static List<EncounterModel> CollectThirdBossCandidates(RunState runState)
    {
        ActModel currentAct = runState.Act;
        var foughtIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (ActModel act in runState.Acts)
        {
            if (act.BossEncounter != null) foughtIds.Add(act.BossEncounter.Id.ToString());
            if (act.SecondBossEncounter != null) foughtIds.Add(act.SecondBossEncounter.Id.ToString());
        }

        var byId = new Dictionary<string, EncounterModel>(StringComparer.Ordinal);

        // 1. 第 3 幕未打過的所有 Boss（含掛入第 3 幕的模組 Boss）
        foreach (EncounterModel enc in currentAct.AllBossEncounters)
        {
            if (enc == null) continue;
            string id = enc.Id.ToString();
            if (!foughtIds.Contains(id))
            {
                byId[id] = enc;
            }
        }

        // 2. 全域 ModelDb.AllEncounters 中由其他模組註冊的 Boss（RoomType == Boss）
        try
        {
            foreach (EncounterModel enc in ModelDb.AllEncounters)
            {
                if (enc == null || enc.RoomType != RoomType.Boss) continue;
                string typeName = enc.GetType().Name;
                if (typeName.Contains("Mock", StringComparison.OrdinalIgnoreCase) ||
                    typeName.Contains("Deprecated", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!IsModBoss(enc)) continue;

                string id = enc.Id.ToString();
                if (!foughtIds.Contains(id))
                {
                    byId[id] = enc;
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not scan ModelDb.AllEncounters for mod bosses: {ex.Message}");
        }

        // 若候選池為空，回退至全幕未打過的 Boss，最後再回退至當前幕所有 Boss
        if (byId.Count == 0)
        {
            foreach (ActModel act in runState.Acts)
            {
                foreach (EncounterModel enc in act.AllBossEncounters)
                {
                    if (enc == null) continue;
                    string id = enc.Id.ToString();
                    if (!foughtIds.Contains(id))
                    {
                        byId[id] = enc;
                    }
                }
            }
        }

        if (byId.Count == 0)
        {
            foreach (EncounterModel enc in currentAct.AllBossEncounters)
            {
                if (enc != null) byId[enc.Id.ToString()] = enc;
            }
        }

        return byId.Values
            .OrderBy(e => e.Id.ToString(), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 構造 Boss 轉盤橫向長條格子序列（無相鄰重複，並確保指定落點索引必為中獎 Boss）。
    /// </summary>
    public static List<EncounterModel> BuildBossRouletteStrip(
        IReadOnlyList<EncounterModel> candidates,
        EncounterModel winner,
        Random rng,
        int totalSlots = 36,
        int winningIndex = 29)
    {
        int safeTotal = Math.Max(winningIndex + 5, totalSlots);
        var pool = candidates.Count > 0 ? candidates.ToList() : [winner];
        var strip = new List<EncounterModel>(safeTotal);
        string winId = winner.Id.ToString();

        for (int i = 0; i < safeTotal; i++)
        {
            if (i == winningIndex)
            {
                strip.Add(winner);
                continue;
            }

            EncounterModel pick;
            if (pool.Count == 1)
            {
                pick = pool[0];
            }
            else
            {
                int guard = 0;
                do
                {
                    pick = pool[rng.Next(pool.Count)];
                    guard++;
                }
                while (guard < 8 &&
                       ((i > 0 && string.Equals(strip[i - 1].Id.ToString(), pick.Id.ToString(), StringComparison.Ordinal)) ||
                        (i == winningIndex - 1 && string.Equals(pick.Id.ToString(), winId, StringComparison.Ordinal)) ||
                        (i == winningIndex + 1 && string.Equals(pick.Id.ToString(), winId, StringComparison.Ordinal))));
            }

            strip.Add(pick);
        }

        return strip;
    }

    /// <summary>
    /// 為第 3 幕關底追加的第 3 隻 Boss 選出未打過的隨機 Boss（第 3 幕剩餘 Boss ＋ 所有模組 Boss）。
    /// </summary>
    public static EncounterModel? PickThirdBossEncounter(RunState runState)
    {
        List<EncounterModel> pool = CollectThirdBossCandidates(runState);
        if (pool.Count == 0)
        {
            return null;
        }

        int seed = HashCode.Combine(runState.Rng.StringSeed, "abyss_third_boss", runState.CurrentActIndex);
        var rng = new Random(seed);
        return pool[rng.Next(pool.Count)];
    }

    public static EncounterModel? FindBossById(RunState runState, string? bossId)
    {
        if (string.IsNullOrWhiteSpace(bossId)) return null;
        foreach (ActModel act in runState.Acts)
        {
            foreach (EncounterModel enc in act.AllBossEncounters)
            {
                if (enc != null && string.Equals(enc.Id.ToString(), bossId, StringComparison.Ordinal))
                {
                    return enc;
                }
            }
        }

        try
        {
            foreach (EncounterModel enc in ModelDb.AllEncounters)
            {
                if (enc != null && string.Equals(enc.Id.ToString(), bossId, StringComparison.Ordinal))
                {
                    return enc;
                }
            }
        }
        catch { }

        return null;
    }
}

/// <summary>
/// 絕境協議：強制鎖定進階 10（A10）的開局與大廳安全網補丁。
/// </summary>
[HarmonyPatch]
internal static class AbyssAscensionLockPatches
{
    [HarmonyPatch(typeof(RunState), nameof(RunState.CreateForNewRun))]
    [HarmonyPrefix]
    private static void ForceA10OnCreateForNewRun(ref int ascensionLevel)
    {
        if (Entry.IsLobbyAbyssModeEnabled())
        {
            ascensionLevel = AbyssProtocolEngine.LockedAscensionLevel;
        }
    }

    [HarmonyPatch(typeof(RunState), "CreateShared")]
    [HarmonyPrefix]
    private static void ForceA10OnCreateShared(ref int ascensionLevel)
    {
        if (Entry.IsLobbyAbyssModeEnabled())
        {
            ascensionLevel = AbyssProtocolEngine.LockedAscensionLevel;
        }
    }

    [HarmonyPatch(typeof(NAscensionPanel), "IncrementAscension")]
    [HarmonyPrefix]
    private static bool BlockIncrementWhenAbyssLocked(NAscensionPanel __instance)
    {
        if (!Entry.IsLobbyAbyssModeEnabled())
        {
            return true;
        }

        __instance.SetMaxAscension(Math.Max(AbyssProtocolEngine.LockedAscensionLevel, __instance.Ascension));
        __instance.SetAscensionLevel(AbyssProtocolEngine.LockedAscensionLevel);
        return false;
    }

    [HarmonyPatch(typeof(NAscensionPanel), "DecrementAscension")]
    [HarmonyPrefix]
    private static bool BlockDecrementWhenAbyssLocked(NAscensionPanel __instance)
    {
        if (!Entry.IsLobbyAbyssModeEnabled())
        {
            return true;
        }

        __instance.SetMaxAscension(Math.Max(AbyssProtocolEngine.LockedAscensionLevel, __instance.Ascension));
        __instance.SetAscensionLevel(AbyssProtocolEngine.LockedAscensionLevel);
        return false;
    }
}

/// <summary>
/// 絕境協議核心攔截點：第 3 幕 A10 雙重 Boss 皆擊破後，於切入勝利房間前攔截 RunManager.EnterNextAct，
/// 啟動終極協議戰術轉盤、戰前 50% 回血＋藏品三選一，隨後進入第 3 隻隨機 Boss 連戰！
/// </summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
internal static class AbyssFinalBossInterceptPatch
{
    private static bool Prefix(RunManager __instance, ref Task __result)
    {
        RunState? runState = __instance.DebugOnlyGetState();
        if (runState == null)
        {
            return true;
        }

        if (!Entry.TryGetRunConfig(runState, out DifficultyRunConfig config) || !config.AbyssModeEnabled)
        {
            return true;
        }

        ContractRunState contracts = Entry.GetOrCreateContractState(runState);
        contracts.Normalize();
        if (!contracts.AbyssModeActive)
        {
            return true;
        }

        // 僅在最後一幕（第 3 幕）且尚未完成絕境第 3 隻 Boss、且當前不是勝利房間時觸發
        bool isLastAct = runState.CurrentActIndex >= runState.Acts.Count - 1;
        if (!isLastAct || contracts.AbyssFinalBossCompleted || runState.CurrentRoom is { IsVictoryRoom: true })
        {
            return true;
        }

        // 重設 ActChangeSynchronizer._lastTransitioningActIndex，確保擊敗第 3 隻 Boss 後按下繼續能正常通關！
        try
        {
            AccessTools.Field(typeof(ActChangeSynchronizer), "_lastTransitioningActIndex")
                ?.SetValue(__instance.ActChangeSynchronizer, -1);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not reset ActChangeSynchronizer index: {ex.Message}");
        }

        __result = Task.CompletedTask;
        Callable.From(() => AbyssProtocolRouletteOverlay.TriggerAct3Endgame(runState)).CallDeferred();
        return false;
    }
}

/// <summary>
/// 絕境協議：關底終極協議帥氣戰術轉盤 ＋ 戰前補給（+50% 最大生命回復、額外藏品三選一）＋ 第 3 隻隨機 Boss 啟動列。
/// </summary>
public static class AbyssProtocolRouletteOverlay
{
    private const string OverlayNodeName = "ActDifficultyAbyssRouletteOverlay";
    private const string LaunchBarNodeName = "ActDifficultyAbyssLaunchBar";

    private static Control? _activeOverlay;
    private static Control? _activeLaunchBar;
    private static readonly HashSet<ulong> ReadyPlayers = [];
    private static Action? _refreshLaunchBar;
    private static bool _bossLaunchInProgress;

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }

        if (_activeLaunchBar != null && GodotObject.IsInstanceValid(_activeLaunchBar))
        {
            _activeLaunchBar.QueueFree();
        }

        _activeOverlay = null;
        _activeLaunchBar = null;
        _refreshLaunchBar = null;
        ReadyPlayers.Clear();
        _bossLaunchInProgress = false;
    }

    public static void TriggerAct3Endgame(RunState runState)
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            return;
        }

        Node? hostParent = NRun.Instance;
        if (hostParent == null || !GodotObject.IsInstanceValid(hostParent))
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Abyss roulette skipped: NRun.Instance unavailable.");
            return;
        }

        ContractRunState contracts = Entry.GetOrCreateContractState(runState);
        contracts.Normalize();
        if (contracts.AbyssFinalBossCompleted)
        {
            return;
        }

        // 若已經抽過（例如讀檔或重複觸發），直接顯示戰前啟動列
        if (contracts.AbyssFinalBossTriggered && !string.IsNullOrWhiteSpace(contracts.AbyssBonusBossId))
        {
            ShowBossLaunchBar(runState, hostParent);
            return;
        }

        // 確定性抽出第 3 隻隨機 Boss（第 3 幕＋所有模組 Boss）與 1 個尚未簽署的終極協議
        List<EncounterModel> bossCandidates = AbyssProtocolEngine.CollectThirdBossCandidates(runState);
        EncounterModel? thirdBoss = AbyssProtocolEngine.PickThirdBossEncounter(runState);
        if (thirdBoss == null)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] No 3rd boss encounter found; allowing normal victory.");
            Entry.ContractState.Modify(runState, s => s.AbyssFinalBossCompleted = true);
            _ = RunManager.Instance?.EnterNextAct();
            return;
        }

        int apexSeed = HashCode.Combine(runState.Rng.StringSeed, "abyss_final_apex", contracts.SelectedTagIds.Count);
        var apexRng = new Random(apexSeed);
        (ContractDefinition? chosenApex, List<ContractFamily> candidates) =
            AbyssProtocolEngine.RollUnsignedApexProtocol(contracts.SelectedTagIds, apexRng);

        ContractFamily? winningFamily = null;
        if (chosenApex != null && ContractCatalog.TryGetFamily(chosenApex.FamilyId, out ContractFamily fam))
        {
            winningFamily = fam;
        }

        string bossTitle = SafeEncounterTitle(thirdBoss);
        OpenRouletteUi(runState, hostParent, bossCandidates, thirdBoss, bossTitle, chosenApex, winningFamily, candidates, apexRng);
    }

    private static string SafeEncounterTitle(EncounterModel enc)
    {
        try
        {
            string txt = enc.Title?.GetFormattedText() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(txt)) return txt;
        }
        catch { }

        return enc.GetType().Name.Replace("Boss", string.Empty, StringComparison.Ordinal);
    }

    private static void OpenRouletteUi(
        RunState runState,
        Node hostParent,
        List<EncounterModel> bossCandidates,
        EncounterModel thirdBoss,
        string bossTitle,
        ContractDefinition? chosenApex,
        ContractFamily? winningFamily,
        List<ContractFamily> candidates,
        Random rng)
    {
        CloseActive();
        ReadyPlayers.Clear();

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.015f, 0.010f, 0.022f, 0.94f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 248
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hostParent.AddChild(backdrop);
        backdrop.MoveToFront();
        _activeOverlay = backdrop;

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var mainPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(920f, 0f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        mainPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: true));
        center.AddChild(mainPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_bottom", 18);
        mainPanel.AddChild(margin);

        var rootBox = new VBoxContainer { CustomMinimumSize = new Vector2(872f, 0f) };
        rootBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(rootBox);

        // === 頂部紅黑警戒標題列 ===
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(headerRow);

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 42f);
        if (emblem != null) headerRow.AddChild(emblem);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleCol);

        int modBossCount = bossCandidates.Count(AbyssProtocolEngine.IsModBoss);
        var alertTag = new Label
        {
            Text = $"⚠ EMERGENCY OVERRIDE // 絕境協議 A10+ · 第 3 幕雙重輪盤抽獎（候選 Boss {bossCandidates.Count} 隻，含模組 Boss {modBossCount} 隻）"
        };
        alertTag.AddThemeFontSizeOverride("font_size", 12);
        alertTag.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        titleCol.AddChild(alertTag);

        var titleLbl = new Label
        {
            Text = "最終 Boss ＆ 突破上限終極協議 — 雙重戰術輪盤！"
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 22);
        titleLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        titleCol.AddChild(titleLbl);

        var skipAnimBtn = new Button
        {
            Text = "⏩ 跳過動畫",
            CustomMinimumSize = new Vector2(114f, 32f)
        };
        TacticalTheme.ApplyButtonStyle(skipAnimBtn, TacticalButtonKind.Ghost, 13);
        headerRow.AddChild(skipAnimBtn);

        var phaseLbl = new Label
        {
            Text = "⚡ 第 3 幕雙重 Boss 已擊破！正在同步高速抽選「第 3 隻絕境 Boss」與「強制追加終極協議」…",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(872f, 0f)
        };
        phaseLbl.AddThemeFontSizeOverride("font_size", 13);
        phaseLbl.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        rootBox.AddChild(phaseLbl);

        // === 輪盤一：第 3 隻隨機 Boss 轉盤 ===
        const float viewportW = 868f;
        const float bossViewportH = 114f;
        const float bossCardW = 192f;
        const float bossCardH = 88f;
        const float bossCardGap = 10f;
        const float bossStride = bossCardW + bossCardGap;
        const int bossTotalSlots = 36;
        const int bossWinIdx = 29;

        var bossReelShell = new PanelContainer
        {
            CustomMinimumSize = new Vector2(viewportW, bossViewportH),
            ClipContents = true
        };
        var bossShellStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.038f, 0.06f, 0.98f),
            BorderColor = TacticalTheme.Gold,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        };
        bossReelShell.AddThemeStyleboxOverride("panel", bossShellStyle);
        rootBox.AddChild(bossReelShell);

        var bossStage = new Control
        {
            CustomMinimumSize = new Vector2(viewportW, bossViewportH),
            ClipContents = true
        };
        bossReelShell.AddChild(bossStage);

        var bossStrip = new Control
        {
            Position = new Vector2(0f, (bossViewportH - bossCardH) * 0.5f),
            Size = new Vector2(bossTotalSlots * bossStride, bossCardH)
        };
        bossStage.AddChild(bossStrip);

        List<EncounterModel> bossStripModels = AbyssProtocolEngine.BuildBossRouletteStrip(bossCandidates, thirdBoss, rng, bossTotalSlots, bossWinIdx);
        var bossTiles = new List<PanelContainer>(bossStripModels.Count);
        for (int i = 0; i < bossStripModels.Count; i++)
        {
            var tile = BuildBossRouletteTile(bossStripModels[i], bossCardW, bossCardH, highlighted: false);
            tile.Position = new Vector2(i * bossStride, 0f);
            bossStrip.AddChild(tile);
            bossTiles.Add(tile);
        }

        AddReelEdgeVignettes(bossStage, viewportW, bossViewportH);
        (StyleBoxFlat bossReticleStyle, Label bossPointerLbl) =
            AddReelReticle(bossStage, viewportW, bossViewportH, bossCardW, bossCardH, "▼  BOSS TARGET  ▼", TacticalTheme.GoldBright);

        // === 輪盤二：突破上限終極協議轉盤 ===
        const float viewportH = 140f;
        const float cardW = 162f;
        const float cardH = 116f;
        const float cardGap = 10f;
        const float stride = cardW + cardGap;
        const int totalSlots = 40;
        const int winningIndex = 33;

        var reelShell = new PanelContainer
        {
            CustomMinimumSize = new Vector2(viewportW, viewportH),
            ClipContents = true
        };
        var reelShellStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.035f, 0.055f, 0.98f),
            BorderColor = TacticalTheme.Crimson,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        };
        reelShell.AddThemeStyleboxOverride("panel", reelShellStyle);
        rootBox.AddChild(reelShell);

        var reelStage = new Control
        {
            CustomMinimumSize = new Vector2(viewportW, viewportH),
            ClipContents = true
        };
        reelShell.AddChild(reelStage);

        var stripContainer = new Control
        {
            Position = new Vector2(0f, (viewportH - cardH) * 0.5f),
            Size = new Vector2(totalSlots * stride, cardH)
        };
        reelStage.AddChild(stripContainer);

        var tilePanels = new List<PanelContainer>();
        List<ContractFamily> stripFamilies = winningFamily != null
            ? AbyssProtocolEngine.BuildRouletteStrip(candidates, winningFamily, rng, totalSlots, winningIndex)
            : [];

        for (int i = 0; i < stripFamilies.Count; i++)
        {
            ContractFamily fam = stripFamilies[i];
            var tile = BuildRouletteTile(fam, cardW, cardH, highlighted: false);
            tile.Position = new Vector2(i * stride, 0f);
            stripContainer.AddChild(tile);
            tilePanels.Add(tile);
        }

        AddReelEdgeVignettes(reelStage, viewportW, viewportH);
        (StyleBoxFlat reticleStyle, Label topPointer) =
            AddReelReticle(reelStage, viewportW, viewportH, cardW, cardH, "▼  APEX PROTOCOL  ▼", TacticalTheme.CrimsonBright);

        // === 鎖定後揭曉區塊（雙欄卡片：左＝強制追加終極協議，右＝第 3 隻 Boss ＋ 戰前補給） ===
        var revealSection = new VBoxContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(872f, 0f)
        };
        revealSection.AddThemeConstantOverride("separation", 10);
        rootBox.AddChild(revealSection);

        var dualRow = new HBoxContainer();
        dualRow.AddThemeConstantOverride("separation", 14);
        revealSection.AddChild(dualRow);

        // 左卡：抽中的額外終極協議
        var apexCard = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(424f, 174f)
        };
        apexCard.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.CrimsonBright));
        dualRow.AddChild(apexCard);

        var apexBox = new VBoxContainer { CustomMinimumSize = new Vector2(398f, 0f) };
        apexBox.AddThemeConstantOverride("separation", 6);
        apexCard.AddChild(apexBox);

        var apexHead = new Label
        {
            Text = "💀 強制追加終極協議（已突破上限）"
        };
        apexHead.AddThemeFontSizeOverride("font_size", 14);
        apexHead.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        apexBox.AddChild(apexHead);

        if (chosenApex != null && winningFamily != null)
        {
            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 8);
            apexBox.AddChild(titleRow);

            if (!string.IsNullOrEmpty(winningFamily.PreviewIconFile))
            {
                TextureRect? ico = TacticalTheme.CreateTextureIcon(winningFamily.PreviewIconFile, 30f);
                if (ico != null) titleRow.AddChild(ico);
            }

            var apexNameLbl = new Label
            {
                Text = $"{chosenApex.Name}（Lv.3 · +{chosenApex.ScorePoints}分）",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            apexNameLbl.AddThemeFontSizeOverride("font_size", 16);
            apexNameLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
            titleRow.AddChild(apexNameLbl);

            var apexDescLbl = new Label
            {
                Text = chosenApex.Description,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(398f, 0f)
            };
            apexDescLbl.AddThemeFontSizeOverride("font_size", 12);
            apexDescLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
            apexBox.AddChild(apexDescLbl);

            if (chosenApex.SignupReward is { HasAnyReward: true })
            {
                apexBox.AddChild(TacticalTheme.CreateRewardBanner(chosenApex.SignupReward, 398f));
            }
        }
        else
        {
            var noneLbl = new Label
            {
                Text = "本局已簽署全部 12 項終極協議，無須再追加新協議！",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            noneLbl.AddThemeFontSizeOverride("font_size", 14);
            noneLbl.AddThemeColorOverride("font_color", TacticalTheme.Gold);
            apexBox.AddChild(noneLbl);
        }

        // 右卡：第 3 隻隨機 Boss ＋ 戰前補給
        var bossCard = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(424f, 174f)
        };
        bossCard.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.GoldBright));
        dualRow.AddChild(bossCard);

        var bossBox = new VBoxContainer { CustomMinimumSize = new Vector2(398f, 0f) };
        bossBox.AddThemeConstantOverride("separation", 6);
        bossCard.AddChild(bossBox);

        string bossOriginTag = AbyssProtocolEngine.IsModBoss(thirdBoss) ? " [模組 BOSS]" : " [第 3 幕 BOSS]";
        var bossHead = new Label { Text = "⚔️ 第 3 幕追加最終頭目 ＆ 戰前緊急補給" };
        bossHead.AddThemeFontSizeOverride("font_size", 14);
        bossHead.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        bossBox.AddChild(bossHead);

        var bossNameLbl = new Label
        {
            Text = $"最終目標：{bossTitle}{bossOriginTag}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        bossNameLbl.AddThemeFontSizeOverride("font_size", 19);
        bossNameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        bossBox.AddChild(bossNameLbl);

        var supplyLbl = new Label
        {
            Text = "• ❤️ 戰前整備：全體存活玩家立刻回復 50% 最大生命（不受減療影響）\n" +
                   "• 🎁 戰術空投：每位玩家額外獲得 1 次「集成戰略收藏品三選一」\n" +
                   "• 🏆 絕境榮耀：擊破最終 Boss 後本局危機合約最終總分額外 ×1.25！",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(398f, 0f)
        };
        supplyLbl.AddThemeFontSizeOverride("font_size", 12);
        supplyLbl.AddThemeColorOverride("font_color", TacticalTheme.BenefitEmerald);
        bossBox.AddChild(supplyLbl);

        // 底部確認領取補給鈕
        var proceedBtn = new Button
        {
            Text = "領取戰前補給（+50% 血量 ＆ 藏品三選一）並整備開戰",
            CustomMinimumSize = new Vector2(460f, 42f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
        };
        TacticalTheme.ApplyButtonStyle(proceedBtn, TacticalButtonKind.CrimsonPrimary, 15);
        revealSection.AddChild(proceedBtn);

        bool bossLocked = false;
        bool lockedIn = false;

        void LockBossReel()
        {
            if (bossLocked) return;
            bossLocked = true;
            if (bossTiles.Count > bossWinIdx)
            {
                float finalBossX = (viewportW * 0.5f) - (bossWinIdx * bossStride + bossCardW * 0.5f);
                bossStrip.Position = new Vector2(finalBossX, (bossViewportH - bossCardH) * 0.5f);
                for (int i = 0; i < bossTiles.Count; i++)
                {
                    ApplyRouletteTileStyle(bossTiles[i], isCenter: i == bossWinIdx, isLockedWinner: i == bossWinIdx);
                }
            }

            bossReticleStyle.BorderColor = TacticalTheme.GoldBright;
            bossReticleStyle.BgColor = new Color(0.95f, 0.78f, 0.25f, 0.14f);
            bossShellStyle.BorderColor = TacticalTheme.CrimsonBright;
            bossPointerLbl.Text = $"★  BOSS LOCKED：{bossTitle}  ★";
            bossPointerLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);

            if (!lockedIn)
            {
                phaseLbl.Text = $"⚔️ 最終 Boss 已鎖定：【{bossTitle}】！正在鎖定突破上限終極協議…";
                phaseLbl.AddThemeColorOverride("font_color", TacticalTheme.Gold);
            }
        }

        void FinishRoulette()
        {
            LockBossReel();
            if (lockedIn) return;
            lockedIn = true;
            skipAnimBtn.Visible = false;

            if (tilePanels.Count > winningIndex)
            {
                float finalX = (viewportW * 0.5f) - (winningIndex * stride + cardW * 0.5f);
                stripContainer.Position = new Vector2(finalX, (viewportH - cardH) * 0.5f);
                for (int i = 0; i < tilePanels.Count; i++)
                {
                    ApplyRouletteTileStyle(tilePanels[i], isCenter: i == winningIndex, isLockedWinner: i == winningIndex);
                }
            }

            reticleStyle.BorderColor = TacticalTheme.CrimsonBright;
            reticleStyle.BgColor = new Color(0.95f, 0.22f, 0.26f, 0.14f);
            reelShellStyle.BorderColor = TacticalTheme.GoldBright;
            topPointer.Text = "★  PROTOCOL LOCKED  ★";
            topPointer.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);

            phaseLbl.Text = chosenApex != null
                ? $"🔥 雙重鎖定完成！迎戰【{bossTitle}】× 強制終極協議【{chosenApex.Name}】！"
                : $"🔥 最終 Boss【{bossTitle}】已鎖定，請領取戰前補給準備迎戰！";
            phaseLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);

            revealSection.Visible = true;
            TacticalTheme.AnimateFadeIn(revealSection, 0.25f);
        }

        skipAnimBtn.Pressed += FinishRoulette;

        proceedBtn.Pressed += () =>
        {
            proceedBtn.Disabled = true;
            ApplyPreBossSuppliesAndOpenLaunchBar(runState, hostParent, thirdBoss, chosenApex);
        };

        // 啟動 60fps 雙重四次方緩動轉盤動畫（Boss 輪盤 3.1 秒先鎖定，終極協議輪盤 4.3 秒壓軸鎖定）
        float bossStartX = (viewportW * 0.5f) - (1.5f * bossStride);
        float bossTargetX = (viewportW * 0.5f) - (bossWinIdx * bossStride + bossCardW * 0.5f);
        float startX = (viewportW * 0.5f) - (1.5f * stride);
        float targetX = (viewportW * 0.5f) - (winningIndex * stride + cardW * 0.5f);
        const double bossDurationSec = 3.1;
        const double apexDurationSec = 4.3;
        long startTicks = Stopwatch.GetTimestamp();
        int lastBossIdx = -1;
        int lastApexIdx = -1;

        SceneTree? tree = backdrop.GetTree();
        bool frameHooked = false;
        void UnhookFrame()
        {
            if (frameHooked && tree != null)
            {
                frameHooked = false;
                tree.ProcessFrame -= OnProcessFrame;
            }
        }

        void OnProcessFrame()
        {
            if (lockedIn || !GodotObject.IsInstanceValid(backdrop) || !GodotObject.IsInstanceValid(stripContainer))
            {
                UnhookFrame();
                return;
            }

            double elapsed = (Stopwatch.GetTimestamp() - startTicks) / (double)Stopwatch.Frequency;

            // 驅動輪盤一：Boss 轉盤
            if (!bossLocked && bossTiles.Count > bossWinIdx)
            {
                double tb = Math.Clamp(elapsed / bossDurationSec, 0.0, 1.0);
                double easeB = 1.0 - Math.Pow(1.0 - tb, 4.0);
                float curBX = (float)(bossStartX + (bossTargetX - bossStartX) * easeB);
                bossStrip.Position = new Vector2(curBX, (bossViewportH - bossCardH) * 0.5f);

                float centerB = (viewportW * 0.5f) - curBX;
                int idxB = Math.Clamp((int)Math.Floor(centerB / bossStride), 0, bossTiles.Count - 1);
                if (idxB != lastBossIdx)
                {
                    if (lastBossIdx >= 0 && lastBossIdx < bossTiles.Count)
                        ApplyRouletteTileStyle(bossTiles[lastBossIdx], isCenter: false, isLockedWinner: false);
                    ApplyRouletteTileStyle(bossTiles[idxB], isCenter: true, isLockedWinner: false);
                    lastBossIdx = idxB;
                }

                if (tb >= 1.0)
                {
                    LockBossReel();
                }
            }

            // 驅動輪盤二：終極協議轉盤
            if (tilePanels.Count > winningIndex)
            {
                double ta = Math.Clamp(elapsed / apexDurationSec, 0.0, 1.0);
                double easeA = 1.0 - Math.Pow(1.0 - ta, 4.0);
                float curX = (float)(startX + (targetX - startX) * easeA);
                stripContainer.Position = new Vector2(curX, (viewportH - cardH) * 0.5f);

                float centerA = (viewportW * 0.5f) - curX;
                int idxA = Math.Clamp((int)Math.Floor(centerA / stride), 0, tilePanels.Count - 1);
                if (idxA != lastApexIdx)
                {
                    if (lastApexIdx >= 0 && lastApexIdx < tilePanels.Count)
                        ApplyRouletteTileStyle(tilePanels[lastApexIdx], isCenter: false, isLockedWinner: false);
                    ApplyRouletteTileStyle(tilePanels[idxA], isCenter: true, isLockedWinner: false);
                    lastApexIdx = idxA;
                }

                if (ta >= 1.0)
                {
                    UnhookFrame();
                    FinishRoulette();
                }
            }
            else if (bossLocked)
            {
                UnhookFrame();
                FinishRoulette();
            }
        }

        if (tree != null)
        {
            frameHooked = true;
            tree.ProcessFrame += OnProcessFrame;
            backdrop.TreeExiting += UnhookFrame;
        }
        else
        {
            FinishRoulette();
        }

        TacticalTheme.AnimateFadeIn(backdrop, 0.22f);
    }

    private static void AddReelEdgeVignettes(Control stage, float viewportW, float viewportH)
    {
        stage.AddChild(new ColorRect
        {
            Color = new Color(0.02f, 0.022f, 0.035f, 0.72f),
            Position = new Vector2(0f, 0f),
            Size = new Vector2(145f, viewportH),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });

        stage.AddChild(new ColorRect
        {
            Color = new Color(0.02f, 0.022f, 0.035f, 0.72f),
            Position = new Vector2(viewportW - 145f, 0f),
            Size = new Vector2(145f, viewportH),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    private static (StyleBoxFlat ReticleStyle, Label TopPointer) AddReelReticle(
        Control stage,
        float viewportW,
        float viewportH,
        float cardW,
        float cardH,
        string topLabel,
        Color borderColor)
    {
        var reticleFrame = new PanelContainer
        {
            Position = new Vector2((viewportW - cardW) * 0.5f - 4f, (viewportH - cardH) * 0.5f - 4f),
            Size = new Vector2(cardW + 8f, cardH + 8f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var reticleStyle = new StyleBoxFlat
        {
            BgColor = new Color(1f, 0.85f, 0.35f, 0.05f),
            BorderColor = borderColor,
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            BorderWidthLeft = 3,
            BorderWidthRight = 3,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        };
        reticleFrame.AddThemeStyleboxOverride("panel", reticleStyle);
        stage.AddChild(reticleFrame);

        var topPointer = new Label
        {
            Text = topLabel,
            Position = new Vector2(0f, -2f),
            Size = new Vector2(viewportW, 18f),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topPointer.AddThemeFontSizeOverride("font_size", 11);
        topPointer.AddThemeColorOverride("font_color", borderColor);
        stage.AddChild(topPointer);

        var bottomPointer = new Label
        {
            Text = "▲",
            Position = new Vector2(0f, viewportH - 16f),
            Size = new Vector2(viewportW, 16f),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        bottomPointer.AddThemeFontSizeOverride("font_size", 12);
        bottomPointer.AddThemeColorOverride("font_color", borderColor);
        stage.AddChild(bottomPointer);

        return (reticleStyle, topPointer);
    }

    private static PanelContainer BuildBossRouletteTile(EncounterModel enc, float w, float h, bool highlighted)
    {
        bool isMod = AbyssProtocolEngine.IsModBoss(enc);
        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(w, h),
            Size = new Vector2(w, h),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ApplyRouletteTileStyle(tile, highlighted, isLockedWinner: false);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        tile.AddChild(margin);

        var vbox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        vbox.AddThemeConstantOverride("separation", 4);
        margin.AddChild(vbox);

        var tagLbl = new Label
        {
            Text = isMod ? "✦ MOD BOSS" : "⚔ ACT 3 BOSS",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        tagLbl.AddThemeFontSizeOverride("font_size", 11);
        tagLbl.AddThemeColorOverride("font_color", isMod ? TacticalTheme.SupportBlueBright : TacticalTheme.GoldBright);
        vbox.AddChild(tagLbl);

        var nameLbl = new Label
        {
            Text = SafeEncounterTitle(enc),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(w - 18f, 0f)
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 14);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        vbox.AddChild(nameLbl);

        return tile;
    }

    private static PanelContainer BuildRouletteTile(ContractFamily family, float w, float h, bool highlighted)
    {
        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(w, h),
            Size = new Vector2(w, h),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ApplyRouletteTileStyle(tile, highlighted, isLockedWinner: false);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 8);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        tile.AddChild(margin);

        var vbox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        vbox.AddThemeConstantOverride("separation", 6);
        margin.AddChild(vbox);

        var badge = new Label
        {
            Text = "★ APEX Lv.3",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        badge.AddThemeFontSizeOverride("font_size", 11);
        badge.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        vbox.AddChild(badge);

        if (!string.IsNullOrEmpty(family.PreviewIconFile))
        {
            TextureRect? ico = TacticalTheme.CreateTextureIcon(family.PreviewIconFile, 44f);
            if (ico != null)
            {
                ico.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
                vbox.AddChild(ico);
            }
        }

        var nameLbl = new Label
        {
            Text = family.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(w - 18f, 0f)
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 13);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        vbox.AddChild(nameLbl);

        return tile;
    }

    private static void ApplyRouletteTileStyle(PanelContainer tile, bool isCenter, bool isLockedWinner)
    {
        var style = new StyleBoxFlat
        {
            BgColor = isLockedWinner
                ? new Color(0.24f, 0.06f, 0.08f, 0.98f)
                : isCenter
                    ? new Color(0.16f, 0.12f, 0.06f, 0.96f)
                    : new Color(0.07f, 0.075f, 0.105f, 0.94f),
            BorderColor = isLockedWinner
                ? TacticalTheme.GoldBright
                : isCenter
                    ? TacticalTheme.CrimsonBright
                    : TacticalTheme.GoldDim,
            BorderWidthTop = isLockedWinner ? 3 : 1,
            BorderWidthBottom = isLockedWinner ? 3 : 1,
            BorderWidthLeft = isLockedWinner ? 3 : 1,
            BorderWidthRight = isLockedWinner ? 3 : 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        };
        tile.AddThemeStyleboxOverride("panel", style);
    }

    private static void ApplyPreBossSuppliesAndOpenLaunchBar(
        RunState runState,
        Node hostParent,
        EncounterModel thirdBoss,
        ContractDefinition? chosenApex)
    {
        bool newlyApplied = false;
        Entry.ContractState.Modify(runState, state =>
        {
            state.Normalize();
            if (!state.AbyssFinalBossTriggered)
            {
                state.AbyssFinalBossTriggered = true;
                state.AbyssBonusBossId = thirdBoss.Id.ToString();
                state.BonusCollectiblePicks += 1;
                if (chosenApex != null)
                {
                    state.AbyssBonusApexTagId = chosenApex.Id;
                    if (!state.SelectedTagIds.Contains(chosenApex.Id, StringComparer.Ordinal))
                    {
                        state.SelectedTagIds.Add(chosenApex.Id);
                    }
                }

                newlyApplied = true;
            }
        });

        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
            _activeOverlay = null;
        }

        if (newlyApplied)
        {
            _ = GrantPreBossHealingAndApexRewardAsync(runState, chosenApex);
        }

        DifficultyHudPanel.RefreshActive();
        ShowBossLaunchBar(runState, hostParent);

        // 立刻為本機玩家彈出額外 1 次「集成戰略藏品三選一」
        CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(runState);
    }

    private static async Task GrantPreBossHealingAndApexRewardAsync(RunState runState, ContractDefinition? chosenApex)
    {
        ContractRewardExecutor.IsGrantingReward = true;
        try
        {
            foreach (Player player in runState.Players.Where(p => p.Creature != null && p.Creature.IsAlive))
            {
                decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * AbyssProtocolEngine.PreBossHealFraction));
                await CreatureCmd.Heal(player.Creature, healAmt);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed pre-boss 50% heal: {ex.Message}");
        }
        finally
        {
            ContractRewardExecutor.IsGrantingReward = false;
        }

        if (chosenApex?.SignupReward is { HasAnyReward: true })
        {
            await ContractRewardExecutor.GrantAsync(runState, chosenApex, milestone: 999);
        }
    }

    private static void ShowBossLaunchBar(RunState runState, Node hostParent)
    {
        if (_activeLaunchBar != null && GodotObject.IsInstanceValid(_activeLaunchBar))
        {
            _refreshLaunchBar?.Invoke();
            return;
        }

        ContractRunState contracts = Entry.GetOrCreateContractState(runState);
        EncounterModel? boss = AbyssProtocolEngine.FindBossById(runState, contracts.AbyssBonusBossId)
                               ?? AbyssProtocolEngine.PickThirdBossEncounter(runState);
        string bossName = boss != null ? SafeEncounterTitle(boss) : "最終絕境 Boss";

        bool isMp = runState.Players.Count > 1;
        bool isHost = Entry.IsAuthoritativeHost();
        ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);

        var bar = new PanelContainer
        {
            Name = LaunchBarNodeName,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 195
        };
        bar.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: true));
        hostParent.AddChild(bar);
        _activeLaunchBar = bar;

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        bar.AddChild(margin);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        margin.AddChild(row);

        var infoLbl = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(360f, 0f)
        };
        infoLbl.AddThemeFontSizeOverride("font_size", 14);
        infoLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        row.AddChild(infoLbl);

        var launchBtn = new Button
        {
            CustomMinimumSize = new Vector2(210f, 40f)
        };
        TacticalTheme.ApplyButtonStyle(launchBtn, TacticalButtonKind.CrimsonPrimary, 15);
        row.AddChild(launchBtn);

        Button? forceBtn = null;
        if (isMp && isHost)
        {
            forceBtn = new Button
            {
                Text = "房主強制開戰",
                CustomMinimumSize = new Vector2(126f, 40f)
            };
            TacticalTheme.ApplyButtonStyle(forceBtn, TacticalButtonKind.GoldPrimary, 13);
            forceBtn.Pressed += () => BroadcastAndEnterThirdBoss(runState);
            row.AddChild(forceBtn);
        }

        void RefreshBar()
        {
            if (!GodotObject.IsInstanceValid(bar)) return;
            ContractRunState st = Entry.GetOrCreateContractState(runState);
            int pendingPicks = st.GetPendingCollectiblePicks(localNetId);

            if (!isMp)
            {
                infoLbl.Text = pendingPicks > 0
                    ? $"🔥 絕境最終戰：【{bossName}】｜尚有 {pendingPicks} 次藏品未領取（可先從右上角領取）"
                    : $"🔥 絕境最終戰就緒！點擊右側按鈕迎戰第 3 隻最終 Boss：【{bossName}】";
                launchBtn.Text = $"⚔️ 迎戰 {bossName}";
            }
            else
            {
                bool meReady = ReadyPlayers.Contains(localNetId);
                infoLbl.Text = $"🔥 絕境最終戰：【{bossName}】｜就緒人數：{ReadyPlayers.Count}/{runState.Players.Count}" +
                               (pendingPicks > 0 ? $"（你尚有 {pendingPicks} 件藏品待選）" : "");
                launchBtn.Text = meReady ? $"✓ 已就緒（等待隊友 {ReadyPlayers.Count}/{runState.Players.Count}）" : "⚔️ 我已就緒（準備開戰）";
                launchBtn.Disabled = meReady;
            }

            Callable.From(() => PositionLaunchBar(bar)).CallDeferred();
        }

        launchBtn.Pressed += () =>
        {
            if (!isMp)
            {
                EnterThirdBossRoomLocally(runState, contracts.AbyssBonusBossId ?? string.Empty);
                return;
            }

            ReadyPlayers.Add(localNetId);
            RefreshBar();
            if (isHost)
            {
                if (ReadyPlayers.Count >= runState.Players.Count)
                {
                    BroadcastAndEnterThirdBoss(runState);
                }
            }
            else
            {
                ContractMultiplayerSync.SendAbyssBossSync(localNetId, "ready", contracts.AbyssBonusBossId ?? string.Empty, contracts.AbyssBonusApexTagId ?? string.Empty);
            }
        };

        _refreshLaunchBar = RefreshBar;
        RefreshBar();
    }

    private static void PositionLaunchBar(PanelContainer bar)
    {
        if (!GodotObject.IsInstanceValid(bar)) return;
        Viewport? vp = bar.GetViewport();
        if (vp == null) return;
        Vector2 vpSize = vp.GetVisibleRect().Size;
        bar.ResetSize();
        float x = Math.Max(16f, (vpSize.X - bar.Size.X) * 0.5f);
        bar.Position = new Vector2(x, 78f);
    }

    internal static void OnMultiplayerSyncReceived(AbyssBossSyncMessage msg, bool isHostIngest)
    {
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null) return;

        if (string.Equals(msg.Action, "ready", StringComparison.Ordinal))
        {
            ReadyPlayers.Add(msg.PlayerNetId);
            _refreshLaunchBar?.Invoke();

            if (isHostIngest && Entry.IsAuthoritativeHost() && ReadyPlayers.Count >= runState.Players.Count)
            {
                BroadcastAndEnterThirdBoss(runState);
            }
        }
        else if (string.Equals(msg.Action, "launch", StringComparison.Ordinal))
        {
            EnterThirdBossRoomLocally(runState, msg.BossId);
        }
    }

    private static void BroadcastAndEnterThirdBoss(RunState runState)
    {
        ContractRunState st = Entry.GetOrCreateContractState(runState);
        ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
        ContractMultiplayerSync.SendAbyssBossSync(localNetId, "launch", st.AbyssBonusBossId ?? string.Empty, st.AbyssBonusApexTagId ?? string.Empty);
        EnterThirdBossRoomLocally(runState, st.AbyssBonusBossId ?? string.Empty);
    }

    private static void EnterThirdBossRoomLocally(RunState runState, string bossId)
    {
        if (_bossLaunchInProgress) return;
        _bossLaunchInProgress = true;

        EncounterModel? canonical = AbyssProtocolEngine.FindBossById(runState, bossId)
                                    ?? AbyssProtocolEngine.PickThirdBossEncounter(runState);
        if (canonical == null)
        {
            _bossLaunchInProgress = false;
            return;
        }

        CloseActive();
        CollectibleSelectionOverlay.CloseActive();
        ContractSelectionOverlay.CloseActive();

        Entry.ContractState.Modify(runState, s =>
        {
            s.Normalize();
            s.AbyssFinalBossInProgress = true;
            s.AbyssBonusBossId = canonical.Id.ToString();
        });

        _ = EnterThirdBossRoomAsync(runState, canonical);
    }

    private static async Task EnterThirdBossRoomAsync(RunState runState, EncounterModel canonicalBoss)
    {
        try
        {
            RunManager? rm = RunManager.Instance;
            if (rm == null) return;

            // 使用官方公開 API EnterRoomDebug 切入第 3 隻 Boss 房（必須傳入 ToMutable() 實例，避免 CanonicalModelException）：
            // 完整執行 ClearScreens -> ExitCurrentRooms -> CombatStateSynchronizer 同步 ->
            // CombatReplayWriter.RecordInitialState -> AppendToMapPointHistory -> EnterRoom -> FadeIn(true)！
            EncounterModel mutableBoss = (EncounterModel)canonicalBoss.ToMutable();
            await rm.EnterRoomDebug(RoomType.Boss, MapPointType.Boss, mutableBoss, showTransition: true);

            DifficultyHudPanel.RefreshActive();
            Entry.Logger.Info($"[{Entry.ModId}] Entered Abyss Protocol 3rd Boss encounter: {canonicalBoss.Id}");
        }
        catch (Exception ex)
        {
            _bossLaunchInProgress = false;
            Entry.Logger.Error($"[{Entry.ModId}] Failed entering Abyss 3rd Boss room: {ex}");
        }
    }
}
