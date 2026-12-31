using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Content;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;

namespace ActDifficultyScaler;

/// <summary>
/// 集成戰略收藏品原生遺物基底：
/// - 註冊於 EventRelicPool 且 IsAllowedInShops / IsAllowedInternal / IsAllowedAtNeow 全為 false，
///   確保絕不會污染原版商店、寶箱、事件或隨機遺物掉落池，僅透過「集成戰略補給：收藏品三選一」專屬頒發。
/// - 貼圖透過 RitsuLib ExternalAssetOverrideRegistry 優先載入明日方舟集成戰略官方藏品 PNG
///   （assets/collectibles/&lt;collectible_id&gt;.png），若檔案不存在則安全回退至下方原版遺物圖示。
/// - 實際戰鬥／經濟數值邏輯仍統一由 ContractRunState.PlayerCollectibles 與 DifficultyCombatModel 驅動，
///   與原生遺物列完美連動且保持多人聯機 100% 同步。
/// </summary>
public abstract class CollectibleRelicBase : ModRelicTemplate
{
    public abstract string CollectibleId { get; }
    protected abstract Type VanillaIconRelicType { get; }

    public string VanillaIconEntry => ModelDb.GetId(VanillaIconRelicType).Entry.ToLowerInvariant();
    public string LocKeyPrefix => $"COLLECTIBLE_{CollectibleId.ToUpperInvariant()}";

    public override RelicRarity Rarity => RelicRarity.Event;
    public override bool IsAllowedInShops => false;
    public override bool IsAllowedAtNeow(Player player) => false;
    protected override bool IsAllowedInternal(IRunState runState) => false;

    public override RelicAssetProfile AssetProfile => BuildVanillaAssetProfile(VanillaIconEntry);

    internal static RelicAssetProfile BuildVanillaAssetProfile(string vanillaEntry) =>
        new(
            IconPath: ImageHelper.GetImagePath($"atlases/relic_atlas.sprites/{vanillaEntry}.tres"),
            IconOutlinePath: ImageHelper.GetImagePath($"atlases/relic_outline_atlas.sprites/{vanillaEntry}.tres"),
            BigIconPath: ImageHelper.GetImagePath($"relics/{vanillaEntry}.png"));
}

// === 👑 國王套裝（4 件） ===
public sealed class KingNewLanceRelic : CollectibleRelicBase
{
    public override string CollectibleId => "king_new_lance";
    protected override Type VanillaIconRelicType => typeof(SwordOfJade);
}

public sealed class KingArmorRelic : CollectibleRelicBase
{
    public override string CollectibleId => "king_armor";
    protected override Type VanillaIconRelicType => typeof(RuinedHelmet);
}

public sealed class KingExtensionRelic : CollectibleRelicBase
{
    public override string CollectibleId => "king_extension";
    protected override Type VanillaIconRelicType => typeof(DiamondDiadem);
}

public sealed class KingGuardRingRelic : CollectibleRelicBase
{
    public override string CollectibleId => "king_guard_ring";
    protected override Type VanillaIconRelicType => typeof(SignetRing);
}

// === 🏆 超稀有傳說（5 件） ===
public sealed class GoldenChaliceRelic : CollectibleRelicBase
{
    public override string CollectibleId => "golden_chalice";
    protected override Type VanillaIconRelicType => typeof(ScreamingFlagon);
}

public sealed class CivilightEternaRelic : CollectibleRelicBase
{
    public override string CollectibleId => "civilight_eterna";
    protected override Type VanillaIconRelicType => typeof(BlackStar);
}

public sealed class RadiantLamentRelic : CollectibleRelicBase
{
    public override string CollectibleId => "radiant_lament";
    protected override Type VanillaIconRelicType => typeof(PaelsTears);
}

public sealed class RustedHammerRelic : CollectibleRelicBase
{
    public override string CollectibleId => "rusted_hammer";
    protected override Type VanillaIconRelicType => typeof(GnarledHammer);
}

