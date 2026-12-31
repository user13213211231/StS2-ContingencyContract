using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 集成戰略「收藏品三選一」彈窗（致敬《明日方舟》肉鴿模式）。
/// 每累計 3 點危機等級觸發一次；多人模式下每位玩家各自獨立三選一，選完即時透過 Sidecar 同步全隊。
/// </summary>
public static class CollectibleSelectionOverlay
{
    private const string OverlayNodeName = "ActDifficultyCollectibleOverlay";
    private static Control? _activeOverlay;

    public static bool IsOpen => _activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay);

    public static void CloseActive()
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }

        _activeOverlay = null;
    }

    public static ulong ResolveLocalPlayerNetId(RunState runState)
    {
        Player? me = LocalContext.GetMe(runState);
        if (me != null)
        {
            return me.NetId;
        }

        if (LocalContext.NetId.HasValue)
        {
            return LocalContext.NetId.Value;
        }

        return runState.Players.Count > 0 ? runState.Players[0].NetId : 0;
    }

    public static void CheckAndOpenForLocalPlayer(RunState runState)
    {
        if (IsOpen)
        {
            return;
        }

        // 多人戰鬥進行中延後至戰後結算畫面才彈出藏品三選一，避免非同步 RelicCmd.Obtain 與出牌 Checksum 競態掉線
        if (ContractMultiplayerSync.IsInMultiplayerCombat(runState))
        {
            return;
        }

        ulong localNetId = ResolveLocalPlayerNetId(runState);
        if (localNetId == 0 && runState.Players.Count == 0)
        {
            return;
        }

        ContractRunState state = Entry.GetOrCreateContractState(runState);
        state.Normalize();

        int pending = state.GetPendingCollectiblePicks(localNetId);
        if (pending <= 0)
        {
            return;
        }

        IReadOnlyList<string> owned = state.GetPlayerCollectibleIds(localNetId);
        int pickIndex = state.PlayerCollectibleClaimedCount.TryGetValue(ContractRunState.PlayerKey(localNetId), out int c)
            ? c
            : owned.Count;

        int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "collectible_offer", localNetId, pickIndex);
        var rng = new Random(seed);
        List<string> offerIds = CollectibleCatalog.RollOffers(owned, rng, 3, state.Sami.Enabled);
        if (offerIds.Count == 0)
        {
            return;
        }

        Callable.From(() => ShowOverlay(runState, localNetId, pickIndex, pending, offerIds))
            .CallDeferred();
    }

    private static void ShowOverlay(
        RunState runState,
        ulong localNetId,
        int pickIndex,
        int pendingCount,
        List<string> offerIds)
    {
        NRun? runNode = NRun.Instance;
        if (runNode == null || !GodotObject.IsInstanceValid(runNode))
        {
            return;
        }

        CloseActive();

        ContractRunState state = Entry.GetOrCreateContractState(runState);
        CollectibleAggregate currentAgg = state.GetPlayerCollectibles(localNetId);

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.012f, 0.016f, 0.026f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 205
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
        dialogPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateMainPanelStyle(crimsonTopBar: false));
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

        // 標題區
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(headerRow);

        var titleCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        titleCol.AddThemeConstantOverride("separation", 4);
        headerRow.AddChild(titleCol);

        var subTag = new Label
        {
            Text = $"INTEGRATED STRATEGIES // 危機等級累計滿 {CollectibleCatalog.RiskPerCollectible} 點補給"
        };
        subTag.AddThemeFontSizeOverride("font_size", 12);
        subTag.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        titleCol.AddChild(subTag);

        var titleLbl = new Label
        {
            Text = pendingCount > 1
                ? $"集成戰略補給：收藏品三選一（尚餘 {pendingCount} 次領取）"
                : "集成戰略補給：收藏品三選一"
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 22);
        titleLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        titleCol.AddChild(titleLbl);

        string kingHint = currentAgg.KingPieceCount >= 3
            ? $"👑【王者威儀】已集齊 {currentAgg.KingPieceCount}/5 件（≤50% 血啟動：能量 +1、攻擊 +10%，諸王冠冕加碼 +6力/+6敏）"
            : currentAgg.HasKingSetBonus
                ? $"👑【王者威儀】套裝已集齊 {currentAgg.KingPieceCount}/5 件（≤50% 血啟動：能量 +1、攻擊 +10%；集滿 3 件可強化諸王冠冕）"
                : currentAgg.KingPieceCount == 1
                    ? "👑 已持有 1/5 件國王藏品：再選 1 件解鎖【王者威儀】（全部國王件需壓血 ≤50% 生效）！"
                    : "每人獨立挑選 1 件專屬藏品（共 36 件常駐生效，國王套裝需壓血 ≤50% 生效）";

        var descLbl = new Label
        {
            Text = $"目前持有藏品：{currentAgg.OwnedCount} 件 ｜ {kingHint}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(900f, 0f)
        };
        descLbl.AddThemeFontSizeOverride("font_size", 13);
        descLbl.AddThemeColorOverride("font_color", currentAgg.KingPieceCount > 0 ? TacticalTheme.GoldBright : TacticalTheme.TextSecondary);
        titleCol.AddChild(descLbl);

        // 三張收藏品卡片
        var cardsRow = new HBoxContainer();
        cardsRow.AddThemeConstantOverride("separation", 16);
        rootBox.AddChild(cardsRow);

        foreach (string cid in offerIds)
        {
            if (!CollectibleCatalog.TryGet(cid, out CollectibleDefinition def))
            {
                continue;
            }

            cardsRow.AddChild(BuildCollectibleCard(def, currentAgg, picked =>
            {
                CloseActive();
                CommitPick(runState, localNetId, pickIndex, picked.Id);
            }));
        }

        // 底部操作列（允許暫緩領取，稍後可從右上角 HUD 點按鈕補領，防止誤點卡介面）
        var footerRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End
        };
        footerRow.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(footerRow);

        var deferBtn = new Button
        {
            Text = "稍後從右上角 HUD 領取",
            CustomMinimumSize = new Vector2(190f, 34f)
        };
        TacticalTheme.ApplyButtonStyle(deferBtn, TacticalButtonKind.Ghost, 13);
        deferBtn.Pressed += () =>
        {
            CloseActive();
            DifficultyHudPanel.RefreshActive();
        };
        footerRow.AddChild(deferBtn);
    }

    private static PanelContainer BuildCollectibleCard(
        CollectibleDefinition def,
        CollectibleAggregate currentAgg,
        Action<CollectibleDefinition> onPicked)
    {
        Color accent = TacticalTheme.GetCollectibleRarityColor(def.Rarity, def.IsKingPiece);
        bool isHovered = false;

        var card = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(292f, 370f),
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateContractCardStyle(accent, hovered: false));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        card.AddChild(margin);

        var box = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(260f, 0f)
        };
        box.AddThemeConstantOverride("separation", 10);
        margin.AddChild(box);

        // 頂部：稀有度 ＋ 分類標籤
        var tagRow = new HBoxContainer();
        tagRow.AddThemeConstantOverride("separation", 8);
        box.AddChild(tagRow);

        var rarityLbl = new Label
        {
            Text = $"[{CollectibleCatalog.GetRarityLabel(def.Rarity)}]"
        };
        rarityLbl.AddThemeFontSizeOverride("font_size", 12);
        rarityLbl.AddThemeColorOverride("font_color", accent);
        tagRow.AddChild(rarityLbl);

        var catLbl = new Label
        {
            Text = def.IsKingPiece ? "👑 國王套裝" : $"// {CollectibleCatalog.GetCategoryLabel(def.Category)}"
        };
        catLbl.AddThemeFontSizeOverride("font_size", 12);
        catLbl.AddThemeColorOverride("font_color", def.IsKingPiece ? TacticalTheme.GoldBright : TacticalTheme.TextMuted);
        tagRow.AddChild(catLbl);

        // 藏品名稱列（優先載入明日方舟官方藏品 PNG 圖示，若缺檔再回退原版遺物圖示）
        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 10);
        box.AddChild(titleRow);

        Texture2D? iconTex = TacticalAssetLoader.LoadCollectibleTexture(def.Id);
        if (iconTex == null)
        {
            string? vanillaIconPath = CollectibleRelicRegistry.TryGetVanillaIconPath(def.Id);
            if (!string.IsNullOrEmpty(vanillaIconPath) && ResourceLoader.Exists(vanillaIconPath))
            {
                iconTex = ResourceLoader.Load<Texture2D>(vanillaIconPath, null, ResourceLoader.CacheMode.Reuse);
            }
        }

        if (iconTex != null)
        {
            var iconRect = new TextureRect
            {
                Texture = iconTex,
                CustomMinimumSize = new Vector2(56f, 56f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            titleRow.AddChild(iconRect);
        }

        var nameLbl = new Label
        {
            Text = def.Name,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(200f, 0f)
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 19);
        nameLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        titleRow.AddChild(nameLbl);

        // 原汁原味方舟風味語錄
        var loreLbl = new Label
        {
            Text = def.Lore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(260f, 0f)
        };
        loreLbl.AddThemeFontSizeOverride("font_size", 12);
        loreLbl.AddThemeColorOverride("font_color", TacticalTheme.TextMuted);
        box.AddChild(loreLbl);

        // 實戰效果描述
        var effectLbl = new Label
        {
            Text = def.Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(260f, 100f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        effectLbl.AddThemeFontSizeOverride("font_size", 14);
        effectLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(effectLbl);

        // 國王套裝聯動提示
        if (def.IsKingPiece && currentAgg.KingPieceCount == 1)
        {
            box.AddChild(TacticalTheme.CreateBenefitBanner("👑 立刻湊齊 2 件啟動【王者威儀】能量 +1、攻 +10%！", 260f));
        }

        // 即時獎勵橫幅
        if (def.ImmediateReward is { HasAnyReward: true })
        {
            box.AddChild(TacticalTheme.CreateRewardBanner(def.ImmediateReward, 260f));
        }

        // 領取按鈕
        var pickBtn = new Button
        {
            Text = $"收錄藏品：{def.Name}",
            CustomMinimumSize = new Vector2(0f, 40f)
        };
        TacticalTheme.ApplyButtonStyle(
            pickBtn,
            def.Rarity == CollectibleRarity.Legendary ? TacticalButtonKind.GoldPrimary : TacticalButtonKind.SupportBlue,
            14);
        pickBtn.Pressed += () => onPicked(def);
        box.AddChild(pickBtn);

        card.MouseEntered += () =>
        {
            isHovered = true;
            card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateContractCardStyle(accent, isHovered));
        };
        card.MouseExited += () =>
        {
            isHovered = false;
            card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateContractCardStyle(accent, isHovered));
        };

        return card;
    }

    private static void CommitPick(RunState runState, ulong localNetId, int pickIndex, string collectibleId)
    {
        bool added = false;
        Entry.ContractState.Modify(runState, state =>
        {
            state.Normalize();
            added = state.TryRecordPlayerCollectible(localNetId, collectibleId);
        });

        bool deferReopenForUpgrade = false;
        if (added && CollectibleCatalog.TryGet(collectibleId, out CollectibleDefinition def))
        {
            CollectibleRelicRegistry.EnsureObtainedForPlayerFireAndForget(runState, localNetId, collectibleId);
            deferReopenForUpgrade = def.ImmediateReward is { ChooseUpgrades: > 0 };
            CollectibleRewardExecutor.GrantImmediateForPlayerFireAndForget(
                runState,
                localNetId,
                def,
                pickIndex,
                onCompleted: deferReopenForUpgrade ? () => CheckAndOpenForLocalPlayer(runState) : null);
        }

        ContractMultiplayerSync.SyncCollectiblePick(runState, localNetId, collectibleId, pickIndex);
        DifficultyHudPanel.RefreshActive();

        Entry.Logger.Info($"[{Entry.ModId}] Player {localNetId} picked collectible '{collectibleId}' (pick #{pickIndex}).");

        // 若無須等待自選升級畫面，且還有剩餘未領取次數，自動連續開啟下一輪三選一
        if (!deferReopenForUpgrade)
        {
            CheckAndOpenForLocalPlayer(runState);
        }
    }
}
