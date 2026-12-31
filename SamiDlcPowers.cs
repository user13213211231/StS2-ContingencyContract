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
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;

namespace ActDifficultyScaler;

/// <summary>
/// 追蹤薩米 DLC 戰鬥內「【國度】污染手牌」與「【去量化】全牌組費用漂移牌」（僅記錄實例參考，絕不碰 Canonical 卡）。
/// </summary>
internal static class SamiCardEffectTracker
{
    private static readonly Dictionary<ulong, HashSet<CardModel>> DominionCardsByPlayer = new();
    private static readonly HashSet<CardModel> DominionCardSet = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<ulong, HashSet<CardModel>> NurseryCardsByPlayer = new();
    private static readonly HashSet<CardModel> NurseryCardSet = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<CardModel> NurseryImmuneSet = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<CardModel> DequantRaisedCards = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<CardModel> DequantLoweredCards = new(ReferenceEqualityComparer.Instance);

    public static void Clear()
    {
        DominionCardsByPlayer.Clear();
        DominionCardSet.Clear();
        NurseryCardsByPlayer.Clear();
        NurseryCardSet.Clear();
        NurseryImmuneSet.Clear();
        DequantRaisedCards.Clear();
        DequantLoweredCards.Clear();
    }

    public static void ClearDominionForPlayer(ulong netId)
    {
        if (DominionCardsByPlayer.TryGetValue(netId, out HashSet<CardModel>? set))
        {
            foreach (CardModel c in set) DominionCardSet.Remove(c);
            set.Clear();
        }
    }

    public static void ClearNurseryForPlayer(ulong netId)
    {
        if (NurseryCardsByPlayer.TryGetValue(netId, out HashSet<CardModel>? set))
        {
            foreach (CardModel c in set) NurseryCardSet.Remove(c);
            set.Clear();
        }
    }

    public static void ClearDequantForPlayer(ulong netId)
    {
        DequantRaisedCards.RemoveWhere(c => c == null || !c.IsMutable || c.Owner?.NetId == netId);
        DequantLoweredCards.RemoveWhere(c => c == null || !c.IsMutable || c.Owner?.NetId == netId);
    }

    public static void MarkDominionCards(Player player, IEnumerable<CardModel> cards)
    {
        ClearDominionForPlayer(player.NetId);
        var set = new HashSet<CardModel>(ReferenceEqualityComparer.Instance);
        foreach (CardModel c in cards)
        {
            if (c != null && c.IsMutable)
            {
                set.Add(c);
                DominionCardSet.Add(c);
            }
        }
        DominionCardsByPlayer[player.NetId] = set;
    }

    public static void MarkNurseryCards(Player player, IEnumerable<CardModel> cards)
    {
        ClearNurseryForPlayer(player.NetId);
        var set = new HashSet<CardModel>(ReferenceEqualityComparer.Instance);
        foreach (CardModel c in cards)
        {
            if (c != null && c.IsMutable && !NurseryImmuneSet.Contains(c))
            {
                set.Add(c);
                NurseryCardSet.Add(c);
            }
        }
        NurseryCardsByPlayer[player.NetId] = set;
    }

    public static void RemoveNurseryFromCard(CardModel? card)
    {
        if (card == null) return;
        NurseryCardSet.Remove(card);
        if (card.IsMutable && card.Owner != null &&
            NurseryCardsByPlayer.TryGetValue(card.Owner.NetId, out HashSet<CardModel>? set))
        {
            set.Remove(card);
        }
    }

    public static void MarkNurseryImmune(IEnumerable<CardModel> cards)
    {
        foreach (CardModel c in cards)
        {
            if (c == null || !c.IsMutable) continue;
            NurseryImmuneSet.Add(c);
            RemoveNurseryFromCard(c);
        }
    }

    public static bool IsNurseryImmune(CardModel? card) =>
        card != null && card.IsMutable && NurseryImmuneSet.Contains(card);

    public static bool IsNurseryCard(CardModel? card) =>
        card != null && card.IsMutable && NurseryCardSet.Contains(card);

    public static int GetRemainingNurseryCountInHand(Player player)
    {
        if (!NurseryCardsByPlayer.TryGetValue(player.NetId, out HashSet<CardModel>? set) || set.Count == 0)
        {
            return 0;
        }

        IReadOnlyList<CardModel>? hand = player.PlayerCombatState?.Hand.Cards;
        if (hand == null) return 0;
        int count = 0;
        foreach (CardModel c in hand)
        {
            if (set.Contains(c)) count++;
        }
        return count;
    }

    public static bool IsDominionCard(CardModel? card) =>
        card != null && card.IsMutable && DominionCardSet.Contains(card);

