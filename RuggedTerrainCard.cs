using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;

namespace ActDifficultyScaler;

/// <summary>
/// 環境：險峻地勢專屬狀態牌【險峻地塊】：
/// 不可打出、具有保留效果；於手牌最左或最右邊界時自動消耗並賦予玩家 2 點護甲。
/// </summary>
public sealed class RuggedTerrainCard : ModCardTemplate
{
    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Unplayable, CardKeyword.Retain];

    public override string? CustomPortraitPath =>
        ImageHelper.GetImagePath("atlases/card_atlas.sprites/status/wound.tres");

    public RuggedTerrainCard()
        : base(-1, CardType.Status, CardRarity.Status, TargetType.None, showInCardLibrary: false)
    {
    }
}

/// <summary>
/// 克雷松（園丁／異格維度哨兵）專屬狀態牌【苗圃】：
/// 1 費可打出消耗，打出時觸發空間穩定直接剝除克雷松 2 層維度障壁；
/// 若未清除而留手至玩家回合結束，則對持有者造成 5 點傷害並消耗。
/// </summary>
public sealed class SamiNurseryCard : ModCardTemplate
{
    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Exhaust];

    public override string? CustomPortraitPath =>
        ImageHelper.GetImagePath("atlases/card_atlas.sprites/status/burn.tres");

    public SamiNurseryCard()
        : base(1, CardType.Status, CardRarity.Status, TargetType.Self, showInCardLibrary: false)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner?.Creature?.CombatState == null) return;
        foreach (Creature enemy in Owner.Creature.CombatState.HittableEnemies.ToList())
        {
            SamiGardenerBarrierPower? barrier = enemy.GetPower<SamiGardenerBarrierPower>();
            if (barrier != null && barrier.Amount > 0)
            {
                await barrier.StripLayersFromStabilizerAsync(choiceContext, 2);
            }
        }
    }

    protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext)
    {
        if (Owner?.Creature == null || !Owner.Creature.IsAlive) return;
        await CreatureCmd.Damage(choiceContext, Owner.Creature, 5m, ValueProp.Unpowered, this, null);
    }
}

/// <summary>
/// 克雷松（園丁／異格維度哨兵）專屬 0 費技能牌【空間穩定裝置】（還原方舟高難「空間穩定設施」）：
/// 0 費消耗虛無；打出抽 1 張牌、剝除全場【維度障壁】2 層、使自身【苗圃污染值】減半，
/// 並可從整個戰鬥牌組自選最多 5 張牌令其本場戰鬥永久免疫【苗圃污染】！
/// </summary>
public sealed class SamiStabilizerCard : ModCardTemplate
{
    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Exhaust, CardKeyword.Ethereal];

    public override string? CustomPortraitPath =>
        ImageHelper.GetImagePath("atlases/card_atlas.sprites/status/dazed.tres");

    public SamiStabilizerCard()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, showInCardLibrary: false)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner == null || !Owner.Creature.IsAlive) return;
        await CardPileCmd.Draw(choiceContext, 1m, Owner);

        // 1. 剝除克雷松 2 層維度障壁
        if (Owner.Creature.CombatState != null)
        {
            foreach (Creature enemy in Owner.Creature.CombatState.HittableEnemies.ToList())
            {
                SamiGardenerBarrierPower? barrier = enemy.GetPower<SamiGardenerBarrierPower>();
                if (barrier != null && barrier.Amount > 0)
                {
                    await barrier.StripLayersFromStabilizerAsync(choiceContext, 2);
                }
            }
        }

        // 2. 使持有者【苗圃污染值】減少一半
        SamiNurseryPollutionPower? pollution = Owner.Creature.GetPower<SamiNurseryPollutionPower>();
        if (pollution != null && pollution.Amount > 0)
        {
            await pollution.HalveStacksAsync();
        }

        // 3. 從整個戰鬥牌組選擇最多 5 張牌令其本場免疫【苗圃污染】（若已在手中被污染則立刻淨化！）
        if (Owner.PlayerCombatState != null)
        {
            List<CardModel> candidates = Owner.PlayerCombatState.AllCards
                .Where(c => c != null && c.IsMutable && !ReferenceEquals(c, this) && !SamiCardEffectTracker.IsNurseryImmune(c))
                .ToList();
            if (candidates.Count > 0)
            {
                int maxPick = Math.Min(5, candidates.Count);
                var prompt = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_STABILIZER_SELECT.prompt");
                var prefs = new CardSelectorPrefs(prompt, 0, maxPick);
                IEnumerable<CardModel> picked = await CardSelectCmd.FromSimpleGrid(choiceContext, candidates, Owner, prefs);
                SamiCardEffectTracker.MarkNurseryImmune(picked);
            }
        }
    }
}

