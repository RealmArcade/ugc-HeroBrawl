namespace Realm.Maps;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public enum WarlockPhase
{
    Forge,
    Combat,
    Resolution,
    Finished
}

public sealed class WallState
{
    public Vector3 Center;
    public float HalfLength;
    public float HalfWidth;
    public float FootprintHalfLength;
    public float FootprintHalfWidth;
    public float YawDegrees;
    public float ExpiresAt;
    public int Slot;
    public int VfxHandle;
    public int ObstacleHandle;
}

public sealed class PendingEffect
{
    public float At;
    public int Slot = -1;
    public WarlockPhase Phase = WarlockPhase.Combat;
    public Action Action = static () => { };
}

public sealed class WarlockPlayerState
{
    public int Slot;
    public UnitId Hero = UnitId.Invalid;
    public Vector3 Forge;
    public int Crowns;
    public bool Ready;
    public bool Eliminated;
    public float Heat;
    public int HeatBadgeShown = int.MinValue;
    public float AppliedMaxHealth;
    public float DamageDealt;
    public int Kills;
    public Vector3 LastSafe;
    public float NextCollapseFeedbackAt;
    public float NextRingWarningAt;
    public bool OutsideRing;
    public const int AbilityFamilyCount = 4;
    public const int AbilityOptionCount = 5;
    public const int PassiveCount = 5;
    public readonly int[] AbilityLevel = new int[AbilityFamilyCount * AbilityOptionCount];
    public readonly int[] AbilitySpent = new int[AbilityFamilyCount * AbilityOptionCount];
    public readonly int[] AbilityLast = { -1, -1, -1, -1 };
    public readonly bool[] PassiveOwned = new bool[PassiveCount];
    public int PassiveGrantedRound;
    public int RoundPassive = -1;
    public readonly bool[] Items = new bool[8];
    public readonly int[] ItemSpent = new int[8];
    public float AnchorUntil;
    public Vector3 AnchorPosition;
    public bool AnchorActive;
    public bool PhoenixUsed;
    public bool LastEmberUsed;
    public float LastEmberDrain;
    public float NextArmorFlash;
    public float VeilUntil;
    public float ColossusUntil;
    public float ShieldUntil;
    public float ShieldAmount;
    public float ShieldReflect;
    public float StunUntil;
    public float BeaconUntil;
    public Vector3 Beacon;
    public bool BeaconActive;
    public int AnchorMark;
    public int BeaconMark;
    public bool VeilAura;
    public bool PlateAura;
    public float SlowUntil;
    public float SlowPercent;
    public float RootUntil;
    public float LastDamagedAt = -999f;
    public float LastRecallCastAt = -999f;
    public Vector3 LastRecallCastPosition;
    public bool HasAbility(int slot, int option) => AbilityLevel[slot * AbilityOptionCount + option] > 0;

    public bool HasPassive(int option) => PassiveOwned[option];

    public int ItemCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Items.Length; i++)
                if (Items[i]) count++;
            return count;
        }
    }
}

public partial class MapScript : IWasmModule
{
    private const int FirstPlayerSlot = 1;
    private const int LastPlayerSlot = 12;
    private const int RoundsToPlay = 5;
    private const int CrownsToWin = 3;
    private const float ForgeSecondsFirst = 45f;
    private const float ForgeSeconds = 45f;
    private const float CombatSeconds = 90f;
    private const float ResolutionSeconds = 4f;
    private const float SuddenDeathStart = 70f;
    private const float SuddenDeathInterval = 8f;
    private const float VentInterval = 14f;
    private const float VentTelegraphSeconds = 0.65f;
    private const float VentImpactRadius = 6f;
    private const float StartingGold = 380f;
    private const float RoundGold = 220f;
    private const float KillGold = 60f;
    private const float CrownGold = 40f;
    private const float HeatDecayPerSecond = 6f;
    private const int MaxWallsPerPlayer = 3;
    private const int MaxWallsGlobal = 12;
    private const float ForgeCameraRadius = 30f;
    private const float ForgeWarningThirty = 30f;
    private const float ForgeWarningFifteen = 15f;
    private const float ForgeWarningFive = 5f;
    private const float CollapseStartSeconds = 18f;
    private const float CollapseEndSeconds = 70f;
    private const float CollapseWarningSeconds = 3f;
    private const float CollapseDamageFractionBase = 0.012f;
    private const float CollapseDamageFractionGrowth = 0.030f;
    private const float CollapseFeedbackSeconds = 1f;
    private const float CollapseWarningRepeatSeconds = 3f;
    private const float CollapseRingWidthMin = 0.35f;
    private const float CollapseRingWidthMax = 0.9f;
    private const int CollapseRayCount = 16;
    private const float CollapseSampleStep = 0.5f;
    private const float CollapseMaximumRadius = 60f;
    private const float CollapseSafeMargin = 3f;
    private const float CollapseTickSeconds = 0.5f;
    private const float CollapseVisualSeconds = 1f;
    private const string ScoresBoardId = "warlock_scores";

    private static readonly Vector3 White = Vector3.One;
    private static readonly Vector3 FeedbackColor = new(1f, 0.92f, 0.78f);
    private static readonly Vector3 CollapseColor = new(1f, 0.45f, 0.1f);
    private static readonly Vector3 CollapseHotColor = new(1f, 0.12f, 0.05f);
    private static readonly Vector3 HeatBadgeLow = new(1f, 0.85f, 0.2f);
    private static readonly Vector3 HeatBadgeHigh = new(1f, 0.18f, 0.08f);

    private IGameAPI _api = null!;
    private WarlockPhase _phase = WarlockPhase.Forge;
    private int _round;
    private float _matchSeconds;
    private float _forgeClock;
    private float _combatClock;
    private float _resolutionClock;
    private float _nextVentAt;
    private Vector3 _pendingVent;
    private float _pendingVentAt;
    private bool _ventPending;
    private float _nextSuddenDeathAt;
    private bool _suddenDeath;
    private bool _finished;
    private readonly List<int> _bannerHandles = new();
    private int _shopBannerHandle = -1;
    private float _hudClock;
    private float _statsClock;
    private float _botClock;
    private float _collapseStartRadius = 24f;
    private float _collapseRadius = 24f;
    private bool _collapseAnnounced;
    private bool _collapseWarned;
    private float _nextCollapseTickAt;
    private float _nextCollapseVisualAt;
    private int _forgeWarningMask;