    public static bool IsDequantRaised(CardModel? card) =>
        card != null && card.IsMutable && DequantRaisedCards.Contains(card);

    public static bool IsDequantLowered(CardModel? card) =>
        card != null && card.IsMutable && DequantLoweredCards.Contains(card);

    public static void MarkDequant(CardModel card, bool raised)
    {
        if (card == null || !card.IsMutable) return;
        if (raised) DequantRaisedCards.Add(card);
        else DequantLoweredCards.Add(card);
    }
}

/// <summary>
/// 幫被【國度】或【去量化】影響的實例卡牌掛載 Nano Banana 專屬動態發光外框 VFX ＋ 著色器脈動與頂端狀態徽章
/// （嚴格檢查 card.IsMutable，絕不觸碰 Canonical 卡）。
/// </summary>
[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class SamiCardVisualPatch
{
    private const string VfxNodeName = "ActDiffSamiCardVfx";

    private static Shader? _cardAuraShader;

    private static Shader GetCardAuraShader()
    {
        if (_cardAuraShader != null) return _cardAuraShader;
        _cardAuraShader = new Shader
        {
            Code = """
shader_type canvas_item;
render_mode blend_add;

uniform vec4 tint_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float pulse_speed = 2.6;
uniform float glitch_strength = 0.0;

void fragment() {
    vec2 uv = UV;
    if (glitch_strength > 0.001) {
        float band = step(0.86, fract(sin(floor(uv.y * 28.0) * 12.9898 + floor(TIME * 7.0) * 78.233) * 43758.5453));
        uv.x += (band * 2.0 - 1.0) * 0.012 * glitch_strength * sin(TIME * 19.0);
    }
    vec4 tex = texture(TEXTURE, clamp(uv, vec2(0.0), vec2(1.0)));
    float wave = 0.84 + 0.24 * sin(TIME * pulse_speed + uv.y * 4.5 + uv.x * 2.0);
    vec3 col = tex.rgb * tint_color.rgb * wave;
    float a = clamp(tex.a * tint_color.a * (0.86 + 0.14 * sin(TIME * pulse_speed)), 0.0, 1.0);
    COLOR = vec4(col, a);
}
"""
        };
        return _cardAuraShader;
    }

    private static void Postfix(NCard __instance)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(__instance)) return;
            CardModel? card = __instance.Model;
            Control? existing = __instance.GetNodeOrNull<Control>(VfxNodeName);

            bool nursery = card is { IsMutable: true } && SamiCardEffectTracker.IsNurseryCard(card);
            bool dom = card is { IsMutable: true } && SamiCardEffectTracker.IsDominionCard(card);
            bool dqUp = card is { IsMutable: true } && SamiCardEffectTracker.IsDequantRaised(card);

            if (!nursery && !dom && !dqUp)
            {
                if (existing != null && GodotObject.IsInstanceValid(existing))
                {
                    existing.Visible = false;
                }
                return;
            }

            if (existing == null || !GodotObject.IsInstanceValid(existing))
            {
                existing = CreateSamiVfxOverlay();
                __instance.AddChild(existing);
            }

            existing.Visible = true;
            existing.MoveToFront();

            TextureRect? frameRect = existing.GetNodeOrNull<TextureRect>("AuraFrame");
            PanelContainer? badgeBox = existing.GetNodeOrNull<PanelContainer>("SamiBadge");
            Label? badgeLbl = existing.GetNodeOrNull<Label>("SamiBadge/SamiBadgeText");

            string texFile = (nursery || dom) ? "sami/vfx_card_dominion.png" : "sami/vfx_card_dequant.png";
            Color tint = nursery
                ? new Color(1.32f, 0.56f, 1.18f, 1.00f)
                : (dom ? new Color(1.12f, 0.96f, 1.25f, 0.98f) : new Color(1.22f, 0.72f, 1.10f, 0.98f));
            Color borderCol = nursery
                ? SamiUiPalette.CollapseDeep
                : (dom ? SamiUiPalette.CollapseViolet : SamiUiPalette.IceCyan);

            if (frameRect != null)
            {
                Texture2D? tex = TacticalAssetLoader.LoadTexture(texFile);
                frameRect.Texture = tex;
                frameRect.Visible = tex != null;
                if (frameRect.Material is ShaderMaterial mat)
                {
                    mat.SetShaderParameter("tint_color", tint);
                    mat.SetShaderParameter("pulse_speed", nursery ? 3.5f : (dom ? 2.8f : 3.2f));
                    mat.SetShaderParameter("glitch_strength", nursery ? 0.65f : (dqUp ? 0.90f : 0.30f));
                }
            }

            if (badgeBox != null)
            {
                bool hasLock = card != null && MechaLockdownCardTracker.IsLocked(card);
                badgeBox.Position = hasLock ? new Vector2(-132f, -268f) : new Vector2(-132f, -236f);
                badgeBox.Size = new Vector2(264f, 28f);
                badgeBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = nursery
                        ? new Color(0.24f, 0.04f, 0.18f, 0.96f)
                        : (dom ? new Color(0.11f, 0.04f, 0.22f, 0.95f) : new Color(0.18f, 0.05f, 0.16f, 0.95f)),
                    BorderColor = borderCol,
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

            if (badgeLbl != null)
            {
                badgeLbl.Text = nursery
                    ? "🌿 苗圃污染 · 打出疊傷/留手增傷"
                    : (dom ? "❄️ 國度污染 · 攻防降低" : "⚡ 去量化 · 費用 +1");
                badgeLbl.AddThemeColorOverride("font_color", nursery
                    ? new Color(1.0f, 0.72f, 0.92f)
                    : (dom ? new Color(0.88f, 0.72f, 1.0f) : new Color(1.0f, 0.74f, 0.88f)));
            }
        }
        catch
        {
            // 視覺特效不應中斷原版卡牌刷新
        }
    }

    private static Control CreateSamiVfxOverlay()
    {
        var root = new Control
        {
            Name = VfxNodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 13
        };

        var mat = new ShaderMaterial { Shader = GetCardAuraShader() };
        var frameRect = new TextureRect
        {
            Name = "AuraFrame",
            Position = new Vector2(-166f, -228f),
            Size = new Vector2(332f, 456f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Material = mat,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.AddChild(frameRect);

        var badge = new PanelContainer
        {
            Name = "SamiBadge",
            Position = new Vector2(-126f, -236f),
            Size = new Vector2(252f, 28f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var badgeLbl = new Label
        {
            Name = "SamiBadgeText",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        badgeLbl.AddThemeFontSizeOverride("font_size", 14);
        badge.AddChild(badgeLbl);
        root.AddChild(badge);

        return root;
    }
}

/// <summary>
/// 薩米終極協議 1：薩米的意志・巍峨銀凇（Amount = 1 常規 / 2 異格永恆冰穹）。
/// 常規：半血觸發 1 次 2 回合 45% 減傷冰壁，崩解強制暈眩 1 回合＋2 易傷。
/// 異格（機制變化）：66% 與 33% 血量各自觸發 1 次 2 回合 55% 減傷雙階段冰穹，每回合 +2 寒冷；每次崩解皆強制暈眩 1 回合＋3 易傷（不受絕境抹除）！
/// </summary>
public sealed class SamiWillIceWallPower : ModPowerTemplate
{
    private bool _phase1Triggered;
    private bool _phase2Triggered;
    private int _iceWallTurnsRemaining;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private bool IsAlter => Amount >= 2;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_ICEWALL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_ICEWALL.description");
            string stateTxt = _iceWallTurnsRemaining > 0
                ? $"【{(IsAlter ? "永恆冰穹" : "冰壁形態")}：剩 {_iceWallTurnsRemaining} 回合】"
                : (IsAlter
                    ? (!_phase1Triggered ? "【異格雙階段：待 66% / 33%】" : (!_phase2Triggered ? "【異格二階段：待 33%】" : "【雙冰穹已崩解】"))
                    : (_phase1Triggered ? "【冰壁已崩解】" : "【待觸發：<50% HP】"));
            loc.Add("State", stateTxt);
            loc.Add("Reduct", IsAlter ? 55 : 45);
            loc.Add("Turns", 2);
            loc.Add("Cold", IsAlter ? 2 : 1);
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
        if (_iceWallTurnsRemaining <= 0) return 1m;
        if (target == Owner)
        {
            return IsAlter ? 0.45m : 0.55m;
        }

        if (dealer == Owner && props.HasFlag(ValueProp.Move))
        {
            return IsAlter ? 1.25m : 1.20m;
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
        if (target != Owner || !Owner.IsAlive || Owner.MaxHp <= 0) return;
        int players = Math.Max(1, Owner.CombatState?.Players.Count ?? 1);

        if (!IsAlter)
        {
            if (!_phase1Triggered && Owner.CurrentHp * 2 <= Owner.MaxHp)
            {
                _phase1Triggered = true;
                _iceWallTurnsRemaining = 2;
                Flash();
                await CreatureCmd.GainBlock(Owner, 15 * players, ValueProp.Unpowered, null);
            }
            return;
        }

        // 異格「永恆冰穹」：66% 與 33% 血量雙階段觸發！
        if (!_phase1Triggered && Owner.CurrentHp * 3 <= Owner.MaxHp * 2)
        {
            _phase1Triggered = true;
            _iceWallTurnsRemaining = 2;
            Flash();
            await CreatureCmd.GainBlock(Owner, 20 * players, ValueProp.Unpowered, null);
        }
        else if (!_phase2Triggered && _iceWallTurnsRemaining <= 0 && Owner.CurrentHp * 3 <= Owner.MaxHp)
        {
            _phase2Triggered = true;
            _iceWallTurnsRemaining = 2;
            Flash();
            await CreatureCmd.GainBlock(Owner, 24 * players, ValueProp.Unpowered, null);
        }
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || !Owner.IsAlive) return;
        ICombatState? combat = Owner.CombatState;
        if (combat == null) return;

        // 每回合結束對所有存活玩家降下冰凌寒冷
        int coldAmt = IsAlter ? 2 : 1;
        foreach (Player p in combat.Players)
        {
            if (p.Creature.IsAlive)
            {
                await PowerCmd.Apply<ChillPower>(choiceContext, p.Creature, coldAmt, Owner, null);
            }
        }

        if (_iceWallTurnsRemaining > 0)
        {
            _iceWallTurnsRemaining--;
            if (_iceWallTurnsRemaining <= 0)
            {
                // 冰壁崩解：強制暈眩 1 回合＋易傷（絕不因絕境協議取消正收益而被抹除！）
                Flash();
                await CreatureCmd.Stun(Owner);
                await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, IsAlter ? 3 : 2, Owner, null);
            }
        }
    }
}

/// <summary>
/// 薩米終極協議 2：「木裂」埃克提爾尼爾・薩米之熵（Amount = 1 常規 / 2 異格終焉樹痕）。
/// 常規：未帶有負面狀態時每回合結束 +2 力量；掛 Debuff 阻斷並降傷 20%；破甲附加 1 寒冷。
/// 異格（機制變化）：每 2 回合自動淨化自身 1 層負面狀態，且累計受擊達 4+(人數-1)×2 次立刻獲 15×人數 樹痕護甲！
/// </summary>
public sealed class SamiEntropyTreeScarPower : ModPowerTemplate
{
    private int _alterHitsCounter;
    private int _turnCounter;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    private bool IsAlter => Amount >= 2;

    private bool HasAnyDebuff => Owner.Powers.Any(p => p.Type == PowerType.Debuff && p.Amount > 0);

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_ENTROPY.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_ENTROPY.description");
            loc.Add("StrGain", IsAlter ? 3 : 2);
            loc.Add("Cold", IsAlter ? 2 : 1);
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
        if (dealer == Owner && props.HasFlag(ValueProp.Move) && HasAnyDebuff)
        {
            return 0.80m;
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
        if (!IsAlter || target != Owner || !Owner.IsAlive || result.TotalDamage <= 0) return;
        int players = Math.Max(1, Owner.CombatState?.Players.Count ?? 1);
        int thresh = SamiCollapseEngine.GetEntropyAlterHitThreshold(players);
        _alterHitsCounter++;
        if (_alterHitsCounter >= thresh)
        {
            _alterHitsCounter -= thresh;
            Flash();
            await CreatureCmd.GainBlock(Owner, 15 * players, ValueProp.Unpowered, null);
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
        if (dealer != Owner || !target.IsPlayer || target.IsPet || result.UnblockedDamage <= 0) return;
        await PowerCmd.Apply<ChillPower>(choiceContext, target, IsAlter ? 2 : 1, Owner, null);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || !Owner.IsAlive) return;
        _turnCounter++;

        // 異格「終焉樹痕」：每 2 回合自動淨化 1 層自身負面狀態！
        if (IsAlter && _turnCounter % 2 == 0)
        {
            PowerModel? debuff = Owner.Powers.FirstOrDefault(p => p.Type == PowerType.Debuff && p.Amount > 0);
            if (debuff != null)
            {
                Flash();
                if (debuff.Amount > 1) await PowerCmd.Decrement(debuff);
                else await PowerCmd.Remove(debuff);
            }
        }

        if (!HasAnyDebuff)
        {
            Flash();
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, IsAlter ? 3 : 2, Owner, null);
        }
    }
}

/// <summary>
/// 玩家側【苗圃污染值】狀態（由克雷松強化國度污染卡牌打出時累積）：
/// 每回合結束時對持有者造成「層數 × 1（一般）／ × 2（異格）」點可格擋傷害；
/// 擊破克雷松維度障壁或打出【空間穩定裝置】時皆可使層數立刻減半！
/// </summary>
public sealed class SamiNurseryPollutionPower : ModPowerTemplate
{
    public bool IsAlterMode { get; set; }

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_NURSERY_POLLUTION.title");

    public override LocString Description
    {
        get
        {
            int mult = IsAlterMode ? 2 : 1;
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_NURSERY_POLLUTION.description");
            loc.Add("Mult", mult);
            loc.Add("Damage", Math.Max(0, Amount) * mult);
            return loc;
        }
    }

    public async Task HalveStacksAsync()
    {
        if (Amount <= 0) return;
        Flash();
        int next = Amount / 2; // 1 -> 0, 2 -> 1, 3 -> 1, 4 -> 2
        if (next <= 0)
        {
            await PowerCmd.Remove(this);
        }
        else
        {
            SetAmount(next);
            InvokeDisplayAmountChanged();
        }
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Owner.IsAlive || Amount <= 0) return;
        int dmg = Amount * (IsAlterMode ? 2 : 1);
        if (dmg > 0)
        {
            Flash();
            await CreatureCmd.Damage(choiceContext, Owner, dmg, ValueProp.Unpowered, null, null);
        }
    }
}

