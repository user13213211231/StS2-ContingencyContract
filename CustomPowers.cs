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

/// <summary>
/// 追蹤正在執行或預覽中的「連擊過載」多段攻擊，確保多段攻擊的單段傷害正確套用 70% 平衡縮放（單段攻擊不受影響）。
/// </summary>
internal static class MultiHitOverloadTracker
{
    public const decimal MultiHitDamageMultiplier = 0.70m;
    private static readonly HashSet<AttackCommand> OverloadedCommands = new(ReferenceEqualityComparer.Instance);
    private static readonly Stack<AttackCommand> ActiveCommands = new();
    private static readonly Stack<Creature> PreviewingAttackers = new();

    public static void MarkOverloaded(AttackCommand cmd) => OverloadedCommands.Add(cmd);

    public static void PushCommand(AttackCommand cmd) => ActiveCommands.Push(cmd);

    public static void PopCommand(AttackCommand cmd)
    {
        if (ActiveCommands.Count > 0 && ReferenceEquals(ActiveCommands.Peek(), cmd))
        {
            ActiveCommands.Pop();
        }

        OverloadedCommands.Remove(cmd);
    }

    public static void PushPreview(Creature attacker) => PreviewingAttackers.Push(attacker);

    public static void PopPreview(Creature attacker)
    {
        if (PreviewingAttackers.Count > 0 && ReferenceEquals(PreviewingAttackers.Peek(), attacker))
        {
            PreviewingAttackers.Pop();
        }
    }

    public static bool IsOverloadedMultiHitFor(Creature? dealer)
    {
        if (dealer == null) return false;
        if (PreviewingAttackers.Count > 0 && ReferenceEquals(PreviewingAttackers.Peek(), dealer))
        {
            return true;
        }

        if (ActiveCommands.Count > 0)
        {
            AttackCommand top = ActiveCommands.Peek();
            if (ReferenceEquals(top.Attacker, dealer) && OverloadedCommands.Contains(top))
            {
                return true;
            }
        }

        return false;
    }

    public static void Clear()
    {
        OverloadedCommands.Clear();
        ActiveCommands.Clear();
        PreviewingAttackers.Clear();
    }
}

/// <summary>
/// 自訂狀態 1：連擊過載（敵我皆可套用）
/// 凡是具有多段攻擊（原始段數 >= 2）的技能或卡牌，段數額外 +層數，且單段傷害調整為原本的 70%（例：11×2 → 8×4）。
/// </summary>
public sealed class MultiHitOverloadPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MULTI_HIT_OVERLOAD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MULTI_HIT_OVERLOAD.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (attack.Attacker == Owner && hitCount > 1 && Amount > 0)
        {
            MultiHitOverloadTracker.MarkOverloaded(attack);
            return hitCount + Amount;
        }

        return hitCount;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return MultiHitOverloadTracker.IsOverloadedMultiHitFor(Owner)
            ? MultiHitOverloadTracker.MultiHitDamageMultiplier
            : 1m;
    }
}

/// <summary>
/// 自訂狀態 2：交戰區限制（套用於我方玩家血條下方）
/// 層數顯示本回合剩餘可打出牌數，每回合開始自動重置為上限值。
/// </summary>
public sealed class TempoShacklePower : ModPowerTemplate
{
    public const int DefaultTurnCardLimit = 6;
    private int _turnLimit = DefaultTurnCardLimit;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "TEMPO_SHACKLE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "TEMPO_SHACKLE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Amount > 0)
        {
            _turnLimit = Amount;
        }

        return Task.CompletedTask;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card.Owner != Owner.Player)
        {
            return true;
        }

        return Amount > 0;
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (Owner?.Player != null && cardPlay?.Card?.Owner == Owner.Player && Amount > 0)
        {
            SetAmount(Math.Max(0, Amount - 1), silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _turnLimit > 0)
        {
            SetAmount(_turnLimit, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 3：嗜血反撲（Amount = 吸血百分比，例如 50 代表 50%、100 代表 100%）
/// 每次造成未被格擋的傷害時，回復對應比例的生命（至少 1 點）。
/// </summary>
public sealed class BloodthirstPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BLOODTHIRST_PROTOCOL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BLOODTHIRST_PROTOCOL.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer != Owner || Owner == null || !Owner.IsAlive || Amount <= 0 || result.UnblockedDamage <= 0)
        {
            return;
        }

        decimal healAmount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(result.UnblockedDamage * Amount / 100m));
        await CreatureCmd.Heal(Owner, healAmount);
    }
}

/// <summary>
/// 自訂狀態 4（多人專屬）：獵殺標記
/// 標記本回合敵方全體集火的目標玩家；其餘隊友獲得護甲時自動轉移給此目標。
/// </summary>
public sealed class HuntedTargetPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HUNTED_TARGET.title");

    public override LocString Description =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HUNTED_TARGET.description");
}

/// <summary>
/// 自訂狀態 5（多人專屬）：命運鎖鏈（Amount = 連帶傷害百分比，例如 25 或 50）
/// 任一玩家受到未被格擋的傷害時，所有其他存活隊友承受對應比例的連帶生命流失。
/// </summary>
public sealed class FateChainPower : ModPowerTemplate
{
    private static bool _propagating;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FATE_CHAIN.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FATE_CHAIN.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_propagating || target != Owner || Owner == null || Amount <= 0 || result.UnblockedDamage <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null)
        {
            return;
        }

        var teammates = combatState.PlayerCreatures
            .Where(c => c != Owner && c.IsAlive)
            .OrderBy(c => c.Player?.NetId ?? 0UL)
            .ToList();

        if (teammates.Count == 0)
        {
            return;
        }

        decimal sharedLoss = Math.Max(1m, DifficultyMath.RoundAwayFromZero(result.UnblockedDamage * Amount / 100m));

        _propagating = true;
        try
        {
            foreach (Creature mate in teammates)
            {
                if (mate.IsAlive)
                {
                    await CreatureCmd.Damage(
                        choiceContext,
                        mate,
                        sharedLoss,
                        ValueProp.Unblockable | ValueProp.Unpowered,
                        null,
                        null);
                }
            }
        }
        finally
        {
            _propagating = false;
        }
    }
}

/// <summary>
/// 自訂狀態 6（傳奇詞條）：復仇：火與鋼（Amount = 半血以下減傷百分比，預設 45）
/// 1. 生命低於 50% 時觸發極限狂暴：立刻獲得 +8 力量並回復 15% 最大生命，且半血以下攻擊減傷 45%。
/// 2. 還原 CC#12 重生無敵：每隻敵人首次受到致命傷害時鎖血 1 HP，並免受所有攻擊傷害直到玩家下回合開始！
/// </summary>
public sealed class FireAndSteelPower : ModPowerTemplate
{
    private bool _enraged;
    private bool _reviveUsed;
    private bool _reviveInvulnerable;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_AND_STEEL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_AND_STEEL.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsBelowHalfHp =>
        Owner != null && Owner.IsAlive && Owner.MaxHp > 0 && Owner.CurrentHp * 2 <= Owner.MaxHp;

    public override bool ShouldDieLate(Creature creature)
    {
        if (creature != Owner)
        {
            return true;
        }

        // 首次致命傷或重生無敵持續期間（含回合結束傷害）皆不可死亡！
        if (!_reviveUsed || _reviveInvulnerable)
        {
            return false;
        }

        return true;
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Owner || Owner == null)
        {
            return;
        }

        if (_reviveInvulnerable)
        {
            if (Owner.CurrentHp < 1)
            {
                Owner.SetCurrentHpInternal(1m);
            }

            return;
        }

        if (_reviveUsed)
        {
            return;
        }

        _reviveUsed = true;
        _reviveInvulnerable = true;
        Flash();

        if (Owner.CurrentHp < 1)
        {
            Owner.SetCurrentHpInternal(1m);
        }