public sealed class SurvivorContractRelic : CollectibleRelicBase
{
    public override string CollectibleId => "survivor_contract";
    protected override Type VanillaIconRelicType => typeof(RoyalStamp);
}

// === ⚔️ 經典輸出與手感（6 件） ===
public sealed class CannedGreensRelic : CollectibleRelicBase
{
    public override string CollectibleId => "canned_greens";
    protected override Type VanillaIconRelicType => typeof(NutritiousSoup);
}

public sealed class HandOfCrushingRelic : CollectibleRelicBase
{
    public override string CollectibleId => "hand_of_crushing";
    protected override Type VanillaIconRelicType => typeof(SpikedGauntlets);
}

public sealed class HandOfRumbleRelic : CollectibleRelicBase
{
    public override string CollectibleId => "hand_of_rumble";
    protected override Type VanillaIconRelicType => typeof(MiniatureCannon);
}

public sealed class OldPalmFanRelic : CollectibleRelicBase
{
    public override string CollectibleId => "old_palm_fan";
    protected override Type VanillaIconRelicType => typeof(OrnamentalFan);
}

public sealed class BrokenHalberdRelic : CollectibleRelicBase
{
    public override string CollectibleId => "broken_halberd";
    protected override Type VanillaIconRelicType => typeof(SwordOfStone);
}

public sealed class RustedBladeRelic : CollectibleRelicBase
{
    public override string CollectibleId => "rusted_blade";
    protected override Type VanillaIconRelicType => typeof(PunchDagger);
}

// === 🛡️ 防禦、節奏與輔助（5 件） ===
public sealed class PillarAegisRelic : CollectibleRelicBase
{
    public override string CollectibleId => "pillar_aegis";
    protected override Type VanillaIconRelicType => typeof(ParryingShield);
}

public sealed class KnightPreceptsRelic : CollectibleRelicBase
{
    public override string CollectibleId => "knight_precepts";
    protected override Type VanillaIconRelicType => typeof(ArtOfWar);
}

public sealed class WhiteFlowerRelic : CollectibleRelicBase
{
    public override string CollectibleId => "white_flower";
    protected override Type VanillaIconRelicType => typeof(HappyFlower);
}

public sealed class HealersGraceRelic : CollectibleRelicBase
{
    public override string CollectibleId => "healers_grace";
    protected override Type VanillaIconRelicType => typeof(LeafyPoultice);
}

public sealed class PureWhiteShoesRelic : CollectibleRelicBase
{
    public override string CollectibleId => "pure_white_shoes";
    protected override Type VanillaIconRelicType => typeof(WingedBoots);
}

// === 💰 經濟與危機聯動（4 件） ===
public sealed class AncientCoinRelic : CollectibleRelicBase
{
    public override string CollectibleId => "ancient_coin";
    protected override Type VanillaIconRelicType => typeof(OldCoin);
}

public sealed class SupplyStationRelic : CollectibleRelicBase
{
    public override string CollectibleId => "supply_station";
    protected override Type VanillaIconRelicType => typeof(Toolbox);
}

public sealed class OriginiumResearchRelic : CollectibleRelicBase
{
    public override string CollectibleId => "originium_research";
    protected override Type VanillaIconRelicType => typeof(DustyTome);
}

public sealed class WastelandKettleRelic : CollectibleRelicBase
{
    public override string CollectibleId => "wasteland_kettle";
    protected override Type VanillaIconRelicType => typeof(VenerableTeaSet);
}

// === 🌟 v0.14.0 新增 12 件經典方舟肉鴿藏品遺物 ===
public sealed class CrownOfKingsRelic : CollectibleRelicBase
{
    public override string CollectibleId => "crown_of_kings";
    protected override Type VanillaIconRelicType => typeof(BigHat);
}