    private readonly Dictionary<int, WarlockPlayerState> _playerStates = new();
    private readonly Dictionary<int, int> _heroSlots = new();
    private readonly List<WallState> _walls = new();
    private float _nextWallFootprintAt;
    private readonly List<JoltedBody> _joltedBodies = new();
    private readonly List<int> _joltedThisSweep = new();
    private readonly List<PendingEffect> _pending = new();

    private WarlockPlayerState? StateOf(int slot) =>
        _playerStates.TryGetValue(slot, out WarlockPlayerState? state) ? state : null;

    private WarlockPlayerState? StateOfUnit(int unitId) =>
        _heroSlots.TryGetValue(unitId, out int slot) ? StateOf(slot) : null;

    public void Initialize(IGameAPI gameApi)
    {
        _api = gameApi;
        _api.DisableShroud();

        InitializeTerrain();
        RegisterAbilities();
        InitializePlayers();
        ConfigureHud();

        _api.OnUnitDied += HandleUnitDied;
        _api.OnUnitDamaged += HandleUnitDamaged;
        _api.OnSpellCast += HandleSpellCast;
        _api.OnPlayerChatMessage += HandleChatMessage;
        _api.OnPlayerLeft += HandlePlayerLeft;

        StartForge(1);

        _api.BroadcastMessage("Warlock: five rounds, three crowns. Each round is fought on one of three arenas at random. Everyone shares the shop island during the forge; buy your kit from its five buildings, practice fighting without dying, then knock your rivals into the lava. Keys: Q W E R for abilities, A for Ember Shove, S for Move. A random passive is handed to every warlock each round.");
    }

    public void Update(IGameAPI api, float delta)
    {
        _api = api;
        _matchSeconds += delta;
        ProcessPending();
        ProcessWalls();
        TickWallFootprints();
        TickBodyPushes(delta);
        ProcessUnfreeze();
        TickPendingCasts();

        if (_phase == WarlockPhase.Forge)
        {
            _forgeClock -= delta;
            CheckForgeWarnings();
            TickBots(delta);
            if (_forgeClock <= 0f || AllReady())
            {
                ReconcileShop();
                StartCombat();
            }
        }
        else if (_phase == WarlockPhase.Combat)
        {
            _combatClock += delta;
            TickCombat(delta);
        }
        else if (_phase == WarlockPhase.Resolution)
        {
            _resolutionClock -= delta;
            if (_resolutionClock <= 0f)
                AdvanceRound();
        }

        TickState(delta);
    }

