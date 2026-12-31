using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 《探索者的銀凇止境》IS#4 專屬全螢幕觀測與宣告台：
/// • 分頁 1【密文板宣告台】：仿原版雙石板祭壇（艾塔布局・上板 ＋ 法瑪謀篇・下板），
///   採用官方 bg_red/green/blue/all.png 符紋背景 ＋ rogue_3_totem_*.png 石板原圖 ＋ totem_enchant 協語共鳴徽章，
///   下方為純圖像化密文板石牌托盤，支援直接於地圖路徑節點烙印或立即就地宣告！
/// • 分頁 2【坍縮範式輯錄】：仿原版 4 格坍縮範式大型展示槽（96×96 官方 chaos_*.png 漩渦原圖）、
///   8 格坍縮進度條、損血計數與國度／趨同性即時觀測。
/// </summary>
public static class SamiFoldartalOverlay
{
    private const string OverlayNodeName = "ActDifficultySamiFoldartalOverlay";
    private static Control? _activeOverlay;

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }
        _activeOverlay = null;
    }

    public static void Open(Node hostParent, int initialTab = 0)
    {
        if (!GodotObject.IsInstanceValid(hostParent)) return;
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null) return;

        ContractRunState contracts = Entry.GetOrCreateContractState(runState);
        contracts.Normalize();
        if (!contracts.Sami.Enabled) return;

        CloseActive();

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.010f, 0.014f, 0.028f, 0.88f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 295
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hostParent.AddChild(backdrop);
        backdrop.MoveToFront();
        _activeOverlay = backdrop;

        backdrop.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
            {
                CloseActive();
            }
        };

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var dialog = new PanelContainer
        {
            CustomMinimumSize = new Vector2(1060f, 690f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        dialog.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateGlacialPanelStyle(SamiUiPalette.IceCyan, topWidth: 4, radius: 5));
        center.AddChild(dialog);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_top", 18);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_bottom", 18);
        dialog.AddChild(margin);

        var root = new VBoxContainer { CustomMinimumSize = new Vector2(1012f, 654f) };
        root.AddThemeConstantOverride("separation", 12);
        margin.AddChild(root);

        // ============================================================
        // 頂部標題與坍縮觀測列（Nano Banana 北地極光橫幅 ＋ 視界紋章 ＋ 8 格坍縮進度條）
        // ============================================================
        var headerBanner = new PanelContainer
        {
            ClipContents = true,
            CustomMinimumSize = new Vector2(1012f, 76f)
        };
        headerBanner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.028f, 0.040f, 0.072f, 0.96f),
            BorderColor = new Color(0.28f, 0.62f, 0.88f, 0.55f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        });
        root.AddChild(headerBanner);

        Texture2D? headerAuroraTex = TacticalAssetLoader.LoadTexture("sami/ui_header_aurora_bg.png");
        if (headerAuroraTex != null)
        {
            var auroraRect = new TextureRect
            {
                Texture = headerAuroraTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = new Color(1f, 1f, 1f, 0.52f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            auroraRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            headerBanner.AddChild(auroraRect);
        }

        var headerMargin = new MarginContainer();
        headerMargin.AddThemeConstantOverride("margin_left", 14);
        headerMargin.AddThemeConstantOverride("margin_top", 10);
        headerMargin.AddThemeConstantOverride("margin_right", 14);
        headerMargin.AddThemeConstantOverride("margin_bottom", 10);
        headerBanner.AddChild(headerMargin);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 14);
        headerMargin.AddChild(headerRow);

        var eyeHolder = new CenterContainer { CustomMinimumSize = new Vector2(54f, 54f) };
        headerRow.AddChild(eyeHolder);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 4);
        headerRow.AddChild(titleCol);

        var topMetaRow = new HBoxContainer();
        topMetaRow.AddThemeConstantOverride("separation", 10);
        titleCol.AddChild(topMetaRow);

        var titleLbl = new Label { Text = "探索者的銀凇止境 // 密文宣告與坍縮觀測" };
        titleLbl.AddThemeFontSizeOverride("font_size", 21);
        titleLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        topMetaRow.AddChild(titleLbl);

        var gaugeHolder = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        topMetaRow.AddChild(gaugeHolder);

        var subLbl = new Label();
        subLbl.AddThemeFontSizeOverride("font_size", 12);
        subLbl.AddThemeColorOverride("font_color", SamiUiPalette.IceCyanSoft);
        titleCol.AddChild(subLbl);

        // 模式切換分頁鈕
        var tabDeclareBtn = new Button { Text = "密文板宣告台", CustomMinimumSize = new Vector2(132f, 38f) };
        var tabArchiveBtn = new Button { Text = "坍縮範式輯錄", CustomMinimumSize = new Vector2(132f, 38f) };
        var closeBtn = new Button { Text = "關閉", CustomMinimumSize = new Vector2(78f, 38f) };
        TacticalTheme.ApplyButtonStyle(closeBtn, TacticalButtonKind.CrimsonPrimary, 14);
        closeBtn.Pressed += CloseActive;

        headerRow.AddChild(tabDeclareBtn);
        headerRow.AddChild(tabArchiveBtn);
        headerRow.AddChild(closeBtn);

        root.AddChild(TacticalTheme.CreateDivider(new Color(0.28f, 0.56f, 0.85f, 0.65f)));

        // 主內容切換區
        var bodyHost = new VBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bodyHost.AddThemeConstantOverride("separation", 12);
        root.AddChild(bodyHost);

        int activeTab = Math.Clamp(initialTab, 0, 1);
        string? selectedLayout = null;
        string? selectedEffect = null;
        string feedbackMessage = string.Empty;
        bool isHost = Entry.IsAuthoritativeHost();

        void Rebuild()
        {
            ContractRunState st = Entry.GetOrCreateContractState(runState);
            st.Normalize();
            SamiRunState sami = st.Sami;

            // 更新頂部視界紋章與 8 格進度條
            Color collapseAccent = SamiUiPalette.GetCollapseTint(sami.CollapseLevel);
            dialog.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateGlacialPanelStyle(collapseAccent, topWidth: 4, radius: 5));

            foreach (Node c in eyeHolder.GetChildren()) c.QueueFree();
            eyeHolder.AddChild(SamiUiPalette.CreateSightEmblem(sami.CollapseLevel, 52f));

            foreach (Node c in gaugeHolder.GetChildren()) c.QueueFree();
            gaugeHolder.AddChild(SamiUiPalette.CreateCollapseGaugeBar(sami.CollapseValue, segWidth: 20f, segHeight: 9f));

            int hitThresh = SamiCollapseEngine.GetDamageHitsPerCollapse(runState.Players.Count);
            subLbl.Text =
                $"坍縮等級 Lv.{sami.CollapseLevel}/{SamiDlcCatalog.MaxCollapseLevel}（坍縮值 {sami.CollapseValue}/{SamiDlcCatalog.MaxCollapseValue}） ｜ " +
                $"戰鬥損血累積 {sami.DamageHitCounter}/{hitThresh} ｜ 地圖國度 {sami.DominionMapCoords.Count} 處 ｜ " +
                $"路徑烙印 {sami.DeclaredMapNodes.Count} 處 ｜ 持有密文板 {sami.OwnedFoldartals.Count}/{SamiDlcCatalog.MaxOwnedFoldartals}";

            tabDeclareBtn.Text = $"密文板宣告台 ({sami.OwnedFoldartals.Count})";
            tabArchiveBtn.Text = $"坍縮範式輯錄 ({sami.ActiveParadigms.Count}/{SamiDlcCatalog.MaxActiveParadigms})";
            TacticalTheme.ApplyButtonStyle(tabDeclareBtn, activeTab == 0 ? TacticalButtonKind.SupportBlue : TacticalButtonKind.Ghost, 13);
            TacticalTheme.ApplyButtonStyle(tabArchiveBtn, activeTab == 1 ? TacticalButtonKind.GoldPrimary : TacticalButtonKind.Ghost, 13);

            if (selectedLayout != null && !sami.OwnedFoldartals.Contains(selectedLayout)) selectedLayout = null;
            if (selectedEffect != null && !sami.OwnedFoldartals.Contains(selectedEffect)) selectedEffect = null;

            foreach (Node c in bodyHost.GetChildren()) c.QueueFree();

            if (activeTab == 0)
            {
                BuildDeclarationTab(
                    bodyHost,
                    runState,
                    sami,
                    isHost,
                    selectedLayout,
                    selectedEffect,
                    feedbackMessage,
                    onSelectLayout: id => { selectedLayout = selectedLayout == id ? null : id; feedbackMessage = ""; Rebuild(); },
                    onSelectEffect: id => { selectedEffect = selectedEffect == id ? null : id; feedbackMessage = ""; Rebuild(); },
                    onDeclareMap: () =>
                    {
                        if (!isHost || selectedLayout == null || selectedEffect == null) return;
                        string lId = selectedLayout;
                        string eId = selectedEffect;
                        CloseActive();
                        SamiVisualsAndMapOverlay.BeginMapTargetingMode(runState, lId, eId);
                    },
                    onDeclareImmediate: () =>
                    {
                        if (!isHost || selectedLayout == null || selectedEffect == null) return;
                        SamiFoldartalDeclareResult? res = null;
                        Entry.ContractState.Modify(runState, cur =>
                        {
                            int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "foldartal", runState.TotalFloor, cur.Sami.CollapseValue, selectedLayout, selectedEffect);
                            res = SamiCollapseEngine.DeclareFoldartal(cur.Sami, selectedLayout, selectedEffect, seed);
                        });

                        if (res == null || !res.Success) return;

                        selectedLayout = null;
                        selectedEffect = null;
                        feedbackMessage = "✦ " + res.Summary;

                        ContractRunState updated = Entry.GetOrCreateContractState(runState);
                        ContractMultiplayerSync.BroadcastFromHost(updated);
                        _ = ApplyFoldartalImmediateRewardsAsync(runState, res);
                        if (res.CollapseTransition != null)
                        {
                            SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(res.CollapseTransition);
                        }
                        SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                        DifficultyHudPanel.RefreshActive();
                        SamiHudWidget.RefreshActive();
                        Rebuild();
                    });
            }
            else
            {
                BuildCollapseArchiveTab(bodyHost, runState, sami);
            }
        }

        tabDeclareBtn.Pressed += () => { activeTab = 0; Rebuild(); };
        tabArchiveBtn.Pressed += () => { activeTab = 1; Rebuild(); };

        Rebuild();
        TacticalTheme.AnimateFadeIn(backdrop, 0.16f);
    }

    // ============================================================
    // 分頁 1：仿原版 IS#4【密文板宣告台】（上方雙石板祭壇 ＋ 下方視覺化石板托盤）
    // ============================================================
    private static void BuildDeclarationTab(
        VBoxContainer host,
        RunState runState,
        SamiRunState sami,
        bool isHost,
        string? selectedLayout,
        string? selectedEffect,
        string feedbackMessage,
        Action<string> onSelectLayout,
        Action<string> onSelectEffect,
        Action onDeclareMap,
        Action onDeclareImmediate)
    {
        SamiFoldartalDefinition? lDef = selectedLayout != null && SamiDlcCatalog.TryGetFoldartal(selectedLayout, out var ld) ? ld : null;
        SamiFoldartalDefinition? eDef = selectedEffect != null && SamiDlcCatalog.TryGetFoldartal(selectedEffect, out var ed) ? ed : null;
        bool hasBoth = lDef != null && eDef != null;
        bool isSynergy = hasBoth && (lDef!.Color == FoldartalColor.Wild || lDef.Color == eDef!.Color);

        // === 上半部：密文拼合祭壇（Nano Banana 黑曜石雕紋地脈底圖） ===
        var altarPanel = new PanelContainer
        {
            ClipContents = true,
            CustomMinimumSize = new Vector2(1012f, 250f)
        };
        altarPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.032f, 0.044f, 0.078f, 0.96f),
            BorderColor = isSynergy ? TacticalTheme.GoldBright : new Color(0.24f, 0.42f, 0.68f, 0.78f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        });
        host.AddChild(altarPanel);

        Texture2D? altarBgTex = TacticalAssetLoader.LoadTexture("sami/ui_altar_bg.png");
        if (altarBgTex != null)
        {
            var altarBgRect = new TextureRect
            {
                Texture = altarBgTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = isSynergy ? new Color(1.08f, 1.02f, 0.92f, 0.78f) : new Color(0.95f, 0.98f, 1.05f, 0.68f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            altarBgRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            altarPanel.AddChild(altarBgRect);
        }

        var altarMargin = new MarginContainer();
        altarMargin.AddThemeConstantOverride("margin_left", 18);
        altarMargin.AddThemeConstantOverride("margin_top", 14);
        altarMargin.AddThemeConstantOverride("margin_right", 18);
        altarMargin.AddThemeConstantOverride("margin_bottom", 14);
        altarPanel.AddChild(altarMargin);

        var altarRow = new HBoxContainer();
        altarRow.AddThemeConstantOverride("separation", 16);
        altarMargin.AddChild(altarRow);

        // 祭壇左槽：艾塔布局（上板）
        altarRow.AddChild(BuildAltarPedestal(
            FoldartalSlot.Layout,
            lDef,
            isSynergy,
            onClear: lDef != null ? () => onSelectLayout(lDef.Id) : null));

        // 祭壇中央：柯瓦狄協語共鳴樞紐
        var bridgeCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(124f, 218f),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        bridgeCol.AddThemeConstantOverride("separation", 8);
        altarRow.AddChild(bridgeCol);

        var enchantHolder = new CenterContainer { CustomMinimumSize = new Vector2(72f, 72f) };
        if (isSynergy && eDef != null)
        {
            TextureRect? ench = TacticalTheme.CreateTextureIcon(SamiDlcCatalog.GetSynergyEnchantIconFile(eDef.Color), 68f);
            if (ench != null)
            {
                ench.Modulate = TacticalTheme.GoldBright;
                enchantHolder.AddChild(ench);
            }
        }
        else
        {
            TextureRect? selMark = TacticalTheme.CreateTextureIcon("sami/ui_totem_select.png", 58f);
            if (selMark != null)
            {
                selMark.Modulate = hasBoth ? SamiUiPalette.IceCyan : new Color(0.42f, 0.52f, 0.68f, 0.45f);
                enchantHolder.AddChild(selMark);
            }
        }
        bridgeCol.AddChild(enchantHolder);

        var bridgeTitle = new Label
        {
            Text = isSynergy ? "★ 柯瓦狄協語" : (hasBoth ? "一般拼合" : "選擇上下板"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        bridgeTitle.AddThemeFontSizeOverride("font_size", 14);
        bridgeTitle.AddThemeColorOverride("font_color", isSynergy ? TacticalTheme.GoldBright : (hasBoth ? SamiUiPalette.IceCyanSoft : TacticalTheme.TextMuted));
        bridgeCol.AddChild(bridgeTitle);

        var bridgeSub = new Label
        {
            Text = isSynergy ? "同色／到來共鳴\n解鎖雙重強化！" : "同色或【到來】\n觸發協語共鳴",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        bridgeSub.AddThemeFontSizeOverride("font_size", 11);
        bridgeSub.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        bridgeCol.AddChild(bridgeSub);

        // 祭壇右槽：法瑪謀篇（下板）
        altarRow.AddChild(BuildAltarPedestal(
            FoldartalSlot.Effect,
            eDef,
            isSynergy,
            onClear: eDef != null ? () => onSelectEffect(eDef.Id) : null));

        // 祭壇最右側：宣告效果預覽與執行按鈕
        var actionCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(400f, 218f)
        };
        actionCol.AddThemeConstantOverride("separation", 8);
        altarRow.AddChild(actionCol);

        var comboHeader = new Label
        {
            Text = hasBoth
                ? $"宣告組合：【{lDef!.Name}】×【{eDef!.Name}】"
                : "密文板宣告預覽"
        };
        comboHeader.AddThemeFontSizeOverride("font_size", 16);
        comboHeader.AddThemeColorOverride("font_color", isSynergy ? TacticalTheme.GoldBright : SamiUiPalette.IceCyanSoft);
        actionCol.AddChild(comboHeader);

        var previewBox = new PanelContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        previewBox.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(isSynergy ? TacticalTheme.GoldBright : SamiUiPalette.IceCyan));
        actionCol.AddChild(previewBox);

        var previewLbl = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(368f, 0f)
        };
        previewLbl.AddThemeFontSizeOverride("font_size", 12);
        previewLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        if (hasBoth)
        {
            string layoutLine = $"• 布局【{lDef!.Name}】：{lDef.Description}";
            string effectLine = $"• 本因【{eDef!.Name}】：{eDef.Description}";
            string synLine = isSynergy
                ? $"• ★ 協語啟動：{eDef.SynergyDescription}"
                : $"• （未觸發協語：可改配同色或【到來】解鎖：{eDef.SynergyDescription}）";
            previewLbl.Text = $"{layoutLine}\n{effectLine}\n{synLine}";
        }
        else
        {
            string activeBuffs = sami.ActiveFoldartalBuffCharges.Count > 0
                ? "\n• 進行中的戰鬥宣告：" + string.Join("、", sami.ActiveFoldartalBuffCharges.Select(kv => FormatChargeName(kv.Key, kv.Value)))
                : "";
            string mapStamps = sami.DeclaredMapNodes.Count > 0
                ? $"\n• 地圖路徑已烙印節點：{sami.DeclaredMapNodes.Count} 處（經過時自動觸發）"
                : "";
            previewLbl.Text =
                "請從下方托盤分別點選 1 塊【艾塔布局（上板）】與 1 塊【法瑪謀篇（下板）】置入祭壇。\n" +
                "• 擊敗菁英、Boss 或簽署【異格蛻變】詞條皆可獲得新密文板。" + activeBuffs + mapStamps;
        }
        previewBox.AddChild(previewLbl);

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        actionCol.AddChild(btnRow);

        var mapBtn = new Button
        {
            Text = !isHost ? "僅房主可宣告" : (isSynergy ? "🗺️ 地圖選點烙印 (★協語)" : "🗺️ 地圖路徑選點烙印"),
            Disabled = !isHost || !hasBoth,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 38f)
        };
        TacticalTheme.ApplyButtonStyle(mapBtn, hasBoth ? (isSynergy ? TacticalButtonKind.GoldPrimary : TacticalButtonKind.SupportBlue) : TacticalButtonKind.Ghost, 13);
        mapBtn.Pressed += onDeclareMap;
        btnRow.AddChild(mapBtn);

        var immBtn = new Button
        {
            Text = isSynergy ? "⚡ 立即宣告 (★)" : "⚡ 立即宣告",
            Disabled = !isHost || !hasBoth,
            CustomMinimumSize = new Vector2(138f, 38f)
        };
        TacticalTheme.ApplyButtonStyle(immBtn, hasBoth ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.Ghost, 13);
        immBtn.Pressed += onDeclareImmediate;
        btnRow.AddChild(immBtn);

        if (!string.IsNullOrEmpty(feedbackMessage))
        {
            var fbLbl = new Label
            {
                Text = feedbackMessage,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            fbLbl.AddThemeFontSizeOverride("font_size", 12);
            fbLbl.AddThemeColorOverride("font_color", TacticalTheme.BenefitEmerald);
            actionCol.AddChild(fbLbl);
        }

        // === 下半部：視覺化密文板石牌托盤（左：布局上板 ｜ 右：本因下板） ===
        var traysRow = new HBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        traysRow.AddThemeConstantOverride("separation", 14);
        host.AddChild(traysRow);

        var layoutGroups = sami.OwnedFoldartals
            .Select(id => SamiDlcCatalog.TryGetFoldartal(id, out var d) ? d : null)
            .Where(d => d != null && d.Slot == FoldartalSlot.Layout)
            .Cast<SamiFoldartalDefinition>()
            .GroupBy(d => d.Id)
            .Select(g => (Def: g.First(), Count: g.Count()))
            .ToList();

        var effectGroups = sami.OwnedFoldartals
            .Select(id => SamiDlcCatalog.TryGetFoldartal(id, out var d) ? d : null)
            .Where(d => d != null && d.Slot == FoldartalSlot.Effect)
            .Cast<SamiFoldartalDefinition>()
            .GroupBy(d => d.Id)
            .Select(g => (Def: g.First(), Count: g.Count()))
            .ToList();

        traysRow.AddChild(BuildFoldartalTray(
            "【艾塔布局 · 上板】",
            "sami/ui_totem_upper.png",
            TacticalTheme.GoldBright,
            layoutGroups,
            selectedLayout,
            onSelectLayout,
            emptyHint: "目前未持有布局板（擊敗菁英／Boss 或簽署異格詞條獲得）"));

        traysRow.AddChild(BuildFoldartalTray(
            "【法瑪謀篇 · 下板】",
            "sami/ui_totem_lower.png",
            SamiUiPalette.IceCyanSoft,
            effectGroups,
            selectedEffect,
            onSelectEffect,
            emptyHint: "目前未持有本因板（擊敗菁英／Boss 或簽署異格詞條獲得）"));
    }

    private static Control BuildAltarPedestal(
        FoldartalSlot slot,
        SamiFoldartalDefinition? def,
        bool isSynergy,
        Action? onClear)
    {
        Color accent = def != null
            ? (isSynergy ? TacticalTheme.GoldBright : SamiUiPalette.GetFoldartalColor(def.Color))
            : (slot == FoldartalSlot.Layout ? new Color(0.52f, 0.44f, 0.25f) : new Color(0.24f, 0.46f, 0.68f));

        var pedestal = new PanelContainer
        {
            CustomMinimumSize = new Vector2(182f, 218f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = def != null
                ? $"【{def.Name}】（{SamiUiPalette.GetFoldartalColorLabel(def.Color)}）\n{def.Description}\n{def.SynergyDescription}\n（點擊卸下）"
                : $"請從下方選擇 1 塊{(slot == FoldartalSlot.Layout ? "艾塔布局（上板）" : "法瑪謀篇（下板）")}"
        };
        pedestal.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateTabletCardStyle(accent, selected: def != null, hovered: false));

        if (onClear != null)
        {
            pedestal.GuiInput += evt =>
            {
                if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
                {
                    onClear();
                }
            };
        }

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        pedestal.AddChild(margin);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 6);
        margin.AddChild(col);

        var slotTitle = new Label
        {
            Text = slot == FoldartalSlot.Layout ? "艾塔布局 · 上板" : "法瑪謀篇 · 下板",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        slotTitle.AddThemeFontSizeOverride("font_size", 12);
        slotTitle.AddThemeColorOverride("font_color", slot == FoldartalSlot.Layout ? TacticalTheme.GoldBright : SamiUiPalette.IceCyanSoft);
        col.AddChild(slotTitle);

        // 中央石板貼圖疊層（bg_*.png 雪花光暈 ＋ rogue_3_totem_*.png 石板原圖）
        var artStage = new Control
        {
            CustomMinimumSize = new Vector2(148f, 134f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        col.AddChild(artStage);

        if (def != null)
        {
            TextureRect? bgGlow = TacticalTheme.CreateTextureIcon(def.BgFile, 138f);
            if (bgGlow != null)
            {
                bgGlow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                bgGlow.Modulate = new Color(1f, 1f, 1f, isSynergy ? 0.85f : 0.58f);
                artStage.AddChild(bgGlow);
            }

            var runeCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            runeCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            TextureRect? rune = TacticalTheme.CreateTextureIcon(def.IconFile, 104f);
            if (rune != null) runeCenter.AddChild(rune);
            artStage.AddChild(runeCenter);
        }
        else
        {
            var watermarkCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            watermarkCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            TextureRect? wm = TacticalTheme.CreateTextureIcon(SamiDlcCatalog.GetSlotHeaderIconFile(slot), 108f);
            if (wm != null)
            {
                wm.Modulate = new Color(0.65f, 0.80f, 0.95f, 0.34f);
                watermarkCenter.AddChild(wm);
            }
            artStage.AddChild(watermarkCenter);
        }

        var nameLbl = new Label
        {
            Text = def != null ? $"【{def.Name}】" : "（未置入）",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 15);
        nameLbl.AddThemeColorOverride("font_color", def != null ? TacticalTheme.TextPrimary : TacticalTheme.TextMuted);
        col.AddChild(nameLbl);

        var tagLbl = new Label
        {
            Text = def != null ? SamiUiPalette.GetFoldartalColorLabel(def.Color) : "點擊下方石牌選入",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        tagLbl.AddThemeFontSizeOverride("font_size", 11);
        tagLbl.AddThemeColorOverride("font_color", def != null ? SamiUiPalette.GetFoldartalColor(def.Color) : TacticalTheme.TextMuted);
        col.AddChild(tagLbl);

        return pedestal;
    }

    private static Control BuildFoldartalTray(
        string title,
        string headerIconFile,
        Color titleColor,
        List<(SamiFoldartalDefinition Def, int Count)> items,
        string? selectedId,
        Action<string> onSelect,
        string emptyHint)
    {
        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = SamiUiPalette.GlacialSlotBg,
            BorderColor = new Color(titleColor.R, titleColor.G, titleColor.B, 0.45f),
            BorderWidthLeft = 2,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 12,
            ContentMarginTop = 10,
            ContentMarginRight = 12,
            ContentMarginBottom = 10
        });

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        var headRow = new HBoxContainer();
        headRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(headRow);

        TextureRect? hIcon = TacticalTheme.CreateTextureIcon(headerIconFile, 24f);
        if (hIcon != null) headRow.AddChild(hIcon);

        var hLbl = new Label { Text = $"{title}（持有 {items.Sum(x => x.Count)} 塊）" };
        hLbl.AddThemeFontSizeOverride("font_size", 14);
        hLbl.AddThemeColorOverride("font_color", titleColor);
        headRow.AddChild(hLbl);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        col.AddChild(scroll);

        if (items.Count == 0)
        {
            var emptyLbl = new Label
            {
                Text = emptyHint,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(440f, 0f)
            };
            emptyLbl.AddThemeFontSizeOverride("font_size", 12);
            emptyLbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
            scroll.AddChild(emptyLbl);
        }
        else
        {
            var flow = new HFlowContainer
            {
                CustomMinimumSize = new Vector2(460f, 0f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            flow.AddThemeConstantOverride("h_separation", 10);
            flow.AddThemeConstantOverride("v_separation", 10);
            scroll.AddChild(flow);

            foreach ((SamiFoldartalDefinition def, int count) in items)
            {
                flow.AddChild(BuildFoldartalTabletTile(def, count, selectedId == def.Id, () => onSelect(def.Id)));
            }
        }

        return panel;
    }

    /// <summary>
    /// 單塊視覺化密文石牌（108×134px）：bg_*.png 符紋背景 ＋ 68×68 rogue_3_totem_*.png 原圖 ＋ 名稱與數量徽章。
    /// </summary>
    private static Control BuildFoldartalTabletTile(
        SamiFoldartalDefinition def,
        int count,
        bool selected,
        Action onClick)
    {
        Color accent = SamiUiPalette.GetFoldartalColor(def.Color);
        var normalStyle = SamiUiPalette.CreateTabletCardStyle(accent, selected, hovered: false);
        var hoverStyle = SamiUiPalette.CreateTabletCardStyle(accent, selected, hovered: true);

        var tile = new PanelContainer
        {
            CustomMinimumSize = new Vector2(108f, 134f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = $"【{def.Name}】（{SamiUiPalette.GetFoldartalColorLabel(def.Color)}）\n{def.Description}\n{def.SynergyDescription}"
        };
        tile.AddThemeStyleboxOverride("panel", normalStyle);

        tile.MouseEntered += () => tile.AddThemeStyleboxOverride("panel", hoverStyle);
        tile.MouseExited += () => tile.AddThemeStyleboxOverride("panel", normalStyle);
        tile.GuiInput += evt =>
        {
            if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
            {
                onClick();
            }
        };

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 6);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_right", 6);
        margin.AddThemeConstantOverride("margin_bottom", 6);
        tile.AddChild(margin);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 4);
        margin.AddChild(col);

        var stage = new Control
        {
            CustomMinimumSize = new Vector2(88f, 80f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        col.AddChild(stage);

        TextureRect? bg = TacticalTheme.CreateTextureIcon(def.BgFile, 82f);
        if (bg != null)
        {
            bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            bg.Modulate = new Color(1f, 1f, 1f, selected ? 0.85f : 0.48f);
            stage.AddChild(bg);
        }

        var iconCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        iconCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        TextureRect? rune = TacticalTheme.CreateTextureIcon(def.IconFile, 68f);
        if (rune != null) iconCenter.AddChild(rune);
        stage.AddChild(iconCenter);

        if (count > 1)
        {
            var cntLbl = new Label
            {
                Text = $"×{count}",
                Position = new Vector2(62f, 2f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            cntLbl.AddThemeFontSizeOverride("font_size", 12);
            cntLbl.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
            cntLbl.AddThemeColorOverride("font_outline_color", Colors.Black);
            cntLbl.AddThemeConstantOverride("outline_size", 3);
            stage.AddChild(cntLbl);
        }

        var nameLbl = new Label
        {
            Text = selected ? $"★ {def.Name}" : def.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 13);
        nameLbl.AddThemeColorOverride("font_color", selected ? TacticalTheme.GoldBright : TacticalTheme.TextPrimary);
        col.AddChild(nameLbl);

        var colorLbl = new Label
        {
            Text = SamiUiPalette.GetFoldartalColorLabel(def.Color),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        colorLbl.AddThemeFontSizeOverride("font_size", 10);
        colorLbl.AddThemeColorOverride("font_color", accent);
        col.AddChild(colorLbl);

        return tile;
    }

    // ============================================================
    // 分頁 2：仿原版 IS#4【坍縮範式輯錄】（4 格大型官方範式展示卡片）
    // ============================================================
    private static void BuildCollapseArchiveTab(VBoxContainer host, RunState runState, SamiRunState sami)
    {
        int hitThresh = SamiCollapseEngine.GetDamageHitsPerCollapse(runState.Players.Count);
        var infoStrip = new PanelContainer();
        infoStrip.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(SamiUiPalette.CollapseViolet));
        host.AddChild(infoStrip);

        string convLine = sami.ConvergenceAppliedMaxHpLoss > 0
            ? $" ｜ 趨同性暫扣生命上限：-{sami.ConvergenceAppliedMaxHpLoss}（降坍縮即回補）"
            : "";
        var infoLbl = new Label
        {
            Text = $"觀測規則：進入下一幕（新章節）坍縮值 +3（必升 1 級），戰鬥中全隊每累計承受 {hitThresh} 次破甲傷害（5×人數）坍縮值 +1（每滿 3 點升 1 級，最高 Lv.8）。\n" +
                   $"目前本幕地圖【國度】節點：{sami.DominionMapCoords.Count} 處 ｜ 已簽署異格詞條：{sami.SignedAlterFamilyIds.Count} 項{convLine}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(972f, 0f)
        };
        infoLbl.AddThemeFontSizeOverride("font_size", 12);
        infoLbl.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        infoStrip.AddChild(infoLbl);

        var grid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 14);
        host.AddChild(grid);

        var activeList = sami.ActiveParadigms.ToList();
        for (int i = 0; i < SamiDlcCatalog.MaxActiveParadigms; i++)
        {
            if (i < activeList.Count && SamiDlcCatalog.TryGetParadigm(activeList[i].Key, out SamiParadigmDefinition pDef))
            {
                grid.AddChild(BuildActiveParadigmCard(pDef, activeList[i].Value, i + 1));
            }
            else
            {
                grid.AddChild(BuildEmptyParadigmSlotCard(i + 1));
            }
        }
    }

    private static Control BuildActiveParadigmCard(SamiParadigmDefinition pDef, int level, int slotNum)
    {
        bool isLv2 = level >= 2;
        Color accent = isLv2 ? SamiUiPalette.CollapseDeep : SamiUiPalette.CollapseViolet;

        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(492f, 212f)
        };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = isLv2 ? new Color(0.11f, 0.04f, 0.12f, 0.96f) : new Color(0.065f, 0.048f, 0.125f, 0.96f),
            BorderColor = accent,
            BorderWidthTop = 3,
            BorderWidthLeft = 2,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 14,
            ContentMarginTop = 12,
            ContentMarginRight = 14,
            ContentMarginBottom = 12
        });

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        card.AddChild(row);

        // 左側：96×96 官方範式原圖基座
        var iconPedestal = new PanelContainer
        {
            CustomMinimumSize = new Vector2(106f, 106f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        iconPedestal.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.025f, 0.015f, 0.055f, 0.96f),
            BorderColor = accent,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        });
        var iconCenter = new CenterContainer();
        TextureRect? chaosImg = TacticalTheme.CreateTextureIcon(pDef.ChaosIconFile, 92f);
        if (chaosImg != null) iconCenter.AddChild(chaosImg);
        iconPedestal.AddChild(iconCenter);
        row.AddChild(iconPedestal);

        // 右側：名稱、階層、完整風險與正回饋
        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        row.AddChild(col);

        var topLine = new HBoxContainer();
        topLine.AddThemeConstantOverride("separation", 8);
        col.AddChild(topLine);

        var nameLbl = new Label
        {
            Text = isLv2 ? pDef.Level2Name : pDef.Level1Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 18);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        topLine.AddChild(nameLbl);

        var badgeLbl = new Label
        {
            Text = isLv2 ? $"SLOT {slotNum} · II 階深化 (+{pDef.Level2Score})" : $"SLOT {slotNum} · I 階初始 (+{pDef.Level1Score})"
        };
        badgeLbl.AddThemeFontSizeOverride("font_size", 12);
        badgeLbl.AddThemeColorOverride("font_color", isLv2 ? TacticalTheme.GoldBright : SamiUiPalette.IceCyanSoft);
        topLine.AddChild(badgeLbl);

        var descLbl = new Label
        {
            Text = isLv2 ? pDef.Level2Description : pDef.Level1Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(338f, 0f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        descLbl.AddThemeFontSizeOverride("font_size", 12);
        descLbl.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        col.AddChild(descLbl);

        if (!string.IsNullOrWhiteSpace(pDef.BenefitSummary))
        {
            col.AddChild(TacticalTheme.CreateBenefitBanner(pDef.BenefitSummary, 338f));
        }

        return card;
    }

    private static Control BuildEmptyParadigmSlotCard(int slotNum)
    {
        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(492f, 212f)
        };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.036f, 0.048f, 0.080f, 0.72f),
            BorderColor = new Color(0.20f, 0.28f, 0.42f, 0.55f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5
        });

        var center = new CenterContainer();
        card.AddChild(center);

        var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        col.AddThemeConstantOverride("separation", 8);
        center.AddChild(col);

        var iconCenter = new CenterContainer();
        TextureRect? wm = TacticalTheme.CreateTextureIcon("sami/ui_vision.png", 58f);
        if (wm != null)
        {
            wm.Modulate = new Color(0.45f, 0.72f, 0.92f, 0.26f);
            iconCenter.AddChild(wm);
        }
        col.AddChild(iconCenter);

        var lbl = new Label
        {
            Text = $"坍縮範式槽位 {slotNum} / {SamiDlcCatalog.MaxActiveParadigms} — 尚稱平靜",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        lbl.AddThemeFontSizeOverride("font_size", 14);
        lbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        col.AddChild(lbl);

        return card;
    }

    private static string FormatChargeName(string key, int charges)
    {
        bool syn = key.EndsWith("_syn", StringComparison.Ordinal);
        string baseId = syn ? key[..^4] : key;
        string name = SamiDlcCatalog.TryGetFoldartal(baseId, out var def) ? def.Name : baseId;
        return $"{(syn ? "★" : "")}{name}({charges}場)";
    }

    public static async Task ApplyMapNodeFoldartalStampsAsync(RunState runState, List<string> stampKeys)
    {
        if (stampKeys.Count == 0) return;

        int totalGold = 0;
        decimal totalHealFrac = 0m;
        int totalMaxHp = 0;
        int totalCollapseDelta = 0;
        int totalClearDom = 0;
        SamiCollapseTransition? lastTransition = null;

        Entry.ContractState.Modify(runState, st =>
        {
            foreach (string raw in stampKeys)
            {
                bool syn = raw.Contains("_syn", StringComparison.Ordinal);
                bool boost = raw.Contains("_boost", StringComparison.Ordinal);
                string effId = raw.Replace("_syn", "").Replace("_boost", "");
                decimal mult = boost ? 1.5m : 1.0m;
                string chargeKey = syn ? $"{effId}_syn" : effId;

                switch (effId)
                {
                    case "totem_r_e1":
                    case "totem_r_e2":
                    case "totem_b_e3":
                        st.Sami.ActiveFoldartalBuffCharges[chargeKey] = st.Sami.ActiveFoldartalBuffCharges.GetValueOrDefault(chargeKey) + 1;
                        break;
                    case "totem_g_e5":
                        st.Sami.ActiveFoldartalBuffCharges[chargeKey] = st.Sami.ActiveFoldartalBuffCharges.GetValueOrDefault(chargeKey) + 1;
                        if (syn) totalGold += (int)Math.Round(25 * mult, MidpointRounding.AwayFromZero);
                        break;
                    case "totem_g_e1":
                        totalGold += (int)Math.Round((syn ? 70 : 45) * mult, MidpointRounding.AwayFromZero);
                        break;
                    case "totem_b_e1":
                        totalCollapseDelta += syn ? -5 : -3;
                        totalClearDom += syn ? 4 : 2;
                        break;
                    case "totem_b_e7":
                        totalHealFrac += 0.20m * mult;
                        totalCollapseDelta += syn ? -3 : -2;
                        if (syn) totalMaxHp += 4;
                        break;
                }
            }

            int cleared = 0;
            while (cleared < totalClearDom && st.Sami.DominionMapCoords.Count > 0)
            {
                st.Sami.DominionMapCoords.RemoveAt(0);
                cleared++;
            }

            if (totalCollapseDelta != 0)
            {
                int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "node_stamp", runState.TotalFloor, st.Sami.CollapseValue);
                lastTransition = SamiCollapseEngine.AdjustCollapse(st.Sami, totalCollapseDelta, seed);
            }
        });

        ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));

        var syntheticRes = new SamiFoldartalDeclareResult(
            true, true, "地圖路徑密文觸發", totalGold, totalHealFrac, totalMaxHp, totalCollapseDelta, totalClearDom, lastTransition);
        await ApplyFoldartalImmediateRewardsAsync(runState, syntheticRes);

        if (lastTransition != null)
        {
            SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(lastTransition);
        }
        SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
        DifficultyHudPanel.RefreshActive();
        SamiHudWidget.RefreshActive();
    }

    private static async Task ApplyFoldartalImmediateRewardsAsync(RunState runState, SamiFoldartalDeclareResult res)
    {
        if (Entry.IsAuthoritativeHost() &&
            runState.Players.Count >= 2 &&
            (res.ImmediateGold > 0 || res.ImmediateMaxHpBonus > 0 || res.ImmediateHealFraction > 0m))
        {
            ContractMultiplayerSync.BroadcastFoldartalReward(
                res.ImmediateGold,
                res.ImmediateMaxHpBonus,
                res.ImmediateHealFraction);
        }

        await ApplyFoldartalImmediateRewardsCoreAsync(
            runState,
            res.ImmediateGold,
            res.ImmediateMaxHpBonus,
            res.ImmediateHealFraction,
            syncConvergenceMaxHp: true);
    }

    internal static async Task ApplyFoldartalImmediateRewardsCoreAsync(
        RunState runState,
        int immediateGold,
        int immediateMaxHpBonus,
        decimal immediateHealFraction,
        bool syncConvergenceMaxHp)
    {
        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
        {
            ContractMultiplayerSync.EnqueueOrRunGrant(
                runState,
                $"foldartal_reward:{immediateGold}:{immediateMaxHpBonus}:{immediateHealFraction}",
                rs => ApplyFoldartalImmediateRewardsCoreAsync(
                    rs,
                    immediateGold,
                    immediateMaxHpBonus,
                    immediateHealFraction,
                    syncConvergenceMaxHp));
            return;
        }

        using (ContractRewardExecutor.BeginRewardGrantScope())
        {
            try
            {
                foreach (Player p in runState.Players.OrderBy(pl => pl.NetId))
                {
                    if (immediateGold > 0)
                    {
                        await PlayerCmd.GainGold(immediateGold, p);
                    }

                    if (immediateMaxHpBonus > 0)
                    {
                        await CreatureCmd.GainMaxHp(p.Creature, immediateMaxHpBonus);
                    }

                    if (immediateHealFraction > 0m && p.Creature.IsAlive)
                    {
                        decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(p.Creature.MaxHp * immediateHealFraction));
                        await CreatureCmd.Heal(p.Creature, healAmt);
                    }
                }

                if (syncConvergenceMaxHp)
                {
                    // 坍縮值降低時立即檢查「趨同性消耗」是否要回補最大生命上限！
                    await DifficultyCombatModel.SyncConvergenceMaxHpAsync(runState);
                }
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] ApplyFoldartalImmediateRewardsAsync failed: {ex.Message}");
            }
        }
    }
}
