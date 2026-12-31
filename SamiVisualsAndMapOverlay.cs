using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 探索者的銀凇止境 DLC 視覺特效引擎：
/// 1. 地圖節點【國度】紫黑扭曲漩渦 Godot Shader（直接包裹指定 NMapPoint）。
/// 2. 坍縮升級／深化／消退時的全螢幕紫黑視界波紋＋方舟官方範式貼圖切入動畫。
/// 3. 詞條三選一【異格蛻變】卡片紫紅故障閃裂揭示動畫。
/// </summary>
public static class SamiVisualsAndMapOverlay
{
    private const string DominionAuraNodeName = "SamiDominionNodeAura";
    private const string FoldartalBadgeNodeName = "SamiDeclaredNodeBadge";
    private const string MapTargetBtnNodeName = "SamiFoldartalTargetBtn";
    private const string MapTargetBannerNodeName = "SamiFoldartalTargetBanner";
    private const string CollapseBannerNodeName = "SamiCollapseTransitionBanner";

    private static Shader? _dominionNodeShader;
    private static Shader? _dominionVortexSpinShader;
    private static Shader? _collapseRippleShader;

    private static Shader GetDominionVortexSpinShader()
    {
        if (_dominionVortexSpinShader != null) return _dominionVortexSpinShader;
        _dominionVortexSpinShader = new Shader
        {
            Code = """
shader_type canvas_item;
render_mode blend_add;

void fragment() {
    vec2 p = UV - vec2(0.5);
    float ang = TIME * 0.55;
    float s = sin(ang);
    float c = cos(ang);
    vec2 rot = vec2(p.x * c - p.y * s, p.x * s + p.y * c) + vec2(0.5);
    vec4 tex = texture(TEXTURE, rot);
    float pulse = 0.85 + 0.20 * sin(TIME * 2.8);
    COLOR = vec4(tex.rgb * pulse, tex.a * 0.96);
}
"""
        };
        return _dominionVortexSpinShader;
    }

    private static Shader GetDominionNodeShader()
    {
        if (_dominionNodeShader != null) return _dominionNodeShader;
        _dominionNodeShader = new Shader
        {
            Code = """
shader_type canvas_item;

void fragment() {
    vec2 uv = UV - vec2(0.5);
    float r = length(uv) * 2.0;
    float angle = atan(uv.y, uv.x);
    float swirl = sin(angle * 4.0 - TIME * 2.6 + r * 5.0) * 0.08;
    float wobble = cos(angle * 3.0 + TIME * 1.9 - r * 4.0) * 0.05;
    float dist = r + swirl + wobble;

    // 外圍紫黑國度扭曲光環＋脈動核心霧氣
    float ring = smoothstep(0.95, 0.72, dist) * smoothstep(0.32, 0.62, dist);
    float innerMist = smoothstep(0.82, 0.15, dist) * (0.28 + 0.14 * sin(TIME * 3.2 + r * 6.0));
    float edgeGlow = smoothstep(0.90, 0.76, dist) * smoothstep(0.62, 0.76, dist);

    vec3 darkVoid = vec3(0.11, 0.03, 0.22);
    vec3 neonViolet = vec3(0.66, 0.28, 1.00);
    vec3 iceCyan = vec3(0.45, 0.84, 1.00);

    vec3 col = mix(darkVoid, neonViolet, ring * 0.85 + innerMist);
    col = mix(col, iceCyan, edgeGlow * (0.4 + 0.3 * sin(TIME * 4.0 + angle * 2.0)));

    float alpha = clamp(ring * 0.82 + innerMist * 0.55 + edgeGlow * 0.65, 0.0, 0.88);
    if (r > 0.98) alpha = 0.0;
    COLOR = vec4(col, alpha);
}
"""
        };
        return _dominionNodeShader;
    }