        // 若被直接滿血秒殺而跳過半血判定，此時補發狂暴力量（不額外回血，保持 1 血無敵威壓）
        if (!_enraged)
        {
            _enraged = true;
            int strengthGain = Amount >= 30 ? 5 : 3;
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), Owner, strengthGain, Owner, null);
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0)
        {
            return 1m;
        }

        // 重生無敵期間：免疫「所有」類型傷害（含攻擊、毒、電球、能力、回合結束與無法格擋傷害）直到玩家下回合開始！
        if (_reviveInvulnerable)
        {
            return 0m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (!IsBelowHalfHp)
        {
            return 1m;
        }

        decimal clampedReduction = Math.Clamp(Amount, 0, 90);
        return (100m - clampedReduction) / 100m;
    }

    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == Owner && _reviveInvulnerable)
        {
            return 0m;
        }

        return amount;
    }

    public override decimal ModifyHpLostAfterOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        if (target == Owner && _reviveInvulnerable)
        {
            return 0m;
        }

        return amount;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_enraged || target != Owner || Owner == null || !IsBelowHalfHp)
        {
            return;
        }

        _enraged = true;
        int strengthGain = Amount >= 30 ? 5 : 3;
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, strengthGain, Owner, null);

        if (Amount >= 30 && Owner.IsAlive)
        {
            decimal heal = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * 0.12m));
            await CreatureCmd.Heal(Owner, heal);
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _reviveInvulnerable)
        {
            _reviveInvulnerable = false;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 7：鐵壁防禦（Amount = 第 1 回合攻擊免傷百分比，例如 30 / 55 / 80）
/// 涵蓋整個第 1 回合（包含玩家第 1 回合與敵方第 1 回合），第 2 回合玩家回合開始時自動移除。
/// </summary>
public sealed class FirstTurnGuardPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRST_TURN_GUARD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRST_TURN_GUARD.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        decimal clampedReduction = Math.Clamp(Amount, 0, 100);
        return (100m - clampedReduction) / 100m;
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && combatState.RoundNumber >= 2 && Owner != null && Owner.IsAlive)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 8（傳奇終極協議）：曼弗雷德・提卡茲新生（Amount = 本回合剩餘閃避護盾層數；1~2 人為 1 層，3 人以上為 2 層）
/// • 護盾存在時，所有傷害（含攻擊、能力、非攻擊）均閃避降低 50%；單張多段牌的每段攻擊皆各自消耗 1 層。
/// • 若玩家回合結束時護盾已被打空（0 層），下回合不恢復護盾，須待下下回合（隔 1 回合）才重新恢復！
/// </summary>
public sealed class MilitaryTrainingPower : ModPowerTemplate
{
    private int _chargesPerTurn = 1;
    private int _nextRestoreRound = 1;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MILITARY_TRAINING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MILITARY_TRAINING.description");
            loc.Add("Amount", Amount);
            loc.Add("MaxLayers", _chargesPerTurn);
            return loc;
        }
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Amount > 0)
        {
            _chargesPerTurn = Amount;
        }

        _nextRestoreRound = (Owner?.CombatState?.RoundNumber ?? 1) + 1;
        return Task.CompletedTask;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        return 0.50m;
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Amount <= 0)
        {
            return Task.CompletedTask;
        }

        if (result.TotalDamage <= 0 && !props.HasFlag(ValueProp.Move))
        {
            return Task.CompletedTask;
        }

        SetAmount(Math.Max(0, Amount - 1), silent: true);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive)
        {
            return Task.CompletedTask;
        }

        int round = Owner.CombatState?.RoundNumber ?? 1;
        if (Amount <= 0)
        {
            // 本回合盾被打空且不在冷卻期 → 下回合不恢復，下下回合才恢復
            if (_nextRestoreRound <= round)
            {
                _nextRestoreRound = round + 2;
            }
        }
        else
        {
            // 本回合結束仍有盾存在 → 下回合照常補滿
            _nextRestoreRound = round + 1;
        }

        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _chargesPerTurn > 0 && combatState.RoundNumber >= _nextRestoreRound)
        {
            SetAmount(_chargesPerTurn, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 8B（終極協議・單一核心敵人）：自在・破桎而出（Amount = 單人基礎護甲 40）
/// <summary>
/// 自訂狀態 8B（終極協議・自在）：破桎而出（Amount = 基礎持久護甲係數，預設 20 × 玩家人數）
/// • 第 2 回合起獲得 20 × 玩家人數 點持久護甲（回合結束時護甲不再消失）。
/// • 護甲未被擊破時，敵方每回合結束獲得 +1 力量。
/// • 護甲被擊破後進入 1 回合冷卻，隔一回合再次獲得 20 × 玩家人數 點護甲！
/// • 當場上有其他存活敵方友軍時，頭頂附加護甲意圖並於敵方回合為所有存活友軍提供 15 × 玩家人數 點護甲！
/// </summary>
public sealed class ApexZizaiPower : ModPowerTemplate
{
    public const int UnbrokenStrengthGain = 1;
    public const int AllyShieldPerPlayer = 15;

    private bool _shieldActive;
    private int _nextShieldRound = 2;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int PreviewShieldAmount =>
        Amount * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    private int PreviewAllyShieldAmount =>
        AllyShieldPerPlayer * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    public static bool HasLivingEnemyAllies(Creature? owner) =>
        owner?.CombatState?.Enemies.Any(e => e.IsAlive && e != owner) == true;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "APEX_ZIZAI.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "APEX_ZIZAI.description");
            loc.Add("BlockAmount", PreviewShieldAmount);
            loc.Add("AllyBlockAmount", PreviewAllyShieldAmount);
            loc.Add("StrengthGain", UnbrokenStrengthGain);
            loc.Add("NextRound", _nextShieldRound);
            return loc;
        }
    }

    public override bool ShouldClearBlock(Creature creature) =>
        !(creature == Owner && _shieldActive);

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (!_shieldActive && combatState.RoundNumber >= _nextShieldRound)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            decimal shield = Amount * playerCount;
            await CreatureCmd.GainBlock(Owner, shield, ValueProp.Unpowered, null, fast: true);
            _shieldActive = true;
            Flash();
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        if (_shieldActive && Owner.Block > 0)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, UnbrokenStrengthGain, Owner, null);
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState != null)
        {
            List<Creature> allies = combatState.Enemies.Where(e => e.IsAlive && e != Owner).ToList();
            if (allies.Count > 0)
            {
                int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
                decimal allyShield = AllyShieldPerPlayer * playerCount;
                foreach (Creature ally in allies)
                {
                    await CreatureCmd.GainBlock(ally, allyShield, ValueProp.Unpowered, null, fast: true);
                }
                Flash();
            }
        }
    }

    public override Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (target == Owner && _shieldActive)
        {
            MarkBroken();
        }

        return Task.CompletedTask;
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && _shieldActive && Owner != null && Owner.Block <= 0)
        {
            MarkBroken();
        }

        return Task.CompletedTask;
    }

    private void MarkBroken()
    {
        _shieldActive = false;
        int curRound = Owner?.CombatState?.RoundNumber ?? 2;
        _nextShieldRound = curRound + 2; // 破甲後隔 1 回合再次獲得
        Flash();
    }
}

/// <summary>
/// 自訂狀態 8C（終極協議・利刃）：絞碎利刃瀕血斬殺（Amount = 血量低於 30% 時額外增傷百分比，預設 10%）
/// </summary>
public sealed class ShreddingBladePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SHREDDING_BLADE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SHREDDING_BLADE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || Amount <= 0 || Owner.MaxHp <= 0)
        {
            return 1m;
        }

        if (Owner.CurrentHp * 100 >= Owner.MaxHp * 30)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount / 100m);
    }
}


/// <summary>
/// 自訂狀態 9（傳奇詞條）：浮士德・蛇眼狙擊（Amount = 距離紫箭發射的倒數回合；1 代表本回合觸發紫箭！）
/// 每第 3 回合敵方發動蓄力紫箭：該回合攻擊傷害倍率 ×1.8，且破甲命中附加 2 層易傷。
/// </summary>
public sealed class FaustSnipePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FAUST_SNIPE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FAUST_SNIPE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSnipeRound =>
        Owner?.CombatState is { RoundNumber: > 0 } cs && cs.RoundNumber % 3 == 0;

    private static int GetCountdownForRound(int roundNumber)
    {
        int r = Math.Max(1, roundNumber);
        int mod = (r - 1) % 3;
        return 3 - mod; // Round 1 -> 3, Round 2 -> 2, Round 3 -> 1 (Snipe!)
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        int round = Owner?.CombatState?.RoundNumber ?? 1;
        SetAmount(GetCountdownForRound(round), silent: true);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            SetAmount(GetCountdownForRound(combatState.RoundNumber), silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || !IsSnipeRound)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1.50m;
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer != Owner || !IsSnipeRound || result.UnblockedDamage <= 0 || target == null || !target.IsAlive)
        {
            return;
        }

        await PowerCmd.Apply<VulnerablePower>(choiceContext, target, 1, Owner, null);
    }
}

/// <summary>
/// 自訂狀態 10（傳奇詞條）：薩卡茲騎士・個人訓練（Amount = 單段重擊額外增傷百分比，預設 45%）
/// 敵方發動單段攻擊（非多段攻擊）時，傷害額外提升 Amount%。
/// </summary>
public sealed class KnightTrainingPower : ModPowerTemplate
{
    private bool? _executingSingleHit;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "KNIGHT_TRAINING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "KNIGHT_TRAINING.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSingleHitContext()
    {
        if (_executingSingleHit.HasValue)
        {
            return _executingSingleHit.Value;
        }

        IReadOnlyList<AbstractIntent>? intents = Owner?.Monster?.NextMove?.Intents;
        if (intents == null)
        {
            return false;
        }

        bool hasAttack = false;
        foreach (AbstractIntent intent in intents)
        {
            if (intent is AttackIntent attackIntent)
            {
                hasAttack = true;
                if (attackIntent.Repeats > 1)
                {
                    return false;
                }
            }
        }

        return hasAttack;
    }

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (attack.Attacker == Owner)
        {
            _executingSingleHit = hitCount <= 1;
        }

        return hitCount;
    }

    public override Task BeforeAttack(AttackCommand command)
    {
        if (command.Attacker == Owner && !_executingSingleHit.HasValue)
        {
            int hits = Traverse.Create(command).Field<int>("_hitCount").Value;
            _executingSingleHit = hits <= 1;
        }

        return Task.CompletedTask;
    }

    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (command.Attacker == Owner)
        {
            _executingSingleHit = null;
        }

        return Task.CompletedTask;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Amount <= 0 || !IsSingleHitContext())
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount / 100m);
    }
}

/// <summary>
/// 自訂狀態 11（可破解機制）：破桎蓄盾（Amount = 單人基礎蓄盾值：8 / 12 / 14）
/// 每逢奇數回合（第 1、3、5...回合）玩家回合開始時，敵人獲得 Amount × 玩家人數（逐週期衰減 20%，最低 20%）護甲。
/// • 破解解法：若玩家在該回合成功擊破該敵人的護甲，蓄力被打斷且敵人立刻獲得 2 層易傷！
/// • 未破解懲罰：若敵方回合開始時護盾仍未被擊破，敵人獲得 +1 / +2 / +3 力量。
/// </summary>
public sealed class ZizaiShieldPower : ModPowerTemplate
{
    private bool _shieldActiveThisTurn;
    private bool _shieldBrokenThisTurn;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "ZIZAI_SHIELD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "ZIZAI_SHIELD.description");
            loc.Add("Amount", Amount);
            loc.Add("Strength", GetStrengthPenalty());
            return loc;
        }
    }

    private int GetStrengthPenalty() => Amount >= 14 ? 3 : (Amount >= 12 ? 2 : 1);

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            _shieldActiveThisTurn = false;
            _shieldBrokenThisTurn = false;

            if (combatState.RoundNumber % 2 == 1)
            {
                int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
                int cycleIndex = Math.Max(0, (combatState.RoundNumber - 1) / 2);
                decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(cycleIndex);
                decimal shield = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Amount * playerCount * decay));

                await CreatureCmd.GainBlock(Owner, shield, ValueProp.Unpowered, null, fast: true);
                _shieldActiveThisTurn = true;
            }

            return;
        }

        if (side == CombatSide.Enemy && _shieldActiveThisTurn && !_shieldBrokenThisTurn)
        {
            _shieldActiveThisTurn = false;
            int strGain = GetStrengthPenalty();
            await PowerCmd.Apply<StrengthPower>(new BlockingPlayerChoiceContext(), Owner, strGain, Owner, null);
        }
    }

    public override async Task AfterBlockBroken(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature? breaker)
    {
        if (target != Owner || !_shieldActiveThisTurn || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        _shieldActiveThisTurn = false;
        _shieldBrokenThisTurn = true;
        Flash();

        if (!CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
        {
            await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, 2, breaker, null);
        }
    }
}

