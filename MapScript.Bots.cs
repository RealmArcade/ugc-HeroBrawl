namespace Realm.Maps;

using System;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private static readonly int[] BotPurchaseOrder = { SlotW, SlotE, SlotQ, SlotR };
    private const string SlagRampartShortId = "cinder_slag_rampart";
    private const string EmberRecallShortId = "cinder_ember_recall";
    // Self-cast skills are only worth their mana when a fight is on: an enemy is close or the hero was just hit.
    private const float BotSelfCastEnemyRange = 10f;
    private const float BotRecentDamageSeconds = 2f;
    private const float BotRecallMinimumDistance = 3f;
    private const float BotRecallEnemyRange = 12f;
    private float _botCombatClock;

    private void TickBots(float delta)
    {
        _botClock += delta;
        if (_botClock < 1f) return;
        _botClock = 0f;

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            PlayerId player = _api.GetPlayer(state.Slot);
            if (!player.IsComputer || state.Eliminated) continue;

            if (!state.Ready)
            {
                BotSpend(state);
                if (_forgeClock <= 4f || GoldOf(state) < 110) state.Ready = true;
            }
        }
    }

    private void BotSpend(WarlockPlayerState state)
    {
        foreach (int slot in BotPurchaseOrder)
        {
            if (state.AbilityLast[slot] >= 0) continue;
            if (GoldOf(state) < AbilityCosts[slot]) continue;
            int option = BotFreeOption(state, slot);
            if (option < 0) continue;
            TryBuyAbility(state, slot, option);
            return;
        }

        foreach (int slot in BotPurchaseOrder)
        {
            int option = state.AbilityLast[slot];
            if (option < 0) continue;
            if (state.AbilityLevel[slot * SlotOptionCount + option] >= MaxAbilityLevel) continue;
            if (GoldOf(state) < AbilityCosts[slot]) continue;
            UpgradeAbility(state, slot, option);
            return;
        }

        if (state.ItemCount < 2)
        {
            for (int item = 0; item < ItemCosts.Length; item++)
            {
                if (state.Items[item] || GoldOf(state) < ItemCosts[item]) continue;
                BuyItem(state, item);
                return;
            }
        }

    }

    private int BotFreeOption(WarlockPlayerState state, int slot)
    {
        int first = _api.RandomInt(0, SlotOptionCount - 1);
        for (int offset = 0; offset < SlotOptionCount; offset++)
        {
            int option = (first + offset) % SlotOptionCount;
            if (!state.HasAbility(slot, option)) return option;
        }

        return -1;
    }

    private void TickBotCombat(float delta)
    {
        _botCombatClock += delta;
        if (_botCombatClock < 1.5f) return;
        _botCombatClock = 0f;

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            PlayerId player = _api.GetPlayer(state.Slot);
            if (!player.IsComputer || state.Eliminated) continue;
            if (!state.Hero.IsValid || state.Hero.IsDead) continue;

            UnitId enemy = NearestEnemy(state, 14f);
            if (!enemy.IsValid)
            {
                _api.IssueMoveOrder(state.Hero, _arenaCenter);
                continue;
            }

            int owned = 0;
            for (int key = 0; key < SlotAbilityIds.Length * SlotOptionCount; key++)
                if (state.AbilityLevel[key] > 0) owned++;

            if (owned == 0)
            {
                if (CanReachWithAbility(state.Hero, enemy, EmberShoveAbilityId))
                    TryBotCast(state, EmberShoveAbilityId, enemy.Position, EmberShoveManaCost, EmberShoveCooldown);

                _api.IssueMoveOrder(state.Hero, enemy.Position);
                continue;
            }

            // The engine refuses a cast aimed beyond the ability's range, and the lines below would still spend mana
            // and cooldown for it, so the bot only picks an ability that can reach the enemy from where it stands.
            int reachable = 0;
            for (int family = 0; family < SlotAbilityIds.Length; family++)
            {
                for (int index = 0; index < SlotOptionCount; index++)
                {
                    if (state.AbilityLevel[family * SlotOptionCount + index] <= 0) continue;
                    if (CanBotPickAbility(state, enemy, SlotAbilityIds[family][index])) reachable++;
                }
            }

            if (reachable == 0)
            {
                _api.IssueMoveOrder(state.Hero, enemy.Position);
                continue;
            }

            int pick = _api.RandomInt(0, reachable - 1);
            int slot = -1;
            int option = -1;
            int seen = 0;
            for (int family = 0; family < SlotAbilityIds.Length && slot < 0; family++)
            {
                for (int index = 0; index < SlotOptionCount; index++)
                {
                    if (state.AbilityLevel[family * SlotOptionCount + index] <= 0) continue;
                    if (!CanBotPickAbility(state, enemy, SlotAbilityIds[family][index])) continue;
                    if (seen++ != pick) continue;
                    slot = family;
                    option = index;
                    break;
                }
            }

            string abilityId = SlotAbilityIds[slot][option];
            float manaCost = ManaCostFor(slot, state.AbilityLevel[slot * SlotOptionCount + option]);
            TryBotCast(state, abilityId, CastTargetFor(state.Hero, enemy, abilityId), manaCost, CooldownFor(slot, option), IsRecallReturn(state, abilityId));

            _api.IssueMoveOrder(state.Hero, enemy.Position);
        }
    }

    // An ability with no cast range is cast on the caster itself, so the engine's target-distance check can never
    // refuse it; every other ability is aimed at the enemy and is only picked when the enemy is inside its range.
    private static bool CanReachWithAbility(UnitId hero, UnitId enemy, string abilityId)
    {
        string shortId = ShortAbilityId(abilityId);
        float range = CastRangeFor(shortId);
        if (range <= 0f) return true;

        float distance = Vector3.Distance(hero.Position, enemy.Position);
        if (IsSlagRampart(shortId))
            return distance >= RampartMinimumDistance && distance <= range;
        return distance <= range;
    }

    private static bool IsSlagRampart(string shortId) =>
        string.Equals(shortId, SlagRampartShortId, StringComparison.OrdinalIgnoreCase);

    private static Vector3 CastTargetFor(UnitId hero, UnitId enemy, string abilityId) =>
        CastRangeFor(ShortAbilityId(abilityId)) <= 0f ? hero.Position : enemy.Position;

    private static bool IsEmberRecall(string shortId) =>
        string.Equals(shortId, EmberRecallShortId, StringComparison.OrdinalIgnoreCase);

    private bool IsRecallReturn(WarlockPlayerState state, string abilityId)
    {
        if (!IsEmberRecall(ShortAbilityId(abilityId))) return false;
        return state.BeaconActive && _matchSeconds <= state.BeaconUntil;
    }

    private bool BotThreatened(WarlockPlayerState state, UnitId enemy, float range) =>
        Vector3.Distance(state.Hero.Position, enemy.Position) <= range
        || _matchSeconds - state.LastDamagedAt <= BotRecentDamageSeconds;

    // Ranged abilities need the enemy inside their range; self-cast skills need a reason to be used at all.
    private bool CanBotPickAbility(WarlockPlayerState state, UnitId enemy, string abilityId)
    {
        string shortId = ShortAbilityId(abilityId);
        if (CastRangeFor(shortId) > 0f) return CanReachWithAbility(state.Hero, enemy, abilityId);
        return BotSelfCastReady(state, enemy, shortId);
    }

    private bool BotSelfCastReady(WarlockPlayerState state, UnitId enemy, string shortId)
    {
        if (IsEmberRecall(shortId))
            return BotRecallReady(state, enemy);

        bool threatened = BotThreatened(state, enemy, BotSelfCastEnemyRange);
        switch (shortId)
        {
            case "cinder_ash_veil":
                return threatened && state.VeilUntil <= _matchSeconds;
            case "cinder_molten_plate":
                return threatened && !(state.ShieldAmount > 0f && _matchSeconds <= state.ShieldUntil);
            case "cinder_grave_anchor":
                return threatened && !(state.AnchorActive && _matchSeconds <= state.AnchorUntil);
            case "cinder_colossus_of_slag":
                return threatened && state.ColossusUntil <= _matchSeconds;
            default:
                return true;
        }
    }

    private bool BotRecallReady(WarlockPlayerState state, UnitId enemy)
    {
        bool threatened = BotThreatened(state, enemy, BotRecallEnemyRange);

        // A beacon is already set: only go back when it is far enough away to actually move the hero, and only
        // when there is a reason to retreat.
        if (state.BeaconActive && _matchSeconds <= state.BeaconUntil)
            return threatened && FlatDistance(state.Hero.Position, state.Beacon) >= BotRecallMinimumDistance;

        // No beacon: do not drop another one right after a recall that left the hero on the same spot.
        if (_matchSeconds - state.LastRecallCastAt <= EmberRecallSeconds
            && FlatDistance(state.Hero.Position, state.LastRecallCastPosition) < BotRecallMinimumDistance)
            return false;

        return threatened;
    }

    private bool TryBotCast(WarlockPlayerState state, string abilityId, Vector3 targetPosition, float manaCost, float cooldown, bool ignoreCooldown = false)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return false;
        if (state.Hero.Mana < manaCost) return false;
        if (!ignoreCooldown && _api.GetAbilityCooldown(state.Hero, abilityId) > 0f) return false;

        string shortId = ShortAbilityId(abilityId);
        float range = CastRangeFor(shortId);
        if (range > 0f && Vector3.Distance(state.Hero.Position, targetPosition) > range) return false;
        bool isRampart = IsSlagRampart(shortId);
        if (isRampart && FlatDistance(state.Hero.Position, targetPosition) < RampartMinimumDistance) return false;

        int wallsBefore = _walls.Count;
        float manaBefore = state.Hero.Mana;
        _api.CastAbility(state.Hero, abilityId, targetPosition);

        // The map refuses some rampart placements (too many walls, blocked ground, too close) and refunds that cast.
        // The bot pays after casting, so on a refusal it puts its mana back and charges nothing for a wall that never
        // went up.
        if (isRampart && _walls.Count == wallsBefore)
        {
            _api.SetUnitMana(state.Hero, manaBefore);
            return false;
        }

        _api.SetUnitMana(state.Hero, state.Hero.Mana - manaCost);
        _api.SetAbilityCooldown(state.Hero, abilityId, cooldown);

        if (IsEmberRecall(shortId))
        {
            state.LastRecallCastAt = _matchSeconds;
            state.LastRecallCastPosition = state.Hero.Position;
        }

        return true;
    }

    private static string ShortAbilityId(string abilityId)
    {
        int slash = abilityId.LastIndexOf('/');
        return slash >= 0 ? abilityId[(slash + 1)..] : abilityId;
    }
}
