using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 危機合約「詞條家族分級 3 選 1」戰術抉擇彈窗（黑金／紅黑戰術簡約風）。
/// - 單人模式：玩家自由切換每張卡片的 Lv.1~3 等級並直接簽署。
/// - 多人模式（≥2 人）：房主與隊友同時開啟同屏投票介面；只有房主可切換各卡片等級（即時同步給全隊），
///   每位玩家各自投票選擇詞條或放棄，全員投完（或房主提前結算）依多數決生效，平手則隨機抽選！
/// </summary>
public static class ContractSelectionOverlay
{
    private const string OverlayNodeName = "ActDifficultyContractOverlay";
    private static Control? _activeOverlay;
    private static int _activeMilestone;
    private static Action? _refreshActiveVisuals;

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }

        _activeOverlay = null;
        _activeMilestone = 0;
        _refreshActiveVisuals = null;
    }

    public static void CheckAndTrigger(RunState runState)
    {
        if (!Entry.TryGetRunConfig(runState, out DifficultyRunConfig config) ||
            config.ContractIntervalFloors <= 0)
        {
            return;
        }

        // 多人戰鬥進行中不彈出合約投票視窗（改由 AfterCombatEnd 戰後獎勵畫面統一觸發），
        // 避免投票結算發放遺物／金幣／藏品時與隊友出牌 Checksum 產生非同步競態斷線。
        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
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
            if (state.PendingMilestone == targetMilestone && state.PendingOfferFamilyIds.Count > 0)
            {
                OnMultiplayerStateSynced(runState);
            }
            else
            {
                DifficultyHudPanel.SetWaitingForHostContract(true);
            }

            return;
        }

        if (state.PendingMilestone != targetMilestone || state.PendingOfferFamilyIds.Count == 0)
        {
            int seed = DeterministicHash.Combine(runState.Rng.StringSeed, targetMilestone, state.SelectedTagIds.Count);
            var rng = new Random(seed);
            bool isMultiplayer = runState.Players.Count >= 2;
            List<string> offerFamilies = ContractCatalog.RollOfferFamilyIds(state.SelectedTagIds, rng, isMultiplayer, 3, config.SamiDlcEnabled);

            if (offerFamilies.Count == 0)
            {
                Entry.ContractState.Modify(runState, s =>
                {
                    s.LastProcessedMilestone = targetMilestone;
                    s.PendingMilestone = 0;
                    s.PendingOfferFamilyIds.Clear();
                    s.PendingOfferTierIndices.Clear();
                    s.PendingVotes.Clear();
                    s.Sami.PendingOfferAlterFamilyIds.Clear();
                });
                ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
                return;
            }

            int alterSeed = DeterministicHash.Combine(runState.Rng.StringSeed, "alter_roll", targetMilestone, state.Sami.CollapseValue);
            List<string> alterOfferIds = SamiCollapseEngine.RollAlterOfferFamilyIds(offerFamilies, state.Sami, config.AbyssModeEnabled, alterSeed);

            Entry.ContractState.Modify(runState, s =>
            {
                s.PendingMilestone = targetMilestone;
                s.PendingOfferFamilyIds = offerFamilies;
                s.PendingOfferTierIndices = offerFamilies.ToDictionary(f => f, _ => 0, StringComparer.Ordinal);
                s.PendingVotes.Clear();
                s.Sami.PendingOfferAlterFamilyIds = alterOfferIds;
            });

            state = Entry.GetOrCreateContractState(runState);
            ContractMultiplayerSync.BroadcastFromHost(state);
        }

        Callable.From(() => ShowOverlay(runState, totalFloor, state.PendingMilestone, [.. state.PendingOfferFamilyIds]))
            .CallDeferred();
    }

    public static void ReopenPendingIfNeeded(RunState runState)
    {
        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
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

    /// <summary>
    /// 當客戶端收到房主廣播的最新狀態時，同步開啟、即時刷新或關閉多人詞條投票介面。
    /// </summary>
    internal static void OnMultiplayerStateSynced(RunState runState)
    {
        if (!Entry.TryGetContractState(runState, out ContractRunState? state) || state == null)
        {
            return;
        }

        state.Normalize();
        bool hasPending = state.PendingMilestone > state.LastProcessedMilestone && state.PendingOfferFamilyIds.Count > 0;
        if (!hasPending)
        {
            if (_activeOverlay != null)
            {
                CloseActive();
            }

            return;
        }

        // 多人戰鬥進行中不覆蓋戰場彈出投票窗，待 AfterCombatEnd 戰後統一開啟
        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
        {
            return;
        }

        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay) && _activeMilestone == state.PendingMilestone)
        {
            _refreshActiveVisuals?.Invoke();
            return;
        }

        Callable.From(() =>
            ShowOverlay(runState, runState.TotalFloor, state.PendingMilestone, [.. state.PendingOfferFamilyIds]))
            .CallDeferred();
    }

    /// <summary>
    /// 房主端記錄任一玩家的投票（來自本機房主或隊友 Sidecar），並於全員投完時自動結算。
    /// </summary>
    internal static void RecordVoteOnHost(RunState runState, ulong playerNetId, int milestone, string choiceKey)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        ContractRunState state = Entry.GetOrCreateContractState(runState);
        state.Normalize();
        if (state.PendingMilestone != milestone || state.PendingOfferFamilyIds.Count == 0)
        {
            return;
        }

        if (!ContractVoteEngine.IsValidChoice(choiceKey, state.PendingOfferFamilyIds))
        {
            return;
        }

        Entry.ContractState.Modify(runState, s =>
        {
            s.PendingVotes[ContractRunState.PlayerKey(playerNetId)] = choiceKey;
        });

        ContractRunState updated = Entry.GetOrCreateContractState(runState);
        ContractMultiplayerSync.BroadcastFromHost(updated);
        _refreshActiveVisuals?.Invoke();

        List<ulong> allPlayerIds = runState.Players.Select(p => p.NetId).ToList();
        if (ContractVoteEngine.AreAllPlayersVoted(allPlayerIds, updated.PendingOfferFamilyIds, updated.PendingVotes))
        {
            FinalizeMultiplayerVoteOnHost(runState, milestone);
        }
    }

    /// <summary>
    /// 房主切換某張候選詞條的等級（Lv.1~3）並即時同步給全隊。
    /// </summary>
    private static void SetOfferTierOnHost(RunState runState, string familyId, int tierIndex)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        int clamped = ContractVoteEngine.ClampTierIndex(familyId, tierIndex);
        Entry.ContractState.Modify(runState, s =>
        {
            s.PendingOfferTierIndices[familyId] = clamped;
        });

        ContractRunState updated = Entry.GetOrCreateContractState(runState);
        ContractMultiplayerSync.BroadcastFromHost(updated);
        _refreshActiveVisuals?.Invoke();
    }

    /// <summary>
    /// 房主執行多數決／平手隨機結算並廣播最終結果給全隊。
    /// </summary>
    private static void FinalizeMultiplayerVoteOnHost(RunState runState, int milestone)
    {
        if (!Entry.IsAuthoritativeHost())
        {
            return;
        }

        ContractRunState state = Entry.GetOrCreateContractState(runState);
        state.Normalize();
        if (state.PendingMilestone != milestone || state.PendingOfferFamilyIds.Count == 0)
        {
            return;
        }

        int tieSeed = DeterministicHash.Combine(
            runState.Rng.StringSeed,
            "vote_tiebreak",
            milestone,
            state.SelectedTagIds.Count,
            state.PendingVotes.Count);

        ContractVoteResolution resolution = ContractVoteEngine.Resolve(
            state.PendingOfferFamilyIds,
            state.PendingOfferTierIndices,
            state.PendingVotes,
            tieSeed);

        Entry.Logger.Info(
            $"[{Entry.ModId}] Multiplayer vote resolved (milestone={milestone}): " +
            $"winner={resolution.WinningTagId ?? "SKIP"}, votes={resolution.WinningVoteCount}, tieBroken={resolution.WasTieBroken}");

        CommitChoice(runState, milestone, resolution.WinningTagId);
        CloseActive();
    }

    private static void ShowOverlay(RunState runState, int floor, int milestone, List<string> offerFamilyIds)
    {
        NRun? runNode = NRun.Instance;
        if (runNode == null || !GodotObject.IsInstanceValid(runNode))
        {
            return;
        }

        CloseActive();

        bool isMultiplayer = runState.Players.Count >= 2;
        bool isHost = Entry.IsAuthoritativeHost();
        ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
        string localKey = ContractRunState.PlayerKey(localNetId);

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
        _activeMilestone = milestone;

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
            Text = isMultiplayer
                ? $"MULTIPLAYER VOTE // FLOOR {floor} · PHASE {milestone:00} · {(isHost ? "房主（可設定等級）" : "隊友（等待投票）")}"
                : $"CONTINGENCY CONTRACT: SPIRE // FLOOR {floor} · PHASE {milestone:00}"
        };
        codeTag.AddThemeFontSizeOverride("font_size", 12);
        codeTag.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        titleCol.AddChild(codeTag);

        var title = new Label
        {
            Text = isMultiplayer
                ? $"危機合約：多人詞條投票 · 第 {floor} 層"
                : $"危機合約：尖塔行動 · 第 {floor} 層詞條抉擇"
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        title.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        titleCol.AddChild(title);

        rootBox.AddChild(TacticalTheme.CreateDivider(TacticalTheme.Hairline));

        var subtitle = new Label
        {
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

        var cardRefreshActions = new List<Action>();

        void CastLocalVote(string choiceKey)
        {
            if (isHost)
            {
                RecordVoteOnHost(runState, localNetId, milestone, choiceKey);
            }
            else
            {
                // 本機先樂觀顯示高亮，並立刻發送給房主
                Entry.ContractState.Modify(runState, s =>
                {
                    s.PendingVotes[localKey] = choiceKey;
                });
                _refreshActiveVisuals?.Invoke();
                ContractMultiplayerSync.SendVoteToHost(localNetId, milestone, choiceKey);
            }
        }

        foreach (string familyId in offerFamilyIds)
        {
            if (!ContractCatalog.TryGetFamily(familyId, out ContractFamily family) || family.Tiers.Count == 0)
            {
                continue;
            }

            (PanelContainer cardNode, Action refreshCard) = BuildFamilyCard(
                runState,
                family,
                isMultiplayer,
                isHost,
                localKey,
                onTierChanged: idx => SetOfferTierOnHost(runState, family.FamilyId, idx),
                onActionClicked: chosenDef =>
                {
                    if (!isMultiplayer)
                    {
                        CommitChoice(runState, milestone, chosenDef.Id);
                        CloseActive();
                    }
                    else
                    {
                        CastLocalVote(family.FamilyId);
                    }
                });

            cardsRow.AddChild(cardNode);
            cardRefreshActions.Add(refreshCard);
        }

        // 底部按鈕列：跳過／棄權投票 ＋（多人房主限定）防掛機立即結算鈕
        var footerRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        footerRow.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(footerRow);

        var skipButton = new Button
        {
            CustomMinimumSize = new Vector2(280f, 40f)
        };
        skipButton.Pressed += () =>
        {
            if (!isMultiplayer)
            {
                CommitChoice(runState, milestone, chosenTagId: null);
                CloseActive();
            }
            else
            {
                CastLocalVote(ContractVoteEngine.SkipChoice);
            }
        };
        footerRow.AddChild(skipButton);

        Button? forceResolveBtn = null;
        if (isMultiplayer && isHost)
        {
            forceResolveBtn = new Button
            {
                Text = "房主提前依目前票數結算",
                CustomMinimumSize = new Vector2(230f, 40f)
            };
            TacticalTheme.ApplyButtonStyle(forceResolveBtn, TacticalButtonKind.CrimsonPrimary, 13);
            forceResolveBtn.Pressed += () => FinalizeMultiplayerVoteOnHost(runState, milestone);
            footerRow.AddChild(forceResolveBtn);
        }

        var noteLabel = new Label
        {
            Text = isMultiplayer
                ? "VOTE PROTOCOL // 房主決定各卡片等級（Lv.1~3），全員投票決定採用哪個詞條或不選；票數最高者生效，平手則隨機抽選！"
                : $"PROTOCOL // 每個詞條家族本局僅可選擇一次並鎖定；累計每滿 {CollectibleCatalog.RiskPerCollectible} 點危機等級即解鎖一次「集成戰略收藏品三選一」！",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(920f, 0f)
        };
        noteLabel.AddThemeFontSizeOverride("font_size", 12);
        noteLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        rootBox.AddChild(noteLabel);

        void RefreshAll()
        {
            if (!GodotObject.IsInstanceValid(backdrop))
            {
                return;
            }

            ContractRunState st = Entry.GetOrCreateContractState(runState);
            st.Normalize();

            string abyssPrefix = st.AbyssModeActive ? "🔥 絕境模式（無正收益）   ｜   " : "";
            if (!isMultiplayer)
            {
                subtitle.Text =
                    $"{abyssPrefix}當前危機等級 RISK Lv.{st.TotalRiskLevel}   ｜   藏品進度 {st.GetNextCollectibleProgress()}/{CollectibleCatalog.RiskPerCollectible}   ｜   詞條基礎分 {st.BaseContractScore}   ｜   終極協議 {st.SignedApexCount}/{ContractCatalog.MaxApexPerRun}";
                skipButton.Text = "SKIP // 跳過此次選擇（+0 分）";
                TacticalTheme.ApplyButtonStyle(skipButton, TacticalButtonKind.Ghost, 14);
            }
            else
            {
                int totalPlayers = Math.Max(1, runState.Players.Count);
                int votedCount = ContractVoteEngine.CountValidVotes(offerFamilyIds, st.PendingVotes);
                int skipVotes = st.PendingVotes.Values.Count(v => string.Equals(v, ContractVoteEngine.SkipChoice, StringComparison.Ordinal));
                bool localVotedSkip = st.PendingVotes.TryGetValue(localKey, out string? myChoice) &&
                                      string.Equals(myChoice, ContractVoteEngine.SkipChoice, StringComparison.Ordinal);

                subtitle.Text =
                    $"{abyssPrefix}投票進度：{votedCount} / {totalPlayers} 人已投   ｜   RISK Lv.{st.TotalRiskLevel}   ｜   藏品進度 {st.GetNextCollectibleProgress()}/{CollectibleCatalog.RiskPerCollectible}   ｜   平手將隨機抽選";

                skipButton.Text = localVotedSkip
                    ? $"✓ 已投：本輪不簽署（目前 {skipVotes} 票）"
                    : $"投票：本輪不簽署（目前 {skipVotes} 票）";
                TacticalTheme.ApplyButtonStyle(
                    skipButton,
                    localVotedSkip ? TacticalButtonKind.SupportBlue : TacticalButtonKind.Ghost,
                    14);

                if (forceResolveBtn != null)
                {
                    forceResolveBtn.Text = votedCount > 0
                        ? $"房主立即結算（已投 {votedCount}/{totalPlayers}）"
                        : "房主直接跳過本輪";
                }
            }

            foreach (Action refresh in cardRefreshActions)
            {
                refresh();
            }
        }

        _refreshActiveVisuals = RefreshAll;
        RefreshAll();
        TacticalTheme.AnimateFadeIn(backdrop, 0.20f);
    }

    private static (PanelContainer Card, Action Refresh) BuildFamilyCard(
        RunState runState,
        ContractFamily family,
        bool isMultiplayer,
        bool isHost,
        string localKey,
        Action<int> onTierChanged,
        Action<ContractDefinition> onActionClicked)
    {
        int localSoloTierIndex = 0;
        bool isHovered = false;

        int ResolveTierIndex()
        {
            if (!isMultiplayer)
            {
                return Math.Clamp(localSoloTierIndex, 0, family.Tiers.Count - 1);
            }

            ContractRunState st = Entry.GetOrCreateContractState(runState);
            int idx = st.PendingOfferTierIndices.TryGetValue(family.FamilyId, out int stored) ? stored : 0;
            return Math.Clamp(idx, 0, family.Tiers.Count - 1);
        }

        ContractDefinition CurrentTier() => family.Tiers[ResolveTierIndex()];

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(294f, 412f),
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
            CustomMinimumSize = new Vector2(262f, 382f)
        };
        box.AddThemeConstantOverride("separation", 8);
        margin.AddChild(box);

        // 頂部：分類標籤 ＋ 可選等級範圍
        var topMetaRow = new HBoxContainer();
        box.AddChild(topMetaRow);

        ContractRunState initSt = Entry.GetOrCreateContractState(runState);
        SamiAlterVariantDefinition alterDef = null!;
        bool isAlterCard = initSt.Sami.IsOfferAlter(family.FamilyId) &&
                           SamiDlcCatalog.TryGetAlterVariant(family.FamilyId, out alterDef!);

        var catLabel = new Label
        {
            Text = isAlterCard
                ? (family.Category == ContractCategory.DlcEnding ? "⚡ ALTER // 異格 DLC 結局（唯一）" : "⚡ ALTER // 異格蛻變超限")
                : (family.Category == ContractCategory.DlcEnding
                    ? "❄️ DLC 結局 // 每局限定 1 項"
                    : (family.IsApex ? "★ APEX // 終極協議" : $"// {family.CategoryLabel}")),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        catLabel.AddThemeFontSizeOverride("font_size", 12);
        catLabel.AddThemeColorOverride("font_color", isAlterCard
            ? new Color(0.88f, 0.45f, 1.0f)
            : (family.SamiDlcOnly
                ? new Color(0.55f, 0.88f, 1.0f)
                : (family.IsApex ? TacticalTheme.CrimsonBright : TacticalTheme.TextMuted)));
        topMetaRow.AddChild(catLabel);

        string tierRangeText = family.IsApex
            ? "唯一 Lv.3"
            : (family.Tiers.Count == 1
                ? $"Lv.{family.Tiers[0].RiskLevel}"
                : (isMultiplayer && !isHost
                    ? "房主定級"
                    : $"Lv.{family.Tiers[0].RiskLevel}~{family.Tiers[^1].RiskLevel}"));
        var rangeLabel = new Label
        {
            Text = tierRangeText
        };
        rangeLabel.AddThemeFontSizeOverride("font_size", 12);
        rangeLabel.AddThemeColorOverride("font_color", family.IsApex ? TacticalTheme.GoldBright : TacticalTheme.Gold);
        topMetaRow.AddChild(rangeLabel);

        // 家族名稱列（含專屬圖示）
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
            Text = isAlterCard ? alterDef.AlterName : family.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 20);
        nameLabel.AddThemeColorOverride("font_color", isAlterCard ? new Color(0.95f, 0.72f, 1.0f) : TacticalTheme.TextPrimary);
        titleRow.AddChild(nameLabel);

        var summaryLabel = new Label
        {
            Text = isAlterCard ? alterDef.AlterSummary : family.Summary,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(262f, 0f)
        };
        summaryLabel.AddThemeFontSizeOverride("font_size", 12);
        summaryLabel.AddThemeColorOverride("font_color", isAlterCard ? new Color(0.85f, 0.65f, 0.98f) : TacticalTheme.TextMuted);
        box.AddChild(summaryLabel);

        // 詞條來源分類標籤（方舟原作 / 方舟改編 / 尖塔原創）
        var originLabel = new Label
        {
            Text = family.OriginLabel,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(262f, 0f)
        };
        originLabel.AddThemeFontSizeOverride("font_size", 11);
        originLabel.AddThemeColorOverride("font_color", family.OriginKind switch
        {
            ContractOriginKind.OfficialArknights => TacticalTheme.SupportBlueBright,
            ContractOriginKind.ArknightsInspired => TacticalTheme.Gold,
            _ => TacticalTheme.BenefitEmerald
        });
        box.AddChild(originLabel);

        box.AddChild(TacticalTheme.CreateDivider());

        // 等級切換按鈕列（多人模式中僅房主可點擊切換，隊友唯讀同步查看）
        var tierRow = new HBoxContainer
        {
            Visible = family.Tiers.Count > 1
        };
        tierRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(tierRow);

        var tierButtons = new List<Button>(family.Tiers.Count);

        // 風險徽章 ＋ 多人得票數徽章列
        var badgeRow = new HBoxContainer();
        badgeRow.AddThemeConstantOverride("separation", 6);
        box.AddChild(badgeRow);

        var badgeHolder = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        badgeRow.AddChild(badgeHolder);

        var voteBadge = new Label
        {
            Visible = isMultiplayer,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        voteBadge.AddThemeFontSizeOverride("font_size", 13);
        voteBadge.AddThemeColorOverride("font_color", TacticalTheme.SupportBlueBright);
        badgeRow.AddChild(voteBadge);

        // 當前等級詳細效果描述
        var descLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(262f, 84f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        descLabel.AddThemeFontSizeOverride("font_size", 14);
        descLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(descLabel);

        // 終極協議金色簽署獎勵與詞條翠綠正收益橫幅容器
        var rewardHolder = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(262f, 0f),
            Visible = false
        };
        rewardHolder.AddThemeConstantOverride("separation", 6);
        box.AddChild(rewardHolder);

        // 確認簽署／投票按鈕
        var pickBtn = new Button
        {
            CustomMinimumSize = new Vector2(0f, 40f)
        };
        pickBtn.Pressed += () => onActionClicked(CurrentTier());
        box.AddChild(pickBtn);

        void RefreshCardVisuals()
        {
            int activeIdx = ResolveTierIndex();
            ContractDefinition tier = family.Tiers[activeIdx];

            int cardVotes = 0;
            bool localVotedThis = false;
            if (isMultiplayer)
            {
                ContractRunState st = Entry.GetOrCreateContractState(runState);
                cardVotes = st.PendingVotes.Values.Count(v => string.Equals(v, family.FamilyId, StringComparison.Ordinal));
                localVotedThis = st.PendingVotes.TryGetValue(localKey, out string? myChoice) &&
                                 string.Equals(myChoice, family.FamilyId, StringComparison.Ordinal);
            }

            int effRisk = isAlterCard ? tier.RiskLevel + alterDef.ExtraRisk : tier.RiskLevel;
            int effPts = isAlterCard
                ? (int)DifficultyMath.RoundAwayFromZero(tier.ScorePoints * alterDef.ScoreMultiplier)
                : tier.ScorePoints;

            Color accent = localVotedThis
                ? TacticalTheme.SupportBlueBright
                : (isAlterCard ? new Color(0.82f, 0.34f, 1.0f) : TacticalTheme.GetRiskAccent(effRisk));
            card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateContractCardStyle(accent, isHovered || localVotedThis));

            for (int i = 0; i < tierButtons.Count; i++)
            {
                ContractDefinition btnTier = family.Tiers[i];
                bool active = i == activeIdx;
                TacticalButtonKind btnKind = active
                    ? (btnTier.RiskLevel >= 3 ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary)
                    : TacticalButtonKind.Ghost;
                TacticalTheme.ApplyButtonStyle(tierButtons[i], btnKind, 13);
                tierButtons[i].Disabled = isMultiplayer && !isHost;
            }

            foreach (Node child in badgeHolder.GetChildren())
            {
                child.QueueFree();
            }
            badgeHolder.AddChild(TacticalTheme.CreateRiskBadge(effRisk, effPts));

            if (isMultiplayer)
            {
                voteBadge.Visible = true;
                voteBadge.Text = cardVotes > 0 ? $"🗳 {cardVotes} 票" : "0 票";
                voteBadge.AddThemeColorOverride("font_color", cardVotes > 0 ? TacticalTheme.GoldBright : TacticalTheme.TextMuted);
            }

            descLabel.Text = isAlterCard
                ? $"{tier.Description}\n\n⚡ {alterDef.AlterExtraDesc}"
                : tier.Description;

            foreach (Node child in rewardHolder.GetChildren())
            {
                child.QueueFree();
            }

            bool hasBanner = false;
            bool isAbyssMode = Entry.GetOrCreateContractState(runState).AbyssModeActive;
            if (!string.IsNullOrWhiteSpace(tier.BenefitSummary))
            {
                if (isAbyssMode)
                {
                    var disabledPanel = new PanelContainer { CustomMinimumSize = new Vector2(262f, 0f) };
                    disabledPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Crimson));
                    var disabledLbl = new Label
                    {
                        Text = $"⛔ 絕境協議：此正收益已失效\n（原：{tier.BenefitSummary}）",
                        AutowrapMode = TextServer.AutowrapMode.WordSmart,
                        CustomMinimumSize = new Vector2(238f, 0f)
                    };
                    disabledLbl.AddThemeFontSizeOverride("font_size", 11);
                    disabledLbl.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
                    disabledPanel.AddChild(disabledLbl);
                    rewardHolder.AddChild(disabledPanel);
                }
                else
                {
                    rewardHolder.AddChild(TacticalTheme.CreateBenefitBanner(tier.BenefitSummary!, 262f));
                }

                hasBanner = true;
            }

            if (tier.SignupReward is { HasAnyReward: true })
            {
                rewardHolder.AddChild(TacticalTheme.CreateRewardBanner(tier.SignupReward, 262f));
                hasBanner = true;
            }

            rewardHolder.Visible = hasBanner;

            if (!isMultiplayer)
            {
                pickBtn.Text = isAlterCard
                    ? $"⚡ 簽署異格超限（+{effPts}）"
                    : (family.IsApex
                        ? $"簽署終極協議（+{effPts}）"
                        : $"簽署 {tier.Name}（+{effPts}）");
                TacticalTheme.ApplyButtonStyle(
                    pickBtn,
                    effRisk >= 3 ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary,
                    14);
            }
            else
            {
                pickBtn.Text = localVotedThis
                    ? $"✓ 已投{(isAlterCard ? "異格" : "此詞條")}（Lv.{effRisk} · {cardVotes} 票）"
                    : $"投票給{(isAlterCard ? "異格" : "此詞條")}（Lv.{effRisk}）";
                TacticalTheme.ApplyButtonStyle(
                    pickBtn,
                    localVotedThis
                        ? TacticalButtonKind.SupportBlue
                        : (effRisk >= 3 ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary),
                    14);
            }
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
                if (!isMultiplayer)
                {
                    localSoloTierIndex = idx;
                    RefreshCardVisuals();
                }
                else if (isHost)
                {
                    onTierChanged(idx);
                }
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
        if (isAlterCard)
        {
            SamiVisualsAndMapOverlay.PlayAlterCardGlitchReveal(card);
        }
        return (card, RefreshCardVisuals);
    }

    private static void CommitChoice(RunState runState, int milestone, string? chosenTagId)
    {
        Entry.ContractState.Modify(runState, state =>
        {
            state.Normalize();
            if (!string.IsNullOrEmpty(chosenTagId) && !state.SelectedTagIds.Contains(chosenTagId, StringComparer.Ordinal))
            {
                state.SelectedTagIds.Add(chosenTagId);
                if (ContractCatalog.TryGet(chosenTagId, out ContractDefinition signedDef) &&
                    state.Sami.IsOfferAlter(signedDef.FamilyId))
                {
                    if (!state.Sami.SignedAlterFamilyIds.Contains(signedDef.FamilyId, StringComparer.Ordinal))
                    {
                        state.Sami.SignedAlterFamilyIds.Add(signedDef.FamilyId);
                    }
                    if (state.Sami.Enabled)
                    {
                        int fSeed = DeterministicHash.Combine(runState.Rng.StringSeed, "alter_foldartal", milestone, signedDef.FamilyId);
                        SamiCollapseEngine.GrantRandomFoldartal(state.Sami, fSeed);
                    }
                }
            }
            else if (string.IsNullOrEmpty(chosenTagId))
            {
                state.SkippedCount++;
            }

            state.LastProcessedMilestone = Math.Max(state.LastProcessedMilestone, milestone);
            state.PendingMilestone = 0;
            state.PendingOfferFamilyIds.Clear();
            state.PendingOfferTierIndices.Clear();
            state.PendingVotes.Clear();
            state.Sami.PendingOfferAlterFamilyIds.Clear();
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

        // 若累計危機等級已達標（每滿 RiskPerCollectible 點），立即為本機玩家彈出「集成戰略補給：收藏品三選一」！
        CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(runState);

        Entry.Logger.Info(
            $"[{Entry.ModId}] Milestone {milestone} resolved: chosen={chosenTagId ?? "SKIP"}, " +
            $"totalRisk={updated.TotalRiskLevel}, baseScore={updated.BaseContractScore}");
    }
}
