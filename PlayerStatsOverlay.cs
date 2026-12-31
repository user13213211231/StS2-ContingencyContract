using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Runs;

namespace ActDifficultyScaler;

/// <summary>
/// 單一玩家當前戰術總數值快照（純計算，供「玩家戰術總數值面板」與自動化測試共用）。
/// 清楚拆解「詞條影響 / 支援合約 / 藏品加成 / 當前合計」四大來源。
/// </summary>
public sealed class PlayerTacticalStatsSnapshot
{
    public int ActNumber { get; init; }
    public int Floor { get; init; }
    public int PlayerCount { get; init; }
    public int CurrentHp { get; init; }
    public int MaxHp { get; init; }
    public int CurrentGold { get; init; }
    public int RiskLevel { get; init; }
    public int SignedContractCount { get; init; }
    public int OwnedCollectibleCount { get; init; }
    public int KingPieceCount { get; init; }
    public bool IsLowHpActive { get; init; }

    // ⚔️ 進攻數值
    public decimal ContractAttackMultiplier { get; init; } = 1m;
    public decimal SupportAttackMultiplier { get; init; } = 1m;
    public decimal CollectibleAttackMultiplier { get; init; } = 1m;
    public decimal TotalAttackMultiplier { get; init; } = 1m;
    public decimal TotalNonAttackDamageMultiplier { get; init; } = 1m;
    public int ContractStartStrength { get; init; }
    public int CollectibleStartStrength { get; init; }
    public int TotalStartStrength => ContractStartStrength + CollectibleStartStrength;
    public int StartMultiHitBonus { get; init; }
    public decimal GoldenChaliceCurrentBonus { get; init; }
    public decimal BishopResearchCurrentBonus { get; init; }
    public decimal SurvivorContractCurrentBonus { get; init; }
    public bool SurvivorContractEnergyActive { get; init; }
    public int NormalCombatWins { get; init; }
    public int EliteCombatWins { get; init; }
    public int BossCombatWins { get; init; }
    public int ToyCurrentStrengthDex { get; init; }
    public int KingCrownCurrentStrengthDex { get; init; }

    // 🛡️ 防禦與續航
    public decimal ContractBlockMultiplier { get; init; } = 1m;
    public decimal SupportBlockMultiplier { get; init; } = 1m;
    public decimal CollectibleBlockMultiplier { get; init; } = 1m;
    public decimal TotalBlockMultiplier { get; init; } = 1m;
    public decimal KnightPreceptsCurrentBonus { get; init; }
    public int TopSecretFlatBlockDelta { get; init; }
    public int CombatStartBlockTotal { get; init; }
    public int CombatStartPlating { get; init; }
    public int CombatStartDexterity { get; init; }
    public int CombatStartArtifact { get; init; }
    public int CombatStartThorns { get; init; }
    public int TurnStartBlockTotal { get; init; }
    public decimal TotalHealMultiplier { get; init; } = 1m;
    public decimal TotalRestSiteHealMultiplier { get; init; } = 1m;
    public int VictoryHealTotal { get; init; }
    public int VictoryMaxHpTotal { get; init; }

    // ⚡ 節奏與經濟
    public int MaxEnergyDelta { get; init; }
    public int FirstTurnNetEnergyDelta { get; init; }
    public int FirstTurnNetDrawDelta { get; init; }
    public int EveryTurnDrawDelta { get; init; }
    public int SecondTurnDrawDelta { get; init; }
    public decimal TotalShopPriceMultiplier { get; init; } = 1m;
    public decimal TotalGoldGainMultiplier { get; init; } = 1m;
    public int VictoryGoldTotal { get; init; }
    public int NonCombatRoomGold { get; init; }

    // 🎯 敵方總覽
    public decimal EnemyHpMultiplier { get; init; } = 1m;
    public decimal EnemyAttackMultiplier { get; init; } = 1m;
    public bool IsEnemyAttackCapped { get; init; }
    public int EnemySingleHitCap { get; init; }
    public decimal EnemyBlockMultiplier { get; init; } = 1m;
    public decimal EnemyStartMaxHpReduction { get; init; }
    public int DeflectionFieldTotalStacks { get; init; }

