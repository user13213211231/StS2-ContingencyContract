using Godot;

namespace ActDifficultyScaler;

internal enum TacticalButtonKind
{
    GoldPrimary,
    CrimsonPrimary,
    SupportBlue,
    Ghost
}

/// <summary>
/// 黑金／紅黑戰術簡約風統一視覺設計系統（仿明日方舟危機合約俐落幾何風格）。
/// </summary>
internal static class TacticalTheme
{
    // === 核心戰術色票 ===
    public static readonly Color ObsidianBg = new(0.043f, 0.047f, 0.063f, 0.95f);      // #0B0C10
    public static readonly Color CardBg = new(0.078f, 0.086f, 0.114f, 0.96f);          // #14161D
    public static readonly Color CardHoverBg = new(0.110f, 0.118f, 0.155f, 0.98f);
    public static readonly Color SlotBg = new(0.055f, 0.062f, 0.086f, 0.95f);          // #0E1016
    public static readonly Color Hairline = new(0.175f, 0.195f, 0.250f, 0.90f);        // #2D3240

    public static readonly Color Gold = new(0.898f, 0.745f, 0.325f, 1.0f);             // #E5BE53
    public static readonly Color GoldBright = new(0.965f, 0.855f, 0.510f, 1.0f);       // #F6DA82
    public static readonly Color GoldDim = new(0.620f, 0.490f, 0.180f, 0.90f);

    public static readonly Color Crimson = new(0.850f, 0.200f, 0.220f, 1.0f);          // #D93338
    public static readonly Color CrimsonBright = new(1.000f, 0.310f, 0.330f, 1.0f);    // #FF4F54
    public static readonly Color CrimsonDark = new(0.420f, 0.090f, 0.110f, 0.95f);

    public static readonly Color SupportBlue = new(0.231f, 0.643f, 0.910f, 1.0f);      // #3BA4E8
    public static readonly Color SupportBlueBright = new(0.431f, 0.776f, 1.000f, 1.0f);// #6EC6FF

    public static readonly Color BenefitEmerald = new(0.260f, 0.790f, 0.560f, 1.0f);   // #42C98F
    public static readonly Color BenefitBg = new(0.060f, 0.145f, 0.115f, 0.94f);
    public static readonly Color RareViolet = new(0.670f, 0.500f, 0.960f, 1.0f);       // #AB80F5

    public static readonly Color TextPrimary = new(0.940f, 0.950f, 0.968f, 1.0f);      // #F0F2F7
    public static readonly Color TextSecondary = new(0.760f, 0.790f, 0.845f, 1.0f);
    public static readonly Color TextMuted = new(0.575f, 0.610f, 0.680f, 1.0f);

    public static Color GetCollectibleRarityColor(CollectibleRarity rarity, bool isKingPiece = false)
    {
        if (isKingPiece) return GoldBright;
        return rarity switch
        {
            CollectibleRarity.Legendary => GoldBright,
            CollectibleRarity.Rare => RareViolet,
            _ => SupportBlueBright
        };
    }

    private static StyleBoxFlat? _cachedMainPanelGold;
    private static StyleBoxFlat? _cachedMainPanelCrimson;
    private static StyleBoxFlat? _cachedBenefitStyle;
    private static StyleBoxFlat? _cachedInputNormal;
    private static StyleBoxFlat? _cachedInputFocus;
    private static StyleBoxFlat? _cachedInputReadOnly;
    private static readonly Dictionary<TacticalButtonKind, (Color Text, StyleBoxFlat Normal, StyleBoxFlat Hover, StyleBoxFlat Pressed, StyleBoxFlat Focus, StyleBoxFlat Disabled)> ButtonStyleCache = new();

    public static PanelContainer CreateBenefitBanner(string benefitText, float maxWidth = 262f)
    {
        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(maxWidth, 0f)
        };
        _cachedBenefitStyle ??= new StyleBoxFlat
        {
            BgColor = BenefitBg,
            BorderColor = BenefitEmerald,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 8,
            ContentMarginTop = 5,
            ContentMarginRight = 8,
            ContentMarginBottom = 5
        };
        panel.AddThemeStyleboxOverride("panel", _cachedBenefitStyle);