/// <summary>
/// 自訂狀態 12（可破解機制）：編隊協同（Amount = 減傷與增傷百分比，如 15 或 25）
/// 場上有 2 隻以上存活敵人時，攻防同步提升 Amount%；只要優先擊殺小怪至場上僅剩最後 1 隻，效果立刻解除！
/// </summary>
public sealed class FormationSynergyPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FORMATION_SYNERGY.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FORMATION_SYNERGY.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    private bool IsSynergyActive =>
        Owner?.CombatState != null && Owner.CombatState.HittableEnemies.Count(e => e.IsAlive) >= 2;

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (!IsSynergyActive || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (target == Owner)
        {
            decimal clamped = Math.Clamp(Amount, 0, 75);
            return (100m - clamped) / 100m;
        }

        if (dealer == Owner)
        {
            return 1m + (Amount / 100m);
        }

        return 1m;
    }
}

/// <summary>
/// 自訂狀態 13（可破解機制）：陣地推進（Amount = 未受血量傷害時獲得的力量，1 或 2）
/// 只要玩家在該回合對這隻敵人造成至少 1 點生命傷害（破甲見血），敵方回合就不會觸發強化！
/// </summary>
public sealed class FrontlineAdvancePower : ModPowerTemplate
{
    private bool _tookHpDamageThisTurn;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FRONTLINE_ADVANCE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FRONTLINE_ADVANCE.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target == Owner && result.UnblockedDamage > 0)
        {
            _tookHpDamageThisTurn = true;
        }

        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            _tookHpDamageThisTurn = false;
            return;
        }

        if (side == CombatSide.Enemy && !_tookHpDamageThisTurn && Owner != null && Owner.IsAlive && Amount > 0)
        {
            Flash();
            await PowerCmd.Apply<StrengthPower>(new BlockingPlayerChoiceContext(), Owner, Amount, Owner, null);
        }
    }
}

/// <summary>
/// 自訂狀態 14（可破解機制・套用於玩家）：神經損傷（Amount = 距離引爆的剩餘受擊次數：3 → 2 → 1 → 引爆並重置為 3）
/// 僅在承受敵方未被格擋的傷害時推進計數（完全格擋即可安全控條）；疊滿 3 次才爆發一次額外傷害並清空。
/// </summary>
public sealed class NervousImpairmentPower : ModPowerTemplate
{
    private static bool _bursting;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int _cooldownRound = -1;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_IMPAIRMENT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_IMPAIRMENT.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        // 新回合解除爆條冷卻（並確保計數回到 3）
        if (side == CombatSide.Player && _cooldownRound > 0 && combatState.RoundNumber > _cooldownRound)
        {
            _cooldownRound = -1;
            if (Amount <= 0)
            {
                SetAmount(3, silent: true);
                InvokeDisplayAmountChanged();
            }
        }

        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_bursting ||
            target != Owner ||
            Owner == null ||
            !Owner.IsAlive ||
            dealer?.Side != CombatSide.Enemy ||
            result.UnblockedDamage <= 0)
        {
            return;
        }

        int currentRound = Owner.CombatState?.RoundNumber ?? 0;

        // 爆條當回合已進入冷卻（CD），避免同一回合連續多段打擊重複觸發
        if (_cooldownRound == currentRound)
        {
            return;
        }

        if (Amount > 1)
        {
            SetAmount(Amount - 1, silent: true);
            InvokeDisplayAmountChanged();
            return;
        }

        // 累積滿 3 次：引爆神經損傷、進入本回合冷卻並附加【神經震盪（下／本回合限打 1 張攻擊牌）】
        _cooldownRound = currentRound;
        SetAmount(3, silent: true);
        InvokeDisplayAmountChanged();
        Flash();

        int burstDamage = 8;
        int burstWeak = 0;
        int burstFrail = 0;
        IRunState? runState = Owner.CombatState?.RunState;
        bool isAlterNervous = false;
        if (runState != null && Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts != null)
        {
            if (contracts.NervousImpairmentBurstDamage > 0) burstDamage = contracts.NervousImpairmentBurstDamage;
            burstWeak = contracts.NervousImpairmentBurstWeak;
            burstFrail = contracts.NervousImpairmentBurstFrail;
            isAlterNervous = contracts.Sami.IsAlterSigned("nervous_impairment");
        }

        // 【異格】深淵神經崩壞：開啟銀凇 DLC 時爆條同步推進坍縮值 +1！
        if (isAlterNervous && runState is RunState concreteNervous && Entry.IsAuthoritativeHost() &&
            Entry.TryGetContractState(concreteNervous, out ContractRunState? nSt) && nSt is { Sami.Enabled: true })
        {
            SamiCollapseTransition? tr = null;
            Entry.ContractState.Modify(concreteNervous, s =>
            {
                int seed = HashCode.Combine(concreteNervous.Rng.StringSeed, "alter_nervous", concreteNervous.TotalFloor, s.Sami.CollapseValue);
                tr = SamiCollapseEngine.AdjustCollapse(s.Sami, +1, seed);
            });
            if (tr != null)
            {
                ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(concreteNervous));
                await DifficultyCombatModel.SyncConvergenceMaxHpAsync(concreteNervous);
                SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(tr);
                SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                DifficultyHudPanel.RefreshActive();
            }
        }

        _bursting = true;
        try
        {
            await CreatureCmd.Damage(
                choiceContext,
                Owner,
                burstDamage,
                ValueProp.Unblockable | ValueProp.Unpowered,
                null,
                null);

            if (Owner.IsAlive)
            {
                if (burstWeak > 0)
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, Owner, burstWeak, null, null);
                }

                if (burstFrail > 0)
                {
                    await PowerCmd.Apply<FrailPower>(choiceContext, Owner, burstFrail, null, null);
                }

                // 施加【神經震盪】：本／下個玩家回合內最多只能打出 1 張攻擊牌（原版暈眩削弱版）
                if (Owner.GetPower<NervousShockPower>() == null)
                {
                    await PowerCmd.Apply<NervousShockPower>(choiceContext, Owner, 1, null, null);
                }
            }
        }
        finally
        {
            _bursting = false;
        }
    }
}

/// <summary>
/// 自訂狀態 20（神經損傷爆條減益）：神經震盪（Amount = 本回合剩餘可打出攻擊牌數，預設 1）
/// 玩家在該回合內最多只能打出 1 張攻擊牌，於玩家回合結束自動解除。
/// </summary>
public sealed class NervousShockPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_SHOCK.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NERVOUS_SHOCK.description");
            loc.Add("Amount", Math.Max(0, Amount));
            return loc;
        }
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner == null || card?.Owner?.Creature != Owner)
        {
            return true;
        }

        if (card.Type == CardType.Attack && Amount <= 0)
        {
            return false;
        }

        return true;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner != null && card?.Owner?.Creature == Owner && card.Type == CardType.Attack && Amount > 0)
        {
            SetAmount(Math.Max(0, Amount - 1), silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Owner != null)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 15（可破解＋破膜暈眩）：偏折力場（Amount = 整場戰鬥總剩餘偏折次數：3 或 5）
/// 總計前 N 次受到攻擊減傷 50%（不再每回合刷新）；最後 1 次力場被擊破歸零時，該敵人立刻陷入暈眩 1 回合！
/// </summary>
public sealed class DeflectionFieldPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "DEFLECTION_FIELD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "DEFLECTION_FIELD.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 0.50m;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || Amount <= 0)
        {
            return;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();

        if (next == 0)
        {
            Flash();
            if (Owner.IsAlive && Owner.Side == CombatSide.Enemy && !CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
            {
                await CreatureCmd.Stun(Owner);
                if (Entry.TryGetContractState(Owner.CombatState?.RunState, out ContractRunState? dfSt) &&
                    dfSt != null && dfSt.Sami.IsAlterSigned("deflection_field") && Owner.CombatState != null)
                {
                    foreach (Creature e in Owner.CombatState.HittableEnemies.Where(x => x.IsAlive).ToList())
                    {
                        await PowerCmd.Apply<VulnerablePower>(choiceContext, e, 2, Owner, null);
                    }
                }
            }

            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 16（尖滅測試・可破解＋正反饋）：游擊隊傳令兵（Amount = 全場光環增傷與減傷百分比：15 或 25）
/// 只要此敵人存活，場上所有敵人攻擊 +Amount%、受擊減傷 (Amount == 25 ? 20 : 15)%；
/// 優先擊殺此傳令兵時，光環立刻瓦解，且其餘所有存活敵人立刻獲得 2 層虛弱！
/// </summary>
public sealed class HeraldLeaderPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "HERALD_LEADER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "HERALD_LEADER.description");
            loc.Add("Amount", Amount);
            loc.Add("Reduce", Amount >= 25 ? 20 : 15);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        if (dealer?.Side == CombatSide.Enemy)
        {
            return 1m + (Amount / 100m);
        }

        if (target?.Side == CombatSide.Enemy)
        {
            decimal reducePct = Amount >= 25 ? 20m : 15m;
            return (100m - reducePct) / 100m;
        }

        return 1m;
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var otherEnemies = combatState.HittableEnemies.Where(e => e != Owner && e.IsAlive).ToList();
        if (otherEnemies.Count > 0 && !CustomPowerHelpers.IsAbyssModeActive(combatState.RunState))
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, otherEnemies, 2, null, null);
        }
    }
}

