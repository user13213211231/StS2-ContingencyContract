using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using STS2RitsuLib.Scaffolding.Godot.NodeAttachments;

namespace ActDifficultyScaler;

/// <summary>
/// 角色選擇介面（NCharacterSelectScreen）戰術難度設定面板（黑金／紅黑戰術簡約風）。
/// </summary>
public static class DifficultyPanel
{
    private const string AttachmentId = "act_difficulty_panel";
    private const string NodeName = "ActDifficultyScalerPanel";
    private const float ExpandedWidth = 392f;
    private const float CollapsedWidth = 240f;
    private const float InnerWidth = 364f;

    private sealed class PanelState
    {
        public NCharacterSelectScreen Parent { get; }
        public PanelContainer Panel { get; }
        public HBoxContainer Header { get; set; } = null!;
        public VBoxContainer Body { get; set; } = null!;
        public Button CollapseButton { get; set; } = null!;

        public LineEdit HpBonusEdit { get; set; } = null!;
        public LineEdit AttackBonusEdit { get; set; } = null!;
        public LineEdit BlockBonusEdit { get; set; } = null!;
        public LineEdit AttackCapPercentEdit { get; set; } = null!;
        public LineEdit AttackSingleHitCapEdit { get; set; } = null!;
        public LineEdit ContractIntervalEdit { get; set; } = null!;
        public Dictionary<string, Button> SupportButtons { get; } = new(StringComparer.Ordinal);
        public HashSet<string> SelectedSupportIds { get; } = new(StringComparer.Ordinal);
        public Button AbyssModeButton { get; set; } = null!;
        public Label AbyssModeHintLabel { get; set; } = null!;
        public Button SamiDlcButton { get; set; } = null!;
        public Label SamiDlcHintLabel { get; set; } = null!;
        public List<Button> PresetButtons { get; } = [];
        public bool AbyssModeEnabled { get; set; }
        public bool SamiDlcEnabled { get; set; }

        public Button ApplyButton { get; set; } = null!;
        public Button ResetButton { get; set; } = null!;
        public Label PreviewLabel { get; set; } = null!;
        public Label StatusLabel { get; set; } = null!;

        public bool IsHost { get; set; }
        public bool Dragging { get; set; }
        public bool HasUserMoved { get; set; }
        public Vector2 DragOffset { get; set; }

        public PanelState(NCharacterSelectScreen parent, PanelContainer panel)
        {
            Parent = parent;
            Panel = panel;
        }
    }

    private static readonly ConditionalWeakTable<PanelContainer, PanelState> States = new();
    private static PanelState? _active;

    public static void Register()
    {
        ModNodeAttachmentRegistry.For(Entry.ModId).RegisterReadyChild<NCharacterSelectScreen, PanelContainer>(
            AttachmentId,
            _ => new PanelContainer
            {
                Name = NodeName,
                MouseFilter = Control.MouseFilterEnum.Stop,
                CustomMinimumSize = new Vector2(ExpandedWidth, 0f),
                ZIndex = 105
            },
            Attach,
            new NodeAttachmentOptions
            {
                Name = NodeName,
                DuplicatePolicy = NodeAttachmentDuplicatePolicy.ReuseExistingByName,
                SetupTiming = NodeAttachmentSetupTiming.AfterAdd
            });
    }

    public static void RefreshAll()
    {
        if (_active != null)
        {
            Refresh(_active);
        }
    }

    public static bool TryGetActiveLobbyConfig(out DifficultyRunConfig? config)
    {
        config = null;
        if (_active == null || !GodotObject.IsInstanceValid(_active.Panel) || _active.Parent.Lobby == null)
        {
            return false;
        }

        if (Entry.RunConfig.Lobby.TryGet(_active.Parent.Lobby, out DifficultyRunConfig? stored) && stored != null)
        {
            config = stored;
            return true;
        }

        return false;
    }