public sealed class BladeDanceRelic : CollectibleRelicBase
{
    public override string CollectibleId => "blade_dance";
    protected override Type VanillaIconRelicType => typeof(BookRepairKnife);
}

public sealed class TheGreatSilenceRelic : CollectibleRelicBase
{
    public override string CollectibleId => "the_great_silence";
    protected override Type VanillaIconRelicType => typeof(BizarreLamp);
}

public sealed class EmperorsCollectionRelic : CollectibleRelicBase
{
    public override string CollectibleId => "emperors_collection";
    protected override Type VanillaIconRelicType => typeof(Astrolabe);
}

public sealed class WrathOfSiracusansRelic : CollectibleRelicBase
{
    public override string CollectibleId => "wrath_of_siracusans";
    protected override Type VanillaIconRelicType => typeof(Bread);
}

public sealed class PitchBlackShoesRelic : CollectibleRelicBase
{
    public override string CollectibleId => "pitch_black_shoes";
    protected override Type VanillaIconRelicType => typeof(BeltBuckle);
}

public sealed class CoinOperatedToyRelic : CollectibleRelicBase
{
    public override string CollectibleId => "coin_operated_toy";
    protected override Type VanillaIconRelicType => typeof(BingBong);
}

public sealed class WaterOfLifeRelic : CollectibleRelicBase
{
    public override string CollectibleId => "water_of_life";
    protected override Type VanillaIconRelicType => typeof(BloodVial);
}

public sealed class RoyalLiqueurRelic : CollectibleRelicBase
{
    public override string CollectibleId => "royal_liqueur";
    protected override Type VanillaIconRelicType => typeof(BoneTea);
}

public sealed class LuckyCoinRelic : CollectibleRelicBase
{
    public override string CollectibleId => "lucky_coin";
    protected override Type VanillaIconRelicType => typeof(BagOfMarbles);
}

public sealed class OriginiumIrisRelic : CollectibleRelicBase
{
    public override string CollectibleId => "originium_iris";
    protected override Type VanillaIconRelicType => typeof(BloodSoakedRose);
}

public sealed class GaulBankChequeRelic : CollectibleRelicBase
{
    public override string CollectibleId => "gaul_bank_cheque";
    protected override Type VanillaIconRelicType => typeof(Bookmark);
}

// === 🌟 v0.16.0 新增 8 件經典方舟集成戰略藏品遺物（合計 44 件） ===
public sealed class AvengerEmblemRelic : CollectibleRelicBase
{
    public override string CollectibleId => "avenger_emblem";
    protected override Type VanillaIconRelicType => typeof(Akabeko);
}

public sealed class ArtsKillerRelic : CollectibleRelicBase
{
    public override string CollectibleId => "arts_killer";
    protected override Type VanillaIconRelicType => typeof(ArcaneScroll);
}

public sealed class BrokenWandWeaverRelic : CollectibleRelicBase
{
    public override string CollectibleId => "broken_wand_weaver";
    protected override Type VanillaIconRelicType => typeof(AlchemicalCoffer);
}

public sealed class JoyOfPainRelic : CollectibleRelicBase
{
    public override string CollectibleId => "joy_of_pain";
    protected override Type VanillaIconRelicType => typeof(BeatingRemnant);
}

public sealed class PureGoldExpeditionRelic : CollectibleRelicBase
{
    public override string CollectibleId => "pure_gold_expedition";
    protected override Type VanillaIconRelicType => typeof(AmethystAubergine);
}

public sealed class RadiantKazimierzRelic : CollectibleRelicBase
{
    public override string CollectibleId => "radiant_kazimierz";
    protected override Type VanillaIconRelicType => typeof(Bellows);
}

public sealed class EmbraceOfLateranoRelic : CollectibleRelicBase
{
    public override string CollectibleId => "embrace_of_laterano";
    protected override Type VanillaIconRelicType => typeof(Anchor);
}

