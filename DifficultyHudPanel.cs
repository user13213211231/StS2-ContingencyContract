using System.Runtime.CompilerServices;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace ActDifficultyScaler;

/// <summary>
/// 局內左右貼邊三段式展開戰術 HUD（黑金／紅黑戰術簡約風）：
/// • 段 0（極簡側邊耳標，78px）：緊貼畫面左緣或右緣，只顯示危機等級、評級與展開鍵，完全不擋視野；
/// • 段 1（精簡摘要抽屜，316px）：顯示即時倍率、RISK 等級、目前分數與「距離下一評級（如 SS → SSS）」進度條、快捷鍵；
/// • 段 2（完整戰術面板，424px）：展開全部按種類分組的可懸停詞條小標籤、藏品清單與最近戰鬥換算！
/// 支援一鍵切換貼左／貼右並記住偏好，也可垂直拖曳調整高度（拖過畫面中線自動吸邊換側）。
/// </summary>
public static class DifficultyHudPanel
{
    private const string AttachmentId = "act_difficulty_hud";
    private const string NodeName = "ActDifficultyScalerHud";

    private const float EarWidth = 82f;
    private const float CompactWidth = 318f;
    private const float FullWidth = 424f;

    private sealed class HudState
    {
        public NRun Parent { get; }
        public PanelContainer Panel { get; }
        public MarginContainer RootMargin { get; set; } = null!;

        // === 段 0：極簡側邊耳標 ===
        public VBoxContainer EarContainer { get; set; } = null!;
        public Label EarRiskLabel { get; set; } = null!;
        public Label EarGradeLabel { get; set; } = null!;
        public Button EarExpandButton { get; set; } = null!;
        public Button EarClaimButton { get; set; } = null!;
        public Button EarFlipSideButton { get; set; } = null!;

        // === 段 1 & 2 共用容器 ===
        public VBoxContainer DrawerContainer { get; set; } = null!;
        public HBoxContainer Header { get; set; } = null!;
        public Label TitleLabel { get; set; } = null!;
        public Button FlipSideButton { get; set; } = null!;
        public Button StageToggleButton { get; set; } = null!;
        public Button CollapseToEarButton { get; set; } = null!;

        // 段 1 精簡摘要區（段 1 與段 2 皆顯示）
        public VBoxContainer SummarySection { get; set; } = null!;
        public Label CurrentActLabel { get; set; } = null!;
        public Label GradeBadgeLabel { get; set; } = null!;
        public Label ScoreSummaryLabel { get; set; } = null!;
        public Label NextGradeLabel { get; set; } = null!;
        public ProgressBar NextGradeProgressBar { get; set; } = null!;
        public Button QuickClaimCollectibleButton { get; set; } = null!;
        public Button SamiFoldartalButton { get; set; } = null!;

        // 段 2 完整展開區（僅段 2 顯示）
        public VBoxContainer DetailSection { get; set; } = null!;
        public Label NextActLabel { get; set; } = null!;
        public Label ContractHeaderLabel { get; set; } = null!;
        public VBoxContainer ContractGroupsContainer { get; set; } = null!;
        public Label CollectibleStatusLabel { get; set; } = null!;
        public Label RecentChangeLabel { get; set; } = null!;

        public TacticalTooltipPopup Tooltip { get; set; } = null!;
        public Godot.Timer PollTimer { get; set; } = null!;

        public bool DockRight { get; set; } = true;
        public int ExpandStage { get; set; } = 1; // 0 = 耳標, 1 = 精簡摘要, 2 = 完整面板
        public float DockY { get; set; } = 96f;

        public bool Dragging { get; set; }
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
                CustomMinimumSize = new Vector2(CompactWidth, 0f),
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
        SamiHudWidget.RefreshActive();
    }

