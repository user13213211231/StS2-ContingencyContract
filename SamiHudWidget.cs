using System.Runtime.CompilerServices;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace ActDifficultyScaler;

/// <summary>
/// 《探索者的銀凇止境》IS#4 專屬冰原／坍縮視覺設計色票與共用元件（獨立於危機合約黑金風格）。
/// </summary>
internal static class SamiUiPalette
{
    public static readonly Color GlacialBg = new(0.035f, 0.048f, 0.082f, 0.96f);       // 深寒石板黑
    public static readonly Color GlacialCardBg = new(0.058f, 0.078f, 0.128f, 0.96f);   // 冰岩卡面
    public static readonly Color GlacialSlotBg = new(0.042f, 0.054f, 0.092f, 0.95f);   // 密文石槽
    public static readonly Color IceCyan = new(0.32f, 0.80f, 0.98f, 1.0f);             // 銀凇冰青
    public static readonly Color IceCyanSoft = new(0.58f, 0.90f, 1.00f, 1.0f);         // 冰霜亮藍
    public static readonly Color CollapseViolet = new(0.64f, 0.34f, 0.98f, 1.0f);      // 坍縮紫霓虹
    public static readonly Color CollapseDeep = new(0.92f, 0.28f, 0.58f, 1.0f);        // 重度坍縮緋紫
    public static readonly Color TabletRed = new(0.92f, 0.34f, 0.34f, 1.0f);           // 族群・紅
    public static readonly Color TabletGreen = new(0.28f, 0.84f, 0.58f, 1.0f);         // 靈魂・綠
    public static readonly Color TabletBlue = new(0.34f, 0.72f, 0.98f, 1.0f);          // 自然・藍
    public static readonly Color TabletWild = new(0.96f, 0.82f, 0.42f, 1.0f);          // 特例・到來金

    public static Color GetCollapseTint(int level) => level switch
    {
        <= 0 => IceCyan,
        <= 2 => new Color(0.45f, 0.68f, 1.00f, 1.0f),
        <= 4 => CollapseViolet,
        <= 6 => new Color(0.84f, 0.30f, 0.86f, 1.0f),
        _ => CollapseDeep
    };

    public static Color GetFoldartalColor(FoldartalColor color) => color switch
    {
        FoldartalColor.Red => TabletRed,
        FoldartalColor.Green => TabletGreen,
        FoldartalColor.Blue => TabletBlue,
        _ => TabletWild
    };

    public static string GetFoldartalColorLabel(FoldartalColor color) => color switch
    {
        FoldartalColor.Red => "族群・紅",
        FoldartalColor.Green => "靈魂・綠",
        FoldartalColor.Blue => "自然・藍",
        _ => "特例・萬能"
    };

    public static StyleBoxFlat CreateGlacialPanelStyle(Color topBorder, int topWidth = 3, int radius = 4) => new()
    {
        BgColor = GlacialBg,
        BorderColor = topBorder,
        BorderWidthTop = topWidth,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ShadowColor = new Color(0f, 0f, 0f, 0.62f),
        ShadowSize = 12,
        ShadowOffset = new Vector2(0f, 4f)
    };

    public static StyleBoxFlat CreateTabletCardStyle(Color accent, bool selected, bool hovered) => new()
    {
        BgColor = selected
            ? new Color(accent.R * 0.22f + 0.05f, accent.G * 0.22f + 0.06f, accent.B * 0.22f + 0.09f, 0.98f)
            : (hovered ? new Color(0.09f, 0.12f, 0.19f, 0.98f) : GlacialCardBg),
        BorderColor = selected ? TacticalTheme.GoldBright : (hovered ? accent : new Color(accent.R, accent.G, accent.B, 0.62f)),
        BorderWidthTop = selected ? 3 : 2,
        BorderWidthLeft = selected ? 2 : 1,
        BorderWidthRight = selected ? 2 : 1,
        BorderWidthBottom = selected ? 3 : 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ShadowColor = selected ? new Color(accent.R, accent.G, accent.B, 0.35f) : new Color(0f, 0f, 0f, 0.40f),
        ShadowSize = selected ? 10 : 4
    };

