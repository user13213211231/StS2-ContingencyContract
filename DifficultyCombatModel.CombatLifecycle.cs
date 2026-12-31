using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Models;

namespace ActDifficultyScaler;

public sealed partial class DifficultyCombatModel
{
    /// <summary>
    /// 多階段 Boss 死亡復活不掉合約 Buff：僅保留本模組自訂 Buff，或已簽署合約時由合約賦予的敵方強化 Buff，
    /// 絕不影響無合約原版對局的任何敵人死亡清除行為。
    /// </summary>
    public override bool ShouldPowerBeRemovedOnDeath(PowerModel power)
    {
        if (power?.Owner?.Side != CombatSide.Enemy || power.Type != PowerType.Buff)
        {
            return true;
        }

        // 本模組自訂狀態（終極協議、薩米詞條、偏折力場等）一律保留，防止多階段轉階遺失
        if (power.GetType().Assembly == typeof(Entry).Assembly)
        {
            return false;
        }

        // 原版 Buff（如力量、人工製品、荊棘等）僅在當前對局確實簽有合約且合約會賦予敵方強化時保留
        IRunState? runState = power.Owner.CombatState?.RunState ?? CurrentRunState;
        if (runState != null &&
            Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts is { SelectedTagIds.Count: > 0 })
        {
            Type pType = power.GetType();
            if (contracts.GetEnemyStartPowers().Any(g => g.PowerType == pType))
            {
                return false;
            }
        }

        return true;
    }

    private static Task ApplyVolatileSlugAsync(
        PlayerChoiceContext choiceContext,
        IEnumerable<Creature> targets,
        ContractRunState contracts)
    {
        if (contracts.VolatileSlugDeathDamage <= 0)
        {
            return Task.CompletedTask;
        }

        return PowerCmd.Apply<VolatileSlugPower>(choiceContext, targets, contracts.VolatileSlugDeathDamage, null, null);
    }

    /// <summary>
    /// 若多階段 Boss 或召喚物在戰鬥中途以全新 Creature 實例登場，自動補上本場危機合約的敵方強化狀態！
    /// </summary>
    public override async Task AfterCreatureAddedToCombat(Creature creature)
    {
        if (creature == null || creature.Side != CombatSide.Enemy || !creature.IsAlive)
        {
            return;
        }

        uint cid = creature.CombatId ?? 0u;
        if (cid != 0u && !_contractBuffedEnemyIds.Add(cid))
        {
            return;
        }

        IRunState? runState = creature.CombatState?.RunState ?? CurrentRunState ?? RunManager.Instance?.DebugOnlyGetState();
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.SelectedTagIds.Count == 0)
        {
            return;
        }

        var choiceContext = new BlockingPlayerChoiceContext();
        int playerCount = Math.Max(1, creature.CombatState?.PlayerCreatures.Count ?? runState.Players.Count);
        Creature[] singleList = [creature];

        if (contracts.EnemyStartBlock > 0)
        {
            await CreatureCmd.GainBlock(creature, contracts.EnemyStartBlock * playerCount, ValueProp.Unpowered, null, fast: true);
        }