    private static void Attach(NRun parent, PanelContainer panel)
    {
        if (States.TryGetValue(panel, out HudState? existing))
        {
            _active = existing;
            UpdateContent(existing, force: true);
            return;
        }

        DifficultyDefaults defaults = Entry.GetDefaults();
        var state = new HudState(parent, panel)
        {
            DockRight = defaults.HudDockRight,
            ExpandStage = Math.Clamp(defaults.HudExpandStage, 0, 2)
        };
        States.Add(panel, state);
        _active = state;
        panel.ZIndex = 120;

        state.Tooltip = TacticalTheme.CreateTooltipPopup(parent, zIndex: 240);

        var margin = new MarginContainer();
        panel.AddChild(margin);
        state.RootMargin = margin;

        var outerStack = new VBoxContainer();
        outerStack.AddThemeConstantOverride("separation", 0);
        margin.AddChild(outerStack);

        // ============================================================
        // 段 0：極簡側邊耳標（不擋戰鬥畫面）
        // ============================================================
        var earBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(EarWidth - 14f, 0f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        earBox.AddThemeConstantOverride("separation", 5);
        outerStack.AddChild(earBox);
        state.EarContainer = earBox;

        var earTopCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        TextureRect? earEmblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 26f);
        if (earEmblem != null)
        {
            earTopCenter.AddChild(earEmblem);
        }
        earBox.AddChild(earTopCenter);

        var earRiskLabel = new Label
        {
            Text = "Lv.0",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        earRiskLabel.AddThemeFontSizeOverride("font_size", 14);
        earRiskLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        earBox.AddChild(earRiskLabel);
        state.EarRiskLabel = earRiskLabel;

        var earGradeLabel = new Label
        {
            Text = "-",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        earGradeLabel.AddThemeFontSizeOverride("font_size", 15);
        earGradeLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        earBox.AddChild(earGradeLabel);
        state.EarGradeLabel = earGradeLabel;

        var earExpandBtn = new Button
        {
            Text = "◀ 展開",
            TooltipText = "展開精簡戰術摘要（第 2 段）",
            CustomMinimumSize = new Vector2(0f, 28f)
        };
        TacticalTheme.ApplyButtonStyle(earExpandBtn, TacticalButtonKind.GoldPrimary, 12);
        earExpandBtn.Pressed += () => SetStage(state, 1);
        earBox.AddChild(earExpandBtn);
        state.EarExpandButton = earExpandBtn;

        var earClaimBtn = new Button
        {
            Text = "★ 藏品",
            TooltipText = "尚有待領取的集成戰略藏品！點擊領取",
            CustomMinimumSize = new Vector2(0f, 26f),
            Visible = false
        };
        TacticalTheme.ApplyButtonStyle(earClaimBtn, TacticalButtonKind.CrimsonPrimary, 11);
        earClaimBtn.Pressed += () => OpenCollectibleOverlay(state);
        earBox.AddChild(earClaimBtn);
        state.EarClaimButton = earClaimBtn;

        var earFlipBtn = new Button
        {
            Text = "⇄ 換邊",
            TooltipText = "將側邊面板切換至畫面左側／右側",
            CustomMinimumSize = new Vector2(0f, 24f)
        };
        TacticalTheme.ApplyButtonStyle(earFlipBtn, TacticalButtonKind.Ghost, 11);
        earFlipBtn.Pressed += () => FlipDockSide(state);
        earBox.AddChild(earFlipBtn);
        state.EarFlipSideButton = earFlipBtn;

        earBox.GuiInput += evt => OnDragInput(state, earBox, evt);

        // ============================================================
        // 段 1 & 段 2：展開抽屜主體
        // ============================================================
        var drawerBox = new VBoxContainer();
        drawerBox.AddThemeConstantOverride("separation", 7);
        outerStack.AddChild(drawerBox);
        state.DrawerContainer = drawerBox;

        // 標題列（可上下拖曳，拖過中線自動貼左右邊）
        var header = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        header.AddThemeConstantOverride("separation", 5);
        drawerBox.AddChild(header);
        state.Header = header;

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 24f);
        if (emblem != null)
        {
            header.AddChild(emblem);
        }

        var titleLabel = new Label
        {
            Text = "ACT 1 · 0F",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 15);
        titleLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        header.AddChild(titleLabel);
        state.TitleLabel = titleLabel;

        var flipBtn = new Button
        {
            Text = "⇄",
            TooltipText = "切換貼齊畫面左側／右側",
            CustomMinimumSize = new Vector2(32f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(flipBtn, TacticalButtonKind.Ghost, 12);
        flipBtn.Pressed += () => FlipDockSide(state);
        header.AddChild(flipBtn);
        state.FlipSideButton = flipBtn;

        var stageToggleBtn = new Button
        {
            Text = "詳情",
            TooltipText = "切換精簡摘要（段 2）與完整詞條面板（段 3）",
            CustomMinimumSize = new Vector2(48f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(stageToggleBtn, TacticalButtonKind.GoldPrimary, 12);
        stageToggleBtn.Pressed += () => SetStage(state, state.ExpandStage == 2 ? 1 : 2);
        header.AddChild(stageToggleBtn);
        state.StageToggleButton = stageToggleBtn;

        var collapseEarBtn = new Button
        {
            Text = "▶",
            TooltipText = "收合為極簡側邊耳標（段 1）",
            CustomMinimumSize = new Vector2(32f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(collapseEarBtn, TacticalButtonKind.Ghost, 12);
        collapseEarBtn.Pressed += () => SetStage(state, 0);
        header.AddChild(collapseEarBtn);
        state.CollapseToEarButton = collapseEarBtn;

        header.GuiInput += evt => OnDragInput(state, header, evt);

        // === 段 1：精簡摘要區（段 1 與段 2 皆顯示） ===
        var summarySection = new VBoxContainer();
        summarySection.AddThemeConstantOverride("separation", 6);
        drawerBox.AddChild(summarySection);
        state.SummarySection = summarySection;

        summarySection.AddChild(TacticalTheme.CreateDivider(TacticalTheme.GoldDim));

        // 精簡數據卡：目前章節倍率
        var actBlock = new PanelContainer();
        actBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Gold));
        summarySection.AddChild(actBlock);

        var actVBox = new VBoxContainer();
        actVBox.AddThemeConstantOverride("separation", 4);
        actBlock.AddChild(actVBox);

        var currentActLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        currentActLabel.AddThemeFontSizeOverride("font_size", 14);
        currentActLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        actVBox.AddChild(currentActLabel);
        state.CurrentActLabel = currentActLabel;

        // 評級＋距離下一評級進度卡（段 1 核心亮點！）
        var scoreBlock = new PanelContainer();
        scoreBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Crimson));
        summarySection.AddChild(scoreBlock);

        var scoreVBox = new VBoxContainer();
        scoreVBox.AddThemeConstantOverride("separation", 5);
        scoreBlock.AddChild(scoreVBox);

        var scoreTopRow = new HBoxContainer();
        scoreTopRow.AddThemeConstantOverride("separation", 8);
        scoreVBox.AddChild(scoreTopRow);

        var gradeBadgeLabel = new Label
        {
            Text = "-",
            CustomMinimumSize = new Vector2(46f, 0f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        gradeBadgeLabel.AddThemeFontSizeOverride("font_size", 22);
        gradeBadgeLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        scoreTopRow.AddChild(gradeBadgeLabel);
        state.GradeBadgeLabel = gradeBadgeLabel;

        var scoreSummaryLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        scoreSummaryLabel.AddThemeFontSizeOverride("font_size", 13);
        scoreSummaryLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        scoreTopRow.AddChild(scoreSummaryLabel);
        state.ScoreSummaryLabel = scoreSummaryLabel;

        var nextGradeLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        nextGradeLabel.AddThemeFontSizeOverride("font_size", 12);
        nextGradeLabel.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        scoreVBox.AddChild(nextGradeLabel);
        state.NextGradeLabel = nextGradeLabel;

        var progressBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 0,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0f, 8f)
        };
        progressBar.AddThemeStyleboxOverride("background", new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.15f, 0.19f, 0.95f),
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3
        });
        progressBar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
        {
            BgColor = TacticalTheme.GoldBright,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3
        });
        scoreVBox.AddChild(progressBar);
        state.NextGradeProgressBar = progressBar;

        // 快捷操作列（數值面板 + 詞條圖鑑）
        var quickBtnRow = new HBoxContainer();
        quickBtnRow.AddThemeConstantOverride("separation", 6);
        summarySection.AddChild(quickBtnRow);

        var statsButton = new Button
        {
            Text = "玩家數值",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 28f)
        };
        TacticalTheme.ApplyButtonStyle(statsButton, TacticalButtonKind.GoldPrimary, 12);
        statsButton.Pressed += () =>
        {
            state.Tooltip.Hide();
            PlayerStatsOverlay.Open(parent);
        };
        quickBtnRow.AddChild(statsButton);

