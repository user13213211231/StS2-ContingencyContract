using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Localization;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Visuals.StateMachine;
using STS2RitsuLib.Scaffolding.Visuals.StateMachine.Backends;

namespace ActDifficultyScaler;

internal static class SamiVisualsBuilder
{
    internal static NCreatureVisuals Build(Node2D bodyNode, float boundsWidth, float boundsHeight)
    {
        var visuals = new NCreatureVisuals();

        bodyNode.Name = "Visuals";
        visuals.AddChild(bodyNode);
        bodyNode.Owner = visuals;
        bodyNode.UniqueNameInOwner = true;

        var bounds = new Control
        {
            Name = "Bounds",
            Position = new Vector2(-boundsWidth * 0.5f, -boundsHeight),
            Size = new Vector2(boundsWidth, boundsHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        visuals.AddChild(bounds);
        bounds.Owner = visuals;
        bounds.UniqueNameInOwner = true;

        var formVfx = new Control
        {
            Name = "FormVfx",
            Position = new Vector2(-boundsWidth * 0.5f, -boundsHeight),
            Size = new Vector2(boundsWidth, boundsHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        visuals.AddChild(formVfx);
        formVfx.Owner = visuals;
        formVfx.UniqueNameInOwner = true;

        AddMarker(visuals, "CenterPos", new Vector2(0f, -boundsHeight * 0.5f));
        AddMarker(visuals, "IntentPos", new Vector2(0f, -boundsHeight - 24f));
        AddMarker(visuals, "TalkPos", new Vector2(-boundsWidth * 0.45f, -boundsHeight * 0.78f));
        AddMarker(visuals, "OrbPos", new Vector2(0f, -boundsHeight * 0.5f));

        return visuals;
    }

    private static void AddMarker(NCreatureVisuals parent, string name, Vector2 pos)
    {
        var marker = new Marker2D { Name = name, Position = pos };
        parent.AddChild(marker);
        marker.Owner = parent;
        marker.UniqueNameInOwner = true;
    }
}

/// <summary>
/// 薩米的意志 Boss 核心機制狀態（ISW-DF 巍峨銀凇）：
/// • 常規：生命首次 ≤50% 展開 2 回合【冰壁形態】（減傷 45%＋15×人數 護甲）並召喚 2 枚【銀凇冰晶】！
/// • 異格（永恆冰穹）：66% 與 33% 血量雙階段各展開 1 次（減傷 55%＋召喚冰晶）！
/// • 每擊碎 1 枚【銀凇冰晶】：對本體造成 28 點反噬傷害並提前削減 1 回合冰壁！
/// • 冰壁崩解（回合結束或雙晶簇擊碎）：強制【暈眩 1 回合】＋2（異格 3）層易傷！
/// • 第 10 回合起啟動溫和版「北地永夜」每回合 +2 力量。
/// </summary>
public sealed class SamiWillBossCorePower : ModPowerTemplate
{
    public const int CrystalBacklashDamage = 34;
    private bool _phase1Triggered;
    private bool _phase2Triggered;
    private int _iceWallTurnsRemaining;

    public bool IsAlterMode { get; set; }
    public bool IsIceWallActive => _iceWallTurnsRemaining > 0;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_BOSS_CORE.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_BOSS_CORE.description");
            string stateTxt = _iceWallTurnsRemaining > 0
                ? $"【{(IsAlterMode ? "永恆冰穹" : "冰壁形態")}啟動中：剩 {_iceWallTurnsRemaining} 回合（擊碎銀凇冰晶可反噬 {CrystalBacklashDamage} 傷並減 1 回合！）】"
                : (IsAlterMode
                    ? (!_phase1Triggered ? "【異格雙階段：待 66% / 33% 血觸發】" : (!_phase2Triggered ? "【異格二階段：待 33% 血觸發】" : "【雙冰穹皆已崩解】"))
                    : (_phase1Triggered ? "【冰壁已崩解・二階段覺醒】" : "【一階段・待 ≤50% 血展開冰壁與雙冰晶】"));
            loc.Add("State", stateTxt);
            loc.Add("Reduct", IsAlterMode ? 55 : 45);
            loc.Add("Backlash", CrystalBacklashDamage);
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
        if (target == Owner && _iceWallTurnsRemaining > 0)
        {
            return IsAlterMode ? 0.45m : 0.55m;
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

        if (!IsAlterMode)
        {
            if (!_phase1Triggered && Owner.CurrentHp * 2 <= Owner.MaxHp)
            {
                _phase1Triggered = true;
                await TriggerIceWallAndCrystalsAsync(choiceContext);
            }
            return;
        }

        // 異格「永恆冰穹」：66% 與 33% 雙階段展開冰壁與冰晶！
        if (!_phase1Triggered && Owner.CurrentHp * 3 <= Owner.MaxHp * 2)
        {
            _phase1Triggered = true;
            await TriggerIceWallAndCrystalsAsync(choiceContext);
        }
        else if (!_phase2Triggered && _iceWallTurnsRemaining <= 0 && Owner.CurrentHp * 3 <= Owner.MaxHp)
        {
            _phase2Triggered = true;
            await TriggerIceWallAndCrystalsAsync(choiceContext);
        }
    }

    private async Task TriggerIceWallAndCrystalsAsync(PlayerChoiceContext choiceContext)
    {
        _iceWallTurnsRemaining = 2;
        SetAmount(2);
        InvokeDisplayAmountChanged();
        Flash();

        if (Owner.Monster is SamiWillBossMonster boss)
        {
            boss.EnterPhase2();
        }

        SamiBossVfx.PlayIceWallAwaken(Owner, IsAlterMode);
        await CreatureCmd.TriggerAnim(Owner, "Skill", 0.95f);

        int players = Math.Max(1, Owner.CombatState?.Players.Count ?? 1);
        int blk = (IsAlterMode ? 34 : 24) * players;
        await CreatureCmd.GainBlock(Owner, blk, ValueProp.Unpowered, null, fast: true);

        // 召喚最多 2 枚【銀凇冰晶】（左右分側配置，絕不重疊！）
        if (Owner.CombatState is CombatState cs)
        {
            var existingSlots = cs.HittableEnemies
                .Where(e => e.IsAlive && e.Monster is SamiIceCrystalMinion)
                .Select(e => ((SamiIceCrystalMinion)e.Monster!).FlankSlot)
                .ToHashSet();

            for (int slot = 0; slot < 2; slot++)
            {
                if (existingSlots.Contains(slot)) continue;
                try
                {
                    SamiIceCrystalMinion.NextSpawnFlankSlot = slot;
                    await CreatureCmd.Add<SamiIceCrystalMinion>(cs, null);
                }
                catch (Exception ex)
                {
                    Entry.Logger.Warn($"[{Entry.ModId}] Summon SamiIceCrystalMinion failed: {ex.Message}");
                    break;
                }
            }

            SamiIceCrystalMinion.ScheduleFlankLayout(cs, Owner);
        }
    }

    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || !Owner.IsAlive || creature == Owner) return;
        if (creature.Monster is not SamiIceCrystalMinion) return;

        // 擊碎 1 枚銀凇冰晶：反噬 28 點直傷並提前削減 1 回合冰壁！
        Flash();
        SamiBossVfx.PlayCrystalBacklash(creature, Owner);
        await CreatureCmd.Damage(choiceContext, Owner, CrystalBacklashDamage, ValueProp.Unpowered | ValueProp.Unblockable, null, null);

        if (Owner.IsAlive && _iceWallTurnsRemaining > 0)
        {
            _iceWallTurnsRemaining--;
            SetAmount(Math.Max(1, _iceWallTurnsRemaining));
            InvokeDisplayAmountChanged();
            if (_iceWallTurnsRemaining <= 0)
            {
                await ShatterIceWallAsync(choiceContext);
            }
        }
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || !Owner.IsAlive) return;
        ICombatState? combat = Owner.CombatState;
        if (combat == null) return;

        // 溫和長戰保底：第 9 回合起「北地永夜」每回合 +3 力量
        if (combat.RoundNumber >= 9)
        {
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, 3, Owner, null);
        }

        if (_iceWallTurnsRemaining > 0)
        {
            _iceWallTurnsRemaining--;
            SetAmount(Math.Max(1, _iceWallTurnsRemaining));
            InvokeDisplayAmountChanged();
            if (_iceWallTurnsRemaining <= 0)
            {
                await ShatterIceWallAsync(choiceContext);
            }
        }
    }

