namespace Realm.Maps;

using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private static readonly int[] BotPurchaseOrder = { SlotW, SlotE, SlotQ, SlotR };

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
                _api.IssueAttackMoveOrder(state.Hero, _arenaCenter);
                continue;
            }

            int owned = 0;
            for (int key = 0; key < SlotAbilityIds.Length * SlotOptionCount; key++)
                if (state.AbilityLevel[key] > 0) owned++;

            if (owned == 0)
            {
                _api.IssueAttackMoveOrder(state.Hero, enemy.Position);
                continue;
            }

            int pick = _api.RandomInt(0, owned - 1);
            int slot = -1;
            int option = -1;
            int seen = 0;
            for (int family = 0; family < SlotAbilityIds.Length && slot < 0; family++)
            {
                for (int index = 0; index < SlotOptionCount; index++)
                {
                    if (state.AbilityLevel[family * SlotOptionCount + index] <= 0) continue;
                    if (seen++ != pick) continue;
                    slot = family;
                    option = index;
                    break;
                }
            }

            string abilityId = SlotAbilityIds[slot][option];
            float manaCost = ManaCostFor(slot, state.AbilityLevel[slot * SlotOptionCount + option]);

            if (state.Hero.Mana >= manaCost && _api.GetAbilityCooldown(state.Hero, abilityId) <= 0f)
            {
                _api.CastAbility(state.Hero, abilityId, enemy.Position);
                _api.SetUnitMana(state.Hero, state.Hero.Mana - manaCost);
                _api.SetAbilityCooldown(state.Hero, abilityId, 9f);
            }

            _api.IssueAttackMoveOrder(state.Hero, enemy.Position);
        }
    }
}
