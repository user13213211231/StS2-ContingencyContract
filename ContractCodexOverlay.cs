using Godot;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 遊戲內「危機合約詞條圖鑑（CONTRACT CODEX）」：
/// 可從角色選擇面板或局內右上角視窗點開，支援分類篩選與滾動查閱全部 22 個詞條家族與各等級數值。
/// </summary>
public static class ContractCodexOverlay
{
    private const string OverlayNodeName = "ActDifficultyContractCodex";
    private static Control? _activeOverlay;

    private static readonly (string Label, ContractCategory? Filter)[] FilterTabs =
    [
        ("全部", null),
        ("終極協議", ContractCategory.Apex),
        ("敵方強化", ContractCategory.EnemyBuff),
        ("玩家限制", ContractCategory.PlayerLimit),
        ("經濟緊縮", ContractCategory.Economy),
        ("特殊規則", ContractCategory.SpecialRule),
        ("多人專屬", ContractCategory.Multiplayer)
    ];

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }

        _activeOverlay = null;
    }

    public static void Open(Node hostParent)
    {
        if (!GodotObject.IsInstanceValid(hostParent))
        {
            return;
        }

        CloseActive();

        // 若目前在局內，標記出本局已經簽署過的詞條
        var signedTagIds = new HashSet<string>(StringComparer.Ordinal);
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState != null && Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts != null)
        {
            contracts.Normalize();
            foreach (string id in contracts.SelectedTagIds)
            {
                signedTagIds.Add(id);
            }
        }

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.012f, 0.014f, 0.022f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 260
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hostParent.AddChild(backdrop);
        backdrop.MoveToFront();
        _activeOverlay = backdrop;

        // 點擊背景空白處可關閉
        backdrop.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
            {
                CloseActive();
            }
        };

        var center = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var dialogPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(960f, 680f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        dialogPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));
        center.AddChild(dialogPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_top", 18);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_bottom", 18);
        dialogPanel.AddChild(margin);

        var rootBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(912f, 640f)
        };
        rootBox.AddThemeConstantOverride("separation", 10);
        margin.AddChild(rootBox);

        // 頂部標題列
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(headerRow);

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 36f);
        if (emblem != null)
        {
            headerRow.AddChild(emblem);
        }

        var titleCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        headerRow.AddChild(titleCol);

        var codeTag = new Label
        {
            Text = $"CONTINGENCY CONTRACT: SPIRE // {ContractCatalog.Families.Count} 個危機家族 · {ContractCatalog.All.Count} 階 · {SupportContractCatalog.All.Count} 項支援合約"
        };
        codeTag.AddThemeFontSizeOverride("font_size", 12);
        codeTag.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
        titleCol.AddChild(codeTag);

        var title = new Label
        {
            Text = "危機合約：尖塔行動 · 詞條圖鑑"
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        titleCol.AddChild(title);

        var closeBtn = new Button
        {
            Text = "關閉",
            CustomMinimumSize = new Vector2(86f, 36f)
        };
        TacticalTheme.ApplyButtonStyle(closeBtn, TacticalButtonKind.CrimsonPrimary, 14);
        closeBtn.Pressed += CloseActive;
        headerRow.AddChild(closeBtn);

        rootBox.AddChild(TacticalTheme.CreateDivider(TacticalTheme.GoldDim));

        // 分類篩選頁籤列
        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(tabRow);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rootBox.AddChild(scroll);

        var listVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(888f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        listVBox.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(listVBox);

        var tabButtons = new List<(Button Button, ContractCategory? Filter, bool IsSupportTab)>();
        ContractCategory? activeFilter = null;
        bool showingSupport = false;

        var enabledSupportIds = new HashSet<string>(StringComparer.Ordinal);
        if (runState != null && Entry.TryGetRunConfig(runState, out DifficultyRunConfig runCfg))
        {
            foreach (string supId in runCfg.EnabledSupportIds)
            {
                enabledSupportIds.Add(supId);
            }
        }

        void RenderList()
        {
            foreach (Node child in listVBox.GetChildren())
            {
                child.QueueFree();
            }

            foreach ((Button btn, ContractCategory? filter, bool isSupportTab) in tabButtons)
            {
                bool selected = isSupportTab ? showingSupport : (!showingSupport && filter == activeFilter);
                TacticalButtonKind kind = selected
                    ? (isSupportTab ? TacticalButtonKind.SupportBlue : TacticalButtonKind.GoldPrimary)
                    : TacticalButtonKind.Ghost;
                TacticalTheme.ApplyButtonStyle(btn, kind, 12);
            }

            if (showingSupport)
            {
                foreach (SupportContractDefinition sup in SupportContractCatalog.All)
                {
                    listVBox.AddChild(BuildCodexSupportEntry(sup, enabledSupportIds.Contains(sup.Id)));
                }
            }
            else
            {
                IEnumerable<ContractFamily> families = activeFilter.HasValue
                    ? ContractCatalog.Families.Where(f => f.Category == activeFilter.Value)
                    : ContractCatalog.Families;

                foreach (ContractFamily family in families)
                {
                    listVBox.AddChild(BuildCodexFamilyEntry(family, signedTagIds));
                }
            }

            scroll.ScrollVertical = 0;
        }

        foreach ((string label, ContractCategory? filter) in FilterTabs)
        {
            int count = filter.HasValue
                ? ContractCatalog.Families.Count(f => f.Category == filter.Value)
                : ContractCatalog.Families.Count;

            var tabBtn = new Button
            {
                Text = $"{label} ({count})",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 34f)
            };
            ContractCategory? captured = filter;
            tabBtn.Pressed += () =>
            {
                showingSupport = false;
                activeFilter = captured;
                RenderList();
            };
            tabButtons.Add((tabBtn, filter, false));
            tabRow.AddChild(tabBtn);
        }

        var supportTabBtn = new Button
        {
            Text = $"支援合約 ({SupportContractCatalog.All.Count})",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 34f)
        };
        supportTabBtn.Pressed += () =>
        {
            showingSupport = true;
            RenderList();
        };
        tabButtons.Add((supportTabBtn, null, true));
        tabRow.AddChild(supportTabBtn);

        RenderList();
        TacticalTheme.AnimateFadeIn(backdrop, 0.16f);
    }

    private static PanelContainer BuildCodexFamilyEntry(ContractFamily family, HashSet<string> signedTagIds)
    {
        Color catColor = TacticalTheme.GetCategoryColor(family.Category);
        bool familySigned = family.Tiers.Any(t => signedTagIds.Contains(t.Id));

        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(884f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(familySigned ? TacticalTheme.GoldBright : catColor));

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(856f, 0f)
        };
        box.AddThemeConstantOverride("separation", 6);
        card.AddChild(box);

        // 家族標題列
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(topRow);

        if (!string.IsNullOrEmpty(family.PreviewIconFile))
        {
            TextureRect? icon = TacticalTheme.CreateTextureIcon(family.PreviewIconFile, 26f);
            if (icon != null)
            {
                topRow.AddChild(icon);
            }
        }

        var nameLbl = new Label
        {
            Text = family.Name
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 17);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        topRow.AddChild(nameLbl);

        var catLbl = new Label
        {
            Text = $"[{family.CategoryLabel}]"
        };
        catLbl.AddThemeFontSizeOverride("font_size", 13);
        catLbl.AddThemeColorOverride("font_color", catColor);
        topRow.AddChild(catLbl);

        if (family.IsApex)
        {
            var apexLbl = new Label
            {
                Text = $"★ 唯一 Lv.3（整局限簽 {ContractCatalog.MaxApexPerRun} 個）"
            };
            apexLbl.AddThemeFontSizeOverride("font_size", 12);
            apexLbl.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
            topRow.AddChild(apexLbl);
        }

        if (family.MultiplayerOnly)
        {
            var mpLbl = new Label
            {
                Text = "★ 僅多人連線抽出"
            };
            mpLbl.AddThemeFontSizeOverride("font_size", 12);
            mpLbl.AddThemeColorOverride("font_color", TacticalTheme.CrimsonBright);
            topRow.AddChild(mpLbl);
        }

        if (familySigned)
        {
            var signedLbl = new Label
            {
                Text = "✓ 本局已簽署"
            };
            signedLbl.AddThemeFontSizeOverride("font_size", 12);
            signedLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
            topRow.AddChild(signedLbl);
        }

        var summaryLbl = new Label
        {
            Text = family.Summary,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        summaryLbl.AddThemeFontSizeOverride("font_size", 12);
        summaryLbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        topRow.AddChild(summaryLbl);

        box.AddChild(TacticalTheme.CreateDivider());

        // 各風險等級明細列
        foreach (ContractDefinition tier in family.Tiers)
        {
            bool isSignedTier = signedTagIds.Contains(tier.Id);
            var tierRow = new HBoxContainer();
            tierRow.AddThemeConstantOverride("separation", 10);
            box.AddChild(tierRow);

            var badge = TacticalTheme.CreateRiskBadge(tier.RiskLevel, tier.ScorePoints);
            badge.CustomMinimumSize = new Vector2(148f, 0f);
            tierRow.AddChild(badge);

            var desc = new Label
            {
                Text = isSignedTier ? $"[生效中] {tier.Description}" : tier.Description,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(680f, 0f)
            };
            desc.AddThemeFontSizeOverride("font_size", 14);
            desc.AddThemeColorOverride("font_color", isSignedTier ? TacticalTheme.GoldBright : TacticalTheme.TextSecondary);
            tierRow.AddChild(desc);

            if (tier.SignupReward is { HasAnyReward: true })
            {
                box.AddChild(TacticalTheme.CreateRewardBanner(tier.SignupReward, 856f));
            }
        }

        return card;
    }

    private static PanelContainer BuildCodexSupportEntry(SupportContractDefinition sup, bool isEnabled)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(884f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(
            isEnabled ? TacticalTheme.SupportBlueBright : TacticalTheme.SupportBlue));

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(856f, 0f)
        };
        box.AddThemeConstantOverride("separation", 6);
        card.AddChild(box);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(topRow);

        var nameLbl = new Label
        {
            Text = sup.Name
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 17);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.SupportBlueBright);
        topRow.AddChild(nameLbl);

        var tagLbl = new Label
        {
            Text = "[支援合約 · 0 分]"
        };
        tagLbl.AddThemeFontSizeOverride("font_size", 13);
        tagLbl.AddThemeColorOverride("font_color", TacticalTheme.SupportBlue);
        topRow.AddChild(tagLbl);

        if (isEnabled)
        {
            var activeLbl = new Label
            {
                Text = "✓ 本局生效中"
            };
            activeLbl.AddThemeFontSizeOverride("font_size", 12);
            activeLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
            topRow.AddChild(activeLbl);
        }

        var noteLbl = new Label
        {
            Text = "於角色選擇介面勾選（啟用時結算總分歸零）",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        noteLbl.AddThemeFontSizeOverride("font_size", 12);
        noteLbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        topRow.AddChild(noteLbl);

        box.AddChild(TacticalTheme.CreateDivider());

        var desc = new Label
        {
            Text = sup.Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(850f, 0f)
        };
        desc.AddThemeFontSizeOverride("font_size", 14);
        desc.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(desc);

        return card;
    }
}
