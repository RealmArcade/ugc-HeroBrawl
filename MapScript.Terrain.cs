namespace Realm.Maps;

using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

public partial class MapScript
{
    private const string ArenaCoordinateName = "warlock_arena";
    private const float LavaMaskStep = 1f;
    private const float ArenaSpawnRadius = 30f;
    private const float VentRadius = 18f;
    private const float BoothPedestalRadius = 5f;
    private const float BoothPedestalScale = 0.85f;
    private const float BoothLabelOutward = 3.2f;
    private const float BoothLabelHeight = 2.4f;
    private const int BoothLabelFontSize = 26;

    private static readonly string[] BoothLabels =
    {
        "Q ABILITIES - 153g",
        "W ABILITIES - 160g",
        "E ABILITIES - 173g",
        "R ABILITIES - 200g",
        "PASSIVES - AUTO",
        "ITEMS"
    };

    private static readonly Vector3[] BoothLabelColors =
    {
        new(1f, 0.92f, 0.62f),
        new(1f, 0.7f, 0.32f),
        new(0.6f, 0.86f, 1f),
        new(1f, 0.48f, 0.32f),
        new(0.45f, 0.95f, 0.5f),
        new(0.86f, 0.72f, 1f)
    };

    private Coordinate _arenaCoordinate;
    private Vector3 _arenaCenter;
    private readonly Dictionary<int, Vector3> _forgeCenters = new();
    private readonly List<Vector3> _ventPositions = new();
    private bool[] _lavaMask = Array.Empty<bool>();
    private int _maskWidth;
    private int _maskHeight;

    private void InitializeTerrain()
    {
        _arenaCoordinate = RequireCoordinate(ArenaCoordinateName);
        _arenaCenter = _arenaCoordinate.Center;
        RequirePassable(_arenaCenter, "arena center");

        for (int slot = FirstPlayerSlot; slot <= LastPlayerSlot; slot++)
        {
            Coordinate forge = RequireCoordinate($"warlock_forge_{slot}");
            Vector3 center = forge.Center;
            RequirePassable(center, $"forge {slot} center");
            _forgeCenters[slot] = center;

            for (int pedestal = 0; pedestal < 6; pedestal++)
            {
                Vector3 point = _api.GetRingPosition(center, BoothPedestalRadius, pedestal, 6);
                RequirePassable(point, $"forge {slot} pedestal {pedestal + 1}");
            }
        }

        if (_api.GetSpawnAnchorCount() < LastPlayerSlot)
            Fail($"Warlock: terrain.json must declare {LastPlayerSlot} spawn anchors, but it declares {_api.GetSpawnAnchorCount()}.");

        for (int slot = FirstPlayerSlot; slot <= LastPlayerSlot; slot++)
        {
            Vector3 anchor = _api.GetSpawnAnchor(slot);
            RequirePassable(anchor, $"spawn anchor {slot}");
        }

        for (int index = 0; index < 4; index++)
        {
            float angle = MathF.PI / 4f + index * MathF.PI / 2f;
            Vector3 vent = new(
                _arenaCenter.X + MathF.Cos(angle) * VentRadius,
                _arenaCenter.Y,
                _arenaCenter.Z + MathF.Sin(angle) * VentRadius);
            RequirePassable(vent, $"vent {index + 1}");
            _ventPositions.Add(vent);
        }

        SampleLavaMask();
        MeasureArenaHeights();
        MeasureCollapseRadius();
        SpawnBooths();
    }

    private Coordinate RequireCoordinate(string name)
    {
        if (!_api.HasCoordinate(name))
            Fail($"Warlock: terrain.json is missing the coordinate '{name}'.");

        Coordinate coordinate = _api.GetCoordinate(name);
        if (coordinate.Max.X <= coordinate.Min.X || coordinate.Max.Z <= coordinate.Min.Z)
            Fail($"Warlock: coordinate '{name}' has no usable area.");

        return coordinate;
    }

    private void RequirePassable(Vector3 point, string label)
    {
        if (_api.IsPointPassable(point.X, point.Z, PathingFlags.Ground)) return;
        Fail($"Warlock: {label} at ({point.X:0.#}, {point.Z:0.#}) is over lava or blocked.");
    }