/// <summary>
/// 自訂狀態 17（尖滅測試・可破解＋正反饋）：萊茵修復工程師（Amount = 每次修復比例：8 或 14%）
/// 敵方每回合結束為血量比例最低的存活友軍回復 Amount% 生命並補甲（逐回合衰減 20%）；
/// 優先擊殺工程師時，全體玩家奪取維修物資：回復 4 / 6 點生命並獲得 1 點能量！
/// </summary>
public sealed class RhineEngineerPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "RHINE_ENGINEER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RHINE_ENGINEER.description");
            loc.Add("Amount", Amount);
            loc.Add("HealReward", Amount >= 14 ? 6 : 4);
            return loc;
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        // 絕不治療自己：僅修復其他血量比例最低的存活隊友；若場上只剩自己則不觸發
        var others = aliveEnemies.Where(e => e != Owner).ToList();
        if (others.Count == 0) return;

        Creature target = others
            .OrderBy(e => e.MaxHp > 0 ? (decimal)e.CurrentHp / e.MaxHp : 1m)
            .ThenBy(e => e.CurrentHp)
            .First();

        decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(target.MaxHp * Amount / 100m));
        await CreatureCmd.Heal(target, healAmt);

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        int roundNum = Math.Max(1, combatState.RoundNumber);
        decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNum - 1);
        int baseBlock = Amount >= 14 ? 9 : 5;
        decimal gainBlock = Math.Max(1m, DifficultyMath.RoundAwayFromZero(baseBlock * playerCount * decay));
        await CreatureCmd.GainBlock(target, gainBlock, ValueProp.Unpowered, null, fast: true);
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null || CustomPowerHelpers.IsAbyssModeActive(combatState.RunState)) return;

        decimal healReward = Amount >= 14 ? 6m : 4m;
        foreach (Creature p in combatState.PlayerCreatures.Where(c => c.IsAlive && c.Player != null))
        {
            await CreatureCmd.Heal(p, healReward);
            await PlayerCmd.GainEnergy(1m, p.Player!);
        }
    }
}

/// <summary>
/// 自訂狀態 18（尖滅測試・可破解＋正反饋）：宿主急速癒合（Amount = 每回合回血百分比：6 或 10%）
/// 敵方每回合結束回復 Amount% 最大生命；
/// 當此敵人身上帶有 ≥ 玩家人數 種不同負面狀態（Debuff）時，該回合完全禁療且受到攻擊傷害額外 +10%！
/// </summary>
public sealed class RapidHealingPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int RequiredDebuffCount =>
        Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "RAPID_HEALING.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "RAPID_HEALING.description");
            loc.Add("Amount", Amount);
            loc.Add("Required", RequiredDebuffCount);
            return loc;
        }
    }

    private bool IsSuppressedByDebuffs =>
        Owner != null && Owner.Powers.Count(p => p.Type == PowerType.Debuff) >= RequiredDebuffCount;

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target == Owner && IsSuppressedByDebuffs && props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable) &&
            !CustomPowerHelpers.IsAbyssModeActive(Owner?.CombatState?.RunState))
        {
            return 1.10m;
        }

        return 1m;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner == null || !Owner.IsAlive || Amount <= 0)
        {
            return;
        }

        if (IsSuppressedByDebuffs)
        {
            return;
        }

        decimal healAmt = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * Amount / 100m));
        await CreatureCmd.Heal(Owner, healAmt);
    }
}

/// <summary>
/// 自訂狀態 19（破甲專精＋正反饋）：穿甲弩箭（Amount = 對有護甲玩家的攻擊增傷百分比：25 或 40%）
/// 當目標玩家帶有護甲（Block > 0）時，敵方攻擊傷害提高 Amount%（直接反映在敵方頭上攻擊意圖數字！）；
/// 正反饋：每當玩家單次攻擊對其造成 ≥15 點傷害，攻擊者立刻獲得 3 / 5 點護甲（以攻代守）！
/// </summary>
public sealed class PiercingBoltsPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "PIERCING_BOLTS.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "PIERCING_BOLTS.description");
            loc.Add("Amount", Amount);
            loc.Add("CounterBlock", Amount >= 40 ? 5 : 3);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target == null || Amount <= 0)
        {
            return 1m;
        }

        if (!target.IsPlayer || target.IsPet || target.Block <= 0)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount / 100m);
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || dealer == null || dealer.Side != CombatSide.Player || !dealer.IsAlive)
        {
            return;
        }

        if (!props.HasFlag(ValueProp.Move) || result.TotalDamage < 15 || CustomPowerHelpers.IsAbyssModeActive(Owner?.CombatState?.RunState))
        {
            return;
        }

        decimal counterBlock = Amount >= 40 ? 5m : 3m;
        await CreatureCmd.GainBlock(dealer, counterBlock, ValueProp.Unpowered, null, fast: true);
    }
}

/// <summary>
/// 自訂狀態 20（尖滅測試・無冑盟隱匿）：戰場幽靈（Amount = 單體減傷百分比：35 或 50%）
/// 受到單體攻擊傷害降低 Amount%；受到全體 AOE 攻擊命中立刻解除隱匿並施加 2 層易傷，或場上只剩自己時自動顯形！
/// </summary>
public sealed class BattlefieldGhostPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BATTLEFIELD_GHOST.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BATTLEFIELD_GHOST.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || Owner == null || Amount <= 0) return 1m;
        if (dealer?.Side != CombatSide.Player) return 1m;
        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable)) return 1m;

        // 全體 AOE 攻擊不受單體隱匿減傷
        if (cardSource?.TargetType == TargetType.AllEnemies)
        {
            return 1m;
        }

        return Math.Max(0.10m, 1m - (Amount / 100m));
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsAlive) return;
        if (dealer?.Side != CombatSide.Player) return;

        if (cardSource?.TargetType == TargetType.AllEnemies && props.HasFlag(ValueProp.Move))
        {
            await PowerCmd.Remove<BattlefieldGhostPower>(Owner);
            if (!CustomPowerHelpers.IsAbyssModeActive(Owner.CombatState?.RunState))
            {
                await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, 2, dealer, null);
            }
        }
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || Owner == null || !Owner.IsAlive || creature == Owner) return;
        if (creature.Side != CombatSide.Enemy) return;

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        bool anyOtherAlive = combatState.HittableEnemies.Any(e => e != Owner && e.IsAlive);
        if (!anyOtherAlive)
        {
            await PowerCmd.Remove<BattlefieldGhostPower>(Owner);
        }
    }
}

/// <summary>
/// 自訂狀態 21（終極協議 Lv.3・霜星・單一核心敵人）：永凍寒潮（Amount = 單人基礎冰甲 10）
/// • 每逢偶數回合（第 2、4、6…回合）玩家回合開始時獲得 10 × 玩家人數 點冰甲。
/// • 偶數回合（第 2、4、6…回合）獲得「前一回合玩家對敵方造成總傷害的 20%」冰甲（保底至少 10 × 玩家人數）。
/// • 冰甲被擊破時，給予全體玩家 1 層【寒冷】；此敵人造成未被格擋（破甲）傷害時，亦給予受擊玩家 1 層【寒冷】。
/// • 【寒冷】永續使傷害降低 10%／層；疊滿 5 層立刻轉化為【凍結】（本回合傷害 -50% 且只能打出技能牌）！
/// </summary>
public sealed class FrostNovaPower : ModPowerTemplate
{
    public const decimal PreviousTurnDamageRatio = 0.20m;

    private bool _iceShieldActiveThisRound;
    private int _currentRoundPlayerDamage;
    private int _previousRoundPlayerDamage;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public static int CalculateIceBlock(int baseMinPerPlayer, int playerCount, int prevTurnDamage)
    {
        int minFloor = Math.Max(1, baseMinPerPlayer) * Math.Max(1, playerCount);
        int fromDamage = (int)DifficultyMath.RoundAwayFromZero(Math.Max(0, prevTurnDamage) * PreviousTurnDamageRatio);
        return Math.Max(minFloor, fromDamage);
    }

    private int PreviewScaledBlock =>
        CalculateIceBlock(
            Math.Max(1, Amount),
            Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1),
            Math.Max(_previousRoundPlayerDamage, _currentRoundPlayerDamage));

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROST_NOVA.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FROST_NOVA.description");
            loc.Add("BlockAmount", PreviewScaledBlock);
            loc.Add("MinBlock", Math.Max(1, Amount) * Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1));
            loc.Add("TrackedDamage", _currentRoundPlayerDamage);
            return loc;
        }
    }

    public static async Task ApplyChillAsync(PlayerChoiceContext choiceContext, Creature target, Creature? applier)
    {
        if (target == null || !target.IsPlayer || target.IsPet || !target.IsAlive)
        {
            return;
        }

        // ChillPower 本體已於 AfterApplied / AfterPowerAmountChanged 自動判定滿 5 層轉化【凍結】，全來源統一生效！
        await PowerCmd.Apply<ChillPower>(choiceContext, target, 1, applier, null);
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || Amount <= 0) return;

        if (combatState.RoundNumber >= 2)
        {
            _previousRoundPlayerDamage = _currentRoundPlayerDamage;
            _currentRoundPlayerDamage = 0;
        }

        if (combatState.RoundNumber % 2 == 0)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            decimal iceBlock = CalculateIceBlock(Amount, playerCount, _previousRoundPlayerDamage);
            await CreatureCmd.GainBlock(Owner, iceBlock, ValueProp.Unpowered, null, fast: true);
            _iceShieldActiveThisRound = true;
            Flash();
        }
        else
        {
            _iceShieldActiveThisRound = false;
        }
    }

    public override async Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (!_iceShieldActiveThisRound || target != Owner || Owner == null) return;

        _iceShieldActiveThisRound = false;
        Flash();
        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        foreach (Creature p in combatState.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet))
        {
            await ApplyChillAsync(choiceContext, p, Owner);
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (Owner == null) return;

        // 統計玩家本回合對所有敵方造成的總傷害（供下一偶數回合換算 20% 冰甲）
        if (target != null && target.Side == CombatSide.Enemy && dealer != null && dealer.Side == CombatSide.Player && result.TotalDamage > 0)
        {
            _currentRoundPlayerDamage += result.TotalDamage;
        }

        // 保底偵測冰甲歸零
        if (target == Owner && _iceShieldActiveThisRound && Owner.Block <= 0)
        {
            _iceShieldActiveThisRound = false;
            ICombatState? cs = Owner.CombatState;
            if (cs != null)
            {
                foreach (Creature p in cs.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet))
                {
                    await ApplyChillAsync(choiceContext, p, Owner);
                }
            }
        }

        // 霜星造成未被格擋的破甲傷害時，賦予受擊玩家 1 層【寒冷】
        if (dealer == Owner && target != null && target.IsPlayer && !target.IsPet && target.IsAlive && result.UnblockedDamage > 0)
        {
            await ApplyChillAsync(choiceContext, target, Owner);
        }
    }
}