        var lbl = new Label
        {
            Text = $"✦ 正收益：{benefitText}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(Math.Max(120f, maxWidth - 20f), 0f)
        };
        lbl.AddThemeFontSizeOverride("font_size", 12);
        lbl.AddThemeColorOverride("font_color", BenefitEmerald);
        panel.AddChild(lbl);
        return panel;
    }

    public static Color GetRiskAccent(int riskLevel) => riskLevel switch
    {
        1 => new Color(0.82f, 0.74f, 0.48f, 1.0f), // 戰術淡金
        2 => new Color(0.96f, 0.72f, 0.20f, 1.0f), // 危機亮金
        _ => CrimsonBright                          // 警戒緋紅
    };

    public static Color GetGradeColor(string grade) => grade switch
    {
        "EX" => new Color(1.0f, 0.25f, 0.42f),   // 絕境緋金霓虹紅
        "SSS" => CrimsonBright,
        "SS" => new Color(1.0f, 0.66f, 0.20f),
        "S" => GoldBright,
        "A" => Gold,
        "B" => new Color(0.82f, 0.84f, 0.88f),
        "支援" => SupportBlueBright,
        _ => TextMuted
    };

    public static StyleBoxFlat CreateMainPanelStyle(bool crimsonTopBar = false)
    {
        if (crimsonTopBar)
        {
            return _cachedMainPanelCrimson ??= BuildMainPanelStyle(true);
        }
        return _cachedMainPanelGold ??= BuildMainPanelStyle(false);
    }

    private static StyleBoxFlat BuildMainPanelStyle(bool crimsonTopBar) => new()
    {
        BgColor = ObsidianBg,
        BorderColor = crimsonTopBar ? Crimson : Gold,
        BorderWidthTop = 3,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ShadowColor = new Color(0f, 0f, 0f, 0.58f),
        ShadowSize = 10,
        ShadowOffset = new Vector2(0f, 4f)
    };

    public static StyleBoxFlat CreateDataBlockStyle(Color leftAccent)
    {
        return new StyleBoxFlat
        {
            BgColor = SlotBg,
            BorderColor = leftAccent,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 10,
            ContentMarginTop = 7,
            ContentMarginRight = 10,
            ContentMarginBottom = 7
        };
    }

    public static StyleBoxFlat CreateContractCardStyle(Color accent, bool hovered)
    {
        return new StyleBoxFlat
        {
            BgColor = hovered ? CardHoverBg : CardBg,
            BorderColor = hovered ? accent : new Color(accent.R, accent.G, accent.B, 0.68f),
            BorderWidthTop = 4,
            BorderWidthLeft = hovered ? 2 : 1,
            BorderWidthRight = hovered ? 2 : 1,
            BorderWidthBottom = hovered ? 2 : 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ShadowColor = hovered ? new Color(accent.R, accent.G, accent.B, 0.25f) : new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = hovered ? 12 : 6
        };
    }

    public static void ApplyButtonStyle(Button button, TacticalButtonKind kind, int fontSize = 14)
    {
        if (!ButtonStyleCache.TryGetValue(kind, out var cached))
        {
            (Color bg, Color hover, Color pressed, Color border, Color text) = kind switch
            {
                TacticalButtonKind.GoldPrimary => (
                    new Color(0.20f, 0.165f, 0.075f, 0.96f),
                    new Color(0.30f, 0.245f, 0.100f, 0.98f),
                    new Color(0.14f, 0.115f, 0.055f, 0.98f),
                    Gold,
                    GoldBright),
                TacticalButtonKind.CrimsonPrimary => (
                    new Color(0.28f, 0.075f, 0.090f, 0.96f),
                    new Color(0.42f, 0.105f, 0.125f, 0.98f),
                    new Color(0.20f, 0.055f, 0.068f, 0.98f),
                    CrimsonBright,
                    TextPrimary),
                TacticalButtonKind.SupportBlue => (
                    new Color(0.085f, 0.205f, 0.320f, 0.96f),
                    new Color(0.125f, 0.300f, 0.455f, 0.98f),
                    new Color(0.060f, 0.150f, 0.240f, 0.98f),
                    SupportBlueBright,
                    TextPrimary),
                _ => (
                    new Color(0.10f, 0.11f, 0.145f, 0.92f),
                    new Color(0.16f, 0.175f, 0.225f, 0.96f),
                    new Color(0.07f, 0.08f, 0.105f, 0.96f),
                    Hairline,
                    TextSecondary)
            };

            cached = (
                text,
                MakeBtnBox(bg, border),
                MakeBtnBox(hover, kind == TacticalButtonKind.Ghost ? Gold : border),
                MakeBtnBox(pressed, border),
                MakeBtnBox(hover, GoldBright),
                MakeBtnBox(new Color(0.07f, 0.075f, 0.095f, 0.7f), Hairline));
            ButtonStyleCache[kind] = cached;
        }

        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", cached.Text);
        button.AddThemeColorOverride("font_hover_color", TextPrimary);
        button.AddThemeColorOverride("font_pressed_color", TextPrimary);
        button.AddThemeColorOverride("font_disabled_color", TextMuted);

        button.AddThemeStyleboxOverride("normal", cached.Normal);
        button.AddThemeStyleboxOverride("hover", cached.Hover);
        button.AddThemeStyleboxOverride("pressed", cached.Pressed);
        button.AddThemeStyleboxOverride("focus", cached.Focus);
        button.AddThemeStyleboxOverride("disabled", cached.Disabled);
    }

    private static StyleBoxFlat MakeBtnBox(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ContentMarginLeft = 10,
        ContentMarginTop = 5,
        ContentMarginRight = 10,
        ContentMarginBottom = 5
    };

    public static void ApplyLineEditStyle(LineEdit edit, int fontSize = 14)
    {
        edit.AddThemeFontSizeOverride("font_size", fontSize);
        edit.AddThemeColorOverride("font_color", TextPrimary);
        edit.AddThemeColorOverride("font_uneditable_color", TextMuted);
        edit.AddThemeColorOverride("font_placeholder_color", TextMuted);
        edit.AddThemeColorOverride("caret_color", GoldBright);

        edit.AddThemeStyleboxOverride("normal", _cachedInputNormal ??= MakeInputBox(SlotBg, Hairline));
        edit.AddThemeStyleboxOverride("focus", _cachedInputFocus ??= MakeInputBox(new Color(0.08f, 0.09f, 0.12f, 1.0f), Gold));
        edit.AddThemeStyleboxOverride("read_only", _cachedInputReadOnly ??= MakeInputBox(new Color(0.045f, 0.05f, 0.07f, 0.85f), Hairline));
    }

    private static StyleBoxFlat MakeInputBox(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ContentMarginLeft = 8,
        ContentMarginTop = 3,
        ContentMarginRight = 8,
        ContentMarginBottom = 3
    };

    public static Control CreateDivider(Color? color = null)
    {
        return new ColorRect
        {
            Color = color ?? Hairline,
            CustomMinimumSize = new Vector2(0f, 1f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static TextureRect? CreateTextureIcon(string fileName, float size)
    {
        Texture2D? tex = TacticalAssetLoader.LoadTexture(fileName);
        if (tex == null)
        {
            return null;
        }

        return new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static PanelContainer CreateRiskBadge(int riskLevel, int scorePoints)
    {
        Color accent = GetRiskAccent(riskLevel);
        var pill = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(accent.R, accent.G, accent.B, 0.20f),
            BorderColor = accent,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 8,
            ContentMarginTop = 3,
            ContentMarginRight = 8,
            ContentMarginBottom = 3
        });

        var lbl = new Label
        {
            Text = $"RISK {riskLevel}  //  +{scorePoints}",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", 13);
        lbl.AddThemeColorOverride("font_color", accent);
        pill.AddChild(lbl);
        return pill;
    }

    public static void AnimateFadeIn(Control target, float duration = 0.18f)
    {
        if (!GodotObject.IsInstanceValid(target))
        {
            return;
        }

        target.Modulate = new Color(1f, 1f, 1f, 0f);
        Tween? tween = target.CreateTween();
        tween?.TweenProperty(target, "modulate:a", 1.0f, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// 建立可滑鼠懸停檢視詳細效果的詞條戰術小標籤（Chip）。
    /// </summary>
    public static PanelContainer CreateContractChip(
        ContractDefinition def,
        Action<ContractDefinition, Control> onHover,
        Action onUnhover)
    {
        Color accent = GetRiskAccent(def.RiskLevel);
        var normalStyle = MakeChipStyle(accent, hovered: false);
        var hoverStyle = MakeChipStyle(accent, hovered: true);

        var chip = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        chip.AddThemeStyleboxOverride("panel", normalStyle);

        var lbl = new Label
        {
            Text = $"{def.Name}",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", 13);
        lbl.AddThemeColorOverride("font_color", accent);
        chip.AddChild(lbl);

        chip.MouseEntered += () =>
        {
            chip.AddThemeStyleboxOverride("panel", hoverStyle);
            onHover(def, chip);
        };
        chip.MouseExited += () =>
        {
            chip.AddThemeStyleboxOverride("panel", normalStyle);
            onUnhover();
        };

        return chip;
    }

    private static StyleBoxFlat MakeChipStyle(Color accent, bool hovered) => new()
    {
        BgColor = new Color(accent.R, accent.G, accent.B, hovered ? 0.28f : 0.13f),
        BorderColor = hovered ? accent : new Color(accent.R, accent.G, accent.B, 0.72f),
        BorderWidthLeft = 3,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ContentMarginLeft = 8,
        ContentMarginTop = 4,
        ContentMarginRight = 8,
        ContentMarginBottom = 4
    };

    private static readonly ContractCategory[] CategoryDisplayOrder =
    [
        ContractCategory.DlcEnding,
        ContractCategory.Apex,
        ContractCategory.EnemyBuff,
        ContractCategory.PlayerLimit,
        ContractCategory.Economy,
        ContractCategory.SpecialRule,
        ContractCategory.Multiplayer
    ];

    public static Color GetCategoryColor(ContractCategory category) => category switch
    {
        ContractCategory.DlcEnding => new Color(0.48f, 0.86f, 1.00f),
        ContractCategory.Apex => new Color(1.00f, 0.36f, 0.38f),
        ContractCategory.EnemyBuff => CrimsonBright,
        ContractCategory.PlayerLimit => new Color(0.95f, 0.72f, 0.34f),
        ContractCategory.Economy => Gold,
        ContractCategory.SpecialRule => new Color(0.84f, 0.80f, 0.62f),
        ContractCategory.Multiplayer => new Color(0.98f, 0.45f, 0.52f),
        _ => TextSecondary
    };

    public static string GetCategoryLabel(ContractCategory category) => category switch
    {
        ContractCategory.DlcEnding => "DLC 結局",
        ContractCategory.Apex => "終極協議",
        ContractCategory.EnemyBuff => "敵方強化",
        ContractCategory.PlayerLimit => "玩家限制",
        ContractCategory.Economy => "經濟緊縮",
        ContractCategory.SpecialRule => "特殊規則",
        ContractCategory.Multiplayer => "多人專屬",
        _ => "其他"
    };

    public static PanelContainer CreateRewardBanner(ContractSignupReward reward, float innerWidth)
    {
        var banner = new PanelContainer
        {
            CustomMinimumSize = new Vector2(innerWidth, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        banner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.24f, 0.19f, 0.06f, 0.92f),
            BorderColor = GoldBright,
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 8,
            ContentMarginTop = 5,
            ContentMarginRight = 8,
            ContentMarginBottom = 5
        });

        var lbl = new Label
        {
            Text = $"★ 簽署獎勵：{reward.FormatSummary()}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(Math.Max(120f, innerWidth - 20f), 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontSizeOverride("font_size", 13);
        lbl.AddThemeColorOverride("font_color", GoldBright);
        banner.AddChild(lbl);
        return banner;
    }

    /// <summary>
    /// 依詞條種類分組渲染戰術標籤（僅顯示有已生效詞條的分類），每個標籤皆支援滑鼠懸停檢視詳細效果。
    /// </summary>
    public static void PopulateGroupedContractChips(
        VBoxContainer container,
        IEnumerable<ContractDefinition> activeDefs,
        float innerWidth,
        Action<ContractDefinition, Control> onHover,
        Action onUnhover)
    {
        foreach (Node child in container.GetChildren())
        {
            child.QueueFree();
        }

        var grouped = activeDefs
            .GroupBy(d => d.Category)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (ContractCategory category in CategoryDisplayOrder)
        {
            if (!grouped.TryGetValue(category, out List<ContractDefinition>? list) || list.Count == 0)
            {
                continue;
            }

            var groupBox = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(innerWidth, 0f)
            };
            groupBox.AddThemeConstantOverride("separation", 4);
            container.AddChild(groupBox);

            var groupTitle = new Label
            {
                Text = $"▸ {GetCategoryLabel(category)}（{list.Count}）",
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            groupTitle.AddThemeFontSizeOverride("font_size", 12);
            groupTitle.AddThemeColorOverride("font_color", GetCategoryColor(category));
            groupBox.AddChild(groupTitle);

            var flow = new HFlowContainer
            {
                CustomMinimumSize = new Vector2(innerWidth, 0f)
            };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 5);
            groupBox.AddChild(flow);

            foreach (ContractDefinition def in list)
            {
                flow.AddChild(CreateContractChip(def, onHover, onUnhover));
            }
        }
    }

    /// <summary>
    /// 建立單例風格的黑金懸停說明浮動卡片（掛載在父畫面上，滑鼠移過詞條標籤時顯示並自動貼齊螢幕不裁切）。
    /// </summary>
    public static TacticalTooltipPopup CreateTooltipPopup(Node hostParent, int zIndex = 240)
    {
        return new TacticalTooltipPopup(hostParent, zIndex);
    }
}

/// <summary>
/// 戰術詞條懸停說明浮動視窗控制器。
/// </summary>
internal sealed class TacticalTooltipPopup
{
    private const float TooltipWidth = 316f;
    private const float InnerWidth = 288f;

    private readonly PanelContainer _panel;
    private readonly Label _headerLabel;
    private readonly Label _metaLabel;
    private readonly Label _descLabel;
    private readonly TextureRect _iconRect;

    public TacticalTooltipPopup(Node hostParent, int zIndex)
    {
        _panel = new PanelContainer
        {
            Name = "ActDifficultyContractTooltip",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(TooltipWidth, 0f),
            ZIndex = zIndex
        };
        _panel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));
        hostParent.AddChild(_panel);

        var margin = new MarginContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        _panel.AddChild(margin);

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        box.AddThemeConstantOverride("separation", 6);
        margin.AddChild(box);

        var topRow = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(topRow);

        _iconRect = new TextureRect
        {
            Visible = false,
            CustomMinimumSize = new Vector2(26f, 26f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        topRow.AddChild(_iconRect);

        _headerLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _headerLabel.AddThemeFontSizeOverride("font_size", 16);
        topRow.AddChild(_headerLabel);

        _metaLabel = new Label
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _metaLabel.AddThemeFontSizeOverride("font_size", 12);
        _metaLabel.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        box.AddChild(_metaLabel);

        box.AddChild(TacticalTheme.CreateDivider());

        _descLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _descLabel.AddThemeFontSizeOverride("font_size", 14);
        _descLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(_descLabel);
    }

    public void ShowFor(ContractDefinition def, Control anchorChip)
    {
        if (!GodotObject.IsInstanceValid(_panel) || !GodotObject.IsInstanceValid(anchorChip))
        {
            return;
        }

        Color accent = TacticalTheme.GetRiskAccent(def.RiskLevel);
        _panel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: def.RiskLevel >= 3));

        _headerLabel.Text = def.Name;
        _headerLabel.AddThemeColorOverride("font_color", accent);
        _metaLabel.Text = $"RISK Lv.{def.RiskLevel}  //  +{def.ScorePoints} 分  //  {def.CategoryLabel}";
        _descLabel.Text = def.SignupReward is { HasAnyReward: true }
            ? $"{def.Description}\n\n★ 簽署獎勵：{def.SignupReward.FormatSummary()}"
            : def.Description;

        string? iconFile = ContractCatalog.TryGetFamily(def.FamilyId, out ContractFamily fam) ? fam.PreviewIconFile : null;
        Texture2D? tex = iconFile != null ? TacticalAssetLoader.LoadTexture(iconFile) : null;
        _iconRect.Texture = tex;
        _iconRect.Visible = tex != null;

        _panel.Visible = true;
        _panel.MoveToFront();
        _panel.Size = new Vector2(TooltipWidth, 0f);
        _panel.ResetSize();

        Callable.From(() => PositionNear(anchorChip)).CallDeferred();
    }

    public void Hide()
    {
        if (GodotObject.IsInstanceValid(_panel))
        {
            _panel.Visible = false;
        }
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_panel))
        {
            _panel.QueueFree();
        }
    }

    private void PositionNear(Control anchorChip)
    {
        if (!GodotObject.IsInstanceValid(_panel) || !GodotObject.IsInstanceValid(anchorChip) || !_panel.Visible)
        {
            return;
        }

        _panel.Size = new Vector2(TooltipWidth, 0f);
        _panel.ResetSize();

        Viewport? vp = _panel.GetViewport();
        if (vp == null) return;

        Rect2 vpRect = vp.GetVisibleRect();
        Rect2 chipRect = anchorChip.GetGlobalRect();
        Vector2 tipSize = _panel.Size;

        // 優先顯示在標籤左側（因為 HUD 在右上角）；若左側空間不夠則改放右側
        float x = chipRect.Position.X - tipSize.X - 14f;
        if (x < vpRect.Position.X + 12f)
        {
            x = chipRect.End.X + 14f;
        }

        x = Math.Clamp(x, vpRect.Position.X + 12f, Math.Max(vpRect.Position.X + 12f, vpRect.End.X - tipSize.X - 12f));
        float y = Math.Clamp(chipRect.Position.Y - 8f, vpRect.Position.Y + 12f, Math.Max(vpRect.Position.Y + 12f, vpRect.End.Y - tipSize.Y - 12f));

        _panel.GlobalPosition = new Vector2(x, y);
    }
}