    private async Task ShatterIceWallAsync(PlayerChoiceContext choiceContext)
    {
        if (!Owner.IsAlive) return;
        SetAmount(1);
        InvokeDisplayAmountChanged();
        Flash();
        await CreatureCmd.Stun(Owner);
        await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, IsAlterMode ? 3 : 2, Owner, null);
    }
}

/// <summary>
/// 薩米的意志【寒淵凝視・極地蓄力】互動狀態：
/// 若玩家於本回合內擊破薩米的意志的護甲，將立刻打斷下回合大招【極地湮滅】並使其虛弱＋易傷！
/// </summary>
public sealed class SamiWillChargingPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_CHARGING.title");

    public override LocString Description =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_CHARGING.description");

    public override async Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (target != Owner || !Owner.IsAlive) return;
        Flash();
        SamiBossVfx.PlayChargeBroken(Owner);
        if (Owner.Monster is SamiWillBossMonster boss)
        {
            boss.InterruptCharge();
        }

        await PowerCmd.Remove(this);
        await PowerCmd.Apply<VulnerablePower>(choiceContext, Owner, 1, breaker ?? Owner, null);
        await PowerCmd.Apply<WeakPower>(choiceContext, Owner, 1, breaker ?? Owner, null);
    }
}

/// <summary>
/// 召喚物【銀凇冰晶】提示狀態：明確告訴玩家擊碎冰晶的 28 反噬與破冰壁機制。
/// </summary>
public sealed class SamiIceCrystalPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override LocString Title =>
        new(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_ICE_CRYSTAL_POWER.title");

    public override LocString Description
    {
        get
        {
            var loc = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_ICE_CRYSTAL_POWER.description");
            loc.Add("Backlash", SamiWillBossCorePower.CrystalBacklashDamage);
            return loc;
        }
    }
}

/// <summary>
/// 召喚物：【銀凇冰晶】（單人基礎 48 HP，採用《明日方舟》官方源石冰晶 trap_010_frosts 素材）。
/// 每回合替薩米的意志補甲 12×人數並發射 7 傷寒冷冰刺；擊碎時對本體造成 34 反噬傷害並提前削減 1 回合冰壁！
/// </summary>
public sealed class SamiIceCrystalMinion : ModMonsterTemplate
{
    internal static int NextSpawnFlankSlot;
    public int FlankSlot { get; private set; }

    public override int MinInitialHp => 48;
    public override int MaxInitialHp => 48;