/// <summary>
/// 自訂狀態 22（霜星／薩米共用負面）：寒冷（永續；每層使玩家造成傷害降低 10%，任何來源疊滿 5 層立刻自動轉化為【凍結】）
/// </summary>
public sealed class ChillPower : ModPowerTemplate
{
    public const int FreezeThreshold = 5;
    private bool _convertingToFrozen;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "CHILL_EFFECT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "CHILL_EFFECT.description");
            loc.Add("Amount", Amount);
            loc.Add("Percent", Math.Min(90, Amount * 10));
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || Amount <= 0 || target?.Side != CombatSide.Enemy)
        {
            return 1m;
        }

        return Math.Max(0.10m, 1m - (Amount * 0.10m));
    }

    public override async Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        await TryConvertToFrozenAsync(new BlockingPlayerChoiceContext(), applier);
    }

    public override async Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext,
        PowerModel power,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (ReferenceEquals(power, this) && amount > 0m)
        {
            await TryConvertToFrozenAsync(choiceContext, applier);
        }
    }

    private async Task TryConvertToFrozenAsync(PlayerChoiceContext choiceContext, Creature? applier)
    {
        if (_convertingToFrozen || Owner == null || !Owner.IsAlive || Amount < FreezeThreshold)
        {
            return;
        }

        _convertingToFrozen = true;
        try
        {
            Flash();
            int remaining = Amount - FreezeThreshold;
            if (remaining <= 0)
            {
                await PowerCmd.Remove(this);
            }
            else
            {
                SetAmount(remaining);
                InvokeDisplayAmountChanged();
            }

            await PowerCmd.Apply<FrozenPower>(choiceContext, Owner, 1, applier, null);
        }
        finally
        {
            _convertingToFrozen = false;
        }
    }
}

/// <summary>
/// 自訂狀態 23（霜星衍生負面）：凍結（持續 1 個玩家回合：傷害降低 50%，且本回合只能打出技能牌！）
/// </summary>
public sealed class FrozenPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROZEN_EFFECT.title");

    public override LocString Description =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FROZEN_EFFECT.description");

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target?.Side != CombatSide.Enemy)
        {
            return 1m;
        }

        return 0.50m;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (card?.Owner?.Creature != Owner)
        {
            return true;
        }

        return card.Type == CardType.Skill;
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Owner != null && Owner.IsAlive)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 自訂狀態 24（終極協議 Lv.3・PRTS 苦難搖籃）：愛國者・行軍姿態（Amount = 當前減傷百分比，初始 100%）
/// • 行軍姿態：開場擁有 100% 全傷害減免；每次受擊減免降低（1 人 -15%｜2 人 -12%｜3 人 -10%｜4 人+ -8%，最低 0%），每回合開始若低於 50% 則自動回升至 50%。
/// • 毀滅姿態：當生命值低於 30% 時立刻回復 20% 最大生命、永久解除減傷並改為受到傷害 +20%，同時全體敵方永久 +4 力量且自身攻擊傷害額外 +30%！
/// </summary>
public sealed class PatriotMarchPower : ModPowerTemplate
{
    public const int InitialReductionPercent = 100;
    public const int TurnRestoreFloorPercent = 50;
    public const int RuinHpThresholdPercent = 30;
    public const decimal RuinHealFraction = 0.20m;
    public const decimal RuinDamageTakenMultiplier = 1.20m;
    public const decimal RuinAttackMultiplier = 1.30m;
    public const int RuinTeamStrengthGain = 4;

    private bool _ruinPhase;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public static int GetHitReductionStep(int playerCount) => Math.Max(1, playerCount) switch
    {
        1 => 15,
        2 => 12,
        3 => 10,
        _ => 8
    };

    public static int GetNextTurnReduction(int currentPercent) =>
        currentPercent < TurnRestoreFloorPercent ? TurnRestoreFloorPercent : currentPercent;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "PATRIOT_MARCH.title");

    public override LocString Description
    {
        get
        {
            int players = Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);
            int step = GetHitReductionStep(players);
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "PATRIOT_MARCH.description");
            loc.Add("Amount", _ruinPhase ? 0 : Amount);
            loc.Add("HitStep", step);
            loc.Add("Phase", _ruinPhase ? "毀滅姿態（易傷 +20%｜攻擊 +30%）" : $"行軍姿態（減傷 {Amount}%｜受擊 -{step}%）");
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (Owner == null) return 1m;

        if (!_ruinPhase && target == Owner && Amount > 0 && amount > 0m)
        {
            return Math.Max(0m, 1m - (Amount / 100m));
        }

        if (_ruinPhase && target == Owner && amount > 0m)
        {
            return RuinDamageTakenMultiplier;
        }

        if (_ruinPhase && dealer == Owner && props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable))
        {
            return RuinAttackMultiplier;
        }

        return 1m;
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsAlive || _ruinPhase)
        {
            return;
        }

        if (Owner.MaxHp > 0 && Owner.CurrentHp * 100 < Owner.MaxHp * RuinHpThresholdPercent)
        {
            _ruinPhase = true;
            SetAmount(30, silent: true);
            InvokeDisplayAmountChanged();
            Flash();

            decimal healAmount = Math.Max(1m, DifficultyMath.RoundAwayFromZero(Owner.MaxHp * RuinHealFraction));
            await CreatureCmd.Heal(Owner, healAmount);

            List<Creature> livingEnemies = Owner.CombatState?.Enemies.Where(e => e.IsAlive).ToList() ?? [Owner];
            await PowerCmd.Apply<StrengthPower>(choiceContext, livingEnemies, RuinTeamStrengthGain, Owner, null);
            return;
        }

        if (result.TotalDamage > 0 || props.HasFlag(ValueProp.Move) || dealer?.Side == CombatSide.Player)
        {
            int players = Math.Max(1, Owner.CombatState?.PlayerCreatures.Count ?? 1);
            int step = GetHitReductionStep(players);
            int next = Math.Max(0, Amount - step);
            if (next != Amount)
            {
                SetAmount(next, silent: true);
                InvokeDisplayAmountChanged();
            }
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && !_ruinPhase && Owner != null && Owner.IsAlive)
        {
            int restored = GetNextTurnReduction(Amount);
            if (restored != Amount)
            {
                SetAmount(restored, silent: true);
                InvokeDisplayAmountChanged();
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 自訂狀態 25（PRTS 淬火塵霾・可破解機制）：薩卡茲哨兵（Amount = 警報給予全體敵人的力量：2 或 4）
/// 未受擊前保持靜默；一旦受到傷害且未被當場擊殺，立刻拉響警報（移除自身哨兵狀態）並給予全場存活敵人 +Amount 力量與 6/10 × 玩家人數 護甲！
/// </summary>
public sealed class SarkazSentinelPower : ModPowerTemplate
{
    private bool _alarmTriggered;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int BaseBlock => Amount >= 4 ? 10 : 6;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SARKAZ_SENTINEL.title");

    public override LocString Description
    {
        get
        {
            int players = Math.Max(1, Owner?.CombatState?.PlayerCreatures.Count ?? 1);
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SARKAZ_SENTINEL.description");
            loc.Add("Amount", Amount);
            loc.Add("BlockAmount", BaseBlock * players);
            return loc;
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (_alarmTriggered || target != Owner || Owner == null || !Owner.IsAlive)
        {
            return;
        }

        if (result.TotalDamage <= 0 && result.UnblockedDamage <= 0)
        {
            return;
        }

        _alarmTriggered = true;
        int strGain = Math.Max(1, Amount);
        int blkBase = BaseBlock;
        ICombatState? combatState = Owner.CombatState;

        await PowerCmd.Remove(this);

        if (combatState == null) return;
        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        decimal blkGain = blkBase * playerCount;
        await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, strGain, Owner, null);
        bool isAlterSentinel = Entry.TryGetContractState(combatState.RunState, out ContractRunState? senSt) &&
                               senSt != null && senSt.Sami.IsAlterSigned("sarkaz_sentinel");
        if (isAlterSentinel)
        {
            await PowerCmd.Apply<ArtifactPower>(choiceContext, aliveEnemies, 1, Owner, null);
        }
        foreach (Creature enemy in aliveEnemies)
        {
            await CreatureCmd.GainBlock(enemy, blkGain, ValueProp.Unpowered, null, fast: true);
            await TrySwitchEnemyToAttackIntentAsync(enemy);
        }
    }

    private static async Task TrySwitchEnemyToAttackIntentAsync(Creature enemy)
    {
        MonsterModel? monster = enemy.Monster;
        if (monster == null || !enemy.IsAlive) return;

        // 若原本已經是攻擊意圖則維持不變
        if (monster.NextMove?.Intents != null && monster.NextMove.Intents.Any(i => i is AttackIntent))
        {
            return;
        }

        MonsterMoveStateMachine? sm = monster.MoveStateMachine;
        if (sm?.States == null || sm.States.Count == 0) return;

        var attackMoves = sm.States.Values
            .OfType<MoveState>()
            .Where(ms => ms.Intents != null && ms.Intents.Any(i => i is AttackIntent))
            .OrderBy(ms => ms.StateId, StringComparer.Ordinal)
            .ToList();

        if (attackMoves.Count == 0) return;

        int pickIdx = (int)(Math.Abs((long)(enemy.CombatId ?? 0u)) % attackMoves.Count);
        MoveState chosenMove = attackMoves[pickIdx];
        try
        {
            monster.SetMoveImmediate(chosenMove, forceTransition: true);
            NCreature? node = NCombatRoom.Instance?.GetCreatureNode(enemy);
            if (node != null)
            {
                await node.RefreshIntents();
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] SarkazSentinel failed switching intent for {enemy.Name}: {ex.Message}");
        }
    }
}

/// <summary>
/// 自訂狀態 26（PRTS 淬火塵霾）：凋亡損傷（Amount = 距離爆發剩餘破甲次數，滿 3 次爆發）
/// 每次承受敵方破甲傷害計數 -1；歸零爆發傷害、2 層虛弱並使下回合開始失去 1 點能量（爆條當回合進冷卻）。
/// </summary>
public sealed class NecrosisImpairmentPower : ModPowerTemplate
{
    private const int Threshold = 3;
    private int _cooldownRound = -1;
    private bool _loseEnergyNextTurn;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "NECROSIS_IMPAIRMENT.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "NECROSIS_IMPAIRMENT.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || Owner == null || !Owner.IsPlayer || Owner.IsPet || !Owner.IsAlive) return;
        if (dealer?.Side != CombatSide.Enemy || result.UnblockedDamage <= 0) return;

        int curRound = Owner.CombatState?.RoundNumber ?? 0;
        if (_cooldownRound == curRound) return;

        int remaining = Amount - 1;
        if (remaining > 0)
        {
            SetAmount(remaining, silent: true);
            InvokeDisplayAmountChanged();
            return;
        }

        _cooldownRound = curRound;
        _loseEnergyNextTurn = true;
        SetAmount(Threshold, silent: true);
        InvokeDisplayAmountChanged();
        Flash();

        IRunState? runState = Owner.CombatState?.RunState;
        int burstDmg = 6;
        int burstWeak = 2;
        if (runState != null && Entry.TryGetContractState(runState, out ContractRunState? contracts) && contracts != null)
        {
            if (contracts.NecrosisBurstDamage > 0) burstDmg = contracts.NecrosisBurstDamage;
            if (contracts.NecrosisBurstWeak > 0) burstWeak = contracts.NecrosisBurstWeak;
        }

        await CreatureCmd.Damage(choiceContext, Owner, burstDmg, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        if (Owner.IsAlive && burstWeak > 0)
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, Owner, burstWeak, null, null);
        }
    }

    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && _loseEnergyNextTurn && Owner?.Player != null && Owner.IsAlive)
        {
            _loseEnergyNextTurn = false;
            await PlayerCmd.LoseEnergy(1m, Owner.Player);
        }
    }
}

