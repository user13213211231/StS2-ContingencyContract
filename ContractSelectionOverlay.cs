using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 危機合約「詞條家族分級 3 選 1」戰術抉擇彈窗（黑金／紅黑戰術簡約風）。
/// 每次抽出 3 個本局尚未選過的不同詞條家族，玩家可在每張卡片內自由切換該家族支援的 Lv.1 / Lv.2 / Lv.3 等級並簽署；
/// 選過某家族任一等級後，該家族即鎖定不再重複抽出。
/// </summary>
public static class ContractSelectionOverlay
{
    private const string OverlayNodeName = "ActDifficultyContractOverlay";
    private static Control? _activeOverlay;

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }

        _activeOverlay = null;
    }

    public static void CheckAndTrigger(RunState runState)
    {
        if (!Entry.TryGetRunConfig(runState, out DifficultyRunConfig config) ||
            config.ContractIntervalFloors <= 0)
        {
            return;
        }

        int totalFloor = runState.TotalFloor;
        int interval = config.ContractIntervalFloors;
        int targetMilestone = totalFloor / interval;
        if (targetMilestone <= 0)
        {
            return;
        }

        ContractRunState state = Entry.GetOrCreateContractState(runState);
        state.Normalize();

        if (targetMilestone <= state.LastProcessedMilestone)
        {
            return;
        }

        if (!Entry.IsAuthoritativeHost())
        {
            DifficultyHudPanel.SetWaitingForHostContract(true);
            return;
        }

        if (state.PendingMilestone != targetMilestone || state.PendingOfferFamilyIds.Count == 0)
        {
            int seed = HashCode.Combine(runState.Rng.StringSeed, targetMilestone, state.SelectedTagIds.Count);
            var rng = new Random(seed);
            bool isMultiplayer = runState.Players.Count >= 2;
            List<string> offerFamilies = ContractCatalog.RollOfferFamilyIds(state.SelectedTagIds, rng, isMultiplayer, 3);

            if (offerFamilies.Count == 0)
            {
                Entry.ContractState.Modify(runState, s =>
                {
                    s.LastProcessedMilestone = targetMilestone;
                    s.PendingMilestone = 0;
                    s.PendingOfferFamilyIds.Clear();
                });
                ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
                return;
            }

            Entry.ContractState.Modify(runState, s =>
            {
                s.PendingMilestone = targetMilestone;
                s.PendingOfferFamilyIds = offerFamilies;
            });

            state = Entry.GetOrCreateContractState(runState);
            ContractMultiplayerSync.BroadcastFromHost(state);
        }

        Callable.From(() => ShowOverlay(runState, totalFloor, state.PendingMilestone, [.. state.PendingOfferFamilyIds]))
            .CallDeferred();
    }

    public static void ReopenPendingIfNeeded(RunState runState)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? state) || state == null)
        {
            return;
        }

        state.Normalize();
        if (state.PendingMilestone > state.LastProcessedMilestone && state.PendingOfferFamilyIds.Count > 0)
        {
            Callable.From(() =>
                ShowOverlay(runState, runState.TotalFloor, state.PendingMilestone, [.. state.PendingOfferFamilyIds]))
                .CallDeferred();
        }
    }

    private static void ShowOverlay(RunState runState, int floor, int milestone, List<string> offerFamilyIds)
    {
        NRun? runNode = NRun.Instance;
        if (runNode == null || !GodotObject.IsInstanceValid(runNode))
        {
            return;
        }

        CloseActive();

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.015f, 0.016f, 0.024f, 0.85f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 200
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        runNode.AddChild(backdrop);
        backdrop.MoveToFront();
        _activeOverlay = backdrop;

        var center = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var dialogPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(980f, 0f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        dialogPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: true));
        center.AddChild(dialogPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        dialogPanel.AddChild(margin);

        var rootBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(924f, 0f)
        };
        rootBox.AddThemeConstantOverride("separation", 14);
        margin.AddChild(rootBox);

        ContractRunState currentState = Entry.GetOrCreateContractState(runState);

        // 頂部戰術標頭
        var headerRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        headerRow.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(headerRow);

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 44f);
        if (emblem != null)
        {
            headerRow.AddChild(emblem);
        }

        var titleCol = new VBoxContainer();
        titleCol.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleCol);

        var codeTag = new Label
        {
            Text = $"CONTINGENCY CONTRACT: SPIRE // FLOOR {floor} · PHASE {milestone:00}"
        };
        codeTag.AddThemeFontSizeOverride("font_size", 12);
        codeTag.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        titleCol.AddChild(codeTag);

        var title = new Label
        {
            Text = $"危機合約：尖塔行動 · 第 {floor} 層詞條抉擇"
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        titleCol.AddChild(title);

        rootBox.AddChild(TacticalTheme.CreateDivider(TacticalTheme.Hairline));

        var subtitle = new Label
        {
            Text = $"當前危機等級 RISK Lv.{currentState.TotalRiskLevel}   ｜   詞條基礎分 {currentState.BaseContractScore}   ｜   終極協議 {currentState.SignedApexCount}/{ContractCatalog.MaxApexPerRun}",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(920f, 0f)
        };
        subtitle.AddThemeFontSizeOverride("font_size", 14);
        subtitle.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        rootBox.AddChild(subtitle);

        // 三張並排詞條家族卡
        var cardsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        cardsRow.AddThemeConstantOverride("separation", 18);
        rootBox.AddChild(cardsRow);

        foreach (string familyId in offerFamilyIds)
        {
            if (!ContractCatalog.TryGetFamily(familyId, out ContractFamily family) || family.Tiers.Count == 0)
            {
                continue;
            }

            cardsRow.AddChild(BuildFamilyCard(family, chosenDef =>
            {
                CommitChoice(runState, milestone, chosenDef.Id);
                CloseActive();
            }));
        }

        // 底部跳過按鈕與說明
        var footerRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        rootBox.AddChild(footerRow);

        var skipButton = new Button
        {
            Text = "SKIP // 跳過此次選擇（+0 分）",
            CustomMinimumSize = new Vector2(280f, 40f)
        };
        TacticalTheme.ApplyButtonStyle(skipButton, TacticalButtonKind.Ghost, 14);
        skipButton.Pressed += () =>
        {
            CommitChoice(runState, milestone, chosenTagId: null);
            CloseActive();
        };
        footerRow.AddChild(skipButton);

        var noteLabel = new Label
        {
            Text = "PROTOCOL // 每個詞條家族本局僅可選擇一次並鎖定（不會重複抽出）；怪物初始血量與開場強化於下場戰鬥生效。",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(920f, 0f)
        };
        noteLabel.AddThemeFontSizeOverride("font_size", 12);
        noteLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        rootBox.AddChild(noteLabel);

        TacticalTheme.AnimateFadeIn(backdrop, 0.20f);
    }

    private static PanelContainer BuildFamilyCard(ContractFamily family, Action<ContractDefinition> onSelected)
    {
        int selectedTierIndex = 0;
        bool isHovered = false;

        ContractDefinition CurrentTier() => family.Tiers[selectedTierIndex];

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(294f, 386f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 14);
        card.AddChild(margin);

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(262f, 356f)
        };
        box.AddThemeConstantOverride("separation", 9);
        margin.AddChild(box);

        // 頂部：分類標籤 ＋ 可選等級範圍提示（終極協議顯示專屬 APEX 標記）
        var topMetaRow = new HBoxContainer();
        box.AddChild(topMetaRow);

        var catLabel = new Label
        {
            Text = family.IsApex ? "★ APEX // 終極協議" : $"// {family.CategoryLabel}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        catLabel.AddThemeFontSizeOverride("font_size", 12);
        catLabel.AddThemeColorOverride("font_color", family.IsApex ? TacticalTheme.CrimsonBright : TacticalTheme.TextMuted);
        topMetaRow.AddChild(catLabel);

        string tierRangeText = family.IsApex
            ? "唯一 Lv.3"
            : (family.Tiers.Count == 1
                ? $"Lv.{family.Tiers[0].RiskLevel}"
                : $"Lv.{family.Tiers[0].RiskLevel}~{family.Tiers[^1].RiskLevel}");
        var rangeLabel = new Label
        {
            Text = tierRangeText
        };
        rangeLabel.AddThemeFontSizeOverride("font_size", 12);
        rangeLabel.AddThemeColorOverride("font_color", family.IsApex ? TacticalTheme.GoldBright : TacticalTheme.Gold);
        topMetaRow.AddChild(rangeLabel);

        // 家族名稱列（含專屬自訂狀態圖示）
        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(titleRow);

        if (!string.IsNullOrEmpty(family.PreviewIconFile))
        {
            TextureRect? icon = TacticalTheme.CreateTextureIcon(family.PreviewIconFile, 32f);
            if (icon != null)
            {
                titleRow.AddChild(icon);
            }
        }

        var nameLabel = new Label
        {
            Text = family.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 21);
        nameLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        titleRow.AddChild(nameLabel);

        // 家族一句話摘要
        var summaryLabel = new Label
        {
            Text = family.Summary,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(262f, 0f)
        };
        summaryLabel.AddThemeFontSizeOverride("font_size", 12);
        summaryLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        box.AddChild(summaryLabel);

        box.AddChild(TacticalTheme.CreateDivider());

        // 等級切換按鈕列（多等級顯示切換按鈕；唯一 Lv.3 終極協議隱藏多餘切換列）
        var tierRow = new HBoxContainer
        {
            Visible = family.Tiers.Count > 1
        };
        tierRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(tierRow);

        var tierButtons = new List<Button>(family.Tiers.Count);

        // 風險徽章容器（隨選擇等級即時切換）
        var badgeHolder = new HBoxContainer();
        box.AddChild(badgeHolder);

        // 當前等級詳細效果描述
        var descLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(262f, 92f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        descLabel.AddThemeFontSizeOverride("font_size", 14);
        descLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(descLabel);

        // 終極協議金色簽署獎勵橫幅容器
        var rewardHolder = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(262f, 0f),
            Visible = false
        };
        box.AddChild(rewardHolder);

        // 確認簽署按鈕
        var pickBtn = new Button
        {
            CustomMinimumSize = new Vector2(0f, 40f)
        };
        pickBtn.Pressed += () => onSelected(CurrentTier());
        box.AddChild(pickBtn);

        void RefreshCardVisuals()
        {
            ContractDefinition tier = CurrentTier();
            Color accent = TacticalTheme.GetRiskAccent(tier.RiskLevel);
            card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateContractCardStyle(accent, isHovered));

            // 更新等級切換鈕高亮
            for (int i = 0; i < tierButtons.Count; i++)
            {
                ContractDefinition btnTier = family.Tiers[i];
                bool active = i == selectedTierIndex;
                TacticalButtonKind btnKind = active
                    ? (btnTier.RiskLevel >= 3 ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary)
                    : TacticalButtonKind.Ghost;
                TacticalTheme.ApplyButtonStyle(tierButtons[i], btnKind, 13);
            }

            // 更新風險徽章
            foreach (Node child in badgeHolder.GetChildren())
            {
                child.QueueFree();
            }
            badgeHolder.AddChild(TacticalTheme.CreateRiskBadge(tier.RiskLevel, tier.ScorePoints));

            descLabel.Text = tier.Description;

            // 更新簽署獎勵橫幅
            foreach (Node child in rewardHolder.GetChildren())
            {
                child.QueueFree();
            }

            if (tier.SignupReward is { HasAnyReward: true })
            {
                rewardHolder.Visible = true;
                rewardHolder.AddChild(TacticalTheme.CreateRewardBanner(tier.SignupReward, 262f));
            }
            else
            {
                rewardHolder.Visible = false;
            }

            pickBtn.Text = family.IsApex
                ? $"簽署終極協議（+{tier.ScorePoints}）"
                : $"簽署 {tier.Name}（+{tier.ScorePoints}）";
            TacticalTheme.ApplyButtonStyle(
                pickBtn,
                tier.RiskLevel >= 3 ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary,
                14);
        }

        for (int i = 0; i < family.Tiers.Count; i++)
        {
            int idx = i;
            ContractDefinition tier = family.Tiers[i];
            var tBtn = new Button
            {
                Text = $"Lv.{tier.RiskLevel}",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 32f)
            };
            tBtn.Pressed += () =>
            {
                selectedTierIndex = idx;
                RefreshCardVisuals();
            };
            tierButtons.Add(tBtn);
            tierRow.AddChild(tBtn);
        }

        card.MouseEntered += () =>
        {
            isHovered = true;
            RefreshCardVisuals();
        };
        card.MouseExited += () =>
        {
            isHovered = false;
            RefreshCardVisuals();
        };

        RefreshCardVisuals();
        return card;
    }

    private static void CommitChoice(RunState runState, int milestone, string? chosenTagId)
    {
        Entry.ContractState.Modify(runState, state =>
        {
            state.Normalize();
            if (!string.IsNullOrEmpty(chosenTagId) && !state.SelectedTagIds.Contains(chosenTagId, StringComparer.Ordinal))
            {
                state.SelectedTagIds.Add(chosenTagId);
            }
            else if (string.IsNullOrEmpty(chosenTagId))
            {
                state.SkippedCount++;
            }

            state.LastProcessedMilestone = Math.Max(state.LastProcessedMilestone, milestone);
            state.PendingMilestone = 0;
            state.PendingOfferFamilyIds.Clear();
        });

        ContractRunState updated = Entry.GetOrCreateContractState(runState);
        ContractMultiplayerSync.BroadcastFromHost(updated);

        // 若簽署的詞條附帶立即戰術補償獎勵（終極協議），立刻發放給全隊
        if (!string.IsNullOrEmpty(chosenTagId) &&
            ContractCatalog.TryGet(chosenTagId, out ContractDefinition chosenDef) &&
            chosenDef.SignupReward is { HasAnyReward: true })
        {
            ContractRewardExecutor.GrantFireAndForget(runState, chosenDef, milestone);
        }

        DifficultyHudPanel.SetWaitingForHostContract(false);
        DifficultyHudPanel.RefreshActive();

        Entry.Logger.Info(
            $"[{Entry.ModId}] Milestone {milestone} resolved: chosen={chosenTagId ?? "SKIP"}, " +
            $"totalRisk={updated.TotalRiskLevel}, baseScore={updated.BaseContractScore}");
    }
}