public sealed class DemonSlayerBannerRelic : CollectibleRelicBase
{
    public override string CollectibleId => "demon_slayer_banner";
    protected override Type VanillaIconRelicType => typeof(BlackBlood);
}

// === ❄️ v0.17.0 探索者的銀凇止境 DLC 專屬 8 件藏品遺物（合計 52 件） ===
public sealed class SamiNightGazeRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_night_gaze";
    protected override Type VanillaIconRelicType => typeof(ArchaicTooth);
}

public sealed class SamiDeadwoodEchoRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_deadwood_echo";
    protected override Type VanillaIconRelicType => typeof(BagOfPreparation);
}

public sealed class SamiLivingWoodRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_living_wood";
    protected override Type VanillaIconRelicType => typeof(BathRobes);
}

public sealed class SamiHandOfRuptureRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_hand_of_rupture";
    protected override Type VanillaIconRelicType => typeof(BathTowel);
}

public sealed class SamiHandOfReturnRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_hand_of_return";
    protected override Type VanillaIconRelicType => typeof(BeautifulBracelet);
}

public sealed class SamiParadigmNeutralizerRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_paradigm_neutralizer";
    protected override Type VanillaIconRelicType => typeof(BigMushroom);
}

public sealed class SamiUrsusBladeRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_ursus_blade";
    protected override Type VanillaIconRelicType => typeof(BlessedAntler);
}

public sealed class SamiAnmaLoveRelic : CollectibleRelicBase
{
    public override string CollectibleId => "sami_anma_love";
    protected override Type VanillaIconRelicType => typeof(BoneFlute);
}

/// <summary>
/// 24 件集成戰略收藏品原生遺物註冊表與安全頒發器。
/// </summary>
internal static class CollectibleRelicRegistry
{
    private sealed record EntrySpec(string CollectibleId, Type RelicType, Type VanillaIconRelicType);