        foreach (ContractPowerGrant grant in contracts.GetEnemyStartPowers())
        {
            await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, singleList, grant.Amount);
        }

        int deflectionStacks = contracts.GetEffectiveDeflectionFieldStacks(playerCount);
        if (deflectionStacks > 0)
        {
            await PowerCmd.Apply<DeflectionFieldPower>(choiceContext, creature, deflectionStacks, null, null);
        }

        await ApplyVolatileSlugAsync(choiceContext, singleList, contracts);

        if (contracts.ManfredDodgeActive)
        {
            int manfredLayers = playerCount >= 3 ? 2 : 1;
            await PowerCmd.Apply<MilitaryTrainingPower>(choiceContext, creature, manfredLayers, null, null);
        }
    }

    // === 戰鬥開場：敵我狀態、源石環境：侵蝕、協同戰術：備戰、詞條開戰護甲與收藏品開戰特效 ===
    public override async Task BeforeCombatStartLate()
    {
        _currentHuntedNetId = 0;
        _erosionSnapshots.Clear();
        _attacksPlayedThisCombat.Clear();
        _zeroEnergyBonusDrawNextTurn.Clear();
        _contractBuffedEnemyIds.Clear();
        MechaLockdownCardTracker.Clear();
        MultiHitOverloadTracker.Clear();
        SamiCardEffectTracker.Clear();
        _handOfReturnUsedThisCombat.Clear();
        _supercriticalShieldedEnemyIds.Clear();
        _emotionalEntitySpawnedThisCombat = false;
        ResetTurnCardCounters();

        IRunState? runState = CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        // 若隊伍剛踏入已烙印密文板的地圖節點且尚未於 AfterRoomEntered 消費，於開戰前立刻消費並套用！
        if (runState is RunState concretePreCombat &&
            Entry.IsAuthoritativeHost() &&
            concretePreCombat.CurrentMapCoord is { } preCoord &&
            Entry.TryGetContractState(concretePreCombat, out ContractRunState? preContracts) &&
            preContracts is { Sami.Enabled: true })
        {
            List<string> preStamps = [];
            Entry.ContractState.Modify(concretePreCombat, st =>
            {
                preStamps = SamiCollapseEngine.ConsumeDeclaredNodeEffects(st.Sami, preCoord);
            });
            if (preStamps.Count > 0)
            {
                await SamiFoldartalOverlay.ApplyMapNodeFoldartalStampsAsync(concretePreCombat, preStamps);
            }
        }

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        var choiceContext = new ThrowingPlayerChoiceContext();

        int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
        var enemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
        if (enemies.Count > 0 && contracts != null)
        {
            foreach (Creature e in enemies)
            {
                if (e.CombatId.HasValue) _contractBuffedEnemyIds.Add(e.CombatId.Value);
            }
            if (contracts.EnemyStartBlock > 0)
            {
                decimal scaledStartBlock = contracts.EnemyStartBlock * playerCount;
                foreach (Creature enemy in enemies)
                {
                    await CreatureCmd.GainBlock(enemy, scaledStartBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            foreach (ContractPowerGrant grant in contracts.GetEnemyStartPowers())
            {
                await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, enemies, grant.Amount);
            }

            // 目標：偏折力場 — 依玩家人數動態增加總層數（單人 5/8，每多 1 人 +2/+3）
            int deflectionStacks = contracts.GetEffectiveDeflectionFieldStacks(playerCount);
            if (deflectionStacks > 0)
            {
                await PowerCmd.Apply<DeflectionFieldPower>(choiceContext, enemies, deflectionStacks, null, null);
            }

            // 目標：高能源石蟲 — 開場敵人與召喚物走同一 ApplyVolatileSlugAsync，完整含異格 +6 且不雙倍套用
            await ApplyVolatileSlugAsync(choiceContext, enemies, contracts);

            // 復仇：火與鋼 / 自在：破桎而出 / 霜星：永凍寒潮 — 單一核心敵人賦予（多怪戰盡量分散至不同高血量敵人）
            var assignedApexCores = new HashSet<Creature>();
            Creature PickCoreEnemy(int salt)
            {
                var pool = enemies.Where(e => !assignedApexCores.Contains(e)).ToList();
                if (pool.Count == 0) pool = enemies;
                int maxHp = pool.Max(e => e.MaxHp);
                var topHp = pool.Where(e => e.MaxHp == maxHp).ToList();
                var rng = new Random(unchecked((runState.TotalFloor * 7919) ^ (enemies.Count * 131) ^ salt));
                Creature chosen = topHp[rng.Next(topHp.Count)];
                assignedApexCores.Add(chosen);
                return chosen;
            }

            if (contracts.FireAndSteelSingleTargetPercent > 0)
            {
                Creature steelTarget = PickCoreEnemy(0x3F29);
                await PowerCmd.Apply<ArtifactPower>(choiceContext, steelTarget, 1, null, null);
                await PowerCmd.Apply<FireAndSteelPower>(choiceContext, steelTarget, contracts.FireAndSteelSingleTargetPercent, null, null);
            }

            if (contracts.ApexZizaiSingleTargetBlock > 0)
            {
                Creature zizaiTarget = PickCoreEnemy(0x6B41);
                await PowerCmd.Apply<ApexZizaiPower>(choiceContext, zizaiTarget, contracts.ApexZizaiSingleTargetBlock, null, null);
            }

            if (contracts.FrostNovaSingleTargetBlock > 0)
            {
                Creature frostTarget = PickCoreEnemy(0x9C13);
                await PowerCmd.Apply<FrostNovaPower>(choiceContext, frostTarget, contracts.FrostNovaSingleTargetBlock, null, null);
            }

            // === ❄️ 銀凇止境 DLC：四大結局 Boss 終極協議（若正在直面對應本尊 Boss 則避免重複疊加同一狀態） ===
            bool isFightingSamiWillBoss = enemies.Any(e => e.Monster is SamiWillBossMonster);
            if (contracts.SamiWillActive && !isFightingSamiWillBoss)
            {
                Creature willTarget = PickCoreEnemy(0x1A41);
                int amt = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiWillId) ? 2 : 1;
                await PowerCmd.Apply<SamiWillIceWallPower>(choiceContext, willTarget, amt, null, null);
            }

            if (contracts.SamiEntropyActive)
            {
                Creature entTarget = PickCoreEnemy(0x2B52);
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiEntropyId);
                await PowerCmd.Apply<SamiEntropyTreeScarPower>(choiceContext, entTarget, alter ? 2 : 1, null, null);
                // 基礎核心 +2 力量；異格額外 +2 力量已由 Alter ExtraEffects.EnemyStartPowers 套用（合計 2+2=4，避免重複加成變 6）
                await PowerCmd.Apply<StrengthPower>(choiceContext, entTarget, 2, null, null);
                await CreatureCmd.GainBlock(entTarget, (alter ? 30 : 20) * playerCount, ValueProp.Unpowered, null, fast: true);
            }

            if (contracts.SamiGardenerActive)
            {
                Creature garTarget = PickCoreEnemy(0x3C63);
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiGardenerId);
                int barrierStacks = SamiCollapseEngine.GetGardenerBarrierStacks(playerCount, alter);
                SamiGardenerBarrierPower? bar = await PowerCmd.Apply<SamiGardenerBarrierPower>(choiceContext, garTarget, barrierStacks, null, null);
                if (bar != null)
                {
                    bar.IsAlterVariant = alter;
                }
            }

            if (contracts.SamiSandsActive)
            {
                bool alter = contracts.Sami.IsAlterSigned(SamiDlcCatalog.ApexSamiSandsId);
                Creature king1 = PickCoreEnemy(0x4D74);
                await PowerCmd.Apply<SamiSandsTwinKingPower>(choiceContext, king1, alter ? 3 : 1, null, null);
                if (enemies.Count >= 2)
                {
                    Creature king2 = PickCoreEnemy(0x5E85);
                    if (king2 != king1)
                    {
                        await PowerCmd.Apply<SamiSandsTwinKingPower>(choiceContext, king2, alter ? 4 : 2, null, null);
                    }
                }
            }

            // === ❄️ 銀凇止境 DLC：坍縮範式開戰機制（情緒實體機率突變、非線性加速、捕獵密文） ===
            if (contracts.Sami.Enabled)
            {
                int emoLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmEmotional);
                if (emoLv > 0)
                {
                    int chance = emoLv >= 2 ? 15 : 10;
                    var emoRng = new Random(DeterministicHash.Combine(runState.Rng.StringSeed, runState.TotalFloor, enemies.Count, "sami_emo"));
                    foreach (Creature enemy in enemies)
                    {
                        if (emoRng.Next(100) < chance)
                        {
                            decimal hpMult = emoLv >= 2 ? 1.70m : 1.45m;
                            int boostedMax = Math.Max(enemy.MaxHp + 1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * hpMult));
                            enemy.SetMaxHpInternal(boostedMax);
                            enemy.SetCurrentHpInternal(boostedMax);
                            await PowerCmd.Apply<StrengthPower>(choiceContext, enemy, emoLv >= 2 ? 2 : 1, null, null);
                            await PowerCmd.Apply<SamiEmotionalEntityPower>(choiceContext, enemy, emoLv, null, null);
                            _emotionalEntitySpawnedThisCombat = true;
                            break; // 每場戰鬥最多出現 1 隻情緒／恐怖實體
                        }
                    }
                }

                int nlLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmNonlinear);
                if (nlLv > 0)
                {
                    await PowerCmd.Apply<SamiNonlinearAccelPower>(choiceContext, enemies, nlLv, null, null);
                }

                if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_b_e3", out _))
                {
                    foreach (Creature enemy in enemies)
                    {
                        int boosted = Math.Max(enemy.MaxHp + 1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * 1.15m));
                        enemy.SetMaxHpInternal(boosted);
                        enemy.SetCurrentHpInternal(boosted);
                    }
                }
            }

            if (contracts.PatriotMarchSingleTargetPercent > 0)
            {
                Creature patriotTarget = PickCoreEnemy(0xA417);
                await PowerCmd.Apply<PatriotMarchPower>(choiceContext, patriotTarget, contracts.PatriotMarchSingleTargetPercent, null, null);
            }

            // 曼弗雷德：提卡茲新生 — 全體獲得 50% 全傷閃避盾（1~2 人 1 層；3 人以上 2 層）
            if (contracts.ManfredDodgeActive)
            {
                int manfredLayers = playerCount >= 3 ? 2 : 1;
                await PowerCmd.Apply<MilitaryTrainingPower>(choiceContext, enemies, manfredLayers, null, null);
            }

            // 尖滅測試：傳令兵指令 ＆ 技術革新（確定性隨機挑出核心單位）
            var pickRng = new Random(unchecked((runState.TotalFloor * 3137) ^ (enemies.Count * 97) ^ 0x5A17));
            Creature? heraldTarget = null;
            if (contracts.HeraldAuraPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    heraldTarget = enemies[pickRng.Next(enemies.Count)];
                    await PowerCmd.Apply<HeraldLeaderPower>(choiceContext, heraldTarget, contracts.HeraldAuraPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.HeraldAuraPercent >= 25 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            if (contracts.RhineEngineerHealPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    var engCandidates = enemies.Where(e => e != heraldTarget).ToList();
                    Creature engTarget = engCandidates.Count > 0
                        ? engCandidates[pickRng.Next(engCandidates.Count)]
                        : enemies[0];
                    await PowerCmd.Apply<RhineEngineerPower>(choiceContext, engTarget, contracts.RhineEngineerHealPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.RhineEngineerHealPercent >= 14 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // 尖滅測試：戰場幽靈 — 多怪戰指定後排 1 隻敵人獲得隱匿單體減傷，單怪戰改獲力量
            if (contracts.BattlefieldGhostPercent > 0)
            {
                if (enemies.Count >= 2)
                {
                    Creature ghostTarget = enemies[^1];
                    await PowerCmd.Apply<BattlefieldGhostPower>(choiceContext, ghostTarget, contracts.BattlefieldGhostPercent, null, null);
                }
                else
                {
                    int soloStr = contracts.BattlefieldGhostPercent >= 50 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // PRTS 淬火塵霾：薩卡茲哨兵 — 多怪戰指定 1 隻敵人沉睡警戒（受傷未死即拉警報），單怪戰改獲力量
            if (contracts.SarkazSentinelStrength > 0)
            {
                if (enemies.Count >= 2)
                {
                    var sentinelCandidates = enemies.Where(e => e != heraldTarget).ToList();
                    Creature sentinelTarget = sentinelCandidates.Count > 0
                        ? sentinelCandidates[pickRng.Next(sentinelCandidates.Count)]
                        : enemies[0];
                    await PowerCmd.Apply<SarkazSentinelPower>(choiceContext, sentinelTarget, contracts.SarkazSentinelStrength, null, null);
                }
                else
                {
                    int soloStr = contracts.SarkazSentinelStrength >= 4 ? 2 : 1;
                    await PowerCmd.Apply<StrengthPower>(choiceContext, enemies[0], soloStr, null, null);
                }
            }

            // 源石環境：侵蝕 ＋ 收藏品《大靜謐》— 敵方戰鬥中最大生命直接降低（合計上限 50%）
            decimal collectibleEnemyHpCut = 0m;
            foreach (Creature pc in combatState.PlayerCreatures)
            {
                if (pc.Player != null)
                {
                    decimal cut = contracts.GetPlayerCollectibles(pc.Player.NetId).CombatStartEnemyMaxHpReductionFraction;
                    if (cut > collectibleEnemyHpCut) collectibleEnemyHpCut = cut;
                }
            }

            decimal totalEnemyHpCut = Math.Min(0.50m, contracts.EnemyCombatMaxHpReductionFraction + collectibleEnemyHpCut);
            if (totalEnemyHpCut > 0m)
            {
                decimal enemyKeepRatio = 1m - totalEnemyHpCut;
                foreach (Creature enemy in enemies)
                {
                    int reducedMax = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(enemy.MaxHp * enemyKeepRatio));
                    enemy.SetMaxHpInternal(reducedMax);
                    if (enemy.CurrentHp > reducedMax)
                    {
                        enemy.SetCurrentHpInternal(reducedMax);
                    }
                }
            }
        }

        var players = combatState.Creatures
            .Where(c => c.Side == CombatSide.Player && c.Player != null && c.IsAlive)
            .ToList();

        if (players.Count > 0)
        {
            // 源石環境：侵蝕 — 戰鬥中暫時壓低最大生命上限（戰後於 AfterCombatEnd 自動復原）
            if (contracts is { CombatMaxHpReductionFraction: > 0m })
            {
                decimal keepRatio = 1m - contracts.CombatMaxHpReductionFraction;
                foreach (Creature p in players)
                {
                    int origMax = p.MaxHp;
                    int origCur = p.CurrentHp;
                    int cappedMax = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(origMax * keepRatio));
                    int suppressed = Math.Max(0, origCur - cappedMax);

                    _erosionSnapshots[p.Player!.NetId] = new CombatErosionSnapshot(origMax, cappedMax, suppressed);

                    p.SetMaxHpInternal(cappedMax);
                    if (p.CurrentHp > cappedMax)
                    {
                        p.SetCurrentHpInternal(cappedMax);
                    }
                }
            }

            // 協同戰術：備戰 — 開戰獲得 15 點護甲
            if (config.HasSupport(SupportContractCatalog.PrepId))
            {
                foreach (Creature p in players)
                {
                    await CreatureCmd.GainBlock(p, 15m, ValueProp.Unpowered, null, fast: true);
                }
            }

            if (contracts != null)
            {
                // 詞條開戰護甲（鐵壁防禦 / 物資管制 / 荊棘裝甲）
                if (contracts.PlayerCombatStartBonusBlock > 0)
                {
                    foreach (Creature p in players)
                    {
                        await CreatureCmd.GainBlock(p, contracts.PlayerCombatStartBonusBlock, ValueProp.Unpowered, null, fast: true);
                    }
                }

                foreach (ContractPowerGrant grant in contracts.GetPlayerStartPowers())
                {
                    await ApplyPowerByTypeAsync(choiceContext, grant.PowerType, players, grant.Amount);
                }

                // 神經損傷（一般源石環境 或 深溟終極協議強化版）：於開局統一賦予 3 層計數（絕不重複疊加成 6 層，且絕境模式照常生效）
                if (contracts.NervousImpairmentBurstDamage > 0)
                {
                    foreach (Creature p in players)
                    {
                        if (p.GetPower<NervousImpairmentPower>() == null)
                        {
                            await PowerCmd.Apply<NervousImpairmentPower>(choiceContext, p, 3, null, null);
                        }
                    }
                }

                // 尖滅測試：動力裝甲過載 — 開場賦予【高壓鎖定】（絕境模式下仍正常生效，因屬負面壓制）
                if (contracts.MechaLockdownPercent > 0)
                {
                    foreach (Creature p in players)
                    {
                        MechaLockdownPower? lockdown = await PowerCmd.Apply<MechaLockdownPower>(choiceContext, p, MechaLockdownPower.DefaultTurnCap, null, null);
                        if (lockdown != null)
                        {
                            lockdown.LockPercent = contracts.MechaLockdownPercent;
                            if (p.Player != null)
                            {
                                lockdown.RollTurnLockedCards(p.Player, Math.Max(1, combatState.RoundNumber));
                            }
                        }
                    }
                }

                // 協同：資源統籌 — 多人戰開局賦予【資源統籌】（每回合限打 6/5 張，打滿幫隊友回能抽牌）
                if (contracts.SharedLogisticsCardCap > 0 && players.Count >= 2)
                {
                    foreach (Creature p in players)
                    {
                        SharedLogisticsPower? slog = await PowerCmd.Apply<SharedLogisticsPower>(choiceContext, p, contracts.SharedLogisticsCardCap, null, null);
                        if (slog != null)
                        {
                            slog.TurnCardCap = contracts.SharedLogisticsCardCap;
                        }
                    }
                }

                // 收藏品開戰效果：國王的鎧甲（≤50% 血量開戰 +20 甲）、赤金的遠征（金幣開戰盾）、諸王的冠冕 / 刀舞 / 投幣玩具 / 漆黑舞鞋 / 生命之水 / 文明的存續
                int maxStartVuln = 0;
                int maxStartWeak = 0;
                foreach (Creature p in players)
                {
                    if (p.Player == null) continue;
                    CollectibleAggregate col = contracts.GetPlayerCollectibles(p.Player.NetId);
                    int kingStartBlock = col.GetEffectiveCombatStartBlock(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (kingStartBlock > 0)
                    {
                        await CreatureCmd.GainBlock(p, kingStartBlock, ValueProp.Unpowered, null, fast: true);
                    }

                    int startStr = col.GetEffectiveCombatStartStrength(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (startStr > 0)
                    {
                        await PowerCmd.Apply<StrengthPower>(choiceContext, p, startStr, null, null);
                    }

                    int startDex = col.GetEffectiveCombatStartDexterity(p.CurrentHp, p.MaxHp, p.Player.Gold);
                    if (startDex > 0)
                    {
                        await PowerCmd.Apply<DexterityPower>(choiceContext, p, startDex, null, null);
                    }

                    if (col.CombatStartArtifact > 0)
                    {
                        await PowerCmd.Apply<ArtifactPower>(choiceContext, p, col.CombatStartArtifact, null, null);
                    }

                    if (col.HasBladeDancePower)
                    {
                        BladeDancePower? bd = await PowerCmd.Apply<BladeDancePower>(choiceContext, p, 1, null, null);
                        bd?.ResetInitialDisplay();
                    }

                    // === ❄️ 銀凇止境 DLC 藏品開戰效果（活木甲 / 烏薩斯斷刃 / 安瑪的愛） ===
                    if (col.CombatStartMaxHpBlockFraction > 0m)
                    {
                        int woodBlk = Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(p.MaxHp * col.CombatStartMaxHpBlockFraction));
                        await CreatureCmd.GainBlock(p, woodBlk, ValueProp.Unpowered, null, fast: true);
                    }

                    if (col.SamiStrengthPerParadigm > 0 && contracts.Sami.Enabled)
                    {
                        int totalParaLv = SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami);
                        if (totalParaLv > 0)
                        {
                            await PowerCmd.Apply<StrengthPower>(choiceContext, p, col.SamiStrengthPerParadigm * totalParaLv, null, null);
                        }
                    }

                    if (col.HasAnmaWonder)
                    {
                        int roll = DeterministicHash.CombineNonNegative(runState.Rng.StringSeed, runState.TotalFloor, p.Player.NetId, "anma") % 4;
                        switch (roll)
                        {
                            case 0:
                                await PlayerCmd.GainEnergy(1m, p.Player);
                                break;
                            case 1:
                                if (enemies.Count > 0) await PowerCmd.Apply<VulnerablePower>(choiceContext, enemies, 2, p, null);
                                break;
                            case 2:
                                await CreatureCmd.GainBlock(p, 18m, ValueProp.Unpowered, null, fast: true);
                                break;
                            default:
                                await PlayerCmd.GainGold(20m, p.Player);
                                break;
                        }
                    }

                    maxStartVuln = Math.Max(maxStartVuln, col.CombatStartEnemyVulnerable);
                    maxStartWeak = Math.Max(maxStartWeak, col.CombatStartEnemyWeak);
                }

                // === ❄️ 銀凇止境 DLC 玩家側開戰機制（地圖國度節點、觸發性損傷、趨同護甲、密文板增益） ===
                if (contracts.Sami.Enabled)
                {
                    int domLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmDominion);
                    if (domLv > 0 &&
                        runState.CurrentMapCoord is { } mapCoord &&
                        contracts.Sami.IsDominionCoord(mapCoord.col, mapCoord.row))
                    {
                        foreach (Creature p in players)
                        {
                            await PowerCmd.Apply<SamiDominionHandPower>(choiceContext, p, domLv, null, null);
                        }
                    }

                    int trigLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmTriggerInjury);
                    if (trigLv > 0)
                    {
                        decimal lossFrac = trigLv >= 2 ? 0.10m : 0.05m;
                        foreach (Creature p in players)
                        {
                            int loss = Math.Min(Math.Max(0, p.CurrentHp - 1), Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(p.CurrentHp * lossFrac)));
                            if (loss > 0)
                            {
                                p.SetCurrentHpInternal(Math.Max(1, p.CurrentHp - loss));
                            }
                        }
                    }

                    if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e1", out bool singSyn) && singSyn)
                    {
                        foreach (Creature p in players)
                        {
                            if (p.Player != null) await PlayerCmd.GainEnergy(1m, p.Player);
                        }
                    }

                    if (SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_r_e2", out bool silSyn))
                    {
                        foreach (Creature p in players)
                        {
                            await CreatureCmd.GainBlock(p, 15m, ValueProp.Unpowered, null, fast: true);
                            if (silSyn) await PowerCmd.Apply<ArtifactPower>(choiceContext, p, 2, null, null);
                        }
                    }
                }

                if (enemies.Count > 0)
                {
                    if (maxStartVuln > 0)
                    {
                        await PowerCmd.Apply<VulnerablePower>(choiceContext, enemies, maxStartVuln, null, null);
                    }

                    if (maxStartWeak > 0)
                    {
                        await PowerCmd.Apply<WeakPower>(choiceContext, enemies, maxStartWeak, null, null);
                    }
                }
            }
        }
    }

    // === 戰鬥結束：自動復原「源石環境：侵蝕」＋ 發放所有詞條與收藏品戰勝正回饋 ===
    public override async Task AfterCombatEnd(CombatRoom room)
    {
        IRunState? runState = CurrentRunState ?? RunManager.Instance?.DebugOnlyGetState();

        if (_erosionSnapshots.Count > 0 && runState != null)
        {
            foreach (Player player in runState.Players)
            {
                if (_erosionSnapshots.TryGetValue(player.NetId, out CombatErosionSnapshot? snap))
                {
                    Creature creature = player.Creature;
                    int maxHpDelta = creature.MaxHp - snap.AppliedMaxHp;
                    int restoredMax = Math.Max(1, snap.OriginalMaxHp + maxHpDelta);
                    creature.SetMaxHpInternal(restoredMax);

                    if (creature.IsAlive)
                    {
                        int restoredCur = Math.Clamp(creature.CurrentHp + snap.SuppressedHp, 1, restoredMax);
                        creature.SetCurrentHpInternal(restoredCur);
                    }
                }
            }
        }

        _erosionSnapshots.Clear();
        _checkingTerrainPlayers.Clear();
        _attacksPlayedThisCombat.Clear();
        _powersPlayedThisCombat.Clear();
        _squadBreachedPlayersThisTurn.Clear();
        _squadBreachedDazedThisTurn = false;
        _squadAnyBreachLastRound = false;
        _sharingPhalanxBlock = false;
        _exhaustTriggerCounter = 0;
        _zeroEnergyBonusDrawNextTurn.Clear();
        _contractBuffedEnemyIds.Clear();
        MechaLockdownCardTracker.Clear();
        MultiHitOverloadTracker.Clear();
        CommsJamRelayPatch.Reset();
        SamiCardEffectTracker.Clear();
        _handOfReturnUsedThisCombat.Clear();
        bool emotionalSpawned = _emotionalEntitySpawnedThisCombat;
        _emotionalEntitySpawnedThisCombat = false;
        _playerTurnActive = false;
        _combatActive = false;
        _lastFinishedCombatRoom = new WeakReference<CombatRoom>(room);
        ResetTurnCardCounters();

        if (runState != null &&
            Entry.TryGetContractState(runState, out ContractRunState? contracts) &&
            contracts != null &&
            runState.Players.Any(p => p.Creature.IsAlive))
        {
            // 整局戰鬥勝場統計（供「生還者合約」全場追溯計算：普通 +1% / 菁英 +3% / Boss +5%）
            if (runState is RunState concreteRun)
            {
                Entry.ContractState.Modify(concreteRun, s =>
                {
                    s.Normalize();
                    switch (room.RoomType)
                    {
                        case RoomType.Boss:
                            s.BossCombatWins++;
                            if (s.AbyssFinalBossInProgress)
                            {
                                s.AbyssFinalBossInProgress = false;
                                s.AbyssFinalBossCompleted = true;
                            }
                            if (s.Sami.EndingBossInProgress)
                            {
                                s.Sami.EndingBossInProgress = false;
                                s.Sami.EndingBossCompleted = true;
                            }
                            break;
                        case RoomType.Elite:
                            s.EliteCombatWins++;
                            break;
                        default:
                            s.NormalCombatWins++;
                            break;
                    }
                });
                Entry.TryGetContractState(runState, out contracts);
                contracts ??= new ContractRunState();
            }

            bool allSurvived = runState.Players.All(p => p.Creature.IsAlive);
            int sharedHeal = contracts.NutritiousVictoryHeal + contracts.VictoryBonusHeal + (allSurvived ? contracts.SurvivalVictoryBonusHeal : 0);
            int sharedGold = contracts.NutritiousVictoryGold + contracts.VictoryBonusGold + (allSurvived ? contracts.SurvivalVictoryBonusGold : 0);
            int sharedMaxHp = contracts.NutritiousVictoryMaxHp;

            // === ❄️ 銀凇止境 DLC 戰勝結算（捕獵密文、憧憬金幣×2緩衝、掉落新密文板、消耗戰鬥密文次數） ===
            bool huntSyn = false;
            bool huntActive = contracts.Sami.Enabled && SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_b_e3", out huntSyn);
            bool longingActive = contracts.Sami.Enabled && SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_g_e5", out _);
            _longingGoldDoublePending = longingActive;
            if (contracts.Sami.Enabled)
            {
                _ = emotionalSpawned;
                if (huntActive)
                {
                    sharedGold += 45;
                }

                if (runState is RunState concreteSamiWin && Entry.IsAuthoritativeHost())
                {
                    Entry.ContractState.Modify(concreteSamiWin, s =>
                    {
                        if (huntActive) s.BonusCollectiblePicks++;
                        // 憧憬在扣減戰鬥密文次數後保留緩衝旗標至進入下一房間前，確保戰利品畫面領金確實翻倍
                        s.Sami.LongingGoldDoublePending = longingActive;
                        SamiCollapseEngine.ConsumeBattleFoldartalCharges(s.Sami);
                        int dropSeed = DeterministicHash.Combine(concreteSamiWin.Rng.StringSeed, "foldartal_drop", concreteSamiWin.TotalFloor, s.Sami.OwnedFoldartals.Count);
                        bool guarantee = room.RoomType is RoomType.Elite or RoomType.Boss;
                        if (guarantee || (new Random(dropSeed).Next(100) < 35))
                        {
                            SamiCollapseEngine.GrantRandomFoldartal(s.Sami, dropSeed ^ 0x51A7);
                        }
                    });
                    ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(concreteSamiWin));
                }
            }

            int totalSamiParaLevels = contracts.Sami.Enabled ? SamiCollapseEngine.GetTotalParadigmLevels(contracts.Sami) : 0;

            using (ContractRewardExecutor.BeginRewardGrantScope())
            {
                foreach (Player player in runState.Players)
                {
                    CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
                    int eliteBossHeal = (room.RoomType is RoomType.Elite or RoomType.Boss && col.EliteBossVictoryHealFraction > 0m)
                        ? Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * col.EliteBossVictoryHealFraction))
                        : 0;
                    int huntHeal = (huntActive && huntSyn)
                        ? Math.Max(1, (int)DifficultyMath.RoundAwayFromZero(player.Creature.MaxHp * 0.15m))
                        : 0;
                    int ursusGold = totalSamiParaLevels > 0 ? col.SamiVictoryGoldPerParadigm * totalSamiParaLevels : 0;
                    int totalHeal = sharedHeal + col.VictoryHeal + eliteBossHeal + huntHeal;
                    int totalGold = sharedGold + col.VictoryGold + ursusGold;

                    if (sharedMaxHp > 0 && player.Creature.IsAlive)
                    {
                        await CreatureCmd.GainMaxHp(player.Creature, sharedMaxHp);
                    }

                    if (totalHeal > 0 && player.Creature.IsAlive)
                    {
                        await CreatureCmd.Heal(player.Creature, totalHeal);
                    }

                    if (totalGold > 0)
                    {
                        await PlayerCmd.GainGold(totalGold, player);
                    }
                }
            }
        }

        if (runState is RunState postCombatRun)
        {
            await ContractMultiplayerSync.FlushPendingGrantsAsync(postCombatRun);
            ContractSelectionOverlay.CheckAndTrigger(postCombatRun);
            CollectibleSelectionOverlay.CheckAndOpenForLocalPlayer(postCombatRun);
            DifficultyHudPanel.RefreshActive();
            SamiHudWidget.RefreshActive();
        }
    }

    // === 營火回血倍率（醫療封鎖 ＋ 醫者仁心 ＋ 荒地茶壺） ===
    public override decimal ModifyRestSiteHealAmount(Creature creature, decimal amount)
    {
        IRunState? runState = creature.Player?.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            amount <= 0m)
        {
            return amount;
        }

        decimal mult = contracts.HealMultiplier;
        if (creature.Player != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(creature.Player.NetId);
            mult *= col.HealMultiplier * col.RestSiteHealMultiplier;
        }

        if (mult == 1m) return amount;
        return Math.Max(1m, DifficultyMath.RoundAwayFromZero(amount * mult));
    }

    // === 商店價格倍率（物資管制 ＋ 鏽蝕的鐵鎚） ===
    public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal cost)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            cost <= 0m)
        {
            return cost;
        }

        decimal mult = contracts.ShopPriceMultiplier * contracts.GetPlayerCollectibles(player.NetId).ShopPriceMultiplier;
        if (mult == 1m) return cost;
        return Math.Max(1m, DifficultyMath.RoundAwayFromZero(cost * mult));
    }

    // === 金幣倍率（預算緊縮 ＋ 古舊鑄幣） ===
    public override decimal ModifyGoldGained(Player player, decimal amount)
    {
        if (ContractRewardExecutor.IsGrantingReward) return amount;

        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            amount <= 0m)
        {
            return amount;
        }

        decimal mult = contracts.GoldMultiplier * contracts.GetPlayerCollectibles(player.NetId).GoldGainMultiplier;
        if (contracts.Sami.Enabled &&
            (_longingGoldDoublePending ||
             contracts.Sami.LongingGoldDoublePending ||
             SamiCollapseEngine.HasActiveFoldartalEffect(contracts.Sami, "totem_g_e5", out _)))
        {
            mult *= 2.0m;
        }
        if (mult == 1m) return amount;
        return Math.Max(0m, DifficultyMath.RoundAwayFromZero(amount * mult));
    }

    // === 卡牌獎勵選項縮減 ===
    public override bool TryModifyCardRewardOptions(
        Player player,
        List<CardCreationResult> cardRewardOptions,
        CardCreationOptions creationOptions)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null ||
            contracts.RewardCardReduction <= 0 ||
            cardRewardOptions.Count <= 1)
        {
            return false;
        }

        int removeCount = Math.Min(contracts.RewardCardReduction, cardRewardOptions.Count - 1);
        for (int i = 0; i < removeCount; i++)
        {
            cardRewardOptions.RemoveAt(cardRewardOptions.Count - 1);
        }

        return removeCount > 0;
    }

    // === 進房檢查危機合約樓層 ＋ 支援合約「目標：經費充足」開局 +200 金幣（單局僅發一次） ===
    public override async Task AfterRoomEntered(AbstractRoom room)
    {
        _combatActive = room is CombatRoom { IsPreFinished: false };
        _longingGoldDoublePending = false;

        if (CurrentRunState is RunState runState)
        {
            if (Entry.IsAuthoritativeHost() &&
                Entry.TryGetContractState(runState, out ContractRunState? clearLonging) &&
                clearLonging is { Sami.LongingGoldDoublePending: true })
            {
                Entry.ContractState.Modify(runState, s => s.Sami.LongingGoldDoublePending = false);
            }
            if (Entry.TryGetRunConfig(runState, out DifficultyRunConfig cfg) &&
                cfg.HasSupport(SupportContractCatalog.FundingId))
            {
                ContractRunState cState = Entry.GetOrCreateContractState(runState);
                if (!cState.SupportFundingGoldGranted)
                {
                    cState.SupportFundingGoldGranted = true;
                    Entry.ContractState.Set(runState, cState);

                    using (ContractRewardExecutor.BeginRewardGrantScope())
                    {
                        foreach (Player p in runState.Players)
                        {
                            await PlayerCmd.GainGold(200m, p);
                        }
                    }
                }
            }

            // 幸運硬幣：每進入非戰鬥節點（商店／事件／營火／寶箱）且非讀檔已完成房間時額外獲金
            if (room is not CombatRoom && !room.IsPreFinished &&
                Entry.TryGetContractState(runState, out ContractRunState? roomContracts) &&
                roomContracts != null)
            {
                using (ContractRewardExecutor.BeginRewardGrantScope())
                {
                    foreach (Player p in runState.Players)
                    {
                        int roomGold = roomContracts.GetPlayerCollectibles(p.NetId).NonCombatRoomGold;
                        if (roomGold > 0)
                        {
                            await PlayerCmd.GainGold(roomGold, p);
                        }
                    }
                }
            }

            // === ❄️ 探索者的銀凇止境 DLC：取消地圖選點殘留、觸發踏入節點已烙印的密文板、並推進樓層坍縮 ===
            SamiVisualsAndMapOverlay.CancelMapTargetingMode();
            if (Entry.IsAuthoritativeHost() &&
                Entry.TryGetContractState(runState, out ContractRunState? samiState) &&
                samiState != null &&
                samiState.Sami.Enabled)
            {
                if (runState.CurrentMapCoord is { } enteredCoord)
                {
                    List<string> nodeStamps = [];
                    Entry.ContractState.Modify(runState, s =>
                    {
                        nodeStamps = SamiCollapseEngine.ConsumeDeclaredNodeEffects(s.Sami, enteredCoord);
                    });
                    if (nodeStamps.Count > 0)
                    {
                        await SamiFoldartalOverlay.ApplyMapNodeFoldartalStampsAsync(runState, nodeStamps);
                    }
                }

                SamiCollapseTransition? floorTr = null;
                Entry.ContractState.Modify(runState, s =>
                {
                    int seed = DeterministicHash.Combine(runState.Rng.StringSeed, runState.TotalFloor, runState.CurrentActIndex, s.Sami.CollapseValue, "floor_collapse");
                    floorTr = SamiCollapseEngine.ProcessFloorProgression(s.Sami, runState.TotalFloor, runState.CurrentActIndex, seed);
                    if (s.Sami.HasParadigm(SamiDlcCatalog.ParadigmDominion))
                    {
                        SamiCollapseEngine.EnsureDominionMapCoords(s.Sami, runState.Map, runState.CurrentActIndex, runState.CurrentMapCoord?.row ?? -1, seed ^ 0x6F11);
                    }
                });

                if (floorTr != null)
                {
                    ContractMultiplayerSync.BroadcastFromHost(Entry.GetOrCreateContractState(runState));
                    await SyncConvergenceMaxHpAsync(runState);
                    SamiVisualsAndMapOverlay.PlayCollapseTransitionAnimation(floorTr);
                    SamiVisualsAndMapOverlay.RefreshMapDominionVisuals();
                }
            }

            ContractSelectionOverlay.CheckAndTrigger(runState);
            DifficultyHudPanel.RefreshActive();
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyDamage))]
internal static class EnemyDamageRoundingPatch
{
    private static void Postfix(
        IRunState runState,
        Creature? target,
        Creature? dealer,
        decimal damage,
        ValueProp props,
        CardModel? cardSource,
        ModifyDamageHookType modifyDamageHookType,
        ref decimal __result)
    {
        if (!modifyDamageHookType.HasFlag(ModifyDamageHookType.Multiplicative)) return;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);
        config ??= new DifficultyRunConfig();

