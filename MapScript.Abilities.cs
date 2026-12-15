namespace Realm.Maps;

using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private const float AshLanceSpeed = 22f;
    private const float AshLanceRange = 12f;
    private const float AshLanceBandHalfWidth = 0.9f;
    private const float AshLanceVerticalAllowance = 3f;
    private const float MinimumAshLanceFlightSeconds = 0.15f;
    private const float RampartHalfLength = 4.5f;
    private const float RampartHalfWidth = 1f;
    private const float RampartHeight = 3.1f;
    private const float RampartCastDistance = 10f;
    private const float RampartMinimumDistance = 2f;
    private const float ShoveVerifySeconds = 0.3f;
    private const float FootprintSampleStep = 0.2f;
    private const float HookTelegraphSeconds = 0.35f;
    private const float BrandTelegraphSeconds = 0.25f;
    private const float SlagTideTelegraphSeconds = 0.6f;
    private const float SlagTideRadius = 9f;
    private const float AnvilCrushSeconds = 1.2f;
    private const float AnvilCrushRadius = 5f;
    private const float SlagBloomDelaySeconds = 0.8f;
    private const float SlagBloomRadius = 3.2f;
    private const float AnvilFistRadius = 3.4f;
    private const float QuakePalmRadius = 5f;
    private const float CinderChainRadius = 5.5f;
    private const float CalderaWindupSeconds = 1.5f;
    private const float CalderaRadius = 8f;
    private const float AshVeilSeconds = 2.5f;
    private const float MoltenPlateSeconds = 5f;
    private const float GraveAnchorSeconds = 6f;
    private const float EmberRecallSeconds = 6f;
    private const string AshVeilVfxId = "warlock/ash_veil";
    private const string MoltenPlateVfxId = "warlock/molten_plate";
    private const string GraveAnchorVfxId = "warlock/grave_anchor";
    private const string EmberBeaconVfxId = "warlock/ember_beacon";
    private const float AuraRestateSeconds = 0.6f;
    private static readonly Vector3 AnchorMarkExtents = new(4f, 0.45f, 4f);
    private static readonly Vector3 BeaconMarkExtents = new(1.8f, 3.2f, 1.8f);
    private const float PushBodyRadius = 0.4f;
    private const float WallEscapeClearance = 0.3f;
    private const float WallFootprintSeconds = 0.6f;
    private const float WallFootprintLineWidth = 0.18f;
    private const string AnvilFallVfxId = "warlock/anvil_fall";
    private static readonly Vector3 AnvilFallExtents = new(4.6f, 14f, 4.6f);
    private const float WallEscapeSlack = 2f;
    private const float WallEscapeStep = 0.5f;
    private const float WallEscapeSearchRadius = 4f;
    private const int WallEscapeHeadings = 8;
    private const int WallEscapePasses = 4;

    private void HandleSpellCast(UnitId caster, string spellId, Vector3 target, UnitId targetUnit)
    {
        if (_phase != WarlockPhase.Combat && _phase != WarlockPhase.Forge) return;
        if (!_heroSlots.TryGetValue(caster.UniqueId, out int slot)) return;

        WarlockPlayerState? state = StateOf(slot);
        if (state == null || state.Eliminated) return;
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        string id = spellId;
        int slash = id.LastIndexOf('/');
        if (slash >= 0) id = id[(slash + 1)..];

        float castRange = CastRangeFor(id);
        if (castRange > 0f)
        {
            Vector3 aim = new(target.X, state.Hero.Position.Y, target.Z);
            if (FlatDistance(state.Hero.Position, aim) > castRange)
            {
                WalkIntoRange(state, spellId, id, aim, castRange);
                return;
            }
        }

        CastFor(state, spellId, id, target);
    }

    private void CastFor(WarlockPlayerState state, string spellId, string id, Vector3 target, Vector3 confirmedAimDirection = default)
    {
        if (string.Equals(id, "cinder_ember_shove", StringComparison.OrdinalIgnoreCase))
        {
            PlayCastFlash(state);
            PlayAbilityVfx(state, id, target);
            CastEmberShove(state, target);
            return;
        }

        if (!TryFindAbility(state, spellId, out int abilitySlot, out int abilityOption)) return;
        int level = state.AbilityLevel[abilitySlot * SlotOptionCount + abilityOption];

        PlayCastFlash(state);
        PlayAbilityVfx(state, id, target);

        switch (id)
        {
            case "cinder_ash_lance":
                CastAshLance(state, target, level);
                break;
            case "cinder_hook_of_slag":
                CastHookOfSlag(state, target, level);
                break;
            case "cinder_emberstep":
                CastEmberstep(state, target, level);
                break;
            case "cinder_quake_palm":
                CastQuakePalm(state, target, level);
                break;
            case "cinder_slag_bloom":
                CastSlagBloom(state, target, level);
                break;
            case "cinder_anvil_fist":
                CastAnvilFist(state, target, level);
                break;
            case "cinder_slag_rampart":
                CastSlagRampart(state, spellId, target, level, confirmedAimDirection);
                break;
            case "cinder_cinder_chain":
                CastCinderChain(state, target, level);
                break;
            case "cinder_vent_ride":
                CastVentRide(state, target, level);
                break;
            case "cinder_cinder_mend":
                CastCinderMend(state, target, level);
                break;
            case "cinder_ash_veil":
                CastAshVeil(state);
                break;
            case "cinder_molten_plate":
                CastMoltenPlate(state, level);
                break;
            case "cinder_grave_anchor":
                CastGraveAnchor(state);
                break;
            case "cinder_searing_brand":
                CastSearingBrand(state, target, level);
                break;
            case "cinder_ember_recall":
                CastEmberRecall(state);
                break;
            case "cinder_anvil_from_heaven":
                CastAnvilFromHeaven(state, target, level);
                break;
            case "cinder_slag_tide":
                CastSlagTide(state, target, level);
                break;
            case "cinder_pit_answers":
                CastPitAnswers(state, level);
                break;
            case "cinder_colossus_of_slag":
                CastColossus(state);
                break;
            case "cinder_caldera_break":
                CastCalderaBreak(state, target, level);
                break;
        }
    }

    private void PlayCastFlash(WarlockPlayerState state)
    {
        _api.SpawnExpandingBurstSphere(state.Hero.Position, 1.2f, 8f, 0.25f, CastColor);
    }

    private static bool TryFindAbility(WarlockPlayerState state, string spellId, out int slot, out int option)
    {
        slot = -1;
        option = -1;

        for (int family = 0; family < SlotAbilityIds.Length; family++)
        {
            for (int index = 0; index < SlotAbilityIds[family].Length; index++)
            {
                if (!state.HasAbility(family, index)) continue;
                if (!string.Equals(SlotAbilityIds[family][index], spellId, StringComparison.OrdinalIgnoreCase)) continue;
                slot = family;
                option = index;
                return true;
            }
        }

        return false;
    }

    private void Schedule(float delay, Action action, int slot = -1, WarlockPhase phase = WarlockPhase.Combat) =>
        _pending.Add(new PendingEffect { At = _matchSeconds + delay, Slot = slot, Phase = phase, Action = action });

    private List<UnitId> EnemiesInRadius(Vector3 center, float radius, int casterSlot)
    {
        List<UnitId> result = new();
        foreach (UnitId unit in _api.GetUnitsInRadius(center, radius))
        {
            if (!unit.IsValid || unit.IsDead) continue;
            WarlockPlayerState? state = StateOfUnit(unit.UniqueId);
            if (state == null || state.Eliminated || state.Slot == casterSlot) continue;
            if (unit.Player == casterSlot) continue;
            result.Add(unit);
        }
        return result;
    }

    private UnitId NearestEnemy(WarlockPlayerState state, float range)
    {
        UnitId best = UnitId.Invalid;
        float bestDistance = range;
        foreach (UnitId unit in _api.GetUnitsInRadius(state.Hero.Position, range))
        {
            if (!unit.IsValid || unit.IsDead) continue;
            WarlockPlayerState? other = StateOfUnit(unit.UniqueId);
            if (other == null || other.Eliminated || other.Slot == state.Slot) continue;
            float distance = Vector3.Distance(state.Hero.Position, unit.Position);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = unit;
        }
        return best;
    }

    private UnitId FirstEnemyInLine(WarlockPlayerState state, Vector3 origin, Vector3 direction, float length, float width)
    {
        UnitId best = UnitId.Invalid;
        float bestDistance = length;
        Vector3 forward = Normalize(direction);

        foreach (UnitId unit in _api.GetUnitsInRadius(origin, length))
        {
            if (!unit.IsValid || unit.IsDead) continue;
            WarlockPlayerState? other = StateOfUnit(unit.UniqueId);
            if (other == null || other.Eliminated || other.Slot == state.Slot) continue;

            Vector3 offset = unit.Position - origin;
            float along = Vector3.Dot(offset, forward);
            if (along < 0f || along > length) continue;

            Vector3 lateral = offset - forward * along;
            if (lateral.Length() > width) continue;
            if (along >= bestDistance) continue;

            bestDistance = along;
            best = unit;
        }

        return best;
    }

    private static Vector3 Normalize(Vector3 value) =>
        value.LengthSquared() < 0.0001f ? new Vector3(0f, 0f, 1f) : Vector3.Normalize(value);

    private float AbilityPower(WarlockPlayerState state)
    {
        float power = 1f;
        if (state.Items[ItemEmberEdge]) power += 0.1f;
        if (state.Items[ItemCrucibleOrb]) power += 0.2f;
        if (state.HasPassive(PassiveLastEmber)) power += LastEmberBonusPower;
        return power;
    }

    private void DealAbilityDamage(WarlockPlayerState state, UnitId target, float damage)
    {
        if (!target.IsValid || target.IsDead) return;

        float applied = damage * AbilityPower(state);
        _api.DealTypedDamage(state.Hero, target, applied, "magic");
        // The engine draws the hit that lands: a flash on the body, a spark where it struck and the number over it.
        // The map printing its own number as well is how every fight ended up with two of them, one of them stale.
    }

    private float KnockbackResist(WarlockPlayerState state)
    {
        float resist = 0f;
        if (state.Items[ItemAnvilGirdle]) resist += 0.18f;
        if (state.HasPassive(PassiveMoltenSkin)) resist += 0.18f;
        if (_matchSeconds <= state.VeilUntil) resist += 0.25f;
        if (_matchSeconds <= state.ColossusUntil) resist += 0.35f;
        return Math.Clamp(resist, 0f, 0.7f);
    }

    // The engine no longer moves a body for the map, so a push is a short slide the script performs itself: it steps a
    // body along the line the old push described, one tick at a time, and stops where that push stopped.
    private sealed class BodyPush
    {
        public UnitId Unit;
        public Vector3 Start;
        public Vector3 Offset;
        public float Duration;
        public float Elapsed;
    }

    private readonly List<BodyPush> _bodyPushes = new();

    private void PushBody(UnitId unit, Vector3 from, float distance, float duration)
    {
        if (!unit.IsValid || unit.IsDead) return;

        Vector3 away = unit.Position - from;
        away = new Vector3(away.X, 0f, away.Z);
        if (away.LengthSquared() < 0.0001f) away = new Vector3(0f, 0f, 1f);

        float sign = distance >= 0f ? 1f : -1f;
        _bodyPushes.Add(new BodyPush
        {
            Unit = unit,
            Start = unit.Position,
            Offset = Normalize(away) * (MathF.Abs(distance) * sign),
            Duration = MathF.Max(duration, 0.05f)
        });
    }

    private void TickBodyPushes(float delta)
    {
        for (int index = _bodyPushes.Count - 1; index >= 0; index--)
        {
            BodyPush push = _bodyPushes[index];
            if (!push.Unit.IsValid || push.Unit.IsDead)
            {
                _bodyPushes.RemoveAt(index);
                continue;
            }

            push.Elapsed += delta;
            float progress = MathF.Min(1f, push.Elapsed / push.Duration);
            _api.TeleportUnit(push.Unit, push.Start + push.Offset * progress);

            if (progress >= 1f) _bodyPushes.RemoveAt(index);
        }
    }

    private void ApplyKnockback(WarlockPlayerState? caster, UnitId target, Vector3 from, float basePush, int level)
    {
        WarlockPlayerState? state = StateOfUnit(target.UniqueId);
        if (state == null || state.Eliminated) return;
        if (!target.IsValid || target.IsDead) return;

        Vector3 direction = target.Position - from;
        if (direction.LengthSquared() < 0.0001f)
        {
            float angle = _api.RandomFloat(0f, MathF.PI * 2f);
            direction = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        }

        direction = Normalize(direction);
        float heatFactor = 1f + state.Heat / 100f * 1.6f;
        float levelFactor = 1f + 0.04f * (Math.Max(level, 1) - 1);
        float distance = basePush * heatFactor * (1f - KnockbackResist(state)) * levelFactor;

        state.Heat = MathF.Min(200f, state.Heat + 10f);

        // Only a rampart shortens a push. Nothing else does, so a knock into the lava ring still carries a body over the
        // edge, and a shove that ends against a wall is the one that lands harder.
        float travelled = DistanceBeforeWall(target.Position, direction, distance);
        bool slammed = travelled < distance - 0.05f;
        Vector3 destination = target.Position + direction * travelled;
        Vector3 pushColor = Vector3.Lerp(CollapseColor, CollapseHotColor, MathF.Min(1f, state.Heat / 200f));

        PushBody(target, from, travelled, 0.28f);
        _api.SetUnitFacing(target, target.Position - direction);

        if (travelled > 1.5f)
            _api.SpawnExpandingBurstSphere(destination, 0.9f, 8f, 0.25f, pushColor);

        if (!slammed) return;

        _api.SpawnExpandingBurstSphere(destination, 1.4f, 11f, 0.35f, CollapseHotColor);
        _api.CreateFloatingText("Slam", destination + new Vector3(0f, 2.4f, 0f), CollapseHotColor, 0.8f);
        if (caster != null) DealAbilityDamage(caster, target, SlamDamage(level));
    }

    private static float SlamDamage(int level) => 8f + 4f * (Math.Max(level, 1) - 1);

    private float DistanceBeforeWall(Vector3 origin, Vector3 direction, float distance)
    {
        float nearest = distance;
        foreach (WallState wall in _walls)
        {
            if (wall.ExpiresAt <= _matchSeconds) continue;

            WallFrame(wall, out Vector2 lengthAxis, out Vector2 widthAxis);
            Vector2 offset = new(origin.X - wall.Center.X, origin.Z - wall.Center.Z);
            Vector2 travel = new(direction.X * distance, direction.Z * distance);

            if (!TryClipToRectangle(Vector2.Dot(offset, lengthAxis), Vector2.Dot(travel, lengthAxis), wall.FootprintHalfLength, out float lengthEnter, out float lengthExit)) continue;
            if (!TryClipToRectangle(Vector2.Dot(offset, widthAxis), Vector2.Dot(travel, widthAxis), wall.FootprintHalfWidth, out float widthEnter, out float widthExit)) continue;

            float enter = MathF.Max(lengthEnter, widthEnter);
            float exit = MathF.Min(lengthExit, widthExit);
            if (enter > exit) continue;
            if (enter <= 0f) continue;

            float allowed = enter * distance - PushBodyRadius;
            if (allowed < nearest) nearest = allowed;
        }

        return MathF.Max(0f, nearest);
    }

    private static void WallFrame(WallState wall, out Vector2 lengthAxis, out Vector2 widthAxis)
    {
        float yawRadians = wall.YawDegrees * (MathF.PI / 180f);
        lengthAxis = new Vector2(MathF.Sin(yawRadians), MathF.Cos(yawRadians));
        widthAxis = new Vector2(MathF.Cos(yawRadians), -MathF.Sin(yawRadians));
    }

    private bool TryPlanWallEscape(WallState wall, Vector3 point, bool preferOpposite, out Vector3 outward, out float travel)
    {
        WallFrame(wall, out Vector2 lengthAxis, out Vector2 widthAxis);
        Vector2 offset = new(point.X - wall.Center.X, point.Z - wall.Center.Z);
        float alongLength = Vector2.Dot(offset, lengthAxis);
        float alongWidth = Vector2.Dot(offset, widthAxis);

        outward = default;
        travel = 0f;
        if (MathF.Abs(alongLength) > wall.FootprintHalfLength + PushBodyRadius) return false;
        if (MathF.Abs(alongWidth) > wall.FootprintHalfWidth + PushBodyRadius) return false;

        float nearestSide = alongWidth >= 0f ? 1f : -1f;
        float side = preferOpposite ? -nearestSide : nearestSide;
        float reach = wall.FootprintHalfWidth + PushBodyRadius + WallEscapeClearance;
        outward = WallOutward(widthAxis, side);
        travel = FreeTravel(point, outward, reach - MathF.Abs(alongWidth));
        if (IsGroundPassable(point + outward * travel)) return true;

        Vector3 flippedOutward = WallOutward(widthAxis, -side);
        float flippedTravel = FreeTravel(point, flippedOutward, reach + MathF.Abs(alongWidth));
        if (!IsGroundPassable(point + flippedOutward * flippedTravel)) return false;

        outward = flippedOutward;
        travel = flippedTravel;
        return true;
    }

    private static Vector3 WallOutward(Vector2 widthAxis, float side) =>
        new(widthAxis.X * side, 0f, widthAxis.Y * side);

    private bool IsGroundPassable(Vector3 point) =>
        _api.IsPointPassable(point.X, point.Z, PathingFlags.Ground);

    private bool ShoveOutOfWall(UnitId unit, WallState wall, bool preferOpposite = false)
    {
        if (!unit.IsValid || unit.IsDead) return false;
        if (!TryPlanWallEscape(wall, unit.Position, preferOpposite, out Vector3 outward, out float travel)) return false;

        Vector3 destination = unit.Position + outward * travel;
        if (!IsGroundPassable(destination)) return false;

        PushBody(unit, unit.Position - outward, travel, 0.22f);
        _api.SpawnExpandingBurstSphere(unit.Position, 0.9f, 9f, 0.25f, CollapseColor);
        _api.CreateFloatingText("Jolted", unit.Position + new Vector3(0f, 2.4f, 0f), CollapseColor, 0.9f);
        return true;
    }

    private void VerifyShove(UnitId unit, WallState wall)
    {
        if (!unit.IsValid || unit.IsDead) return;
        if (wall.ExpiresAt <= _matchSeconds || !_walls.Contains(wall)) return;
        if (!InsideWallFootprint(wall, unit.Position)) return;

        bool alreadyFlipped = HasFlippedShove(unit, wall);
        ForgetJoltedBody(unit, wall);
        if (alreadyFlipped) return;

        if (!ShoveOutOfWall(unit, wall, true)) return;

        _joltedBodies.Add(new JoltedBody { Unit = unit, Wall = wall, Flipped = true });
        Schedule(ShoveVerifySeconds, () => VerifyShove(unit, wall));
    }

    private float FreeTravel(Vector3 origin, Vector3 outward, float travel)
    {
        for (float probe = travel; probe <= travel + WallEscapeSlack; probe += WallEscapeStep)
            if (IsGroundPassable(origin + outward * probe)) return probe;

        return travel;
    }

    private Vector3 StepOutOfWalls(Vector3 point)
    {
        bool escaped = false;
        for (int pass = 0; pass < WallEscapePasses; pass++)
        {
            bool moved = false;
            foreach (WallState wall in _walls)
            {
                if (wall.ExpiresAt <= _matchSeconds) continue;
                if (!TryPlanWallEscape(wall, point, false, out Vector3 outward, out float travel)) continue;

                point += outward * travel;
                moved = true;
            }

            if (!moved) break;
            escaped = true;
        }

        return escaped ? NearestOpenGround(point) : point;
    }

    private Vector3 NearestOpenGround(Vector3 point)
    {
        if (IsGroundPassable(point)) return point;

        for (float radius = WallEscapeStep; radius <= WallEscapeSearchRadius; radius += WallEscapeStep)
            for (int index = 0; index < WallEscapeHeadings; index++)
            {
                float angle = MathF.Tau * index / WallEscapeHeadings;
                Vector3 candidate = point + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;
                if (IsGroundPassable(candidate)) return candidate;
            }

        return point;
    }

    private static bool TryClipToRectangle(float start, float travel, float halfExtent, out float enter, out float exit)
    {
        if (MathF.Abs(travel) < 0.0001f)
        {
            bool inside = MathF.Abs(start) <= halfExtent;
            enter = inside ? float.NegativeInfinity : float.PositiveInfinity;
            exit = inside ? float.PositiveInfinity : float.NegativeInfinity;
            return inside;
        }

        float first = (-halfExtent - start) / travel;
        float second = (halfExtent - start) / travel;
        enter = MathF.Min(first, second);
        exit = MathF.Max(first, second);
        return true;
    }

    private void ApplySlow(UnitId target, float percent, float duration)
    {
        WarlockPlayerState? state = StateOfUnit(target.UniqueId);
        if (state == null) return;
        state.SlowPercent = MathF.Max(state.SlowPercent, percent);
        state.SlowUntil = _matchSeconds + duration;
    }

    private void CastAshLance(WarlockPlayerState state, Vector3 target, int level)
    {
        int slot = state.Slot;
        float[] damage = { 45f, 65f, 85f };
        float[] push = { 4f, 5f, 6f };
        Vector3 origin = state.Hero.Position;
        Vector3 aim = new(target.X - origin.X, 0f, target.Z - origin.Z);
        float aimDistance = aim.Length();
        if (aimDistance < 0.001f) return;

        Vector3 heading = aim / aimDistance;
        Vector3 end = origin + heading * MathF.Min(aimDistance, AshLanceRange);
        float flightSeconds = FlatDistance(origin, end) / AshLanceSpeed;

        if (flightSeconds < MinimumAshLanceFlightSeconds)
        {
            // Aimed at something already at the caster's feet, the lance lands before it can be seen flying. The band it
            // crossed is still shown for the one moment it took, so the hit is never damage from nowhere.
            DrawLineTelegraph(origin, end, AshLanceBandHalfWidth * 2f, MinimumAshLanceFlightSeconds, CollapseColor);
            ResolveAshLance(state, level, origin, end, damage, push);
            _api.SpawnGroundShockwave(end, heading, 10f, 16f, 0.35f, CollapseColor);
            return;
        }

        DrawLineTelegraph(origin, end, AshLanceBandHalfWidth * 2f, flightSeconds, CollapseColor);
        _api.SpawnProjectile("weapon/fire_lance", origin, end, AshLanceSpeed);
        Schedule(flightSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            ResolveAshLance(caster, level, origin, end, damage, push);
            _api.SpawnGroundShockwave(end, heading, 12f, 18f, 0.45f, CollapseColor);
        });
    }

    private void ResolveAshLance(WarlockPlayerState caster, int level, Vector3 origin, Vector3 end, float[] damage, float[] push)
    {
        float verticalReach = _arenaHeightRange + AshLanceVerticalAllowance;
        float searchRadius = MathF.Sqrt(AshLanceRange * AshLanceRange + verticalReach * verticalReach) + AshLanceBandHalfWidth;

        foreach (UnitId unit in _api.GetUnitsInRadius(origin, searchRadius))
        {
            if (!unit.IsValid || unit.IsDead) continue;
            WarlockPlayerState? other = StateOfUnit(unit.UniqueId);
            if (other == null || other.Eliminated || other.Slot == caster.Slot) continue;
            if (!AshLanceReaches(origin, end, unit.Position)) continue;

            DealAbilityDamage(caster, unit, damage[level - 1]);
            ApplyKnockback(caster, unit, origin, push[level - 1], level);
            _api.SpawnTargetIndicator(unit.Position, CollapseColor);
        }
    }

    private static bool AshLanceReaches(Vector3 origin, Vector3 end, Vector3 point)
    {
        Vector2 axis = new(end.X - origin.X, end.Z - origin.Z);
        Vector2 offset = new(point.X - origin.X, point.Z - origin.Z);
        float length = axis.Length();

        if (length < 0.001f) return offset.Length() <= AshLanceBandHalfWidth;

        Vector2 heading = axis / length;
        float along = Vector2.Dot(offset, heading);
        if (along < 0f || along > length) return false;

        float across = MathF.Abs(offset.X * heading.Y - offset.Y * heading.X);
        return across <= AshLanceBandHalfWidth;
    }

    private void CastHookOfSlag(WarlockPlayerState state, Vector3 target, int level)
    {
        UnitId enemy = FirstEnemyInLine(state, state.Hero.Position, target - state.Hero.Position, 12f, 1.4f);
        if (!enemy.IsValid) return;
        int slot = state.Slot;
        float[] damage = { 30f, 45f, 60f };
        float[] pull = { 6f, 7f, 8f };
        DrawLineTelegraph(state.Hero.Position, enemy.Position, 1.6f, HookTelegraphSeconds, CollapseColor);
        Schedule(HookTelegraphSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            if (!enemy.IsValid || enemy.IsDead) return;
            DealAbilityDamage(caster, enemy, damage[level - 1]);
            _api.DrawLineOnTerrain(
                new Vector2(caster.Hero.Position.X, caster.Hero.Position.Z),
                new Vector2(enemy.Position.X, enemy.Position.Z),
                CollapseColor, 0.35f, 0.45f);
            _api.SpawnExpandingBurstSphere(enemy.Position, 1.4f, 12f, 0.3f, CollapseColor);
            PullToward(enemy, caster.Hero.Position, pull[level - 1]);
            _api.SpawnGroundShockwave(caster.Hero.Position, Normalize(enemy.Position - caster.Hero.Position), 12f, 18f, 0.45f, CollapseColor);
            _api.SpawnTargetIndicator(enemy.Position, CollapseColor);
        });
    }

    private void PullToward(UnitId enemy, Vector3 destination, float distance)
    {
        if (!enemy.IsValid || enemy.IsDead) return;

        // A pull towards the caster is a push away from him with a negative distance. It still stops short of a wall,
        // which is what this did before; it now draws a body travelling instead of one blinking.
        Vector3 toward = Normalize(destination - enemy.Position);
        float travelled = DistanceBeforeWall(enemy.Position, toward, distance);
        PushBody(enemy, destination, -travelled, 0.3f);
    }

    private void CastEmberstep(WarlockPlayerState state, Vector3 target, int level)
    {
        Vector3 direction = Normalize(target - state.Hero.Position);
        Vector3 origin = state.Hero.Position;
        Vector3 destination = origin + direction * 6.5f;
        Vector3 point = origin;
        for (int sample = 1; sample <= 8; sample++)
        {
            Vector3 candidate = origin + direction * (6.5f * sample / 8f);
            if (!_api.IsPointPassable(candidate.X, candidate.Z, PathingFlags.Ground)) break;
            point = candidate;
        }

        _api.TeleportUnit(state.Hero, point);
        float[] damage = { 12f, 18f, 24f };
        foreach (UnitId enemy in EnemiesInRadius(point, 4f, state.Slot))
            DealAbilityDamage(state, enemy, damage[level - 1]);

        // The scorched ground is the 4 m where the step lands, not the point it left: the ring is drawn where the
        // damage is dealt, and the takeoff gets a small mark instead of a blast it never had.
        _api.SpawnExpandingBurstSphere(origin, 1.2f, 12f, 0.3f, CollapseColor);
        _api.SpawnExpandingGroundRing(point, 4f, 18f, 0.35f, CollapseColor);
        _api.SpawnExpandingBurstSphere(point, 1.2f, 12f, 0.3f, CollapseColor);
        _api.SpawnTargetIndicator(point, CollapseColor);
    }

    private void CastQuakePalm(WarlockPlayerState state, Vector3 target, int level)
    {
        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);
        Vector3 direction = Normalize(center - state.Hero.Position);
        float[] damage = { 35f, 50f, 65f };
        float[] push = { 7f, 9f, 11f };

        foreach (UnitId enemy in EnemiesInRadius(center, QuakePalmRadius, state.Slot))
        {
            DealAbilityDamage(state, enemy, damage[level - 1]);
            ApplyKnockback(state, enemy, center, push[level - 1], level);
        }

        // The wave bursts where it was aimed, and the shockwave spreads across the ground it covers.
        _api.SpawnExpandingGroundRing(center, QuakePalmRadius, 14f, 0.4f, CollapseColor);
        _api.SpawnGroundShockwave(center, direction, QuakePalmRadius, 14f, 0.4f, CollapseColor);
    }

    private void CastSlagBloom(WarlockPlayerState state, Vector3 target, int level)
    {
        int slot = state.Slot;
        float[] damage = { 50f, 70f, 90f };
        float[] push = { 6f, 7f, 8f };

        // The bloom lands on the aim point after a delay, so the circle it will land on is shown for that whole delay.
        // Without it the damage arrived on ground nobody had been warned about.
        DrawCircleTelegraph(target, SlagBloomRadius, SlagBloomDelaySeconds, CollapseColor);
        Schedule(SlagBloomDelaySeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            _api.SpawnExpandingGroundRing(target, SlagBloomRadius, 20f, 0.35f, CollapseColor);
            _api.SpawnExpandingBurstSphere(target, 1f, SlagBloomRadius, 0.5f, null);
            PlaySound(SlagBloomSound, target);
            foreach (UnitId enemy in EnemiesInRadius(target, SlagBloomRadius, slot))
            {
                DealAbilityDamage(caster, enemy, damage[level - 1]);
                ApplyKnockback(caster, enemy, target, push[level - 1], level);
            }
        });
    }

    private void CastAnvilFist(WarlockPlayerState state, Vector3 target, int level)
    {
        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);
        float[] damage = { 55f, 80f, 105f };
        float[] push = { 9f, 11f, 13f };

        foreach (UnitId enemy in EnemiesInRadius(center, AnvilFistRadius, state.Slot))
        {
            DealAbilityDamage(state, enemy, damage[level - 1]);
            ApplyKnockback(state, enemy, center, push[level - 1], level);
        }

        // The fist lands where it was aimed and hits everything around that point. The ring shows the ground it covers
        // and a burst of the same radius is drawn over it to show the sphere the punch really fills.
        _api.SpawnExpandingGroundRing(center, AnvilFistRadius, 18f, 0.35f, CollapseColor);
        _api.SpawnExpandingBurstSphere(center, AnvilFistRadius, 20f, 0.4f, CollapseColor);
    }

    private void CastSlagRampart(WarlockPlayerState state, string spellId, Vector3 target, int level, Vector3 confirmedAimDirection)
    {
        Vector3 origin = state.Hero.Position;
        float flatDistance = FlatDistance(origin, target);
        if (flatDistance < RampartMinimumDistance)
        {
            RejectRampart(state, spellId, "Aim further away to raise the rampart.");
            return;
        }

        float distance = MathF.Min(flatDistance, RampartCastDistance);
        Vector3 direction = new((target.X - origin.X) / flatDistance, 0f, (target.Z - origin.Z) / flatDistance);
        Vector3 center = new(origin.X + direction.X * distance, origin.Y, origin.Z + direction.Z * distance);

        // A cast ordered from further than the reach walks first, and the wall is raised from wherever the caster is
        // standing by then. The aim direction the order was given with is frozen so the wall keeps the orientation the
        // player confirmed even if the walk carried the caster off that line.
        Vector3 facing = confirmedAimDirection.LengthSquared() > 0.0001f ? confirmedAimDirection : direction;
        Vector3 perpendicular = new(-facing.Z, 0f, facing.X);
        float wallYaw = MathF.Atan2(perpendicular.X, perpendicular.Z) * (180f / MathF.PI);

        int playerWalls = 0;
        foreach (WallState wall in _walls)
            if (wall.Slot == state.Slot) playerWalls++;

        if (playerWalls >= MaxWallsPerPlayer || _walls.Count >= MaxWallsGlobal)
        {
            RejectRampart(state, spellId, "Too many ramparts are standing.");
            return;
        }

        if (!TryRaiseRampart(state, center, wallYaw, level))
            RejectRampart(state, spellId, "The rampart could not hold the ground.");
    }

    private bool TryRaiseRampart(WarlockPlayerState state, Vector3 center, float wallYaw, int level)
    {
        Vector3[] footprint = WallFootprintSamples(center, RampartHalfLength, RampartHalfWidth, wallYaw, 0f);
        if (!WallFootprintIsOpen(center, wallYaw, footprint)) return false;

        int obstacleHandle = _api.AddRouteObstacle(center.X, center.Z, RampartHalfLength, RampartHalfWidth, wallYaw, PathingFlags.Ground);
        if (obstacleHandle == 0) return false;

        WallAxes(wallYaw, out _, out Vector3 widthAxis);
        float duration = RampartDuration(level);
        Vector3 vfxSize = new(RampartHalfWidth * 2f, RampartHeight, RampartHalfLength * 2f);

        // The wall is drawn from the world effect while it has one. If the effect pool is full the wall still holds the
        // ground and the footprint outline is redrawn for as long as it stands.
        int vfxHandle = _api.SpawnWorldVfx("warlock/rampart_wall", center, vfxSize, wallYaw, 0f);

        WallState rampart = new WallState
        {
            Center = center,
            HalfLength = RampartHalfLength,
            HalfWidth = RampartHalfWidth,
            FootprintHalfLength = RampartHalfLength,
            FootprintHalfWidth = RampartHalfWidth,
            YawDegrees = wallYaw,
            ExpiresAt = _matchSeconds + duration,
            Slot = state.Slot,
            VfxHandle = vfxHandle,
            ObstacleHandle = obstacleHandle
        };
        _walls.Add(rampart);

        foreach (UnitId unit in _api.GetUnitsInRadius(center, RampartHalfLength + RampartHalfWidth + PushBodyRadius))
            JoltBody(unit, rampart);

        DrawWallFootprint(center, wallYaw);
        _api.SpawnGroundShockwave(center, widthAxis, 6f, 10f, 0.6f, CollapseColor);
        _api.SendMessageToPlayer(state.Slot, $"Slag Rampart is up for {duration:0.#} seconds.");
        return true;
    }

    private void DrawWallFootprint(Vector3 center, float yawDegrees)
    {
        WallAxes(yawDegrees, out Vector3 lengthAxis, out Vector3 widthAxis);
        Vector3 corner = center - lengthAxis * RampartHalfLength - widthAxis * RampartHalfWidth;
        Vector3 alongLength = lengthAxis * (RampartHalfLength * 2f);
        Vector3 alongWidth = widthAxis * (RampartHalfWidth * 2f);

        Vector2 first = new(corner.X, corner.Z);
        Vector2 second = new(corner.X + alongLength.X, corner.Z + alongLength.Z);
        Vector2 third = new(second.X + alongWidth.X, second.Y + alongWidth.Z);
        Vector2 fourth = new(first.X + alongWidth.X, first.Y + alongWidth.Z);

        // The ground the wall claims is outlined for the moment it appears, in the same place and turn the preview
        // showed, so a wall raised after a walk is seen to land on the footprint the player confirmed.
        _api.DrawLineOnTerrain(first, second, CollapseColor, WallFootprintSeconds, WallFootprintLineWidth);
        _api.DrawLineOnTerrain(second, third, CollapseColor, WallFootprintSeconds, WallFootprintLineWidth);
        _api.DrawLineOnTerrain(third, fourth, CollapseColor, WallFootprintSeconds, WallFootprintLineWidth);
        _api.DrawLineOnTerrain(fourth, first, CollapseColor, WallFootprintSeconds, WallFootprintLineWidth);
    }

    private void RejectRampart(WarlockPlayerState state, string spellId, string message)
    {
        _api.SendMessageToPlayer(state.Slot, message);
        RefundCastMana(state, spellId);
        RefundCastCooldown(state, spellId);
    }

    private void RefundCastMana(WarlockPlayerState state, string spellId)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        float cost = ManaCostOfAbility(state, spellId);
        if (cost <= 0f) return;

        _api.SetUnitMana(state.Hero, MathF.Min(state.Hero.MaxMana, state.Hero.Mana + cost));
    }

    private void RefundCastCooldown(WarlockPlayerState state, string spellId)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;
        _api.SetAbilityCooldown(state.Hero, spellId, 0f);
    }

    private bool WallFootprintIsOpen(Vector3 center, float yawDegrees, Vector3[] samples)
    {
        foreach (Vector3 sample in samples)
            if (!_api.IsPointPassable(sample.X, sample.Z, PathingFlags.Ground)) return false;

        WallAxes(yawDegrees, out Vector3 lengthAxis, out Vector3 widthAxis);
        foreach (WallState wall in _walls)
        {
            WallFrame(wall, out Vector2 wallLength, out Vector2 wallWidth);
            Vector2 offset = new(wall.Center.X - center.X, wall.Center.Z - center.Z);
            if (RectsSeparated(lengthAxis, widthAxis, offset, wallLength, wallWidth, wall)) continue;
            return false;
        }

        return true;
    }

    private static bool RectsSeparated(Vector3 lengthAxis, Vector3 widthAxis, Vector2 centerOffset, Vector2 wallLength, Vector2 wallWidth, WallState wall)
    {
        Vector2 candidateLength = new(lengthAxis.X, lengthAxis.Z);
        Vector2 candidateWidth = new(widthAxis.X, widthAxis.Z);

        return SeparatedOnAxis(candidateLength, centerOffset, candidateLength, candidateWidth, wallLength, wallWidth, wall)
            || SeparatedOnAxis(candidateWidth, centerOffset, candidateLength, candidateWidth, wallLength, wallWidth, wall)
            || SeparatedOnAxis(wallLength, centerOffset, candidateLength, candidateWidth, wallLength, wallWidth, wall)
            || SeparatedOnAxis(wallWidth, centerOffset, candidateLength, candidateWidth, wallLength, wallWidth, wall);
    }

    private static bool SeparatedOnAxis(Vector2 axis, Vector2 centerOffset, Vector2 candidateLength, Vector2 candidateWidth, Vector2 wallLength, Vector2 wallWidth, WallState wall)
    {
        float candidateRadius = RampartHalfLength * MathF.Abs(Vector2.Dot(candidateLength, axis)) + RampartHalfWidth * MathF.Abs(Vector2.Dot(candidateWidth, axis));
        float wallRadius = wall.FootprintHalfLength * MathF.Abs(Vector2.Dot(wallLength, axis)) + wall.FootprintHalfWidth * MathF.Abs(Vector2.Dot(wallWidth, axis));
        return MathF.Abs(Vector2.Dot(centerOffset, axis)) > candidateRadius + wallRadius;
    }

    private static Vector3[] WallFootprintSamples(Vector3 center, float halfLength, float halfWidth, float yawDegrees, float extra)
    {
        WallAxes(yawDegrees, out Vector3 lengthAxis, out Vector3 widthAxis);
        float outerLength = halfLength + extra;
        float outerWidth = halfWidth + extra;
        int alongSteps = Math.Max(1, (int)MathF.Ceiling(outerLength * 2f / FootprintSampleStep));
        int acrossSteps = Math.Max(1, (int)MathF.Ceiling(outerWidth * 2f / FootprintSampleStep));

        Vector3[] samples = new Vector3[(alongSteps + 1) * (acrossSteps + 1)];
        int index = 0;
        for (int along = 0; along <= alongSteps; along++)
        {
            float alongOffset = -outerLength + outerLength * 2f * along / alongSteps;
            for (int across = 0; across <= acrossSteps; across++)
            {
                float acrossOffset = -outerWidth + outerWidth * 2f * across / acrossSteps;
                samples[index++] = center + lengthAxis * alongOffset + widthAxis * acrossOffset;
            }
        }

        return samples;
    }

    private static void WallAxes(float yawDegrees, out Vector3 lengthAxis, out Vector3 widthAxis)
    {
        float yawRadians = yawDegrees * (MathF.PI / 180f);
        lengthAxis = new Vector3(MathF.Sin(yawRadians), 0f, MathF.Cos(yawRadians));
        widthAxis = new Vector3(MathF.Cos(yawRadians), 0f, -MathF.Sin(yawRadians));
    }

    private static float RampartDuration(int level) => level switch
    {
        <= 1 => 12f,
        2 => 14f,
        _ => 16f
    };

    private void CastCinderChain(WarlockPlayerState state, Vector3 target, int level)
    {
        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);
        float[] damage = { 25f, 35f, 45f };
        foreach (UnitId enemy in EnemiesInRadius(center, CinderChainRadius, state.Slot))
        {
            DealAbilityDamage(state, enemy, damage[level - 1]);
            // A link is drawn from the caster to each body before it is dragged, so a pull that moves someone from
            // outside the ring is seen to have been a chain rather than a body sliding in for no reason.
            _api.SpawnChainBeam(
                "chain", new[] { state.Hero.Position, enemy.Position }, 0.04f, 0, 0.3f, 0.3f, CollapseColor);
            PullToward(enemy, center, 3f);
            ApplySlow(enemy, 0.3f, 2f);
        }

        _api.SpawnExpandingGroundRing(center, CinderChainRadius, 12f, 0.45f, CollapseColor);
    }

    private void CastVentRide(WarlockPlayerState state, Vector3 target, int level)
    {
        float[] damage = { 40f, 55f, 70f };
        Vector3 origin = state.Hero.Position;
        Vector3 aim = new(target.X - origin.X, 0f, target.Z - origin.Z);
        float aimDistance = aim.Length();
        Vector3 direction = aimDistance > 0.001f ? aim / aimDistance : new Vector3(0f, 0f, 1f);
        float distance = MathF.Min(aimDistance, CastRangeFor("cinder_vent_ride"));

        // The leap lands on the aimed point within its range. If that ground is blocked, it stops at the last passable
        // step before it, so the landing never drifts away from what the aim preview showed.
        Vector3 exit = origin;
        for (float probe = distance; probe > 0.2f; probe -= 0.5f)
        {
            Vector3 candidate = origin + direction * probe;
            if (!_api.IsPointPassable(candidate.X, candidate.Z, PathingFlags.Ground)) continue;
            exit = candidate;
            break;
        }

        _api.TeleportUnit(state.Hero, exit);
        foreach (UnitId enemy in EnemiesInRadius(exit, 3f, state.Slot))
            DealAbilityDamage(state, enemy, damage[level - 1]);
        _api.SpawnExpandingBurstSphere(origin, 1.2f, 12f, 0.3f, CollapseColor);
        _api.SpawnExpandingGroundRing(exit, 2.5f, 8f, 0.4f, CollapseColor);
        _api.SpawnExpandingBurstSphere(exit, 3f, 12f, 0.5f, CollapseColor);
    }

    private void CastCinderMend(WarlockPlayerState state, Vector3 target, int level)
    {
        float[] heal = { 0.12f, 0.16f, 0.2f };
        _api.HealUnit(state.Hero, state.Hero.MaxHealth * heal[level - 1]);

        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);
        float[] damage = { 25f, 40f, 55f };
        foreach (UnitId enemy in EnemiesInRadius(center, 4f, state.Slot))
            DealAbilityDamage(state, enemy, damage[level - 1]);
        _api.SpawnExpandingGroundRing(center, 4f, 8f, 0.6f, HealColor);
    }

    private void CastAshVeil(WarlockPlayerState state)
    {
        state.VeilUntil = _matchSeconds + AshVeilSeconds;
        ApplyHeroStats(state.Slot, true);
        _api.SpawnExpandingGroundRing(state.Hero.Position, 2.5f, 6f, 0.5f, ShieldColor);
        // The veil is worn, not left on the ground: the aura follows the caster and is taken off the moment the veil ends,
        // so any player looking at them sees the state without having them selected.
        SyncHeroAuras(state);
    }

    private void CastMoltenPlate(WarlockPlayerState state, int level)
    {
        float[] shield = { 100f, 150f, 200f };
        state.ShieldAmount = shield[level - 1];
        state.ShieldReflect = 10f + (level - 1) * 5f;
        state.ShieldUntil = _matchSeconds + MoltenPlateSeconds;
        ApplyHeroStats(state.Slot, true);
        _api.SpawnExpandingGroundRing(state.Hero.Position, 3f, 7f, 0.55f, ShieldColor);
        SyncHeroAuras(state);
    }

    private void CastGraveAnchor(WarlockPlayerState state)
    {
        state.AnchorActive = true;
        state.AnchorPosition = state.Hero.Position;
        state.AnchorUntil = _matchSeconds + GraveAnchorSeconds;
        _api.SpawnExpandingGroundRing(state.AnchorPosition, 2f, 6f, 0.8f, ShieldColor);
        // The anchor is a place the ward pulls the caster back to, so it is marked where it stands and taken down with the
        // ward, whether the ward runs out or is spent pulling them out of the lava.
        ShowAnchorMark(state);
        _api.SendMessageToPlayer(state.Slot, "Grave Anchor is set for 6 seconds.");
    }

    private void CastSearingBrand(WarlockPlayerState state, Vector3 target, int level)
    {
        UnitId enemy = FirstEnemyInLine(state, state.Hero.Position, target - state.Hero.Position, 10f, 3.5f);
        if (!enemy.IsValid) return;
        int slot = state.Slot;
        float[] damage = { 35f, 50f, 65f };
        DrawLineTelegraph(state.Hero.Position, enemy.Position, 3.5f, BrandTelegraphSeconds, CollapseColor);
        Schedule(BrandTelegraphSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            if (!enemy.IsValid || enemy.IsDead) return;
            DealAbilityDamage(caster, enemy, damage[level - 1]);
            ApplySlow(enemy, 0.4f, 2.5f);
            _api.SpawnGroundShockwave(caster.Hero.Position, Normalize(enemy.Position - caster.Hero.Position), 10f, 16f, 0.45f, CollapseColor);
            _api.SpawnTargetIndicator(enemy.Position, CollapseColor);
        });
    }

    private void CastEmberRecall(WarlockPlayerState state)
    {
        if (state.BeaconActive && _matchSeconds <= state.BeaconUntil)
        {
            state.BeaconActive = false;
            ClearBeaconMark(state);
            Vector3 landing = StepOutOfWalls(state.Beacon);
            _api.TeleportUnit(state.Hero, landing);
            _api.SpawnExpandingGroundRing(landing, 2f, 6f, 0.6f, ShieldColor);
            if (Vector3.DistanceSquared(landing, state.Beacon) > 0.0001f)
                _api.CreateFloatingText("Recall blocked", landing + new Vector3(0f, 2.4f, 0f), ShieldColor, 1.2f);
            return;
        }

        state.Beacon = state.Hero.Position;
        state.BeaconUntil = _matchSeconds + EmberRecallSeconds;
        state.BeaconActive = true;
        // The beacon is a place on the ground, so it is marked as one for as long as it can be returned to, and taken down
        // on the return itself so no mark is left behind.
        ShowBeaconMark(state);
        _api.SendMessageToPlayer(state.Slot, "Ember Recall beacon set. Cast again to return.");
    }

    private void CastAnvilFromHeaven(WarlockPlayerState state, Vector3 target, int level)
    {
        int slot = state.Slot;
        float[] damage = { 90f, 130f, 170f };
        float[] push = { 12f, 15f, 18f };
        _api.SpawnTargetIndicator(target, new Vector3(5f, 0f, 5f));
        DrawCircleTelegraph(target, AnvilCrushRadius, AnvilCrushSeconds, CollapseColor);
        // The circle says which ground will be hit; a column standing on it for the whole wind-up says the hit is coming
        // from above, which is the one thing the flat circle could not state about an anvil dropped from the sky.
        _api.SpawnWorldVfx(AnvilFallVfxId, target, AnvilFallExtents, 0f, AnvilCrushSeconds);
        Schedule(AnvilCrushSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            _api.SpawnExpandingGroundRing(target, AnvilCrushRadius, 24f, 0.45f, CollapseColor);
            _api.SpawnExpandingBurstSphere(target, 1.5f, 5f, 0.7f, null);
            PlaySound(AnvilFromHeavenSound, target);
            foreach (UnitId enemy in EnemiesInRadius(target, 5f, slot))
            {
                DealAbilityDamage(caster, enemy, damage[level - 1]);
                ApplyKnockback(caster, enemy, target, push[level - 1], level);
            }
        });
    }

    private void CastSlagTide(WarlockPlayerState state, Vector3 target, int level)
    {
        int slot = state.Slot;
        float[] damage = { 70f, 100f, 130f };
        float[] push = { 7f, 9f, 11f };
        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);

        DrawCircleTelegraph(center, SlagTideRadius, SlagTideTelegraphSeconds, CollapseColor);
        Schedule(SlagTideTelegraphSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;

            foreach (UnitId enemy in EnemiesInRadius(center, SlagTideRadius, slot))
            {
                DealAbilityDamage(caster, enemy, damage[level - 1]);
                ApplyKnockback(caster, enemy, center, push[level - 1], level);
            }

            // The ring is the 9 m the tide actually hit. At 1.5 m a second it covered barely a fifth of that before it
            // faded, so the ground that burned looked smaller than the ground that was drawn for the warning.
            _api.SpawnExpandingGroundRing(center, SlagTideRadius, 30f, 0.5f, CollapseColor);
        });
    }

    private void CastPitAnswers(WarlockPlayerState state, int level)
    {
        UnitId enemy = NearestEnemy(state, 12f);
        if (!enemy.IsValid) return;

        Vector3 self = state.Hero.Position;
        Vector3 enemyPosition = enemy.Position;
        Vector3 heroLanding = StepOutOfWalls(enemyPosition);
        Vector3 enemyLanding = StepOutOfWalls(self);
        _api.TeleportUnit(state.Hero, heroLanding);
        _api.TeleportUnit(enemy, enemyLanding);
        // Both bodies are marked where they arrive. One burst at the point the caster left described a swap that had
        // already happened, and left the two places the fight continues from unmarked.
        _api.SpawnExpandingBurstSphere(heroLanding, 2.4f, 12f, 0.45f, CollapseColor);
        _api.SpawnExpandingBurstSphere(enemyLanding, 2.4f, 12f, 0.45f, CollapseColor);
        _api.SpawnTargetIndicator(heroLanding, CollapseColor);
        if (Vector3.DistanceSquared(heroLanding, enemyPosition) > 0.0001f || Vector3.DistanceSquared(enemyLanding, self) > 0.0001f)
            _api.CreateFloatingText("Swap blocked", heroLanding + new Vector3(0f, 2.4f, 0f), ShieldColor, 1.2f);
        _api.StunUnit(enemy, 0.3f);
        float[] damage = { 40f, 60f, 80f };
        DealAbilityDamage(state, enemy, damage[level - 1]);
        _api.SpawnExpandingBurstSphere(self, 3f, 12f, 0.5f, CollapseColor);
    }

    private void CastColossus(WarlockPlayerState state)
    {
        state.ColossusUntil = _matchSeconds + 8f;
        ApplyHeroStats(state.Slot, true);
        _api.SpawnExpandingBurstSphere(state.Hero.Position, 4f, 10f, 0.6f, CollapseColor);
        _api.SendMessageToPlayer(state.Slot, "Colossus of Slag: bigger, heavier, harder to move.");
    }

    private void CastCalderaBreak(WarlockPlayerState state, Vector3 target, int level)
    {
        int slot = state.Slot;
        float[] damage = { 100f, 140f, 180f };
        float[] push = { 11f, 13f, 15f };
        Vector3 center = new(target.X, state.Hero.Position.Y, target.Z);

        // The caster marks the ground from where he stands, and the ring is drawn for the whole wind-up so the delay
        // reads as a caldera about to open instead of a second and a half of nothing.
        DrawCircleTelegraph(center, CalderaRadius, CalderaWindupSeconds, CollapseColor);

        Schedule(CalderaWindupSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;
            // The ring reaches the 8 m that was hit. It used to fade out about two metres from the centre, so the blast
            // looked smaller than the ground it actually covered.
            _api.SpawnExpandingGroundRing(center, CalderaRadius, 26f, 0.5f, CollapseColor);
            foreach (UnitId enemy in EnemiesInRadius(center, CalderaRadius, slot))
            {
                DealAbilityDamage(caster, enemy, damage[level - 1]);
                ApplyKnockback(caster, enemy, center, push[level - 1], level);
            }
        });
    }

    private const float EmberShoveRadius = 3.4f;
    private const float EmberShoveTelegraphSeconds = 0.9f;
    private const float EmberShovePush = 10f;
    private const int ShoveRingSegments = 20;
    private const float ShoveRingWidth = 0.35f;

    private void CastEmberShove(WarlockPlayerState state, Vector3 target)
    {
        Vector3 origin = state.Hero.Position;
        Vector3 point = new(target.X, origin.Y, target.Z);
        int slot = state.Slot;

        _api.SpawnTargetIndicator(point, CollapseColor);
        _api.SpawnExpandingGroundRing(
            point, EmberShoveRadius, EmberShoveRadius / EmberShoveTelegraphSeconds, EmberShoveTelegraphSeconds, CollapseColor);
        DrawShoveCircle(point, EmberShoveTelegraphSeconds);
        _api.CreateFloatingText("Ember Shove", point + new Vector3(0f, 2.4f, 0f), CollapseColor, 1.2f);

        Schedule(EmberShoveTelegraphSeconds, () =>
        {
            WarlockPlayerState? caster = StateOf(slot);
            if (caster == null || caster.Eliminated) return;

            _api.SpawnGroundShockwave(point, Normalize(point - origin), EmberShoveRadius, 16f, 0.45f, CollapseColor);
            _api.SpawnExpandingBurstSphere(point, EmberShoveRadius + 0.6f, 16f, 0.4f, CollapseColor);
            PlaySound(EmberShoveSound, point);

            foreach (UnitId enemy in EnemiesInRadius(point, EmberShoveRadius, slot))
            {
                ApplyKnockback(caster, enemy, origin, EmberShovePush, 1);
            }
        });
    }

    private void SyncHeroAuras(WarlockPlayerState state)
    {
        bool veilActive = state.VeilUntil > 0f && _matchSeconds <= state.VeilUntil;
        bool plateActive = state.ShieldAmount > 0f && _matchSeconds <= state.ShieldUntil;
        if (veilActive == state.VeilAura && plateActive == state.PlateAura) return;

        state.VeilAura = veilActive;
        state.PlateAura = plateActive;
        ApplyHeroAuraState(state, veilActive, plateActive);

        // An attachment request travels as a moment rather than as state, so it is stated a second time while the same
        // two flags still hold: a screen that missed the first copy still shows the state, and a repeated statement of
        // the same state replaces it instead of stacking a second aura on the same socket.
        int slot = state.Slot;
        Schedule(AuraRestateSeconds, () => RestateHeroAuras(slot, veilActive, plateActive), slot);
    }

    private void RestateHeroAuras(int slot, bool veilActive, bool plateActive)
    {
        WarlockPlayerState? state = StateOf(slot);
        if (state == null || state.VeilAura != veilActive || state.PlateAura != plateActive) return;

        ApplyHeroAuraState(state, veilActive, plateActive);
    }

    private void ApplyHeroAuraState(WarlockPlayerState state, bool veilActive, bool plateActive)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        _api.AttachPersistentAura(state.Hero, "none");
        if (veilActive) _api.AttachPersistentAura(state.Hero, AshVeilVfxId);
        if (plateActive) _api.AttachPersistentAura(state.Hero, MoltenPlateVfxId);
        if (state.HasPassive(PassiveCinderAura)) _api.AttachPersistentAura(state.Hero, VfxIds.CinderAura);
        if (state.HasPassive(PassiveLastEmber)) _api.AttachPersistentAura(state.Hero, VfxIds.LastEmber);
    }

    private void ShowAnchorMark(WarlockPlayerState state)
    {
        ClearAnchorMark(state);
        if (!state.Hero.IsValid) return;

        state.AnchorMark = _api.SpawnWorldVfx(GraveAnchorVfxId, state.AnchorPosition, AnchorMarkExtents, 0f, 0f);
    }

    private void ClearAnchorMark(WarlockPlayerState state)
    {
        if (state.AnchorMark <= 0) return;

        _api.DestroyWorldVfx(state.AnchorMark);
        state.AnchorMark = 0;
    }

    private void ShowBeaconMark(WarlockPlayerState state)
    {
        ClearBeaconMark(state);
        if (!state.Hero.IsValid) return;

        state.BeaconMark = _api.SpawnWorldVfx(EmberBeaconVfxId, state.Beacon, BeaconMarkExtents, 0f, 0f);
    }

    private void ClearBeaconMark(WarlockPlayerState state)
    {
        if (state.BeaconMark <= 0) return;

        _api.DestroyWorldVfx(state.BeaconMark);
        state.BeaconMark = 0;
    }

    private void DrawShoveCircle(Vector3 center, float duration) =>
        DrawGroundCircle(center, EmberShoveRadius, CollapseColor, duration, ShoveRingWidth, ShoveRingSegments);

    private void DrawGroundCircle(Vector3 center, float radius, Vector3 color, float duration, float width, int segments)
    {
        for (int index = 0; index < segments; index++)
        {
            float startAngle = MathF.Tau * index / segments;
            float endAngle = MathF.Tau * (index + 1) / segments;
            Vector2 start = new(
                center.X + MathF.Cos(startAngle) * radius,
                center.Z + MathF.Sin(startAngle) * radius);
            Vector2 end = new(
                center.X + MathF.Cos(endAngle) * radius,
                center.Z + MathF.Sin(endAngle) * radius);
            _api.DrawLineOnTerrain(start, end, color, duration, width);
        }
    }

    private const float PendingCastTimeoutSeconds = 4f;

    private static readonly Vector3 HealColor = new(0.35f, 1f, 0.45f);
    private static readonly Vector3 ShieldColor = new(0.45f, 0.7f, 1f);
    private static readonly Vector3 CastColor = new(1f, 0.78f, 0.4f);
    private static readonly Vector3 DamageColor = new(1f, 0.4f, 0.3f);

    private readonly List<PendingCast> _pendingCasts = new();

    private class PendingCast
    {
        public int Slot;
        public string SpellId = string.Empty;
        public string AbilityId = string.Empty;
        public Vector3 Target;
        public Vector3 AimDirection;
        public float Range;
        public float ExpiresAt;
    }

    private static float CastRangeFor(string abilityId) => abilityId switch
    {
        "cinder_ash_lance" => 12f,
        "cinder_hook_of_slag" => 12f,
        "cinder_emberstep" => 9f,
        "cinder_quake_palm" => 10f,
        "cinder_slag_bloom" => 10f,
        "cinder_anvil_fist" => 9f,
        "cinder_slag_rampart" => 10f,
        "cinder_cinder_chain" => 10f,
        "cinder_vent_ride" => 9f,
        "cinder_cinder_mend" => 9f,
        "cinder_searing_brand" => 10f,
        "cinder_anvil_from_heaven" => 14f,
        "cinder_slag_tide" => 12f,
        "cinder_pit_answers" => 12f,
        "cinder_caldera_break" => 12f,
        "cinder_ember_shove" => 10f,
        _ => 0f
    };

    private static float FlatDistance(Vector3 left, Vector3 right)
    {
        float x = left.X - right.X;
        float z = left.Z - right.Z;
        return MathF.Sqrt(x * x + z * z);
    }

    private static string AbilityNameOf(string abilityId)
    {
        for (int slot = 0; slot < SlotAbilityIds.Length; slot++)
        {
            for (int option = 0; option < SlotAbilityIds[slot].Length; option++)
            {
                if (SlotAbilityIds[slot][option].EndsWith("/" + abilityId, StringComparison.OrdinalIgnoreCase))
                    return SlotAbilityNames[slot * SlotOptionCount + option];
            }
        }

        return abilityId;
    }

    private float ManaCostOfAbility(WarlockPlayerState state, string spellId)
    {
        if (string.Equals(spellId, EmberShoveAbilityId, StringComparison.OrdinalIgnoreCase)) return EmberShoveManaCost;

        if (!TryFindAbility(state, spellId, out int slot, out int option)) return 0f;
        return ManaCostFor(slot, Math.Max(1, state.AbilityLevel[slot * SlotOptionCount + option]));
    }

    private void WalkIntoRange(WarlockPlayerState state, string spellId, string abilityId, Vector3 target, float range)
    {
        CancelPendingCast(state.Slot, true);
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        Vector3 origin = state.Hero.Position;
        Vector3 direction = Normalize(target - origin);
        float standOff = MathF.Max(1f, range * 0.7f);
        Vector3 stand = target - direction * standOff;
        stand.Y = origin.Y;

        if (!_api.IsPointPassable(stand.X, stand.Z, PathingFlags.Ground) || !InsidePlayArea(stand))
        {
            Vector3 reachable = origin;
            for (int sample = 1; sample <= 6; sample++)
            {
                Vector3 candidate = origin + (stand - origin) * (sample / 6f);
                if (!_api.IsPointPassable(candidate.X, candidate.Z, PathingFlags.Ground) || !InsidePlayArea(candidate)) break;
                reachable = candidate;
            }

            stand = reachable;
        }

        if (FlatDistance(stand, origin) < 0.5f)
        {
            _api.SendMessageToPlayer(state.Slot, $"{AbilityNameOf(abilityId)}: there is no ground to walk to.");
            return;
        }

        _api.IssueMoveOrder(state.Hero, stand);
        _pendingCasts.Add(new PendingCast
        {
            Slot = state.Slot,
            SpellId = spellId,
            AbilityId = abilityId,
            Target = target,
            AimDirection = direction,
            Range = range,
            ExpiresAt = _matchSeconds + PendingCastTimeoutSeconds
        });

        _api.SendMessageToPlayer(state.Slot, $"{AbilityNameOf(abilityId)}: moving into range.");
        _api.CreateFloatingText("Moving into range", state.Hero.Position + new Vector3(0f, 2.6f, 0f), CastColor, 1f);
    }

    private void TickPendingCasts()
    {
        for (int index = _pendingCasts.Count - 1; index >= 0; index--)
        {
            PendingCast pending = _pendingCasts[index];
            WarlockPlayerState? state = StateOf(pending.Slot);

            if (state == null || state.Eliminated || (_phase != WarlockPhase.Combat && _phase != WarlockPhase.Forge))
            {
                _pendingCasts.RemoveAt(index);
                continue;
            }

            if (!state.Hero.IsValid || state.Hero.IsDead || _matchSeconds >= pending.ExpiresAt)
            {
                _pendingCasts.RemoveAt(index);
                RefundPendingMana(pending, true);
                continue;
            }

            if (FlatDistance(state.Hero.Position, pending.Target) > pending.Range) continue;

            _pendingCasts.RemoveAt(index);
            CastFor(state, pending.SpellId, pending.AbilityId, pending.Target, pending.AimDirection);
        }
    }

    private void CancelPendingCast(int slot, bool refund)
    {
        for (int index = _pendingCasts.Count - 1; index >= 0; index--)
        {
            if (_pendingCasts[index].Slot != slot) continue;

            PendingCast pending = _pendingCasts[index];
            _pendingCasts.RemoveAt(index);
            if (refund) RefundPendingMana(pending, false);
        }
    }

    private void RefundPendingMana(PendingCast pending, bool announce)
    {
        WarlockPlayerState? state = StateOf(pending.Slot);
        if (state == null || !state.Hero.IsValid || state.Hero.IsDead) return;

        float cost = ManaCostOfAbility(state, pending.SpellId);
        if (cost <= 0f) return;

        _api.SetUnitMana(state.Hero, MathF.Min(state.Hero.MaxMana, state.Hero.Mana + cost));
        if (announce)
            _api.SendMessageToPlayer(pending.Slot, $"{AbilityNameOf(pending.AbilityId)}: the target stayed out of reach.");
    }
}