    private void MeasureArenaHeights()
    {
        _arenaHeightMin = float.MaxValue;
        _arenaHeightMax = float.MinValue;

        int minX = (int)MathF.Ceiling(_arenaCoordinate.Min.X);
        int maxX = (int)MathF.Floor(_arenaCoordinate.Max.X);
        int minZ = (int)MathF.Ceiling(_arenaCoordinate.Min.Z);
        int maxZ = (int)MathF.Floor(_arenaCoordinate.Max.Z);

        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float height = _api.GetTerrainHeight(x, z);
                if (height < _arenaHeightMin) _arenaHeightMin = height;
                if (height > _arenaHeightMax) _arenaHeightMax = height;
            }
        }

        _arenaHeightRange = MathF.Max(0f, _arenaHeightMax - _arenaHeightMin);
    }

    private void SampleLavaMask()
    {
        _maskMinX = _arenaCoordinate.Min.X;
        float maskMinZ = _arenaCoordinate.Min.Z;
        _maskWidth = (int)MathF.Floor((_arenaCoordinate.Max.X - _arenaCoordinate.Min.X) / LavaMaskStep);
        _maskHeight = (int)MathF.Floor((_arenaCoordinate.Max.Z - _arenaCoordinate.Min.Z) / LavaMaskStep);
        _lavaMask = new bool[_maskWidth * _maskHeight];

        for (int z = 0; z < _maskHeight; z++)
        {
            float worldZ = maskMinZ + (z + 0.5f) * LavaMaskStep;
            for (int x = 0; x < _maskWidth; x++)
            {
                float worldX = _maskMinX + (x + 0.5f) * LavaMaskStep;
                _lavaMask[z * _maskWidth + x] = !_api.IsPointPassable(worldX, worldZ, PathingFlags.Ground);
            }
        }
    }

    private bool IsOverLava(Vector3 position) => !InsideArena(position) || LavaSample(position.X, position.Z);

    private bool LavaSample(float worldX, float worldZ)
    {
        int x = (int)MathF.Floor((worldX - _maskMinX) / LavaMaskStep);
        int z = (int)MathF.Floor((worldZ - _arenaCoordinate.Min.Z) / LavaMaskStep);
        if (x < 0 || z < 0 || x >= _maskWidth || z >= _maskHeight) return true;
        return _lavaMask[z * _maskWidth + x];
    }

    private bool InsideArena(Vector3 position) =>
        position.X >= _arenaCoordinate.Min.X && position.X <= _arenaCoordinate.Max.X
        && position.Z >= _arenaCoordinate.Min.Z && position.Z <= _arenaCoordinate.Max.Z;

    private float _maskMinX;
    private float _arenaHeightMin;
    private float _arenaHeightMax;
    private float _arenaHeightRange;

    private Vector3 FindArenaSpawn(int index, int count)
    {
        for (int attempt = 0; attempt < 24; attempt++)
        {
            float radius = ArenaSpawnRadius + (attempt % 3 - 1) * 2f;
            int shifted = index + attempt / 3;
            Vector3 point = _api.GetRingPosition(_arenaCenter, radius, shifted, count);
            if (InsideArena(point) && _api.IsPointPassable(point.X, point.Z, PathingFlags.Ground))
                return point;
        }

        RequirePassable(_arenaCenter, "arena spawn ring");
        return _arenaCenter;
    }

    private void MeasureCollapseRadius()
    {
        float nearestLava = CollapseMaximumRadius;

        for (int ray = 0; ray < CollapseRayCount; ray++)
        {
            float angle = MathF.Tau * ray / CollapseRayCount;
            float directionX = MathF.Cos(angle);
            float directionZ = MathF.Sin(angle);
            float reach = 0f;

            for (float step = CollapseSampleStep; step <= CollapseMaximumRadius; step += CollapseSampleStep)
            {
                float x = _arenaCenter.X + directionX * step;
                float z = _arenaCenter.Z + directionZ * step;
                if (!InsideArena(new Vector3(x, _arenaCenter.Y, z))) break;
                if (LavaSample(x, z)) break;
                reach = step;
            }

            if (reach < nearestLava) nearestLava = reach;
        }

        _collapseStartRadius = Math.Clamp(nearestLava, ArenaSpawnRadius + 6f, CollapseMaximumRadius);
        _collapseRadius = _collapseStartRadius;
        Broadcast($"Warlock: the arena floor holds to radius {_collapseStartRadius:0}.");
    }

    private void SpawnBooths()
    {
        string[] boothTypes =
        {
            BuildingIds.Altar,
            BuildingIds.Blacksmith,
            BuildingIds.WaterElement,
            BuildingIds.FireElement,
            BuildingIds.EarthElement,
            BuildingIds.CrystalShrine
        };

        foreach (KeyValuePair<int, Vector3> forge in _forgeCenters)
        {
            Vector3 center = forge.Value;
            UnitId[] booths = new UnitId[boothTypes.Length];
            int[] labels = new int[boothTypes.Length];

            for (int index = 0; index < boothTypes.Length; index++)
            {
                Vector3 point = _api.GetRingPosition(center, BoothPedestalRadius, index, boothTypes.Length);
                UnitId booth = _api.SpawnUnitForPlayer(
                    boothTypes[index], new Vector2(point.X, point.Z), forge.Key, false, true);
                if (!booth.IsValid)
                    Fail($"Warlock: could not spawn the forge pedestal {index + 1} for slot {forge.Key}.");

                _api.SetUnitInvulnerable(booth, true);
                _api.SetUnitFrozen(booth, true);
                _api.SetUnitScale(booth, BoothPedestalScale);
                _api.SetUnitHideHealthAndManaBars(booth, true);
                _api.EnableUnitAutoCombat(booth, false);
                _api.SetUnitFacing(booth, center);
                booths[index] = booth;

                Vector3 outward = point - center;
                float outwardLength = MathF.Sqrt(outward.X * outward.X + outward.Z * outward.Z);
                if (outwardLength > 0.01f)
                {
                    outward = new Vector3(outward.X / outwardLength, 0f, outward.Z / outwardLength);
                }
                else
                {
                    outward = new Vector3(1f, 0f, 0f);
                }

                Vector3 labelPosition = new(
                    point.X + outward.X * BoothLabelOutward,
                    point.Y + BoothLabelHeight,
                    point.Z + outward.Z * BoothLabelOutward);
                labels[index] = _api.CreateStaticText(BoothLabels[index], labelPosition, BoothLabelColors[index], BoothLabelFontSize);
            }

            _booths[forge.Key] = booths;
            _boothLabels[forge.Key] = labels;
        }
    }

    private void DestroyBooths(int slot)
    {
        if (_boothLabels.TryGetValue(slot, out int[]? labels))
        {
            _boothLabels.Remove(slot);
            foreach (int label in labels)
                if (label > 0) _api.DestroyStaticText(label);
        }

        if (!_booths.TryGetValue(slot, out UnitId[]? booths)) return;
        _booths.Remove(slot);

        foreach (UnitId booth in booths)
            if (booth.IsValid && !booth.IsDead)
                _api.DestroyUnit(booth, false, false);
    }
}