    private static readonly EntrySpec[] Entries =
    [
        new("king_new_lance", typeof(KingNewLanceRelic), typeof(SwordOfJade)),
        new("king_armor", typeof(KingArmorRelic), typeof(RuinedHelmet)),
        new("king_extension", typeof(KingExtensionRelic), typeof(DiamondDiadem)),
        new("king_guard_ring", typeof(KingGuardRingRelic), typeof(SignetRing)),
        new("golden_chalice", typeof(GoldenChaliceRelic), typeof(ScreamingFlagon)),
        new("civilight_eterna", typeof(CivilightEternaRelic), typeof(BlackStar)),
        new("radiant_lament", typeof(RadiantLamentRelic), typeof(PaelsTears)),
        new("rusted_hammer", typeof(RustedHammerRelic), typeof(GnarledHammer)),
        new("survivor_contract", typeof(SurvivorContractRelic), typeof(RoyalStamp)),
        new("canned_greens", typeof(CannedGreensRelic), typeof(NutritiousSoup)),
        new("hand_of_crushing", typeof(HandOfCrushingRelic), typeof(SpikedGauntlets)),
        new("hand_of_rumble", typeof(HandOfRumbleRelic), typeof(MiniatureCannon)),
        new("old_palm_fan", typeof(OldPalmFanRelic), typeof(OrnamentalFan)),
        new("broken_halberd", typeof(BrokenHalberdRelic), typeof(SwordOfStone)),
        new("rusted_blade", typeof(RustedBladeRelic), typeof(PunchDagger)),
        new("pillar_aegis", typeof(PillarAegisRelic), typeof(ParryingShield)),
        new("knight_precepts", typeof(KnightPreceptsRelic), typeof(ArtOfWar)),
        new("white_flower", typeof(WhiteFlowerRelic), typeof(HappyFlower)),
        new("healers_grace", typeof(HealersGraceRelic), typeof(LeafyPoultice)),
        new("pure_white_shoes", typeof(PureWhiteShoesRelic), typeof(WingedBoots)),
        new("ancient_coin", typeof(AncientCoinRelic), typeof(OldCoin)),
        new("supply_station", typeof(SupplyStationRelic), typeof(Toolbox)),
        new("originium_research", typeof(OriginiumResearchRelic), typeof(DustyTome)),
        new("wasteland_kettle", typeof(WastelandKettleRelic), typeof(VenerableTeaSet)),
        new("crown_of_kings", typeof(CrownOfKingsRelic), typeof(BigHat)),
        new("blade_dance", typeof(BladeDanceRelic), typeof(BookRepairKnife)),
        new("the_great_silence", typeof(TheGreatSilenceRelic), typeof(BizarreLamp)),
        new("emperors_collection", typeof(EmperorsCollectionRelic), typeof(Astrolabe)),
        new("wrath_of_siracusans", typeof(WrathOfSiracusansRelic), typeof(Bread)),
        new("pitch_black_shoes", typeof(PitchBlackShoesRelic), typeof(BeltBuckle)),
        new("coin_operated_toy", typeof(CoinOperatedToyRelic), typeof(BingBong)),
        new("water_of_life", typeof(WaterOfLifeRelic), typeof(BloodVial)),
        new("royal_liqueur", typeof(RoyalLiqueurRelic), typeof(BoneTea)),
        new("lucky_coin", typeof(LuckyCoinRelic), typeof(BagOfMarbles)),
        new("originium_iris", typeof(OriginiumIrisRelic), typeof(BloodSoakedRose)),
        new("gaul_bank_cheque", typeof(GaulBankChequeRelic), typeof(Bookmark)),
        new("avenger_emblem", typeof(AvengerEmblemRelic), typeof(Akabeko)),
        new("arts_killer", typeof(ArtsKillerRelic), typeof(ArcaneScroll)),
        new("broken_wand_weaver", typeof(BrokenWandWeaverRelic), typeof(AlchemicalCoffer)),
        new("joy_of_pain", typeof(JoyOfPainRelic), typeof(BeatingRemnant)),
        new("pure_gold_expedition", typeof(PureGoldExpeditionRelic), typeof(AmethystAubergine)),
        new("radiant_kazimierz", typeof(RadiantKazimierzRelic), typeof(Bellows)),
        new("embrace_of_laterano", typeof(EmbraceOfLateranoRelic), typeof(Anchor)),
        new("demon_slayer_banner", typeof(DemonSlayerBannerRelic), typeof(BlackBlood)),
        new("sami_night_gaze", typeof(SamiNightGazeRelic), typeof(ArchaicTooth)),
        new("sami_deadwood_echo", typeof(SamiDeadwoodEchoRelic), typeof(BagOfPreparation)),
        new("sami_living_wood", typeof(SamiLivingWoodRelic), typeof(BathRobes)),
        new("sami_hand_of_rupture", typeof(SamiHandOfRuptureRelic), typeof(BathTowel)),
        new("sami_hand_of_return", typeof(SamiHandOfReturnRelic), typeof(BeautifulBracelet)),
        new("sami_paradigm_neutralizer", typeof(SamiParadigmNeutralizerRelic), typeof(BigMushroom)),
        new("sami_ursus_blade", typeof(SamiUrsusBladeRelic), typeof(BlessedAntler)),
        new("sami_anma_love", typeof(SamiAnmaLoveRelic), typeof(BoneFlute))
    ];

    private static readonly Dictionary<string, EntrySpec> ById =
        Entries.ToDictionary(e => e.CollectibleId, StringComparer.Ordinal);

    public static IReadOnlyList<(string CollectibleId, Type RelicType, Type VanillaIconRelicType)> AllMappings =>
        Entries.Select(e => (e.CollectibleId, e.RelicType, e.VanillaIconRelicType)).ToList();

    public static void RegisterAll(ModContentRegistry registry)
    {
        foreach (EntrySpec spec in Entries)
        {
            registry.RegisterRelic(typeof(EventRelicPool), spec.RelicType);
        }
    }

