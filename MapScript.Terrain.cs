namespace Realm.Maps;

using System;
using System.Collections.Generic;
using System.Numerics;
using Realm.MapAPI;

public partial class MapScript
{
    private const string ArenaCoordinateName = "warlock_arena";
    private static readonly string[] ArenaCoordinateNames = { "warlock_arena", "warlock_arena_2", "warlock_arena_3" };
    private const string ShopCoordinateName = "warlock_shop";
    private const float LavaMaskStep = 1f;
    private const float ArenaSpawnRadius = 30f;
    private const float VentRadius = 18f;
    private const float CollapseInset = 2f;
    private const float ShopRadius = 16f;
    private const float ShopFallbackRadius = 30f;
    private const float ShopSpawnRadius = 8f;
    private const int ShopSpawnCount = 12;
    private const float BoothPedestalRadius = 5f;
    private const float BoothPedestalScale = 0.85f;
    private const float BoothLabelOutward = 3.2f;
    private const float BoothLabelHeight = 2.4f;
    private const int BoothLabelFontSize = 26;
    private const float ArenaBannerHeight = 16f;
    private const float ShopBannerHeight = 16f;

    private static readonly string[] BoothTypes =
    {
        BuildingIds.Altar,
        BuildingIds.Blacksmith,
        BuildingIds.WaterElement,
        BuildingIds.FireElement,
        BuildingIds.CrystalShrine
    };

    private static readonly string[] BoothLabels =
    {
        "Q ABILITIES - 153g",
        "W ABILITIES - 160g",
        "E ABILITIES - 173g",
        "R ABILITIES - 200g",
        "ITEMS"
    };

    private static readonly Vector3[] BoothLabelColors =
    {
        new(1f, 0.92f, 0.62f),
        new(1f, 0.7f, 0.32f),
        new(0.6f, 0.86f, 1f),
        new(1f, 0.48f, 0.32f),
        new(0.86f, 0.72f, 1f)
    };

    private sealed class ArenaInfo
    {
        public Coordinate Coordinate;
        public Vector3 Center;
        public float ClearRadius;
        public float SpawnRadius;
        public float CollapseStartRadius;
        public float CollapseFinalRadius;
        public float HeightMin;
        public float HeightMax;
        public float HeightRange;
        public readonly List<Vector3> Vents = new();
    }

    private readonly List<ArenaInfo> _arenas = new();
    private int _arenaIndex;
    private int _lastArenaIndex = -1;
    private Coordinate _arenaCoordinate;
    private Vector3 _arenaCenter;
    private float _arenaCollapseFinalRadius = 24f;
    private Coordinate _shopCoordinate;
    private Vector3 _shopCenter;
    private float _shopPracticeRadius = ShopRadius;
    private readonly Dictionary<int, Vector3> _forgeCenters = new();
    private readonly List<Vector3> _ventPositions = new();
    private readonly List<UnitId> _sharedBooths = new();
    private readonly List<int> _sharedBoothLabels = new();
    private bool[] _lavaMask = Array.Empty<bool>();
    private float _maskMinX;
    private float _maskMinZ;
    private int _maskWidth;
    private int _maskHeight;
    private float _arenaHeightMin;
    private float _arenaHeightMax;
    private float _arenaHeightRange;

    private void InitializeTerrain()
    {
        _arenas.Clear();
        for (int index = 0; index < ArenaCoordinateNames.Length; index++)
            _arenas.Add(MeasureArena(ArenaCoordinateNames[index], index));

        if (_api.GetSpawnAnchorCount() < LastPlayerSlot)
            Fail($"Warlock: terrain.json must declare {LastPlayerSlot} spawn anchors, but it declares {_api.GetSpawnAnchorCount()}.");

        InitializeShop();
        for (int slot = FirstPlayerSlot; slot <= LastPlayerSlot; slot++)
            _forgeCenters[slot] = ShopSpawnForSlot(slot);

        SelectArena(0);
        SampleLavaMask();
        SpawnBooths();
    }

    private ArenaInfo MeasureArena(string coordinateName, int index)
    {
        Coordinate coordinate = RequireCoordinate(coordinateName);
        Vector3 center = coordinate.Center;
        RequirePassable(center, $"arena {index + 1} center");

        float nearestLava = MeasureNearestLava(coordinate, center);
        float start = MathF.Min(CollapseMaximumRadius, MathF.Max(10f, nearestLava - CollapseInset));

        // The measured lava edge is the ceiling. When it is lower than spawn radius plus the minimum start gap, the
        // spawn ring is pulled in so the collapse still starts inside the open floor.
        float spawn = MathF.Min(ArenaSpawnRadius, MathF.Max(8f, start - 10f));
        if (spawn + 6f > start) spawn = MathF.Max(6f, start - 6f);

        float final = MathF.Max(12f, start * 0.45f);
        if (final > start - 4f) final = MathF.Max(6f, start - 4f);
        float ventRadius = MathF.Min(VentRadius, MathF.Max(5f, start - 8f));

        ArenaInfo arena = new()
        {
            Coordinate = coordinate,
            Center = center,
            ClearRadius = nearestLava,
            SpawnRadius = spawn,
            CollapseStartRadius = start,
            CollapseFinalRadius = final
        };

        MeasureArenaHeights(arena);

        for (int ventIndex = 0; ventIndex < 4; ventIndex++)
        {
            float angle = MathF.PI / 4f + ventIndex * MathF.PI / 2f;
            Vector3 vent = new(
                center.X + MathF.Cos(angle) * ventRadius,
                center.Y,
                center.Z + MathF.Sin(angle) * ventRadius);
            if (_api.IsPointPassable(vent.X, vent.Z, PathingFlags.Ground))
                arena.Vents.Add(vent);
        }

        return arena;
    }