/// <summary>
/// 自訂狀態 27（PRTS 戰術演習）：高能源石蟲・高能自爆（Amount = 死亡自爆傷害：6 或 10，可被護甲格擋）
/// </summary>
public sealed class VolatileSlugPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "VOLATILE_SLUG.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "VOLATILE_SLUG.description");
            loc.Add("Amount", Amount);
            return loc;
        }
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != Owner || Owner == null || Amount <= 0)
        {
            return;
        }

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var alivePlayers = combatState.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet).ToList();
        if (alivePlayers.Count > 0)
        {
            await CreatureCmd.Damage(choiceContext, alivePlayers, Amount, ValueProp.Unpowered, Owner);
            if (Entry.TryGetContractState(combatState.RunState, out ContractRunState? slugSt) &&
                slugSt != null && slugSt.Sami.IsAlterSigned("volatile_slug"))
            {
                foreach (Creature p in alivePlayers.Where(x => x.IsAlive))
                {
                    await PowerCmd.Apply<WeakPower>(choiceContext, p, 1, Owner, null);
                }
            }
        }
    }
}

/// <summary>
/// 自訂狀態 28（集成戰略藏品「刀舞」專屬狀態）：
/// <summary>
/// 自訂狀態 28（集成戰略藏品「刀舞」）：
/// 每回合每打出 1 張攻擊牌獲得 +1 臨時力量（回合結束時解除）；
/// 每連續打出 3 張攻擊牌獲得 +1 永久力量並額外 +10% 傷害（上限 +50%，打出非攻擊牌時重置連續計數）。
/// 顯示數值 Amount = 當前連續攻擊進度（0～2）。
/// </summary>
public sealed class BladeDancePower : ModPowerTemplate
{
    public const int DamageBonusPerTriggerPercent = 10;
    public const int MaxDamageBonusPercent = 50;

    private int _consecutiveAttacks;
    private int _tempStrengthThisTurn;
    private int _bonusDamagePercent;

    public int BonusDamagePercent => _bonusDamagePercent;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "BLADE_DANCE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "BLADE_DANCE.description");
            loc.Add("Amount", _consecutiveAttacks);
            loc.Add("TempStr", _tempStrengthThisTurn);
            loc.Add("DmgBonus", _bonusDamagePercent);
            return loc;
        }
    }

    public void ResetInitialDisplay()
    {
        _consecutiveAttacks = 0;
        _tempStrengthThisTurn = 0;
        _bonusDamagePercent = 0;
        SetAmount(0, silent: true);
        InvokeDisplayAmountChanged();
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer == Owner && Owner != null && target?.Side == CombatSide.Enemy && _bonusDamagePercent > 0 && amount > 0m)
        {
            return 1m + (_bonusDamagePercent / 100m);
        }

        return 1m;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner == null || !Owner.IsAlive || card == null || !card.IsMutable || card.Owner?.Creature != Owner)
        {
            return;
        }

        if (card.Type == CardType.Attack)
        {
            _tempStrengthThisTurn++;
            _consecutiveAttacks++;

            bool gainedPermanent = _consecutiveAttacks >= 3;
            if (gainedPermanent)
            {
                _consecutiveAttacks = 0;
                _bonusDamagePercent = Math.Min(MaxDamageBonusPercent, _bonusDamagePercent + DamageBonusPerTriggerPercent);
                Flash();
            }

            SetAmount(_consecutiveAttacks, silent: true);
            InvokeDisplayAmountChanged();

            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, gainedPermanent ? 2m : 1m, Owner, null);
        }
        else if (_consecutiveAttacks > 0)
        {
            _consecutiveAttacks = 0;
            SetAmount(0, silent: true);
            InvokeDisplayAmountChanged();
        }
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Owner == null || !Owner.IsAlive || _tempStrengthThisTurn <= 0)
        {
            return;
        }

        int toRemove = _tempStrengthThisTurn;
        _tempStrengthThisTurn = 0;
        InvokeDisplayAmountChanged();

        StrengthPower? str = Owner.GetPower<StrengthPower>();
        if (str != null)
        {
            await PowerCmd.ModifyAmount(choiceContext, str, -toRemove, Owner, null, silent: true);
        }
    }
}

/// <summary>
/// 追蹤受「尖滅測試：動力裝甲過載」標記為【高壓鎖定】的卡牌，並即時同步 NCard 紅金戰術卡牌特效。
/// </summary>
internal static class MechaLockdownCardTracker
{
    private static readonly Dictionary<ulong, HashSet<CardModel>> LockedByPlayer = new();
    private static readonly Dictionary<ulong, int> RemainingByPlayer = new();

    public static void Clear()
    {
        LockedByPlayer.Clear();
        RemainingByPlayer.Clear();
    }

    public static void SetPlayerLockedCards(ulong playerNetId, IEnumerable<CardModel> cards, int remainingPlays)
    {
        LockedByPlayer[playerNetId] = new HashSet<CardModel>(cards, ReferenceEqualityComparer.Instance);
        RemainingByPlayer[playerNetId] = Math.Max(0, remainingPlays);
        RefreshAllCardVisuals();
    }

    public static void SetPlayerRemainingPlays(ulong playerNetId, int remainingPlays)
    {
        RemainingByPlayer[playerNetId] = Math.Max(0, remainingPlays);
        RefreshAllCardVisuals();
    }

    public static bool IsLocked(CardModel? card)
    {
        if (LockedByPlayer.Count == 0 || card == null || !card.IsMutable || card.Owner == null) return false;
        return LockedByPlayer.TryGetValue(card.Owner.NetId, out HashSet<CardModel>? set) && set.Contains(card);
    }

    public static bool IsPlayerCapReached(CardModel? card)
    {
        if (RemainingByPlayer.Count == 0 || card == null || !card.IsMutable || card.Owner == null) return false;
        return RemainingByPlayer.TryGetValue(card.Owner.NetId, out int rem) && rem <= 0;
    }

    public static int GetLockedCount(ulong playerNetId) =>
        LockedByPlayer.TryGetValue(playerNetId, out HashSet<CardModel>? set) ? set.Count : 0;

    public static void RefreshAllCardVisuals()
    {
        try
        {
            SceneTree? tree = Engine.GetMainLoop() as SceneTree;
            Node? root = tree?.Root;
            if (root == null) return;
            RefreshSubtree(root);
        }
        catch { }
    }

    private static void RefreshSubtree(Node node)
    {
        if (node is NCard ncard && GodotObject.IsInstanceValid(ncard))
        {
            MechaLockdownCardVisualPatch.ApplyVisualOverlay(ncard);
        }

        int count = node.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            RefreshSubtree(node.GetChild(i));
        }
    }
}

/// <summary>
/// 自訂狀態 29（尖滅測試：動力裝甲過載・玩家側）：高壓鎖定（Amount = 本回合剩餘可打出標記牌數，上限 2 張）
/// 每回合開始將全戰鬥牌組 40% 的牌附加【高壓鎖定】卡牌特效；
/// 帶有標記的牌本回合最多打出 2 張，且每打出 1 張會使隨機 1 名存活敵人獲得【裝甲過載】（本回合攻擊 +10%）！
/// </summary>
public sealed class MechaLockdownPower : ModPowerTemplate
{
    public const int DefaultTurnCap = 2;
    public int LockPercent { get; set; } = 20;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_LOCKDOWN.title");

    public override LocString Description
    {
        get
        {
            ulong netId = Owner?.Player?.NetId ?? 0UL;
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_LOCKDOWN.description");
            loc.Add("Percent", LockPercent);
            loc.Add("Amount", Math.Max(0, Amount));
            loc.Add("Tagged", MechaLockdownCardTracker.GetLockedCount(netId));
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || Owner?.Player == null || !Owner.IsAlive)
        {
            return Task.CompletedTask;
        }

        SetAmount(DefaultTurnCap, silent: true);
        RollTurnLockedCards(Owner.Player, combatState.RoundNumber);
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public void RollTurnLockedCards(Player player, int roundNumber)
    {
        PlayerCombatState? pcs = player.PlayerCombatState;
        if (pcs == null) return;

        var allCards = new List<CardModel>();
        if (pcs.Hand?.Cards != null) allCards.AddRange(pcs.Hand.Cards);
        if (pcs.DrawPile?.Cards != null) allCards.AddRange(pcs.DrawPile.Cards);
        if (pcs.DiscardPile?.Cards != null) allCards.AddRange(pcs.DiscardPile.Cards);

        if (allCards.Count == 0)
        {
            MechaLockdownCardTracker.SetPlayerLockedCards(player.NetId, Array.Empty<CardModel>(), Amount);
            return;
        }

        int pct = Math.Clamp(LockPercent, 10, 100);
        int targetCount = Math.Clamp((int)DifficultyMath.RoundAwayFromZero(allCards.Count * (pct / 100m)), 1, allCards.Count);

        int seed = HashCode.Combine(player.NetId, roundNumber, allCards.Count, 0x4D3C);
        var rng = new Random(seed);
        var pool = new List<CardModel>(allCards);
        var chosen = new List<CardModel>(targetCount);

        for (int i = 0; i < targetCount && pool.Count > 0; i++)
        {
            int idx = rng.Next(pool.Count);
            chosen.Add(pool[idx]);
            pool.RemoveAt(idx);
        }

        MechaLockdownCardTracker.SetPlayerLockedCards(player.NetId, chosen, Amount);
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return true;
        }

        if (MechaLockdownCardTracker.IsLocked(card) && Amount <= 0)
        {
            return false;
        }

        return true;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player || !MechaLockdownCardTracker.IsLocked(card))
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();
        MechaLockdownCardTracker.SetPlayerRemainingPlays(Owner.Player.NetId, next);