        // 玩家攻擊倍率四捨五入（詞條雙面刃 ＋ 支援合約 ＋ 集成戰略收藏品）
        if (dealer?.Side == CombatSide.Player && target?.Side == CombatSide.Enemy)
        {
            if (props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unblockable))
            {
                decimal playerMult = DifficultyCombatModel.GetEffectivePlayerAttackMultiplier(config, contracts, dealer, target, dealer.CombatState);
                if (playerMult != 1m)
                {
                    __result = DifficultyMath.RoundAwayFromZero(__result);
                }

                return;
            }

            if (contracts != null)
            {
                Player? p = dealer.Player ?? dealer.PetOwner;
                bool hasNonAtkBonus = contracts.PlayerNonAttackDamageBonusFraction > 0m ||
                                      contracts.EnemyNonAttackDamageTakenMultiplier != 1m ||
                                      (p != null && contracts.GetPlayerCollectibles(p.NetId).AllDamageBonusFraction > 0m);
                if (hasNonAtkBonus)
                {
                    __result = DifficultyMath.RoundAwayFromZero(__result);
                }
            }

            return;
        }

        if (!DifficultyCombatModel.IsEnemyAttackDamage(target, props, dealer, cardSource)) return;

        decimal mult = DifficultyCombatModel.GetEffectiveAttackMultiplier(runState, config, contracts, target);
        bool hasPiercingBoost = dealer != null && target != null && target.IsPlayer && !target.IsPet && target.Block > 0 && dealer.GetPowerAmount<PiercingBoltsPower>() > 0;
        bool applyCap = DifficultyCombatModel.ShouldApplySingleHitCap(runState, config, contracts);
        if (mult == 1m && !applyCap && !hasPiercingBoost) return;

        if (mult != 1m || hasPiercingBoost)
        {
            __result = DifficultyMath.RoundAwayFromZero(__result);
        }

        bool hitCapped = false;
        if (applyCap && modifyDamageHookType.HasFlag(ModifyDamageHookType.Cap))
        {
            decimal effectiveCap = DifficultyCombatModel.GetEffectiveSingleHitCap(config, contracts, target);
            if (__result > effectiveCap)
            {
                hitCapped = true;
                __result = effectiveCap;
            }
            else if (__result == effectiveCap && damage * mult > effectiveCap)
            {
                hitCapped = true;
            }
        }

        if (__result != damage || hitCapped)
        {
            DifficultyHudPanel.RecordAttackChange(damage, __result, mult, hitCapped);
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyBlock))]
internal static class EnemyBlockRoundingPatch
{
    private static void Postfix(
        ICombatState combatState,
        Creature target,
        decimal block,
        CardModel? cardSource,
        ref decimal __result)
    {
        IRunState? runState = combatState?.RunState;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        if (DifficultyCombatModel.IsEnemyBlockGain(target, cardSource))
        {
            if (runState.CurrentActIndex <= 0 || config == null) return;

            decimal mult = config.GetBlockMultiplier(runState.CurrentActIndex);
            if (mult == 1m) return;

            __result = DifficultyMath.RoundAwayFromZero(__result);
            if (__result != block)
            {
                DifficultyHudPanel.RecordBlockChange(block, __result, mult);
            }

            return;
        }

        if (target?.Side == CombatSide.Player)
        {
            decimal playerBlockMult = DifficultyCombatModel.GetEffectivePlayerBlockMultiplier(config, contracts, target);
            if (playerBlockMult != 1m)
            {
                __result = DifficultyMath.RoundAwayFromZero(__result);
            }
        }
    }
}