    /// <summary>
    /// 建立高解析薩米視界／坍縮之眼紋章（官方 ui_vision.png / ui_relic_curse.png 搭配動態坍縮調色）。
    /// </summary>
    public static Control CreateSightEmblem(int collapseLevel, float size)
    {
        var holder = new Control
        {
            CustomMinimumSize = new Vector2(size, size),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        Color tint = GetCollapseTint(collapseLevel);
        TextureRect? frame = TacticalTheme.CreateTextureIcon(SamiDlcCatalog.GetSightEmblemFile(collapseLevel), size);
        if (frame != null)
        {
            frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            frame.Modulate = tint;
            holder.AddChild(frame);
        }

        // 中央顯示簡潔坍縮等級數字，致敬原版視界數值標記
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var lvLbl = new Label
        {
            Text = collapseLevel.ToString(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lvLbl.AddThemeFontSizeOverride("font_size", Math.Max(12, (int)(size * 0.36f)));
        lvLbl.AddThemeColorOverride("font_color", Colors.White);
        lvLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.08f));
        lvLbl.AddThemeConstantOverride("outline_size", 3);
        center.AddChild(lvLbl);
        holder.AddChild(center);

        return holder;
    }

    /// <summary>
    /// 建立仿方舟 IS#4 的「8 格坍縮值進度條」（每格 3 點，共 0~24 點）。
    /// </summary>
    public static HBoxContainer CreateCollapseGaugeBar(int collapseValue, float segWidth, float segHeight)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 3);

        int fullSegments = Math.Clamp(collapseValue / SamiDlcCatalog.CollapsePointsPerLevel, 0, SamiDlcCatalog.MaxCollapseLevel);
        int remainder = Math.Clamp(collapseValue % SamiDlcCatalog.CollapsePointsPerLevel, 0, SamiDlcCatalog.CollapsePointsPerLevel - 1);

        for (int i = 0; i < SamiDlcCatalog.MaxCollapseLevel; i++)
        {
            Color segColor;
            if (i < fullSegments)
            {
                segColor = i >= 5 ? CollapseDeep : (i >= 3 ? CollapseViolet : new Color(0.48f, 0.62f, 1.0f));
            }
            else if (i == fullSegments && remainder > 0)
            {
                float ratio = remainder / (float)SamiDlcCatalog.CollapsePointsPerLevel;
                segColor = new Color(IceCyan.R, IceCyan.G, IceCyan.B, 0.35f + ratio * 0.55f);
            }
            else
            {
                segColor = new Color(0.14f, 0.17f, 0.25f, 0.85f);
            }

            var cell = new PanelContainer
            {
                CustomMinimumSize = new Vector2(segWidth, segHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            cell.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = segColor,
                BorderColor = i < fullSegments ? new Color(0.90f, 0.82f, 1.0f, 0.65f) : new Color(0.24f, 0.30f, 0.44f, 0.70f),
                BorderWidthLeft = 1,
                BorderWidthTop = 1,
                BorderWidthRight = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 1,
                CornerRadiusTopRight = 1,
                CornerRadiusBottomLeft = 1,
                CornerRadiusBottomRight = 1
            });
            row.AddChild(cell);
        }

        return row;
    }
}

/// <summary>
/// 《探索者的銀凇止境》IS#4 獨立局內狀態列 HUD（掛載於 NRun，預設停駐左上角，可自由拖曳與收合）。
/// 仿照明日方舟薩米肉鴿頂部狀態列：展示視界坍縮紋章、8 格坍縮值進度條、4 格坍縮範式原圖槽位與「密文宣告」入口。
/// 僅於本局啟用銀凇止境 DLC 時顯示，與右側黑金危機合約抽屜完全獨立、互不干擾。
/// </summary>
public static class SamiHudWidget
{
    private const string AttachmentId = "act_difficulty_sami_hud";
    private const string NodeName = "ActDifficultySamiHudWidget";

