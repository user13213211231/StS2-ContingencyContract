using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace ActDifficultyScaler;

/// <summary>
/// ❄️ 銀凇止境 Boss 戰專屬實體冰霜視覺特效、方舟雪原背景與 FMOD 音效引擎：
/// • 捨棄過曝全屏光汙染，改採「深冰藍暗面＋冷青晶面＋深海藍銳邊＋白色高光稜線」實體幾何切面冰晶！
/// • 搭配遊戲內建 FMOD 結冰／冰矛／地裂／重砸／破盾音效、蓄力急抽（Anticipation）與重力拋飛冰塊碎片，大幅強化力量感與打擊回饋！
/// </summary>
public static class SamiBossVfx
{
    // 實體冰晶色票（正常 Alpha 混合，保留明暗立體感，不做過曝泛白光汙染）
    private static readonly Color IceOutline = new(0.06f, 0.16f, 0.30f, 0.96f);
    private static readonly Color IceShadow = new(0.14f, 0.38f, 0.64f, 0.96f);
    private static readonly Color IceBody = new(0.36f, 0.76f, 0.96f, 0.95f);
    private static readonly Color IceHighlight = new(0.84f, 0.96f, 1.00f, 0.96f);
    private static readonly Color VineDark = new(0.08f, 0.24f, 0.28f, 0.96f);
    private static readonly Color VineBody = new(0.20f, 0.62f, 0.66f, 0.95f);
    private static readonly Color VineEdge = new(0.68f, 0.96f, 0.92f, 0.92f);
    private static readonly Color AlterDark = new(0.22f, 0.08f, 0.34f, 0.96f);
    private static readonly Color AlterBody = new(0.56f, 0.28f, 0.84f, 0.95f);
    private static readonly Color AlterEdge = new(0.90f, 0.76f, 1.00f, 0.96f);
    private static readonly Color BreakGold = new(1.00f, 0.82f, 0.30f, 0.96f);

    // 遊戲內建 FMOD 音效事件
    private const string SfxFrostChannel = "event:/sfx/characters/defect/defect_frost_channel";
    private const string SfxGlassChannel = "event:/sfx/characters/defect/defect_glass_channel";
    private const string SfxIceLanceHit = "event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance";
    private const string SfxHeavySmash = "event:/sfx/enemy/enemy_attacks/barricade/living_shield_smash";
    private const string SfxHeavySlam = "event:/sfx/enemy/enemy_attacks/barricade/living_shield_slam";
    private const string SfxVineCast = "event:/sfx/enemy/enemy_attacks/vine_shambler/vine_shambler_cast";
    private const string SfxEarthEruption = "event:/sfx/enemy/enemy_attacks/waterfall_giant/waterfall_giant_eruption";
    private const string SfxGiantStomp = "event:/sfx/enemy/enemy_attacks/waterfall_giant/waterfall_giant_attack_stomp";
    private const string SfxChargeUp = "event:/sfx/enemy/enemy_attacks/cubex_construct/cubex_construct_charge_attack";
    private const string SfxBuffShield = "event:/sfx/enemy/enemy_attacks/aeonglass/aeonglass_buff";
    private const string SfxSummon = "event:/sfx/enemy/enemy_attacks/fogmog/fogmog_summon";
    private const string SfxBlockGain = "event:/sfx/block_gain";
    private const string SfxBlockBreak = "event:/sfx/block_break";
    private const string SfxStun = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_stun";

    private const string BackdropNodeName = "ActDifficultySamiGlacierBackdrop";

    private static Control? GetVfxContainer()
    {
        NCombatRoom? room = NCombatRoom.Instance;
        if (room != null && GodotObject.IsInstanceValid(room) &&
            room.CombatVfxContainer != null && GodotObject.IsInstanceValid(room.CombatVfxContainer))
        {
            return room.CombatVfxContainer;
        }
        return NRun.Instance;
    }