    public static bool TryGetRelicType(string collectibleId, out Type relicType)
    {
        if (ById.TryGetValue(collectibleId, out EntrySpec? spec))
        {
            relicType = spec.RelicType;
            return true;
        }

        relicType = null!;
        return false;
    }

    public static string? TryGetVanillaIconPath(string collectibleId)
    {
        if (!ById.TryGetValue(collectibleId, out EntrySpec? spec))
        {
            return null;
        }

        string entry = ModelDb.GetId(spec.VanillaIconRelicType).Entry.ToLowerInvariant();
        return ImageHelper.GetImagePath($"atlases/relic_atlas.sprites/{entry}.tres");
    }

    /// <summary>
    /// 冪等地將對應的原生遺物頒發至指定玩家頂部遺物列（若已持有則略過，確保重載存檔與多人同步絕不重複）。
    /// </summary>
    public static void EnsureObtainedForPlayerFireAndForget(RunState runState, ulong playerNetId, string collectibleId)
    {
        ContractMultiplayerSync.EnqueueOrRunGrant(
            runState,
            $"collectible_relic:{playerNetId}:{collectibleId}",
            rs => EnsureObtainedForPlayerAsync(rs, playerNetId, collectibleId));
    }

    public static void SyncAllOwnedRelicsOnLoad(RunState runState)
    {
        if (!Entry.TryGetContractState(runState, out ContractRunState? state) || state == null)
        {
            return;
        }

        foreach (Player player in runState.Players)
        {
            foreach (string cid in state.GetPlayerCollectibleIds(player.NetId))
            {
                EnsureObtainedForPlayerFireAndForget(runState, player.NetId, cid);
            }
        }
    }

    private static async Task EnsureObtainedForPlayerAsync(RunState runState, ulong playerNetId, string collectibleId)
    {
        if (!ById.TryGetValue(collectibleId, out EntrySpec? spec))
        {
            return;
        }

        Player? player = runState.Players.FirstOrDefault(p => p.NetId == playerNetId);
        if (player == null)
        {
            return;
        }

        try
        {
            ModelId targetId = ModelDb.GetId(spec.RelicType);
            if (player.Relics.Any(r => r.Id == targetId))
            {
                return;
            }

            RelicModel canonical = ModelDb.GetById<RelicModel>(targetId);
            await RelicCmd.Obtain(canonical.ToMutable(), player);
            Entry.Logger.Info($"[{Entry.ModId}] Obtained native collectible relic '{collectibleId}' ({targetId}) for player {playerNetId}.");
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Failed to obtain collectible relic '{collectibleId}': {ex.Message}");
        }
    }
}

/// <summary>
/// 將 24 件集成戰略藏品遺物的標題、效果描述與方舟風味語錄導向本模組的 I18NLocTableBridge 多語系表。
/// </summary>
[HarmonyPatch(typeof(RelicModel))]
internal static class CollectibleRelicLocalizationPatch
{
    [HarmonyPatch(nameof(RelicModel.Title), MethodType.Getter)]
    [HarmonyPostfix]
    private static void TitlePostfix(RelicModel __instance, ref LocString __result)
    {
        if (__instance is CollectibleRelicBase col)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), $"{col.LocKeyPrefix}.title");
        }
    }

    [HarmonyPatch(nameof(RelicModel.DynamicDescription), MethodType.Getter)]
    [HarmonyPostfix]
    private static void DynamicDescriptionPostfix(RelicModel __instance, ref LocString __result)
    {
        if (__instance is CollectibleRelicBase col)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), $"{col.LocKeyPrefix}.description");
        }
    }

    [HarmonyPatch(nameof(RelicModel.Flavor), MethodType.Getter)]
    [HarmonyPostfix]
    private static void FlavorPostfix(RelicModel __instance, ref LocString __result)
    {
        if (__instance is CollectibleRelicBase col)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), $"{col.LocKeyPrefix}.flavor");
        }
    }
}