    private sealed class WidgetState
    {
        public NRun Parent { get; }
        public PanelContainer Panel { get; }
        public Control SightSlot { get; set; } = null!;
        public Label LevelLabel { get; set; } = null!;
        public Label CounterLabel { get; set; } = null!;
        public HBoxContainer GaugeHolder { get; set; } = null!;
        public HBoxContainer ParadigmSlotsRow { get; set; } = null!;
        public VBoxContainer ExpandedBody { get; set; } = null!;
        public Button CollapseToggleBtn { get; set; } = null!;
        public Button DeclareButton { get; set; } = null!;
        public Button ArchiveButton { get; set; } = null!;
        public Godot.Timer PollTimer { get; set; } = null!;

        public bool Collapsed { get; set; }
        public bool Dragging { get; set; }
        public Vector2 DragOffset { get; set; }
        public Vector2 SavedPos { get; set; } = new(18f, 76f);
        public string LastSignature { get; set; } = string.Empty;

        public WidgetState(NRun parent, PanelContainer panel)
        {
            Parent = parent;
            Panel = panel;
        }
    }

    private static readonly ConditionalWeakTable<PanelContainer, WidgetState> States = new();
    private static WidgetState? _active;

    public static void Register()
    {
        ModNodeAttachmentRegistry.For(Entry.ModId).RegisterReadyChild<NRun, PanelContainer>(
            AttachmentId,
            _ => new PanelContainer
            {
                Name = NodeName,
                MouseFilter = Control.MouseFilterEnum.Stop,
                Visible = false,
                ZIndex = 122
            },
            Attach,
            new NodeAttachmentOptions
            {
                Name = NodeName,
                DuplicatePolicy = NodeAttachmentDuplicatePolicy.ReuseExistingByName,
                SetupTiming = NodeAttachmentSetupTiming.AfterAdd
            });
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
        if (States.TryGetValue(panel, out WidgetState? existing))
        {
            _active = existing;
            UpdateContent(existing, force: true);
            return;
        }

        var state = new WidgetState(parent, panel);
        States.Add(panel, state);
        _active = state;
        panel.ZIndex = 122;
        panel.ClipContents = true;
        panel.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateGlacialPanelStyle(SamiUiPalette.IceCyan, topWidth: 3));