        ICombatState? combatState = Owner.CombatState;
        if (combatState == null) return;

        var aliveEnemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (aliveEnemies.Count == 0) return;

        int seed = HashCode.Combine(Owner.Player.NetId, combatState.RoundNumber, next, aliveEnemies.Count, card.Id.ToString());
        Creature target = aliveEnemies[new Random(seed).Next(aliveEnemies.Count)];
        await PowerCmd.Apply<MechaOverloadPower>(choiceContext, target, 1, Owner, null);
    }
}

/// <summary>
/// 自訂狀態 30（尖滅測試：動力裝甲過載・敵方側）：裝甲過載（Amount = 層數，每層本回合傷害 +10%）
/// 玩家每打出 1 張【高壓鎖定】牌即隨機賦予敵人 1 層，於敵方回合結束自動解除！
/// </summary>
public sealed class MechaOverloadPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_OVERLOAD.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "MECHA_OVERLOAD.description");
            loc.Add("Amount", Amount);
            loc.Add("Percent", Amount * 10);
            return loc;
        }
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Amount <= 0 || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        return 1m + (Amount * 0.10m);
    }

    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy && Owner != null)
        {
            await PowerCmd.Remove(this);
        }
    }
}

/// <summary>
/// 為受【高壓鎖定】標記的卡牌加上 Nano Banana 專屬紅金戰術準星發光外框與頂端徽章特效。
/// </summary>
[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class MechaLockdownCardVisualPatch
{
    private const string VfxNodeName = "ActDiffMechaLockVfx";
    private static Shader? _lockAuraShader;

    private static Shader GetLockAuraShader()
    {
        if (_lockAuraShader != null) return _lockAuraShader;
        _lockAuraShader = new Shader
        {
            Code = """
shader_type canvas_item;
render_mode blend_add;

uniform vec4 tint_color : source_color = vec4(1.0, 0.95, 0.90, 1.0);
uniform float pulse_speed = 3.2;

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    float pulse = 0.82 + 0.24 * sin(TIME * pulse_speed);
    COLOR = vec4(tex.rgb * tint_color.rgb * pulse, clamp(tex.a * tint_color.a, 0.0, 1.0));
}
"""
        };
        return _lockAuraShader;
    }

    private static void Postfix(NCard __instance)
    {
        ApplyVisualOverlay(__instance);
    }

    internal static void ApplyVisualOverlay(NCard cardNode)
    {
        if (!GodotObject.IsInstanceValid(cardNode)) return;

        CardModel? model = cardNode.Model;
        bool locked = model is { IsMutable: true } && MechaLockdownCardTracker.IsLocked(model);
        Control? existing = cardNode.GetNodeOrNull<Control>(VfxNodeName);

        if (!locked)
        {
            if (existing != null) existing.Visible = false;
            return;
        }

        bool capReached = MechaLockdownCardTracker.IsPlayerCapReached(model);
        if (existing == null)
        {
            existing = CreateVfxOverlay();
            cardNode.AddChild(existing);
        }

        existing.Visible = true;
        existing.MoveToFront();

        PanelContainer? dimOverlay = existing.GetNodeOrNull<PanelContainer>("LockDim");
        TextureRect? frameTex = existing.GetNodeOrNull<TextureRect>("LockAuraTex");
        Label? badge = existing.GetNodeOrNull<Label>("LockBadge/LockBadgeText");
        PanelContainer? badgeBox = existing.GetNodeOrNull<PanelContainer>("LockBadge");

        if (dimOverlay != null)
        {
            dimOverlay.Visible = capReached;
        }

        if (frameTex != null)
        {
            Texture2D? tex = TacticalAssetLoader.LoadTexture("sami/vfx_card_lockdown.png");
            frameTex.Texture = tex;
            frameTex.Visible = tex != null;
            if (frameTex.Material is ShaderMaterial mat)
            {
                mat.SetShaderParameter("tint_color", capReached
                    ? new Color(1.30f, 0.42f, 0.42f, 1.0f)
                    : new Color(1.12f, 0.98f, 0.90f, 0.96f));
                mat.SetShaderParameter("pulse_speed", capReached ? 5.2f : 2.8f);
            }
        }

        if (badgeBox != null)
        {
            badgeBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = capReached ? new Color(0.45f, 0.05f, 0.08f, 0.96f) : new Color(0.14f, 0.05f, 0.06f, 0.94f),
                BorderColor = capReached ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                CornerRadiusTopLeft = 5,
                CornerRadiusTopRight = 5,
                CornerRadiusBottomLeft = 5,
                CornerRadiusBottomRight = 5
            });
        }

        if (badge != null)
        {
            badge.Text = capReached ? "⛔ 高壓鎖定 (已滿 2/2)" : "⚡ 高壓鎖定 · 打出疊過載";
            badge.AddThemeColorOverride("font_color", capReached ? TacticalTheme.CrimsonBright : TacticalTheme.GoldBright);
        }
    }

    private static Control CreateVfxOverlay()
    {
        var root = new Control
        {
            Name = VfxNodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 12
        };

        // 達上限時的微暗警示遮罩
        var dim = new PanelContainer
        {
            Name = "LockDim",
            Position = new Vector2(-152f, -214f),
            Size = new Vector2(304f, 428f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        dim.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.28f, 0.03f, 0.05f, 0.34f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14
        });
        root.AddChild(dim);

        // Nano Banana 紅金戰術高壓鎖定外框（Additive 發光脈動）
        var mat = new ShaderMaterial { Shader = GetLockAuraShader() };
        var auraTex = new TextureRect
        {
            Name = "LockAuraTex",
            Position = new Vector2(-164f, -226f),
            Size = new Vector2(328f, 452f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Material = mat,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.AddChild(auraTex);

        var badge = new PanelContainer
        {
            Name = "LockBadge",
            Position = new Vector2(-118f, -236f),
            Size = new Vector2(236f, 28f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var badgeLbl = new Label
        {
            Name = "LockBadgeText",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        badgeLbl.AddThemeFontSizeOverride("font_size", 15);
        badge.AddChild(badgeLbl);
        root.AddChild(badge);

        return root;
    }
}

/// <summary>
/// 追蹤 AttackCommand 執行期，讓連擊過載多段攻擊在傷害計算期間套用 70% 單段縮放。
/// </summary>
[HarmonyPatch(typeof(AttackCommand), "ExecuteInternal")]
internal static class AttackCommandOverloadPatch
{
    private static void Prefix(AttackCommand __instance)
    {
        MultiHitOverloadTracker.PushCommand(__instance);
    }

    private static void Finalizer(AttackCommand __instance)
    {
        MultiHitOverloadTracker.PopCommand(__instance);
    }
}

/// <summary>
/// 多人「獵殺標記」隊友傳盾機制：
/// 當場上有玩家帶有【獵殺標記】時，未標記的存活隊友獲得護甲會自動轉移並疊加到被集火的目標身上！
/// </summary>
[HarmonyPatch(
    typeof(CreatureCmd),
    nameof(CreatureCmd.GainBlock),
    [typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool)])]
internal static class TeammateBlockTransferPatch
{
    private static void Prefix(ref Creature creature, decimal amount)
    {
        if (creature == null || !creature.IsPlayer || creature.IsPet || !creature.IsAlive || amount <= 0m)
        {
            return;
        }

        ICombatState? combatState = creature.CombatState;
        if (combatState == null || combatState.PlayerCreatures.Count < 2)
        {
            return;
        }

        if (creature.GetPower<HuntedTargetPower>() != null)
        {
            return;
        }

        Creature? huntedTarget = combatState.PlayerCreatures
            .FirstOrDefault(c => c.IsAlive && c.GetPower<HuntedTargetPower>() != null);

        if (huntedTarget != null && huntedTarget != creature)
        {
            creature = huntedTarget;
        }
    }
}

/// <summary>
/// 環境：低能見度 III — 隱藏所有敵方行動意圖（替換為原生 UnknownIntent '?'）。
/// </summary>
[HarmonyPatch(typeof(NIntent), nameof(NIntent.UpdateIntent))]
internal static class LowVisibilityIntentPatch
{
    private static readonly UnknownIntent SharedUnknownIntent = new();

    private static void Prefix(ref AbstractIntent intent, Creature owner)
    {
        if (owner == null || owner.Side != CombatSide.Enemy)
        {
            return;
        }

        IRunState? runState = owner.CombatState?.RunState;
        if (runState == null)
        {
            return;
        }

        if (Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts is { HideEnemyIntents: true })
        {
            intent = SharedUnknownIntent;
        }
    }
}

/// <summary>
/// 同步敵方多段攻擊的圖標標籤（4x4）、總傷判定與懸停說明文字（造成 4 點傷害 4 次）。
/// </summary>
[HarmonyPatch(typeof(MultiAttackIntent))]
internal static class MultiAttackIntentSyncPatch
{
    [HarmonyPatch(nameof(MultiAttackIntent.GetTotalDamage))]
    [HarmonyPostfix]
    private static void GetTotalDamagePostfix(
        MultiAttackIntent __instance,
        IEnumerable<Creature> targets,
        Creature owner,
        ref int __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = owner.GetPowerAmount<MultiHitOverloadPower>();
        if (bonusHits <= 0)
        {
            return;
        }

        int single = __instance.GetSingleDamage(targets, owner);
        __result = single * (__instance.Repeats + bonusHits);
    }

    [HarmonyPatch(nameof(MultiAttackIntent.GetIntentLabel))]
    [HarmonyPostfix]
    private static void GetIntentLabelPostfix(
        MultiAttackIntent __instance,
        Creature owner,
        ref LocString __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = owner.GetPowerAmount<MultiHitOverloadPower>();
        if (bonusHits <= 0)
        {
            return;
        }

        __result.Add("Repeat", __instance.Repeats + bonusHits);
    }
}

[HarmonyPatch(typeof(AttackIntent), nameof(AttackIntent.GetSingleDamage))]
internal static class MultiHitIntentSingleDamagePreviewPatch
{
    private static void Prefix(AttackIntent __instance, Creature owner, out bool __state)
    {
        __state = __instance is MultiAttackIntent &&
                  __instance.Repeats > 1 &&
                  owner != null &&
                  owner.GetPowerAmount<MultiHitOverloadPower>() > 0;
        if (__state)
        {
            MultiHitOverloadTracker.PushPreview(owner!);
        }
    }

    private static void Finalizer(Creature owner, bool __state)
    {
        if (__state && owner != null)
        {
            MultiHitOverloadTracker.PopPreview(owner);
        }
    }
}

[HarmonyPatch(typeof(AttackIntent), "GetIntentDescription")]
internal static class AttackIntentDescriptionSyncPatch
{
    private static void Postfix(
        AttackIntent __instance,
        Creature owner,
        ref LocString __result)
    {
        if (__instance.Repeats <= 1 || owner == null)
        {
            return;
        }

        int bonusHits = owner.GetPowerAmount<MultiHitOverloadPower>();
        if (bonusHits <= 0)
        {
            return;
        }

        __result.Add("Repeat", __instance.Repeats + bonusHits);
    }
}

/// <summary>
/// 自在：破桎而出 — 當持有者場上存在其他存活敵方友軍時，在怪物頭頂意圖列額外附加原生護甲意圖（DefendIntent），
/// 提示玩家本回合會為全體存活友軍施加 15 × 玩家人數 護甲，且完全不干擾怪物原有行動狀態機。
/// </summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature.UpdateIntent))]
internal static class ApexZizaiAllyDefendIntentPatch
{
    private static readonly DefendIntent SharedAllyDefendIntent = new();

    private static void Postfix(NCreature __instance, IEnumerable<Creature> targets)
    {
        if (!GodotObject.IsInstanceValid(__instance) ||
            __instance.Entity == null ||
            !__instance.Entity.IsAlive ||
            __instance.Entity.Monster == null ||
            __instance.IntentContainer == null)
        {
            return;
        }

        if (__instance.Entity.GetPower<ApexZizaiPower>() == null ||
            !ApexZizaiPower.HasLivingEnemyAllies(__instance.Entity))
        {
            return;
        }

        IReadOnlyList<AbstractIntent>? intents = __instance.Entity.Monster.NextMove?.Intents;
        if (intents != null && intents.Any(i => i is DefendIntent))
        {
            return;
        }

        try
        {
            float phase = (float)__instance.GetHashCode() * 0.01f + (__instance.IntentContainer.GetChildCount() * 0.3f);
            NIntent extraIntent = NIntent.Create(phase);
            __instance.IntentContainer.AddChild(extraIntent);
            extraIntent.UpdateIntent(SharedAllyDefendIntent, targets, __instance.Entity);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] ApexZizai ally defend intent overlay failed: {ex.Message}");
        }
    }
}

/// <summary>
/// 自訂狀態 31（多人專屬・協同：火力輪換）：Amount = 1 表示本回合「主攻手」，0 表示「支援位」。
/// 主攻手攻擊傷害提升（絕境模式下屏蔽正面增傷），其餘支援位攻擊傷害降低，每回合輪換！
/// </summary>
public sealed class FireRotationPower : ModPowerTemplate
{
    public override PowerType Type => Amount > 0 ? PowerType.Buff : PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_ROTATION.title");

    public override LocString Description
    {
        get
        {
            decimal bonus = 0.25m;
            decimal penalty = 0.30m;
            bool abyss = false;
            IRunState? rs = Owner?.CombatState?.RunState;
            if (rs != null && Entry.TryGetContractState(rs, out ContractRunState? contracts) && contracts != null)
            {
                bonus = contracts.FireRotationPrimaryBonus;
                penalty = contracts.FireRotationSupportPenalty;
                abyss = contracts.AbyssModeActive;
            }

            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "FIRE_ROTATION.description");
            loc.Add("Role", Amount > 0
                ? (abyss ? "主攻手（絕境模式無增傷，維持 100% 輸出）" : $"主攻手（攻擊 +{(int)(bonus * 100m)}%）")
                : $"支援位（攻擊 -{(int)(penalty * 100m)}%）");
            return loc;
        }
    }

    public void SetPrimaryRole(bool isPrimary)
    {
        SetAmount(isPrimary ? 1 : 0, silent: true);
        InvokeDisplayAmountChanged();
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner == null || target?.Side != CombatSide.Enemy || amount <= 0m)
        {
            return 1m;
        }

        if (!props.HasFlag(ValueProp.Move) || props.HasFlag(ValueProp.Unblockable))
        {
            return 1m;
        }

        IRunState? rs = Owner.CombatState?.RunState;
        if (rs == null || !Entry.TryGetContractState(rs, out ContractRunState? contracts) || contracts == null)
        {
            return 1m;
        }

        if (Amount > 0)
        {
            return contracts.AbyssModeActive ? 1m : 1m + contracts.FireRotationPrimaryBonus;
        }

        return Math.Max(0.20m, 1m - contracts.FireRotationSupportPenalty);
    }
}