/// <summary>
/// 多人「獵殺標記」全隊意圖同步：
/// 原版 AttackIntent.GetSingleDamage 只以本地玩家自己（LocalContext.GetMe）做傷害預覽；
/// 在「獵殺標記」生效時，統一改以「被標記的存活玩家」計算預覽傷害，讓所有隊友頭上看到的數字與實際集火傷害完全一致！
/// </summary>
[HarmonyPatch(typeof(AttackIntent), nameof(AttackIntent.GetSingleDamage))]
internal static class FocusHuntIntentPreviewPatch
{
    private static bool Prefix(
        AttackIntent __instance,
        Creature owner,
        ref int __result)
    {
        if (owner == null || owner.Side != CombatSide.Enemy)
        {
            return true;
        }

        ICombatState? combatState = owner.CombatState;
        IRunState? runState = combatState?.RunState;
        if (combatState == null || runState == null || combatState.PlayerCreatures.Count < 2)
        {
            return true;
        }

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts is not { HasFocusHunt: true })
        {
            return true;
        }

        Creature? hunted = combatState.PlayerCreatures
            .FirstOrDefault(c => c.IsAlive && c.GetPower<HuntedTargetPower>() != null);
        if (hunted == null)
        {
            return true;
        }

        Player? me = LocalContext.GetMe(combatState);
        if (me?.Creature == hunted)
        {
            return true;
        }

        Func<decimal>? calc = __instance.DamageCalc;
        if (calc == null)
        {
            return true;
        }

        decimal baseDamage = calc();
        bool pushOverloadPreview = __instance is MultiAttackIntent &&
                                   __instance.Repeats > 1 &&
                                   owner.GetPowerAmount<MultiHitOverloadPower>() > 0;
        if (pushOverloadPreview)
        {
            MultiHitOverloadTracker.PushPreview(owner);
        }

        decimal modified;
        try
        {
            modified = Hook.ModifyDamage(
                runState,
                combatState,
                hunted,
                owner,
                baseDamage,
                ValueProp.Move,
                null,
                null,
                ModifyDamageHookType.All,
                CardPreviewMode.None,
                out _);
        }
        finally
        {
            if (pushOverloadPreview)
            {
                MultiHitOverloadTracker.PopPreview(owner);
            }
        }

        __result = Math.Max(0, (int)modified);
        return false;
    }
}