/// <summary>
/// 薩米 DLC 結局 3：無垠回蕩克雷松・園丁（一般） ／ 【異格】維度哨兵（還原方舟高難哨兵與苗圃污染機制！）。
/// • 障壁層數強化並依人數縮放：一般 5+(人數-1)×3 層（-70% 攻擊傷）；異格 7+(人數-1)×4 層（-90% 近乎無敵）。
/// • 【苗圃】強化版國度污染：每回合抽牌後直接污染每位玩家手中 2 張（異格 3 張）非免疫手牌：
///   - 打出苗圃牌：該牌傷害與格擋 -20%（異格 -30%），並累計 +1 層【苗圃污染值】（回合結束受 污染值×1 / 異格×2 傷害）。
///   - 回合結束留手未打：每殘留 1 張使克雷松獲得 +20%（異格 +30%）增傷！
/// • 每 2 回合（第 1、3、5…回合）障壁存在時提供 1 張 0 費【空間穩定裝置】：抽 1、剝 2 層障壁、自選全牌組 5 張免疫苗圃並減半污染值！
/// • 每打出 4 張一般牌剝 1 層障壁；破盾瞬間強制【暈眩 1 回合】＋2/3 易傷，並重置留手增傷且減半全隊污染值！
/// </summary>
public sealed class SamiGardenerBarrierPower : ModPowerTemplate
{
    private int _cardsCounter;
    private int _reformCooldown;
    private int _maxStacks = 5;
    private int _nurseryBonusDamagePercent;
    public bool IsAlterVariant { get; set; }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override bool AllowNegative => false;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_GARDENER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_GARDENER.description");
            loc.Add("Amount", Amount);
            loc.Add("Reduct", IsAlterVariant ? 90 : 70);
            loc.Add("NurseryCount", IsAlterVariant ? 3 : 2);
            loc.Add("LeaveBonus", IsAlterVariant ? 30 : 20);
            loc.Add("BonusDmg", _nurseryBonusDamagePercent);
            return loc;
        }
    }

    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Amount > 0) _maxStacks = Amount;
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
        // 1. 維度障壁減傷（敵方受攻擊）
        if (target == Owner && Amount > 0 && props.HasFlag(ValueProp.Move))
        {
            return IsAlterVariant ? 0.10m : 0.30m;
        }

        // 2. 留手未打苗圃牌累積的克雷松增傷
        if (dealer == Owner && _nurseryBonusDamagePercent > 0 && props.HasFlag(ValueProp.Move))
        {
            return 1m + (_nurseryBonusDamagePercent / 100m);
        }

        // 3. 玩家打出【苗圃污染】牌時常態傷害降低（-20% / 異格 -30%）
        if (dealer != null && dealer.IsPlayer && SamiCardEffectTracker.IsNurseryCard(cardSource))
        {
            return IsAlterVariant ? 0.70m : 0.80m;
        }

        return 1m;
    }

    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target.IsPlayer && SamiCardEffectTracker.IsNurseryCard(cardSource))
        {
            return IsAlterVariant ? 0.70m : 0.80m;
        }

        return 1m;
    }

    /// <summary>
    /// 由【空間穩定裝置】或累積出牌剝除維度障壁；歸零時強制暈眩＋易傷＋重置留手增傷＋全隊污染值減半！
    /// </summary>
    public async Task StripLayersFromStabilizerAsync(PlayerChoiceContext context, int layers)
    {
        if (!Owner.IsAlive || Amount <= 0 || layers <= 0) return;
        Flash();
        int next = Amount - layers;
        if (next > 0)
        {
            SetAmount(next);
            InvokeDisplayAmountChanged();
        }
        else
        {
            SetAmount(0);
            InvokeDisplayAmountChanged();
            _reformCooldown = 2;
            _nurseryBonusDamagePercent = 0;

            // 破盾閉環：全隊【苗圃污染值】立刻減半！
            if (Owner.CombatState != null)
            {
                foreach (Player p in Owner.CombatState.Players)
                {
                    SamiNurseryPollutionPower? pol = p.Creature.GetPower<SamiNurseryPollutionPower>();
                    if (pol != null && pol.Amount > 0)
                    {
                        await pol.HalveStacksAsync();
                    }
                }
            }

            await CreatureCmd.Stun(Owner);
            await PowerCmd.Apply<VulnerablePower>(context, Owner, IsAlterVariant ? 3 : 2, Owner, null);
        }
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (!Owner.IsAlive || player == null || !player.Creature.IsAlive) return;
        if (Owner.CombatState is not CombatState cs) return;
        CardPile? hand = player.PlayerCombatState?.Hand;
        if (hand == null) return;

        // 1. 強化版國度污染【苗圃】：每回合直接污染手中 2 張（異格 3 張）未免疫的牌！
        List<CardModel> candidates = hand.Cards
            .Where(c => c != null && c.IsMutable && c is not SamiStabilizerCard && !SamiCardEffectTracker.IsNurseryImmune(c))
            .ToList();
        if (candidates.Count > 0)
        {
            int markCount = Math.Min(candidates.Count, IsAlterVariant ? 3 : 2);
            var rng = new Random(DeterministicHash.Combine(player.NetId, cs.RoundNumber, candidates.Count, "sami_nursery"));
            var picked = new List<CardModel>(markCount);
            while (picked.Count < markCount && candidates.Count > 0)
            {
                int idx = rng.Next(candidates.Count);
                picked.Add(candidates[idx]);
                candidates.RemoveAt(idx);
            }
            SamiCardEffectTracker.MarkNurseryCards(player, picked);
        }
        else
        {
            SamiCardEffectTracker.ClearNurseryForPlayer(player.NetId);
        }

        // 2. 每 2 回合（第 1、3、5…回合）障壁存在時提供 1 張 0 費【空間穩定裝置】！
        if (Amount > 0 && cs.RoundNumber % 2 == 1 && hand.Cards.Count < CardPile.MaxCardsInHand)
        {
            SamiStabilizerCard stab = cs.CreateCard<SamiStabilizerCard>(player);
            await CardPileCmd.AddGeneratedCardToCombat(stab, PileType.Hand, null, CardPilePosition.Top);
        }
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (!Owner.IsAlive || cardPlay?.Card == null) return;
        CardModel playedCard = cardPlay.Card;

        // 打出帶有【苗圃污染】的牌：累計 +1 層【苗圃污染值】！
        if (SamiCardEffectTracker.IsNurseryCard(playedCard) && playedCard.Owner?.Creature is { IsAlive: true } playerCreature)
        {
            SamiCardEffectTracker.RemoveNurseryFromCard(playedCard);
            SamiNurseryPollutionPower? pol = await PowerCmd.Apply<SamiNurseryPollutionPower>(context, playerCreature, 1, Owner, null);
            if (pol != null && IsAlterVariant)
            {
                pol.IsAlterMode = true;
            }
        }

        if (Amount <= 0 || playedCard is SamiStabilizerCard) return;

        // 每打出 4 張一般牌剝除 1 層維度障壁
        _cardsCounter++;
        if (_cardsCounter < 4) return;
        _cardsCounter = 0;

        await StripLayersFromStabilizerAsync(context, 1);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!Owner.IsAlive) return;

        // 玩家回合結束：手中每殘留 1 張【苗圃污染】牌，克雷松獲得 +20%（異格 +30%）增傷！
        if (side == CombatSide.Player && Owner.CombatState != null)
        {
            int perCardBonus = IsAlterVariant ? 30 : 20;
            int totalRemaining = 0;
            foreach (Player p in Owner.CombatState.Players)
            {
                if (!p.Creature.IsAlive) continue;
                totalRemaining += SamiCardEffectTracker.GetRemainingNurseryCountInHand(p);
                SamiCardEffectTracker.ClearNurseryForPlayer(p.NetId);
            }

            if (totalRemaining > 0)
            {
                _nurseryBonusDamagePercent += totalRemaining * perCardBonus;
                Flash();
            }
            return;
        }

        if (side != CombatSide.Enemy) return;
        _cardsCounter = 0;

        if (Amount <= 0)
        {
            _reformCooldown--;
            if (_reformCooldown <= 0)
            {
                Flash();
                SetAmount(_maxStacks);
                InvokeDisplayAmountChanged();
                if (IsAlterVariant && Owner.CombatState != null)
                {
                    int players = Math.Max(1, Owner.CombatState.Players.Count);
                    foreach (Creature enemy in Owner.CombatState.HittableEnemies.Where(e => e.IsAlive).ToList())
                    {
                        await CreatureCmd.GainBlock(enemy, 12 * players, ValueProp.Unpowered, null);
                    }
                }
            }
        }
    }
}

