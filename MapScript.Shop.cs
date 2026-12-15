namespace Realm.Maps;

using System;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private const int SlotQ = 0;
    private const int SlotW = 1;
    private const int SlotE = 2;
    private const int SlotR = 3;
    private const int SlotOptionCount = 5;
    private const int MaxAbilityLevel = 3;

    private const int PassiveAshenVitality = 0;
    private const int PassiveCinderAura = 1;
    private const int PassiveMoltenSkin = 2;
    private const int PassiveSparkstride = 3;
    private const int PassiveLastEmber = 4;

    private const int ItemEmberEdge = 0;
    private const int ItemSlagplate = 1;
    private const int ItemBoots = 2;
    private const int ItemPactFocus = 3;
    private const int ItemAnvilGirdle = 4;
    private const int ItemWardRing = 5;
    private const int ItemCrucibleOrb = 6;
    private const int ItemPhoenixEmber = 7;

    private const string EmberShoveAbilityId = "ability/cinder_ember_shove";
    private const float EmberShoveManaCost = 10f;

    private static readonly string[][] SlotAbilityIds =
    {
        new[]
        {
            "ability/cinder_ash_lance",
            "ability/cinder_hook_of_slag",
            "ability/cinder_emberstep",
            "ability/cinder_quake_palm",
            "ability/cinder_slag_bloom"
        },
        new[]
        {
            "ability/cinder_anvil_fist",
            "ability/cinder_slag_rampart",
            "ability/cinder_cinder_chain",
            "ability/cinder_vent_ride",
            "ability/cinder_cinder_mend"
        },
        new[]
        {
            "ability/cinder_ash_veil",
            "ability/cinder_molten_plate",
            "ability/cinder_grave_anchor",
            "ability/cinder_searing_brand",
            "ability/cinder_ember_recall"
        },
        new[]
        {
            "ability/cinder_anvil_from_heaven",
            "ability/cinder_slag_tide",
            "ability/cinder_pit_answers",
            "ability/cinder_colossus_of_slag",
            "ability/cinder_caldera_break"
        }
    };

    private static readonly string[] SlotAbilityNames =
    {
        "Ash Lance",
        "Hook of Slag",
        "Emberstep",
        "Quake Palm",
        "Slag Bloom",
        "Anvil Fist",
        "Slag Rampart",
        "Cinder Chain",
        "Vent Ride",
        "Cinder Mend",
        "Ash Veil",
        "Molten Plate",
        "Grave Anchor",
        "Searing Brand",
        "Ember Recall",
        "Anvil From Heaven",
        "Slag Tide",
        "The Pit Answers",
        "Colossus of Slag",
        "Caldera Break"
    };

    private static readonly string[] PassiveNames =
    {
        "Ashen Vitality",
        "Cinder Aura",
        "Molten Skin",
        "Sparkstride",
        "Last Ember"
    };

    private static readonly string[] PassiveEffects =
    {
        "+25% max health.",
        "Burns nearby enemies: 6 damage per second.",
        "+2 armor, +18% knockback resistance.",
        "+1 move speed, +0.6 mana regeneration.",
        "+10% ability power, 1 revival per round."
    };

    private const float PassiveGrantNoticeDelay = 2.5f;
    private const string PassiveGrantHeader = "Passive:";
    private const string PassiveCombatHeader = "Your passive:";
    private const string CombatStartLine = "Fight. The lava is the only line that matters.";
    private const string KitHeader = "Fight with:";
    private const string KitEmpty = "no ability bought yet - A shoves.";

    private static readonly int[] AbilityCosts = { 153, 160, 173, 200 };

    private static readonly float[][] AbilityCooldowns =
    {
        new[] { 3f, 3f, 3f, 3f, 3f },
        new[] { 5f, 5f, 5f, 5f, 5f },
        new[] { 7f, 7f, 7f, 7f, 4f },
        new[] { 10f, 10f, 9f, 12f, 12f }
    };

    private const float EmberShoveCooldown = 2f;

    private float CooldownFor(int slot, int option) => AbilityCooldowns[slot][option];

    private static readonly string[] ItemIdsInOrder =
    {
        "item/cinder_ember_edge",
        "item/cinder_slagplate",
        "item/cinder_boots",
        "item/cinder_pact_focus",
        "item/cinder_anvil_girdle",
        "item/cinder_ward_ring",
        "item/cinder_crucible_orb",
        "item/cinder_phoenix_ember"
    };

    private static readonly int[] ItemCosts = { 160, 170, 140, 150, 180, 160, 200, 220 };

    private static readonly string[] ItemNames =
    {
        "Ember Edge",
        "Slagplate",
        "Cinder Boots",
        "Pact Focus",
        "Anvil Girdle",
        "Ward Ring",
        "Crucible Orb",
        "Phoenix Ember"
    };

    private static char SlotKey(int slot) => "qwer"[slot];

    private static string AbilityKeyLabel(int slot) => char.ToUpperInvariant(SlotKey(slot)).ToString();

    private static int AbilityKey(int slot, int option) => slot * SlotOptionCount + option;

    private static string SlotAbilityName(int slot, int option) => SlotAbilityNames[slot * SlotOptionCount + option];

    private string AbilityLabel(int playerSlot, int slot, int option) =>
        _api.Translate(SlotAbilityName(slot, option), playerSlot);

    private static string UpgradeIdForAbility(int slot, int option) =>
        $"upgrade/warlock_{SlotKey(slot)}{option + 1}";

    private static string UpgradeIdForPassive(int option) => $"upgrade/warlock_p{option + 1}";

    private static string UpgradeIdForItem(int index) => $"upgrade/warlock_item_{index + 1}";

    private float GoldOf(WarlockPlayerState state) => _api.GetPlayer(state.Slot).Gold;

    private void AddGold(WarlockPlayerState state, int amount)
    {
        if (amount == 0) return;
        _api.AdjustPlayerGold(state.Slot, amount);
    }

    private void RegisterAbilities()
    {
        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int index = 0; index < SlotAbilityIds[slot].Length; index++)
            {
                string abilityId = SlotAbilityIds[slot][index];
                _api.AddUnitTypeAbility(UnitIds.ArcaneScholar, abilityId);
                _api.SetAbilityGridPosition(abilityId, slot, 0);
            }
        }

        _api.AddUnitTypeAbility(UnitIds.ArcaneScholar, EmberShoveAbilityId);
        _api.SetAbilityGridPosition(EmberShoveAbilityId, 0, 1);
    }

    private void ApplyAbilityLoadout(WarlockPlayerState state)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int option = 0; option < SlotOptionCount; option++)
            {
                string abilityId = SlotAbilityIds[slot][option];
                bool equipped = state.HasAbility(slot, option);
                _api.SetAbilityState(state.Hero, abilityId, !equipped, !equipped);
                if (equipped)
                    _api.SetAbilityManaCost(state.Hero, abilityId, ManaCostFor(slot, state.AbilityLevel[AbilityKey(slot, option)]));
            }
        }

        _api.SetAbilityState(state.Hero, EmberShoveAbilityId, false, false);
        _api.SetAbilityManaCost(state.Hero, EmberShoveAbilityId, EmberShoveManaCost);

        foreach (string abilityId in _api.GetUnitTypeAbilities(UnitIds.ArcaneScholar))
        {
            if (string.IsNullOrEmpty(abilityId)) continue;
            if (IsWarlockAbility(abilityId)) continue;
            _api.SetAbilityState(state.Hero, abilityId, true, true);
        }
    }

    private static bool IsWarlockAbility(string abilityId)
    {
        if (string.Equals(abilityId, EmberShoveAbilityId, StringComparison.OrdinalIgnoreCase)) return true;

        foreach (string[] group in SlotAbilityIds)
            foreach (string candidate in group)
                if (string.Equals(candidate, abilityId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static float ManaCostFor(int slot, int level) => slot switch
    {
        SlotQ => 14f + level * 2f,
        SlotW => 18f + level * 3f,
        SlotE => 16f + level * 3f,
        _ => 32f + level * 4f
    };

    private void ReconcileShop()
    {
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated) continue;
            ReconcileAbilities(state);
            ReconcilePassive(state);
            ReconcileItems(state);
        }
    }

    private void ReconcileAbilities(WarlockPlayerState state)
    {
        bool loadoutChanged = false;

        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int option = 0; option < SlotOptionCount; option++)
            {
                string upgradeId = UpgradeIdForAbility(slot, option);
                int engineLevel = _api.GetPlayerTechLevel(state.Slot, upgradeId);

                if (engineLevel > MaxAbilityLevel)
                {
                    engineLevel = MaxAbilityLevel;
                    _api.SetPlayerTechLevel(state.Slot, upgradeId, MaxAbilityLevel);
                }

                int key = AbilityKey(slot, option);
                int heldLevel = state.AbilityLevel[key];

                if (heldLevel > 0)
                {
                    if (engineLevel == 0)
                    {
                        _api.SetPlayerTechLevel(state.Slot, upgradeId, heldLevel);
                        continue;
                    }

                    if (engineLevel <= heldLevel) continue;

                    if (_phase != WarlockPhase.Forge)
                    {
                        int refund = (engineLevel - heldLevel) * AbilityCosts[slot];
                        _api.SetPlayerTechLevel(state.Slot, upgradeId, heldLevel);
                        AddGold(state, refund);
                        _api.SendMessageToPlayer(state.Slot, $"The forge is closed. Refunded {refund} gold.");
                        continue;
                    }

                    state.AbilityLevel[key] = engineLevel;
                    state.AbilitySpent[key] += AbilityCosts[slot] * (engineLevel - heldLevel);
                    loadoutChanged = true;
                    _api.SendMessageToPlayer(
                        state.Slot,
                        $"{AbilityLabel(state.Slot, slot, option)} is now level {engineLevel}.");
                    continue;
                }

                if (engineLevel <= 0) continue;

                if (_phase != WarlockPhase.Forge)
                {
                    int refund = engineLevel * AbilityCosts[slot];
                    _api.SetPlayerTechLevel(state.Slot, upgradeId, 0);
                    AddGold(state, refund);
                    _api.SendMessageToPlayer(state.Slot, $"The forge is closed. Refunded {refund} gold.");
                    continue;
                }

                if (FamilyHasOtherOption(state, slot, option))
                {
                    int refund = engineLevel * AbilityCosts[slot];
                    _api.SetPlayerTechLevel(state.Slot, upgradeId, 0);
                    AddGold(state, refund);
                    int ownedOption = state.AbilityLast[slot] >= 0 ? state.AbilityLast[slot] : LastOwnedOption(state, slot);
                    _api.SendMessageToPlayer(
                        state.Slot,
                        $"{AbilityKeyLabel(slot)} already holds {AbilityLabel(state.Slot, slot, ownedOption)}. Refunded {refund} gold - sell it with -sell {SlotKey(slot)} to buy another option.");
                    continue;
                }

                state.AbilityLevel[key] = engineLevel;
                state.AbilitySpent[key] = AbilityCosts[slot] * engineLevel;
                state.AbilityLast[slot] = option;
                loadoutChanged = true;
                _api.SendMessageToPlayer(
                    state.Slot,
                    $"Bought {AbilityLabel(state.Slot, slot, option)} on {AbilityKeyLabel(slot)} - {AbilityCosts[slot]} gold. Press {AbilityKeyLabel(slot)} to cast it.");
            }
        }

        if (loadoutChanged) ApplyAbilityLoadout(state);
    }

    private void ReconcilePassive(WarlockPlayerState state)
    {
        for (int option = 0; option < PassiveNames.Length; option++)
        {
            string upgradeId = UpgradeIdForPassive(option);
            int heldLevel = state.PassiveOwned[option] ? 1 : 0;
            if (_api.GetPlayerTechLevel(state.Slot, upgradeId) == heldLevel) continue;

            _api.SetPlayerTechLevel(state.Slot, upgradeId, heldLevel);
        }
    }

    private void GrantRoundPassive(WarlockPlayerState state, int round)
    {
        if (state.PassiveGrantedRound >= round) return;
        state.PassiveGrantedRound = round;
        state.RoundPassive = -1;

        int available = 0;
        for (int option = 0; option < PassiveNames.Length; option++)
            if (!state.PassiveOwned[option]) available++;

        if (available <= 0) return;

        int pick = _api.RandomInt(0, available - 1);
        int chosen = -1;
        for (int option = 0; option < PassiveNames.Length; option++)
        {
            if (state.PassiveOwned[option]) continue;
            if (pick > 0)
            {
                pick--;
                continue;
            }

            chosen = option;
            break;
        }

        if (chosen < 0) return;

        state.PassiveOwned[chosen] = true;
        state.RoundPassive = chosen;
        PlayPassiveVfx(state, chosen);
        _api.SetPlayerTechLevel(state.Slot, UpgradeIdForPassive(chosen), 1);
        ApplyHeroStats(state.Slot, true);
        Schedule(PassiveGrantNoticeDelay, () => AnnounceRoundPassive(state.Slot, chosen), state.Slot, WarlockPhase.Forge);
    }

    private void AnnounceRoundPassive(int slot, int option)
    {
        if (!_playerStates.TryGetValue(slot, out WarlockPlayerState? state)) return;
        if (state.RoundPassive != option) return;

        _api.SendMessageToPlayer(
            slot,
            $"{_api.Translate(PassiveGrantHeader, slot)} {_api.Translate(PassiveNames[option], slot)} - {_api.Translate(PassiveEffects[option], slot)}");
    }

    private void SendCombatStartMessage(WarlockPlayerState state)
    {
        string line = _api.Translate(CombatStartLine, state.Slot);
        if (state.RoundPassive >= 0)
            line = $"{line} {_api.Translate(PassiveCombatHeader, state.Slot)} {_api.Translate(PassiveNames[state.RoundPassive], state.Slot)}";

        line = $"{line} {_api.Translate(KitHeader, state.Slot)} {DescribeKit(state)}";
        _api.SendMessageToPlayer(state.Slot, line);
    }

    private string DescribeKit(WarlockPlayerState state)
    {
        string kit = string.Empty;
        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int option = 0; option < SlotOptionCount; option++)
            {
                int level = state.AbilityLevel[AbilityKey(slot, option)];
                if (level <= 0) continue;

                kit += $"{AbilityKeyLabel(slot)}{option + 1} {AbilityLabel(state.Slot, slot, option)} {level}/{MaxAbilityLevel} [{AbilityKeyLabel(slot)}], ";
            }
        }

        if (kit.Length == 0) return _api.Translate(KitEmpty, state.Slot);

        return kit[..^2];
    }

    private void ReconcileItems(WarlockPlayerState state)
    {
        for (int index = 0; index < ItemIdsInOrder.Length; index++)
        {
            int engineLevel = _api.GetPlayerTechLevel(state.Slot, UpgradeIdForItem(index));

            if (state.Items[index])
            {
                if (engineLevel == 0)
                    _api.SetPlayerTechLevel(state.Slot, UpgradeIdForItem(index), 1);
                continue;
            }

            if (engineLevel <= 0) continue;

            if (_phase != WarlockPhase.Forge)
            {
                _api.SetPlayerTechLevel(state.Slot, UpgradeIdForItem(index), 0);
                AddGold(state, ItemCosts[index]);
                _api.SendMessageToPlayer(state.Slot, $"The forge is closed. Refunded {ItemCosts[index]} gold.");
                continue;
            }

            state.Items[index] = true;
            state.ItemSpent[index] = ItemCosts[index];
            if (state.Hero.IsValid && !state.Hero.IsDead)
                state.Hero.AddItem(ItemIdsInOrder[index], 1);

            ApplyHeroStats(state.Slot, true);
            _api.SendMessageToPlayer(state.Slot, $"Equipped {ItemNames[index]}.");
        }
    }

    private void HandleBuyCommand(WarlockPlayerState state, string argument)
    {
        if (_phase != WarlockPhase.Forge)
        {
            _api.SendMessageToPlayer(state.Slot, "You can only buy during the forge phase.");
            return;
        }

        if (argument.Length != 2)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -buy q1, -buy w3, -buy e2, -buy r4.");
            return;
        }

        char category = char.ToLowerInvariant(argument[0]);
        if (!char.IsDigit(argument[1]))
        {
            _api.SendMessageToPlayer(state.Slot, "Pick an option from 1 to 5.");
            return;
        }

        int option = argument[1] - '1';
        int slot = category switch
        {
            'q' => SlotQ,
            'w' => SlotW,
            'e' => SlotE,
            'r' => SlotR,
            _ => -1
        };

        if (slot < 0 || option < 0 || option >= SlotOptionCount)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -buy q1..q5, w1..w5, e1..e5, r1..r5.");
            return;
        }

        TryBuyAbility(state, slot, option);
    }

    private bool TryBuyAbility(WarlockPlayerState state, int slot, int option)
    {
        if (slot < 0 || slot > SlotR || option < 0 || option >= SlotOptionCount) return false;

        if (state.HasAbility(slot, option))
        {
            UpgradeAbility(state, slot, option);
            return true;
        }

        if (FamilyHasOtherOption(state, slot, option))
        {
            int ownedOption = state.AbilityLast[slot] >= 0 ? state.AbilityLast[slot] : LastOwnedOption(state, slot);
            _api.SendMessageToPlayer(
                state.Slot,
                $"{AbilityKeyLabel(slot)} already holds {AbilityLabel(state.Slot, slot, ownedOption)}. Sell it with -sell {SlotKey(slot)} to buy another option.");
            return false;
        }

        int cost = AbilityCosts[slot];
        if (GoldOf(state) < cost)
        {
            int missing = (int)(cost - GoldOf(state));
            _api.SendMessageToPlayer(
                state.Slot,
                $"Not enough gold: {AbilityLabel(state.Slot, slot, option)} costs {cost}, {missing} short.");
            return false;
        }

        AddGold(state, -cost);
        _api.SetPlayerTechLevel(state.Slot, UpgradeIdForAbility(slot, option), 1);

        state.AbilityLevel[AbilityKey(slot, option)] = 1;
        state.AbilitySpent[AbilityKey(slot, option)] = cost;
        state.AbilityLast[slot] = option;
        ApplyAbilityLoadout(state);
        _api.SendMessageToPlayer(
            state.Slot,
            $"Bought {AbilityLabel(state.Slot, slot, option)} on {AbilityKeyLabel(slot)} - {cost} gold, level 1 of {MaxAbilityLevel}. Press {AbilityKeyLabel(slot)} to cast it; -up {SlotKey(slot)}{option + 1} levels it up for {cost} more.");
        return true;
    }

    private void HandleUpgradeCommand(WarlockPlayerState state, string argument)
    {
        if (_phase != WarlockPhase.Forge)
        {
            _api.SendMessageToPlayer(state.Slot, "You can only upgrade during the forge phase.");
            return;
        }

        int slot = argument.Length > 0 ? char.ToLowerInvariant(argument[0]) switch
        {
            'q' => SlotQ,
            'w' => SlotW,
            'e' => SlotE,
            'r' => SlotR,
            _ => -1
        } : -1;

        int option = argument.Length > 1 && char.IsDigit(argument[1]) ? argument[1] - '1' : -1;

        if (slot < 0 || option >= SlotOptionCount)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -up q, -up w2, -up e3, -up r4.");
            return;
        }

        UpgradeAbility(state, slot, option);
    }

    private void UpgradeAbility(WarlockPlayerState state, int slot, int option = -1)
    {
        if (slot < 0 || slot > SlotR) return;

        if (option < 0) option = state.AbilityLast[slot];

        if (option < 0 || !state.HasAbility(slot, option))
        {
            _api.SendMessageToPlayer(
                state.Slot,
                $"Nothing bought in {SlotKey(slot)} to upgrade. Buy one first with -buy {SlotKey(slot)}1..{SlotKey(slot)}{SlotOptionCount} - {(slot >= 0 ? $"{AbilityCosts[slot]} gold" : "gold")}.");
            return;
        }

        int key = AbilityKey(slot, option);
        int level = state.AbilityLevel[key];
        if (level >= MaxAbilityLevel)
        {
            _api.SendMessageToPlayer(state.Slot, $"{AbilityLabel(state.Slot, slot, option)} is already level {MaxAbilityLevel} of {MaxAbilityLevel}.");
            return;
        }

        int cost = AbilityCosts[slot];
        if (GoldOf(state) < cost)
        {
            _api.SendMessageToPlayer(state.Slot, $"Not enough gold: the upgrade costs {cost}.");
            return;
        }

        AddGold(state, -cost);
        _api.SetPlayerTechLevel(state.Slot, UpgradeIdForAbility(slot, option), level + 1);

        state.AbilityLevel[key] = level + 1;
        state.AbilitySpent[key] += cost;
        ApplyAbilityLoadout(state);
        _api.SendMessageToPlayer(
            state.Slot,
            $"{AbilityLabel(state.Slot, slot, option)} is now level {level + 1} of {MaxAbilityLevel} - {cost} gold.");
    }

    private void HandleItemCommand(WarlockPlayerState state, string argument)
    {
        if (_phase != WarlockPhase.Forge)
        {
            _api.SendMessageToPlayer(state.Slot, "You can only buy items during the forge phase.");
            return;
        }

        if (!int.TryParse(argument, out int number))
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -item 1..8.");
            return;
        }

        BuyItem(state, number - 1);
    }

    private void BuyItem(WarlockPlayerState state, int index)
    {
        if (index < 0 || index >= ItemIdsInOrder.Length)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -item 1..8.");
            return;
        }

        if (state.Items[index])
        {
            _api.SendMessageToPlayer(state.Slot, $"{ItemNames[index]} is already equipped.");
            return;
        }

        int cost = ItemCosts[index];
        if (GoldOf(state) < cost)
        {
            _api.SendMessageToPlayer(state.Slot, $"Not enough gold: {ItemNames[index]} costs {cost}.");
            return;
        }

        AddGold(state, -cost);
        _api.SetPlayerTechLevel(state.Slot, UpgradeIdForItem(index), 1);

        state.Items[index] = true;
        state.ItemSpent[index] = cost;
        if (state.Hero.IsValid && !state.Hero.IsDead)
            state.Hero.AddItem(ItemIdsInOrder[index], 1);

        ApplyHeroStats(state.Slot, true);
        _api.SendMessageToPlayer(state.Slot, $"Equipped {ItemNames[index]}.");
    }

    private void HandleSellCommand(WarlockPlayerState state, string argument)
    {
        if (_phase != WarlockPhase.Forge)
        {
            _api.SendMessageToPlayer(state.Slot, "You can only sell during the forge phase.");
            return;
        }

        if (argument.Length == 0)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -sell q, -sell w, -sell e, -sell r.");
            return;
        }

        char category = char.ToLowerInvariant(argument[0]);
        int option = argument.Length > 1 && char.IsDigit(argument[1]) ? argument[1] - '1' : -1;

        int slot = category switch
        {
            'q' => SlotQ,
            'w' => SlotW,
            'e' => SlotE,
            'r' => SlotR,
            _ => -1
        };

        if (slot < 0 || option >= SlotOptionCount)
        {
            _api.SendMessageToPlayer(state.Slot, "Usage: -sell q, -sell w, -sell e, -sell r.");
            return;
        }

        ReleaseSlot(state, slot, option);
    }

    private void ReleaseSlot(WarlockPlayerState state, int slot, int option)
    {
        if (option < 0) option = state.AbilityLast[slot];

        if (option < 0 || !state.HasAbility(slot, option))
        {
            _api.SendMessageToPlayer(state.Slot, $"Nothing bought in {SlotKey(slot)} to sell.");
            return;
        }

        int key = AbilityKey(slot, option);
        _api.SetPlayerTechLevel(state.Slot, UpgradeIdForAbility(slot, option), 0);

        int refund = state.AbilitySpent[key] / 2;
        AddGold(state, refund);
        state.AbilityLevel[key] = 0;
        state.AbilitySpent[key] = 0;
        if (state.AbilityLast[slot] == option) state.AbilityLast[slot] = LastOwnedOption(state, slot);
        ApplyAbilityLoadout(state);
        _api.SendMessageToPlayer(state.Slot, $"Sold {AbilityLabel(state.Slot, slot, option)} for {refund} gold.");
    }

    private static int LastOwnedOption(WarlockPlayerState state, int slot)
    {
        for (int option = SlotOptionCount - 1; option >= 0; option--)
            if (state.HasAbility(slot, option)) return option;
        return -1;
    }

    private static bool FamilyHasOtherOption(WarlockPlayerState state, int slot, int option)
    {
        for (int other = 0; other < SlotOptionCount; other++)
        {
            if (other == option) continue;
            if (state.HasAbility(slot, other)) return true;
        }

        return false;
    }

    private void ResetAbilityCooldowns(WarlockPlayerState state)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        _api.SetAbilityCooldown(state.Hero, EmberShoveAbilityId, 0f);
        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int option = 0; option < SlotOptionCount; option++)
                _api.SetAbilityCooldown(state.Hero, SlotAbilityIds[slot][option], 0f);
        }
    }
}