    private static Shader GetCollapseRippleShader()
    {
        if (_collapseRippleShader != null) return _collapseRippleShader;
        _collapseRippleShader = new Shader
        {
            Code = """
shader_type canvas_item;
uniform float intensity : hint_range(0.0, 1.0) = 0.85;
uniform vec3 tint_color = vec3(0.58, 0.22, 0.96);

void fragment() {
    vec2 uv = UV - vec2(0.5);
    float r = length(uv);
    float wave = sin(r * 28.0 - TIME * 7.5) * 0.5 + 0.5;
    float vignette = smoothstep(0.22, 0.78, r);
    float scan = sin(UV.y * 160.0 + TIME * 18.0) * 0.06;
    float alpha = clamp((vignette * 0.65 + wave * vignette * 0.22 + scan) * intensity, 0.0, 0.78);
    vec3 col = mix(vec3(0.04, 0.01, 0.09), tint_color, wave * 0.55 + vignette * 0.35);
    COLOR = vec4(col, alpha);
}
"""
        };
        return _collapseRippleShader;
    }

    public static void RefreshMapDominionVisuals()
    {
        Callable.From(RefreshMapDominionVisualsImmediate).CallDeferred();
    }

    private static void RefreshMapDominionVisualsImmediate()
    {
        try
        {
            NMapScreen? mapScreen = NMapScreen.Instance;
            if (mapScreen == null || !GodotObject.IsInstanceValid(mapScreen)) return;

            RunState? runState = RunManager.Instance?.DebugOnlyGetState();
            if (runState == null) return;

            bool samiEnabled = Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
                               contracts != null &&
                               contracts.Sami.Enabled;

            var dict = Traverse.Create(mapScreen).Field("_mapPointDictionary").GetValue() as System.Collections.IDictionary;
            if (dict == null) return;

            Shader shader = GetDominionNodeShader();
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                if (entry.Value is not NMapPoint pointNode || !GodotObject.IsInstanceValid(pointNode))
                {
                    continue;
                }

                MapCoord coord = pointNode.Point.coord;
                bool isDominion = samiEnabled && contracts!.Sami.IsDominionCoord(coord.col, coord.row);
                Node? existing = pointNode.GetNodeOrNull(DominionAuraNodeName);

                if (!isDominion)
                {
                    if (existing != null && GodotObject.IsInstanceValid(existing))
                    {
                        existing.QueueFree();
                    }
                }
                else if (existing == null || !GodotObject.IsInstanceValid(existing))
                {
                    var mat = new ShaderMaterial { Shader = shader };
                    var aura = new ColorRect
                    {
                        Name = DominionAuraNodeName,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                        CustomMinimumSize = new Vector2(108f, 108f),
                        Size = new Vector2(108f, 108f),
                        Material = mat,
                        ZIndex = -1
                    };
                    // 以節點中心為基準套上國度光環＋Nano Banana 旋轉薩米符文漩渦
                    Vector2 nodeSize = pointNode.Size.LengthSquared() > 1f ? pointNode.Size : new Vector2(56f, 56f);
                    aura.Position = (nodeSize - aura.Size) * 0.5f;

                    Texture2D? vortexTex = TacticalAssetLoader.LoadTexture("sami/vfx_dominion_vortex.png");
                    if (vortexTex != null)
                    {
                        var spinMat = new ShaderMaterial { Shader = GetDominionVortexSpinShader() };
                        var vortexRect = new TextureRect
                        {
                            Texture = vortexTex,
                            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                            Material = spinMat,
                            MouseFilter = Control.MouseFilterEnum.Ignore
                        };
                        vortexRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                        aura.AddChild(vortexRect);
                    }

                    var tag = new Label
                    {
                        Text = "國度",
                        HorizontalAlignment = HorizontalAlignment.Center,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                        Position = new Vector2(0f, -15f),
                        Size = new Vector2(108f, 18f)
                    };
                    tag.AddThemeFontSizeOverride("font_size", 11);
                    tag.AddThemeColorOverride("font_color", new Color(0.88f, 0.72f, 1.0f));
                    tag.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.01f, 0.12f));
                    tag.AddThemeConstantOverride("outline_size", 3);
                    aura.AddChild(tag);

                    pointNode.AddChild(aura);
                    pointNode.MoveChild(aura, 0);
                }