/// <summary>
/// 薩米終極協議 4：歷法之王＆大地之鞭・時光之沙（Amount: 1/2 常規, 3/4 異格邁入永恆）。
/// 異格（機制變化）：每逢第 3 回合雙王發動【敕令×征服】全場聯動（歷法全隊施 1 虛弱；大地全敵 +10×人數 甲與 +2 力），
/// 且任一陣亡時另一位立刻回復 25% 最大生命並轉入【永恆決戰】（+6 力量、攻擊 +40%）！
/// </summary>
public sealed class SamiSandsTwinKingPower : ModPowerTemplate
{
    private bool _enraged;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private bool IsCalendarKing => Amount == 1 || Amount == 3;
    private bool IsAlter => Amount >= 3;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_SANDS_TWIN.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_SANDS_TWIN.description");
            loc.Add("Role", IsCalendarKing ? "歷法之王（非攻減傷・三回敕令）" : "大地之鞭（攻擊減傷・越戰越強）");
            loc.Add("Enraged", _enraged ? (IsAlter ? "【永恆決戰啟動！】" : "【終始決戰啟動！】") : "雙王同在");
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
        if (target == Owner)
        {
            bool isAttack = props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable);
            if (IsCalendarKing)
            {
                return isAttack ? 1.15m : (IsAlter ? 0.50m : 0.60m);
            }
            else
            {
                return isAttack ? (IsAlter ? 0.55m : 0.65m) : 1.20m;
            }
        }

        if (dealer == Owner && props.HasFlag(ValueProp.Move))
        {
            decimal mult = 1m;
            if (IsCalendarKing && (Owner.CombatState?.RoundNumber ?? 1) % 3 == 0)
            {
                mult *= 1.40m;
            }
            if (_enraged)
            {
                mult *= IsAlter ? 1.40m : 1.25m;
            }
            return mult;
        }

        return 1m;
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (dealer != Owner || IsCalendarKing || !props.HasFlag(ValueProp.Move) || !Owner.IsAlive) return;
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, 1, Owner, null);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!IsAlter || side != CombatSide.Enemy || !Owner.IsAlive) return;
        ICombatState? combat = Owner.CombatState;
        if (combat == null || combat.RoundNumber % 3 != 0) return;

        Flash();
        if (IsCalendarKing)
        {
            // 【敕令】全體玩家 1 層虛弱
            foreach (Player p in combat.Players)
            {
                if (p.Creature.IsAlive) await PowerCmd.Apply<WeakPower>(choiceContext, p.Creature, 1, Owner, null);
            }
        }
        else
        {
            // 【征服】全體存活敵人獲 10×人數 護甲與 +2 力量
            int players = Math.Max(1, combat.Players.Count);
            foreach (Creature e in combat.HittableEnemies.Where(x => x.IsAlive).ToList())
            {
                await CreatureCmd.GainBlock(e, 10 * players, ValueProp.Unpowered, null);
                await PowerCmd.Apply<StrengthPower>(choiceContext, e, 2, Owner, null);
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
        if (wasRemovalPrevented || _enraged || creature == Owner || !Owner.IsAlive) return;
        if (creature.Side == CombatSide.Enemy && creature.GetPowerAmount<SamiSandsTwinKingPower>() > 0)
        {
            _enraged = true;
            Flash();
            if (IsAlter && Owner.MaxHp > 0)
            {
                int healAmt = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(Owner.MaxHp * 0.25m));
                await CreatureCmd.Heal(Owner, healAmt);
            }
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, IsAlter ? 6 : 4, Owner, null);
        }
    }
}