    protected override NCreatureVisuals? TryCreateCreatureVisuals()
    {
        Texture2D? tex = TacticalAssetLoader.LoadTexture("sami/bosses/sami_ice_crystal.png");
        if (tex == null) return null;

        var sprite = new Sprite2D
        {
            Name = "CrystalSprite",
            Texture = tex,
            Centered = true,
            Offset = new Vector2(0f, -108f),
            Scale = new Vector2(1.06f, 1.06f)
        };

        // 柔和冰霜懸浮呼吸著色器
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
shader_type canvas_item;
void vertex() {
    VERTEX.y += sin(TIME * 2.6) * 6.5;
}
void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    float glow = 0.95 + 0.08 * sin(TIME * 3.0);
    COLOR = vec4(tex.rgb * glow, tex.a);
}
"""
            }
        };
        sprite.Material = mat;
        return SamiVisualsBuilder.Build(sprite, boundsWidth: 185f, boundsHeight: 215f);
    }

    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();
        FlankSlot = NextSpawnFlankSlot;
        NextSpawnFlankSlot = (NextSpawnFlankSlot + 1) % 2;
        await PowerCmd.Apply<SamiIceCrystalPower>(new ThrowingPlayerChoiceContext(), Creature, 1m, Creature, null, silent: true);

        if (CombatState is CombatState cs)
        {
            Creature? boss = cs.HittableEnemies.FirstOrDefault(e => e.IsAlive && e.Monster is SamiWillBossMonster);
            if (boss != null) ScheduleFlankLayout(cs, boss);
        }
    }

    /// <summary>將兩枚銀凇冰晶分別排於薩米的意志左前方與右外側（避免重疊在同一個槽位）。</summary>
    internal static void ScheduleFlankLayout(CombatState cs, Creature boss)
    {
        Callable.From(() => ApplyFlankPositions(cs, boss)).CallDeferred();
        // 延遲一幀再次確認，確保覆蓋 NCombatRoom.AddCreature 之後的預設槽位座標
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree != null)
        {
            tree.CreateTimer(0.05).Timeout += () => ApplyFlankPositions(cs, boss);
        }
    }

    private static void ApplyFlankPositions(CombatState cs, Creature boss)
    {
        try
        {
            var room = MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance;
            if (room == null || !GodotObject.IsInstanceValid(room)) return;
            NCreature? bossNode = room.GetCreatureNode(boss);
            if (bossNode == null || !GodotObject.IsInstanceValid(bossNode)) return;

            var crystals = cs.HittableEnemies
                .Where(e => e.IsAlive && e.Monster is SamiIceCrystalMinion)
                .OrderBy(e => ((SamiIceCrystalMinion)e.Monster!).FlankSlot)
                .ToList();

            for (int i = 0; i < crystals.Count; i++)
            {
                NCreature? cNode = room.GetCreatureNode(crystals[i]);
                if (cNode == null || !GodotObject.IsInstanceValid(cNode)) continue;
                int slot = ((SamiIceCrystalMinion)crystals[i].Monster!).FlankSlot;

                // 0 號冰晶：Boss 左前側（不遮擋本體）；1 號冰晶：Boss 右外側（左右護衛佈局）
                Vector2 offset = slot == 0
                    ? new Vector2(-335f, 44f)
                    : new Vector2(265f, -18f);

                Vector2 targetPos = bossNode.Position + offset;
                cNode.Position = targetPos;
                cNode.ZIndex = slot == 0 ? bossNode.ZIndex + 2 : Math.Max(0, bossNode.ZIndex - 1);
            }
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] PositionIceCrystalNodes failed: {ex.Message}");
        }
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var resonanceMove = new MoveState(
            "CRYSTAL_RESONANCE",
            CrystalResonanceMove,
            new DefendIntent(),
            new SingleAttackIntent(7));
        resonanceMove.FollowUpState = resonanceMove;
        return new MonsterMoveStateMachine([resonanceMove], resonanceMove);
    }

    private async Task CrystalResonanceMove(IReadOnlyList<Creature> targets)
    {
        if (CombatState == null) return;
        int players = Math.Max(1, CombatState.Players.Count);

        // 替薩米的意志補充 12×人數 護甲
        Creature? bossAlly = CombatState.HittableEnemies.FirstOrDefault(e => e.IsAlive && e.Monster is SamiWillBossMonster);
        SamiBossVfx.PlayCrystalResonance(Creature, bossAlly, targets);
        foreach (Creature ally in CombatState.HittableEnemies.Where(e => e.IsAlive && e.Monster is SamiWillBossMonster).ToList())
        {
            await CreatureCmd.GainBlock(ally, 12 * players, ValueProp.Unpowered, null, fast: true);
        }

        await Cmd.Wait(0.42f);

        // 射出 7 點冰刺並附帶 1 層寒冷（寒冷層數不變）
        await DamageCmd.Attack(7m)
            .FromMonster(this)
            .Execute(null);

        foreach (Player p in CombatState.Players.Where(p => p.Creature.IsAlive).ToList())
        {
            await PowerCmd.Apply<ChillPower>(new ThrowingPlayerChoiceContext(), p.Creature, 1m, Creature, null, silent: false);
        }
    }
}

/// <summary>
/// ❄️ 銀凇止境 DLC 結局一最終 Boss：【薩米的意志】（ISW-DF 巍峨銀凇）。
/// • 採用《明日方舟》官方 `enemy_2054_smdeer` Spine 3.8 渲染動作精靈（Idle / Attack / Skill / Cast / Die）。
/// • 基礎血量 460 HP（異格「永恆冰穹」540 HP），定位為四大結局 Boss 中最親民好打的入門終局 Boss。
/// • 四招互動循環：冰凌齊射（多段疊寒）→ 自然湧動（傷害＋冰封藤蔓）→ 寒淵凝視（蓄盾預告，破甲可打斷！）→ 極地湮滅（重擊大招／被打斷則虛弱輕擊）。
/// </summary>
public sealed class SamiWillBossMonster : ModMonsterTemplate
{
    private const int FrameSize = 400;
    private const int GridCols = 6;
    private bool _phase2Active;
    private bool _chargeInterrupted;
    private bool _isAlterBoss;

    public override int MinInitialHp => 560;
    public override int MaxInitialHp => 560;

    internal void EnterPhase2() => _phase2Active = true;
    internal void InterruptCharge() => _chargeInterrupted = true;

    protected override NCreatureVisuals? TryCreateCreatureVisuals()
    {
        // 原版《明日方舟》enemy_2054_smdeer 高幀數網格動畫（完整還原 2.2s–4.0s 原版時長！）
        var frames = new SpriteFrames();
        AddGridAnimation(frames, "idle",       "sami/bosses/sami_will_idle.png",       frameCount: 36, fps: 9.0,  loop: true);  // 4.00s
        AddGridAnimation(frames, "attack",     "sami/bosses/sami_will_attack.png",     frameCount: 36, fps: 15.0, loop: false); // 2.40s
        AddGridAnimation(frames, "skill",      "sami/bosses/sami_will_skill.png",      frameCount: 30, fps: 13.0, loop: false); // 2.31s (Skill_01_Begin)
        AddGridAnimation(frames, "skill_loop", "sami/bosses/sami_will_skill_loop.png", frameCount: 24, fps: 12.0, loop: true);  // 2.00s (Skill_01_Loop)
        AddGridAnimation(frames, "cast",       "sami/bosses/sami_will_cast.png",       frameCount: 32, fps: 13.0, loop: false); // 2.46s (Skill_02)
        AddGridAnimation(frames, "die",        "sami/bosses/sami_will_die.png",        frameCount: 18, fps: 15.0, loop: false); // 1.20s

        if (!frames.HasAnimation("idle"))
        {
            Texture2D? fallback = TacticalAssetLoader.LoadTexture("sami/bosses/sami_will_icon.png");
            if (fallback == null) return null;
            var fbSprite = new Sprite2D { Texture = fallback, Centered = true, Offset = new Vector2(0f, -150f) };
            return SamiVisualsBuilder.Build(fbSprite, boundsWidth: 280f, boundsHeight: 330f);
        }

        var sprite = new AnimatedSprite2D
        {
            SpriteFrames = frames,
            Animation = "idle",
            Centered = true,
            Offset = new Vector2(0f, -172f),
            Scale = new Vector2(1.72f, 1.72f)
        };
        sprite.Play("idle");

        return SamiVisualsBuilder.Build(sprite, boundsWidth: 460f, boundsHeight: 560f);
    }

    protected override ModAnimStateMachine? SetupCustomCombatAnimationStateMachine(Node visualsRoot, MonsterModel monster)
    {
        AnimatedSprite2D? sprite = visualsRoot.GetNodeOrNull<AnimatedSprite2D>("Visuals")
            ?? visualsRoot.FindChild("Visuals", recursive: true, owned: false) as AnimatedSprite2D;
        if (sprite == null) return null;

        var backend = new AnimatedSprite2DBackend(sprite);
        var builder = ModAnimStateMachineBuilder.Create()
            .AddState("idle", loop: true).AsInitial().Done()
            .AddState("attack", loop: false).WithNext("idle").Done()
            .AddState("cast", loop: false).WithNext("idle").Done()
            .AddState("skill", loop: false).WithNext("idle").Done()
            .AddState("skill_loop", loop: true).Done()
            .AddState("die", loop: false).Done()
            .AddAnyState("Attack", "attack")
            .AddAnyState("Cast", "cast")
            .AddAnyState("Skill", "skill")
            .AddAnyState("Hit", "idle")
            .AddAnyState("Die", "die");

        return builder.Build(backend);
    }

    private static void AddGridAnimation(SpriteFrames frames, string animName, string assetRelPath, int frameCount, double fps, bool loop)
    {
        Texture2D? sheet = TacticalAssetLoader.LoadTexture(assetRelPath);
        if (sheet == null) return;

        if (!frames.HasAnimation(animName))
        {
            frames.AddAnimation(animName);
        }
        frames.SetAnimationSpeed(animName, fps);
        frames.SetAnimationLoop(animName, loop);

        int texW = sheet.GetWidth();
        int texH = sheet.GetHeight();
        int cols = Math.Max(1, Math.Min(GridCols, texW / FrameSize));
        int rows = Math.Max(1, texH / FrameSize);
        int maxFrames = cols * rows;
        int actualFrames = Math.Max(1, Math.Min(frameCount, maxFrames));

        for (int i = 0; i < actualFrames; i++)
        {
            int col = i % cols;
            int row = i / cols;
            var atlas = new AtlasTexture
            {
                Atlas = sheet,
                Region = new Rect2(col * FrameSize, row * FrameSize, FrameSize, FrameSize)
            };
            frames.AddFrame(animName, atlas);
        }
    }

    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();

        IRunState? rs = CombatState?.RunState ?? RunManager.Instance?.DebugOnlyGetState();
        if (rs != null && Entry.TryGetContractState(rs, out ContractRunState? contracts) && contracts != null)
        {
            _isAlterBoss = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiWillId);
        }

        // 異格「永恆冰穹」提升基礎血量至 660（保留多人比例縮放）
        if (_isAlterBoss && Creature.MaxHp > 0)
        {
            decimal ratio = 660m / 560m;
            int scaled = Math.Max(Creature.MaxHp + 1, (int)DifficultyMath.RoundAwayFromZero(Creature.MaxHp * ratio));
            Creature.SetMaxHpInternal(scaled);
            Creature.SetCurrentHpInternal(scaled);
        }

        // 套用《明日方舟》官方薩米雪原／冰川戰鬥背景
        SamiBossVfx.ApplySamiGlacierBackdrop(_isAlterBoss);

        SamiWillBossCorePower? core = await PowerCmd.Apply<SamiWillBossCorePower>(new ThrowingPlayerChoiceContext(), Creature, 1m, Creature, null, silent: true);
        if (core != null)
        {
            core.IsAlterMode = _isAlterBoss;
        }
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var icicleVolleyP1 = new MoveState(
            "ICICLE_VOLLEY_P1",
            IcicleVolleyMove,
            new MultiAttackIntent(9, 2),
            new DebuffIntent(strong: false));

        var icicleVolleyP2 = new MoveState(
            "ICICLE_VOLLEY_P2",
            IcicleVolleyMove,
            new MultiAttackIntent(10, 3),
            new DebuffIntent(strong: false));

        var naturalSurgeP1 = new MoveState(
            "NATURAL_SURGE_P1",
            NaturalSurgeMove,
            new SingleAttackIntent(15),
            new DebuffIntent(strong: false),
            new StatusIntent(1));

        var naturalSurgeP2 = new MoveState(
            "NATURAL_SURGE_P2",
            NaturalSurgeMove,
            new SingleAttackIntent(19),
            new DebuffIntent(strong: true),
            new StatusIntent(2));

        var glacialGaze = new MoveState(
            "GLACIAL_GAZE",
            GlacialGazeMove,
            new DefendIntent(),
            new BuffIntent());

        var polarAnnihilationP1 = new MoveState(
            "POLAR_ANNIHILATION_P1",
            PolarAnnihilationMove,
            new SingleAttackIntent(32),
            new DebuffIntent(strong: true));

        var polarAnnihilationP2 = new MoveState(
            "POLAR_ANNIHILATION_P2",
            PolarAnnihilationMove,
            new SingleAttackIntent(38),
            new DebuffIntent(strong: true));

        var staggeredStrike = new MoveState(
            "ANNIHILATION_STAGGERED",
            StaggeredStrikeMove,
            new SingleAttackIntent(12));

        // 動態分支：根據是否已進入二階段／是否被破甲打斷大招自動切換意圖與招式！
        var branchToVolley = new ConditionalBranchState("BRANCH_VOLLEY");
        branchToVolley.AddState(icicleVolleyP2, () => _phase2Active);
        branchToVolley.AddState(icicleVolleyP1, () => !_phase2Active);

        var branchToSurge = new ConditionalBranchState("BRANCH_SURGE");
        branchToSurge.AddState(naturalSurgeP2, () => _phase2Active);
        branchToSurge.AddState(naturalSurgeP1, () => !_phase2Active);

        var branchToAnnihilation = new ConditionalBranchState("BRANCH_ANNIHILATION");
        branchToAnnihilation.AddState(staggeredStrike, () => _chargeInterrupted);
        branchToAnnihilation.AddState(polarAnnihilationP2, () => !_chargeInterrupted && _phase2Active);
        branchToAnnihilation.AddState(polarAnnihilationP1, () => !_chargeInterrupted && !_phase2Active);

        icicleVolleyP1.FollowUpState = branchToSurge;
        icicleVolleyP2.FollowUpState = branchToSurge;
        naturalSurgeP1.FollowUpState = glacialGaze;
        naturalSurgeP2.FollowUpState = glacialGaze;
        glacialGaze.FollowUpState = branchToAnnihilation;
        polarAnnihilationP1.FollowUpState = branchToVolley;
        polarAnnihilationP2.FollowUpState = branchToVolley;
        staggeredStrike.FollowUpState = branchToVolley;

        return new MonsterMoveStateMachine(
            [
                branchToVolley, icicleVolleyP1, icicleVolleyP2,
                branchToSurge, naturalSurgeP1, naturalSurgeP2,
                glacialGaze,
                branchToAnnihilation, polarAnnihilationP1, polarAnnihilationP2, staggeredStrike
            ],
            icicleVolleyP1);
    }

    private async Task IcicleVolleyMove(IReadOnlyList<Creature> targets)
    {
        int dmg = _phase2Active ? 10 : 9;
        int hits = _phase2Active ? 3 : 2;
        SamiBossVfx.PlayIcicleVolley(Creature, targets, hits);
        await CreatureCmd.TriggerAnim(Creature, "Attack", 1.02f);

        await DamageCmd.Attack(dmg)
            .WithHitCount(hits)
            .FromMonster(this)
            .WithNoAttackerAnim()
            .Execute(null);

        if (CombatState != null)
        {
            foreach (Player p in CombatState.Players.Where(p => p.Creature.IsAlive).ToList())
            {
                await PowerCmd.Apply<ChillPower>(new ThrowingPlayerChoiceContext(), p.Creature, 1m, Creature, null, silent: false);
            }
        }

        await Cmd.Wait(0.55f);
    }

    private async Task NaturalSurgeMove(IReadOnlyList<Creature> targets)
    {
        int dmg = _phase2Active ? 19 : 15;
        int vineCount = _phase2Active ? 2 : 1;
        SamiBossVfx.PlayNaturalSurge(Creature, targets);
        await CreatureCmd.TriggerAnim(Creature, "Cast", 0.78f);

        await DamageCmd.Attack(dmg)
            .FromMonster(this)
            .WithNoAttackerAnim()
            .Execute(null);

        if (CombatState is CombatState cs)
        {
            foreach (Player p in cs.Players.Where(p => p.Creature.IsAlive).ToList())
            {
                await PowerCmd.Apply<ChillPower>(new ThrowingPlayerChoiceContext(), p.Creature, 2m, Creature, null, silent: false);
                await PowerCmd.Apply<FrailPower>(new ThrowingPlayerChoiceContext(), p.Creature, 1m, Creature, null, silent: false);

                for (int i = 0; i < vineCount; i++)
                {
                    SamiFrostVineCard vine = cs.CreateCard<SamiFrostVineCard>(p);
                    PileType dest = (p.PlayerCombatState?.Hand.Cards.Count ?? 10) < CardPile.MaxCardsInHand
                        ? PileType.Hand
                        : PileType.Discard;
                    await CardPileCmd.AddGeneratedCardToCombat(vine, dest, null, CardPilePosition.Random);
                }
            }
        }

        await Cmd.Wait(0.55f);
    }

    private async Task GlacialGazeMove(IReadOnlyList<Creature> targets)
    {
        _chargeInterrupted = false;
        SamiBossVfx.PlayGlacialGaze(Creature);
        await CreatureCmd.TriggerAnim(Creature, "Skill", 0.96f);

        int players = Math.Max(1, CombatState?.Players.Count ?? 1);
        await CreatureCmd.GainBlock(Creature, 28 * players, ValueProp.Unpowered, null, fast: true);
        await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), Creature, 2m, Creature, null, silent: false);
        await PowerCmd.Apply<SamiWillChargingPower>(new ThrowingPlayerChoiceContext(), Creature, 1m, Creature, null, silent: false);
        await Cmd.Wait(0.50f);
    }

    private async Task PolarAnnihilationMove(IReadOnlyList<Creature> targets)
    {
        await PowerCmd.Remove<SamiWillChargingPower>(Creature);
        int dmg = _phase2Active ? 38 : 32;
        SamiBossVfx.PlayPolarAnnihilation(Creature, targets, _isAlterBoss);
        await CreatureCmd.TriggerAnim(Creature, "Cast", 1.00f);

        await DamageCmd.Attack(dmg)
            .FromMonster(this)
            .WithNoAttackerAnim()
            .Execute(null);

        if (CombatState != null)
        {
            foreach (Player p in CombatState.Players.Where(p => p.Creature.IsAlive).ToList())
            {
                await PowerCmd.Apply<ChillPower>(new ThrowingPlayerChoiceContext(), p.Creature, 2m, Creature, null, silent: false);
            }
        }

        await Cmd.Wait(0.65f);
    }

    private async Task StaggeredStrikeMove(IReadOnlyList<Creature> targets)
    {
        _chargeInterrupted = false;
        await PowerCmd.Remove<SamiWillChargingPower>(Creature);
        SamiBossVfx.PlayIcicleVolley(Creature, targets, hitCount: 1);
        await CreatureCmd.TriggerAnim(Creature, "Attack", 0.96f);

        await DamageCmd.Attack(12m)
            .FromMonster(this)
            .WithNoAttackerAnim()
            .Execute(null);
        await Cmd.Wait(0.30f);
    }
}

/// <summary>
/// ❄️ 銀凇止境 DLC 結局一專屬 Boss 遭遇戰：【ISW-DF 巍峨銀凇 · 薩米的意志】。
/// </summary>
public sealed class SamiWillBossEncounter : ModEncounterTemplate
{
    public override RoomType RoomType => RoomType.Boss;
    // 必須維持 true，擊敗薩米的意志後才會開啟 Boss 結算按鈕並觸發 ActChangeSynchronizer -> EnterNextAct -> 勝利結算畫面
    public override bool ShouldGiveRewards => true;
    protected override bool UseActCombatBackground => true;
    public override bool HasScene => false;

    // 使用原版必定存在的 Boss 圖示與地圖資源作為回退，避免 StS2 預載或戰績頁找不到 res:// 圖檔而拋出 AssetLoadException
    public override string? CustomBossNodePath => "res://animations/map/queen_boss/queen_boss_node_skel_data.tres";
    public override IEnumerable<string>? CustomMapNodeAssetPaths => Array.Empty<string>();
    public override string? CustomRunHistoryIconPath => "res://images/ui/run_history/queen_boss.png";
    public override string? CustomRunHistoryIconOutlinePath => "res://images/ui/run_history/queen_boss_outline.png";

    public override IEnumerable<MonsterModel> AllPossibleMonsters =>
    [
        ModelDb.Monster<SamiWillBossMonster>(),
        ModelDb.Monster<SamiIceCrystalMinion>()
    ];

    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
    [
        ((MonsterModel)ModelDb.Monster<SamiWillBossMonster>().ToMutable(), null)
    ];
}

/// <summary>
/// 確保【薩米的意志】等銀凇結局專屬 Boss 只會透過第 3 幕後銀凇終局流程或測試指令登場，
/// 絕對不會被抽進第 1／2／3 幕的一般隨機關底 Boss 池（也不會被預載系統拉入第 1 幕）。
/// </summary>
[HarmonyPatch(typeof(ActModel))]
internal static class SamiBossExcludeFromNormalActPoolPatch
{
    [HarmonyPatch(nameof(ActModel.AllEncounters), MethodType.Getter)]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    private static void AllEncountersPostfix(ref IEnumerable<EncounterModel> __result)
    {
        if (__result == null) return;
        __result = __result.Where(e => e is not SamiWillBossEncounter).ToList();
    }

    [HarmonyPatch(nameof(ActModel.AllBossEncounters), MethodType.Getter)]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    private static void AllBossEncountersPostfix(ref IEnumerable<EncounterModel> __result)
    {
        if (__result == null) return;
        __result = __result.Where(e => e is not SamiWillBossEncounter).ToList();
    }
}

/// <summary>
/// 方案 A：第 3 幕關底 Boss 擊破後（且若開絕境則在絕境第 3 Boss 之後），
/// 若本局簽署了已實裝 Boss 的 DLC 結局（目前：薩米的意志），攔截進入勝利房並展開銀凇終局過場與戰前喘息補給！
/// </summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
internal static class SamiEndingBossInterceptPatch
{
    private static readonly System.Reflection.FieldInfo? LastTransitioningActIndexField =
        AccessTools.Field(typeof(ActChangeSynchronizer), "_lastTransitioningActIndex");

    internal static void ResetActTransitionIndex(RunManager rm)
    {
        try
        {
            LastTransitioningActIndexField?.SetValue(rm.ActChangeSynchronizer, -1);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not reset ActChangeSynchronizer for Sami ending: {ex.Message}");
        }
    }

    private static bool Prefix(RunManager __instance, ref Task __result)
    {
        RunState? runState = __instance.DebugOnlyGetState();
        if (runState == null) return true;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return true;
        }

        contracts.Normalize();
        if (!contracts.Sami.Enabled || contracts.Sami.EndingBossCompleted)
        {
            return true;
        }

        // 若同時開了絕境協議且絕境第 3 隻 Boss 尚未打完，讓絕境協議先執行！
        if (contracts.AbyssModeActive && !contracts.AbyssFinalBossCompleted)
        {
            return true;
        }

        // 目前已實裝【薩米的意志：巍峨銀凇】結局 Boss；後續結局二／三／四實裝後只需在此擴充即可！
        if (!contracts.SamiWillActive)
        {
            return true;
        }

        bool isLastAct = runState.CurrentActIndex >= runState.Acts.Count - 1;
        if (!isLastAct || runState.CurrentRoom is { IsVictoryRoom: true })
        {
            return true;
        }

        ResetActTransitionIndex(__instance);

        __result = Task.CompletedTask;
        Callable.From(() => SamiEndingBossOverlay.OpenPreBossScreen(runState)).CallDeferred();
        return false;
    }
}

/// <summary>
/// ❄️ 銀凇終局戰前過場與喘息補給介面（全隊回復 35% 最大生命＋拉起倒地隊友＋贈送 1 組隨機密文板，點擊迎戰【薩米的意志】）。
/// </summary>
public static class SamiEndingBossOverlay
{
    private const string OverlayNodeName = "ActDifficultySamiEndingOverlay";
    private static Control? _activeOverlay;
    private static bool _enteringBoss;

    private static bool _preEndingHealAppliedLocally;

    public static void CloseActive(bool resetLaunchState = true)
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay))
        {
            _activeOverlay.QueueFree();
        }
        _activeOverlay = null;
        if (resetLaunchState)
        {
            _enteringBoss = false;
            _preEndingHealAppliedLocally = false;
        }
    }

    internal static void EnsurePreEndingHealAppliedLocally(RunState runState)
    {
        if (_preEndingHealAppliedLocally)
        {
            return;
        }

        _preEndingHealAppliedLocally = true;
        _ = GrantPreEndingHealAsync(runState);
    }

    public static void OpenPreBossScreen(RunState runState)
    {
        if (_activeOverlay != null && GodotObject.IsInstanceValid(_activeOverlay)) return;
        Node? host = NRun.Instance;
        if (host == null || !GodotObject.IsInstanceValid(host)) return;

        ContractRunState st = Entry.GetOrCreateContractState(runState);
        st.Normalize();
        if (st.Sami.EndingBossCompleted) return;

        bool isAlter = st.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiWillId);
        bool grantSuppliesNow = !st.Sami.EndingBossSuppliesGranted;

        if (grantSuppliesNow && Entry.IsAuthoritativeHost())
        {
            Entry.ContractState.Modify(runState, s =>
            {
                s.Sami.EndingBossSuppliesGranted = true;
                int seed = DeterministicHash.Combine(runState.Rng.StringSeed, "sami_ending_supply", s.Sami.CollapseValue);
                SamiCollapseEngine.GrantRandomFoldartal(s.Sami, seed ^ 0x1111);
                SamiCollapseEngine.GrantRandomFoldartal(s.Sami, seed ^ 0x2222);
            });
            ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
            if (runState.Players.Count > 1)
            {
                ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
                ContractMultiplayerSync.SendAbyssBossSync(localNetId, "sami_ending_heal", string.Empty, string.Empty);
            }
            EnsurePreEndingHealAppliedLocally(runState);
            DifficultyHudPanel.RefreshActive();
            SamiHudWidget.RefreshActive();
        }
        else if (!Entry.IsAuthoritativeHost() && st.Sami.EndingBossSuppliesGranted)
        {
            // 若隊友較晚開啟補給畫面且房主已發放補給，補齊本機 35% 回血同步（具單局冪等保護）
            EnsurePreEndingHealAppliedLocally(runState);
        }

        var backdrop = new ColorRect
        {
            Name = OverlayNodeName,
            Color = new Color(0.008f, 0.012f, 0.026f, 0.90f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 245
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        host.AddChild(backdrop);
        backdrop.MoveToFront();
        _activeOverlay = backdrop;

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var card = new PanelContainer
        {
            ClipContents = true,
            CustomMinimumSize = new Vector2(760f, 0f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        card.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateGlacialPanelStyle(isAlter ? SamiUiPalette.CollapseDeep : SamiUiPalette.IceCyan, topWidth: 4, radius: 6));
        center.AddChild(card);

        Texture2D? auroraBg = TacticalAssetLoader.LoadTexture("sami/ui_header_aurora_bg.png");
        if (auroraBg != null)
        {
            var bgRect = new TextureRect
            {
                Texture = auroraBg,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = new Color(1f, 1f, 1f, 0.42f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            bgRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            card.AddChild(bgRect);
        }

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 28);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_right", 28);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        card.AddChild(margin);

        var root = new VBoxContainer { CustomMinimumSize = new Vector2(704f, 0f) };
        root.AddThemeConstantOverride("separation", 14);
        margin.AddChild(root);

        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 16);
        root.AddChild(topRow);

        var portraitFrame = new PanelContainer { CustomMinimumSize = new Vector2(120f, 120f) };
        portraitFrame.AddThemeStyleboxOverride("panel", SamiUiPalette.CreateTabletCardStyle(isAlter ? SamiUiPalette.CollapseDeep : SamiUiPalette.IceCyan, selected: true, hovered: false));
        TextureRect? bossIcon = TacticalTheme.CreateTextureIcon("sami/bosses/sami_will_icon.png", 108f);
        if (bossIcon != null) portraitFrame.AddChild(bossIcon);
        topRow.AddChild(portraitFrame);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 6);
        topRow.AddChild(titleCol);

        var codeLbl = new Label
        {
            Text = isAlter ? "ISW-DF // 銀凇終局（⚡異格超限：永恆冰穹）" : "ISW-DF // 探索者的銀凇止境・結局一"
        };
        codeLbl.AddThemeFontSizeOverride("font_size", 13);
        codeLbl.AddThemeColorOverride("font_color", isAlter ? SamiUiPalette.CollapseDeep : SamiUiPalette.IceCyanSoft);
        titleCol.AddChild(codeLbl);

        var titleLbl = new Label
        {
            Text = isAlter ? "【異格】薩米的意志：永恆冰穹" : "薩米的意志：巍峨銀凇"
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 26);
        titleLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        titleCol.AddChild(titleLbl);

        var loreLbl = new Label
        {
            Text = "「因薩米的一個念想從土石與冰雪中誕生，在此念想得到滿足前，它將矗立並阻擋一切生靈的去路。」",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(540f, 0f)
        };
        loreLbl.AddThemeFontSizeOverride("font_size", 13);
        loreLbl.AddThemeColorOverride("font_color", TacticalTheme.TextSecondary);
        titleCol.AddChild(loreLbl);

        root.AddChild(TacticalTheme.CreateDivider(SamiUiPalette.IceCyan));

        var infoPanel = new PanelContainer();
        infoPanel.AddThemeStyleboxOverride("panel", TacticalTheme.CreateDataBlockStyle(SamiUiPalette.IceCyan));
        root.AddChild(infoPanel);

        var infoLbl = new Label
        {
            Text = "✦ 戰前銀凇營地喘息補給已發放：全隊回復 35% 最大生命，並獲得 1 組隨機密文板（開戰前可點擊下方先宣告密文板！）。\n" +
                   "• 破招要點 ①：【寒淵凝視】蓄盾時擊破護甲，可打斷下回合大招【極地湮滅】並使其虛弱易傷！\n" +
                   $"• 破招要點 ②：展開【冰壁形態】並召喚【銀凇冰晶】時，每擊碎 1 枚冰晶立刻反噬 {SamiWillBossCorePower.CrystalBacklashDamage} 傷並減 1 回合冰壁，破壁強制暈眩 1 回合！",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(676f, 0f)
        };
        infoLbl.AddThemeFontSizeOverride("font_size", 13);
        infoLbl.AddThemeColorOverride("font_color", TacticalTheme.TextPrimary);
        infoPanel.AddChild(infoLbl);

        var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        btnRow.AddThemeConstantOverride("separation", 14);
        root.AddChild(btnRow);

        var foldartalBtn = new Button
        {
            Text = "📜 戰前宣告密文板",
            CustomMinimumSize = new Vector2(200f, 44f)
        };
        TacticalTheme.ApplyButtonStyle(foldartalBtn, TacticalButtonKind.SupportBlue, 14);
        foldartalBtn.Pressed += () => SamiFoldartalOverlay.Open(host, initialTab: 0);
        btnRow.AddChild(foldartalBtn);

        bool isMp = runState.Players.Count > 1;
        bool canLaunch = !isMp || Entry.IsAuthoritativeHost();
        var enterBtn = new Button
        {
            Text = canLaunch ? "⚔️ 踏入巍峨銀凇・迎戰薩米的意志" : "⏳ 等待房主點擊開戰...",
            CustomMinimumSize = new Vector2(310f, 44f),
            Disabled = !canLaunch
        };
        TacticalTheme.ApplyButtonStyle(enterBtn, isAlter ? TacticalButtonKind.CrimsonPrimary : TacticalButtonKind.GoldPrimary, 15);
        enterBtn.Pressed += () =>
        {
            if (isMp && Entry.IsAuthoritativeHost())
            {
                ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
                ContractMultiplayerSync.SendAbyssBossSync(localNetId, "launch_sami_will", string.Empty, string.Empty);
            }
            LaunchSamiWillBoss(runState);
        };
        btnRow.AddChild(enterBtn);

        TacticalTheme.AnimateFadeIn(backdrop, 0.20f);
    }

    internal static void OnMultiplayerLaunchReceived()
    {
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null) return;
        LaunchSamiWillBoss(runState);
    }

    private static async Task GrantPreEndingHealAsync(RunState runState)
    {
        using (ContractRewardExecutor.BeginRewardGrantScope())
        {
            try
            {
                foreach (Player p in runState.Players)
                {
                    if (p.Creature == null) continue;
                    int healAmt = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(p.Creature.MaxHp * 0.35m));
                    if (!p.Creature.IsAlive)
                    {
                        p.Creature.SetCurrentHpInternal(Math.Min(p.Creature.MaxHp, healAmt));
                    }
                    else
                    {
                        await CreatureCmd.Heal(p.Creature, healAmt);
                    }
                }
            }
            catch (Exception ex)
            {
                Entry.Logger.Warn($"[{Entry.ModId}] GrantPreEndingHealAsync failed: {ex.Message}");
            }
        }
    }

    internal static void LaunchFromConsole(RunState runState, bool forceAlter, bool openOverlayFirst)
    {
        const string tagId = SamiDlcCatalog.ApexSamiWillId + "_3";
        Entry.ContractState.Modify(runState, s =>
        {
            s.Normalize();
            s.Sami.Enabled = true;
            s.Sami.EndingBossCompleted = false;
            if (!s.SelectedTagIds.Contains(tagId, StringComparer.Ordinal))
            {
                s.SelectedTagIds.Add(tagId);
            }

            if (forceAlter)
            {
                if (!s.Sami.SignedAlterFamilyIds.Contains(SamiDlcCatalog.ApexSamiWillId, StringComparer.Ordinal))
                {
                    s.Sami.SignedAlterFamilyIds.Add(SamiDlcCatalog.ApexSamiWillId);
                }
            }
            else
            {
                s.Sami.SignedAlterFamilyIds.RemoveAll(id => string.Equals(id, SamiDlcCatalog.ApexSamiWillId, StringComparison.Ordinal));
            }
        });

        if (openOverlayFirst)
        {
            _preEndingHealAppliedLocally = false;
            Entry.ContractState.Modify(runState, s => s.Sami.EndingBossSuppliesGranted = false);
            OpenPreBossScreen(runState);
            return;
        }

        if (runState.Players.Count > 1 && Entry.IsAuthoritativeHost())
        {
            ulong localNetId = CollectibleSelectionOverlay.ResolveLocalPlayerNetId(runState);
            ContractMultiplayerSync.SendAbyssBossSync(localNetId, "launch_sami_will", string.Empty, string.Empty);
        }

        LaunchSamiWillBoss(runState);
    }

    private static void LaunchSamiWillBoss(RunState runState)
    {
        if (_enteringBoss) return;
        _enteringBoss = true;

        CloseActive(resetLaunchState: false);
        SamiFoldartalOverlay.CloseActive();
        ContractSelectionOverlay.CloseActive();
        CollectibleSelectionOverlay.CloseActive();

        Entry.ContractState.Modify(runState, s =>
        {
            s.Sami.EndingBossInProgress = true;
        });

        _ = EnterSamiWillBossRoomAsync(runState);
    }

    private static async Task EnterSamiWillBossRoomAsync(RunState runState)
    {
        try
        {
            RunManager? rm = RunManager.Instance;
            if (rm == null) return;

            EncounterModel canonical = ModelDb.Encounter<SamiWillBossEncounter>();
            EncounterModel mutableBoss = (EncounterModel)canonical.ToMutable();
            await rm.EnterRoomDebug(RoomType.Boss, MapPointType.Boss, mutableBoss, showTransition: true);

            // 重置切幕同步器索引，確保單人與多人（含非同步進房的隊友）擊敗 Boss 按繼續時必可觸發 EnterNextAct 通關結算
            SamiEndingBossInterceptPatch.ResetActTransitionIndex(rm);

            DifficultyHudPanel.RefreshActive();
            SamiHudWidget.RefreshActive();
            Entry.Logger.Info($"[{Entry.ModId}] Entered Sami Ending 1 Boss encounter: {canonical.Id}");
        }
        catch (Exception ex)
        {
            _enteringBoss = false;
            Entry.Logger.Error($"[{Entry.ModId}] Failed entering Sami Will Boss room: {ex}");
        }
    }
}

/// <summary>
/// 薩米結局 Boss 與召喚物名稱多語系橋接（繁中／簡中／英文）。
/// </summary>
[HarmonyPatch]
internal static class SamiBossLocalizationPatches
{
    [HarmonyPatch(typeof(MonsterModel), nameof(MonsterModel.Title), MethodType.Getter)]
    [HarmonyPostfix]
    private static void MonsterTitlePostfix(MonsterModel __instance, ref LocString __result)
    {
        string? key = __instance switch
        {
            SamiWillBossMonster => "SAMI_WILL_BOSS.title",
            SamiIceCrystalMinion => "SAMI_ICE_CRYSTAL.title",
            _ => null
        };
        if (key != null)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), key);
        }
    }

    [HarmonyPatch(typeof(EncounterModel), nameof(EncounterModel.Title), MethodType.Getter)]
    [HarmonyPostfix]
    private static void EncounterTitlePostfix(EncounterModel __instance, ref LocString __result)
    {
        if (__instance is SamiWillBossEncounter)
        {
            __result = new LocString(I18NLocTableBridge.GetTableId(Entry.ModId), "SAMI_WILL_ENCOUNTER.title");
        }
    }
}

/// <summary>
/// 開發者控制台快速跳轉指令：`sami_boss` / `sami_boss alter` / `sami_boss overlay`
/// </summary>
internal sealed class SamiBossConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "sami_boss";
    public override string Args => "[normal|alter|overlay]";
    public override string Description => "立即跳轉至銀凇止境結局一 Boss【薩米的意志】（可選參數：alter 異格 540HP / overlay 戰前補給介面）";
    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null)
        {
            return new CmdResult(false, "請先進入一場對局（Run）後再執行 sami_boss。");
        }

        string mode = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "normal";
        bool forceAlter = mode is "alter" or "a" or "ex";
        bool openOverlay = mode is "overlay" or "camp" or "ui";

        Callable.From(() => SamiEndingBossOverlay.LaunchFromConsole(runState, forceAlter, openOverlay)).CallDeferred();

        string msg = openOverlay
            ? "已開啟【薩米的意志】戰前銀凇營地補給介面！"
            : (forceAlter
                ? "正在跳轉至【異格・薩米的意志：永恆冰穹（660 HP）】Boss 戰..."
                : "正在跳轉至【薩米的意志：巍峨銀凇（560 HP）】Boss 戰...");
        return new CmdResult(true, msg);
    }

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        return CompleteArgument(["normal", "alter", "overlay"], args, string.Empty, CompletionType.Subcommand);
    }
}

[HarmonyPatch(typeof(DevConsole), MethodType.Constructor, [typeof(bool)])]
internal static class SamiBossConsoleRegistrationPatch
{
    private static readonly System.Reflection.MethodInfo? RegisterCommandMethod =
        AccessTools.Method(typeof(DevConsole), "RegisterCommand");

    private static void Postfix(DevConsole __instance)
    {
        try
        {
            RegisterCommandMethod?.Invoke(__instance, [new SamiBossConsoleCmd()]);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] Could not register sami_boss console command: {ex.Message}");
        }
    }
}