/// <summary>
/// 自訂狀態 32（多人專屬・協同：資源統籌）：Amount = 本回合剩餘可出牌張數（6 或 5 張）。
/// 打滿上限後禁止再出牌，並立刻觸發接力補給：其餘存活隊友各回 +1 能量並抽 1 張牌（絕境模式關閉正收益）。
/// </summary>
public sealed class SharedLogisticsPower : ModPowerTemplate
{
    public int TurnCardCap { get; set; } = 6;
    private bool _relayedThisTurn;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SHARED_LOGISTICS.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SHARED_LOGISTICS.description");
            loc.Add("Amount", Math.Max(0, Amount));
            loc.Add("Cap", TurnCardCap);
            return loc;
        }
    }

    public override Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && Owner != null && Owner.IsAlive)
        {
            _relayedThisTurn = false;
            SetAmount(TurnCardCap, silent: true);
            InvokeDisplayAmountChanged();
        }

        return Task.CompletedTask;
    }

    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return true;
        }

        return Amount > 0;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (Owner?.Player == null || card == null || !card.IsMutable || card.Owner != Owner.Player)
        {
            return;
        }

        int next = Math.Max(0, Amount - 1);
        SetAmount(next, silent: true);
        InvokeDisplayAmountChanged();

        if (next == 0 && !_relayedThisTurn)
        {
            _relayedThisTurn = true;
            ICombatState? cs = Owner.CombatState;
            IRunState? rs = cs?.RunState;
            if (cs == null || rs == null || CustomPowerHelpers.IsAbyssModeActive(rs))
            {
                return;
            }

            Flash();
            List<Player> teammates = cs.Players
                .Where(p => p != Owner.Player && p.Creature.IsAlive)
                .OrderBy(p => p.NetId)
                .ToList();
            foreach (Player mate in teammates)
            {
                await PlayerCmd.GainEnergy(1m, mate);
                await CardPileCmd.Draw(choiceContext, 1m, mate);
            }
        }
    }
}

/// <summary>
/// 多人專屬・協同：通訊干擾 — 隊友主動結束回合時，令其餘尚未結束回合的存活隊友立刻抽 1 張牌（Lv.2 外加全隊 +6 護甲）。
/// </summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetReadyToEndTurn))]
internal static class CommsJamRelayPatch
{
    private static readonly HashSet<ulong> TriggeredThisTurn = [];
    private static int _trackedRound = -1;

    public static void Reset()
    {
        TriggeredThisTurn.Clear();
        _trackedRound = -1;
    }

    private static void Postfix(CombatManager __instance, Player player)
    {
        if (player == null || !player.Creature.IsAlive) return;
        ICombatState? cs = player.Creature.CombatState;
        IRunState? rs = cs?.RunState;
        if (cs == null || rs == null || cs.Players.Count < 2) return;

        if (!Entry.TryGetContractState(rs, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.AbyssModeActive ||
            contracts.CommsJamRelayDraw <= 0)
        {
            return;
        }

        if (_trackedRound != cs.RoundNumber)
        {
            _trackedRound = cs.RoundNumber;
            TriggeredThisTurn.Clear();
        }

        if (!TriggeredThisTurn.Add(player.NetId))
        {
            return;
        }

        List<Player> waitingTeammates = cs.Players
            .Where(p => p != player && p.Creature.IsAlive && !__instance.IsPlayerReadyToEndTurn(p))
            .OrderBy(p => p.NetId)
            .ToList();

        if (waitingTeammates.Count == 0)
        {
            return;
        }

        int drawCount = contracts.CommsJamRelayDraw;
        int bonusBlock = contracts.CommsJamRelayBlock;
        List<Creature> livingAllies = cs.PlayerCreatures.Where(c => c.IsAlive && !c.IsPet).ToList();

        _ = ExecuteRelayAsync(waitingTeammates, livingAllies, drawCount, bonusBlock);
    }

    private static async Task ExecuteRelayAsync(
        List<Player> waitingTeammates,
        List<Creature> livingAllies,
        int drawCount,
        int bonusBlock)
    {
        try
        {
            var ctx = new BlockingPlayerChoiceContext();
            foreach (Player mate in waitingTeammates)
            {
                if (mate.Creature.IsAlive)
                {
                    await CardPileCmd.Draw(ctx, drawCount, mate);
                }
            }

            if (bonusBlock > 0)
            {
                foreach (Creature ally in livingAllies)
                {
                    if (ally.IsAlive)
                    {
                        await CreatureCmd.GainBlock(ally, bonusBlock, ValueProp.Unpowered, null, fast: true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] CommsJamRelay failed: {ex.Message}");
        }
    }
}