        var codexButton = new Button
        {
            Text = "詞條圖鑑",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 28f)
        };
        TacticalTheme.ApplyButtonStyle(codexButton, TacticalButtonKind.CrimsonPrimary, 12);
        codexButton.Pressed += () =>
        {
            state.Tooltip.Hide();
            ContractCodexOverlay.Open(parent);
        };
        quickBtnRow.AddChild(codexButton);

        var quickClaimBtn = new Button
        {
            Text = "★ 領取集成戰略藏品",
            CustomMinimumSize = new Vector2(0f, 30f),
            Visible = false
        };
        TacticalTheme.ApplyButtonStyle(quickClaimBtn, TacticalButtonKind.GoldPrimary, 13);
        quickClaimBtn.Pressed += () => OpenCollectibleOverlay(state);
        summarySection.AddChild(quickClaimBtn);
        state.QuickClaimCollectibleButton = quickClaimBtn;

        var samiFoldartalBtn = new Button
        {
            Text = "❄️ 坍縮 Lv.0 · 密文板宣告",
            CustomMinimumSize = new Vector2(0f, 30f),
            Visible = false,
            TooltipText = "開啟《探索者的銀凇止境》坍縮範式與密文板宣告面板"
        };
        TacticalTheme.ApplyButtonStyle(samiFoldartalBtn, TacticalButtonKind.SupportBlue, 12);
        samiFoldartalBtn.Pressed += () =>
        {
            state.Tooltip.Hide();
            SamiFoldartalOverlay.Open(parent);
        };
        summarySection.AddChild(samiFoldartalBtn);
        state.SamiFoldartalButton = samiFoldartalBtn;

        // ============================================================
        // 段 2：完整戰術詳細區（僅段 2 顯示）
        // ============================================================
        var detailSection = new VBoxContainer();
        detailSection.AddThemeConstantOverride("separation", 7);
        drawerBox.AddChild(detailSection);
        state.DetailSection = detailSection;

        var nextActLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        nextActLabel.AddThemeFontSizeOverride("font_size", 13);
        nextActLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        detailSection.AddChild(nextActLabel);
        state.NextActLabel = nextActLabel;

        // 已選危機合約分組標籤區
        var contractBlock = new PanelContainer();
        contractBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Crimson));
        detailSection.AddChild(contractBlock);

        var contractVBox = new VBoxContainer();
        contractVBox.AddThemeConstantOverride("separation", 6);
        contractBlock.AddChild(contractVBox);

        var contractHeaderLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        contractHeaderLabel.AddThemeFontSizeOverride("font_size", 13);
        contractHeaderLabel.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        contractVBox.AddChild(contractHeaderLabel);
        state.ContractHeaderLabel = contractHeaderLabel;

        var groupsContainer = new VBoxContainer
        {
            Visible = false
        };
        groupsContainer.AddThemeConstantOverride("separation", 6);
        contractVBox.AddChild(groupsContainer);
        state.ContractGroupsContainer = groupsContainer;

        // 集成戰略藏品進度與清單
        var colBlock = new PanelContainer();
        colBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.BenefitEmerald));
        detailSection.AddChild(colBlock);

        var colStatusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        colStatusLabel.AddThemeFontSizeOverride("font_size", 12);
        colStatusLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        colBlock.AddChild(colStatusLabel);
        state.CollectibleStatusLabel = colStatusLabel;

        // 最近戰鬥換算
        var recentLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        recentLabel.AddThemeFontSizeOverride("font_size", 12);
        recentLabel.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        detailSection.AddChild(recentLabel);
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

        ApplyStageVisuals(state, persist: false);
        Callable.From(() => EnsureFrontAndPosition(state)).CallDeferred();
        SceneTree? tree = panel.GetTree();
        if (tree != null)
        {
            SceneTreeTimer settleTimer = tree.CreateTimer(0.2);
            settleTimer.Timeout += () => EnsureFrontAndPosition(state);
        }

        UpdateContent(state, force: true);
    }

    private static void OpenCollectibleOverlay(HudState state)
    {
        RunState? rs = RunManager.Instance?.DebugOnlyGetState();
        if (rs != null)
        {
            state.Tooltip.Hide();
            CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(rs);
        }
    }

    private static void SetStage(HudState state, int stage)
    {
        state.ExpandStage = Math.Clamp(stage, 0, 2);
        state.Tooltip.Hide();
        ApplyStageVisuals(state, persist: true);
        RefitHudSize(state);
    }

    private static void FlipDockSide(HudState state)
    {
        state.DockRight = !state.DockRight;
        state.Tooltip.Hide();
        ApplyStageVisuals(state, persist: true);
        RefitHudSize(state);
    }

    private static void ApplyStageVisuals(HudState state, bool persist)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;

        bool isEar = state.ExpandStage == 0;
        bool isFull = state.ExpandStage == 2;
        bool dockRight = state.DockRight;

        state.EarContainer.Visible = isEar;
        state.DrawerContainer.Visible = !isEar;
        state.DetailSection.Visible = isFull;

        // 依左右貼邊動態調整邊框樣式（貼邊側無圓角，朝螢幕內側帶金色/緋紅戰術邊條）
        var style = new StyleBoxFlat
        {
            BgColor = TacticalTheme.ObsidianBg,
            BorderColor = TacticalTheme.Gold,
            BorderWidthTop = 2,
            BorderWidthBottom = 1,
            BorderWidthLeft = dockRight ? 3 : 0,
            BorderWidthRight = dockRight ? 0 : 3,
            CornerRadiusTopLeft = dockRight ? 6 : 0,
            CornerRadiusBottomLeft = dockRight ? 6 : 0,
            CornerRadiusTopRight = dockRight ? 0 : 6,
            CornerRadiusBottomRight = dockRight ? 0 : 6,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(dockRight ? -3f : 3f, 3f)
        };
        state.Panel.AddThemeStyleboxOverride("panel", style);

        int padH = isEar ? 7 : 12;
        int padV = isEar ? 8 : 10;
        state.RootMargin.AddThemeConstantOverride("margin_left", padH);
        state.RootMargin.AddThemeConstantOverride("margin_right", padH);
        state.RootMargin.AddThemeConstantOverride("margin_top", padV);
        state.RootMargin.AddThemeConstantOverride("margin_bottom", padV);

        // 調整箭頭方向符合目前貼邊側
        state.EarExpandButton.Text = dockRight ? "◀ 展開" : "展開 ▶";
        state.CollapseToEarButton.Text = dockRight ? "▶" : "◀";
        state.StageToggleButton.Text = isFull ? "精簡" : "詳情";

        float innerW = GetTargetWidth(state.ExpandStage) - (padH * 2f);
        state.DrawerContainer.CustomMinimumSize = new Vector2(Math.Max(60f, innerW), 0f);
        state.SummarySection.CustomMinimumSize = new Vector2(Math.Max(60f, innerW), 0f);
        state.DetailSection.CustomMinimumSize = new Vector2(Math.Max(60f, innerW), 0f);

        if (persist)
        {
            Entry.SaveHudPreferences(state.DockRight, state.ExpandStage);
        }
    }

    private static float GetTargetWidth(int stage) => stage switch
    {
        0 => EarWidth,
        1 => CompactWidth,
        _ => FullWidth
    };

    private static void RefitHudSize(HudState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;

        float targetWidth = GetTargetWidth(state.ExpandStage);
        state.Panel.CustomMinimumSize = new Vector2(targetWidth, 0f);
        state.Panel.Size = new Vector2(targetWidth, 0f);
        state.Panel.ResetSize();
        SnapToDockedEdge(state);
    }

    private static void EnsureFrontAndPosition(HudState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel) || !GodotObject.IsInstanceValid(state.Parent)) return;
        state.Panel.MoveToFront();
        RefitHudSize(state);
    }

    private static void SnapToDockedEdge(HudState state)
    {
        if (state.Dragging) return;
        Viewport? viewport = state.Panel.GetViewport();
        if (viewport == null) return;

        Rect2 rect = viewport.GetVisibleRect();
        float width = Math.Max(GetTargetWidth(state.ExpandStage), state.Panel.Size.X);
        float height = state.Panel.Size.Y;

        float x = state.DockRight
            ? Math.Max(rect.Position.X, rect.End.X - width)
            : rect.Position.X;
        float maxY = Math.Max(rect.Position.Y + 48f, rect.End.Y - height - 12f);
        float y = Math.Clamp(state.DockY, rect.Position.Y + 48f, maxY);

        state.DockY = y;
        state.Panel.GlobalPosition = new Vector2(x, y);
    }

    private static void OnDragInput(HudState state, Control dragHandle, InputEvent evt)
    {
        if (evt is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed)
            {
                state.Dragging = true;
                state.DragOffset = state.Panel.GetGlobalMousePosition() - state.Panel.GlobalPosition;
                state.Tooltip.Hide();
                state.Panel.MoveToFront();
            }
            else if (state.Dragging)
            {
                state.Dragging = false;
                // 放開滑鼠時依面板中心點所在半邊自動吸附至左緣或右緣
                Viewport? vp = state.Panel.GetViewport();
                if (vp != null)
                {
                    Rect2 rect = vp.GetVisibleRect();
                    float centerX = state.Panel.GlobalPosition.X + (state.Panel.Size.X * 0.5f);
                    bool newDockRight = centerX >= rect.Position.X + (rect.Size.X * 0.5f);
                    state.DockY = state.Panel.GlobalPosition.Y;
                    if (newDockRight != state.DockRight)
                    {
                        state.DockRight = newDockRight;
                        ApplyStageVisuals(state, persist: true);
                    }
                    SnapToDockedEdge(state);
                }
            }

            dragHandle.AcceptEvent();
        }
        else if (evt is InputEventMouseMotion && state.Dragging)
        {
            Viewport? viewport = state.Panel.GetViewport();
            if (viewport == null) return;

            Rect2 rect = viewport.GetVisibleRect();
            Vector2 pos = state.Panel.GetGlobalMousePosition() - state.DragOffset;
            pos.X = Math.Clamp(pos.X, rect.Position.X, Math.Max(rect.Position.X, rect.End.X - state.Panel.Size.X));
            pos.Y = Math.Clamp(pos.Y, rect.Position.Y + 40f, Math.Max(rect.Position.Y + 40f, rect.End.Y - state.Panel.Size.Y));
            state.Panel.GlobalPosition = pos;
            state.DockY = pos.Y;
            dragHandle.AcceptEvent();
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

        string samiKey = contracts.Sami.Enabled
            ? $"{contracts.Sami.CollapseValue}|{contracts.Sami.DamageHitCounter}|{contracts.Sami.ActiveParadigms.Count}|{contracts.Sami.OwnedFoldartals.Count}|{contracts.Sami.DominionMapCoords.Count}"
            : "off";
        bool isAbyss = config.AbyssModeEnabled || contracts.AbyssModeActive;
        string signature =
            $"{state.ExpandStage}|{state.DockRight}|{actIndex}|{totalFloor}|{isAbyss}|{config.HpBonusBp}|{config.AttackBonusBp}|{config.BlockBonusBp}|" +
            $"{config.AttackMaxMultiplierBp}|{config.AttackMaxSingleHitDamage}|{config.ContractIntervalFloors}|" +
            $"{tagKey}|{supKey}|{colKey}|{samiKey}|{contracts.LastProcessedMilestone}|{waiting}|{hpRecent}|{atkRecent}|{blkRecent}";

        if (!force && string.Equals(state.LastRenderedSignature, signature, StringComparison.Ordinal))
        {
            return;
        }

        state.LastRenderedSignature = signature;

        int actNumber = actIndex + 1;
        state.TitleLabel.Text = isAbyss
            ? $"🔥 絕境 · ACT {actNumber}·{totalFloor}F"
            : $"ACT {actNumber} // {totalFloor}F";
        state.TitleLabel.AddThemeColorOverride("font_color", isAbyss ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright);

        // 評分與下一評級進度計算（以「若此刻通關」預估分數顯示，讓目標感更貼近結算評級！）
        ContractScoreBreakdown previewScore = ContractScoring.Calculate(config, contracts, totalFloor, isVictory: true);
        Color gradeColor = TacticalTheme.GetGradeColor(previewScore.Grade);

        // 更新段 0 耳標
        state.EarRiskLabel.Text = isAbyss ? $"🔥 Lv.{contracts.TotalRiskLevel}" : $"Lv.{contracts.TotalRiskLevel}";
        state.EarRiskLabel.AddThemeColorOverride("font_color", isAbyss ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright);
        state.EarGradeLabel.Text = previewScore.Grade;
        state.EarGradeLabel.AddThemeColorOverride("font_color", gradeColor);
        state.EarClaimButton.Visible = pendingColPicks > 0;

        // 更新段 1 評級與進度條
        state.GradeBadgeLabel.Text = previewScore.Grade;
        state.GradeBadgeLabel.AddThemeColorOverride("font_color", gradeColor);

        int nextFloor = (contracts.LastProcessedMilestone + 1) * Math.Max(1, config.ContractIntervalFloors);
        if (previewScore.IsSupportMode)
        {
            state.ScoreSummaryLabel.Text = $"RISK Lv.{contracts.TotalRiskLevel}（支援模式 0 分）";
            state.NextGradeLabel.Text = "啟用支援合約不計分";
            state.NextGradeProgressBar.Value = 0;
        }
        else
        {
            string nextFloorTag = config.ContractIntervalFloors > 0 ? $" · 下次 {nextFloor}F" : string.Empty;
            state.ScoreSummaryLabel.Text = $"RISK Lv.{contracts.TotalRiskLevel}{nextFloorTag}\n通關預估：{previewScore.FinalScore:N0} PTS";

            var (nextGrade, remPts, nextThreshold, gradeProgress) = ContractScoring.GetNextGradeInfo(previewScore.FinalScore);
            if (!string.IsNullOrEmpty(nextGrade))
            {
                state.NextGradeLabel.Text = $"{previewScore.Grade} → {nextGrade}（尚差 {remPts:N0} 分 / 目標 {nextThreshold:N0}）";
                state.NextGradeProgressBar.Value = gradeProgress * 100.0;
            }
            else
            {
                state.NextGradeLabel.Text = "★ 已達成最高評級【EX 絕境巔峰】！";
                state.NextGradeProgressBar.Value = 100.0;
            }

            if (state.NextGradeProgressBar.GetThemeStylebox("fill") is StyleBoxFlat fillBox)
            {
                fillBox.BgColor = gradeColor;
            }
        }

        // 更新段 1 倍率卡
        decimal extraHp = contracts.ExtraEnemyHpBonusFraction;
        decimal extraAtk = contracts.ExtraEnemyAttackBonusFraction;
        decimal extraBlk = contracts.ExtraEnemyBlockBonusFraction;

        var currentSb = new StringBuilder();
        decimal curHpMult = config.GetHpMultiplier(actIndex, extraHp);
        decimal curAtkMult = config.GetAttackMultiplier(actIndex, extraAtk);
        decimal curBlkMult = DifficultyMath.CalculateActMultiplier(actIndex, config.BlockBonusBp, 0, extraBlk);

        if (actIndex <= 0 && extraHp <= 0m && extraAtk <= 0m && extraBlk <= 0m)
        {
            currentSb.AppendLine("ACT 1 原版 100%（無加成）");
            currentSb.Append(
                $"基礎：血 +{DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp)}%｜" +
                $"攻 +{DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp)}%｜" +
                $"擋 +{DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp)}%");
            if (config.AttackMaxSingleHitDamage > 0)
            {
                currentSb.Append($"\n單下傷害上限：{config.AttackMaxSingleHitDamage}");
            }
        }
        else
        {
            string hpStr = DifficultyRunConfig.FormatMultiplierPercent(curHpMult);
            string atkStr = DifficultyRunConfig.FormatMultiplierPercent(curAtkMult);
            if (config.IsAttackMultiplierCapped(actIndex, extraAtk)) atkStr += "[MAX]";
            string blkStr = DifficultyRunConfig.FormatMultiplierPercent(curBlkMult);

            currentSb.Append($"敵方 血 {hpStr} ｜ 攻 {atkStr} ｜ 擋 {blkStr}");
            if (config.AttackMaxSingleHitDamage > 0 && DifficultyCombatModel.ShouldApplySingleHitCap(runState, config, contracts))
            {
                currentSb.Append($"\n單下傷害上限：{config.AttackMaxSingleHitDamage}");
            }
        }

        state.CurrentActLabel.Text = currentSb.ToString();

        // 更新藏品領取鍵
        state.QuickClaimCollectibleButton.Visible = pendingColPicks > 0;
        if (pendingColPicks > 0)
        {
            state.QuickClaimCollectibleButton.Text = pendingColPicks > 1
                ? $"★ 領取集成戰略藏品（尚餘 {pendingColPicks} 次）"
                : "★ 領取集成戰略藏品（三選一）";
        }

        // 銀凇止境 DLC 已有獨立左上角專屬面板（SamiHudWidget），此處保留低調快捷開啟鈕以防玩家收起或找不到時可快速呼出
        state.SamiFoldartalButton.Visible = contracts.Sami.Enabled;
        if (contracts.Sami.Enabled)
        {
            state.SamiFoldartalButton.Text =
                $"❄️ 銀凇密文宣告台 (Lv.{contracts.Sami.CollapseLevel} · {contracts.Sami.OwnedFoldartals.Count}板)";
        }

        // === 段 2 詳細區內容 ===
        int nextActIndex = actIndex + 1;
        string nextHp = DifficultyRunConfig.FormatMultiplierPercent(config.GetHpMultiplier(nextActIndex, extraHp));
        string nextAtk = DifficultyRunConfig.FormatMultiplierPercent(config.GetAttackMultiplier(nextActIndex, extraAtk));
        if (config.IsAttackMultiplierCapped(nextActIndex, extraAtk)) nextAtk += "[MAX]";
        string nextBlk = DifficultyRunConfig.FormatMultiplierPercent(DifficultyMath.CalculateActMultiplier(nextActIndex, config.BlockBonusBp, 0, extraBlk));
        state.NextActLabel.Text = $"NEXT ACT {nextActIndex + 1}：血 {nextHp} ｜ 攻 {nextAtk} ｜ 擋 {nextBlk}";

        var headerSb = new StringBuilder();
        if (config.HasAnySupportContract)
        {
            string supNames = string.Join(" · ", config.EnabledSupportIds
                .Select(id => SupportContractCatalog.TryGet(id, out SupportContractDefinition d) ? d.ShortLabel : id));
            headerSb.AppendLine($"★ 支援模式：{supNames}");
        }

        if (config.ContractIntervalFloors <= 0 && contracts.SelectedTagIds.Count == 0)
        {
            headerSb.Append("CRISIS // 本局未啟用危機合約");
        }
        else if (waiting)
        {
            headerSb.Append("等待房主選擇危機詞條...");
        }
        else if (contracts.SelectedTagIds.Count > 0)
        {
            headerSb.Append($"已簽署 {contracts.SelectedTagIds.Count} 項協議（懸停看效果）：");
        }
        else
        {
            headerSb.Append("尚未簽署危機合約詞條。");
        }

        state.ContractHeaderLabel.Text = headerSb.ToString();

        if (!string.Equals(state.LastChipsSignature, tagKey, StringComparison.Ordinal))
        {
            state.LastChipsSignature = tagKey;
            state.Tooltip.Hide();

            TacticalTheme.PopulateGroupedContractChips(
                state.ContractGroupsContainer,
                contracts.ActiveDefinitions,
                FullWidth - 48f,
                onHover: (d, ctrl) => state.Tooltip.ShowFor(d, ctrl),
                onUnhover: () => state.Tooltip.Hide());

            state.ContractGroupsContainer.Visible = contracts.SelectedTagIds.Count > 0;
        }

        CollectibleAggregate localAgg = contracts.GetPlayerCollectibles(localNetId);
        int progress = contracts.GetNextCollectibleProgress();
        var colSb = new StringBuilder();
        colSb.Append($"集成戰略藏品 // {progress}/{CollectibleCatalog.RiskPerCollectible} ｜ 已收錄 {localAgg.OwnedCount} 件");
        if (localAgg.HasKingSetBonus)
        {
            colSb.Append(" ｜ 👑 王者威儀");
        }
        else if (localAgg.KingPieceCount == 1)
        {
            colSb.Append(" ｜ 👑 國王 1/2");
        }

        if (localColIds.Count > 0)
        {
            string names = string.Join(" · ", localColIds
                .Select(id => CollectibleCatalog.TryGet(id, out CollectibleDefinition d) ? d.Name : id));
            colSb.Append($"\n{names}");
        }

        state.CollectibleStatusLabel.Text = colSb.ToString();
        state.RecentChangeLabel.Text = $"最近生效 // 血 {hpRecent} ｜ 攻 {atkRecent} ｜ 擋 {blkRecent}";

        Callable.From(() => RefitHudSize(state)).CallDeferred();
    }
}