    private float MeasureNearestLava(Coordinate coordinate, Vector3 center)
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
                float x = center.X + directionX * step;
                float z = center.Z + directionZ * step;
                if (x < coordinate.Min.X || x > coordinate.Max.X || z < coordinate.Min.Z || z > coordinate.Max.Z) break;
                if (!_api.IsPointPassable(x, z, PathingFlags.Ground)) break;
                reach = step;
            }

            if (reach < nearestLava) nearestLava = reach;
        }

        return MathF.Max(CollapseSampleStep, nearestLava);
    }

    private void MeasureArenaHeights(ArenaInfo arena)
    {
        float minHeight = float.MaxValue;
        float maxHeight = float.MinValue;

        int minX = (int)MathF.Ceiling(arena.Coordinate.Min.X);
        int maxX = (int)MathF.Floor(arena.Coordinate.Max.X);
        int minZ = (int)MathF.Ceiling(arena.Coordinate.Min.Z);
        int maxZ = (int)MathF.Floor(arena.Coordinate.Max.Z);

        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float height = _api.GetTerrainHeight(x, z);
                if (height < minHeight) minHeight = height;
                if (height > maxHeight) maxHeight = height;
            }
        }

        arena.HeightMin = minHeight;
        arena.HeightMax = maxHeight;
        arena.HeightRange = MathF.Max(0f, maxHeight - minHeight);
    }

    private void SelectArena(int index)
    {
        _arenaIndex = index;
        ArenaInfo arena = _arenas[index];
        _arenaCoordinate = arena.Coordinate;
        _arenaCenter = arena.Center;
        _arenaHeightMin = arena.HeightMin;
        _arenaHeightMax = arena.HeightMax;
        _arenaHeightRange = arena.HeightRange;
        _arenaCollapseFinalRadius = arena.CollapseFinalRadius;
        _collapseStartRadius = arena.CollapseStartRadius;
        _collapseRadius = arena.CollapseStartRadius;
        _ventPositions.Clear();
        _ventPositions.AddRange(arena.Vents);
    }

    private void PickRandomArena()
    {
        if (_arenas.Count <= 1)
        {
            _lastArenaIndex = 0;
            SelectArena(0);
            return;
        }

        int pick = _lastArenaIndex < 0
            ? _api.RandomInt(0, _arenas.Count - 1)
            : (_lastArenaIndex + 1 + _api.RandomInt(0, _arenas.Count - 2)) % _arenas.Count;
        _lastArenaIndex = pick;
        SelectArena(pick);
    }

    private void InitializeShop()
    {
        bool usable = false;
        Coordinate shop = default;

        if (_api.HasCoordinate(ShopCoordinateName))
        {
            shop = _api.GetCoordinate(ShopCoordinateName);
            if (shop.Max.X > shop.Min.X && shop.Max.Z > shop.Min.Z)
            {
                Vector3 center = shop.Center;
                usable = _api.IsPointPassable(center.X, center.Z, PathingFlags.Ground);
                for (int index = 0; index < ShopSpawnCount && usable; index++)
                {
                    Vector3 point = _api.GetRingPosition(center, ShopSpawnRadius, index, ShopSpawnCount);
                    if (!_api.IsPointPassable(point.X, point.Z, PathingFlags.Ground)) usable = false;
                }

                for (int index = 0; index < BoothTypes.Length && usable; index++)
                {
                    Vector3 boothPoint = _api.GetRingPosition(center, BoothPedestalRadius, index, BoothTypes.Length);
                    if (!_api.IsPointPassable(boothPoint.X, boothPoint.Z, PathingFlags.Ground)) usable = false;
                }
            }
        }

        if (usable)
        {
            _shopCoordinate = shop;
            _shopCenter = shop.Center;
            _shopPracticeRadius = ShopRadius;
            return;
        }

        _shopCoordinate = _arenas[0].Coordinate;
        _shopCenter = _arenas[0].Center;
        _shopPracticeRadius = ShopFallbackRadius;
        Broadcast("Warlock: the shop island 'warlock_shop' was not found. The first arena is used as the forge.");
    }

    private Vector3 ShopSpawnForSlot(int slot)
    {
        Vector3 point = _api.GetRingPosition(
            _shopCenter, ShopSpawnRadius, slot - FirstPlayerSlot, ShopSpawnCount);
        if (_api.IsPointPassable(point.X, point.Z, PathingFlags.Ground))
            return point;

        return _shopCenter;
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

    private void SampleLavaMask()
    {
        float minX = float.MaxValue;
        float minZ = float.MaxValue;
        float maxX = float.MinValue;
        float maxZ = float.MinValue;

        void Include(Coordinate coordinate)
        {
            if (coordinate.Min.X < minX) minX = coordinate.Min.X;
            if (coordinate.Min.Z < minZ) minZ = coordinate.Min.Z;
            if (coordinate.Max.X > maxX) maxX = coordinate.Max.X;
            if (coordinate.Max.Z > maxZ) maxZ = coordinate.Max.Z;
        }

        foreach (ArenaInfo arena in _arenas)
            Include(arena.Coordinate);
        Include(_shopCoordinate);

        _maskMinX = minX;
        _maskMinZ = minZ;
        _maskWidth = (int)MathF.Ceiling((maxX - minX) / LavaMaskStep);
        _maskHeight = (int)MathF.Ceiling((maxZ - minZ) / LavaMaskStep);
        _lavaMask = new bool[_maskWidth * _maskHeight];

        for (int z = 0; z < _maskHeight; z++)
        {
            float worldZ = _maskMinZ + (z + 0.5f) * LavaMaskStep;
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
        int z = (int)MathF.Floor((worldZ - _maskMinZ) / LavaMaskStep);
        if (x < 0 || z < 0 || x >= _maskWidth || z >= _maskHeight) return true;
        return _lavaMask[z * _maskWidth + x];
    }

    private bool InsideArena(Vector3 position) =>
        position.X >= _arenaCoordinate.Min.X && position.X <= _arenaCoordinate.Max.X
        && position.Z >= _arenaCoordinate.Min.Z && position.Z <= _arenaCoordinate.Max.Z;

    private bool InsideShop(Vector3 position)
    {
        float dx = position.X - _shopCenter.X;
        float dz = position.Z - _shopCenter.Z;
        return dx * dx + dz * dz <= _shopPracticeRadius * _shopPracticeRadius;
    }

    private bool InsidePlayArea(Vector3 position) =>
        _phase == WarlockPhase.Forge ? InsideShop(position) : InsideArena(position);

    private Vector3 FindArenaSpawn(int index, int count)
    {
        ArenaInfo arena = _arenas[_arenaIndex];
        for (int attempt = 0; attempt < 24; attempt++)
        {
            float radius = MathF.Max(2f, arena.SpawnRadius + (attempt % 3 - 1) * 2f);
            int shifted = index + attempt / 3;
            Vector3 point = _api.GetRingPosition(_arenaCenter, radius, shifted, count);
            if (InsideArena(point) && _api.IsPointPassable(point.X, point.Z, PathingFlags.Ground))
                return point;
        }

        RequirePassable(_arenaCenter, "arena spawn ring");
        return _arenaCenter;
    }

    private void SpawnBooths()
    {
        foreach (int label in _sharedBoothLabels)
            if (label > 0) _api.DestroyStaticText(label);
        _sharedBoothLabels.Clear();

        foreach (UnitId booth in _sharedBooths)
            if (booth.IsValid && !booth.IsDead)
                _api.DestroyUnit(booth, false, false);
        _sharedBooths.Clear();

        for (int index = 0; index < BoothTypes.Length; index++)
        {
            Vector3 point = _api.GetRingPosition(_shopCenter, BoothPedestalRadius, index, BoothTypes.Length);
            UnitId booth = _api.SpawnUnitForPlayer(
                BoothTypes[index], new Vector2(point.X, point.Z), 0, false, true);
            if (!booth.IsValid)
                Fail($"Warlock: could not spawn the shared shop building {index + 1}.");

            _api.SetUnitInvulnerable(booth, true);
            _api.SetUnitFrozen(booth, true);
            _api.SetUnitScale(booth, BoothPedestalScale);
            _api.SetUnitHideHealthAndManaBars(booth, true);
            _api.EnableUnitAutoCombat(booth, false);
            _api.SetUnitFacing(booth, _shopCenter);
            _sharedBooths.Add(booth);

            Vector3 outward = point - _shopCenter;
            float outwardLength = MathF.Sqrt(outward.X * outward.X + outward.Z * outward.Z);
            outward = outwardLength > 0.01f
                ? new Vector3(outward.X / outwardLength, 0f, outward.Z / outwardLength)
                : new Vector3(1f, 0f, 0f);

            Vector3 labelPosition = new(
                point.X + outward.X * BoothLabelOutward,
                point.Y + BoothLabelHeight,
                point.Z + outward.Z * BoothLabelOutward);
            int label = _api.CreateStaticText(BoothLabels[index], labelPosition, BoothLabelColors[index], BoothLabelFontSize);
            _sharedBoothLabels.Add(label);
        }
    }

    private void DestroyBooths(int slot)
    {
        // The shop buildings are shared by every player and stay for the whole match.
    }
}
