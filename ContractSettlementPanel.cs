using System.Text;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace ActDifficultyScaler;

/// <summary>
/// 結算畫面（NGameOverScreen）的危機合約戰術結算報告面板（黑金／紅黑戰術簡約風，詞條支援滑鼠懸停查看詳細效果）。
/// </summary>
public static class ContractSettlementPanel
{
    private const string AttachmentId = "act_difficulty_settlement";
    private const string NodeName = "ActDifficultySettlementPanel";
    private const float PanelWidth = 438f;
    private const float InnerWidth = 406f;

    public static void Register()
    {
        ModNodeAttachmentRegistry.For(Entry.ModId).RegisterReadyChild<NGameOverScreen, PanelContainer>(
            AttachmentId,
            _ => new PanelContainer
            {
                Name = NodeName,
                MouseFilter = Control.MouseFilterEnum.Stop,
                CustomMinimumSize = new Vector2(PanelWidth, 0f),
                ZIndex = 160
            },
            Attach,
            new NodeAttachmentOptions
            {
                Name = NodeName,
                DuplicatePolicy = NodeAttachmentDuplicatePolicy.ReplaceExistingByName,
                SetupTiming = NodeAttachmentSetupTiming.AfterAdd
            });
    }

    private static void Attach(NGameOverScreen screen, PanelContainer panel)
    {
        RunState? runState = Traverse.Create(screen).Field<RunState>("_runState").Value
                             ?? RunManager.Instance?.DebugOnlyGetState();
        if (runState == null)
        {
            panel.Visible = false;
            return;
        }

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();
        contracts ??= new ContractRunState();
        contracts.Normalize();

        if (!config.HasAnyActiveRule && contracts.SelectedTagIds.Count == 0)
        {
            panel.Visible = false;
            return;
        }

        RunHistory? history = Traverse.Create(screen).Field<RunHistory>("_history").Value
                              ?? RunManager.Instance?.History;
        bool isVictory = history?.Win ?? (runState.CurrentRoom?.IsVictoryRoom ?? false);
        int totalFloors = runState.TotalFloor;

        ContractScoreBreakdown score = ContractScoring.Calculate(config, contracts, totalFloors, isVictory);
        TacticalTooltipPopup tooltip = TacticalTheme.CreateTooltipPopup(screen, zIndex: 250);

        panel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: !isVictory));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        panel.AddChild(margin);

        var rootBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        rootBox.AddThemeConstantOverride("separation", 8);
        margin.AddChild(rootBox);

        // 標題列
        var header = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        header.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(header);

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 26f);
        if (emblem != null)
        {
            header.AddChild(emblem);
        }

        var title = new Label
        {
            Text = "尖塔行動 // 作戰結算報告",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        header.AddChild(title);

        var collapseBtn = new Button
        {
            Text = "收合",
            CustomMinimumSize = new Vector2(54f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(collapseBtn, TacticalButtonKind.Ghost, 13);
        header.AddChild(collapseBtn);

        var body = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        body.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(body);

        body.AddChild(TacticalTheme.CreateDivider(TacticalTheme.GoldDim));

        // 評級＋總分高亮塊
        Color gradeColor = TacticalTheme.GetGradeColor(score.Grade);
        var scoreBox = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        scoreBox.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(gradeColor));
        body.AddChild(scoreBox);

        var scoreRow = new HBoxContainer();
        scoreRow.AddThemeConstantOverride("separation", 12);
        scoreBox.AddChild(scoreRow);

        var rankLabel = new Label
        {
            Text = score.Grade
        };
        rankLabel.AddThemeFontSizeOverride("font_size", 32);
        rankLabel.AddThemeColorOverride("font_color", gradeColor);
        scoreRow.AddChild(rankLabel);

        var scoreCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        scoreRow.AddChild(scoreCol);

        var totalScoreLabel = new Label
        {
            Text = $"{score.FinalScore:N0} PTS"
        };
        totalScoreLabel.AddThemeFontSizeOverride("font_size", 22);
        totalScoreLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        scoreCol.AddChild(totalScoreLabel);

        var riskSummaryLabel = new Label
        {
            Text = score.IsSupportMode
                ? $"RISK Lv.{score.TotalRiskLevel}  ｜  已啟用支援合約（本局不計分）"
                : score.AbyssBonusMultiplier > 1m
                    ? $"🔥 絕境協議 A10+  ｜  RISK Lv.{score.TotalRiskLevel}  ｜  {(isVictory ? "絕境通關 ×1.5" : "作戰終止 ×1.0")}"
                    : $"RISK Lv.{score.TotalRiskLevel}  ｜  {(isVictory ? "作戰成功 ×1.5" : "作戰終止 ×1.0")}"
        };
        riskSummaryLabel.AddThemeFontSizeOverride("font_size", 13);
        riskSummaryLabel.AddThemeColorOverride("font_color", score.IsSupportMode ? TacticalTheme.SupportBlueBright : TacticalTheme.Gold);
        scoreCol.AddChild(riskSummaryLabel);

        // 明細拆解
        var breakdownSb = new StringBuilder();
        breakdownSb.AppendLine($"到達進度：ACT {runState.CurrentActIndex + 1} · {totalFloors}F（簽署 {contracts.SelectedTagIds.Count} / 跳過 {contracts.SkippedCount}）");
        if (score.IsSupportMode)
        {
            string supList = string.Join("、", config.EnabledSupportIds
                .Select(id => SupportContractCatalog.TryGet(id, out SupportContractDefinition d) ? d.Name : id));
            breakdownSb.Append($"• 已啟用支援合約：{supList}\n• 依危機合約規則，使用支援合約通關不計入風險分數。");
        }
        else
        {
            breakdownSb.AppendLine($"• 詞條基礎分：+{score.BaseContractScore:N0}");
            breakdownSb.AppendLine($"• 樓層推進分（{totalFloors}F × Lv.{score.TotalRiskLevel} × {ContractScoring.FloorProgressWeightPerRisk}）：+{score.FloorProgressScore:N0}");
            breakdownSb.Append($"• 章節難度係數：×{score.ActDifficultyBonusMultiplier:0.00}");
            if (score.AbyssBonusMultiplier > 1m)
            {
                breakdownSb.Append($"\n• 🔥 絕境協議加成（A10+ 無正收益・3 Boss）：×{score.AbyssBonusMultiplier:0.00}");
            }
            var (nextGrade, remPts, _, _) = ContractScoring.GetNextGradeInfo(score.FinalScore);
            if (!string.IsNullOrEmpty(nextGrade))
            {
                breakdownSb.Append($"\n• 距下一評級 {nextGrade} 尚差：{remPts:N0} PTS");
            }
            else if (score.Grade == "EX")
            {
                breakdownSb.Append("\n• ★ 已達成最高評級【EX 絕境巔峰】！");
            }
        }

        var breakdownLabel = new Label
        {
            Text = breakdownSb.ToString(),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        breakdownLabel.AddThemeFontSizeOverride("font_size", 14);
        breakdownLabel.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        body.AddChild(breakdownLabel);

        body.AddChild(TacticalTheme.CreateDivider());

        // 已簽署協議標籤區（可懸停看效果）
        var tagsBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        tagsBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Crimson));
        body.AddChild(tagsBlock);

        var tagsVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        tagsVBox.AddThemeConstantOverride("separation", 6);
        tagsBlock.AddChild(tagsVBox);

        var tagsHeader = new Label
        {
            Text = contracts.SelectedTagIds.Count == 0
                ? "本局未簽署任何危機合約詞條。"
                : "已簽署協議（滑鼠懸停查看詳細效果）：",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        tagsHeader.AddThemeFontSizeOverride("font_size", 13);
        tagsHeader.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        tagsVBox.AddChild(tagsHeader);

        if (contracts.SelectedTagIds.Count > 0)
        {
            var groupsContainer = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
            };
            groupsContainer.AddThemeConstantOverride("separation", 7);
            tagsVBox.AddChild(groupsContainer);

            TacticalTheme.PopulateGroupedContractChips(
                groupsContainer,
                contracts.ActiveDefinitions,
                InnerWidth - 24f,
                onHover: (d, ctrl) => tooltip.ShowFor(d, ctrl),
                onUnhover: () => tooltip.Hide());
        }

        bool dragging = false;
        Vector2 dragOffset = Vector2.Zero;

        header.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                dragging = mb.Pressed;
                dragOffset = panel.GetGlobalMousePosition() - panel.GlobalPosition;
                if (dragging)
                {
                    tooltip.Hide();
                    panel.MoveToFront();
                }

                header.AcceptEvent();
            }
            else if (evt is InputEventMouseMotion && dragging)
            {
                Viewport? vp = panel.GetViewport();
                if (vp != null)
                {
                    Rect2 rect = vp.GetVisibleRect();
                    Vector2 pos = panel.GetGlobalMousePosition() - dragOffset;
                    pos.X = Math.Clamp(pos.X, rect.Position.X, Math.Max(rect.Position.X, rect.End.X - panel.Size.X));
                    pos.Y = Math.Clamp(pos.Y, rect.Position.Y, Math.Max(rect.Position.Y, rect.End.Y - panel.Size.Y));
                    panel.GlobalPosition = pos;
                    header.AcceptEvent();
                }
            }
        };

        collapseBtn.Pressed += () =>
        {
            body.Visible = !body.Visible;
            collapseBtn.Text = body.Visible ? "收合" : "展開";
            tooltip.Hide();
            float targetW = body.Visible ? PanelWidth : 250f;
            panel.CustomMinimumSize = new Vector2(targetW, 0f);
            panel.Size = new Vector2(targetW, 0f);
            panel.ResetSize();
        };

        panel.TreeExiting += () => tooltip.Dispose();

        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(panel)) return;
            panel.MoveToFront();
            panel.Size = new Vector2(PanelWidth, 0f);
            panel.ResetSize();
            Viewport? vp = panel.GetViewport();
            if (vp != null)
            {
                Vector2 vpSize = vp.GetVisibleRect().Size;
                panel.Position = new Vector2(Math.Max(16f, vpSize.X - PanelWidth - 24f), 90f);
            }

            TacticalTheme.AnimateFadeIn(panel, 0.22f);
        }).CallDeferred();
    }
}