                // 同步顯示已於地圖路徑上烙印的密文板符文與官方圖示（不限國度節點，所有節點皆正確顯示！）
                string coordKey = $"{coord.col},{coord.row}";
                bool hasStamp = samiEnabled &&
                                contracts!.Sami.DeclaredMapNodes.TryGetValue(coordKey, out List<string>? stampList) &&
                                stampList is { Count: > 0 };
                Node? existingStamp = pointNode.GetNodeOrNull(FoldartalBadgeNodeName);

                if (!hasStamp)
                {
                    if (existingStamp != null && GodotObject.IsInstanceValid(existingStamp))
                    {
                        existingStamp.QueueFree();
                    }
                }
                else
                {
                    List<string> stamps = contracts!.Sami.DeclaredMapNodes[coordKey];
                    string signature = string.Join("|", stamps);
                    if (existingStamp != null && GodotObject.IsInstanceValid(existingStamp) &&
                        existingStamp.HasMeta("stamp_sig") &&
                        existingStamp.GetMeta("stamp_sig").AsString() == signature)
                    {
                        continue;
                    }

                    if (existingStamp != null && GodotObject.IsInstanceValid(existingStamp))
                    {
                        existingStamp.QueueFree();
                    }

                    string firstRaw = stamps[0];
                    bool isSyn = firstRaw.Contains("_syn", StringComparison.Ordinal);
                    string baseEffectId = firstRaw.Replace("_syn", "").Replace("_boost", "");
                    SamiDlcCatalog.TryGetFoldartal(baseEffectId, out SamiFoldartalDefinition? effDef);

                    var badge = new PanelContainer
                    {
                        Name = FoldartalBadgeNodeName,
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                        CustomMinimumSize = new Vector2(44f, 40f),
                        Position = new Vector2(28f, -22f),
                        ZIndex = 14
                    };
                    badge.SetMeta("stamp_sig", signature);
                    badge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                    {
                        BgColor = isSyn ? new Color(0.18f, 0.13f, 0.03f, 0.94f) : new Color(0.05f, 0.11f, 0.18f, 0.94f),
                        BorderColor = isSyn ? TacticalTheme.GoldBright : new Color(0.45f, 0.85f, 1.0f),
                        BorderWidthLeft = 2,
                        BorderWidthTop = 2,
                        BorderWidthRight = 2,
                        BorderWidthBottom = 2,
                        CornerRadiusTopLeft = 4,
                        CornerRadiusTopRight = 4,
                        CornerRadiusBottomLeft = 4,
                        CornerRadiusBottomRight = 4,
                        ContentMarginLeft = 4,
                        ContentMarginTop = 3,
                        ContentMarginRight = 6,
                        ContentMarginBottom = 3
                    });

