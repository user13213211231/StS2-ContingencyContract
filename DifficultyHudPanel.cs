using System.Runtime.CompilerServices;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace ActDifficultyScaler;

/// <summary>
/// 局內右上角戰術即時遙測視窗（黑金／紅黑戰術簡約風）。
/// 已選危機合約改以「戰術標籤（Chip）」呈現，滑鼠懸停在任一詞條標籤上即可即時檢視詳細效果說明卡！
/// </summary>
public static class DifficultyHudPanel
{
    private const string AttachmentId = "act_difficulty_hud";
    private const string NodeName = "ActDifficultyScalerHud";

    private const float ExpandedWidth = 424f;
    private const float CollapsedWidth = 250f;
    private const float InnerWidth = 394f;

    private sealed class HudState
    {
        public NRun Parent { get; }
        public PanelContainer Panel { get; }
        public HBoxContainer Header { get; set; } = null!;
        public Label TitleLabel { get; set; } = null!;
        public Button CollapseButton { get; set; } = null!;
        public VBoxContainer Body { get; set; } = null!;
        public Label CurrentActLabel { get; set; } = null!;
        public Label NextActLabel { get; set; } = null!;
        public Label ContractHeaderLabel { get; set; } = null!;
        public VBoxContainer ContractGroupsContainer { get; set; } = null!;
        public Label CollectibleStatusLabel { get; set; } = null!;
        public Button ClaimCollectibleButton { get; set; } = null!;
        public Label RecentChangeLabel { get; set; } = null!;
        public TacticalTooltipPopup Tooltip { get; set; } = null!;
        public Godot.Timer PollTimer { get; set; } = null!;

        public bool Dragging { get; set; }
        public bool HasUserMoved { get; set; }
        public Vector2 DragOffset { get; set; }
        public string LastRenderedSignature { get; set; } = string.Empty;
        public string LastChipsSignature { get; set; } = string.Empty;

        public HudState(NRun parent, PanelContainer panel)
        {
            Parent = parent;
            Panel = panel;
        }
    }

    private static readonly ConditionalWeakTable<PanelContainer, HudState> States = new();
    private static HudState? _active;

    private static volatile string _lastHpChange = "—";
    private static volatile string _lastAttackChange = "—";
    private static volatile string _lastBlockChange = "—";
    private static volatile bool _waitingForHostContract;

    public static void Register()
    {
        ModNodeAttachmentRegistry.For(Entry.ModId).RegisterReadyChild<NRun, PanelContainer>(
            AttachmentId,
            _ => new PanelContainer
            {
                Name = NodeName,
                MouseFilter = Control.MouseFilterEnum.Stop,
                CustomMinimumSize = new Vector2(ExpandedWidth, 0f),
                ZIndex = 120
            },
            Attach,
            new NodeAttachmentOptions
            {
                Name = NodeName,
                DuplicatePolicy = NodeAttachmentDuplicatePolicy.ReuseExistingByName,
                SetupTiming = NodeAttachmentSetupTiming.AfterAdd
            });
    }

    public static void ResetRecentChanges()
    {
        _lastHpChange = "—";
        _lastAttackChange = "—";
        _lastBlockChange = "—";
        _waitingForHostContract = false;
        RefreshActive();
    }

    public static void SetWaitingForHostContract(bool waiting)
    {
        _waitingForHostContract = waiting;
        RefreshActive();
    }

    public static void RecordHpChange(string monsterId, int before, int after, decimal multiplier)
    {
        _lastHpChange = $"{before}→{after} ({DifficultyRunConfig.FormatMultiplierPercent(multiplier)})";
    }

    public static void RecordAttackChange(decimal before, decimal after, decimal multiplier, bool hitCapped)
    {
        string beforeStr = DifficultyMath.RoundAwayFromZero(before).ToString("0");
        string afterStr = DifficultyMath.RoundAwayFromZero(after).ToString("0");
        string suffix = hitCapped ? "上限" : DifficultyRunConfig.FormatMultiplierPercent(multiplier);
        _lastAttackChange = $"{beforeStr}→{afterStr} ({suffix})";
    }

    public static void RecordBlockChange(decimal before, decimal after, decimal multiplier)
    {
        string beforeStr = DifficultyMath.RoundAwayFromZero(before).ToString("0");
        string afterStr = DifficultyMath.RoundAwayFromZero(after).ToString("0");
        _lastBlockChange = $"{beforeStr}→{afterStr} ({DifficultyRunConfig.FormatMultiplierPercent(multiplier)})";
    }