    private static Vector2? TryGetCreaturePos(Creature? creature)
    {
        if (creature == null) return null;
        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room)) return null;
        NCreature? node = room.GetCreatureNodeIncludingDying(creature) ?? room.GetCreatureNode(creature);
        if (node == null || !GodotObject.IsInstanceValid(node)) return null;
        return node.VfxSpawnPosition;
    }

    private static Vector2 ToLocal(Control container, Vector2 globalPos) =>
        container.GetGlobalTransformWithCanvas().AffineInverse() * globalPos;

    public static void PlaySfx(string eventPath, float volume = 1.0f)
    {
        try
        {
            SfxCmd.Play(eventPath, volume);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] SamiBossVfx.PlaySfx('{eventPath}') failed: {ex.Message}");
        }
    }

    // =====================================================================
    // 0. 套用《明日方舟》官方薩米雪原／冰川戰鬥背景（隨戰鬥結束自動釋放）
    // =====================================================================
    public static void ApplySamiGlacierBackdrop(bool isAlter)
    {
        Callable.From(() =>
        {
            NCombatRoom? room = NCombatRoom.Instance;
            if (room == null || !GodotObject.IsInstanceValid(room)) return;
            NCombatBackground? bg = room.Background;
            if (bg == null || !GodotObject.IsInstanceValid(bg)) return;
            if (bg.GetNodeOrNull<Node>(BackdropNodeName) != null) return;

            string relPath = isAlter
                ? "sami/bosses/bg_sami_glacier_alter.png"
                : "sami/bosses/bg_sami_glacier.png";
            Texture2D? tex = TacticalAssetLoader.LoadTexture(relPath);
            if (tex == null) return;

            var holder = new Control
            {
                Name = BackdropNodeName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 20
            };
            holder.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            bg.AddChild(holder);

            var img = new TextureRect
            {
                Texture = tex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = isAlter ? new Color(0.90f, 0.84f, 0.94f, 1f) : new Color(0.88f, 0.93f, 0.98f, 1f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            img.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            holder.AddChild(img);

            // 地面微暗層：讓雪原前景與角色／Boss／血條對比更清晰，不刺眼
            var groundShade = new ColorRect
            {
                Color = isAlter ? new Color(0.05f, 0.02f, 0.09f, 0.34f) : new Color(0.02f, 0.06f, 0.12f, 0.28f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            groundShade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            holder.AddChild(groundShade);
        }).CallDeferred();
    }

    // =====================================================================
    // 1. 【冰凌齊射】Icicle Volley（力量感重製版）：
    //    0.00–0.85s：多枚實體多面切角冰晶長矛在空中「由小到大緩慢凝結成形」，伴隨清脆結冰音效與微微蓄勢顫動
    //    0.85s+：每一矛先向後急抽蓄力 0.09s，再以 0.11s 極速暴射貫穿玩家＋重擊碎冰音效＋實體冰塊重力拋飛＋震屏！
    // =====================================================================
    public static void PlayIcicleVolley(Creature attacker, IEnumerable<Creature> targets, int hitCount)
    {
        var targetList = targets.Where(t => t != null && t.IsAlive).ToList();
        if (targetList.Count == 0) return;

        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? srcGlobal = TryGetCreaturePos(attacker);
            if (container == null || srcGlobal == null) return;

            PlaySfx(SfxFrostChannel, 0.95f);
            Vector2 bossPos = ToLocal(container, srcGlobal.Value);
            int waves = Math.Clamp(hitCount, 1, 5);

            for (int w = 0; w < waves; w++)
            {
                float condenseDelay = w * 0.14f;
                float fireAt = 0.88f + w * 0.22f;

                foreach (Creature target in targetList)
                {
                    Vector2? dstGlobal = TryGetCreaturePos(target);
                    if (dstGlobal == null) continue;
                    // 在 Boss 前上方錯開排列凝結，清楚看見每一把冰矛在空中成型
                    Vector2 hoverPos = bossPos + new Vector2(-150f - w * 38f, -185f + w * 68f);
                    Vector2 dst = ToLocal(container, dstGlobal.Value) + new Vector2((w - 1) * 16f, (w % 2 == 0 ? -16f : 16f));
                    SpawnConcreteIcicleSpear(container, hoverPos, dst, condenseDelay, fireAt, target);
                }
            }
        }).CallDeferred();
    }

    private static void SpawnConcreteIcicleSpear(
        Control container,
        Vector2 hoverPos,
        Vector2 dst,
        float condenseDelay,
        float fireAt,
        Creature target)
    {
        Vector2 dir = (dst - hoverPos).Normalized();
        float angle = dir.Angle();

        var spear = CreateSolidIceSpearNode(scaleMul: 1.0f, isAlter: false);
        spear.Position = hoverPos;
        spear.Rotation = angle;
        spear.Scale = new Vector2(0.06f, 0.06f);
        spear.Modulate = new Color(1f, 1f, 1f, 0f);
        spear.ZIndex = 65;
        container.AddChild(spear);

        // 階段 1：在空中緩慢凝集（0.52s），伴隨碎冰微粒向矛身匯聚
        Tween tw = container.CreateTween();
        if (condenseDelay > 0f) tw.TweenInterval(condenseDelay);
        tw.TweenCallback(Callable.From(() =>
        {
            PlaySfx(SfxGlassChannel, 0.55f);
            if (GodotObject.IsInstanceValid(container))
            {
                SpawnCondenseShards(container, hoverPos, IceBody, count: 6, duration: 0.45f);
            }
        }));
        tw.TweenProperty(spear, "modulate:a", 1.0f, 0.14f);
        tw.Parallel().TweenProperty(spear, "scale", new Vector2(1.06f, 1.06f), 0.50f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        // 空中凝滯鎖定＋微顫蓄力
        float waitBeforeSnap = Math.Max(0.10f, fireAt - condenseDelay - 0.58f);
        tw.TweenProperty(spear, "position", hoverPos + new Vector2(0f, -6f), waitBeforeSnap * 0.5f);
        tw.TweenProperty(spear, "position", hoverPos + new Vector2(0f, 4f), waitBeforeSnap * 0.5f);

        // 階段 2：忽然向後急抽蓄力（0.09s）→ 極速暴射貫穿（0.11s）！
        tw.TweenProperty(spear, "position", hoverPos - dir * 44f, 0.09f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tw.TweenCallback(Callable.From(() => PlaySfx(SfxIceLanceHit, 0.90f)));
        tw.TweenProperty(spear, "position", dst, 0.11f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.In);
        tw.Parallel().TweenProperty(spear, "scale", new Vector2(1.30f, 0.84f), 0.11f);

        // 命中爆發：重擊碎冰音效＋實體冰塊重力四散＋銳利破空殘線＋震屏
        tw.TweenCallback(Callable.From(() =>
        {
            PlaySfx(SfxBlockBreak, 0.85f);
            if (GodotObject.IsInstanceValid(container))
            {
                SpawnSharpSlashTrail(container, hoverPos - dir * 30f, dst, IceHighlight, width: 8f, duration: 0.24f);
                SpawnImpactCross(container, dst, IceHighlight, size: 78f);
                SpawnGravityIceDebris(container, dst, isAlter: false, count: 10, power: 1.0f);
                ShakeContainer(container, strength: 10f, duration: 0.20f);
                TryPlaySplash(target, IceBody);
            }
            if (GodotObject.IsInstanceValid(spear)) spear.QueueFree();
        }));
    }

    // =====================================================================
    // 2. 【自然湧動】Natural Surge（具體地裂＋實體冰棘藤蔓破土夾擊）：
    //    0.00–0.68s：腳下展開深暗色冰裂縫網＋蓄力低鳴音效
    //    0.68s：7 根帶暗邊與晶面陰影的實體冰封荊棘猛然破土刺穿＋重岩爆裂音效＋碎冰拋飛！
    // =====================================================================
    public static void PlayNaturalSurge(Creature attacker, IEnumerable<Creature> targets)
    {
        var targetList = targets.Where(t => t != null && t.IsAlive).ToList();
        if (targetList.Count == 0) return;

        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            if (container == null) return;

            PlaySfx(SfxVineCast, 0.95f);

            foreach (Creature target in targetList)
            {
                Vector2? dstGlobal = TryGetCreaturePos(target);
                if (dstGlobal == null) continue;
                Vector2 dst = ToLocal(container, dstGlobal.Value);

                // 先在腳下刻出清晰地面冰裂紋（0.00–1.50s）
                SpawnGroundFissure(container, dst + new Vector2(0f, 84f), VineDark, VineEdge, width: 220f, duration: 1.55f);

                // 0.68s 破土重刺
                Tween eruptTw = container.CreateTween();
                eruptTw.TweenInterval(0.68f);
                eruptTw.TweenCallback(Callable.From(() =>
                {
                    PlaySfx(SfxEarthEruption, 0.95f);
                    PlaySfx(SfxBlockBreak, 0.70f);
                    if (!GodotObject.IsInstanceValid(container)) return;
                    SpawnConcreteFrostVines(container, dst);
                    SpawnGravityIceDebris(container, dst + new Vector2(0f, 40f), isAlter: false, count: 12, power: 1.15f);
                    ShakeContainer(container, strength: 13f, duration: 0.30f);
                    TryPlaySplash(target, VineBody);
                }));
            }
        }).CallDeferred();
    }

    private static void SpawnConcreteFrostVines(Control container, Vector2 center)
    {
        float[] xs = [-88f, -56f, -26f, 0f, 26f, 56f, 88f];
        float[] hs = [130f, 185f, 225f, 265f, 220f, 180f, 125f];
        float[] tilts = [0.22f, 0.14f, 0.06f, 0.0f, -0.06f, -0.14f, -0.22f]; // 微向內夾擊感

        for (int i = 0; i < xs.Length; i++)
        {
            float h = hs[i];
            var spikeRoot = new Node2D
            {
                Position = center + new Vector2(xs[i], 92f),
                Rotation = tilts[i],
                Scale = new Vector2(0.85f, 0.02f),
                ZIndex = 62
            };
            container.AddChild(spikeRoot);

            // 深色外框輪廓
            spikeRoot.AddChild(new Polygon2D
            {
                Polygon =
                [
                    new Vector2(0f, -h - 6f),
                    new Vector2(22f, -h * 0.28f),
                    new Vector2(15f, 4f),
                    new Vector2(-15f, 4f),
                    new Vector2(-22f, -h * 0.28f)
                ],
                Color = VineDark
            });
            // 左暗面
            spikeRoot.AddChild(new Polygon2D
            {
                Polygon =
                [
                    new Vector2(0f, -h),
                    new Vector2(0f, 0f),
                    new Vector2(-11f, 0f),
                    new Vector2(-17f, -h * 0.30f)
                ],
                Color = VineBody
            });
            // 右亮晶面
            spikeRoot.AddChild(new Polygon2D
            {
                Polygon =
                [
                    new Vector2(0f, -h),
                    new Vector2(17f, -h * 0.30f),
                    new Vector2(11f, 0f),
                    new Vector2(0f, 0f)
                ],
                Color = IceBody
            });
            // 銳利冰稜高光線
            spikeRoot.AddChild(new Line2D
            {
                Points = [new Vector2(0f, -h), new Vector2(2f, -h * 0.12f)],
                Width = 3f,
                DefaultColor = VineEdge
            });

            Tween tw = container.CreateTween();
            tw.TweenInterval(Math.Abs(i - 3) * 0.03f);
            tw.TweenProperty(spikeRoot, "scale", new Vector2(1.06f, 1.08f), 0.11f)
                .SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
            tw.TweenProperty(spikeRoot, "scale", new Vector2(1.0f, 1.0f), 0.08f);
            tw.TweenInterval(0.46f);
            tw.TweenProperty(spikeRoot, "modulate:a", 0.0f, 0.36f);
            tw.Parallel().TweenProperty(spikeRoot, "scale:y", 0.25f, 0.36f);
            tw.TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(spikeRoot)) spikeRoot.QueueFree();
            }));
        }
    }

    // =====================================================================
    // 3. 【寒淵凝視・極地蓄盾】Glacial Gaze：
    //    6 片實體六角冰盾稜片從四周凝結並猛然合攏鎖定於 Boss 周圍（清脆結盾音效）
    // =====================================================================
    public static void PlayGlacialGaze(Creature boss)
    {
        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? posGlobal = TryGetCreaturePos(boss);
            if (container == null || posGlobal == null) return;

            PlaySfx(SfxBuffShield, 0.90f);
            PlaySfx(SfxFrostChannel, 0.75f);
            Vector2 center = ToLocal(container, posGlobal.Value);

            for (int i = 0; i < 6; i++)
            {
                float ang = i * (Mathf.Tau / 6f) - Mathf.Pi * 0.5f;
                Vector2 outerPos = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 235f;
                Vector2 lockedPos = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 135f;

                var plate = CreateSolidCrystalPlate(scale: 1.0f, isAlter: false);
                plate.Position = outerPos;
                plate.Rotation = ang + Mathf.Pi * 0.5f;
                plate.Scale = new Vector2(0.15f, 0.15f);
                plate.Modulate = new Color(1f, 1f, 1f, 0f);
                plate.ZIndex = 64;
                container.AddChild(plate);

                Tween tw = container.CreateTween();
                tw.TweenInterval(i * 0.06f);
                tw.TweenProperty(plate, "modulate:a", 1.0f, 0.14f);
                tw.Parallel().TweenProperty(plate, "scale", new Vector2(1.05f, 1.05f), 0.34f)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
                tw.TweenInterval(0.30f);
                // 猛然向內鎖定合盾！
                tw.TweenProperty(plate, "position", lockedPos, 0.14f)
                    .SetTrans(Tween.TransitionType.Expo)
                    .SetEase(Tween.EaseType.In);
                if (i == 0)
                {
                    tw.TweenCallback(Callable.From(() =>
                    {
                        PlaySfx(SfxBlockGain, 1.0f);
                        if (GodotObject.IsInstanceValid(container))
                        {
                            ShakeContainer(container, strength: 6f, duration: 0.16f);
                        }
                    }));
                }
                tw.TweenInterval(0.34f);
                tw.TweenProperty(plate, "modulate:a", 0.0f, 0.30f);
                tw.TweenCallback(Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(plate)) plate.QueueFree();
                }));
            }
        }).CallDeferred();
    }

    // =====================================================================
    // 4. 【極地湮滅・終局大招】Polar Annihilation（巨型實體冰隕墜擊重砸！）：
    //    0.00–0.88s：玩家高空緩慢凝結出一座「巨型實體多面稜冰隕石柱」，地面浮現壓迫陰影與蓄能嗡鳴
    //    0.88s：微提蓄力 0.08s → 以 0.13s 雷霆萬鈞之勢垂直轟墜砸穿地面！
    //    命中：重砸＋破冰雙重音效＋劇烈震屏＋地面龜裂坑紋＋20 塊帶重力拋飛的實體大冰岩！
    // =====================================================================
    public static void PlayPolarAnnihilation(Creature boss, IEnumerable<Creature> targets, bool isAlter)
    {
        var targetList = targets.Where(t => t != null && t.IsAlive).ToList();
        if (targetList.Count == 0) return;

        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            if (container == null) return;

            PlaySfx(SfxChargeUp, 0.95f);
            PlaySfx(SfxFrostChannel, 0.85f);

            foreach (Creature target in targetList)
            {
                Vector2? dstGlobal = TryGetCreaturePos(target);
                if (dstGlobal == null) continue;
                Vector2 dst = ToLocal(container, dstGlobal.Value);
                SpawnFallingGlacierObelisk(container, dst, isAlter, target);
            }
        }).CallDeferred();
    }

    private static void SpawnFallingGlacierObelisk(Control container, Vector2 dst, bool isAlter, Creature target)
    {
        Vector2 hoverPos = dst + new Vector2(0f, -390f);

        // 地面壓迫暗影（隨冰隕凝結逐漸變深變寬，極具重量感）
        var groundShadow = new Polygon2D
        {
            Position = dst + new Vector2(0f, 84f),
            Scale = new Vector2(0.20f, 0.20f),
            Polygon = CreateEllipsePoly(120f, 28f, 16),
            Color = new Color(0.02f, 0.05f, 0.12f, 0.58f),
            ZIndex = 56
        };
        container.AddChild(groundShadow);

        // 巨型實體稜柱冰隕（向下尖刺）
        var obelisk = CreateSolidIceSpearNode(scaleMul: 2.35f, isAlter: isAlter);
        obelisk.Position = hoverPos;
        obelisk.Rotation = Mathf.Pi * 0.5f; // 尖端直指正下方
        obelisk.Scale = new Vector2(0.10f, 0.10f);
        obelisk.Modulate = new Color(1f, 1f, 1f, 0f);
        obelisk.ZIndex = 68;
        container.AddChild(obelisk);

        // 空中凝集冰屑向巨冰匯聚
        SpawnCondenseShards(container, hoverPos, isAlter ? AlterBody : IceBody, count: 14, duration: 0.72f);

        Tween tw = container.CreateTween();
        // 0.00–0.68s：巨冰緩慢凝結現身
        tw.TweenProperty(obelisk, "modulate:a", 1.0f, 0.18f);
        tw.Parallel().TweenProperty(obelisk, "scale", new Vector2(1.05f, 1.05f), 0.66f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(groundShadow, "scale", new Vector2(1.0f, 1.0f), 0.66f);

        // 0.68–0.88s：懸空微震＋向上微提蓄勢
        tw.TweenProperty(obelisk, "position", hoverPos + new Vector2(0f, -42f), 0.18f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        // 0.88–1.01s：垂直轟墜砸穿地面！！
        tw.TweenCallback(Callable.From(() => PlaySfx(SfxHeavySmash, 1.0f)));
        tw.TweenProperty(obelisk, "position", dst + new Vector2(0f, -42f), 0.13f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.In);
        tw.Parallel().TweenProperty(obelisk, "scale", new Vector2(1.22f, 0.86f), 0.13f);

        // 砸地重擊瞬間！
        tw.TweenCallback(Callable.From(() =>
        {
            PlaySfx(SfxGiantStomp, 1.0f);
            PlaySfx(SfxBlockBreak, 0.95f);
            if (GodotObject.IsInstanceValid(container))
            {
                SpawnGroundFissure(container, dst + new Vector2(0f, 84f), isAlter ? AlterDark : IceOutline, isAlter ? AlterEdge : IceHighlight, width: 320f, duration: 1.45f);
                SpawnImpactCross(container, dst, isAlter ? AlterEdge : IceHighlight, size: 145f);
                SpawnGravityIceDebris(container, dst + new Vector2(0f, 35f), isAlter: isAlter, count: 20, power: 1.55f);
                ShakeContainer(container, strength: 20f, duration: 0.48f);
                TryPlaySplash(target, isAlter ? AlterBody : IceBody);
            }
        }));

        // 巨冰插地微停 0.24s 後碎裂消散（強化「砸實了」的重量感！）
        tw.TweenProperty(obelisk, "scale", new Vector2(1.0f, 1.0f), 0.06f);
        tw.TweenInterval(0.24f);
        tw.TweenProperty(obelisk, "modulate:a", 0.0f, 0.26f);
        tw.Parallel().TweenProperty(groundShadow, "modulate:a", 0.0f, 0.26f);
        tw.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(obelisk)) obelisk.QueueFree();
            if (GodotObject.IsInstanceValid(groundShadow)) groundShadow.QueueFree();
        }));
    }

    // =====================================================================
    // 5. 【冰壁形態展開】Ice Wall Awaken：三座實體多面冰川岩柱重重拔地而起＋重岩落地音效
    // =====================================================================
    public static void PlayIceWallAwaken(Creature boss, bool isAlter)
    {
        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? posGlobal = TryGetCreaturePos(boss);
            if (container == null || posGlobal == null) return;

            PlaySfx(SfxSummon, 0.95f);
            PlaySfx(SfxHeavySlam, 0.95f);
            PlaySfx(SfxFrostChannel, 0.80f);

            Vector2 center = ToLocal(container, posGlobal.Value);
            ShakeContainer(container, strength: 12f, duration: 0.36f);
            SpawnGroundFissure(container, center + new Vector2(-120f, 92f), isAlter ? AlterDark : IceOutline, isAlter ? AlterEdge : IceHighlight, width: 320f, duration: 1.40f);
            SpawnGravityIceDebris(container, center + new Vector2(-120f, 70f), isAlter: isAlter, count: 14, power: 1.15f);

            float[] xs = [-215f, -155f, -95f];
            float[] hs = [220f, 305f, 250f];
            for (int i = 0; i < 3; i++)
            {
                var pillar = CreateSolidGlacierMonolith(width: 78f, height: hs[i], isAlter: isAlter);
                pillar.Position = center + new Vector2(xs[i], 96f);
                pillar.Scale = new Vector2(1.0f, 0.04f);
                pillar.ZIndex = 63 + i;
                container.AddChild(pillar);

                Tween tw = container.CreateTween();
                tw.TweenInterval(i * 0.09f);
                tw.TweenProperty(pillar, "scale:y", 1.06f, 0.16f)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
                tw.TweenProperty(pillar, "scale:y", 1.0f, 0.08f);
                tw.TweenInterval(0.68f);
                tw.TweenProperty(pillar, "modulate:a", 0.0f, 0.42f);
                tw.TweenCallback(Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(pillar)) pillar.QueueFree();
                }));
            }
        }).CallDeferred();
    }

    // =====================================================================
    // 6. 【銀凇冰晶擊碎・34 反噬】Crystal Backlash：冰晶粉碎爆裂＋實體反噬冰槍貫穿本體！
    // =====================================================================
    public static void PlayCrystalBacklash(Creature crystal, Creature boss)
    {
        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? srcGlobal = TryGetCreaturePos(crystal);
            Vector2? dstGlobal = TryGetCreaturePos(boss);
            if (container == null || dstGlobal == null) return;

            PlaySfx(SfxBlockBreak, 1.0f);
            Vector2 dst = ToLocal(container, dstGlobal.Value);
            Vector2 src = srcGlobal != null ? ToLocal(container, srcGlobal.Value) : dst + new Vector2(-220f, 20f);

            SpawnGravityIceDebris(container, src, isAlter: false, count: 14, power: 1.25f);

            var bolt = CreateSolidIceSpearNode(scaleMul: 1.35f, isAlter: true);
            bolt.Position = src;
            bolt.Rotation = (dst - src).Angle();
            bolt.ZIndex = 68;
            container.AddChild(bolt);

            Tween tw = container.CreateTween();
            tw.TweenProperty(bolt, "position", dst, 0.18f)
                .SetTrans(Tween.TransitionType.Expo)
                .SetEase(Tween.EaseType.In);
            tw.TweenCallback(Callable.From(() =>
            {
                PlaySfx(SfxHeavySmash, 0.95f);
                if (GodotObject.IsInstanceValid(container))
                {
                    SpawnSharpSlashTrail(container, src, dst, AlterEdge, width: 12f, duration: 0.34f);
                    SpawnImpactCross(container, dst, AlterEdge, size: 120f);
                    SpawnGravityIceDebris(container, dst, isAlter: true, count: 14, power: 1.3f);
                    ShakeContainer(container, strength: 14f, duration: 0.30f);
                    TryPlaySplash(boss, AlterBody);
                }
                if (GodotObject.IsInstanceValid(bolt)) bolt.QueueFree();
            }));
        }).CallDeferred();
    }

    // =====================================================================
    // 7. 【破甲打斷！】Charge Broken：重脆破盾音效＋金色與冰藍實體碎盾飛散！
    // =====================================================================
    public static void PlayChargeBroken(Creature boss)
    {
        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? posGlobal = TryGetCreaturePos(boss);
            if (container == null || posGlobal == null) return;

            PlaySfx(SfxBlockBreak, 1.0f);
            PlaySfx(SfxStun, 0.95f);
            Vector2 center = ToLocal(container, posGlobal.Value);

            SpawnImpactCross(container, center, BreakGold, size: 140f);
            SpawnGravityIceDebris(container, center, isAlter: false, count: 16, power: 1.35f, goldAccent: true);
            ShakeContainer(container, strength: 15f, duration: 0.32f);
            TryPlaySplash(boss, BreakGold);
        }).CallDeferred();
    }

    // =====================================================================
    // 8. 【冰晶共鳴】Crystal Resonance：補甲能量束＋實體冰矛
    // =====================================================================
    public static void PlayCrystalResonance(Creature crystal, Creature? boss, IEnumerable<Creature> targets)
    {
        var targetList = targets.Where(t => t != null && t.IsAlive).ToList();
        Callable.From(() =>
        {
            Control? container = GetVfxContainer();
            Vector2? srcGlobal = TryGetCreaturePos(crystal);
            if (container == null || srcGlobal == null) return;
            Vector2 src = ToLocal(container, srcGlobal.Value);

            Vector2? bossGlobal = TryGetCreaturePos(boss);
            if (bossGlobal != null)
            {
                PlaySfx(SfxBlockGain, 0.70f);
                SpawnSharpSlashTrail(container, src, ToLocal(container, bossGlobal.Value), IceBody, width: 9f, duration: 0.42f);
            }

            foreach (Creature t in targetList)
            {
                Vector2? dstGlobal = TryGetCreaturePos(t);
                if (dstGlobal == null) continue;
                SpawnConcreteIcicleSpear(container, src + new Vector2(-24f, -32f), ToLocal(container, dstGlobal.Value), 0.0f, 0.46f, t);
            }
        }).CallDeferred();
    }

    // =====================================================================
    // 實體多面立體冰晶幾何建構器（含外框陰影＋主體暗面＋高光晶面＋白色稜線）
    // =====================================================================
    private static Node2D CreateSolidIceSpearNode(float scaleMul, bool isAlter)
    {
        var root = new Node2D();
        Color outline = isAlter ? AlterDark : IceOutline;
        Color darkFacet = isAlter ? new Color(0.38f, 0.14f, 0.62f, 0.96f) : IceShadow;
        Color litFacet = isAlter ? AlterBody : IceBody;
        Color ridge = isAlter ? AlterEdge : IceHighlight;

        float s = scaleMul;
        // 1. 深色外框（賦予漫畫／方舟風格銳利輪廓）
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(82f * s, 0f),
                new Vector2(18f * s, -22f * s),
                new Vector2(-64f * s, -6f * s),
                new Vector2(-78f * s, 0f),
                new Vector2(-64f * s, 6f * s),
                new Vector2(18f * s, 22f * s)
            ],
            Color = outline
        });
        // 2. 下半暗晶面
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(74f * s, 0f),
                new Vector2(16f * s, 17f * s),
                new Vector2(-64f * s, 3f * s),
                new Vector2(-70f * s, 0f)
            ],
            Color = darkFacet
        });
        // 3. 上半亮晶面
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(74f * s, 0f),
                new Vector2(-70f * s, 0f),
                new Vector2(-64f * s, -3f * s),
                new Vector2(16f * s, -17f * s)
            ],
            Color = litFacet
        });
        // 4. 銳利中軸反光稜
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(68f * s, 0f),
                new Vector2(16f * s, -8f * s),
                new Vector2(-46f * s, -1f * s),
                new Vector2(16f * s, 2f * s)
            ],
            Color = ridge
        });
        // 5. 側面小冰棘翼
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(10f * s, -14f * s),
                new Vector2(-18f * s, -26f * s),
                new Vector2(-24f * s, -10f * s)
            ],
            Color = litFacet
        });
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(10f * s, 14f * s),
                new Vector2(-18f * s, 26f * s),
                new Vector2(-24f * s, 10f * s)
            ],
            Color = darkFacet
        });

        return root;
    }

    private static Node2D CreateSolidCrystalPlate(float scale, bool isAlter)
    {
        var root = new Node2D();
        float s = scale;
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(0f, -34f * s),
                new Vector2(28f * s, -14f * s),
                new Vector2(22f * s, 24f * s),
                new Vector2(0f, 34f * s),
                new Vector2(-22f * s, 24f * s),
                new Vector2(-28f * s, -14f * s)
            ],
            Color = isAlter ? AlterDark : IceOutline
        });
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(0f, -28f * s),
                new Vector2(22f * s, -11f * s),
                new Vector2(17f * s, 20f * s),
                new Vector2(0f, 28f * s)
            ],
            Color = isAlter ? AlterBody : IceBody
        });
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(0f, -28f * s),
                new Vector2(0f, 28f * s),
                new Vector2(-17f * s, 20f * s),
                new Vector2(-22f * s, -11f * s)
            ],
            Color = isAlter ? new Color(0.36f, 0.14f, 0.58f, 0.95f) : IceShadow
        });
        root.AddChild(new Line2D
        {
            Points = [new Vector2(0f, -26f * s), new Vector2(0f, 26f * s)],
            Width = 3f,
            DefaultColor = isAlter ? AlterEdge : IceHighlight
        });
        return root;
    }

    private static Node2D CreateSolidGlacierMonolith(float width, float height, bool isAlter)
    {
        var root = new Node2D();
        float hw = width * 0.5f;
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(-hw * 0.25f, -height - 6f),
                new Vector2(hw * 0.95f, -height * 0.72f),
                new Vector2(hw + 4f, 4f),
                new Vector2(-hw - 4f, 4f),
                new Vector2(-hw * 0.92f, -height * 0.78f)
            ],
            Color = isAlter ? AlterDark : IceOutline
        });
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(-hw * 0.22f, -height),
                new Vector2(0f, 0f),
                new Vector2(-hw, 0f),
                new Vector2(-hw * 0.85f, -height * 0.76f)
            ],
            Color = isAlter ? new Color(0.36f, 0.14f, 0.60f, 0.95f) : IceShadow
        });
        root.AddChild(new Polygon2D
        {
            Polygon =
            [
                new Vector2(-hw * 0.22f, -height),
                new Vector2(hw * 0.88f, -height * 0.70f),
                new Vector2(hw, 0f),
                new Vector2(0f, 0f)
            ],
            Color = isAlter ? AlterBody : IceBody
        });
        root.AddChild(new Line2D
        {
            Points = [new Vector2(-hw * 0.22f, -height), new Vector2(0f, -8f)],
            Width = 4f,
            DefaultColor = isAlter ? AlterEdge : IceHighlight
        });
        return root;
    }

    // =====================================================================
    // 物理感打擊反饋原語（空中凝集碎屑、重力拋飛冰塊、地裂紋、銳利十字閃斬）
    // =====================================================================
    private static void SpawnCondenseShards(Control container, Vector2 center, Color tint, int count, float duration)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = i * (Mathf.Tau / Math.Max(1, count)) + 0.3f;
            float dist = 62f + (i % 3) * 26f;
            Vector2 startPos = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
            var mote = new Polygon2D
            {
                Position = startPos,
                Rotation = ang,
                Polygon = [new Vector2(7f, 0f), new Vector2(0f, -4f), new Vector2(-6f, 0f), new Vector2(0f, 4f)],
                Color = i % 2 == 0 ? IceHighlight : tint,
                Modulate = new Color(1f, 1f, 1f, 0f),
                ZIndex = 64
            };
            container.AddChild(mote);

            Tween tw = container.CreateTween();
            tw.TweenInterval((i % 4) * 0.04f);
            tw.TweenProperty(mote, "modulate:a", 0.95f, 0.08f);
            tw.Parallel().TweenProperty(mote, "position", center, duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tw.TweenProperty(mote, "modulate:a", 0.0f, 0.06f);
            tw.TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(mote)) mote.QueueFree();
            }));
        }
    }

    /// <summary>帶真實重力拋物線與高速自轉的實體碎冰塊爆散（飛起 → 墜地消散）。</summary>
    private static void SpawnGravityIceDebris(Control container, Vector2 origin, bool isAlter, int count, float power, bool goldAccent = false)
    {
        for (int i = 0; i < count; i++)
        {
            float frac = (float)i / Math.Max(1, count);
            float spreadX = ((frac - 0.5f) * 2.0f + ((i % 3) - 1) * 0.18f) * 195f * power;
            float apexY = -(85f + (i % 4) * 44f) * power;
            float landY = 70f + (i % 3) * 32f;
            float size = (9f + (i % 4) * 4.5f) * Math.Min(1.35f, power);

            Color fill = goldAccent && i % 3 == 0
                ? BreakGold
                : (isAlter
                    ? (i % 2 == 0 ? AlterBody : AlterEdge)
                    : (i % 3 == 0 ? IceHighlight : (i % 2 == 0 ? IceBody : IceShadow)));

            var chunk = new Node2D
            {
                Position = origin + new Vector2(((i * 37) % 30) - 15f, ((i * 23) % 24) - 12f),
                Rotation = i * 0.7f,
                ZIndex = 69
            };
            container.AddChild(chunk);

            // 深色外框＋立體冰塊本體
            chunk.AddChild(new Polygon2D
            {
                Polygon =
                [
                    new Vector2(size * 1.15f, -size * 0.25f),
                    new Vector2(size * 0.25f, -size * 1.0f),
                    new Vector2(-size * 1.05f, -size * 0.15f),
                    new Vector2(-size * 0.35f, size * 0.95f),
                    new Vector2(size * 0.85f, size * 0.65f)
                ],
                Color = isAlter ? AlterDark : IceOutline
            });
            chunk.AddChild(new Polygon2D
            {
                Polygon =
                [
                    new Vector2(size * 0.90f, -size * 0.18f),
                    new Vector2(size * 0.18f, -size * 0.78f),
                    new Vector2(-size * 0.82f, -size * 0.10f),
                    new Vector2(-size * 0.28f, size * 0.74f),
                    new Vector2(size * 0.68f, size * 0.50f)
                ],
                Color = fill
            });

            Vector2 peakPos = origin + new Vector2(spreadX * 0.52f, apexY);
            Vector2 endPos = origin + new Vector2(spreadX, landY);
            float upTime = 0.19f + (i % 3) * 0.03f;
            float downTime = 0.26f + (i % 3) * 0.04f;

            Tween tw = container.CreateTween();
            tw.TweenProperty(chunk, "position:x", peakPos.X, upTime);
            tw.Parallel().TweenProperty(chunk, "position:y", peakPos.Y, upTime)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tw.Parallel().TweenProperty(chunk, "rotation", chunk.Rotation + (i % 2 == 0 ? 4.2f : -4.2f), upTime + downTime);

            tw.TweenProperty(chunk, "position:x", endPos.X, downTime);
            tw.Parallel().TweenProperty(chunk, "position:y", endPos.Y, downTime)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tw.Parallel().TweenProperty(chunk, "modulate:a", 0.0f, downTime * 0.75f).SetDelay(downTime * 0.25f);
            tw.TweenCallback(Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(chunk)) chunk.QueueFree();
            }));
        }
    }

    private static void SpawnGroundFissure(Control container, Vector2 center, Color darkCol, Color rimCol, float width, float duration)
    {
        var root = new Node2D { Position = center, ZIndex = 57 };
        container.AddChild(root);

        Vector2[][] branches =
        [
            [new Vector2(-width * 0.5f, 4f), new Vector2(-width * 0.22f, -9f), new Vector2(0f, 0f), new Vector2(width * 0.24f, 8f), new Vector2(width * 0.5f, -3f)],
            [new Vector2(-width * 0.36f, 16f), new Vector2(-width * 0.10f, 3f), new Vector2(width * 0.18f, -12f), new Vector2(width * 0.40f, 10f)],
            [new Vector2(-width * 0.18f, -15f), new Vector2(0f, 0f), new Vector2(width * 0.14f, 18f)]
        ];

        foreach (Vector2[] pts in branches)
        {
            root.AddChild(new Line2D { Points = pts, Width = 8f, DefaultColor = darkCol, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round });
            root.AddChild(new Line2D { Points = pts, Width = 2.8f, DefaultColor = rimCol, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round });
        }

        root.Scale = new Vector2(0.15f, 0.40f);
        Tween tw = container.CreateTween();
        tw.TweenProperty(root, "scale", new Vector2(1.0f, 1.0f), 0.14f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tw.TweenInterval(Math.Max(0.20f, duration - 0.50f));
        tw.TweenProperty(root, "modulate:a", 0.0f, 0.36f);
        tw.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root)) root.QueueFree();
        }));
    }

    private static void SpawnSharpSlashTrail(Control container, Vector2 src, Vector2 dst, Color tint, float width, float duration)
    {
        var line = new Line2D
        {
            Points = [src, dst],
            Width = width,
            DefaultColor = tint,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            ZIndex = 64
        };
        container.AddChild(line);

        Tween tw = container.CreateTween();
        tw.TweenProperty(line, "width", 0.5f, duration);
        tw.Parallel().TweenProperty(line, "modulate:a", 0.0f, duration);
        tw.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(line)) line.QueueFree();
        }));
    }

    private static void SpawnImpactCross(Control container, Vector2 center, Color tint, float size)
    {
        var root = new Node2D { Position = center, Rotation = 0.28f, Scale = new Vector2(0.3f, 0.3f), ZIndex = 68 };
        container.AddChild(root);

        root.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(size, 0f), new Vector2(0f, -8f), new Vector2(-size, 0f), new Vector2(0f, 8f)],
            Color = tint
        });
        root.AddChild(new Polygon2D
        {
            Polygon = [new Vector2(0f, -size * 0.72f), new Vector2(7f, 0f), new Vector2(0f, size * 0.72f), new Vector2(-7f, 0f)],
            Color = tint
        });

        Tween tw = container.CreateTween();
        tw.TweenProperty(root, "scale", new Vector2(1.18f, 1.18f), 0.09f)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        tw.TweenProperty(root, "modulate:a", 0.0f, 0.16f);
        tw.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root)) root.QueueFree();
        }));
    }

    private static Vector2[] CreateEllipsePoly(float rx, float ry, int segs)
    {
        var pts = new Vector2[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = i * (Mathf.Tau / segs);
            pts[i] = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        return pts;
    }

    private static void ShakeContainer(Control container, float strength, float duration)
    {
        Vector2 origin = container.Position;
        Tween tw = container.CreateTween();
        int steps = 8;
        float stepDur = duration / steps;
        for (int i = 0; i < steps; i++)
        {
            float decay = 1f - (float)i / steps;
            float dx = (i % 2 == 0 ? 1f : -1f) * strength * decay;
            float dy = (i % 3 == 0 ? -0.65f : 0.55f) * strength * decay;
            tw.TweenProperty(container, "position", origin + new Vector2(dx, dy), stepDur);
        }
        tw.TweenProperty(container, "position", origin, 0.04f);
    }

    private static void TryPlaySplash(Creature target, Color color)
    {
        try
        {
            NCombatRoom.Instance?.PlaySplashVfx(target, color);
        }
        catch (Exception ex)
        {
            Entry.Logger.Warn($"[{Entry.ModId}] SamiBossVfx.TryPlaySplash failed: {ex.Message}");
        }
    }
}