    private static void EnforceLobbyAscension10IfAbyss(PanelState state, bool abyssEnabled)
    {
        if (!abyssEnabled || state.Parent.Lobby == null)
        {
            return;
        }

        try
        {
            StartRunLobby lobby = state.Parent.Lobby;
            if (lobby.MaxAscension < AbyssProtocolEngine.LockedAscensionLevel)
            {
                HarmonyLib.AccessTools.Property(typeof(StartRunLobby), "MaxAscension")
                    ?.SetValue(lobby, AbyssProtocolEngine.LockedAscensionLevel);
            }

            if (state.IsHost && lobby.Ascension != AbyssProtocolEngine.LockedAscensionLevel)
            {
                lobby.SyncAscensionChange(AbyssProtocolEngine.LockedAscensionLevel);
            }

            NAscensionPanel? ascPanel = HarmonyLib.Traverse.Create(state.Parent).Field<NAscensionPanel>("_ascensionPanel").Value;
            if (ascPanel != null && GodotObject.IsInstanceValid(ascPanel))
            {
                ascPanel.SetMaxAscension(Math.Max(AbyssProtocolEngine.LockedAscensionLevel, lobby.MaxAscension));
                ascPanel.SetAscensionLevel(AbyssProtocolEngine.LockedAscensionLevel);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not enforce A10 in lobby UI: {ex.Message}");
        }
    }

    private static void Attach(NCharacterSelectScreen parent, PanelContainer panel)
    {
        if (States.TryGetValue(panel, out PanelState? existing))
        {
            _active = existing;
            Refresh(existing);
            return;
        }

        var state = new PanelState(parent, panel);
        States.Add(panel, state);
        _active = state;
        panel.ZIndex = 105;

        panel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        panel.AddChild(margin);

        var rootBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        rootBox.AddThemeConstantOverride("separation", 7);
        margin.AddChild(rootBox);

        // 標題列（徽章 + 標題 + 收合按鈕，可拖曳）
        var header = new HBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        header.AddThemeConstantOverride("separation", 8);
        rootBox.AddChild(header);
        state.Header = header;

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 24f);
        if (emblem != null)
        {
            header.AddChild(emblem);
        }

        var title = new Label
        {
            Text = "危機合約：尖塔行動",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", TacticalTheme.GoldBright);
        header.AddChild(title);

        var collapseButton = new Button
        {
            Text = "收合",
            CustomMinimumSize = new Vector2(56f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(collapseButton, TacticalButtonKind.Ghost, 13);
        header.AddChild(collapseButton);
        state.CollapseButton = collapseButton;

        // 內容區塊
        var body = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        body.AddThemeConstantOverride("separation", 6);
        rootBox.AddChild(body);
        state.Body = body;

        body.AddChild(TacticalTheme.CreateDivider(TacticalTheme.GoldDim));

        // 絕境協議（A10+ 終極試煉模式開關）
        var abyssBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        abyssBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.CrimsonBright));
        body.AddChild(abyssBlock);

        var abyssVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        abyssVBox.AddThemeConstantOverride("separation", 4);
        abyssBlock.AddChild(abyssVBox);

        var abyssBtn = new Button
        {
            Text = "🔥 絕境協議（A10+ 終極試煉）：關閉",
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 32f),
            TooltipText = "啟用絕境協議：\n• 固定鎖定進階 10（A10）並禁用藍色支援合約\n• 強制基礎三維增幅至少 +20%（進第 2 幕 120%／第 3 幕 150%，可再調高）\n• 取消所有一般詞條的雙面刃正收益（保留終極協議補償與藏品）\n• 第 3 幕雙重 Boss 後透過轉盤強制追加 1 個未簽終極協議（可破上限）與第 3 隻隨機第 3 幕 Boss\n• 最終 Boss 戰前全隊回 50% 血 ＋ 額外 1 次藏品三選一；通關總分 ×1.30！"
        };
        TacticalTheme.ApplyButtonStyle(abyssBtn, TacticalButtonKind.Ghost, 13);
        abyssBtn.Pressed += () =>
        {
            if (!state.IsHost) return;
            state.AbyssModeEnabled = !state.AbyssModeEnabled;
            if (state.AbyssModeEnabled)
            {
                state.SelectedSupportIds.Clear();
                EnforceAbyssMinimumInputs(state);
                if (state.ContractIntervalEdit.Text.Trim() == "0")
                {
                    state.ContractIntervalEdit.Text = DifficultyRunConfig.DefaultContractIntervalFloors.ToString(CultureInfo.InvariantCulture);
                }
            }

            UpdateAbyssButtonVisuals(state);
            UpdateSupportButtonVisuals(state);
            Apply(state);
        };
        abyssVBox.AddChild(abyssBtn);
        state.AbyssModeButton = abyssBtn;

        var abyssHint = new Label
        {
            Text = "鎖定 A10｜基礎三維 ≥+20%｜無正收益｜禁支援｜第 3 幕轉盤第 3 隻 Boss",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        abyssHint.AddThemeFontSizeOverride("font_size", 11);
        abyssHint.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        abyssVBox.AddChild(abyssHint);
        state.AbyssModeHintLabel = abyssHint;

        // 可選 DLC 擴充包：探索者的銀凇止境（IS#4 薩米肉鴿）
        var dlcBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        dlcBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(new Color(0.55f, 0.38f, 0.96f, 0.92f)));
        body.AddChild(dlcBlock);

        var dlcVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        dlcVBox.AddThemeConstantOverride("separation", 4);
        dlcBlock.AddChild(dlcVBox);

        var samiDlcBtn = new Button
        {
            Text = "❄️ DLC：探索者的銀凇止境（IS#4）：關閉",
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 30f),
            TooltipText = "啟用《探索者的銀凇止境》可選 DLC 擴充包：\n• 原版坍縮值系統（每 5 層／新幕／戰鬥損血累積抽取 8 組雙階坍縮範式）\n• 地圖節點紫黑【國度】扭曲包覆特效\n• 局內【密文板宣告】系統（14 塊官方原圖密文板，同色觸發柯瓦狄協語降坍縮！）\n• 新增 4 項薩米結局 Boss 終極協議（含低機率【異格蛻變】！）與 8 件薩米專屬遺物藏品"
        };
        TacticalTheme.ApplyButtonStyle(samiDlcBtn, TacticalButtonKind.Ghost, 12);
        samiDlcBtn.Pressed += () =>
        {
            if (!state.IsHost) return;
            state.SamiDlcEnabled = !state.SamiDlcEnabled;
            UpdateSamiDlcButtonVisuals(state);
            Apply(state);
        };
        dlcVBox.AddChild(samiDlcBtn);
        state.SamiDlcButton = samiDlcBtn;