    public static void RefreshActive()
    {
        if (_active != null && GodotObject.IsInstanceValid(_active.Panel))
        {
            UpdateContent(_active, force: true);
        }
    }

    private static void Attach(NRun parent, PanelContainer panel)
    {
        if (States.TryGetValue(panel, out HudState? existing))
        {
            _active = existing;
            UpdateContent(existing, force: true);
            return;
        }

        var state = new HudState(parent, panel);
        States.Add(panel, state);
        _active = state;
        panel.ZIndex = 120;

        state.Tooltip = TacticalTheme.CreateTooltipPopup(parent, zIndex: 240);

        panel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        panel.AddChild(margin);

        var rootBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        rootBox.AddThemeConstantOverride("separation", 7);
        margin.AddChild(rootBox);

        // 標題列
        var header = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        header.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(header);
        state.Header = header;

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 26f);
        if (emblem != null)
        {
            header.AddChild(emblem);
        }

        var titleLabel = new Label
        {
            Text = "ACT 1 · 0F",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 17);
        titleLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        header.AddChild(titleLabel);
        state.TitleLabel = titleLabel;

        var statsButton = new Button
        {
            Text = "數值",
            CustomMinimumSize = new Vector2(54f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(statsButton, TacticalButtonKind.GoldPrimary, 13);
        statsButton.Pressed += () =>
        {
            state.Tooltip.Hide();
            PlayerStatsOverlay.Open(parent);
        };
        header.AddChild(statsButton);

        var codexButton = new Button
        {
            Text = "圖鑑",
            CustomMinimumSize = new Vector2(54f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(codexButton, TacticalButtonKind.CrimsonPrimary, 13);
        codexButton.Pressed += () =>
        {
            state.Tooltip.Hide();
            ContractCodexOverlay.Open(parent);
        };
        header.AddChild(codexButton);

        var collapseButton = new Button
        {
            Text = "收合",
            CustomMinimumSize = new Vector2(58f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(collapseButton, TacticalButtonKind.Ghost, 13);
        header.AddChild(collapseButton);
        state.CollapseButton = collapseButton;

        // 展開內容區
        var body = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        body.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(body);
        state.Body = body;

        body.AddChild(TacticalTheme.CreateDivider(TacticalTheme.GoldDim));

        // 區塊 1：當前章節倍率
        var actBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        actBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Gold));
        body.AddChild(actBlock);

        var actVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        actVBox.AddThemeConstantOverride("separation", 5);
        actBlock.AddChild(actVBox);

        var currentActLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        currentActLabel.AddThemeFontSizeOverride("font_size", 16);
        currentActLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        actVBox.AddChild(currentActLabel);
        state.CurrentActLabel = currentActLabel;

        var nextActLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        nextActLabel.AddThemeFontSizeOverride("font_size", 14);
        nextActLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        actVBox.AddChild(nextActLabel);
        state.NextActLabel = nextActLabel;

        // 區塊 2：危機合約狀態 ＋ 按種類分組的可懸停詞條小標籤
        var contractBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        contractBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Crimson));
        body.AddChild(contractBlock);

        var contractVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        contractVBox.AddThemeConstantOverride("separation", 7);
        contractBlock.AddChild(contractVBox);

        var contractHeaderLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        contractHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        contractHeaderLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        contractVBox.AddChild(contractHeaderLabel);
        state.ContractHeaderLabel = contractHeaderLabel;

        var groupsContainer = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f),
            Visible = false
        };
        groupsContainer.AddThemeConstantOverride("separation", 7);
        contractVBox.AddChild(groupsContainer);
        state.ContractGroupsContainer = groupsContainer;