        // Nano Banana 薩米北地極光背景層（柔和低透明底紋，不遮字體）
        Texture2D? auroraBg = TacticalAssetLoader.LoadTexture("sami/ui_header_aurora_bg.png");
        if (auroraBg != null)
        {
            var bgRect = new TextureRect
            {
                Texture = auroraBg,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = new Color(1f, 1f, 1f, 0.36f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            bgRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            panel.AddChild(bgRect);
        }

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 6);
        margin.AddChild(rootVBox);

        // === 頂部列：視界紋章 ＋ 坍縮等級 ＋ 密文宣告快速鈕 ＋ 收合鍵 ===
        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        topRow.AddThemeConstantOverride("separation", 8);
        rootVBox.AddChild(topRow);

        var sightSlot = new CenterContainer
        {
            CustomMinimumSize = new Vector2(40f, 40f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topRow.AddChild(sightSlot);
        state.SightSlot = sightSlot;

        var infoCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        infoCol.AddThemeConstantOverride("separation", 3);
        topRow.AddChild(infoCol);

        var titleLine = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        titleLine.AddThemeConstantOverride("separation", 6);
        infoCol.AddChild(titleLine);

        var lvLbl = new Label
        {
            Text = "銀凇止境 · 坍縮 Lv.0",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lvLbl.AddThemeFontSizeOverride("font_size", 13);
        lvLbl.AddThemeColorOverride("font_color", SamiUiPalette.IceCyanSoft);
        titleLine.AddChild(lvLbl);
        state.LevelLabel = lvLbl;

        var counterLbl = new Label
        {
            Text = "0/24",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        counterLbl.AddThemeFontSizeOverride("font_size", 11);
        counterLbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        titleLine.AddChild(counterLbl);
        state.CounterLabel = counterLbl;

        var gaugeHolder = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        infoCol.AddChild(gaugeHolder);
        state.GaugeHolder = gaugeHolder;

        var declareBtn = new Button
        {
            Text = "密文(0)",
            CustomMinimumSize = new Vector2(88f, 34f),
            TooltipText = "開啟《探索者的銀凇止境》密文板宣告台"
        };
        TacticalTheme.ApplyButtonStyle(declareBtn, TacticalButtonKind.SupportBlue, 12);
        declareBtn.Pressed += () => SamiFoldartalOverlay.Open(parent, initialTab: 0);
        topRow.AddChild(declareBtn);
        state.DeclareButton = declareBtn;

        var toggleBtn = new Button
        {
            Text = "▾",
            CustomMinimumSize = new Vector2(26f, 34f),
            TooltipText = "展開／收合坍縮範式槽位列"
        };
        TacticalTheme.ApplyButtonStyle(toggleBtn, TacticalButtonKind.Ghost, 12);
        toggleBtn.Pressed += () =>
        {
            state.Collapsed = !state.Collapsed;
            state.ExpandedBody.Visible = !state.Collapsed;
            state.CollapseToggleBtn.Text = state.Collapsed ? "▸" : "▾";
            Callable.From(() => RefitPosition(state)).CallDeferred();
        };
        topRow.AddChild(toggleBtn);
        state.CollapseToggleBtn = toggleBtn;

        topRow.GuiInput += evt => OnDragInput(state, evt);

        // === 展開列：4 格坍縮範式原圖槽位 ＋ 範式輯錄按鈕 ===
        var expandedBody = new VBoxContainer();
        expandedBody.AddThemeConstantOverride("separation", 5);
        rootVBox.AddChild(expandedBody);
        state.ExpandedBody = expandedBody;

        var bottomRow = new HBoxContainer();
        bottomRow.AddThemeConstantOverride("separation", 6);
        expandedBody.AddChild(bottomRow);

        var paradigmSlotsRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        paradigmSlotsRow.AddThemeConstantOverride("separation", 5);
        bottomRow.AddChild(paradigmSlotsRow);
        state.ParadigmSlotsRow = paradigmSlotsRow;

        var archiveBtn = new Button
        {
            Text = "範式輯錄",
            CustomMinimumSize = new Vector2(72f, 32f),
            TooltipText = "檢視 4 格坍縮範式詳細效果與國度／趨同狀態"
        };
        TacticalTheme.ApplyButtonStyle(archiveBtn, TacticalButtonKind.Ghost, 11);
        archiveBtn.Pressed += () => SamiFoldartalOverlay.Open(parent, initialTab: 1);
        bottomRow.AddChild(archiveBtn);
        state.ArchiveButton = archiveBtn;

        var timer = new Godot.Timer
        {
            WaitTime = 0.40,
            Autostart = true,
            OneShot = false
        };
        timer.Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(panel))
            {
                UpdateContent(state, force: false);
            }
        };
        panel.AddChild(timer);
        state.PollTimer = timer;

        panel.TreeExiting += () =>
        {
            if (_active == state) _active = null;
        };

        Callable.From(() => RefitPosition(state)).CallDeferred();
        UpdateContent(state, force: true);
    }

    private static void OnDragInput(WidgetState state, InputEvent evt)
    {
        if (evt is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                state.Dragging = true;
                state.DragOffset = mb.GlobalPosition - state.Panel.GlobalPosition;
            }
            else if (state.Dragging)
            {
                state.Dragging = false;
                ClampPosition(state);
            }
        }
        else if (evt is InputEventMouseMotion mm && state.Dragging)
        {
            state.SavedPos = mm.GlobalPosition - state.DragOffset;
            state.Panel.Position = state.SavedPos;
            ClampPosition(state);
        }
    }

    private static void RefitPosition(WidgetState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;
        state.Panel.ResetSize();
        state.Panel.Position = state.SavedPos;
        ClampPosition(state);
    }

    private static void ClampPosition(WidgetState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;
        Viewport? vp = state.Panel.GetViewport();
        if (vp == null) return;
        Rect2 vpRect = vp.GetVisibleRect();
        Vector2 sz = state.Panel.Size;
        float maxX = Math.Max(8f, vpRect.Size.X - sz.X - 8f);
        float maxY = Math.Max(8f, vpRect.Size.Y - sz.Y - 8f);
        state.SavedPos = new Vector2(
            Math.Clamp(state.SavedPos.X, 8f, maxX),
            Math.Clamp(state.SavedPos.Y, 56f, maxY));
        state.Panel.Position = state.SavedPos;
    }

    private static void UpdateContent(WidgetState state, bool force)
    {
        if (!GodotObject.IsInstanceValid(state.Panel)) return;
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            !contracts.Sami.Enabled)
        {
            state.Panel.Visible = false;
            return;
        }

        state.Panel.Visible = true;
        SamiRunState sami = contracts.Sami;
        int hitThresh = SamiCollapseEngine.GetDamageHitsPerCollapse(runState.Players.Count);

        string paraKey = string.Join(",", sami.ActiveParadigms.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}:{kv.Value}"));
        string sig = $"{sami.CollapseValue}|{sami.DamageHitCounter}/{hitThresh}|{sami.OwnedFoldartals.Count}|{sami.DominionMapCoords.Count}|{sami.DeclaredMapNodes.Count}|{paraKey}";
        if (!force && sig == state.LastSignature) return;
        state.LastSignature = sig;

        Color accent = SamiUiPalette.GetCollapseTint(sami.CollapseLevel);
        state.Panel.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateGlacialPanelStyle(accent, topWidth: 3));