/// <summary>
/// 薩米的意志 Boss 招式【自然湧動】塞入手牌的專屬狀態牌【冰封藤蔓】：
/// 0 費可打出消耗以掙脫寒藤；若回合結束仍留在手中，則對持有者施加 1 層【寒冷】並保留在棄牌堆！
/// </summary>
public sealed class SamiFrostVineCard : ModCardTemplate
{
    public override int MaxUpgradeLevel => 0;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [CardKeyword.Exhaust];

    public override string? CustomPortraitPath =>
        ImageHelper.GetImagePath("atlases/card_atlas.sprites/status/wound.tres");

    public SamiFrostVineCard()
        : base(0, CardType.Status, CardRarity.Status, TargetType.Self, showInCardLibrary: false)
    {
    }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        Task.CompletedTask;

    protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext)
    {
        if (Owner?.Creature == null || !Owner.Creature.IsAlive) return;
        await PowerCmd.Apply<ChillPower>(choiceContext, Owner.Creature, 1, null, this);
    }
}

/// <summary>
/// 將本模組自訂狀態／衍生牌的標題與說明導向 I18NLocTableBridge 多語系表（支援繁中／簡中／英文）。
/// </summary>
[HarmonyPatch(typeof(CardModel))]
internal static class RuggedTerrainCardLocalizationPatch
{
    [HarmonyPatch(nameof(CardModel.TitleLocString), MethodType.Getter)]
    [HarmonyPostfix]
    private static void TitleLocStringPostfix(CardModel __instance, ref LocString __result)
    {
        string? key = __instance switch
        {
            RuggedTerrainCard => "RUGGED_TERRAIN_CARD.title",
            SamiNurseryCard => "SAMI_NURSERY_CARD.title",
            SamiStabilizerCard => "SAMI_STABILIZER_CARD.title",
            SamiFrostVineCard => "SAMI_FROST_VINE_CARD.title",
            _ => null
        };
        if (key != null)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), key);
        }
    }

    [HarmonyPatch(nameof(CardModel.Description), MethodType.Getter)]
    [HarmonyPostfix]
    private static void DescriptionPostfix(CardModel __instance, ref LocString __result)
    {
        string? key = __instance switch
        {
            RuggedTerrainCard => "RUGGED_TERRAIN_CARD.description",
            SamiNurseryCard => "SAMI_NURSERY_CARD.description",
            SamiStabilizerCard => "SAMI_STABILIZER_CARD.description",
            SamiFrostVineCard => "SAMI_FROST_VINE_CARD.description",
            _ => null
        };
        if (key != null)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), key);
        }
    }

    [HarmonyPatch(nameof(CardModel.Portrait), MethodType.Getter)]
    [HarmonyPostfix]
    private static void PortraitPostfix(CardModel __instance, ref Texture2D __result)
    {
        string? customFile = __instance switch
        {
            SamiNurseryCard => "sami/portrait_sami_nursery.png",
            SamiStabilizerCard => "sami/portrait_sami_stabilizer.png",
            SamiFrostVineCard => "sami/portrait_sami_frost_vine.png",
            _ => null
        };
        if (customFile != null)
        {
            Texture2D? tex = TacticalAssetLoader.LoadTexture(customFile);
            if (tex != null)
            {
                __result = tex;
            }
        }
    }
}