        // 區塊 2.5：集成戰略收藏品進度與已收錄清單
        var colBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        colBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.BenefitEmerald));
        body.AddChild(colBlock);

        var colVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        colVBox.AddThemeConstantOverride("separation", 6);
        colBlock.AddChild(colVBox);

        var colStatusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        colStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        colStatusLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        colVBox.AddChild(colStatusLabel);
        state.CollectibleStatusLabel = colStatusLabel;

        var claimColBtn = new Button
        {
            Text = "★ 領取集成戰略藏品",
            CustomMinimumSize = new Vector2(0f, 32f),
            Visible = false
        };
        TacticalTheme.ApplyButtonStyle(claimColBtn, TacticalButtonKind.GoldPrimary, 13);
        claimColBtn.Pressed += () =>
        {
            RunState? rs = RunManager.Instance?.DebugOnlyGetState();
            if (rs != null)
            {
                state.Tooltip.Hide();
                CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(rs);
            }
        };
        colVBox.AddChild(claimColBtn);
        state.ClaimCollectibleButton = claimColBtn;

        // 區塊 3：最近戰鬥換算
        var recentLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        recentLabel.AddThemeFontSizeOverride("font_size", 14);
        recentLabel.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        body.AddChild(recentLabel);
        state.RecentChangeLabel = recentLabel;

        var timer = new Godot.Timer
        {
            WaitTime = 0.35,
            Autostart = true,
            OneShot = false
        };
        timer.Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(panel) && panel.Visible)
            {
                UpdateContent(state, force: false);
            }
        };
        panel.AddChild(timer);
        state.PollTimer = timer;

        collapseButton.Pressed += () =>
        {
            body.Visible = !body.Visible;
            collapseButton.Text = body.Visible ? "收合" : "展開";
            state.Tooltip.Hide();
            RefitHudSize(state);
        };

        header.GuiInput += evt => OnHeaderInput(state, evt);

        panel.TreeExiting += () =>
        {
            state.Tooltip.Dispose();
            if (_active == state)
            {
                _active = null;
            }
        };

        parent.ChildEnteredTree += child =>
        {
            if (child != panel && child is PanelContainer && child.Name != "ActDifficultyContractTooltip")
            {
                Callable.From(() => EnsureFrontAndPosition(state)).CallDeferred();
            }
        };

        Callable.From(() => EnsureFrontAndPosition(state)).CallDeferred();
        SceneTree? tree = panel.GetTree();
        if (tree != null)
        {
            SceneTreeTimer settleTimer = tree.CreateTimer(0.2);
            settleTimer.Timeout += () => EnsureFrontAndPosition(state);
        }

        UpdateContent(state, force: true);
    }

    private static void RefitHudSize(HudState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;

        float targetWidth = state.Body.Visible ? ExpandedWidth : CollapsedWidth;
        state.Panel.CustomMinimumSize = new Vector2(targetWidth, 0f);
        state.Panel.Size = new Vector2(targetWidth, 0f);
        state.Panel.ResetSize();

        if (!state.HasUserMoved)
        {
            PositionDefault(state);
        }
        else
        {
            ClampInsideViewport(state);
        }
    }

    private static void EnsureFrontAndPosition(HudState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel) || !GodotObject.IsInstanceValid(state.Parent)) return;
        state.Panel.MoveToFront();
        RefitHudSize(state);
    }

    private static void PositionDefault(HudState state)
    {
        if (state.Dragging || state.HasUserMoved) return;
        Viewport? viewport = state.Panel.GetViewport();
        if (viewport == null) return;

        Vector2 viewportSize = viewport.GetVisibleRect().Size;
        float myWidth = state.Body.Visible ? ExpandedWidth : CollapsedWidth;
        float x = Math.Max(16f, viewportSize.X - myWidth - 18f);
        float y = 84f;
        state.Panel.Position = new Vector2(x, y);
    }

    private static void ClampInsideViewport(HudState state)
    {
        Viewport? viewport = state.Panel.GetViewport();
        if (viewport == null) return;

        Rect2 rect = viewport.GetVisibleRect();
        Vector2 pos = state.Panel.GlobalPosition;
        pos.X = Math.Clamp(pos.X, rect.Position.X, Math.Max(rect.Position.X, rect.End.X - state.Panel.Size.X));
        pos.Y = Math.Clamp(pos.Y, rect.Position.Y, Math.Max(rect.Position.Y, rect.End.Y - state.Panel.Size.Y));
        state.Panel.GlobalPosition = pos;
    }

    private static void OnHeaderInput(HudState state, InputEvent evt)
    {
        if (evt is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            state.Dragging = mouseButton.Pressed;
            state.DragOffset = state.Panel.GetGlobalMousePosition() - state.Panel.GlobalPosition;
            if (state.Dragging)
            {
                state.Tooltip.Hide();
                state.Panel.MoveToFront();
            }

            state.Header.AcceptEvent();
        }
        else if (evt is InputEventMouseMotion && state.Dragging)
        {
            Viewport? viewport = state.Panel.GetViewport();
            if (viewport == null) return;

            Rect2 rect = viewport.GetVisibleRect();
            Vector2 pos = state.Panel.GetGlobalMousePosition() - state.DragOffset;
            pos.X = Math.Clamp(pos.X, rect.Position.X, Math.Max(rect.Position.X, rect.End.X - state.Panel.Size.X));
            pos.Y = Math.Clamp(pos.Y, rect.Position.Y, Math.Max(rect.Position.Y, rect.End.Y - state.Panel.Size.Y));
            state.Panel.GlobalPosition = pos;
            state.HasUserMoved = true;
            state.Header.AcceptEvent();
        }
    }

    private static void UpdateContent(HudState state, bool force)
    {
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null) return;

        int actIndex = runState.CurrentActIndex;
        int totalFloor = runState.TotalFloor;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();
        contracts ??= new ContractRunState();
        contracts.Normalize();

        string hpRecent = _lastHpChange;
        string atkRecent = _lastAttackChange;
        string blkRecent = _lastBlockChange;
        bool waiting = _waitingForHostContract;
        string tagKey = string.Join(",", contracts.SelectedTagIds);
        string supKey = string.Join(",", config.EnabledSupportIds);
        ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
        IReadOnlyList<string> localColIds = contracts.GetPlayerCollectibleIds(localNetId);
        int pendingColPicks = contracts.GetPendingCollectiblePicks(localNetId);
        string colKey = $"{string.Join(",", localColIds)}#{pendingColPicks}";

        bool isAbyss = config.AbyssModeEnabled || contracts.AbyssModeActive;
        string signature =
            $"{actIndex}|{totalFloor}|{isAbyss}|{config.HpBonusBp}|{config.AttackBonusBp}|{config.BlockBonusBp}|" +
            $"{config.AttackMaxMultiplierBp}|{config.AttackMaxSingleHitDamage}|{config.ContractIntervalFloors}|" +
            $"{tagKey}|{supKey}|{colKey}|{contracts.LastProcessedMilestone}|{waiting}|{hpRecent}|{atkRecent}|{blkRecent}";

        if (!force && string.Equals(state.LastRenderedSignature, signature, StringComparison.Ordinal))
        {
            return;
        }

        state.LastRenderedSignature = signature;

        int actNumber = actIndex + 1;
        state.TitleLabel.Text = isAbyss
            ? $"🔥 絕境 A10+ // ACT {actNumber}·{totalFloor}F"
            : $"ACT {actNumber}  //  {totalFloor}F";
        state.TitleLabel.AddThemeColorOverride("font_color", isAbyss ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright);

        decimal extraHp = contracts.ExtraEnemyHpBonusFraction;
        decimal extraAtk = contracts.ExtraEnemyAttackBonusFraction;

        var currentSb = new StringBuilder();
        decimal curHpMult = config.GetHpMultiplier(actIndex, extraHp);
        decimal curAtkMult = config.GetAttackMultiplier(actIndex, extraAtk);
        decimal curBlkMult = config.GetBlockMultiplier(actIndex);

        if (actIndex <= 0 && extraHp <= 0m && extraAtk <= 0m)
        {
            currentSb.AppendLine("ACT 1 原版 100%（無加成）");
            currentSb.Append(
                $"基礎設定：血 +{DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp)}% ｜ " +
                $"攻 +{DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp)}% ｜ " +
                $"擋 +{DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp)}%");
        }
        else
        {
            string hpStr = DifficultyRunConfig.FormatMultiplierPercent(curHpMult);
            string atkStr = DifficultyRunConfig.FormatMultiplierPercent(curAtkMult);
            if (config.IsAttackMultiplierCapped(actIndex, extraAtk)) atkStr += "[MAX]";
            string blkStr = DifficultyRunConfig.FormatMultiplierPercent(curBlkMult);

            currentSb.AppendLine($"敵方血量 {hpStr}   ｜   敵方格擋 {blkStr}");
            currentSb.Append($"敵方攻擊 {atkStr}");
            if (config.AttackMaxSingleHitDamage > 0 && DifficultyCombatModel.ShouldApplySingleHitCap(runState, config, contracts))
            {
                currentSb.Append($"  （單下上限 {config.AttackMaxSingleHitDamage}）");
            }
        }

        state.CurrentActLabel.Text = currentSb.ToString();

        int nextActIndex = actIndex + 1;
        string nextHp = DifficultyRunConfig.FormatMultiplierPercent(config.GetHpMultiplier(nextActIndex, extraHp));
        string nextAtk = DifficultyRunConfig.FormatMultiplierPercent(config.GetAttackMultiplier(nextActIndex, extraAtk));
        if (config.IsAttackMultiplierCapped(nextActIndex, extraAtk)) nextAtk += "[MAX]";
        string nextBlk = DifficultyRunConfig.FormatMultiplierPercent(config.GetBlockMultiplier(nextActIndex));
        state.NextActLabel.Text = $"NEXT ACT {nextActIndex + 1} ： 血 {nextHp} ｜ 攻 {nextAtk} ｜ 擋 {nextBlk}";

        // 危機合約標頭
        var headerSb = new StringBuilder();
        if (config.HasAnySupportContract)
        {
            string supNames = string.Join(" · ", config.EnabledSupportIds
                .Select(id => SupportContractCatalog.TryGet(id, out SupportContractDefinition d) ? d.ShortLabel : id));
            headerSb.AppendLine($"★ 支援模式（總分 0）：{supNames}");
        }

        if (config.ContractIntervalFloors <= 0 && contracts.SelectedTagIds.Count == 0)
        {
            headerSb.Append("CRISIS // 本局未啟用危機合約");
        }
        else
        {
            ContractScoreBreakdown previewScore = ContractScoring.Calculate(config, contracts, totalFloor, isVictory: false);
            int nextFloor = (contracts.LastProcessedMilestone + 1) * Math.Max(1, config.ContractIntervalFloors);
            headerSb.Append(previewScore.IsSupportMode
                ? $"RISK Lv.{contracts.TotalRiskLevel}  ｜  支援模式（0 分）"
                : $"RISK Lv.{contracts.TotalRiskLevel}  ｜  預估 {previewScore.FinalScore:N0} 分");
            if (config.ContractIntervalFloors > 0)
            {
                headerSb.Append($"  ｜  下次 {nextFloor}F");
            }

            if (waiting)
            {
                headerSb.Append("\n等待房主選擇危機詞條...");
            }
            else if (contracts.SelectedTagIds.Count > 0)
            {
                headerSb.Append("\n已生效詞條（滑鼠懸停看效果）：");
            }
        }

        state.ContractHeaderLabel.Text = headerSb.ToString();

        // 只在詞條清單變動時重建按種類分組的標籤（Chips），避免不必要閃爍
        if (!string.Equals(state.LastChipsSignature, tagKey, StringComparison.Ordinal))
        {
            state.LastChipsSignature = tagKey;
            state.Tooltip.Hide();

            TacticalTheme.PopulateGroupedContractChips(
                state.ContractGroupsContainer,
                contracts.ActiveDefinitions,
                InnerWidth - 24f,
                onHover: (d, ctrl) => state.Tooltip.ShowFor(d, ctrl),
                onUnhover: () => state.Tooltip.Hide());

            state.ContractGroupsContainer.Visible = contracts.SelectedTagIds.Count > 0;
        }

        // 更新集成戰略收藏品進度與已收錄清單
        CollectibleAggregate localAgg = contracts.GetPlayerCollectibles(localNetId);
        int progress = contracts.GetNextCollectibleProgress();
        var colSb = new StringBuilder();
        colSb.Append($"集成戰略藏品 // 進度 {progress}/{CollectibleCatalog.RiskPerCollectible}  ｜  已收錄 {localAgg.OwnedCount} 件");
        if (localAgg.HasKingSetBonus)
        {
            colSb.Append("  ｜  👑 王者威儀");
        }
        else if (localAgg.KingPieceCount == 1)
        {
            colSb.Append("  ｜  👑 國王 1/2");
        }

        if (localColIds.Count > 0)
        {
            string names = string.Join(" · ", localColIds
                .Select(id => CollectibleCatalog.TryGet(id, out CollectibleDefinition d) ? d.Name : id));
            colSb.Append($"\n{names}");
        }

        state.CollectibleStatusLabel.Text = colSb.ToString();
        state.ClaimCollectibleButton.Visible = pendingColPicks > 0;
        if (pendingColPicks > 0)
        {
            state.ClaimCollectibleButton.Text = pendingColPicks > 1
                ? $"★ 領取集成戰略藏品（尚餘 {pendingColPicks} 次）"
                : "★ 領取集成戰略藏品（三選一）";
        }

        state.RecentChangeLabel.Text =
            $"最近生效 // 血 {hpRecent} ｜ 攻 {atkRecent} ｜ 擋 {blkRecent}";

        Callable.From(() => RefitHudSize(state)).CallDeferred();
    }
}