        foreach (Node c in state.SightSlot.GetChildren()) c.QueueFree();
        state.SightSlot.AddChild(SamiUiPalette.CreateSightEmblem(sami.CollapseLevel, 40f));

        state.LevelLabel.Text = $"銀凇止境 · 坍縮 Lv.{sami.CollapseLevel}";
        state.LevelLabel.AddThemeColorOverride("font_color", accent);
        state.CounterLabel.Text = $"{sami.CollapseValue}/{SamiDlcCatalog.MaxCollapseValue} · 傷 {sami.DamageHitCounter}/{hitThresh}";

        var tipSb = new StringBuilder();
        tipSb.AppendLine($"探索者的銀凇止境 // 坍縮觀測");
        tipSb.AppendLine($"• 坍縮等級：Lv.{sami.CollapseLevel}/{SamiDlcCatalog.MaxCollapseLevel}（坍縮值 {sami.CollapseValue}/{SamiDlcCatalog.MaxCollapseValue}）");
        tipSb.AppendLine($"• 戰鬥損血累積：{sami.DamageHitCounter}/{hitThresh}（達上限坍縮值 +1）");
        tipSb.AppendLine($"• 本幕地圖【國度】節點：{sami.DominionMapCoords.Count} 處");
        tipSb.AppendLine($"• 地圖路徑密文烙印：{sami.DeclaredMapNodes.Count} 處");
        tipSb.AppendLine($"• 持有密文板：{sami.OwnedFoldartals.Count}/{SamiDlcCatalog.MaxOwnedFoldartals} 塊");
        if (sami.ConvergenceAppliedMaxHpLoss > 0)
        {
            tipSb.AppendLine($"• 趨同性消耗暫扣血上限：-{sami.ConvergenceAppliedMaxHpLoss}（降坍縮即回補）");
        }
        state.Panel.TooltipText = tipSb.ToString().TrimEnd();

        foreach (Node c in state.GaugeHolder.GetChildren()) c.QueueFree();
        state.GaugeHolder.AddChild(SamiUiPalette.CreateCollapseGaugeBar(sami.CollapseValue, segWidth: 16f, segHeight: 7f));

        bool hasPair = sami.OwnedFoldartals.Any(id => SamiDlcCatalog.TryGetFoldartal(id, out var d) && d.Slot == FoldartalSlot.Layout) &&
                       sami.OwnedFoldartals.Any(id => SamiDlcCatalog.TryGetFoldartal(id, out var d) && d.Slot == FoldartalSlot.Effect);
        state.DeclareButton.Text = hasPair
            ? $"✦ 密文({sami.OwnedFoldartals.Count})"
            : $"密文({sami.OwnedFoldartals.Count})";
        TacticalTheme.ApplyButtonStyle(
            state.DeclareButton,
            hasPair ? TacticalButtonKind.GoldPrimary : TacticalButtonKind.SupportBlue,
            12);