/// <summary>
/// 坍縮範式 3：非線性移動（Amount = 1）／ 非線性行動（Amount = 2）。
/// 敵人每回合受到傷害達 3 + (人數-1)×2 次時立刻啟動本回合加速（+25%/+35% 傷與護甲，Lv.2 並多 1 段攻擊）。
/// </summary>
public sealed class SamiNonlinearAccelPower : ModPowerTemplate
{
    private int _hitsThisTurn;
    private bool _triggeredThisTurn;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int Threshold => SamiCollapseEngine.GetNonlinearHitThreshold(Owner.CombatState?.Players.Count ?? 1);

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_NONLINEAR.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_NONLINEAR.description");
            loc.Add("Hits", _hitsThisTurn);
            loc.Add("Threshold", Threshold);
            loc.Add("Bonus", Amount >= 2 ? 28 : 18);
            return loc;
        }
    }

    public bool IsMultiHitBoostActive => _triggeredThisTurn && Amount >= 2;

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (IsMultiHitBoostActive && attack.Attacker == Owner && hitCount > 1)
        {
            return hitCount + 1;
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
        if (dealer == Owner && _triggeredThisTurn && props.HasFlag(ValueProp.Move))
        {
            return Amount >= 2 ? 1.28m : 1.18m;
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
        if (target != Owner || !Owner.IsAlive || result.TotalDamage <= 0) return;
        _hitsThisTurn++;
        if (!_triggeredThisTurn && _hitsThisTurn >= Threshold)
        {
            _triggeredThisTurn = true;
            Flash();
            int players = Math.Max(1, Owner.CombatState?.Players.Count ?? 1);
            int blk = (Amount >= 2 ? 6 : 4) * players;
            await CreatureCmd.GainBlock(Owner, blk, ValueProp.Unpowered, null);
        }
    }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy)
        {
            _hitsThisTurn = 0;
            _triggeredThisTurn = false;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// 坍縮範式 2：情緒實體（Amount = 1）／ 恐怖實體（Amount = 2）。
/// 純粹強化的北地坍縮異化單位（已移除擊殺正回饋）。
/// </summary>
public sealed class SamiEmotionalEntityPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_EMOTIONAL.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_EMOTIONAL.description");
            loc.Add("HpBonus", Amount >= 2 ? 70 : 45);
            loc.Add("StrBonus", Amount >= 2 ? 2 : 1);
            return loc;
        }
    }
}

