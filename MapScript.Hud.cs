namespace Realm.Maps;

using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.Ecs;

public partial class MapScript
{
    private const string InstructionsText =
        "Five rounds. Three crowns win the arena.\n" +
        "Each round is fought on one of three arenas, picked at random. Health, mana and every cooldown start fresh at the start of every forge and every round.\n" +
        "The forge opens for 45 seconds each round on the shared shop island. Five buildings stand around it: Q, W, E and R sell abilities and the crystal ITEMS building sells items. Select one to read every card it sells - effect and price - and buy there; chat also takes -buy q1, -item 4, -up q, -sell q, then -ready. Everything you buy stays equipped. You hold one ability per family (Q, W, E, R) and one option per family; sell it before buying another.\n" +
        "Keys follow the grid: Q W E R for the four ability families, A is Ember Shove, S is Move. You cannot attack with your hands: fight with abilities and Ember Shove.\n" +
        "During the forge everyone shares the shop island and can practice fighting without dying: a fallen or pushed-off warlock returns to the island at full health.\n" +
        "One passive is handed to you at random at the start of every round, free, and it stays with you for the rest of the match. No passive is ever given twice.\n" +
        "[b]P1 Ashen Vitality[/b] +25% maximum health.\n" +
        "[b]P2 Cinder Aura[/b] Burns nearby enemies for 6 damage every second.\n" +
        "[b]P3 Molten Skin[/b] +2 armor and +18% knockback resistance.\n" +
        "[b]P4 Sparkstride[/b] +1 movement speed and +0.6 mana regeneration.\n" +
        "[b]P5 Last Ember[/b] +10% ability power and one revival a round.\n" +
        "Your passives are listed in the Build column of the scoreboard.\n" +
        "Every knockback feeds your heat, and heat makes the next shove longer. Lava ends the round, and the ring starts collapsing after 18 seconds.";

    private void ConfigureHud()
    {
        _api.SetLeaderboardBoard(ScoresBoardId, "Warlock", true);
        _api.ShowSummaryTable("Warlock - Arena Record", true);
        _api.SetSummaryTableHeaders(new[] { "Player", "Crowns", "Kills", "Damage", "Build" });
        _api.SetUnitBarVisibility(true, true, true);

        _bannerHandles.Clear();
        foreach (ArenaInfo arena in _arenas)
        {
            int handle = _api.CreateStaticText(
                string.Empty, arena.Center + new Vector3(0f, ArenaBannerHeight, 0f), White, 96);
            _api.SetStaticTextVisible(handle, false);
            _bannerHandles.Add(handle);
        }

        _shopBannerHandle = _api.CreateStaticText(
            string.Empty, _shopCenter + new Vector3(0f, ShopBannerHeight, 0f), White, 96);
        _api.SetStaticTextVisible(_shopBannerHandle, false);

        _api.AddInstructionsSection("Warlock", InstructionsText);
    }

    private void RefreshHud(bool force)
    {
        _hudClock += force ? 10f : 0f;
        if (!force && _hudClock < 1f) return;
        _hudClock = 0f;

        UpdateBanner();
        UpdateLeaderboard();
        UpdateSummaryTable();
    }

    private void UpdateBanner()
    {
        int activeHandle = _phase switch
        {
            WarlockPhase.Forge => _shopBannerHandle,
            WarlockPhase.Combat => _arenaIndex >= 0 && _arenaIndex < _bannerHandles.Count ? _bannerHandles[_arenaIndex] : -1,
            WarlockPhase.Resolution => _arenaIndex >= 0 && _arenaIndex < _bannerHandles.Count ? _bannerHandles[_arenaIndex] : -1,
            _ => -1
        };

        string text = _phase switch
        {
            WarlockPhase.Forge => $"FORGE {_round}/{RoundsToPlay} - {MathF.Max(0f, _forgeClock):0}",
            WarlockPhase.Combat => _suddenDeath
                ? $"SUDDEN DEATH - {MathF.Max(0f, CombatSeconds - _combatClock):0}"
                : $"ROUND {_round} - {MathF.Max(0f, CombatSeconds - _combatClock):0}",
            WarlockPhase.Resolution => $"ROUND {_round} OVER - {MathF.Max(0f, _resolutionClock):0}",
            _ => "WARLOCK"
        };

        foreach (int handle in _bannerHandles)
        {
            if (handle <= 0) continue;
            _api.SetStaticTextVisible(handle, handle == activeHandle);
        }

        if (_shopBannerHandle > 0)
            _api.SetStaticTextVisible(_shopBannerHandle, _shopBannerHandle == activeHandle);

        if (activeHandle > 0)
            _api.SetStaticText(activeHandle, text);
    }

    private void UpdateLeaderboard()
    {
        _api.ClearLeaderboardBoard(ScoresBoardId);

        List<WarlockPlayerState> states = new(_playerStates.Values);
        states.Sort((left, right) =>
        {
            int crownCompare = right.Crowns.CompareTo(left.Crowns);
            return crownCompare != 0 ? crownCompare : right.DamageDealt.CompareTo(left.DamageDealt);
        });

        foreach (WarlockPlayerState state in states)
        {
            string name = _api.GetPlayerName(state.Slot);
            _api.SetLeaderboardBoardGroup(ScoresBoardId, state.Slot, name);
            _api.AddLeaderboardBoardRow(ScoresBoardId, state.Slot, name, "Crowns", state.Crowns.ToString());
            _api.AddLeaderboardBoardRow(ScoresBoardId, state.Slot, name, "Heat", $"{state.Heat:0}");
            _api.AddLeaderboardBoardRow(ScoresBoardId, state.Slot, name, "Gold", ((int)GoldOf(state)).ToString());
            _api.AddLeaderboardBoardRow(ScoresBoardId, state.Slot, name, "Build", DescribeBuild(state));
        }
    }

    private static string DescribeBuild(WarlockPlayerState state)
    {
        string build = string.Empty;
        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            bool any = false;
            for (int option = 0; option < SlotOptionCount; option++)
            {
                if (!state.HasAbility(slot, option)) continue;
                build += $"{char.ToUpperInvariant(SlotKey(slot))}{option + 1}/{state.AbilityLevel[slot * SlotOptionCount + option]} ";
                any = true;
            }

            if (!any) build += $"{char.ToUpperInvariant(SlotKey(slot))}- ";
        }

        bool anyPassive = false;
        for (int option = 0; option < PassiveNames.Length; option++)
        {
            if (!state.HasPassive(option)) continue;
            build += $"P{option + 1} ";
            anyPassive = true;
        }

        if (!anyPassive) build += "P-";

        return build.Trim();
    }

    private void UpdateSummaryTable()
    {
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            _api.SetSummaryTableRow(
                _api.FormatColoredPlayerName(state.Slot),
                new[]
                {
                    state.Crowns.ToString(),
                    state.Kills.ToString(),
                    $"{state.DamageDealt:0}",
                    DescribeBuild(state)
                });
        }
    }
}