        // 渲染 4 格官方坍縮範式原圖槽位（仿 IS#4 介面！）
        foreach (Node c in state.ParadigmSlotsRow.GetChildren()) c.QueueFree();
        var activeList = sami.ActiveParadigms.ToList();
        for (int i = 0; i < SamiDlcCatalog.MaxActiveParadigms; i++)
        {
            if (i < activeList.Count && SamiDlcCatalog.TryGetParadigm(activeList[i].Key, out SamiParadigmDefinition pDef))
            {
                int lv = activeList[i].Value;
                Color slotBorder = lv >= 2 ? SamiUiPalette.CollapseDeep : SamiUiPalette.CollapseViolet;
                string tipText = $"【{(lv >= 2 ? pDef.Level2Name : pDef.Level1Name)}（{(lv >= 2 ? "II 階深化" : "I 階初始")}）】\n" +
                                 $"{(lv >= 2 ? pDef.Level2Description : pDef.Level1Description)}";
                if (!string.IsNullOrWhiteSpace(pDef.BenefitSummary))
                {
                    tipText += $"\n✦ 正回饋：{pDef.BenefitSummary}";
                }
                var slot = new PanelContainer
                {
                    CustomMinimumSize = new Vector2(34f, 34f),
                    MouseFilter = Control.MouseFilterEnum.Stop,
                    TooltipText = tipText
                };
                slot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.08f, 0.05f, 0.14f, 0.96f),
                    BorderColor = slotBorder,
                    BorderWidthLeft = 2,
                    BorderWidthTop = 2,
                    BorderWidthRight = 2,
                    BorderWidthBottom = 2,
                    CornerRadiusTopLeft = 3,
                    CornerRadiusTopRight = 3,
                    CornerRadiusBottomLeft = 3,
                    CornerRadiusBottomRight = 3
                });

                var inner = new Control { CustomMinimumSize = new Vector2(30f, 30f), MouseFilter = Control.MouseFilterEnum.Ignore };
                TextureRect? icon = TacticalTheme.CreateTextureIcon(pDef.ChaosIconFile, 28f);
                if (icon != null)
                {
                    icon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                    inner.AddChild(icon);
                }

                var tierTag = new Label
                {
                    Text = lv >= 2 ? "II" : "I",
                    Position = new Vector2(16f, 16f),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                tierTag.AddThemeFontSizeOverride("font_size", 10);
                tierTag.AddThemeColorOverride("font_color", lv >= 2 ? TacticalTheme.GoldBright : SamiUiPalette.IceCyanSoft);
                tierTag.AddThemeColorOverride("font_outline_color", Colors.Black);
                tierTag.AddThemeConstantOverride("outline_size", 2);
                inner.AddChild(tierTag);

                slot.AddChild(inner);
                state.ParadigmSlotsRow.AddChild(slot);
            }
            else
            {
                var emptySlot = new PanelContainer
                {
                    CustomMinimumSize = new Vector2(34f, 34f),
                    MouseFilter = Control.MouseFilterEnum.Stop,
                    TooltipText = $"坍縮範式槽位 {i + 1}/4：尚稱平靜（未觸發）"
                };
                emptySlot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.04f, 0.055f, 0.09f, 0.72f),
                    BorderColor = new Color(0.20f, 0.28f, 0.40f, 0.55f),
                    BorderWidthLeft = 1,
                    BorderWidthTop = 1,
                    BorderWidthRight = 1,
                    BorderWidthBottom = 1,
                    CornerRadiusTopLeft = 3,
                    CornerRadiusTopRight = 3,
                    CornerRadiusBottomLeft = 3,
                    CornerRadiusBottomRight = 3
                });
                var dash = new Label
                {
                    Text = "◇",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                dash.AddThemeFontSizeOverride("font_size", 12);
                dash.AddThemeColorOverride("font_color", new Color(0.28f, 0.36f, 0.50f, 0.7f));
                emptySlot.AddChild(dash);
                state.ParadigmSlotsRow.AddChild(emptySlot);
            }
        }

        Callable.From(() => RefitPosition(state)).CallDeferred();
    }
}