/// <summary>
/// 坍縮範式 1（進入地圖【國度】節點時賦予玩家）：實質性坍縮（Amount = 1）／ 蔓延性坍縮（Amount = 2）。
/// 每回合污染 1 / 2 張手牌（打出時傷害與格擋 -20% / -35%，無正回饋）。
/// </summary>
public sealed class SamiDominionHandPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_DOMINION.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_DOMINION.description");
            loc.Add("Count", Amount >= 2 ? 2 : 1);
            loc.Add("Cut", Amount >= 2 ? 35 : 20);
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
        if (dealer == Owner && SamiCardEffectTracker.IsDominionCard(cardSource))
        {
            decimal cut = Amount >= 2 ? 0.35m : 0.20m;
            // 范式中和儀減半國度懲罰！
            if (Owner.Player != null &&
                Entry.TryGetContractState(Owner.CombatState?.RunState, out ContractRunState? contracts) &&
                contracts != null &&
                contracts.GetPlayerCollectibles(Owner.Player.NetId).SamiDominionPenaltyHalved)
            {
                cut *= 0.5m;
            }
            return 1m - cut;
        }

        return 1m;
    }

    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target == Owner && SamiCardEffectTracker.IsDominionCard(cardSource))
        {
            decimal cut = Amount >= 2 ? 0.35m : 0.20m;
            if (Owner.Player != null &&
                Entry.TryGetContractState(Owner.CombatState?.RunState, out ContractRunState? contracts) &&
                contracts != null &&
                contracts.GetPlayerCollectibles(Owner.Player.NetId).SamiDominionPenaltyHalved)
            {
                cut *= 0.5m;
            }
            return 1m - cut;
        }

        return 1m;
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player.Creature != Owner) return Task.CompletedTask;

        // 標記本回合 1 或 2 張手牌為【國度】
        IReadOnlyList<CardModel>? hand = player.PlayerCombatState?.Hand.Cards;
        if (hand == null || hand.Count == 0)
        {
            SamiCardEffectTracker.ClearDominionForPlayer(player.NetId);
            return Task.CompletedTask;
        }

        int markCount = Math.Min(hand.Count, Amount >= 2 ? 2 : 1);
        int round = Owner.CombatState?.RoundNumber ?? 1;
        var rng = new Random(DeterministicHash.Combine(player.NetId, round, hand.Count, "sami_dominion"));
        List<CardModel> pool = hand.Where(c => c.IsMutable).ToList();
        var picked = new List<CardModel>();
        while (picked.Count < markCount && pool.Count > 0)
        {
            int idx = rng.Next(pool.Count);
            picked.Add(pool[idx]);
            pool.RemoveAt(idx);
        }

        SamiCardEffectTracker.MarkDominionCards(player, picked);
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Owner.Player != null)
        {
            SamiCardEffectTracker.ClearDominionForPlayer(Owner.Player.NetId);
        }

        return Task.CompletedTask;
    }
}