                    var hbox = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                    hbox.AddThemeConstantOverride("separation", 4);
                    if (effDef != null)
                    {
                        var iconStack = new Control
                        {
                            CustomMinimumSize = new Vector2(30f, 30f),
                            MouseFilter = Control.MouseFilterEnum.Ignore
                        };
                        TextureRect? bgIcon = TacticalTheme.CreateTextureIcon(effDef.BgFile, 30f);
                        if (bgIcon != null)
                        {
                            bgIcon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                            bgIcon.Modulate = new Color(1f, 1f, 1f, 0.55f);
                            iconStack.AddChild(bgIcon);
                        }
                        TextureRect? fIcon = TacticalTheme.CreateTextureIcon(effDef.IconFile, 28f);
                        if (fIcon != null)
                        {
                            fIcon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                            iconStack.AddChild(fIcon);
                        }
                        hbox.AddChild(iconStack);
                    }
                    var fLbl = new Label
                    {
                        Text = stamps.Count > 1
                            ? $"{(isSyn ? "★" : "")}{effDef?.Name ?? "密文"}×{stamps.Count}"
                            : $"{(isSyn ? "★" : "")}{effDef?.Name ?? "密文"}",
                        MouseFilter = Control.MouseFilterEnum.Ignore
                    };
                    fLbl.AddThemeFontSizeOverride("font_size", 11);
                    fLbl.AddThemeColorOverride("font_color", isSyn ? TacticalTheme.GoldBright : new Color(0.80f, 0.96f, 1.0f));
                    hbox.AddChild(fLbl);
                    badge.AddChild(hbox);
                    pointNode.AddChild(badge);
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] RefreshMapDominionVisuals failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 開啟地圖路徑密文板宣告點選模式：點亮所有符合布局資格的前方節點，玩家點擊即可直接烙印！
    /// </summary>
    public static void BeginMapTargetingMode(RunState runState, string layoutId, string effectId, Action<SamiFoldartalDeclareResult>? onDeclared = null)
    {
        Callable.From(() => BeginMapTargetingModeImmediate(runState, layoutId, effectId, onDeclared)).CallDeferred();
    }

    public static void CancelMapTargetingMode()
    {
        try
        {
            NMapScreen? mapScreen = NMapScreen.Instance;
            if (mapScreen == null || !GodotObject.IsInstanceValid(mapScreen)) return;

            Node? banner = mapScreen.GetNodeOrNull(MapTargetBannerNodeName);
            if (banner != null && GodotObject.IsInstanceValid(banner)) banner.QueueFree();

            var dict = Traverse.Create(mapScreen).Field("_mapPointDictionary").GetValue() as System.Collections.IDictionary;
            if (dict == null) return;
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                if (entry.Value is NMapPoint pt && GodotObject.IsInstanceValid(pt))
                {
                    Node? btn = pt.GetNodeOrNull(MapTargetBtnNodeName);
                    if (btn != null && GodotObject.IsInstanceValid(btn)) btn.QueueFree();
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ClearMapTargetingModeUi failed: {ex.Message}");
        }
    }

    private static void BeginMapTargetingModeImmediate(
        RunState runState,
        string layoutId,
        string effectId,
        Action<SamiFoldartalDeclareResult>? onDeclared)
    {
        try
        {
            NMapScreen? mapScreen = NMapScreen.Instance;
            if (mapScreen == null || !GodotObject.IsInstanceValid(mapScreen)) return;

            CancelMapTargetingMode();
            if (!mapScreen.IsOpen)
            {
                mapScreen.Open(false);
            }

            SamiDlcCatalog.TryGetFoldartal(layoutId, out SamiFoldartalDefinition? lDef);
            SamiDlcCatalog.TryGetFoldartal(effectId, out SamiFoldartalDefinition? eDef);
            bool syn = lDef != null && eDef != null && (lDef.Color == FoldartalColor.Wild || lDef.Color == eDef.Color);

            // 頂部懸浮提示列
            var bannerPanel = new PanelContainer
            {
                Name = MapTargetBannerNodeName,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ZIndex = 240
            };
            bannerPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));
            bannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
            bannerPanel.OffsetTop = 76f;
            bannerPanel.OffsetLeft = -340f;
            bannerPanel.OffsetRight = 340f;

            var bMargin = new MarginContainer();
            bMargin.AddThemeConstantOverride("margin_left", 16);
            bMargin.AddThemeConstantOverride("margin_top", 10);
            bMargin.AddThemeConstantOverride("margin_right", 16);
            bMargin.AddThemeConstantOverride("margin_bottom", 10);
            bannerPanel.AddChild(bMargin);

            var bRow = new HBoxContainer();
            bRow.AddThemeConstantOverride("separation", 12);
            bMargin.AddChild(bRow);

            var bLbl = new Label
            {
                Text = $"🗺️ 密文路徑宣告：【{lDef?.Name} · {eDef?.Name}】{(syn ? " ★柯瓦狄協語！" : "")} — 請點擊下方發亮的地圖節點進行烙印",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            bLbl.AddThemeFontSizeOverride("font_size", 14);
            bLbl.AddThemeColorOverride("font_color", syn ? TacticalTheme.GoldBright : new Color(0.76f, 0.94f, 1.0f));
            bRow.AddChild(bLbl);

            var cancelBtn = new Button { Text = "取消宣告", CustomMinimumSize = new Vector2(88f, 30f) };
            TacticalTheme.ApplyButtonStyle(cancelBtn, TacticalButtonKind.CrimsonPrimary, 12);
            cancelBtn.Pressed += CancelMapTargetingMode;
            bRow.AddChild(cancelBtn);

            mapScreen.AddChild(bannerPanel);

            int currentRow = runState.CurrentMapCoord?.row ?? -1;
            var dict = Traverse.Create(mapScreen).Field("_mapPointDictionary").GetValue() as System.Collections.IDictionary;
            if (dict == null) return;

            int eligibleCount = 0;
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                if (entry.Value is not NMapPoint pointNode || !GodotObject.IsInstanceValid(pointNode)) continue;
                MapPoint mp = pointNode.Point;
                if (mp.coord.row <= currentRow) continue;
                if (!SamiCollapseEngine.IsLayoutTargetEligible(layoutId, mp)) continue;

                eligibleCount++;
                MapCoord targetCoord = mp.coord;
                Vector2 nodeSize = pointNode.Size.LengthSquared() > 1f ? pointNode.Size : new Vector2(58f, 58f);

                var pickBtn = new Button
                {
                    Name = MapTargetBtnNodeName,
                    Text = syn ? "★" : "✦",
                    TooltipText = $"點擊於此節點烙印【{lDef?.Name} · {eDef?.Name}】\n{eDef?.Description}" + (syn ? $"\n★ 協語：{eDef?.SynergyDescription}" : ""),
                    CustomMinimumSize = new Vector2(68f, 68f),
                    Size = new Vector2(68f, 68f),
                    Position = (nodeSize - new Vector2(68f, 68f)) * 0.5f,
                    ZIndex = 30,
                    MouseFilter = Control.MouseFilterEnum.Stop
                };
                var style = new StyleBoxFlat
                {
                    BgColor = syn ? new Color(0.95f, 0.78f, 0.25f, 0.26f) : new Color(0.36f, 0.78f, 1.0f, 0.26f),
                    BorderColor = syn ? TacticalTheme.GoldBright : new Color(0.55f, 0.90f, 1.0f),
                    BorderWidthLeft = 3,
                    BorderWidthTop = 3,
                    BorderWidthRight = 3,
                    BorderWidthBottom = 3,
                    CornerRadiusTopLeft = 34,
                    CornerRadiusTopRight = 34,
                    CornerRadiusBottomLeft = 34,
                    CornerRadiusBottomRight = 34
                };
                pickBtn.AddThemeStyleboxOverride("normal", style);
                pickBtn.AddThemeStyleboxOverride("hover", new StyleBoxFlat
                {
                    BgColor = syn ? new Color(1.0f, 0.85f, 0.35f, 0.48f) : new Color(0.52f, 0.88f, 1.0f, 0.48f),
                    BorderColor = Colors.White,
                    BorderWidthLeft = 3,
                    BorderWidthTop = 3,
                    BorderWidthRight = 3,
                    BorderWidthBottom = 3,
                    CornerRadiusTopLeft = 34,
                    CornerRadiusTopRight = 34,
                    CornerRadiusBottomLeft = 34,
                    CornerRadiusBottomRight = 34
                });
                pickBtn.AddThemeFontSizeOverride("font_size", 18);
                pickBtn.AddThemeColorOverride("font_color", syn ? TacticalTheme.GoldBright : Colors.White);

                pickBtn.Pressed += () =>
                {
                    SamiFoldartalDeclareResult? res = null;
                    Entry.ContractState.Modify(runState, st =>
                    {
                        int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "map_foldartal", targetCoord.col, targetCoord.row, st.Sami.OwnedFoldartals.Count);
                        res = SamiCollapseEngine.DeclareFoldartalOnMap(st.Sami, runState.Map, layoutId, effectId, targetCoord, currentRow, seed);
                    });

                    CancelMapTargetingMode();
                    if (res is { Success: true })
                    {
                        ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
                        RefreshMapDominionVisuals();
                        DifficultyHudPanel.RefreshActive();
                        SamiHudWidget.RefreshActive();
                        onDeclared?.Invoke(res);
                    }
                };

                pointNode.AddChild(pickBtn);
            }

            if (eligibleCount == 0)
            {
                bLbl.Text = $"⚠️ 本幕前方已無符合【{lDef?.Name}】類型的未走節點，請取消後改用「立即宣告」！";
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] BeginMapTargetingModeImmediate failed: {ex.Message}");
            CancelMapTargetingMode();
        }
    }

    /// <summary>
    /// 播放方舟薩米風格全螢幕坍縮波紋扭曲＋官方坍縮範式原圖切入演出（不阻塞玩家操作）。
    /// </summary>
    public static void PlayCollapseTransitionAnimation(SamiCollapseTransition transition)
    {
        if (transition.ChangedParadigmId == null && transition.NewLevel == transition.OldLevel)
        {
            return;
        }

        Callable.From(() => ShowCollapseBannerImmediate(transition)).CallDeferred();
    }

    private static void ShowCollapseBannerImmediate(SamiCollapseTransition tr)
    {
        try
        {
            Node? host = NRun.Instance as Node ?? NGame.Instance as Node;
            if (host == null || !GodotObject.IsInstanceValid(host)) return;

            Node? prev = host.GetNodeOrNull(CollapseBannerNodeName);
            if (prev != null && GodotObject.IsInstanceValid(prev))
            {
                prev.QueueFree();
            }

            bool isPurified = tr.NewLevel < tr.OldLevel || tr.WasRemoved;
            Color accent = isPurified ? new Color(0.45f, 0.88f, 1.0f) : new Color(0.76f, 0.34f, 1.0f);

            var root = new Control
            {
                Name = CollapseBannerNodeName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 280
            };
            root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            host.AddChild(root);

            // 全螢幕紫黑／冰藍坍縮波紋 Shader
            var rippleMat = new ShaderMaterial { Shader = GetCollapseRippleShader() };
            rippleMat.SetShaderParameter("intensity", 0.90f);
            rippleMat.SetShaderParameter("tint_color", isPurified ? new Vector3(0.28f, 0.78f, 0.98f) : new Vector3(0.62f, 0.22f, 0.98f));
            var rippleRect = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = rippleMat
            };
            rippleRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(rippleRect);

            // 中央官方範式切入卡片
            var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(center);

            var card = new PanelContainer
            {
                CustomMinimumSize = new Vector2(620f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: !isPurified));
            center.AddChild(card);

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 22);
            margin.AddThemeConstantOverride("margin_top", 16);
            margin.AddThemeConstantOverride("margin_right", 22);
            margin.AddThemeConstantOverride("margin_bottom", 16);
            card.AddChild(margin);

            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 16);
            margin.AddChild(row);

            string titleText;
            string subtitleText;
            string descText;
            string iconPath = SamiDlcCatalog.GetSightEmblemFile(tr.NewLevel);

            if (tr.ChangedParadigmId != null && SamiDlcCatalog.TryGetParadigm(tr.ChangedParadigmId, out SamiParadigmDefinition pDef))
            {
                iconPath = pDef.ChaosIconFile;
                if (tr.WasRemoved)
                {
                    titleText = $"✦ 坍縮範式消退：{pDef.Level1Name}";
                    subtitleText = $"COLLAPSE Lv.{tr.OldLevel} → Lv.{tr.NewLevel}（坍縮值 {tr.NewCollapseValue}/{SamiDlcCatalog.MaxCollapseValue}）";
                    descText = "透過密文板宣告淨化了北地坍縮影響，相關負面範式已解除！";
                }
                else if (tr.WasDeepened)
                {
                    titleText = $"❄️ 坍縮範式深化：{pDef.Level2Name}（II 階）";
                    subtitleText = $"COLLAPSE Lv.{tr.OldLevel} → Lv.{tr.NewLevel}（坍縮值 {tr.NewCollapseValue}/{SamiDlcCatalog.MaxCollapseValue}）";
                    descText = pDef.Level2Description;
                }
                else
                {
                    titleText = tr.NewLevel < tr.OldLevel
                        ? $"✦ 範式弱化：{pDef.Level1Name}（I 階）"
                        : $"❄️ 遭遇坍縮範式：{pDef.Level1Name}（I 階）";
                    subtitleText = $"COLLAPSE Lv.{tr.OldLevel} → Lv.{tr.NewLevel}（坍縮值 {tr.NewCollapseValue}/{SamiDlcCatalog.MaxCollapseValue}）";
                    descText = pDef.Level1Description;
                }
            }
            else
            {
                titleText = isPurified ? "✦ 坍縮值下降" : "❄️ 坍縮等級上升";
                subtitleText = $"COLLAPSE Lv.{tr.OldLevel} → Lv.{tr.NewLevel}（坍縮值 {tr.NewCollapseValue}/{SamiDlcCatalog.MaxCollapseValue}）";
                descText = "悲哀的眼窺視厄運，扭曲的未來正吞噬輝光。";
            }

            TextureRect? icon = TacticalTheme.CreateTextureIcon(iconPath, 88f);
            if (icon != null)
            {
                row.AddChild(icon);
            }

            var textCol = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            textCol.AddThemeConstantOverride("separation", 5);
            row.AddChild(textCol);

            var subLbl = new Label { Text = subtitleText, MouseFilter = Control.MouseFilterEnum.Ignore };
            subLbl.AddThemeFontSizeOverride("font_size", 12);
            subLbl.AddThemeColorOverride("font_color", accent);
            textCol.AddChild(subLbl);

            var titleLbl = new Label { Text = titleText, MouseFilter = Control.MouseFilterEnum.Ignore };
            titleLbl.AddThemeFontSizeOverride("font_size", 21);
            titleLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
            textCol.AddChild(titleLbl);

            var descLbl = new Label
            {
                Text = descText,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(460f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            descLbl.AddThemeFontSizeOverride("font_size", 13);
            descLbl.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
            textCol.AddChild(descLbl);

            // 動態切入 ＋ 2.8 秒停留 ＋ 平滑淡出銷毀
            root.Modulate = new Color(1f, 1f, 1f, 0f);
            card.Scale = new Vector2(0.88f, 0.88f);
            Tween tw = root.CreateTween();
            tw.SetParallel(true);
            tw.TweenProperty(root, "modulate:a", 1f, 0.24f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(card, "scale", Vector2.One, 0.28f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.Chain().TweenInterval(2.7f);
            tw.TweenProperty(root, "modulate:a", 0f, 0.45f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tw.TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(root)) root.QueueFree();
            }));
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ShowCollapseBannerImmediate failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 詞條三選一【異格蛻變】紫紅 Glitch 閃裂揭示動畫。
    /// </summary>
    public static void PlayAlterCardGlitchReveal(Control card)
    {
        try
        {
            if (card == null || !GodotObject.IsInstanceValid(card)) return;
            Tween tw = card.CreateTween();
            tw.TweenInterval(0.28f);
            tw.TweenProperty(card, "modulate", new Color(1.55f, 0.45f, 1.85f, 1f), 0.06f);
            tw.TweenProperty(card, "scale", new Vector2(1.06f, 0.94f), 0.05f);
            tw.TweenProperty(card, "modulate", new Color(0.55f, 1.35f, 1.75f, 1f), 0.05f);
            tw.TweenProperty(card, "scale", new Vector2(0.96f, 1.04f), 0.05f);
            tw.TweenProperty(card, "modulate", new Color(1.45f, 0.35f, 1.65f, 1f), 0.06f);
            tw.TweenProperty(card, "scale", Vector2.One, 0.14f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(card, "modulate", Colors.White, 0.18f);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] PlayAlterCardGlitchReveal failed: {ex.Message}");
        }
    }
}

[HarmonyPatch(typeof(NMapScreen))]
internal static class SamiMapDominionVisualPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NMapScreen.SetMap))]
    private static void PostSetMap() => SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NMapScreen.RefreshAllPointVisuals))]
    private static void PostRefreshPoints() => SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NMapScreen.Open))]
    private static void PostOpen() => SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
}
