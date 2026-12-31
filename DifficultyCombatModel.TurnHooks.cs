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
    // === 目標：戰略調度（限制每回合可打出的能力牌 / 技能牌次數） ===
    public override bool ShouldPlay(CardModel card, AutoPlayType autoPlayType)
    {
        if (card == null || !card.IsMutable || card.Owner == null) return true;
        IRunState? runState = card.Owner.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return true;
        }

        ulong netId = card.Owner.NetId;

        if (card.Type == CardType.Power && contracts.MaxPowerCardsPerTurn > 0)
        {
            _powerCardsPlayedThisTurn.TryGetValue(netId, out int playedPowers);
            if (playedPowers >= contracts.MaxPowerCardsPerTurn)
            {
                return false;
            }
        }

        if (card.Type == CardType.Skill && contracts.MaxSkillCardsPerTurn > 0)
        {
            _skillCardsPlayedThisTurn.TryGetValue(netId, out int playedSkills);
            if (playedSkills >= contracts.MaxSkillCardsPerTurn)
            {
                return false;
            }
        }

        return true;
    }

    // === 紀錄本回合能力／技能牌次數 ＋ 收藏品（綠葉菜罐頭 / 轟鳴之手 / 鏽刃·突襲 / 老蒲扇） ===
    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card == null || !card.IsMutable || card.Owner == null) return Task.CompletedTask;

        ulong netId = card.Owner.NetId;

        if (card.Type == CardType.Power)
        {
            _powerCardsPlayedThisTurn[netId] = _powerCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }
        else if (card.Type == CardType.Skill)
        {
            _skillCardsPlayedThisTurn[netId] = _skillCardsPlayedThisTurn.GetValueOrDefault(netId) + 1;
        }

        if (!_cardTypesPlayedThisTurn.TryGetValue(netId, out HashSet<CardType>? seenTypes))
        {
            seenTypes = [];
            _cardTypesPlayedThisTurn[netId] = seenTypes;
        }
        seenTypes.Add(card.Type);

        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card == null || !card.IsMutable) return;
        Player? owner = card.Owner;
        if (owner == null || !owner.Creature.IsAlive) return;

        IRunState? runState = owner.RunState ?? CurrentRunState;
        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        // 坍縮範式「氣壓異常 / 氣壓失序」已移除第 4 張牌正回饋，僅保留抽牌減少效果。

        // 目標：戰略調度 — 觸發單回合能力／技能上限當下，立刻回復能量並抽牌（每回合限 1 次）
        if ((contracts.StrategicDispatchTriggerEnergy > 0 || contracts.StrategicDispatchTriggerDraw > 0) &&
            !_strategicDispatchRewardedThisTurn.Contains(owner.NetId))
        {
            bool hitPowerCap = card.Type == CardType.Power &&
                               contracts.MaxPowerCardsPerTurn > 0 &&
                               _powerCardsPlayedThisTurn.GetValueOrDefault(owner.NetId) >= contracts.MaxPowerCardsPerTurn;
            bool hitSkillCap = card.Type == CardType.Skill &&
                               contracts.MaxSkillCardsPerTurn > 0 &&
                               _skillCardsPlayedThisTurn.GetValueOrDefault(owner.NetId) >= contracts.MaxSkillCardsPerTurn;

            if (hitPowerCap || hitSkillCap)
            {
                _strategicDispatchRewardedThisTurn.Add(owner.NetId);
                if (contracts.StrategicDispatchTriggerEnergy > 0)
                {
                    await PlayerCmd.GainEnergy(contracts.StrategicDispatchTriggerEnergy, owner);
                }

                if (contracts.StrategicDispatchTriggerDraw > 0)
                {
                    await CardPileCmd.Draw(choiceContext, contracts.StrategicDispatchTriggerDraw, owner);
                }
            }
        }

        // 源石環境：目的性侵蝕 — 打出能力牌時敵方獲甲與力量，玩家立刻回復能量
        if (card.Type == CardType.Power &&
            (contracts.TargetedErosionEnemyBlock > 0 || contracts.TargetedErosionEnemyStrength > 0 || contracts.TargetedErosionPlayerEnergy > 0))
        {
            CombatState? cs = CurrentCombatState;
            if (cs != null)
            {
                int pCount = Math.Max(1, cs.PlayerCreatures.Count);
                var aliveEnemies = cs.HittableEnemies.Where(e => e.IsAlive).ToList();
                if (aliveEnemies.Count > 0)
                {
                    if (contracts.TargetedErosionEnemyBlock > 0)
                    {
                        decimal gainBlk = contracts.TargetedErosionEnemyBlock * pCount;
                        foreach (Creature enemy in aliveEnemies)
                        {
                            await CreatureCmd.GainBlock(enemy, gainBlk, ValueProp.Unpowered, null, fast: true);
                        }
                    }

                    if (contracts.TargetedErosionEnemyStrength > 0)
                    {
                        await PowerCmd.Apply<StrengthPower>(choiceContext, aliveEnemies, contracts.TargetedErosionEnemyStrength, null, null);
                    }
                }
            }

            if (contracts.TargetedErosionPlayerEnergy > 0)
            {
                await PlayerCmd.GainEnergy(contracts.TargetedErosionPlayerEnergy, owner);
            }
        }

        CollectibleAggregate col = contracts.GetPlayerCollectibles(owner.NetId);
        if (col.OwnedCount <= 0) return;

        // 敘拉古人的憤怒：每回合首次實際花費 ≥2 點能量出牌時，回復能量並抽牌
        if ((col.HighCostFirstCardEnergy > 0 || col.HighCostFirstCardDraw > 0) &&
            cardPlay != null &&
            cardPlay.Resources.EnergySpent >= 2 &&
            _highCostTriggeredThisTurn.Add(owner.NetId))
        {
            if (col.HighCostFirstCardEnergy > 0)
            {
                await PlayerCmd.GainEnergy(col.HighCostFirstCardEnergy, owner);
            }

            if (col.HighCostFirstCardDraw > 0)
            {
                await CardPileCmd.Draw(choiceContext, col.HighCostFirstCardDraw, owner);
            }
        }

        // 皇帝的收藏：每打出 1 張能力牌對全體敵人造成非攻擊直傷並獲得護甲
        if (card.Type == CardType.Power)
        {
            int powerCount = _powersPlayedThisCombat.GetValueOrDefault(owner.NetId) + 1;
            _powersPlayedThisCombat[owner.NetId] = powerCount;

            if (col.PowerPlayAoeDamage > 0 || col.PowerPlayBlock > 0)
            {
                if (col.PowerPlayAoeDamage > 0 && CurrentCombatState != null)
                {
                    var aliveEnemies = CurrentCombatState.HittableEnemies.Where(e => e.IsAlive).ToList();
                    if (aliveEnemies.Count > 0)
                    {
                        await CreatureCmd.Damage(choiceContext, aliveEnemies, col.PowerPlayAoeDamage, ValueProp.Unpowered, owner.Creature);
                    }
                }

                if (col.PowerPlayBlock > 0 && owner.Creature.IsAlive)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.PowerPlayBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            // 「聖城之擁」：每場戰鬥前 2 張能力牌賦予 1 層人工製品與 +8 護甲
            if (powerCount <= 2 && (col.FirstTwoPowersArtifact > 0 || col.FirstTwoPowersBlock > 0) && owner.Creature.IsAlive)
            {
                if (col.FirstTwoPowersArtifact > 0)
                {
                    await PowerCmd.Apply<ArtifactPower>(choiceContext, owner.Creature, col.FirstTwoPowersArtifact, null, null);
                }

                if (col.FirstTwoPowersBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.FirstTwoPowersBlock, ValueProp.Unpowered, null, fast: true);
                }
            }
        }

        if (card.Type == CardType.Skill)
        {
            int skillCount = _skillCardsPlayedThisTurn.GetValueOrDefault(owner.NetId);

            // 「法術殺手」：每回合打出第 2 張技能牌對全體敵人造成 6 點非攻擊傷害
            if (col.SecondSkillAoeDamage > 0 && skillCount == 2 && CurrentCombatState != null)
            {
                var aliveEnemies = CurrentCombatState.HittableEnemies.Where(e => e.IsAlive).ToList();
                if (aliveEnemies.Count > 0)
                {
                    await CreatureCmd.Damage(choiceContext, aliveEnemies, col.SecondSkillAoeDamage, ValueProp.Unpowered, owner.Creature);
                }
            }

            // 斷杖·織法者：每回合每打出 3 張技能牌，獲得 8 護甲並抽 1 張牌
            if ((col.Every3SkillsBlock > 0 || col.Every3SkillsDraw > 0) && skillCount > 0 && skillCount % 3 == 0 && owner.Creature.IsAlive)
            {
                if (col.Every3SkillsBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.Every3SkillsBlock, ValueProp.Unpowered, null, fast: true);
                }

                if (col.Every3SkillsDraw > 0)
                {
                    await CardPileCmd.Draw(choiceContext, col.Every3SkillsDraw, owner);
                }
            }
        }

        // 綠葉菜罐頭：打出技能牌蓄勢，打出攻擊牌後消耗
        if (col.SkillBoostNextAttackFraction > 0m)
        {
            if (card.Type == CardType.Skill)
            {
                _skillBoostReadyPlayers.Add(owner.NetId);
            }
            else if (card.Type == CardType.Attack)
            {
                _skillBoostReadyPlayers.Remove(owner.NetId);
            }
        }

        if (card.Type == CardType.Attack)
        {
            // 轟鳴之手：每場戰鬥每打出 3 張攻擊牌獲得力量
            if (col.StrengthPer3Attacks > 0)
            {
                int count = _attacksPlayedThisCombat.GetValueOrDefault(owner.NetId) + 1;
                _attacksPlayedThisCombat[owner.NetId] = count;
                if (count % 3 == 0)
                {
                    await PowerCmd.Apply<StrengthPower>(choiceContext, owner.Creature, col.StrengthPer3Attacks, null, null);
                }
            }

            // 鏽刃-神力：第 1 回合每打出 1 張攻擊牌獲得護甲
            if (col.FirstTurnAttackGrantBlock > 0 && (CurrentCombatState?.RoundNumber ?? 1) == 1)
            {
                await CreatureCmd.GainBlock(owner.Creature, col.FirstTurnAttackGrantBlock, ValueProp.Unpowered, null, fast: true);
            }

            // 漆黑的舞鞋：每打出 1 張攻擊牌獲得 2 點護甲
            if (col.AttackPlayGrantBlock > 0)
            {
                await CreatureCmd.GainBlock(owner.Creature, col.AttackPlayGrantBlock, ValueProp.Unpowered, null, fast: true);
            }
        }
    }

    // === 每回合基礎能量上限：協同戰術：技巧（+1） ＋ 收藏品（國王的延伸 / 國王套裝 ≥2 件） ===
    public override decimal ModifyMaxEnergy(Player player, decimal amount)
    {
        IRunState? runState = player?.RunState ?? CurrentRunState;
        if (runState == null) return amount;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        decimal result = amount;
        if (config != null && config.HasSupport(SupportContractCatalog.TacticsId))
        {
            result += 1m;
        }

        if (player != null && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            result += col.GetEffectiveMaxEnergyBonus(
                player.Creature.CurrentHp,
                player.Creature.MaxHp,
                contracts.NormalCombatWins,
                contracts.EliteCombatWins,
                contracts.BossCombatWins);
        }

        return result;
    }

    // === 環境：險峻地勢 — 僅於玩家回合主動打牌／消耗操作後推至最左或最右時才自動消耗 ===
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        _playerTurnActive = true;
        if (player == null || !player.Creature.IsAlive) return;

        // 目標：違約金的花光能量抽牌獎勵已於本回合抽牌時套用，在此清除標記
        _zeroEnergyBonusDrawNextTurn.Remove(player.NetId);

        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null || combatState == null) return;

        if (!Entry.TryGetContractState(runState, out ContractRunState? contracts) || contracts == null)
        {
            return;
        }

        // === ❄️ 藏品「永夜的窺視」：每回合開始固定流失 2 血（不致死） ===
        CollectibleAggregate turnCol = contracts.GetPlayerCollectibles(player.NetId);
        if (turnCol.TurnStartSelfHpLoss > 0 && player.Creature.CurrentHp > 1)
        {
            int nextHp = Math.Max(1, player.Creature.CurrentHp - turnCol.TurnStartSelfHpLoss);
            player.Creature.SetCurrentHpInternal(nextHp);
        }

        // === ❄️ 坍縮範式「去量化 / 去量深化」：每回合隨機使手牌中 1 / 2 張牌本回合費用 +1（封頂 3 費，無正回饋） ===
        if (contracts.Sami.Enabled)
        {
            int dqLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmDequantization);
            SamiCardEffectTracker.ClearDequantForPlayer(player.NetId);
            if (dqLv > 0 && player.PlayerCombatState?.Hand != null)
            {
                List<CardModel> handCards = player.PlayerCombatState.Hand.Cards
                    .Where(c => c != null && c.IsMutable && !c.EnergyCost.CostsX && c.EnergyCost.GetResolved() >= 0 && c.EnergyCost.GetResolved() < 3)
                    .ToList();
                if (handCards.Count > 0)
                {
                    var rng = new Random(DeterministicHash.Combine(runState.Rng.StringSeed, player.NetId, combatState.RoundNumber, handCards.Count, "sami_dq"));
                    int upCount = Math.Min(handCards.Count, dqLv >= 2 ? 2 : 1);
                    var shuffled = handCards.OrderBy(_ => rng.Next()).ToList();
                    for (int i = 0; i < upCount; i++)
                    {
                        CardModel c = shuffled[i];
                        int cur = c.EnergyCost.GetResolved();
                        c.EnergyCost.SetThisTurn(Math.Min(3, cur + 1), false);
                        SamiCardEffectTracker.MarkDequant(c, raised: true);
                    }
                }
            }
        }

        if (contracts.RuggedTerrainPerTurn <= 0)
        {
            return;
        }

        int count = contracts.RuggedTerrainPerTurn;
        if (contracts.RuggedTerrainExtraCycleBonus > 0 && (combatState.RoundNumber - 1) % 3 == 0)
        {
            count += contracts.RuggedTerrainExtraCycleBonus;
        }

        CardPile? hand = player.PlayerCombatState?.Hand;
        if (hand == null) return;

        for (int i = 0; i < count; i++)
        {
            if (hand.Cards.Count >= CardPile.MaxCardsInHand)
            {
                break;
            }

            RuggedTerrainCard card = combatState.CreateCard<RuggedTerrainCard>(player);
            await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, null, CardPilePosition.Random);
        }
        // 不在剛插入手牌當下立刻秒消，避免一開回合還沒操作就莫名觸發；須由玩家出牌或操作將其推至邊界！
    }

    public override Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        _playerTurnActive && cardPlay?.Card?.Owner != null
            ? CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, cardPlay.Card.Owner)
            : Task.CompletedTask;

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card == null || !card.IsMutable || card.Owner == null)
        {
            return;
        }

        Player owner = card.Owner;
        CombatState? cs = CurrentCombatState;
        IRunState? rs = owner.RunState ?? CurrentRunState;

        // 「苦痛的快樂」：每當消耗 1 張牌時，立刻獲得 3 護甲並對隨機 1 名存活敵人造成 4 點非攻擊傷害
        if (owner.Creature.IsAlive && rs != null &&
            Entry.TryGetContractState(rs, out ContractRunState? contracts) && contracts != null)
        {
            CollectibleAggregate col = contracts.GetPlayerCollectibles(owner.NetId);
            if (col.ExhaustGrantBlock > 0 || col.ExhaustRandomDamage > 0)
            {
                if (col.ExhaustGrantBlock > 0)
                {
                    await CreatureCmd.GainBlock(owner.Creature, col.ExhaustGrantBlock, ValueProp.Unpowered, null, fast: true);
                }

                if (col.ExhaustRandomDamage > 0 && cs != null)
                {
                    List<Creature> aliveEnemies = cs.HittableEnemies
                        .Where(e => e.IsAlive)
                        .OrderBy(e => e.CombatId)
                        .ToList();
                    if (aliveEnemies.Count > 0)
                    {
                        _exhaustTriggerCounter++;
                        int idx = DeterministicHash.CombineNonNegative(cs.RoundNumber, owner.NetId, _exhaustTriggerCounter) % aliveEnemies.Count;
                        await CreatureCmd.Damage(choiceContext, new[] { aliveEnemies[idx] }, col.ExhaustRandomDamage, ValueProp.Unpowered, owner.Creature);
                    }
                }
            }
        }

        if (_playerTurnActive && !causedByEthereal && card is not RuggedTerrainCard)
        {
            await CheckAndAutoExhaustEdgeTerrainAsync(choiceContext, owner);
        }
    }

    private async Task CheckAndAutoExhaustEdgeTerrainAsync(PlayerChoiceContext choiceContext, Player player)
    {
        if (!_playerTurnActive || player == null || !player.Creature.IsAlive) return;
        if (CurrentCombatState?.CurrentSide != CombatSide.Player) return;
        CardPile? hand = player.PlayerCombatState?.Hand;
        if (hand == null || hand.Cards.Count == 0) return;

        ulong netId = player.NetId;
        if (!_checkingTerrainPlayers.Add(netId))
        {
            return;
        }

        try
        {
            while (player.Creature.IsAlive && hand.Cards.Count > 0)
            {
                RuggedTerrainCard? edgeCard = null;
                if (hand.Cards[0] is RuggedTerrainCard leftCard)
                {
                    edgeCard = leftCard;
                }
                else if (hand.Cards[hand.Cards.Count - 1] is RuggedTerrainCard rightCard)
                {
                    edgeCard = rightCard;
                }

                if (edgeCard == null)
                {
                    break;
                }

                await CardCmd.Exhaust(choiceContext, edgeCard);

                // 輕微正反饋：成功透過操作把險峻地塊推至邊緣清除時，給予 2 點護甲（絕境協議下取消此正收益）！
                bool abyssActive = player.Creature.CombatState?.RunState != null &&
                                   CustomPowerHelpers.IsAbyssModeActive(player.Creature.CombatState.RunState);
                if (player.Creature.IsAlive && !abyssActive)
                {
                    await CreatureCmd.GainBlock(player.Creature, 2m, ValueProp.Unpowered, null, fast: true);
                }
            }
        }
        finally
        {
            _checkingTerrainPlayers.Remove(netId);
        }
    }

    // === 回合開始：能量扣除（深度滲透 I/II） / 多人獵殺標記每回合輪換 / 敵方軟狂暴 ===
    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        IRunState? runState = combatState.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            ResetTurnCardCounters();

            // 支援合約「目標：經費充足」：每場戰鬥第 1 回合額外獲得 +2 能量
            if (combatState.RoundNumber == 1 &&
                Entry.TryGetRunConfig(runState, out DifficultyRunConfig runCfg) &&
                runCfg.HasSupport(SupportContractCatalog.FundingId))
            {
                foreach (Creature participant in participants)
                {
                    if (participant.Player != null && participant.IsAlive)
                    {
                        await PlayerCmd.GainEnergy(2m, participant.Player);
                    }
                }
            }

            int energyLoss = 0;
            if (combatState.RoundNumber == 1 && contracts.FirstTurnEnergyPenalty > 0)
            {
                energyLoss += contracts.FirstTurnEnergyPenalty;
            }

            if (combatState.RoundNumber == 4 && contracts.FourthTurnEnergyPenalty > 0)
            {
                energyLoss += contracts.FourthTurnEnergyPenalty;
            }

            int sharedEnergyGain = 0;
            if (combatState.RoundNumber == 1 && contracts.PlayerFirstTurnBonusEnergy > 0)
            {
                sharedEnergyGain += contracts.PlayerFirstTurnBonusEnergy;
            }

            if (combatState.RoundNumber == 2 && contracts.PlayerSecondTurnBonusEnergy > 0)
            {
                sharedEnergyGain += contracts.PlayerSecondTurnBonusEnergy;
            }

            // 協同：戰線連坐 — 上回合全員零破甲完美防禦時，本回合全隊額外 +1 能量！
            if (combatState.RoundNumber >= 2 &&
                combatState.PlayerCreatures.Count >= 2 &&
                contracts.SquadZeroBreachBonusEnergy > 0 &&
                !_squadAnyBreachLastRound)
            {
                sharedEnergyGain += contracts.SquadZeroBreachBonusEnergy;
            }
            _squadAnyBreachLastRound = false;
            _squadBreachedPlayersThisTurn.Clear();
            _squadBreachedDazedThisTurn = false;

            bool isEliteOrBoss = IsEliteOrBossCombat(runState);

            foreach (Creature participant in participants)
            {
                if (!participant.IsPlayer || participant.IsPet || participant.Player == null || !participant.IsAlive)
                {
                    continue;
                }

                CollectibleAggregate col = contracts.GetPlayerCollectibles(participant.Player.NetId);
                int eliteBossEnergy = (combatState.RoundNumber == 1 && isEliteOrBoss) ? col.EliteBossFirstTurnEnergy : 0;
                int personalEnergyGain = sharedEnergyGain + (combatState.RoundNumber == 1 ? col.FirstTurnEnergyBonus : 0) + eliteBossEnergy;
                int netEnergyDelta = personalEnergyGain - energyLoss;
                if (netEnergyDelta > 0)
                {
                    await PlayerCmd.GainEnergy(netEnergyDelta, participant.Player);
                }
                else if (netEnergyDelta < 0)
                {
                    await PlayerCmd.LoseEnergy(-netEnergyDelta, participant.Player);
                }

                int turnStartBlock = contracts.PlayerTurnStartBonusBlock +
                                     col.GetEffectiveTurnStartBlock(participant.CurrentHp, participant.MaxHp);
                if (turnStartBlock > 0)
                {
                    await CreatureCmd.GainBlock(participant, turnStartBlock, ValueProp.Unpowered, null, fast: true);
                }
            }

            // 多人「協同：火力輪換」：每回合確定性輪換 1 位主攻手（+25%/+35%），其餘支援位降攻（-30%/-45%）
            if (contracts.FireRotationSupportPenalty > 0m && combatState.PlayerCreatures.Count >= 2)
            {
                var alivePlayers = combatState.PlayerCreatures
                    .Where(c => c.IsAlive && !c.IsPet && c.Player != null)
                    .OrderBy(c => c.Player!.NetId)
                    .ToList();

                if (alivePlayers.Count >= 2)
                {
                    int primaryIdx = Math.Abs((combatState.RoundNumber - 1) + runState.TotalFloor + 1) % alivePlayers.Count;
                    Creature primary = alivePlayers[primaryIdx];
                    foreach (Creature p in alivePlayers)
                    {
                        FireRotationPower? fr = p.GetPower<FireRotationPower>();
                        if (fr == null)
                        {
                            fr = await PowerCmd.Apply<FireRotationPower>(new BlockingPlayerChoiceContext(), p, p == primary ? 1 : 0, null, null);
                        }
                        fr?.SetPrimaryRole(p == primary);
                    }
                }
            }

            // 多人「獵殺標記」：每回合確定性輪換標記 1 位存活玩家 ＋ 發放主坦紅利（能量與抽牌）
            if (contracts.HasFocusHunt && combatState.PlayerCreatures.Count >= 2)
            {
                var alivePlayers = combatState.PlayerCreatures
                    .Where(c => c.IsAlive && c.Player != null)
                    .OrderBy(c => c.Player!.NetId)
                    .ToList();

                if (alivePlayers.Count >= 2)
                {
                    int targetIdx = Math.Abs((combatState.RoundNumber - 1) + runState.TotalFloor) % alivePlayers.Count;
                    Creature chosen = alivePlayers[targetIdx];
                    _currentHuntedNetId = chosen.Player!.NetId;

                    foreach (Creature p in combatState.PlayerCreatures)
                    {
                        if (p != chosen && p.GetPower<HuntedTargetPower>() != null)
                        {
                            await PowerCmd.Remove<HuntedTargetPower>(p);
                        }
                    }

                    if (chosen.GetPower<HuntedTargetPower>() == null)
                    {
                        await PowerCmd.Apply<HuntedTargetPower>(new ThrowingPlayerChoiceContext(), chosen, 1, null, null);
                    }

                    if (contracts.FocusHuntTargetBonusEnergy > 0)
                    {
                        await PlayerCmd.GainEnergy(contracts.FocusHuntTargetBonusEnergy, chosen.Player);
                    }

                    if (contracts.FocusHuntTargetBonusDraw > 0)
                    {
                        await CardPileCmd.Draw(new ThrowingPlayerChoiceContext(), contracts.FocusHuntTargetBonusDraw, chosen.Player);
                    }
                }
                else
                {
                    _currentHuntedNetId = 0;
                    foreach (Creature p in combatState.PlayerCreatures)
                    {
                        if (p.GetPower<HuntedTargetPower>() != null)
                        {
                            await PowerCmd.Remove<HuntedTargetPower>(p);
                        }
                    }
                }
            }

            return;
        }

        if (side == CombatSide.Enemy)
        {
            int playerCount = Math.Max(1, combatState.PlayerCreatures.Count);
            int enrageStr = contracts.GetEnemyEnrageStrengthForRound(combatState.RoundNumber);
            decimal enrageBlk = contracts.GetEnemyEnrageBlockForRound(combatState.RoundNumber, playerCount);
            if (enrageStr <= 0 && enrageBlk <= 0m) return;

            var enemies = combatState.HittableEnemies.Where(e => e.IsAlive).ToList();
            if (enemies.Count == 0) return;

            if (enrageStr > 0)
            {
                await PowerCmd.Apply<StrengthPower>(
                    new BlockingPlayerChoiceContext(),
                    enemies,
                    enrageStr,
                    null,
                    null);
            }

            if (enrageBlk > 0m)
            {
                foreach (Creature enemy in enemies)
                {
                    await CreatureCmd.GainBlock(enemy, enrageBlk, ValueProp.Unpowered, null, fast: true);
                }
            }
        }
    }

    // === 洗牌觸發：目標：效率低下（塞暈眩＋抽牌回能） ＋ 協同戰術：重部署 ＋ 收藏品「純白舞鞋」 ===
    public override async Task AfterShuffle(PlayerChoiceContext choiceContext, Player shuffler)
    {
        if (shuffler?.Creature == null || !shuffler.Creature.IsAlive) return;

        IRunState? runState = shuffler.RunState ?? CurrentRunState;
        if (runState == null) return;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        if (contracts != null)
        {
            if (contracts.ShuffleDazedCount > 0)
            {
                await CardPileCmd.AddToCombatAndPreview<Dazed>(
                    shuffler.Creature,
                    PileType.Discard,
                    contracts.ShuffleDazedCount,
                    null,
                    CardPilePosition.Bottom);
            }

            if (contracts.ShuffleBonusEnergy > 0)
            {
                await PlayerCmd.GainEnergy(contracts.ShuffleBonusEnergy, shuffler);
            }

            if (contracts.ShuffleBonusDraw > 0)
            {
                await CardPileCmd.Draw(choiceContext, contracts.ShuffleBonusDraw, shuffler);
            }

            CollectibleAggregate col = contracts.GetPlayerCollectibles(shuffler.NetId);
            if (col.ShuffleGrantBlock > 0)
            {
                await CreatureCmd.GainBlock(shuffler.Creature, col.ShuffleGrantBlock, ValueProp.Unpowered, null, fast: true);
            }
        }

        if (config != null && config.HasSupport(SupportContractCatalog.RedeployId))
        {
            await PlayerCmd.GainEnergy(1m, shuffler);
        }
    }

    // === 目標：反裝甲（雙面刃正回饋：打破敵方護甲時攻擊者獲護甲＋每回合首破回能量） ===
    public override async Task AfterBlockBroken(PlayerChoiceContext choiceContext, Creature target, Creature? breaker)
    {
        if (target == null || target.Side != CombatSide.Enemy || breaker == null) return;

        Player? owner = ResolveOwningPlayer(breaker);
        if (owner == null || !owner.Creature.IsAlive) return;

        IRunState? runState = owner.RunState ?? CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (contracts.EnemyBlockBrokenRewardBlock > 0)
        {
            await CreatureCmd.GainBlock(owner.Creature, contracts.EnemyBlockBrokenRewardBlock, ValueProp.Unpowered, null, fast: true);
        }

        if (contracts.EnemyBlockBrokenRewardEnergy > 0 && _enemyBreakEnergyUsedThisTurn.Add(owner.NetId))
        {
            await PlayerCmd.GainEnergy(contracts.EnemyBlockBrokenRewardEnergy, owner);
        }
    }

    // === 回合結束：敵方「目標：反裝甲」補甲 ＋ 玩家收藏品「騎士戒律」（剩餘能量轉護甲） ===
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        IRunState? runState = CurrentRunState;
        if (runState == null ||
            !Entry.TryGetContractState(runState, out ContractRunState? contracts) ||
            contracts == null)
        {
            return;
        }

        if (side == CombatSide.Player)
        {
            _playerTurnActive = false;
            int playerCount = Math.Max(1, CurrentCombatState?.PlayerCreatures.Count ?? runState.Players.Count);
            var aliveEnemies = CurrentCombatState?.HittableEnemies.Where(e => e.IsAlive).ToList() ?? [];

            foreach (Creature p in participants)
            {
                if (!p.IsPlayer || p.IsPet || p.Player == null || !p.IsAlive) continue;
                int remainingEnergy = p.Player.PlayerCombatState?.Energy ?? 0;

                CollectibleAggregate col = contracts.GetPlayerCollectibles(p.Player.NetId);
                if (col.TurnEndHeal > 0)
                {
                    await CreatureCmd.Heal(p, col.TurnEndHeal);
                }

                if (col.UnspentEnergyToBlock > 0 && remainingEnergy > 0)
                {
                    decimal gain = remainingEnergy * col.UnspentEnergyToBlock;
                    await CreatureCmd.GainBlock(p, gain, ValueProp.Unpowered, null, fast: true);
                }

                // 目標：違約金 — 剩餘能量幫敵補甲；花光能量（剩 0）下回合開局多抽 1 牌
                if (contracts.BreachPenaltyEnemyBlockPerEnergy > 0 && remainingEnergy > 0 && aliveEnemies.Count > 0)
                {
                    decimal enemyGain = remainingEnergy * contracts.BreachPenaltyEnemyBlockPerEnergy * playerCount;
                    foreach (Creature enemy in aliveEnemies)
                    {
                        await CreatureCmd.GainBlock(enemy, enemyGain, ValueProp.Unpowered, null, fast: true);
                    }
                }
                else if (contracts.BreachPenaltyZeroEnergyBonusDraw > 0 && remainingEnergy == 0)
                {
                    _zeroEnergyBonusDrawNextTurn.Add(p.Player.NetId);
                }
            }

            return;
        }

        if (side == CombatSide.Enemy && contracts.EnemyEndTurnBlock > 0)
        {
            int playerCount = Math.Max(1, CurrentCombatState?.PlayerCreatures.Count ?? runState.Players.Count);
            int roundNum = Math.Max(1, CurrentCombatState?.RoundNumber ?? 1);
            decimal decay = DifficultyMath.GetTurnBlockDecayMultiplier(roundNum - 1);
            decimal scaledEndBlock = Math.Max(1m, DifficultyMath.RoundAwayFromZero(contracts.EnemyEndTurnBlock * playerCount * decay));
            foreach (Creature enemy in participants.Where(c => c.Side == CombatSide.Enemy && c.IsAlive))
            {
                await CreatureCmd.GainBlock(enemy, scaledEndBlock, ValueProp.Unpowered, null, fast: true);
            }
        }
    }

    // === 玩家抽牌調整（詞條雙面刃 ＋ 支援合約 ＋ 收藏品「國王的新槍 / 純白舞鞋」） ===
    public override decimal ModifyHandDraw(Player player, decimal count)
    {
        IRunState? runState = player.RunState ?? CurrentRunState;
        CombatState? combatState = CurrentCombatState;
        if (runState == null) return count;

        Entry.TryGetRunConfig(runState, out DifficultyRunConfig config);
        Entry.TryGetContractState(runState, out ContractRunState? contracts);

        decimal result = count;
        int roundNum = combatState?.RoundNumber ?? 1;

        if (contracts != null)
        {
            if (contracts.EveryTurnDrawPenalty > 0)
            {
                result = DifficultyMath.ApplyDrawPenaltyWithFloor(result, contracts.EveryTurnDrawPenalty, 3m);
            }

            if (contracts.FirstTurnDrawPenalty > 0 && roundNum == 1)
            {
                result = DifficultyMath.ApplyDrawPenaltyWithFloor(result, contracts.FirstTurnDrawPenalty, 1m);
            }

            if (contracts.PlayerFirstTurnBonusDraw > 0 && roundNum == 1)
            {
                result += contracts.PlayerFirstTurnBonusDraw;
            }

            if (contracts.PlayerSecondTurnBonusDraw > 0 && roundNum == 2)
            {
                result += contracts.PlayerSecondTurnBonusDraw;
            }

            if (contracts.BreachPenaltyZeroEnergyBonusDraw > 0 &&
                roundNum >= 2 &&
                _zeroEnergyBonusDrawNextTurn.Contains(player.NetId))
            {
                result += contracts.BreachPenaltyZeroEnergyBonusDraw;
            }

            CollectibleAggregate col = contracts.GetPlayerCollectibles(player.NetId);
            int kingFirstDraw = col.GetEffectiveFirstTurnDrawBonus(player.Creature.CurrentHp, player.Creature.MaxHp);
            if (kingFirstDraw > 0 && roundNum == 1)
            {
                result += kingFirstDraw;
            }

            // ❄️ 藏品「永夜的窺視」：每回合額外抽 1 張牌
            if (col.EveryTurnExtraDraw > 0)
            {
                result += col.EveryTurnExtraDraw;
            }

            // ❄️ 銀凇止境 DLC 坍縮範式抽牌調整（氣壓異常每第 3 回合／氣壓失序每偶數回合少抽 1 牌，無正回饋）
            if (contracts.Sami.Enabled)
            {
                int pressLv = contracts.Sami.GetParadigmLevel(SamiDlcCatalog.ParadigmPressure);
                if ((pressLv == 1 && roundNum >= 3 && roundNum % 3 == 0) || (pressLv >= 2 && roundNum >= 2 && roundNum % 2 == 0))
                {
                    result = DifficultyMath.ApplyDrawPenaltyWithFloor(result, 1, 3m);
                }
            }

            if (col.EarlyTwoTurnsDrawBonus > 0 && (roundNum == 1 || roundNum == 2))
            {
                result += col.EarlyTwoTurnsDrawBonus;
            }
        }

        if (config != null)
        {
            if (config.HasSupport(SupportContractCatalog.AssaultId))
            {
                result += 2m;
            }

            if (config.HasSupport(SupportContractCatalog.RedeployId) && roundNum == 1)
            {
                result += 2m;
            }
        }

        return Math.Min(10m, result);
    }

}