    public CollectibleAggregate Collectibles { get; init; } = new();

    public static PlayerTacticalStatsSnapshot Build(
        DifficultyRunConfig config,
        ContractRunState contracts,
        int actIndex,
        int floor,
        int currentHp,
        int maxHp,
        int currentGold,
        ulong playerNetId,
        int playerCount)
    {
        contracts.Normalize();
        int safePlayers = Math.Max(1, playerCount);
        CollectibleAggregate col = contracts.GetPlayerCollectibles(playerNetId);
        bool lowHp = CollectibleAggregate.IsLowHpActive(currentHp, maxHp);

        decimal contractAtk = contracts.PlayerAttackMultiplier;
        decimal supportAtk = config.HasSupport(SupportContractCatalog.OrdnanceId) ? 1.30m : 1m;
        decimal colAtkBase = col.CalculateAttackMultiplier(
            roundNumber: 2, // 以常駐（非首回合限定）作為基準總倍率
            currentHp: currentHp,
            maxHp: maxHp,
            currentGold: currentGold,
            signedContractCount: contracts.SelectedTagIds.Count,
            targetHasBlock: false,
            skillBoostReady: false,
            oldFanStacks: safePlayers >= 2 ? safePlayers - 1 : 0,
            normalWins: contracts.NormalCombatWins,
            eliteWins: contracts.EliteCombatWins,
            bossWins: contracts.BossCombatWins);
        decimal colAtkAll = colAtkBase * (1m + col.AllDamageBonusFraction);
        decimal totalAtk = contractAtk * supportAtk * colAtkAll * contracts.EnemyAttackDamageTakenMultiplier;

        decimal totalNonAtk = (1m + contracts.PlayerNonAttackDamageBonusFraction)
                              * (1m + col.AllDamageBonusFraction)
                              * (1m + col.NonAttackDamageBonusFraction)
                              * contracts.EnemyNonAttackDamageTakenMultiplier;

        int contractStartStr = contracts.GetPlayerStartPowers()
            .Where(p => p.PowerType == typeof(StrengthPower))
            .Sum(p => p.Amount);
        int colStartStr = col.GetEffectiveCombatStartStrength(currentHp, maxHp, currentGold);

        int contractStartArt = contracts.GetPlayerStartPowers()
            .Where(p => p.PowerType == typeof(ArtifactPower))
            .Sum(p => p.Amount);
        int contractStartPlating = contracts.GetPlayerStartPowers()
            .Where(p => p.PowerType == typeof(PlatingPower))
            .Sum(p => p.Amount);
        int contractStartThorns = contracts.GetPlayerStartPowers()
            .Where(p => p.PowerType == typeof(ThornsPower))
            .Sum(p => p.Amount);
        int multiHitBonus = contracts.GetPlayerStartPowers()
            .Where(p => p.PowerType == typeof(MultiHitOverloadPower))
            .Sum(p => p.Amount);

        decimal contractBlk = contracts.PlayerBlockMultiplier;
        decimal supportBlk = config.HasSupport(SupportContractCatalog.PrepId) ? 1.35m : 1m;
        decimal colBlk = col.CalculateBlockMultiplier(contracts.SelectedTagIds.Count, currentGold);
        decimal totalBlk = contractBlk * supportBlk * colBlk;

        int startBlock = contracts.PlayerCombatStartBonusBlock
            + (config.HasSupport(SupportContractCatalog.PrepId) ? 15 : 0)
            + col.GetEffectiveCombatStartBlock(currentHp, maxHp, currentGold);

        int turnStartBlock = contracts.PlayerTurnStartBonusBlock
            + col.GetEffectiveTurnStartBlock(currentHp, maxHp);

        decimal healMult = contracts.HealMultiplier * col.HealMultiplier;
        decimal restHealMult = healMult * col.RestSiteHealMultiplier;

        int maxEnergyDelta = (config.HasSupport(SupportContractCatalog.TacticsId) ? 1 : 0)
            + col.GetEffectiveMaxEnergyBonus(currentHp, maxHp, contracts.NormalCombatWins, contracts.EliteCombatWins, contracts.BossCombatWins);

        int firstTurnEnergy = contracts.PlayerFirstTurnBonusEnergy
            - contracts.FirstTurnEnergyPenalty
            + (config.HasSupport(SupportContractCatalog.FundingId) ? 2 : 0)
            + col.FirstTurnEnergyBonus;

        int firstTurnDraw = contracts.PlayerFirstTurnBonusDraw
            - contracts.FirstTurnDrawPenalty
            + (config.HasSupport(SupportContractCatalog.RedeployId) ? 2 : 0)
            + col.GetEffectiveFirstTurnDrawBonus(currentHp, maxHp)
            + col.EarlyTwoTurnsDrawBonus;

        int everyTurnDraw = (config.HasSupport(SupportContractCatalog.AssaultId) ? 2 : 0)
            - contracts.EveryTurnDrawPenalty;

        int secondTurnDraw = contracts.PlayerSecondTurnBonusDraw + col.EarlyTwoTurnsDrawBonus;

        decimal enemyHpMult = config.GetHpMultiplier(actIndex, contracts.ExtraEnemyHpBonusFraction);
        decimal enemyAtkMult = config.GetAttackMultiplier(actIndex, contracts.ExtraEnemyAttackBonusFraction);
        decimal enemyBlkMult = config.GetBlockMultiplier(actIndex);
        decimal enemyHpCut = Math.Min(0.50m, contracts.EnemyCombatMaxHpReductionFraction + col.CombatStartEnemyMaxHpReductionFraction);

        return new PlayerTacticalStatsSnapshot
        {
            ActNumber = actIndex + 1,
            Floor = floor,
            PlayerCount = safePlayers,
            CurrentHp = currentHp,
            MaxHp = maxHp,
            CurrentGold = currentGold,
            RiskLevel = contracts.TotalRiskLevel,
            SignedContractCount = contracts.SelectedTagIds.Count,
            OwnedCollectibleCount = col.OwnedCount,
            KingPieceCount = col.KingPieceCount,
            IsLowHpActive = lowHp,

            ContractAttackMultiplier = contractAtk,
            SupportAttackMultiplier = supportAtk,
            CollectibleAttackMultiplier = colAtkAll,
            TotalAttackMultiplier = totalAtk,
            TotalNonAttackDamageMultiplier = totalNonAtk,
            ContractStartStrength = contractStartStr,
            CollectibleStartStrength = colStartStr,
            StartMultiHitBonus = multiHitBonus,
            GoldenChaliceCurrentBonus = col.CalculateGoldAttackBonus(currentGold),
            BishopResearchCurrentBonus = col.BonusPerSignedContractFraction > 0m
                ? Math.Min(0.45m, contracts.SelectedTagIds.Count * col.BonusPerSignedContractFraction)
                : 0m,
            SurvivorContractCurrentBonus = col.CalculateSurvivorAttackBonus(contracts.NormalCombatWins, contracts.EliteCombatWins, contracts.BossCombatWins),
            SurvivorContractEnergyActive = col.IsSurvivorContractCapped(contracts.NormalCombatWins, contracts.EliteCombatWins, contracts.BossCombatWins),
            NormalCombatWins = contracts.NormalCombatWins,
            EliteCombatWins = contracts.EliteCombatWins,
            BossCombatWins = contracts.BossCombatWins,
            ToyCurrentStrengthDex = col.CalculateGoldStrengthDexBonus(currentGold),
            KingCrownCurrentStrengthDex = col.GetEffectiveKingCrownStrengthDex(currentHp, maxHp),

            ContractBlockMultiplier = contractBlk,
            SupportBlockMultiplier = supportBlk,
            CollectibleBlockMultiplier = colBlk,
            TotalBlockMultiplier = totalBlk,
            KnightPreceptsCurrentBonus = col.CalculateGoldBlockBonus(currentGold),
            TopSecretFlatBlockDelta = contracts.TopSecretFlatBlockPenalty,
            CombatStartBlockTotal = startBlock,
            CombatStartPlating = contractStartPlating,
            CombatStartDexterity = col.GetEffectiveCombatStartDexterity(currentHp, maxHp, currentGold),
            CombatStartArtifact = contractStartArt + col.CombatStartArtifact,
            CombatStartThorns = contractStartThorns,
            TurnStartBlockTotal = turnStartBlock,
            TotalHealMultiplier = healMult,
            TotalRestSiteHealMultiplier = restHealMult,
            VictoryHealTotal = contracts.NutritiousVictoryHeal + contracts.VictoryBonusHeal + col.VictoryHeal,
            VictoryMaxHpTotal = contracts.NutritiousVictoryMaxHp,

            MaxEnergyDelta = maxEnergyDelta,
            FirstTurnNetEnergyDelta = firstTurnEnergy,
            FirstTurnNetDrawDelta = firstTurnDraw,
            EveryTurnDrawDelta = everyTurnDraw,
            SecondTurnDrawDelta = secondTurnDraw,
            TotalShopPriceMultiplier = contracts.ShopPriceMultiplier * col.ShopPriceMultiplier,
            TotalGoldGainMultiplier = contracts.GoldMultiplier * col.GoldGainMultiplier,
            VictoryGoldTotal = contracts.NutritiousVictoryGold + contracts.VictoryBonusGold + col.VictoryGold,
            NonCombatRoomGold = col.NonCombatRoomGold,

            EnemyHpMultiplier = enemyHpMult,
            EnemyAttackMultiplier = enemyAtkMult,
            IsEnemyAttackCapped = config.IsAttackMultiplierCapped(actIndex, contracts.ExtraEnemyAttackBonusFraction),
            EnemySingleHitCap = config.AttackMaxSingleHitDamage,
            EnemyBlockMultiplier = enemyBlkMult,
            EnemyStartMaxHpReduction = enemyHpCut,
            DeflectionFieldTotalStacks = contracts.GetEffectiveDeflectionFieldStacks(safePlayers),
            Collectibles = col
        };
    }
}