        var samiHint = new Label
        {
            Text = "坍縮範式循環｜地圖國度｜密文板協語｜4 薩米終極協議＋異格蛻變｜8 藏品",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        samiHint.AddThemeFontSizeOverride("font_size", 11);
        samiHint.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        dlcVBox.AddChild(samiHint);
        state.SamiDlcHintLabel = samiHint;

        // 一鍵預設難度檔（標準 / 高危 / 極限，點選後仍可手動微調）
        var presetRow = new HBoxContainer();
        presetRow.AddThemeConstantOverride("separation", 6);
        body.AddChild(presetRow);

        AddPresetButton(presetRow, state, "標準", "標準預設：血 +15% / 攻 +10% / 擋 +10%｜攻上限 180%｜單下上限 100｜間隔 8F\n（絕境模式下三維自動套用最低 +20% 下限）", 15, 10, 10, 180, 100, 8, TacticalButtonKind.Ghost);
        AddPresetButton(presetRow, state, "高危", "高危預設：血 +25% / 攻 +20% / 擋 +20%｜攻上限 220%｜單下上限 125｜間隔 6F", 25, 20, 20, 220, 125, 6, TacticalButtonKind.GoldPrimary);
        AddPresetButton(presetRow, state, "極限", "極限預設：血 +40% / 攻 +30% / 擋 +30%｜攻上限 260%｜單下上限 150｜間隔 5F", 40, 30, 30, 260, 150, 5, TacticalButtonKind.CrimsonPrimary);

        var hintLabel = new Label
        {
            Text = "ACT 1 原版 ｜ ACT 2 起套用增幅 ｜ ACT 3 起每幕額外 +1.5× 增幅",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 12);
        hintLabel.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        body.AddChild(hintLabel);

        state.HpBonusEdit = AddInputRow(body, "敵方血量增幅", "+%", "0", state);
        state.AttackBonusEdit = AddInputRow(body, "敵方攻擊增幅", "+%", "0", state);
        state.BlockBonusEdit = AddInputRow(body, "敵方格擋增幅", "+%", "0", state);
        state.AttackCapPercentEdit = AddInputRow(body, "攻擊倍率上限", "%", "0=不限", state);
        state.AttackSingleHitCapEdit = AddInputRow(body, "單下傷害上限", "點", "0=不限", state);
        state.ContractIntervalEdit = AddInputRow(body, "危機合約間隔", "層", "0=關閉", state);

        // 支援合約（協同戰術 · 0 分正面模式）
        var supportBlock = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        supportBlock.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.SupportBlue));
        body.AddChild(supportBlock);

        var supportVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        supportVBox.AddThemeConstantOverride("separation", 5);
        supportBlock.AddChild(supportVBox);

        var supportHeader = new Label
        {
            Text = "支援合約（協同戰術 · 啟用任一項結算總分歸 0）",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        supportHeader.AddThemeFontSizeOverride("font_size", 12);
        supportHeader.AddThemeColorOverride("font_color", TacticalTheme.SupportBlueBright);
        supportVBox.AddChild(supportHeader);

        var supportFlow = new HFlowContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        supportFlow.AddThemeConstantOverride("h_separation", 5);
        supportFlow.AddThemeConstantOverride("v_separation", 5);
        supportVBox.AddChild(supportFlow);

        foreach (SupportContractDefinition sup in SupportContractCatalog.All)
        {
            var supBtn = new Button
            {
                Text = sup.ShortLabel,
                TooltipText = $"{sup.Name}\n{sup.Description}\n（啟用支援合約時，本局風險積分記為 0）",
                CustomMinimumSize = new Vector2(62f, 28f)
            };
            TacticalTheme.ApplyButtonStyle(supBtn, TacticalButtonKind.Ghost, 12);
            string capturedId = sup.Id;
            supBtn.Pressed += () =>
            {
                if (!state.IsHost) return;
                if (!state.SelectedSupportIds.Add(capturedId))
                {
                    state.SelectedSupportIds.Remove(capturedId);
                }

                UpdateSupportButtonVisuals(state);
                Apply(state);
            };
            state.SupportButtons[sup.Id] = supBtn;
            supportFlow.AddChild(supBtn);
        }

        // 按鈕列
        var buttonRow = new HBoxContainer();
        buttonRow.AddThemeConstantOverride("separation", 6);
        body.AddChild(buttonRow);

        var applyButton = new Button
        {
            Text = "套用配置",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        TacticalTheme.ApplyButtonStyle(applyButton, TacticalButtonKind.GoldPrimary, 14);
        buttonRow.AddChild(applyButton);
        state.ApplyButton = applyButton;

        var codexButton = new Button
        {
            Text = "詞條圖鑑",
            CustomMinimumSize = new Vector2(86f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(codexButton, TacticalButtonKind.CrimsonPrimary, 13);
        codexButton.Pressed += () => ContractCodexOverlay.Open(parent);
        buttonRow.AddChild(codexButton);

        var resetButton = new Button
        {
            Text = "重設",
            CustomMinimumSize = new Vector2(62f, 0f)
        };
        TacticalTheme.ApplyButtonStyle(resetButton, TacticalButtonKind.Ghost, 13);
        buttonRow.AddChild(resetButton);
        state.ResetButton = resetButton;

        // 即時預覽資料塊（左側金色戰術條）
        var previewBox = new PanelContainer
        {
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        previewBox.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(TacticalTheme.Gold));
        body.AddChild(previewBox);

        var previewLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth - 24f, 0f)
        };
        previewLabel.AddThemeFontSizeOverride("font_size", 13);
        previewLabel.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        previewBox.AddChild(previewLabel);
        state.PreviewLabel = previewLabel;

        // 狀態列
        var statusLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(InnerWidth, 0f)
        };
        statusLabel.AddThemeFontSizeOverride("font_size", 12);
        statusLabel.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        body.AddChild(statusLabel);
        state.StatusLabel = statusLabel;

        collapseButton.Pressed += () =>
        {
            body.Visible = !body.Visible;
            collapseButton.Text = body.Visible ? "收合" : "展開";
            RefitPanelSize(state);
        };

        applyButton.Pressed += () => Apply(state);

        resetButton.Pressed += () =>
        {
            string floorStr = state.AbyssModeEnabled ? "20" : "0";
            state.HpBonusEdit.Text = floorStr;
            state.AttackBonusEdit.Text = floorStr;
            state.BlockBonusEdit.Text = floorStr;
            state.AttackCapPercentEdit.Text = "0";
            state.AttackSingleHitCapEdit.Text = "0";
            state.ContractIntervalEdit.Text = DifficultyRunConfig.DefaultContractIntervalFloors.ToString(CultureInfo.InvariantCulture);
            state.SelectedSupportIds.Clear();
            state.AbyssModeEnabled = false;
            UpdateAbyssButtonVisuals(state);
            UpdateSupportButtonVisuals(state);
            Apply(state);
        };

        header.GuiInput += evt => OnHeaderInput(state, evt);

        panel.TreeExiting += () =>
        {
            if (_active == state)
            {
                _active = null;
            }
        };

        panel.VisibilityChanged += () =>
        {
            if (panel.Visible)
            {
                Refresh(state);
                ScheduleEnsureFrontAndPosition(state);
            }
        };

        parent.ChildEnteredTree += child =>
        {
            if (child != panel && child is PanelContainer)
            {
                ScheduleEnsureFrontAndPosition(state);
            }
        };

        ScheduleEnsureFrontAndPosition(state);
        Refresh(state);
    }

    private static void RefitPanelSize(PanelState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel))
        {
            return;
        }

        float targetWidth = state.Body.Visible ? ExpandedWidth : CollapsedWidth;
        state.Panel.CustomMinimumSize = new Vector2(targetWidth, 0f);
        state.Panel.Size = new Vector2(targetWidth, 0f);
        state.Panel.ResetSize();
    }

    private static void ScheduleEnsureFrontAndPosition(PanelState state)
    {
        Callable.From(() => EnsureFrontAndPosition(state)).CallDeferred();

        SceneTree? tree = state.Panel.GetTree();
        if (tree != null)
        {
            SceneTreeTimer timer = tree.CreateTimer(0.15);
            timer.Timeout += () => EnsureFrontAndPosition(state);
        }
    }

    private static LineEdit AddInputRow(
        VBoxContainer body,
        string labelText,
        string unitText,
        string placeholder,
        PanelState state)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        body.AddChild(row);

        var label = new Label
        {
            Text = labelText,
            CustomMinimumSize = new Vector2(126f, 0f)
        };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        row.AddChild(label);

        var edit = new LineEdit
        {
            Text = "0",
            Alignment = HorizontalAlignment.Right,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = placeholder
        };
        TacticalTheme.ApplyLineEditStyle(edit, 14);
        row.AddChild(edit);

        var unit = new Label
        {
            Text = unitText,
            CustomMinimumSize = new Vector2(30f, 0f)
        };
        unit.AddThemeFontSizeOverride("font_size", 13);
        unit.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        row.AddChild(unit);

        edit.TextChanged += _ => UpdatePreviewFromInputs(state);
        edit.TextSubmitted += _ => Apply(state);
        edit.FocusExited += () =>
        {
            if (state.IsHost && TryBuildConfigFromInputs(state, out _, out _))
            {
                Apply(state);
            }
        };

        return edit;
    }

    private static void EnsureFrontAndPosition(PanelState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel) || !GodotObject.IsInstanceValid(state.Parent))
        {
            return;
        }

        state.Panel.MoveToFront();
        RefitPanelSize(state);
        PositionDefault(state);
    }

    private static void PositionDefault(PanelState state)
    {
        if (state.Dragging || state.HasUserMoved)
        {
            return;
        }

        Viewport? viewport = state.Panel.GetViewport();
        if (viewport == null)
        {
            return;
        }

        Vector2 viewportSize = viewport.GetVisibleRect().Size;
        float myWidth = state.Body.Visible ? ExpandedWidth : CollapsedWidth;
        float myHeight = Math.Max(state.Panel.Size.Y, 200f);

        float x = Math.Max(16f, viewportSize.X - myWidth - 24f);
        float y = 84f;

        Rect2 proposed = new Rect2(new Vector2(x, y), new Vector2(myWidth, myHeight));
        foreach (Node sibling in state.Parent.GetChildren())
        {
            if (sibling == state.Panel || sibling is not PanelContainer otherPanel || !otherPanel.Visible)
            {
                continue;
            }

            Vector2 otherSize = otherPanel.Size.X >= 80f ? otherPanel.Size : otherPanel.CustomMinimumSize;
            if (otherSize.X < 80f)
            {
                continue;
            }

            bool isKnownRightPanel = string.Equals(otherPanel.Name, "STS2BalanceAdjusterPanel", StringComparison.Ordinal);
            Rect2 otherRect = new Rect2(otherPanel.Position, otherSize);

            if (proposed.Intersects(otherRect))
            {
                x = Math.Max(16f, otherRect.Position.X - myWidth - 16f);
                proposed = new Rect2(new Vector2(x, y), new Vector2(myWidth, myHeight));
            }
            else if (isKnownRightPanel)
            {
                float reservedRightX = Math.Max(16f, viewportSize.X - otherSize.X - 24f);
                x = Math.Max(16f, reservedRightX - myWidth - 16f);
                proposed = new Rect2(new Vector2(x, y), new Vector2(myWidth, myHeight));
            }
        }

        state.Panel.Position = new Vector2(x, y);
    }

    private static void OnHeaderInput(PanelState state, InputEvent evt)
    {
        if (evt is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            state.Dragging = mouseButton.Pressed;
            state.DragOffset = state.Panel.GetGlobalMousePosition() - state.Panel.GlobalPosition;
            if (state.Dragging)
            {
                state.Panel.MoveToFront();
            }

            state.Header.AcceptEvent();
        }
        else if (evt is InputEventMouseMotion && state.Dragging)
        {
            Viewport? viewport = state.Panel.GetViewport();
            if (viewport == null)
            {
                return;
            }

            Rect2 rect = viewport.GetVisibleRect();
            Vector2 pos = state.Panel.GetGlobalMousePosition() - state.DragOffset;
            pos.X = Math.Clamp(pos.X, rect.Position.X, Math.Max(rect.Position.X, rect.End.X - state.Panel.Size.X));
            pos.Y = Math.Clamp(pos.Y, rect.Position.Y, Math.Max(rect.Position.Y, rect.End.Y - state.Panel.Size.Y));
            state.Panel.GlobalPosition = pos;
            state.HasUserMoved = true;
            state.Header.AcceptEvent();
        }
    }

    private static void Refresh(PanelState state)
    {
        if (!GodotObject.IsInstanceValid(state.Panel) || state.Parent.Lobby == null)
        {
            return;
        }

        StartRunLobby lobby = state.Parent.Lobby;
        bool isHost = lobby.NetService.Type != NetGameType.Client;
        state.IsHost = isHost;

        if (!Entry.RunConfig.Lobby.TryGet(lobby, out DifficultyRunConfig? config) || config == null)
        {
            if (isHost)
            {
                config = Entry.GetDefaults().ToRunConfig();
                Entry.RunConfig.Lobby.Set(lobby, config);
            }
            else
            {
                config = new DifficultyRunConfig();
            }
        }

        config.Normalize();
        SetEditTextIfUnfocused(state.HpBonusEdit, DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp));
        SetEditTextIfUnfocused(state.AttackBonusEdit, DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp));
        SetEditTextIfUnfocused(state.BlockBonusEdit, DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp));
        SetEditTextIfUnfocused(state.AttackCapPercentEdit, DifficultyRunConfig.FormatPercentNumber(config.AttackMaxMultiplierBp));
        SetEditTextIfUnfocused(state.AttackSingleHitCapEdit, config.AttackMaxSingleHitDamage.ToString(CultureInfo.InvariantCulture));
        SetEditTextIfUnfocused(state.ContractIntervalEdit, config.ContractIntervalFloors.ToString(CultureInfo.InvariantCulture));

        state.HpBonusEdit.Editable = isHost;
        state.AttackBonusEdit.Editable = isHost;
        state.BlockBonusEdit.Editable = isHost;
        state.AttackCapPercentEdit.Editable = isHost;
        state.AttackSingleHitCapEdit.Editable = isHost;
        state.ContractIntervalEdit.Editable = isHost;
        state.ApplyButton.Disabled = !isHost;
        state.ResetButton.Disabled = !isHost;

        state.SelectedSupportIds.Clear();
        foreach (string supId in config.EnabledSupportIds)
        {
            state.SelectedSupportIds.Add(supId);
        }

        state.AbyssModeEnabled = config.AbyssModeEnabled;
        UpdateAbyssButtonVisuals(state);
        state.AbyssModeButton.Disabled = !isHost;
        state.SamiDlcEnabled = config.SamiDlcEnabled;
        UpdateSamiDlcButtonVisuals(state);
        state.SamiDlcButton.Disabled = !isHost;
        foreach (Button presetBtn in state.PresetButtons)
        {
            presetBtn.Disabled = !isHost;
        }

        UpdateSupportButtonVisuals(state);
        foreach (Button supBtn in state.SupportButtons.Values)
        {
            supBtn.Disabled = !isHost || config.AbyssModeEnabled;
        }

        EnforceLobbyAscension10IfAbyss(state, config.AbyssModeEnabled);

        RenderPreview(state, config);
        state.StatusLabel.Text = isHost
            ? (config.AbyssModeEnabled
                ? "ABYSS // 絕境協議已啟用（已鎖定 A10，開局自動鎖定）"
                : "SYNC // 已同步至大廳（開局自動鎖定，自動記憶預設）")
            : (config.AbyssModeEnabled
                ? "ABYSS // 房主已啟用絕境協議 A10+（隊友唯讀）"
                : "SYNC // 由房主設定並同步（隊友唯讀）");
        Callable.From(() => RefitPanelSize(state)).CallDeferred();
    }

    private static void Apply(PanelState state)
    {
        if (!state.IsHost || state.Parent.Lobby == null)
        {
            return;
        }

        if (!TryBuildConfigFromInputs(state, out DifficultyRunConfig config, out string error))
        {
            state.StatusLabel.Text = $"ERROR // {error}";
            Callable.From(() => RefitPanelSize(state)).CallDeferred();
            return;
        }

        Entry.RunConfig.Lobby.Set(state.Parent.Lobby, config);
        Entry.SaveDefaults(config);

        state.HpBonusEdit.Text = DifficultyRunConfig.FormatPercentNumber(config.HpBonusBp);
        state.AttackBonusEdit.Text = DifficultyRunConfig.FormatPercentNumber(config.AttackBonusBp);
        state.BlockBonusEdit.Text = DifficultyRunConfig.FormatPercentNumber(config.BlockBonusBp);
        state.AttackCapPercentEdit.Text = DifficultyRunConfig.FormatPercentNumber(config.AttackMaxMultiplierBp);
        state.AttackSingleHitCapEdit.Text = config.AttackMaxSingleHitDamage.ToString(CultureInfo.InvariantCulture);
        state.ContractIntervalEdit.Text = config.ContractIntervalFloors.ToString(CultureInfo.InvariantCulture);

        foreach (Button supBtn in state.SupportButtons.Values)
        {
            supBtn.Disabled = !state.IsHost || config.AbyssModeEnabled;
        }

        EnforceLobbyAscension10IfAbyss(state, config.AbyssModeEnabled);

        RenderPreview(state, config);
        state.StatusLabel.Text = config.AbyssModeEnabled
            ? "ABYSS // 絕境協議 A10+ 已套用（基礎三維最低 +20%）！"
            : "SYNC // 已套用並同步至大廳（開局鎖定）";
        Callable.From(() => RefitPanelSize(state)).CallDeferred();
    }

    private static void AddPresetButton(
        HBoxContainer parentRow,
        PanelState state,
        string label,
        string tooltip,
        int hpPct,
        int atkPct,
        int blkPct,
        int atkCapPct,
        int singleHitCap,
        int intervalFloors,
        TacticalButtonKind kind)
    {
        var btn = new Button
        {
            Text = label,
            TooltipText = tooltip,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 28f)
        };
        TacticalTheme.ApplyButtonStyle(btn, kind, 12);
        btn.Pressed += () =>
        {
            if (!state.IsHost) return;
            int minPct = state.AbyssModeEnabled ? 20 : 0;
            state.HpBonusEdit.Text = Math.Max(minPct, hpPct).ToString(CultureInfo.InvariantCulture);
            state.AttackBonusEdit.Text = Math.Max(minPct, atkPct).ToString(CultureInfo.InvariantCulture);
            state.BlockBonusEdit.Text = Math.Max(minPct, blkPct).ToString(CultureInfo.InvariantCulture);
            state.AttackCapPercentEdit.Text = atkCapPct.ToString(CultureInfo.InvariantCulture);
            state.AttackSingleHitCapEdit.Text = singleHitCap.ToString(CultureInfo.InvariantCulture);
            state.ContractIntervalEdit.Text = intervalFloors.ToString(CultureInfo.InvariantCulture);
            Apply(state);
        };
        state.PresetButtons.Add(btn);
        parentRow.AddChild(btn);
    }

    private static void EnforceAbyssMinimumInputs(PanelState state)
    {
        const int minPct = 20;
        if (!TryParseBonusPercent(state.HpBonusEdit.Text, out int hpBp) || hpBp < DifficultyRunConfig.AbyssMinBonusBp)
        {
            state.HpBonusEdit.Text = minPct.ToString(CultureInfo.InvariantCulture);
        }

        if (!TryParseBonusPercent(state.AttackBonusEdit.Text, out int atkBp) || atkBp < DifficultyRunConfig.AbyssMinBonusBp)
        {
            state.AttackBonusEdit.Text = minPct.ToString(CultureInfo.InvariantCulture);
        }

        if (!TryParseBonusPercent(state.BlockBonusEdit.Text, out int blkBp) || blkBp < DifficultyRunConfig.AbyssMinBonusBp)
        {
            state.BlockBonusEdit.Text = minPct.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static void UpdatePreviewFromInputs(PanelState state)
    {
        if (TryBuildConfigFromInputs(state, out DifficultyRunConfig previewConfig, out string error))
        {
            RenderPreview(state, previewConfig);
        }
        else
        {
            state.PreviewLabel.Text = $"預覽待確認：{error}";
        }

        Callable.From(() => RefitPanelSize(state)).CallDeferred();
    }

    private static bool TryBuildConfigFromInputs(
        PanelState state,
        out DifficultyRunConfig config,
        out string error)
    {
        config = new DifficultyRunConfig();
        error = string.Empty;

        if (!TryParseBonusPercent(state.HpBonusEdit.Text, out int hpBp))
        {
            error = "血量增幅需為 0 ~ 1000";
            return false;
        }

        if (!TryParseBonusPercent(state.AttackBonusEdit.Text, out int atkBp))
        {
            error = "攻擊增幅需為 0 ~ 1000";
            return false;
        }

        if (!TryParseBonusPercent(state.BlockBonusEdit.Text, out int blkBp))
        {
            error = "格擋增幅需為 0 ~ 1000";
            return false;
        }

        if (!TryParseAttackCapPercent(state.AttackCapPercentEdit.Text, out int atkCapBp))
        {
            error = "攻擊倍率上限需為 0 或 100 ~ 10000";
            return false;
        }

        if (!TryParseSingleHitCap(state.AttackSingleHitCapEdit.Text, out int hitCap))
        {
            error = "單下傷害上限需為 0 或正整數";
            return false;
        }

        if (!TryParseContractInterval(state.ContractIntervalEdit.Text, out int intervalFloors))
        {
            error = $"危機合約間隔需為 0 或 1 ~ {DifficultyRunConfig.MaxContractIntervalFloors}";
            return false;
        }

        config.HpBonusBp = hpBp;
        config.AttackBonusBp = atkBp;
        config.BlockBonusBp = blkBp;
        config.AttackMaxMultiplierBp = atkCapBp;
        config.AttackMaxSingleHitDamage = hitCap;
        config.ContractIntervalFloors = intervalFloors;
        config.AbyssModeEnabled = state.AbyssModeEnabled;
        config.EnabledDlcIds = state.SamiDlcEnabled ? [SamiDlcCatalog.SamiDlcId] : [];
        config.EnabledSupportIds = state.AbyssModeEnabled
            ? []
            : SupportContractCatalog.All
                .Where(s => state.SelectedSupportIds.Contains(s.Id))
                .Select(s => s.Id)
                .ToList();
        config.Normalize();
        return true;
    }

    private static void UpdateAbyssButtonVisuals(PanelState state)
    {
        bool on = state.AbyssModeEnabled;
        state.AbyssModeButton.Text = on
            ? "🔥 絕境協議（A10+ 終極試煉）：已啟用 ✓"
            : "🔥 絕境協議（A10+ 終極試煉）：關閉";
        TacticalTheme.ApplyButtonStyle(
            state.AbyssModeButton,
            on ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.Ghost,
            13);
        state.AbyssModeHintLabel.AddThemeColorOverride(
            "font_color",
            on ? TacticalTheme.GoldBright : TacticalTheme.TextMuted);
    }

    private static void UpdateSamiDlcButtonVisuals(PanelState state)
    {
        bool on = state.SamiDlcEnabled;
        state.SamiDlcButton.Text = on
            ? "❄️ DLC：探索者的銀凇止境（IS#4）：已啟用 ✓"
            : "❄️ DLC：探索者的銀凇止境（IS#4）：關閉";
        TacticalTheme.ApplyButtonStyle(
            state.SamiDlcButton,
            on ? TacticalButtonKind.SupportBlue : TacticalButtonKind.Ghost,
            12);
        state.SamiDlcHintLabel.AddThemeColorOverride(
            "font_color",
            on ? new Color(0.75f, 0.85f, 1.0f) : TacticalTheme.TextMuted);
    }

    private static void UpdateSupportButtonVisuals(PanelState state)
    {
        foreach (SupportContractDefinition sup in SupportContractCatalog.All)
        {
            if (state.SupportButtons.TryGetValue(sup.Id, out Button? btn))
            {
                bool active = state.SelectedSupportIds.Contains(sup.Id);
                btn.Text = active ? $"✓ {sup.ShortLabel}" : sup.ShortLabel;
                TacticalTheme.ApplyButtonStyle(
                    btn,
                    active ? TacticalButtonKind.SupportBlue : TacticalButtonKind.Ghost,
                    12);
            }
        }
    }

    private static void RenderPreview(PanelState state, DifficultyRunConfig config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ACT 1 ： 原版 100%");
        for (int actIndex = 1; actIndex <= 3; actIndex++)
        {
            string hp = DifficultyRunConfig.FormatMultiplierPercent(config.GetHpMultiplier(actIndex));
            string atk = DifficultyRunConfig.FormatMultiplierPercent(config.GetAttackMultiplier(actIndex));
            if (config.IsAttackMultiplierCapped(actIndex))
            {
                atk += "[MAX]";
            }

            string blk = DifficultyRunConfig.FormatMultiplierPercent(config.GetBlockMultiplier(actIndex));
            sb.AppendLine($"ACT {actIndex + 1} ： 血 {hp} ｜ 攻 {atk} ｜ 擋 {blk}");
        }

        if (config.AttackMaxSingleHitDamage > 0)
        {
            sb.AppendLine($"單下攻擊封頂 ： {config.AttackMaxSingleHitDamage} 點");
        }

        sb.Append(config.ContractIntervalFloors > 0
            ? $"危機合約 ： 每 {config.ContractIntervalFloors} 層觸發 3 選 1"
            : "危機合約 ： 已關閉");

        if (config.AbyssModeEnabled)
        {
            sb.Append("\n🔥 絕境協議 A10+：無詞條正收益・禁支援・關底 3 連 Boss・總分 ×1.30");
        }
        else if (config.HasAnySupportContract)
        {
            string supNames = string.Join("・", config.EnabledSupportIds
                .Select(id => SupportContractCatalog.TryGet(id, out SupportContractDefinition def) ? def.ShortLabel : id));
            sb.Append($"\n支援模式（0分）：{supNames}");
        }

        if (config.SamiDlcEnabled)
        {
            sb.Append("\n❄️ DLC 已載入：探索者的銀凇止境（坍縮範式・地圖國度・密文板・異格蛻變）");
        }

        state.PreviewLabel.Text = sb.ToString();
    }

    private static void SetEditTextIfUnfocused(LineEdit edit, string value)
    {
        if (!edit.HasFocus())
        {
            edit.Text = value;
        }
    }

    private static bool TryParseBonusPercent(string raw, out int bp)
    {
        bp = 0;
        string cleaned = raw.Replace("%", string.Empty).Replace("+", string.Empty).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            bp = 0;
            return true;
        }

        if (!decimal.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) ||
            value < 0m || value > 1000m)
        {
            return false;
        }

        bp = DifficultyRunConfig.PercentToBp(value);
        return true;
    }

    private static bool TryParseAttackCapPercent(string raw, out int bp)
    {
        bp = 0;
        string cleaned = raw.Replace("%", string.Empty).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            bp = 0;
            return true;
        }

        if (!decimal.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value))
        {
            return false;
        }

        if (value == 0m)
        {
            bp = 0;
            return true;
        }

        if (value < 100m || value > 10000m)
        {
            return false;
        }

        bp = DifficultyRunConfig.PercentToBp(value);
        return true;
    }

    private static bool TryParseSingleHitCap(string raw, out int damage)
    {
        damage = 0;
        string cleaned = raw.Replace("點", string.Empty).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            damage = 0;
            return true;
        }

        if (!int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
            value < 0 || value > DifficultyRunConfig.MaxSingleHitDamageCap)
        {
            return false;
        }

        damage = value;
        return true;
    }

    private static bool TryParseContractInterval(string raw, out int floors)
    {
        floors = 0;
        string cleaned = raw.Replace("層", string.Empty).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            floors = 0;
            return true;
        }

        if (!int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
            value < 0 || value > DifficultyRunConfig.MaxContractIntervalFloors)
        {
            return false;
        }

        floors = value;
        return true;
    }
}