    private bool AllReady()
    {
        bool any = false;
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated) continue;
            any = true;
            if (!state.Ready) return false;
        }
        return any;
    }

    private void InitializePlayers()
    {
        foreach (int slot in _api.GetActivePlayerIndices())
        {
            if (slot < FirstPlayerSlot || slot > LastPlayerSlot) continue;

            WarlockPlayerState state = new()
            {
                Slot = slot,
                Forge = _forgeCenters[slot]
            };
            _playerStates[slot] = state;
            _api.SetPlayerGold(slot, 0f);
            _api.SetPlayerWood(slot, 0f);
            _api.SetPlayerStone(slot, 0f);
            _api.SetPlayerMaxPopulation(slot, 1);
            _api.SetPlayerTeam(slot, slot);
            SpawnHero(state);
        }
    }

    private void SpawnHero(WarlockPlayerState state)
    {
        if (!SpawnHeroAt(state, state.Forge).IsValid)
            Fail($"Warlock: could not spawn the hero for slot {state.Slot} at its forge.");
    }

    private UnitId SpawnHeroAt(WarlockPlayerState state, Vector3 position)
    {
        UnitId hero = _api.GetPlayer(state.Slot).SpawnUnit(UnitIds.ArcaneScholar, position, false, true);
        if (!hero.IsValid) return UnitId.Invalid;

        state.Hero = hero;
        state.AppliedMaxHealth = 0f;
        state.HeatBadgeShown = int.MinValue;
        state.LastSafe = position;
        _heroSlots[hero.UniqueId] = state.Slot;

        _api.SetUnitName(hero, $"{_api.GetPlayerName(state.Slot)} the Warlock");
        _api.SetUnitInvulnerable(hero, false);
        _api.EnableUnitAutoCombat(hero, false);
        _api.SetUnitBarVisibility(true, true, true);
        _api.SetUnitFacing(hero, _arenaCenter);
        ApplyAbilityLoadout(state);
        for (int index = 0; index < ItemIdsInOrder.Length; index++)
            if (state.Items[index]) hero.AddItem(ItemIdsInOrder[index], 1);
        ApplyHeroStats(state.Slot, true);
        _api.SetUnitHealth(hero, hero.MaxHealth);
        _api.SetUnitMana(hero, hero.MaxMana);
        ResetAbilityCooldowns(state);
        return hero;
    }

    private void RespawnHero(WarlockPlayerState state)
    {
        state.VeilAura = false;
        state.PlateAura = false;

        if (state.Hero.IsValid && !state.Hero.IsDead)
        {
            _api.AttachPersistentAura(state.Hero, "none");
            _api.TeleportUnit(state.Hero, state.Forge);
            _api.SetUnitHealth(state.Hero, state.Hero.MaxHealth);
            _api.SetUnitMana(state.Hero, state.Hero.MaxMana);
            return;
        }

        SpawnHero(state);
    }

    private void StartForge(int round)
    {
        _round = round;
        _phase = WarlockPhase.Forge;
        RestoreAllWalls();
        ClearPending();
        _pendingCasts.Clear();
        _bodyPushes.Clear();
        _heroesToUnfreeze.Clear();
        _ventPending = false;
        _forgeClock = round == 1 ? ForgeSecondsFirst : ForgeSeconds;
        _combatClock = 0f;
        _suddenDeath = false;
        _nextSuddenDeathAt = 0f;
        _forgeWarningMask = 0;
        _collapseRadius = _collapseStartRadius;
        _collapseAnnounced = false;
        _collapseWarned = false;
        _nextCollapseTickAt = 0f;
        _nextCollapseVisualAt = 0f;
        _api.StartCountdownTimer(_forgeClock, "BUY PHASE");

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            state.Ready = false;
            state.Eliminated = false;
            state.Heat = 0f;
            state.DamageDealt = 0f;
            state.NextCollapseFeedbackAt = 0f;
            state.NextRingWarningAt = 0f;
            state.OutsideRing = false;
            ClearAnchorMark(state);
            ClearBeaconMark(state);
            state.AnchorActive = false;
            state.BeaconActive = false;
            state.VeilUntil = 0f;
            state.ColossusUntil = 0f;
            state.ShieldUntil = 0f;
            state.VeilAura = false;
            state.PlateAura = false;
            state.ShieldAmount = 0f;
            state.ShieldReflect = 0f;
            state.StunUntil = 0f;
            state.SlowUntil = 0f;
            state.SlowPercent = 0f;
            state.RootUntil = 0f;
            state.LastDamagedAt = -999f;
            state.LastRecallCastAt = -999f;
            state.PhoenixUsed = false;
            state.LastEmberUsed = false;
            state.LastEmberDrain = 0f;
            GrantRoundPassive(state, round);
            AddGold(state, (int)(round == 1 ? StartingGold : RoundGold + state.Crowns * CrownGold));

            RespawnHero(state);
            state.LastSafe = state.Forge;
            _api.SetUnitInvulnerable(state.Hero, false);
            _api.SetUnitCommandsFrozen(state.Hero, false);
            ApplyHeroStats(state.Slot, true);
            _api.SetUnitHealth(state.Hero, state.Hero.MaxHealth);
            _api.SetUnitMana(state.Hero, state.Hero.MaxMana);
            ApplyAbilityLoadout(state);
            ResetAbilityCooldowns(state);

            _api.SetPlayerCameraBounds(
                state.Slot,
                state.Forge.X - ForgeCameraRadius,
                state.Forge.Z - ForgeCameraRadius,
                state.Forge.X + ForgeCameraRadius,
                state.Forge.Z + ForgeCameraRadius);
            _api.PanPlayerCameraTo(state.Slot, state.Forge, 0f);
            _api.SetPlayerHudElementVisible(state.Slot, HudElement.Leaderboard, true);
            _api.SendMessageToPlayer(state.Slot, $"Forge {round}/{RoundsToPlay}: everyone shares the shop island - five buildings stand around it: Q, W, E and R sell abilities and the crystal sells items. Select one to read what it sells and buy there; -buy q1, -item 4, -up q, -sell q and -ready also work. Keys: Q W E R cast abilities, A is Ember Shove, S is Move. Practice fighting here without dying. One passive is handed to you at random each round and stays with you. An ability costs {AbilityCosts[SlotQ]} gold in Q, {AbilityCosts[SlotW]} in W, {AbilityCosts[SlotE]} in E and {AbilityCosts[SlotR]} in R, and a level costs the same again. The forge closes in {_forgeClock:0} seconds.");
        }

        Broadcast($"Forge {round}/{RoundsToPlay}: buy your kit. The forge closes in {_forgeClock:0} seconds.");
        RefreshHud(true);
    }

    private void StartCombat()
    {
        if (_phase != WarlockPhase.Forge) return;

        _phase = WarlockPhase.Combat;
        PickRandomArena();
        RestoreAllWalls();
        ClearPending();
        _pendingCasts.Clear();
        _bodyPushes.Clear();
        _heroesToUnfreeze.Clear();
        _combatClock = 0f;
        _nextVentAt = _matchSeconds + 8f;
        _collapseRadius = _collapseStartRadius;
        _collapseAnnounced = false;
        _collapseWarned = false;
        _nextCollapseTickAt = 0f;
        _nextCollapseVisualAt = 0f;
        _api.StopCountdownTimer();
        _ventPending = false;
        _nextSuddenDeathAt = SuddenDeathStart;
        _suddenDeath = false;

        List<WarlockPlayerState> participants = _playerStates.Values
            .Where(state => !state.Eliminated)
            .OrderBy(state => state.Slot)
            .ToList();

        for (int index = 0; index < participants.Count; index++)
        {
            WarlockPlayerState state = participants[index];
            if (!state.Hero.IsValid || state.Hero.IsDead) RespawnHero(state);

            ClearAnchorMark(state);
            ClearBeaconMark(state);
            state.AnchorActive = false;
            state.BeaconActive = false;
            state.VeilUntil = 0f;
            state.ColossusUntil = 0f;
            state.ShieldUntil = 0f;
            state.VeilAura = false;
            state.PlateAura = false;
            state.ShieldAmount = 0f;
            state.ShieldReflect = 0f;
            state.StunUntil = 0f;
            state.SlowUntil = 0f;
            state.SlowPercent = 0f;
            state.RootUntil = 0f;
            state.LastDamagedAt = -999f;
            state.LastRecallCastAt = -999f;

            Vector3 position = FindArenaSpawn(index, participants.Count);
            _api.TeleportUnit(state.Hero, position);
            _api.SetUnitInvulnerable(state.Hero, false);
            _api.SetUnitCommandsFrozen(state.Hero, false);
            _api.SetUnitFacing(state.Hero, _arenaCenter);
            _api.SetPlayerCameraBounds(state.Slot, _arenaCoordinate);
            _api.PanPlayerCameraTo(state.Slot, _arenaCenter, 0f);
            state.LastSafe = position;
            ApplyHeroStats(state.Slot, true);
            _api.SetUnitHealth(state.Hero, state.Hero.MaxHealth);
            _api.SetUnitMana(state.Hero, state.Hero.MaxMana);
            ApplyAbilityLoadout(state);
            ResetAbilityCooldowns(state);
            SendCombatStartMessage(state);
        }

        Broadcast("The forge closes.");
        Broadcast($"Round {_round}: combat on arena {_arenaIndex + 1} of {_arenas.Count}. Sudden death at {SuddenDeathStart:0}s.");
        RefreshHud(true);
    }

    private void TickCombat(float delta)
    {
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated) continue;
            if (!state.Hero.IsValid || state.Hero.IsDead) continue;

            state.Heat = MathF.Max(0f, state.Heat - HeatDecayPerSecond * delta);

            if (IsOverLava(state.Hero.Position) || !InsideArena(state.Hero.Position))
            {
                HandleRingOut(state);
                continue;
            }
        }

        TickBotCombat(delta);

        if (_ventPending && _matchSeconds >= _pendingVentAt)
        {
            _ventPending = false;
            EruptVent(_pendingVent);
        }

        if (_matchSeconds >= _nextVentAt)
        {
            _nextVentAt = _matchSeconds + VentInterval;
            TelegraphVent();
        }

        if (!_suddenDeath && _combatClock >= SuddenDeathStart)
        {
            _suddenDeath = true;
            _nextSuddenDeathAt = _combatClock;
            Broadcast("Sudden death: the arena burns anyone still standing.");
        }

        if (_suddenDeath && _combatClock >= _nextSuddenDeathAt)
        {
            _nextSuddenDeathAt = _combatClock + SuddenDeathInterval;
            ApplySuddenDeath();
        }

        TickCollapse();

        List<WarlockPlayerState> alive = _playerStates.Values
            .Where(state => !state.Eliminated)
            .ToList();

        if (alive.Count <= 1 || _combatClock >= CombatSeconds)
            EndRound(alive);
    }

    private void CheckForgeWarnings()
    {
        if (_forgeWarningMask >= 3 || _forgeClock > ForgeWarningThirty) return;

        int threshold = _forgeClock <= ForgeWarningFive ? 3 : _forgeClock <= ForgeWarningFifteen ? 2 : 1;
        if (threshold <= _forgeWarningMask) return;
        _forgeWarningMask = threshold;

        string message = threshold switch
        {
            3 => "5 seconds left to buy.",
            2 => "15 seconds left to buy.",
            _ => "30 seconds left to buy."
        };

        Broadcast(message);

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead) continue;
            _api.CreateFloatingText(message, state.Hero.Position + new Vector3(0f, 2.6f, 0f), FeedbackColor, 2f);
        }
    }

    private void TickCollapse()
    {
        if (_combatClock < CollapseStartSeconds)
        {
            WarnCollapse();
            return;
        }

        float progress = Math.Clamp(
            (_combatClock - CollapseStartSeconds) / (CollapseEndSeconds - CollapseStartSeconds), 0f, 1f);
        _collapseRadius = _collapseStartRadius + (_arenaCollapseFinalRadius - _collapseStartRadius) * progress;

        if (!_collapseAnnounced)
        {
            _collapseAnnounced = true;
            Broadcast("The ring is closing. Outside it burns.");
            _api.SpawnExpandingGroundRing(_arenaCenter, _collapseStartRadius, 12f, 1.4f, CollapseColor);
        }

        if (_matchSeconds >= _nextCollapseVisualAt)
        {
            _nextCollapseVisualAt = _matchSeconds + CollapseVisualSeconds;
            DrawCollapseRing(progress);
        }

        if (_matchSeconds < _nextCollapseTickAt) return;
        _nextCollapseTickAt = _matchSeconds + CollapseTickSeconds;

        float fraction = CollapseDamageFractionBase + CollapseDamageFractionGrowth * progress;
        float damageScale = 1f + 0.1f * (_round - 1);
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead)
            {
                state.OutsideRing = false;
                continue;
            }

            Vector3 offset = state.Hero.Position - _arenaCenter;
            offset.Y = 0f;
            if (offset.Length() <= _collapseRadius)
            {
                state.OutsideRing = false;
                continue;
            }

            float damage = state.Hero.MaxHealth * fraction * damageScale;
            _api.DealTypedDamage(state.Hero, state.Hero, damage, "magic");
            _api.ShakePlayerCamera(state.Slot, 0.15f, 0.2f);

            if (!state.OutsideRing || _matchSeconds >= state.NextRingWarningAt)
            {
                state.OutsideRing = true;
                state.NextRingWarningAt = _matchSeconds + CollapseWarningRepeatSeconds;
                _api.PlayPlayerWarningSound(state.Slot);
            }

            if (_matchSeconds < state.NextCollapseFeedbackAt) continue;
            state.NextCollapseFeedbackAt = _matchSeconds + CollapseFeedbackSeconds;
            _api.CreateFloatingText($"-{damage:0}", state.Hero.Position, CollapseHotColor, 1f);
        }
    }

    private void WarnCollapse()
    {
        if (_collapseWarned) return;
        if (_combatClock < CollapseStartSeconds - CollapseWarningSeconds) return;

        _collapseWarned = true;
        Broadcast($"The ring closes in {CollapseWarningSeconds:0} seconds.");

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead) continue;
            _api.PlayPlayerWarningSound(state.Slot);
            _api.CreateFloatingText("Ring closes in 3s", state.Hero.Position, CollapseColor, 1.5f);
        }
    }

    private void DrawCollapseRing(float progress)
    {
        float width = CollapseRingWidthMin + (CollapseRingWidthMax - CollapseRingWidthMin) * progress;
        Vector3 color = Vector3.Lerp(CollapseColor, CollapseHotColor, progress);

        for (int index = 0; index < CollapseRayCount; index++)
        {
            float startAngle = MathF.Tau * index / CollapseRayCount;
            float endAngle = MathF.Tau * (index + 1) / CollapseRayCount;
            Vector2 start = new(
                _arenaCenter.X + MathF.Cos(startAngle) * _collapseRadius,
                _arenaCenter.Z + MathF.Sin(startAngle) * _collapseRadius);
            Vector2 end = new(
                _arenaCenter.X + MathF.Cos(endAngle) * _collapseRadius,
                _arenaCenter.Z + MathF.Sin(endAngle) * _collapseRadius);
            _api.DrawLineOnTerrain(start, end, color, 1.2f, width);
        }
    }

    private bool IsInsideCollapse(Vector3 position)
    {
        if (IsOverLava(position) || !InsideArena(position)) return false;

        Vector3 offset = position - _arenaCenter;
        offset.Y = 0f;
        return offset.Length() <= _collapseRadius - CollapseSafeMargin;
    }

    private float _lastSafeUpdate;

    private void EndRound(List<WarlockPlayerState> alive)
    {
        if (_phase != WarlockPhase.Combat) return;

        _phase = WarlockPhase.Resolution;
        _resolutionClock = ResolutionSeconds;
        RestoreAllWalls();
        ClearPending();
        ClearHeroAuras();

        WarlockPlayerState? winner = null;
        if (alive.Count == 1)
            winner = alive[0];
        else if (alive.Count > 1)
            winner = alive.OrderByDescending(state => state.DamageDealt).FirstOrDefault();

        if (winner != null)
        {
            winner.Crowns++;
            Broadcast($"Round {_round}: {_api.GetPlayerName(winner.Slot)} takes the crown ({winner.Crowns}/{CrownsToWin}).");
            _api.SetUnitOverheadBadge(winner.Hero, winner.Crowns, new Vector3(1f, 0.85f, 0.2f));
        }
        else
        {
            Broadcast($"Round {_round}: no one survives. No crown.");
        }

        if (winner != null && winner.Crowns >= CrownsToWin)
        {
            FinishMatch(winner);
            return;
        }

        if (_round >= RoundsToPlay)
        {
            WarlockPlayerState? champion = _playerStates.Values
                .OrderByDescending(state => state.Crowns)
                .ThenByDescending(state => state.DamageDealt)
                .FirstOrDefault();
            FinishMatch(champion);
        }

        RefreshHud(true);
    }

    private void AdvanceRound()
    {
        if (_finished) return;
        StartForge(_round + 1);
    }

    private void FinishMatch(WarlockPlayerState? winner)
    {
        _finished = true;
        _phase = WarlockPhase.Finished;
        _api.StopCountdownTimer();
        RestoreAllWalls();
        ClearPending();

        if (winner != null)
        {
            foreach (WarlockPlayerState state in _playerStates.Values)
            {
                if (state.Slot == winner.Slot)
                    _api.TriggerPlayerVictory(state.Slot);
                else
                    _api.TriggerPlayerDefeat(state.Slot, "Another warlock claimed the arena.");
            }

            Broadcast($"{_api.GetPlayerName(winner.Slot)} wins Warlock with {winner.Crowns} crown(s).");
        }

        RefreshHud(true);
    }

    private void HandleRingOut(WarlockPlayerState state)
    {
        if (state.AnchorActive && _matchSeconds <= state.AnchorUntil)
        {
            state.AnchorActive = false;
            ClearAnchorMark(state);
            Vector3 anchorLanding = StepOutOfWalls(state.AnchorPosition);
            _api.TeleportUnit(state.Hero, anchorLanding);
            _api.HealUnit(state.Hero, state.Hero.MaxHealth * 0.1f);
            _api.CreateFloatingText("Grave Anchor", anchorLanding + new Vector3(0f, 2.4f, 0f), HealColor, 1.2f);
            _api.SendMessageToPlayer(state.Slot, "Grave Anchor pulls you back from the lava.");
            return;
        }

        if (state.Items[ItemPhoenixEmber] && !state.PhoenixUsed)
        {
            state.PhoenixUsed = true;
            Vector3 phoenixLanding = StepOutOfWalls(state.LastSafe);
            _api.TeleportUnit(state.Hero, phoenixLanding);
            _api.SetUnitHealth(state.Hero, state.Hero.MaxHealth * 0.3f);
            _api.SetUnitInvulnerable(state.Hero, false);
            _api.CreateFloatingText("Phoenix Ember", phoenixLanding + new Vector3(0f, 2.4f, 0f), HealColor, 1.2f);
            _api.SendMessageToPlayer(state.Slot, "Phoenix Ember returns you to safe ground.");
            return;
        }

        Eliminate(state, "fell into the lava");
    }

    private void ApplySuddenDeath()
    {
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated) continue;
            if (!state.Hero.IsValid || state.Hero.IsDead) continue;

            state.Heat = MathF.Min(200f, state.Heat + 18f);
            _api.DealTypedDamage(state.Hero, state.Hero, state.Hero.MaxHealth * 0.08f, "magic");
            _api.CreateFloatingText("Sudden death", state.Hero.Position + new Vector3(0f, 2.6f, 0f), CollapseHotColor, 1.5f);
        }
    }

    private void TelegraphVent()
    {
        if (_ventPositions.Count == 0) return;

        _pendingVent = _ventPositions[_api.RandomInt(0, _ventPositions.Count - 1)];
        _pendingVentAt = _matchSeconds + VentTelegraphSeconds;
        _ventPending = true;

        _api.SpawnExpandingGroundRing(_pendingVent, VentImpactRadius, 4f, 0.9f, CollapseColor);
        _api.CreateFloatingText("Vent", _pendingVent + new Vector3(0f, 2.4f, 0f), CollapseColor, 1.5f);
        Broadcast("A vent cracks open.");
    }

    private void EruptVent(Vector3 vent)
    {
        _api.SpawnExpandingBurstSphere(vent, VentImpactRadius + 1f, 14f, 0.5f, CollapseColor);
        _api.SpawnGroundShockwave(vent, new Vector3(0f, 0f, 1f), VentImpactRadius, 12f, 0.45f, CollapseColor);

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead) continue;
            if (Vector3.Distance(state.Hero.Position, vent) > VentImpactRadius) continue;

            state.Heat = MathF.Min(200f, state.Heat + 20f);
            ApplyKnockback(null, state.Hero, vent, 8f, 1);
            _api.SendMessageToPlayer(state.Slot, "A vent erupts under you.");
        }

        Broadcast("A vent erupts.");
    }

    private void TickState(float delta)
    {
        _statsClock += delta;
        if (_statsClock < 0.25f) return;
        float step = _statsClock;
        _statsClock = 0f;

        _lastSafeUpdate += step;
        bool refreshSafe = _lastSafeUpdate >= 0.5f;
        if (refreshSafe) _lastSafeUpdate = 0f;

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead) continue;

            if (_phase == WarlockPhase.Forge)
            {
                Vector3 heroPosition = state.Hero.Position;
                if (!_api.IsPointPassable(heroPosition.X, heroPosition.Z, PathingFlags.Ground) || !InsideShop(heroPosition))
                {
                    _api.TeleportUnit(state.Hero, state.Forge);
                    _api.SetUnitHealth(state.Hero, state.Hero.MaxHealth);
                    _api.SetUnitMana(state.Hero, state.Hero.MaxMana);
                    ResetAbilityCooldowns(state);
                    _api.CreateFloatingText("Practice reset", state.Forge + new Vector3(0f, 2.4f, 0f), FeedbackColor, 1.2f);
                }
            }

            if (state.SlowUntil <= _matchSeconds) state.SlowPercent = 0f;
            if (state.StunUntil <= _matchSeconds) { }
            if (state.RootUntil > 0f && _matchSeconds >= state.RootUntil)
            {
                state.RootUntil = 0f;
                _api.SetUnitCommandsFrozen(state.Hero, false);
            }

            if (state.BeaconActive && _matchSeconds >= state.BeaconUntil)
            {
                state.BeaconActive = false;
                ClearBeaconMark(state);
            }

            if (state.AnchorActive && _matchSeconds >= state.AnchorUntil)
            {
                state.AnchorActive = false;
                ClearAnchorMark(state);
            }

            if (state.ShieldAmount > 0f && _matchSeconds >= state.ShieldUntil)
            {
                state.ShieldAmount = 0f;
                state.ShieldReflect = 0f;
            }

            SyncHeroAuras(state);

            if (refreshSafe && _phase == WarlockPhase.Combat && IsInsideCollapse(state.Hero.Position))
                state.LastSafe = state.Hero.Position;

            ApplyHeroStats(state.Slot, false);
            UpdateHeatBadge(state);
        }

        SweepStandingWalls();

        if (_phase == WarlockPhase.Combat)
            TickPassives(step);

        ReconcileShop();
        RefreshHud(false);
    }

    private void UpdateHeatBadge(WarlockPlayerState state)
    {
        if (_phase != WarlockPhase.Combat) return;
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        int heat = (int)MathF.Round(state.Heat);
        int shown = heat > 0 ? heat : -1;
        if (shown == state.HeatBadgeShown) return;

        state.HeatBadgeShown = shown;
        if (shown < 0)
        {
            _api.SetUnitOverheadBadge(state.Hero, -1, HeatBadgeLow);
            return;
        }

        Vector3 color = Vector3.Lerp(HeatBadgeLow, HeatBadgeHigh, MathF.Min(1f, heat / 200f));
        _api.SetUnitOverheadBadge(state.Hero, shown, color);
    }

    private void TickPassives(float delta)
    {
        _passiveClock += delta;
        if (_passiveClock < 1f) return;
        _passiveClock = 0f;

        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            if (state.Eliminated || !state.Hero.IsValid || state.Hero.IsDead) continue;

            ApplyHeroAuraState(state, state.VeilAura, state.PlateAura);

            if (state.HasPassive(PassiveCinderAura))
            {
                foreach (UnitId enemy in EnemiesInRadius(state.Hero.Position, 6f, state.Slot))
                    _api.DealTypedDamage(state.Hero, enemy, 6f, "magic");
            }

            if (state.HasPassive(PassiveLastEmber))
            {
                float maxHealth = state.Hero.MaxHealth;
                state.LastEmberDrain += maxHealth * LastEmberDecayPerSecond;
                float ceiling = MathF.Max(1f, maxHealth - state.LastEmberDrain);
                if (state.Hero.Health > ceiling) _api.SetUnitHealth(state.Hero, ceiling);
            }
        }
    }

    private float _passiveClock;

    private bool _reflecting;

    private void HandleUnitDamaged(UnitId victimUnit, UnitId attackerUnit, float amount)
    {
        WarlockPlayerState? victim = StateOfUnit(victimUnit.UniqueId);
        WarlockPlayerState? attacker = StateOfUnit(attackerUnit.UniqueId);

        if (_phase == WarlockPhase.Forge) return;

        if (victim != null && attacker != null && attacker.Slot != victim.Slot)
        {
            attacker.DamageDealt += amount;
            victim.LastDamagedAt = _matchSeconds;
            victim.Heat = MathF.Min(200f, victim.Heat + amount * 0.35f);

            if (victim.HasPassive(PassiveMoltenSkin) && _matchSeconds >= victim.NextArmorFlash)
            {
                victim.NextArmorFlash = _matchSeconds + MoltenSkinFlashCooldownSeconds;
                PlayPassiveFlash(victim, VfxIds.MoltenPlate, MoltenSkinSound);
            }

            if (!_reflecting && victim.ShieldAmount > 0f && _matchSeconds <= victim.ShieldUntil && victim.ShieldReflect > 0f)
            {
                _reflecting = true;
                _api.DealTypedDamage(victim.Hero, attacker.Hero, victim.ShieldReflect, "magic");
                _reflecting = false;
            }
        }
    }

    private void HandleUnitDied(UnitId deadUnit, UnitId killerUnit)
    {
        int deadUnitId = deadUnit.UniqueId;
        WarlockPlayerState? victim = StateOfUnit(deadUnitId);
        if (victim == null || victim.Eliminated) return;

        if (_phase == WarlockPhase.Forge)
        {
            _heroSlots.Remove(deadUnitId);
            if (SpawnHeroAt(victim, victim.Forge).IsValid)
            {
                _api.SetUnitHealth(victim.Hero, victim.Hero.MaxHealth);
                _api.SetUnitMana(victim.Hero, victim.Hero.MaxMana);
                ResetAbilityCooldowns(victim);
                _api.CreateFloatingText("Practice", victim.Forge + new Vector3(0f, 2.4f, 0f), FeedbackColor, 1.2f);
                _api.SendMessageToPlayer(victim.Slot, "Practice: you cannot die in the forge. Back on your feet.");
            }

            return;
        }

        WarlockPlayerState? killer = StateOfUnit(killerUnit.UniqueId);
        if (killer != null && killer.Slot != victim.Slot)
        {
            killer.Kills++;
            AddGold(killer, (int)KillGold);
            _api.SendMessageToPlayer(killer.Slot, $"Kill: {_api.GetPlayerName(victim.Slot)} is out. +{KillGold:0} gold.");
        }

        if (_phase == WarlockPhase.Combat && victim.HasPassive(PassiveLastEmber) && !victim.LastEmberUsed)
        {
            victim.LastEmberUsed = true;
            _heroSlots.Remove(deadUnitId);
            Vector3 emberLanding = StepOutOfWalls(victim.LastSafe);
            if (!SpawnHeroAt(victim, emberLanding).IsValid)
            {
                Eliminate(victim, "was knocked out");
                return;
            }

            _api.SetUnitHealth(victim.Hero, MathF.Max(1f, victim.Hero.MaxHealth * 0.15f));
            victim.LastEmberDrain = MathF.Max(0f, victim.Hero.MaxHealth - victim.Hero.Health);
            _api.SetUnitInvulnerable(victim.Hero, true);
            _heroesToUnfreeze.Add((victim.Slot, _matchSeconds + 2f));
            _api.CreateFloatingText("Last Ember", emberLanding + new Vector3(0f, 2.4f, 0f), HealColor, 1.2f);
            _api.SendMessageToPlayer(victim.Slot, "Last Ember keeps you alive once this round.");
            return;
        }

        _heroSlots.Remove(deadUnitId);
        Eliminate(victim, "was knocked out");
    }

    private readonly List<(int Slot, float Until)> _heroesToUnfreeze = new();

    private void ProcessUnfreeze()
    {
        for (int i = _heroesToUnfreeze.Count - 1; i >= 0; i--)
        {
            (int slot, float until) = _heroesToUnfreeze[i];
            if (_matchSeconds < until) continue;
            _heroesToUnfreeze.RemoveAt(i);

            WarlockPlayerState? state = StateOf(slot);
            if (state == null || !state.Hero.IsValid || state.Hero.IsDead) continue;
            _api.SetUnitInvulnerable(state.Hero, false);
        }
    }

    private void Eliminate(WarlockPlayerState state, string reason)
    {
        if (state.Eliminated) return;

        state.Eliminated = true;
        state.AnchorActive = false;
        state.BeaconActive = false;
        state.VeilAura = false;
        state.PlateAura = false;
        ClearAnchorMark(state);
        ClearBeaconMark(state);

        if (state.Hero.IsValid)
            _heroSlots.Remove(state.Hero.UniqueId);

        if (state.Hero.IsValid && !state.Hero.IsDead)
            _api.DestroyUnit(state.Hero, false, false);

        Broadcast($"{_api.GetPlayerName(state.Slot)} {reason}.");
        RefreshHud(true);
    }

    private void HandlePlayerLeft(int playerIndex)
    {
        if (!_playerStates.TryGetValue(playerIndex, out WarlockPlayerState? state)) return;

        if (state.Hero.IsValid && !state.Hero.IsDead)
            _api.DestroyUnit(state.Hero, false, false);

        DestroyBooths(playerIndex);
        _playerStates.Remove(playerIndex);
        _heroSlots.Remove(state.Hero.UniqueId);
        Broadcast($"{_api.GetPlayerName(playerIndex)} left the arena.");
    }

    private void HandleChatMessage(string message, int slot)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (!_playerStates.TryGetValue(slot, out WarlockPlayerState? state)) return;

        string text = message.Trim();
        if (text.Length == 0) return;

        if (text.Equals("-ready", StringComparison.OrdinalIgnoreCase))
        {
            state.Ready = true;
            _api.SendMessageToPlayer(slot, "Ready.");
            return;
        }

        		if (text.Equals("-help", StringComparison.OrdinalIgnoreCase))
		{
			_api.SendMessageToPlayer(slot, "Commands: select a shop building on the shared island to buy, or -buy q1..q5 / w1..w5 / e1..e5 / r1..r5, -up q or -up q2, -item 1..8, -sell q|w|e|r, -ready. One ability per family; sell it before buying another. Keys: Q W E R cast abilities, A is Ember Shove, S is Move. Passives are automatic. Practice in the forge without dying.");
			return;
		}

		if (text.StartsWith("-testgold", StringComparison.OrdinalIgnoreCase))
		{
			if (!_api.CheatsEnabled)
			{
				_api.SendMessageToPlayer(slot, "Cheats are off. -testgold only works in a test match.");
				return;
			}

			_api.SetPlayerGold(slot, 2000f);
			_api.SendMessageToPlayer(slot, "Test gold set to 2000.");
			return;
		}

		if (text.Equals("-testmana", StringComparison.OrdinalIgnoreCase))
		{
			if (!_api.CheatsEnabled)
			{
				_api.SendMessageToPlayer(slot, "Cheats are off. -testmana only works in a test match.");
				return;
			}

			if (!state.Hero.IsValid || state.Hero.IsDead) return;
			_api.SetUnitMana(state.Hero, state.Hero.MaxMana);
			_api.SetUnitHealth(state.Hero, state.Hero.MaxHealth);
			return;
		}


        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string command = parts[0].ToLowerInvariant();

        if ((command == "-buy" || command == "-item" || command == "-up" || command == "-sell") && parts.Length < 2)
        {
            _api.SendMessageToPlayer(slot, "Usage: " + command + " <choice>.");
            return;
        }

        string argument = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;
        string target = command == "-buy" || command == "-item" ? argument : (parts.Length > 1 ? command.TrimStart('-') : string.Empty);

        switch (command)
        {
            case "-buy":
                HandleBuyCommand(state, argument);
                break;
            case "-up":
                HandleUpgradeCommand(state, argument);
                break;
            case "-item":
                HandleItemCommand(state, argument);
                break;
            case "-sell":
                HandleSellCommand(state, argument);
                break;
            default:
                if (command.Length == 2 && "qwer".Contains(command[0]) && char.IsDigit(command[1]))
                    HandleBuyCommand(state, command);
                else if (command.Length == 2 && command[0] == 'p' && char.IsDigit(command[1]))
                    HandleBuyCommand(state, command);
                else if (command is "-q" or "-w" or "-e" or "-r")
                    HandleUpgradeCommand(state, command.TrimStart('-'));
                break;
        }
    }

    private void ProcessPending()
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            PendingEffect pending = _pending[i];
            if (_matchSeconds < pending.At) continue;

            _pending.RemoveAt(i);

            if (_phase != pending.Phase && !(_phase == WarlockPhase.Forge && pending.Phase == WarlockPhase.Combat)) continue;
            if (pending.Slot >= 0 && StateOf(pending.Slot)?.Eliminated == true) continue;

            pending.Action();
        }
    }

    private void ClearPending() => _pending.Clear();

    private void ProcessWalls()
    {
        for (int i = _walls.Count - 1; i >= 0; i--)
        {
            WallState wall = _walls[i];
            if (_matchSeconds < wall.ExpiresAt) continue;

            _api.RemoveRouteObstacle(wall.ObstacleHandle);
            _api.DestroyWorldVfx(wall.VfxHandle);
            _walls.RemoveAt(i);
        }
    }

    // A wall with its own world effect stands on that. The outline of the ground it claims is redrawn only as a fallback
    // for a wall raised while the effect pool was full.
    private void TickWallFootprints()
    {
        if (_walls.Count == 0) return;
        if (_matchSeconds < _nextWallFootprintAt) return;

        bool anyFallback = false;
        foreach (WallState wall in _walls)
        {
            if (wall.ExpiresAt <= _matchSeconds) continue;
            if (wall.VfxHandle > 0) continue;
            anyFallback = true;
            break;
        }

        if (!anyFallback) return;

        _nextWallFootprintAt = _matchSeconds + WallFootprintSeconds * 0.8f;
        foreach (WallState wall in _walls)
        {
            if (wall.ExpiresAt <= _matchSeconds) continue;
            if (wall.VfxHandle > 0) continue;
            DrawWallFootprint(wall.Center, wall.YawDegrees);
        }
    }

    private void SweepStandingWalls()
    {
        _joltedThisSweep.Clear();

        foreach (WallState wall in _walls)
        {
            if (wall.ExpiresAt <= _matchSeconds) continue;

            foreach (UnitId unit in _api.GetUnitsInRadius(wall.Center, wall.FootprintHalfLength + wall.FootprintHalfWidth + PushBodyRadius))
            {
                if (!unit.IsValid || unit.IsDead) continue;
                if (!InsideWallFootprint(wall, unit.Position)) continue;
                if (_joltedThisSweep.Contains(unit.UniqueId)) continue;
                if (JoltBody(unit, wall)) _joltedThisSweep.Add(unit.UniqueId);
            }
        }

        ForgetJoltedBodies();
    }

    private bool JoltBody(UnitId unit, WallState wall)
    {
        if (!unit.IsValid || unit.IsDead) return false;
        if (WasJoltedOutOfWall(unit, wall)) return false;
        if (!ShoveOutOfWall(unit, wall)) return false;

        _joltedBodies.Add(new JoltedBody { Unit = unit, Wall = wall });
        Schedule(ShoveVerifySeconds, () => VerifyShove(unit, wall));
        return true;
    }

    private void ForgetJoltedBody(UnitId unit, WallState wall)
    {
        for (int index = _joltedBodies.Count - 1; index >= 0; index--)
        {
            JoltedBody jolted = _joltedBodies[index];
            if (jolted.Wall != wall || jolted.Unit.UniqueId != unit.UniqueId) continue;
            _joltedBodies.RemoveAt(index);
        }
    }

    private bool HasFlippedShove(UnitId unit, WallState wall)
    {
        foreach (JoltedBody jolted in _joltedBodies)
            if (jolted.Wall == wall && jolted.Unit.UniqueId == unit.UniqueId) return jolted.Flipped;

        return false;
    }

    private bool WasJoltedOutOfWall(UnitId unit, WallState wall)
    {
        foreach (JoltedBody jolted in _joltedBodies)
        {
            if (jolted.Wall != wall) continue;
            if (jolted.Unit.UniqueId == unit.UniqueId) return true;
        }

        return false;
    }

    private void ForgetJoltedBodies()
    {
        for (int index = _joltedBodies.Count - 1; index >= 0; index--)
        {
            JoltedBody jolted = _joltedBodies[index];
            if (!jolted.Unit.IsValid || jolted.Unit.IsDead)
            {
                _joltedBodies.RemoveAt(index);
                continue;
            }

            WallState? wall = jolted.Wall;
            if (wall == null || wall.ExpiresAt <= _matchSeconds || !_walls.Contains(wall) || !InsideWallFootprint(wall, jolted.Unit.Position))
                _joltedBodies.RemoveAt(index);
        }
    }

    private struct JoltedBody
    {
        public UnitId Unit;
        public WallState? Wall;
        public bool Flipped;
    }

    private static bool InsideWallFootprint(WallState wall, Vector3 point)
    {
        WallFrame(wall, out Vector2 lengthAxis, out Vector2 widthAxis);
        Vector2 offset = new(point.X - wall.Center.X, point.Z - wall.Center.Z);
        if (MathF.Abs(Vector2.Dot(offset, lengthAxis)) > wall.FootprintHalfLength) return false;
        return MathF.Abs(Vector2.Dot(offset, widthAxis)) <= wall.FootprintHalfWidth;
    }

    private void ClearHeroAuras()
    {
        foreach (WarlockPlayerState state in _playerStates.Values)
        {
            ClearAnchorMark(state);
            ClearBeaconMark(state);
            if (state.Hero.IsValid && !state.Hero.IsDead)
                _api.AttachPersistentAura(state.Hero, "none");
        }
    }

    private void RestoreAllWalls()
    {
        foreach (WallState wall in _walls)
        {
            _api.RemoveRouteObstacle(wall.ObstacleHandle);
            _api.DestroyWorldVfx(wall.VfxHandle);
        }

        _walls.Clear();
    }

    private void Broadcast(string message) => _api.BroadcastMessage(message);

    private void Fail(string message)
    {
        _api.BroadcastMessage(message);
        throw new InvalidOperationException(message);
    }
}
