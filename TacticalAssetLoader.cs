using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Content.Patches;
using STS2RitsuLib.Utils;

namespace ActDifficultyScaler;

internal static class CustomPowerHelpers
{
    public static bool IsAbyssModeActive(IRunState? runState)
    {
        if (runState == null) return false;
        if (Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts is { AbyssModeActive: true })
        {
            return true;
        }

        return Entry.TryGetRunConfig(runState, out DifficultyRunConfig config) && config.AbyssModeEnabled;
    }
}

/// <summary>
/// 載入並快取本模組 assets/ 資料夾的 PNG 貼圖，無須每次透過 Godot 打包 .pck。
/// </summary>
internal static class TacticalAssetLoader
{
    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static bool _powerProvidersRegistered;

    public static string ModDirectory =>
        Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;

    public static string AssetsDirectory => Path.Combine(ModDirectory, "assets");
    public static string CollectiblesAssetsDirectory => Path.Combine(AssetsDirectory, "collectibles");
    public static string LocalizationDirectory => Path.Combine(ModDirectory, "localization");

    public static Texture2D? LoadCollectibleTexture(string collectibleId)
    {
        if (string.IsNullOrWhiteSpace(collectibleId))
        {
            return null;
        }

        return LoadTexture(Path.Combine("collectibles", $"{collectibleId}.png"));
    }

    public static Texture2D? LoadTexture(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        string cacheKey = fileName.Replace('\\', '/');
        if (Cache.TryGetValue(cacheKey, out Texture2D? cached))
        {
            return cached;
        }

        try
        {
            string normalizedRel = fileName
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            string fullPath = Path.Combine(AssetsDirectory, normalizedRel);
            if (!File.Exists(fullPath))
            {
                Entry.Logger.Warn($"[{Entry.ModId}] Asset not found: {fullPath}");
                Cache[cacheKey] = null;
                return null;
            }

            Image img = new Image();
            Error err = img.Load(fullPath);
            if (err != Error.Ok)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] Failed to load image {fullPath}: {err}");
                return null;
            }

            ImageTexture tex = ImageTexture.CreateFromImage(img);
            Cache[cacheKey] = tex;
            return tex;
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Exception loading image {fileName}: {ex.Message}");
            return null;
        }
    }

    public static void RegisterPowerAssetsAndLocalization()
    {
        try
        {
            var i18n = new I18N(
                instanceName: Entry.ModId,
                fsFolders: [LocalizationDirectory],
                resourceFolders: null,
                pckFolders: null,
                resourceAssembly: null,
                fallbackLanguage: "zht");

            I18NLocTableBridge.TryRegister(Entry.ModId, i18n, replaceExisting: true);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Localization bridge registration failed: {ex.Message}");
        }

        if (_powerProvidersRegistered)
        {
            return;
        }

        _powerProvidersRegistered = true;

        Texture2D? ResolvePowerIcon(PowerModel power) => power switch
        {
            MultiHitOverloadPower => LoadTexture("power_multi_hit.png"),
            TempoShacklePower => LoadTexture("power_card_cap.png"),
            BloodthirstPower => LoadTexture("power_bloodthirst.png"),
            HuntedTargetPower => LoadTexture("power_hunted.png"),
            FateChainPower => LoadTexture("power_fate_chain.png"),
            FireAndSteelPower => LoadTexture("power_fire_steel.png"),
            FirstTurnGuardPower => LoadTexture("power_iron_guard.png"),
            MilitaryTrainingPower => LoadTexture("power_military_training.png"),
            FaustSnipePower => LoadTexture("power_faust_snipe.png"),
            KnightTrainingPower => LoadTexture("power_knight_training.png"),
            ZizaiShieldPower => LoadTexture("power_zizai_shield.png"),
            FormationSynergyPower => LoadTexture("power_formation.png"),
            FrontlineAdvancePower => LoadTexture("power_frontline.png"),
            NervousImpairmentPower => LoadTexture("power_nervous.png"),
            NervousShockPower => LoadTexture("power_nervous.png"),
            DeflectionFieldPower => LoadTexture("power_deflection.png"),
            HeraldLeaderPower => LoadTexture("power_herald.png"),
            RhineEngineerPower => LoadTexture("power_engineer.png"),
            RapidHealingPower => LoadTexture("power_rapid_heal.png"),
            PiercingBoltsPower => LoadTexture("power_piercing.png"),
            BattlefieldGhostPower => LoadTexture("power_ghost.png"),
            FrostNovaPower => LoadTexture("power_frostnova.png"),
            ApexZizaiPower => LoadTexture("power_zizai_shield.png"),
            ShreddingBladePower => LoadTexture("power_shredding.png"),
            ChillPower => LoadTexture("power_chill.png"),
            FrozenPower => LoadTexture("power_frozen.png"),
            PatriotMarchPower => LoadTexture("power_patriot.png"),
            SarkazSentinelPower => LoadTexture("power_sentinel.png"),
            NecrosisImpairmentPower => LoadTexture("power_necrosis.png"),
            VolatileSlugPower => LoadTexture("power_volatile.png"),
            BladeDancePower => LoadCollectibleTexture("blade_dance"),
            MechaLockdownPower => LoadTexture("power_mecha_overload.png"),
            MechaOverloadPower => LoadTexture("power_mecha_overload.png"),
            FireRotationPower => LoadTexture("power_fire_rotation.png"),
            SharedLogisticsPower => LoadTexture("power_shared_logistics.png"),
            SamiWillIceWallPower => LoadTexture("power_sami_will.png"),
            SamiEntropyTreeScarPower => LoadTexture("power_sami_entropy.png"),
            SamiGardenerBarrierPower => LoadTexture("power_sami_gardener.png"),
            SamiSandsTwinKingPower => LoadTexture("power_sami_sands.png"),
            SamiNonlinearAccelPower => LoadTexture("power_sami_nonlinear.png"),
            SamiEmotionalEntityPower => LoadTexture("sami/chaos_4.png"),
            SamiDominionHandPower => LoadTexture("power_sami_dominion.png"),
            SamiNurseryPollutionPower => LoadTexture("power_sami_gardener.png"),
            SamiWillBossCorePower => LoadTexture("power_sami_will.png"),
            SamiWillChargingPower => LoadTexture("power_frostnova.png"),
            SamiIceCrystalPower => LoadTexture("power_chill.png"),
            _ => null
        };

        ExternalAssetOverrideRegistry.RegisterPowerIconTextureProvider(Entry.ModId, ResolvePowerIcon);
        ExternalAssetOverrideRegistry.RegisterPowerBigIconTextureProvider(Entry.ModId, ResolvePowerIcon);

        // 24 件集成戰略收藏品原生遺物：優先載入明日方舟官方藏品 PNG 貼圖（assets/collectibles/<id>.png），
        // 若檔案缺漏則自動回退至 CollectibleRelicBase.AssetProfile 的原版遺物圖示。
        Texture2D? ResolveCollectibleRelicIcon(RelicModel relic) =>
            relic is CollectibleRelicBase col
                ? LoadCollectibleTexture(col.CollectibleId)
                : null;

        ExternalAssetOverrideRegistry.RegisterRelicIconTextureProvider(Entry.ModId, ResolveCollectibleRelicIcon);
        ExternalAssetOverrideRegistry.RegisterRelicIconOutlineTextureProvider(Entry.ModId, ResolveCollectibleRelicIcon);
        ExternalAssetOverrideRegistry.RegisterRelicBigIconTextureProvider(Entry.ModId, ResolveCollectibleRelicIcon);
    }
}