/// <summary>
/// 玩家戰術總數值展示面板（可從局內右上角 HUD「數值」按鈕一鍵開啟）。
/// </summary>
public static class PlayerStatsOverlay
{
    private const string OverlayNodeName = "ActDifficultyPlayerStatsOverlay";
    private static Control? _activeOverlay;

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
        if (!GodotObject.IsInstanceValid(hostParent)) return;
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null) return;

        CloseActive();

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();
        contracts ??= new ContractRunState();

        ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
        Player? localPlayer = runState.Players.FirstOrDefault(p => p.NetId == localNetId)
                              ?? (runState.Players.Count > 0 ? runState.Players[0] : null);

        int curHp = localPlayer?.Creature.CurrentHp ?? 0;
        int maxHp = localPlayer?.Creature.MaxHp ?? 0;
        int gold = localPlayer?.Gold ?? 0;

        PlayerTacticalStatsSnapshot snap = PlayerTacticalStatsSnapshot.Build(
            config, contracts, runState.CurrentActIndex, runState.TotalFloor,
            curHp, maxHp, gold, localNetId, runState.Players.Count);

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.012f, 0.014f, 0.022f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 255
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

        var dialogPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(920f, 0f),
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

        var rootBox = new VBoxContainer { CustomMinimumSize = new Vector2(872f, 0f) };
        rootBox.AddThemeConstantOverride("separation", 12);
        margin.AddChild(rootBox);

        // 頂部標題列
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootBox.AddChild(headerRow);

        TextureRect? emblem = TacticalTheme.CreateTextureIcon("cc_emblem.png", 34f);
        if (emblem != null) headerRow.AddChild(emblem);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        headerRow.AddChild(titleCol);

        var subLbl = new Label
        {
            Text = $"TACTICAL TELEMETRY // ACT {snap.ActNumber} · {snap.Floor}F · RISK Lv.{snap.RiskLevel} · 詞條 {snap.SignedContractCount} 項 · 藏品 {snap.OwnedCollectibleCount} 件"
        };
        subLbl.AddThemeFontSizeOverride("font_size", 12);
        subLbl.AddThemeColorOverride("font_color", TacticalTheme.Gold);
        titleCol.AddChild(subLbl);

        var titleLbl = new Label { Text = "玩家戰術總數值面板（詞條 ＋ 支援 ＋ 藏品即時合計）" };
        titleLbl.AddThemeFontSizeOverride("font_size", 21);
        titleLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        titleCol.AddChild(titleLbl);

        var closeBtn = new Button { Text = "關閉", CustomMinimumSize = new Vector2(84f, 34f) };
        TacticalTheme.ApplyButtonStyle(closeBtn, TacticalButtonKind.CrimsonPrimary, 14);
        closeBtn.Pressed += CloseActive;
        headerRow.AddChild(closeBtn);

        // 國王套裝與玩家即時狀態橫幅
        string hpStatus = snap.MaxHp > 0 ? $"{snap.CurrentHp}/{snap.MaxHp} ({(int)Math.Round(snap.CurrentHp * 100.0 / snap.MaxHp)}%)" : "—";
        string kingStatus = snap.KingPieceCount == 0
            ? "未持有國王件（0/5）"
            : snap.IsLowHpActive
                ? $"👑 壓血啟動中！（持有 {snap.KingPieceCount}/5 件{(snap.KingPieceCount >= 2 ? " · 王者威儀生效" : "")}{(snap.KingPieceCount >= 3 ? " · 諸王冠冕加碼" : "")}）"
                : $"👑 待機中（持有 {snap.KingPieceCount}/5 件，需壓血至 ≤50% HP 才會啟動）";

        var statusBanner = new PanelContainer { CustomMinimumSize = new Vector2(872f, 0f) };
        statusBanner.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(snap.IsLowHpActive && snap.KingPieceCount > 0 ? TacticalTheme.GoldBright : TacticalTheme.GoldDim));
        var statusLbl = new Label
        {
            Text = $"目前生命：{hpStatus}   ｜   持有金幣：{snap.CurrentGold} G   ｜   隊伍人數：{snap.PlayerCount} 人\n國王套裝狀態：{kingStatus}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(844f, 0f)
        };
        statusLbl.AddThemeFontSizeOverride("font_size", 13);
        statusLbl.AddThemeColorOverride("font_color", snap.IsLowHpActive && snap.KingPieceCount > 0 ? TacticalTheme.GoldBright : TacticalTheme.TextSecondary);
        statusBanner.AddChild(statusLbl);
        rootBox.AddChild(statusBanner);

        // 2×2 網格展示四大類總數值
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 12);
        rootBox.AddChild(grid);

        grid.AddChild(BuildStatCard("⚔️ 進攻數值合計", TacticalTheme.CrimsonBright, BuildOffenseText(snap)));
        grid.AddChild(BuildStatCard("🛡️ 防禦與續航合計", TacticalTheme.SupportBlueBright, BuildDefenseText(snap)));
        grid.AddChild(BuildStatCard("⚡ 節奏與經濟合計", TacticalTheme.GoldBright, BuildTempoEconomyText(snap)));
        grid.AddChild(BuildStatCard($"🎯 敵方當前總縮放（ACT {snap.ActNumber}）", TacticalTheme.BenefitEmerald, BuildEnemyText(snap)));

        TacticalTheme.AnimateFadeIn(backdrop, 0.14f);
    }

    private static PanelContainer BuildStatCard(string title, Color accent, string bodyText)
    {
        var card = new PanelContainer
        {
            CustomMinimumSize = new Vector2(430f, 210f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        card.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(accent));

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(404f, 0f) };
        box.AddThemeConstantOverride("separation", 6);
        card.AddChild(box);

        var titleLbl = new Label { Text = title };
        titleLbl.AddThemeFontSizeOverride("font_size", 16);
        titleLbl.AddThemeColorOverride("font_color", accent);
        box.AddChild(titleLbl);

        box.AddChild(TacticalTheme.CreateDivider(accent));

        var bodyLbl = new Label
        {
            Text = bodyText,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(404f, 0f)
        };
        bodyLbl.AddThemeFontSizeOverride("font_size", 13);
        bodyLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        box.AddChild(bodyLbl);

        return card;
    }

    private static string FmtPct(decimal mult) => $"{mult * 100m:0.#}%";
    private static string FmtSigned(int val) => val >= 0 ? $"+{val}" : val.ToString();

    private static string BuildOffenseText(PlayerTacticalStatsSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"• 常駐攻擊倍率：{FmtPct(s.TotalAttackMultiplier)}（詞條 {FmtPct(s.ContractAttackMultiplier)} × 支援 {FmtPct(s.SupportAttackMultiplier)} × 藏品 {FmtPct(s.CollectibleAttackMultiplier)}）");
        sb.AppendLine($"• 非攻擊傷害倍率：{FmtPct(s.TotalNonAttackDamageMultiplier)}（毒／充能球／能力／藏品直傷）");
        sb.AppendLine($"• 開戰常駐力量：{FmtSigned(s.TotalStartStrength)}（詞條 {FmtSigned(s.ContractStartStrength)} ｜ 藏品 {FmtSigned(s.CollectibleStartStrength)}）");
        if (s.StartMultiHitBonus > 0) sb.AppendLine($"• 多段攻擊段數：+{s.StartMultiHitBonus} 段");
        if (s.GoldenChaliceCurrentBonus > 0m) sb.AppendLine($"• 金酒之杯目前增傷：+{s.GoldenChaliceCurrentBonus * 100m:0.#}%（依 {s.CurrentGold}G）");
        if (s.Collectibles.HasBladeDancePower) sb.AppendLine("• 「刀舞」開戰啟用：打攻擊牌 +1 臨時力量，連打 3 攻擊 +1 永久力量與 +10% 傷（上限 +50%）");
        if (s.Collectibles.HasSurvivorContractScaling)
        {
            string capTag = s.SurvivorContractEnergyActive ? " ★已滿層（每回合 +1 能量）" : "";
            sb.AppendLine($"• 生還者合約累攻：+{s.SurvivorContractCurrentBonus * 100m:0.#}%／35%（普{s.NormalCombatWins}/菁{s.EliteCombatWins}/王{s.BossCombatWins}）{capTag}");
        }
        if (s.Collectibles.EliteBossDamageBonusFraction > 0m) sb.AppendLine($"• 「討魔義旗」菁英／首領增傷：+{s.Collectibles.EliteBossDamageBonusFraction * 100m:0.#}%（首回 +{s.Collectibles.EliteBossFirstTurnEnergy} 能）");
        if (s.Collectibles.NonAttackDamageBonusFraction > 0m) sb.AppendLine($"• 「法術殺手」非攻擊增傷：+{s.Collectibles.NonAttackDamageBonusFraction * 100m:0.#}%（每回合第 2 技能全體 {s.Collectibles.SecondSkillAoeDamage} 傷）");
        if (s.Collectibles.AvengerHitGainStrength > 0) sb.AppendLine($"• 「復仇者」受擊轉力：破甲受擊 +{s.Collectibles.AvengerHitGainStrength} 永久力（每回合上限 2 次）");
        if (s.Collectibles.ExhaustRandomDamage > 0) sb.AppendLine($"• 「苦痛的快樂」消耗聯動：每消耗 1 張牌 +{s.Collectibles.ExhaustGrantBlock} 甲並對隨機敵人 {s.Collectibles.ExhaustRandomDamage} 傷");
        if (s.BishopResearchCurrentBonus > 0m) sb.AppendLine($"• 主教的研究目前增幅：+{s.BishopResearchCurrentBonus * 100m:0.#}%（攻防雙加）");
        if (s.ToyCurrentStrengthDex > 0) sb.AppendLine($"• 投幣玩具開戰雙屬性：+{s.ToyCurrentStrengthDex} 力 / +{s.ToyCurrentStrengthDex} 敏");
        if (s.KingCrownCurrentStrengthDex > 0) sb.AppendLine($"• 諸王的冠冕開戰雙屬性：+{s.KingCrownCurrentStrengthDex} 力 / +{s.KingCrownCurrentStrengthDex} 敏");
        if (s.Collectibles.VsBlockedEnemyAttackBonusFraction > 0m) sb.AppendLine($"• 裂岩之手破盾增傷：+{s.Collectibles.VsBlockedEnemyAttackBonusFraction * 100m:0.#}%");
        if (s.Collectibles.SkillBoostNextAttackFraction > 0m) sb.AppendLine($"• 綠葉菜罐頭技能後下擊：+{s.Collectibles.SkillBoostNextAttackFraction * 100m:0.#}%");
        if (s.Collectibles.PowerPlayAoeDamage > 0) sb.AppendLine($"• 皇帝的收藏（打能力牌）：全體 {s.Collectibles.PowerPlayAoeDamage} 傷 ＋ {s.Collectibles.PowerPlayBlock} 甲");
        return sb.ToString().TrimEnd();
    }

    private static string BuildDefenseText(PlayerTacticalStatsSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"• 卡牌格擋倍率：{FmtPct(s.TotalBlockMultiplier)}（詞條 {FmtPct(s.ContractBlockMultiplier)} × 支援 {FmtPct(s.SupportBlockMultiplier)} × 藏品 {FmtPct(s.CollectibleBlockMultiplier)}）");
        if (s.KnightPreceptsCurrentBonus > 0m) sb.AppendLine($"• 騎士戒律·新編目前加盾：+{s.KnightPreceptsCurrentBonus * 100m:0.#}%（依 {s.CurrentGold}G）");
        if (s.TopSecretFlatBlockDelta > 0) sb.AppendLine($"• 絕密作戰固定調整：小盾 -{s.TopSecretFlatBlockDelta} ／ 厚盾(≥9) +{s.TopSecretFlatBlockDelta}");
        sb.AppendLine($"• 開戰護甲／覆甲：+{s.CombatStartBlockTotal} 甲" + (s.CombatStartPlating > 0 ? $" ｜ +{s.CombatStartPlating} 層覆甲" : ""));
        sb.AppendLine($"• 開戰敏捷／人工製品：{FmtSigned(s.CombatStartDexterity)} 敏捷 ｜ +{s.CombatStartArtifact} 人工製品" + (s.CombatStartThorns > 0 ? $" ｜ +{s.CombatStartThorns} 荊棘" : ""));
        if (s.TurnStartBlockTotal > 0) sb.AppendLine($"• 每回合開局自動護甲：+{s.TurnStartBlockTotal} 甲");
        if (s.Collectibles.CombatStartBlockPer100Gold > 0)
        {
            int goldBlk = s.CurrentGold >= 100 ? (s.CurrentGold / 100) * s.Collectibles.CombatStartBlockPer100Gold : 0;
            if (s.Collectibles.CombatStartBlockPer100GoldCap > 0) goldBlk = Math.Min(s.Collectibles.CombatStartBlockPer100GoldCap, goldBlk);
            sb.AppendLine($"• 赤金的遠征目前開戰護甲：+{goldBlk} 甲（依 {s.CurrentGold}G）");
        }
        if (s.Collectibles.Every3SkillsBlock > 0) sb.AppendLine($"• 斷杖·織法者（每 3 技能）：+{s.Collectibles.Every3SkillsBlock} 甲並抽 {s.Collectibles.Every3SkillsDraw} 張牌");
        if (s.Collectibles.FirstTwoPowersArtifact > 0) sb.AppendLine($"• 「聖城之擁」（前 2 能力）：+{s.Collectibles.FirstTwoPowersArtifact} 人工製品與 +{s.Collectibles.FirstTwoPowersBlock} 甲");
        if (s.Collectibles.FirstBlockPerTurnBonus > 0) sb.AppendLine($"• 每回合首盾加碼：+{s.Collectibles.FirstBlockPerTurnBonus} 甲");
        if (s.Collectibles.AttackPlayGrantBlock > 0) sb.AppendLine($"• 漆黑舞鞋（出攻擊牌）：每張 +{s.Collectibles.AttackPlayGrantBlock} 甲");
        sb.AppendLine($"• 治療倍率：{FmtPct(s.TotalHealMultiplier)}（營火合計 {FmtPct(s.TotalRestSiteHealMultiplier)}）");
        if (s.VictoryHealTotal > 0 || s.VictoryMaxHpTotal > 0)
        {
            sb.AppendLine($"• 每場戰勝續航：回血 +{s.VictoryHealTotal} HP" + (s.VictoryMaxHpTotal > 0 ? $" ｜ 上限 +{s.VictoryMaxHpTotal}" : ""));
        }

        return sb.ToString().TrimEnd();
    }

    private static string BuildTempoEconomyText(PlayerTacticalStatsSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"• 每回合基礎能量上限：{FmtSigned(s.MaxEnergyDelta)}");
        sb.AppendLine($"• 第 1 回合淨變化：能量 {FmtSigned(s.FirstTurnNetEnergyDelta)} ｜ 抽牌 {FmtSigned(s.FirstTurnNetDrawDelta)}");
        if (s.EveryTurnDrawDelta != 0 || s.SecondTurnDrawDelta != 0)
        {
            sb.AppendLine($"• 後續抽牌變化：每回合 {FmtSigned(s.EveryTurnDrawDelta)} ｜ 第 2 回合 {FmtSigned(s.SecondTurnDrawDelta)}");
        }

        if (s.Collectibles.HighCostFirstCardEnergy > 0)
        {
            sb.AppendLine($"• 敘拉古人的憤怒：首張 ≥2 費牌 +{s.Collectibles.HighCostFirstCardEnergy} 能 / +{s.Collectibles.HighCostFirstCardDraw} 抽");
        }

        sb.AppendLine($"• 商店價格總倍率：{FmtPct(s.TotalShopPriceMultiplier)}");
        sb.AppendLine($"• 戰鬥金幣掉落倍率：{FmtPct(s.TotalGoldGainMultiplier)}");
        if (s.VictoryGoldTotal > 0) sb.AppendLine($"• 每場戰勝額外賞金：+{s.VictoryGoldTotal} G");
        if (s.NonCombatRoomGold > 0) sb.AppendLine($"• 幸運硬幣（非戰鬥節點）：每次 +{s.NonCombatRoomGold} G");
        return sb.ToString().TrimEnd();
    }

    private static string BuildEnemyText(PlayerTacticalStatsSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"• 敵方最大生命倍率：{FmtPct(s.EnemyHpMultiplier)}");
        if (s.EnemyStartMaxHpReduction > 0m)
        {
            sb.AppendLine($"• 開戰直接削敵血上限：-{s.EnemyStartMaxHpReduction * 100m:0.#}%（侵蝕／《大靜謐》）");
        }

        sb.AppendLine($"• 敵方攻擊倍率：{FmtPct(s.EnemyAttackMultiplier)}{(s.IsEnemyAttackCapped ? " [已觸頂]" : "")}");
        sb.AppendLine($"• 敵方單下傷害上限：{(s.EnemySingleHitCap > 0 ? $"{s.EnemySingleHitCap} 點（獵殺時 ×人數）" : "未設上限")}");
        sb.AppendLine($"• 敵方格擋倍率：{FmtPct(s.EnemyBlockMultiplier)}");
        if (s.DeflectionFieldTotalStacks > 0)
        {
            sb.AppendLine($"• 目標：偏折力場總層數：{s.DeflectionFieldTotalStacks} 層（{s.PlayerCount} 人動態縮放）");
        }

        return sb.ToString().TrimEnd();
    }
}
