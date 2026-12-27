using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;

namespace ActDifficultyScaler;

/// <summary>
/// 環境：險峻地勢 專屬自訂狀態牌【險峻地塊】
/// • 不可打出（Unplayable）、保留（Retain）
/// • 每回合隨機插入手牌中；只要移動到手牌最左側或最右側即自動消耗，並給予玩家輕微護甲補償！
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
/// 將 RuggedTerrainCard 的標題與說明導向本模組的 I18NLocTableBridge 多語系表（支援繁中／簡中／英文）。
/// </summary>
[HarmonyPatch(typeof(CardModel))]
internal static class RuggedTerrainCardLocalizationPatch
{
    [HarmonyPatch(nameof(CardModel.TitleLocString), MethodType.Getter)]
    [HarmonyPostfix]
    private static void TitleLocStringPostfix(CardModel __instance, ref LocString __result)
    {
        if (__instance is RuggedTerrainCard)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RUGGED_TERRAIN_CARD.title");
        }
    }

    [HarmonyPatch(nameof(CardModel.Description), MethodType.Getter)]
    [HarmonyPostfix]
    private static void DescriptionPostfix(CardModel __instance, ref LocString __result)
    {
        if (__instance is RuggedTerrainCard)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RUGGED_TERRAIN_CARD.description");
        }
    }
}
