using System;
using System.Collections.Generic;

namespace ZedNemesis
{
    internal struct GridPoint
    {
        public int X;
        public int Y;

        public GridPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    internal struct GridRect
    {
        public int X;
        public int Y;
        public int W;
        public int H;

        public GridRect(int x, int y, int w, int h)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        public int CenterX => X + W / 2;
        public int CenterY => Y + H / 2;

        public bool Contains(int px, int py)
        {
            return px >= X && px < X + W && py >= Y && py < Y + H;
        }
    }

    internal enum InteriorInteractKind
    {
        None = 0,
        CommandSecurityHack = 1,
        CommandTacticalMap = 2,
        ArmoryWeaponBench = 3,
        BarracksRestBed = 4,
        BarracksFoodWater = 5,
        PowerBreakerSwitch = 6,
        PowerBatteryCharger = 7,
        MedSurgicalHeal = 8,
        HangarVehicleMechBay = 9,
        LootContainer = 10,
    }

    internal enum InteriorLootKind
    {
        None = 0,
        GunRack = 1,
        ArmorStand = 2,
        GearCubby = 3,
        MechPartsRack = 4,
        AmmoPallet = 5,
        ToolCart = 6,
        FireCabinet = 7,
        OfficerDesk = 8,
        ServerRack = 9,
        DroneBench = 10,
        SwitchgearCab = 11,
        MedTriageDesk = 12,
        MedIvCart = 13,
        BarracksRecDesk = 14,
    }

    internal enum StorageSlotKind
    {
        MilitaryLocker = 0,
        VaultCrate = 1,
        ToolBox = 2,
        MedBox = 3,
        Shelf = 4,
        Desk = 5,
    }

    internal sealed class InteriorWallSpec
    {
        public bool Horizontal;
        public int StartX;
        public int StartY;
        public int SpanTiles;
        public int DoorAtOffset = -1; // -1 = solid wall, >=0 = 2-tile doorway offset along span
    }

    internal sealed class InteriorPropSpec
    {
        public string PropId;
        public string LabelCn;
        public float LocalX; // Centered X in tiles relative to building SW corner [0..W]
        public float LocalY; // Foot baseline Y in tiles relative to building SW corner [0..H]
        public float FootprintW = 1.6f;
        public float FootprintH = 1.1f;
        public int Direction = 0; // 0=South, 1=North, 2=East, 3=West
        public int StandVz = 0;   // 0=1F floor, 6=2F floor (3.0m)
        public bool IsFloorLayer;
        public bool HasCollision = true;
        public InteriorInteractKind InteractKind = InteriorInteractKind.None;
        public InteriorLootKind LootKind = InteriorLootKind.None;
        public int LootGridW = 8;
        public int LootGridH = 6;

        public bool IsDisplayRack =>
            LootKind == InteriorLootKind.GunRack ||
            LootKind == InteriorLootKind.ArmorStand ||
            LootKind == InteriorLootKind.GearCubby ||
            LootKind == InteriorLootKind.MechPartsRack;

        public float EffectiveFootprintW => (Direction == 2 || Direction == 3) ? FootprintH : FootprintW;
        public float EffectiveFootprintH => (Direction == 2 || Direction == 3) ? FootprintW : FootprintH;
    }

    internal sealed class StorageSlotSpec
    {
        public int LocalX;
        public int LocalY;
        public StorageSlotKind Kind;
        public bool IsStorage;
        public string TitleCn;
    }

    internal sealed class RooftopPropSpec
    {
        public string SpriteName;
        public int OffsetXpx;
        public int OffsetYpx;
    }

    internal sealed class PlacedBuildingSpec
    {
        public string BuildingId;
        public string RoleTag;
        public string LabelCn;
        public int X;
        public int Y;
        public int W;
        public int H;
        public int RoofNorthExtra;
        public int DoorWidthTiles;
        public int Floors;
        public bool Subdivide;
        public bool IsModular;
        public bool IsVoxelFortress;
        public string VoxelBlueprintTag;
        public int InteriorVariant;
        public int Seed;
        public GridPoint DoorAnchor;
        public int QuadrantDx;
        public int QuadrantDy;
        public GridPoint VaultLocalTile = new GridPoint(-1, -1);
        public bool HasLaserTripwire;
        public float LaserLocalX0;
        public float LaserLocalX1;
        public float LaserLocalY;
        public List<InteriorWallSpec> InteriorWalls = new List<InteriorWallSpec>();
        public List<InteriorPropSpec> InteriorProps = new List<InteriorPropSpec>();
        public List<StorageSlotSpec> StorageSlots = new List<StorageSlotSpec>();
        public List<RooftopPropSpec> RooftopProps = new List<RooftopPropSpec>();
    }

    internal sealed class SearchlightLayoutSpec
    {
        public string Id;
        public float WorldLocalX;
        public float WorldLocalY;
        public float BaseAngleDeg;
        public float SweepHalfDeg;
        public float SweepSpeed;
        public float Phase;
    }

    internal sealed class GarrisonLayoutSpec
    {
        public string RoleId;
        public int TacticalSlotIndex;
        public float WorldLocalX;
        public float WorldLocalY;
        public float PatrolRadius;
        public bool IsBossPost;
        public bool IsDogTrainerPost;
        public string TrainingZoneId;
    }

    internal struct LocalPoint2D
    {
        public float X;
        public float Y;

        public LocalPoint2D(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    internal sealed class DogTrainingZoneLayoutSpec
    {
        public string ZoneId;
        public float TrainerLocalX;
        public float TrainerLocalY;
        public float TargetLocalX;
        public float TargetLocalY;
        public List<LocalPoint2D> WaypointsLocal = new List<LocalPoint2D>();
        public int DogCount = 2;
    }

    internal sealed class SandbagLayoutSpec
    {
        public string Id;
        public int X;
        public int Y;
        public bool Horizontal;
    }

    internal sealed class PropLayoutSpec
    {
        public string Id;
        public int X;
        public int Y;
    }

    internal enum PerimeterWallPieceKind
    {
        Horizontal2m = 0,
        Horizontal1m = 1,
        Vertical2m = 2,
        Vertical1m = 3,
        CornerPillar = 4,
        GatePillar = 5,
    }

    internal sealed class PerimeterWallSpec
    {
        public string Id;
        public PerimeterWallPieceKind Kind;
        public int GridX;
        public int GridY;
        public int SpanTiles;
        public float CenterPx;
        public float CenterPy;
    }

    internal sealed class CitadelStyleProfile
    {
        public string StyleId = "iron_order_military";
        public bool OrthogonalBastionPerimeter = true;
        public int CleanGroundBufferTiles = 8;
        public int NoZombieBufferTiles = 8;
        public bool AllowGroundDecals = false;
        public bool AllowJunkWrecks = false;
        public bool AllowWildGrass = false;

        internal static readonly CitadelStyleProfile IronOrderMilitary = new CitadelStyleProfile
        {
            StyleId = "iron_order_military",
            OrthogonalBastionPerimeter = true,
            CleanGroundBufferTiles = 8,
            NoZombieBufferTiles = 8,
            AllowGroundDecals = false,
            AllowJunkWrecks = false,
            AllowWildGrass = false,
        };
    }

    internal sealed class CitadelLayoutPlan
    {
        public CitadelStyleProfile Style = CitadelStyleProfile.IronOrderMilitary;
        public int FullW;
        public int FullH;
        public bool Is2x2;
        public int Seed;
        public int GateSide; // 0=South, 1=North, 2=West, 3=East
        public bool[,] YardMask;
        public bool[,] CleanGroundMask;
        public bool[,] NoZombieMask;
        public bool[,] RoadMask;
        public bool[,] SidewalkMask;
        public bool[,] LawnMask;
        public bool[,] WallMask;
        public bool[,] BuildingMask;
        public bool[,] BuildingClearanceMask;
        public List<PlacedBuildingSpec> Buildings = new List<PlacedBuildingSpec>();
        public GridPoint MainGateCenter;
        public List<GridPoint> SideGateCenters = new List<GridPoint>();
        public GridRect PowerPadRect;
        public GridRect PlazaRect;
        public GridPoint PowerGenTile;
        public List<GridPoint> VaultTiles = new List<GridPoint>();
        public List<GridPoint> SandbagTiles = new List<GridPoint>();
        public List<SandbagLayoutSpec> SandbagSegments = new List<SandbagLayoutSpec>();
        public List<PropLayoutSpec> FuelBarrels = new List<PropLayoutSpec>();
        public List<PropLayoutSpec> Hedgehogs = new List<PropLayoutSpec>();
        public List<PropLayoutSpec> RadarTowers = new List<PropLayoutSpec>();
        public List<PropLayoutSpec> AmmoCrateStacks = new List<PropLayoutSpec>();
        public List<PerimeterWallSpec> PerimeterWalls = new List<PerimeterWallSpec>();
        public List<SearchlightLayoutSpec> Searchlights = new List<SearchlightLayoutSpec>();
        public List<GarrisonLayoutSpec> Garrisons = new List<GarrisonLayoutSpec>();
        public List<DogTrainingZoneLayoutSpec> DogTrainingZones = new List<DogTrainingZoneLayoutSpec>();
    }

    /// <summary>
    /// Deterministic procedural military compound layout for Iron Order bases:
    /// fixed-footprint 6 custom 2.5D walk-in buildings strictly inside perimeter clearance,
    /// stepped orthogonal bastion perimeter walls with zero wall/roof overlap,
    /// A* road network connecting gates/plaza/south building doors, and defensive garrisons.
    /// Zero UnityEngine IL2CPP dependencies so it runs identically in-game and offline.
    /// </summary>
    internal static class CitadelOrganicLayout
    {
        private struct BuildingTemplate
        {
            public string RoleTag;
            public string LabelCn;
            public int W;
            public int H;
            public int RoofNorthExtra;
            public int DoorWidthTiles;
            public int PreferredQuadrant; // -1 = anywhere (1x1), 0=SW, 1=SE, 2=NW, 3=NE
            public float TargetAngleOffsetDeg;
            public float TargetRadiusFrac;
            public bool Optional;

            public BuildingTemplate(
                string roleTag, string labelCn,
                int w, int h, int roofNorthExtra, int doorWidthTiles,
                int prefQ, float angOff, float radFrac, bool optional)
            {
                RoleTag = roleTag;
                LabelCn = labelCn;
                W = w;
                H = h;
                RoofNorthExtra = roofNorthExtra;
                DoorWidthTiles = doorWidthTiles;
                PreferredQuadrant = prefQ;
                TargetAngleOffsetDeg = angOff;
                TargetRadiusFrac = radFrac;
                Optional = optional;
            }
        }

        private sealed class MinHeap
        {
            private readonly int[] _nodes;
            private readonly int[] _costs;
            private int _count;

            public MinHeap(int cap)
            {
                _nodes = new int[cap];
                _costs = new int[cap];
                _count = 0;
            }

            public int Count => _count;
            public void Clear() => _count = 0;

            public void Push(int node, int cost)
            {
                if (_count >= _nodes.Length) return;
                int i = _count++;
                _nodes[i] = node;
                _costs[i] = cost;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_costs[p] <= _costs[i]) break;
                    Swap(i, p);
                    i = p;
                }
            }

            public int Pop()
            {
                int top = _nodes[0];
                _count--;
                if (_count > 0)
                {
                    _nodes[0] = _nodes[_count];
                    _costs[0] = _costs[_count];
                    int i = 0;
                    while (true)
                    {
                        int l = (i << 1) + 1;
                        int r = l + 1;
                        int smallest = i;
                        if (l < _count && _costs[l] < _costs[smallest]) smallest = l;
                        if (r < _count && _costs[r] < _costs[smallest]) smallest = r;
                        if (smallest == i) break;
                        Swap(i, smallest);
                        i = smallest;
                    }
                }
                return top;
            }

            private void Swap(int a, int b)
            {
                int tn = _nodes[a]; _nodes[a] = _nodes[b]; _nodes[b] = tn;
                int tc = _costs[a]; _costs[a] = _costs[b]; _costs[b] = tc;
            }
        }

        internal static CitadelLayoutPlan Generate(
            string siteId, bool is2x2, int seed, int gateSide, int cw = 96, int ch = 96,
            CitadelStyleProfile style = null)
        {
            int fullW = is2x2 ? cw * 2 : cw;
            int fullH = is2x2 ? ch * 2 : ch;
            gateSide = gateSide & 3;
            var activeStyle = style ?? CitadelStyleProfile.IronOrderMilitary;

            var plan = new CitadelLayoutPlan
            {
                Style = activeStyle,
                FullW = fullW,
                FullH = fullH,
                Is2x2 = is2x2,
                Seed = seed,
                GateSide = gateSide,
                YardMask = new bool[fullW, fullH],
                CleanGroundMask = new bool[fullW, fullH],
                NoZombieMask = new bool[fullW, fullH],
                RoadMask = new bool[fullW, fullH],
                SidewalkMask = new bool[fullW, fullH],
                LawnMask = new bool[fullW, fullH],
                WallMask = new bool[fullW, fullH],
                BuildingMask = new bool[fullW, fullH],
                BuildingClearanceMask = new bool[fullW, fullH],
            };

            var rng = new Random(seed ^ (gateSide * 7919));

            // 1. Place Central Plaza + Outdoor Power Pad + 6 Fixed-Footprint 2.5D Custom Buildings
            var reservedRects = new List<GridRect>();
            PlaceCorePlazasAndBuildings(plan, rng, reservedRects, cw, ch);

            // 2. Build Orthogonal Military Compound YardMask strictly enveloping BuildingClearanceMask
            BuildOrganicYardMask(plan, rng);

            // 3. Determine Main & Side Gates right on YardMask edge facing boundary
            PlaceGatesOnContour(plan, rng);

            // 4. Carve On-Demand A* Road Network connecting Gates -> Plaza -> PowerPad -> South Building Doors
            CarveSmartRoadNetwork(plan);

            // 5. Generate Contour-Hugging Perimeter Walls & Searchlight Towers (strictly outside BuildingClearanceMask)
            BuildContourWallsAndSearchlights(plan, siteId, rng);

            // 6. Place Power Gen, Interior Vault Crates, Sandbag Cover & Patrol Garrisons on Verified Clear Ground
            PlaceFixturesAndGarrison(plan, rng);

            return plan;
        }

        private struct VoxelPlacementSeed
        {
            public string BlueprintTag;
            public string RoleTag;
            public string LabelCn;
            public int W;
            public int H;
            public int X;
            public int Y;
            public int DoorLocalX;
            public int DoorAnchorOffsetY;
            public int DoorWidthTiles;
            public int Floors;
            public int RoofNorthExtra;
            public bool JitterAllowed;
        }

        private static bool IsTwinHangar(string bpTag)
            => string.Equals(bpTag, "Voxel_TitanTwinHangar", StringComparison.Ordinal);

        private static bool IsHeavyOrTwinHangar(string bpTag)
            => string.Equals(bpTag, "Voxel_HeavyHangar", StringComparison.Ordinal) || IsTwinHangar(bpTag);

        private static void PlaceCorePlazasAndBuildings(
            CitadelLayoutPlan plan, Random rng, List<GridRect> reserved, int cw, int ch)
        {
            VoxelBlueprintCatalog.EnsureLoaded();
            int fw = plan.FullW;
            int fh = plan.FullH;
            bool is2x2 = plan.Is2x2;

            var vPlacements = new List<VoxelPlacementSeed>(8);

            if (!is2x2)
            {
                // 1x1 Outpost (96x96): 4 staggered, asymmetric compound layout templates driven by seed & gate
                int variant = Math.Abs(plan.Seed / 7 + plan.GateSide) % 4;
                if (variant == 0)
                {
                    plan.PlazaRect = new GridRect(41, 41, 10, 10);
                    plan.PowerPadRect = new GridRect(43, 20, 7, 7);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_MainCommand", RoleTag = "MainCommand", LabelCn = "铁幕钢铁指挥主楼",
                        W = 22, H = 16, X = 14, Y = 54,
                        DoorLocalX = 11, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HeavyHangar", RoleTag = "Hangar", LabelCn = "重型装甲机库与载具整备厂",
                        W = 26, H = 18, X = 56, Y = 60,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 8, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_BarracksMed", RoleTag = "Barracks", LabelCn = "重装步兵营房与野战救护所",
                        W = 22, H = 16, X = 18, Y = 22,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_PowerFortress", RoleTag = "PowerHouse", LabelCn = "配电与防空控制堡垒",
                        W = 16, H = 14, X = 56, Y = 16,
                        DoorLocalX = 5, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 1, RoofNorthExtra = 4, JitterAllowed = true,
                    });
                }
                else if (variant == 1)
                {
                    plan.PlazaRect = new GridRect(38, 38, 10, 10);
                    plan.PowerPadRect = new GridRect(36, 18, 7, 7);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HeavyHangar", RoleTag = "Hangar", LabelCn = "重型装甲机库与载具整备厂",
                        W = 26, H = 18, X = 14, Y = 58,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 8, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_MainCommand", RoleTag = "MainCommand", LabelCn = "铁幕钢铁指挥主楼",
                        W = 22, H = 16, X = 58, Y = 50,
                        DoorLocalX = 11, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_PowerFortress", RoleTag = "PowerHouse", LabelCn = "配电与防空控制堡垒",
                        W = 16, H = 14, X = 16, Y = 16,
                        DoorLocalX = 5, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 1, RoofNorthExtra = 4, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_BarracksMed", RoleTag = "Barracks", LabelCn = "重装步兵营房与野战救护所",
                        W = 22, H = 16, X = 48, Y = 18,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
                else if (variant == 2)
                {
                    plan.PlazaRect = new GridRect(38, 38, 10, 10);
                    plan.PowerPadRect = new GridRect(36, 22, 7, 7);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_MainCommand", RoleTag = "MainCommand", LabelCn = "铁幕钢铁指挥主楼",
                        W = 22, H = 16, X = 24, Y = 60,
                        DoorLocalX = 11, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_BarracksMed", RoleTag = "Barracks", LabelCn = "重装步兵营房与野战救护所",
                        W = 22, H = 16, X = 58, Y = 62,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_PowerFortress", RoleTag = "PowerHouse", LabelCn = "配电与防空控制堡垒",
                        W = 16, H = 14, X = 14, Y = 36,
                        DoorLocalX = 5, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 1, RoofNorthExtra = 4, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HeavyHangar", RoleTag = "Hangar", LabelCn = "重型装甲机库与载具整备厂",
                        W = 26, H = 18, X = 54, Y = 32,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 8, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
                else
                {
                    plan.PlazaRect = new GridRect(44, 40, 10, 10);
                    plan.PowerPadRect = new GridRect(41, 62, 7, 7);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HeavyHangar", RoleTag = "Hangar", LabelCn = "重型装甲机库与载具整备厂",
                        W = 26, H = 18, X = 14, Y = 33,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 8, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_PowerFortress", RoleTag = "PowerHouse", LabelCn = "配电与防空控制堡垒",
                        W = 16, H = 14, X = 20, Y = 64,
                        DoorLocalX = 5, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 1, RoofNorthExtra = 4, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_MainCommand", RoleTag = "MainCommand", LabelCn = "铁幕钢铁指挥主楼",
                        W = 22, H = 16, X = 54, Y = 58,
                        DoorLocalX = 11, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_BarracksMed", RoleTag = "Barracks", LabelCn = "重装步兵营房与野战救护所",
                        W = 22, H = 16, X = 56, Y = 18,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
            }
            else
            {
                // 2x2 HQ (192x192, seam cw=96, ch=96): 3 staggered asymmetric templates cleared from [92..100] seam,
                // each deploying ALL 8 unique Island-2 exclusive 2.5D fortress buildings (zero duplicates!)
                int variant2x2 = Math.Abs(plan.Seed / 13 + plan.GateSide) % 3;
                if (variant2x2 == 0)
                {
                    plan.PlazaRect = new GridRect(106, 112, 16, 16);
                    plan.PowerPadRect = new GridRect(46, 152, 11, 11);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HQCommandTower", RoleTag = "MainCommand", LabelCn = "总司令部双翼司令大厦",
                        W = 28, H = 20, X = 128, Y = 148,
                        DoorLocalX = 14, DoorAnchorOffsetY = 3, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_IntelDroneCenter", RoleTag = "IntelCenter", LabelCn = "战区情报无人机中心",
                        W = 24, H = 16, X = 146, Y = 110,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ReactorSubstation", RoleTag = "PowerHouse", LabelCn = "重装聚变变电站",
                        W = 22, H = 16, X = 16, Y = 148,
                        DoorLocalX = 7, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_FieldHospital", RoleTag = "MedPost", LabelCn = "战区创伤急救总院",
                        W = 24, H = 16, X = 62, Y = 110,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_TitanTwinHangar", RoleTag = "Hangar", LabelCn = "双联泰坦机甲总库",
                        W = 30, H = 20, X = 108, Y = 56,
                        DoorLocalX = 15, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ArmoryVaultBunker", RoleTag = "ArmoryVault", LabelCn = "重甲战备军械金库",
                        W = 24, H = 16, X = 148, Y = 56,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_EliteGarrisonMess", RoleTag = "Barracks", LabelCn = "近卫精锐联合作战营",
                        W = 24, H = 18, X = 18, Y = 56,
                        DoorLocalX = 12, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_WatchBastionGatehouse", RoleTag = "Bastion", LabelCn = "铁幕双层防卫堡垒",
                        W = 18, H = 16, X = 58, Y = 20,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
                else if (variant2x2 == 1)
                {
                    plan.PlazaRect = new GridRect(64, 112, 16, 16);
                    plan.PowerPadRect = new GridRect(156, 150, 11, 11);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HQCommandTower", RoleTag = "MainCommand", LabelCn = "总司令部双翼司令大厦",
                        W = 28, H = 20, X = 18, Y = 148,
                        DoorLocalX = 14, DoorAnchorOffsetY = 3, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_EliteGarrisonMess", RoleTag = "Barracks", LabelCn = "近卫精锐联合作战营",
                        W = 24, H = 18, X = 20, Y = 110,
                        DoorLocalX = 12, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ArmoryVaultBunker", RoleTag = "ArmoryVault", LabelCn = "重甲战备军械金库",
                        W = 24, H = 16, X = 114, Y = 148,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_IntelDroneCenter", RoleTag = "IntelCenter", LabelCn = "战区情报无人机中心",
                        W = 24, H = 16, X = 148, Y = 110,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_TitanTwinHangar", RoleTag = "Hangar", LabelCn = "双联泰坦机甲总库",
                        W = 30, H = 20, X = 52, Y = 56,
                        DoorLocalX = 15, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_WatchBastionGatehouse", RoleTag = "Bastion", LabelCn = "铁幕双层防卫堡垒",
                        W = 18, H = 16, X = 18, Y = 20,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_FieldHospital", RoleTag = "MedPost", LabelCn = "战区创伤急救总院",
                        W = 24, H = 16, X = 112, Y = 56,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ReactorSubstation", RoleTag = "PowerHouse", LabelCn = "重装聚变变电站",
                        W = 22, H = 16, X = 148, Y = 20,
                        DoorLocalX = 7, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
                else
                {
                    plan.PlazaRect = new GridRect(108, 114, 16, 16);
                    plan.PowerPadRect = new GridRect(108, 54, 11, 11);
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_TitanTwinHangar", RoleTag = "Hangar", LabelCn = "双联泰坦机甲总库",
                        W = 30, H = 20, X = 48, Y = 148,
                        DoorLocalX = 15, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ReactorSubstation", RoleTag = "PowerHouse", LabelCn = "重装聚变变电站",
                        W = 22, H = 16, X = 16, Y = 110,
                        DoorLocalX = 7, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_ArmoryVaultBunker", RoleTag = "ArmoryVault", LabelCn = "重甲战备军械金库",
                        W = 24, H = 16, X = 142, Y = 148,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_FieldHospital", RoleTag = "MedPost", LabelCn = "战区创伤急救总院",
                        W = 24, H = 16, X = 146, Y = 110,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_EliteGarrisonMess", RoleTag = "Barracks", LabelCn = "近卫精锐联合作战营",
                        W = 24, H = 18, X = 20, Y = 56,
                        DoorLocalX = 12, DoorAnchorOffsetY = 2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_WatchBastionGatehouse", RoleTag = "Bastion", LabelCn = "铁幕双层防卫堡垒",
                        W = 18, H = 16, X = 58, Y = 20,
                        DoorLocalX = 9, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_HQCommandTower", RoleTag = "MainCommand", LabelCn = "总司令部双翼司令大厦",
                        W = 28, H = 20, X = 138, Y = 56,
                        DoorLocalX = 14, DoorAnchorOffsetY = 3, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                    vPlacements.Add(new VoxelPlacementSeed
                    {
                        BlueprintTag = "Voxel_IntelDroneCenter", RoleTag = "IntelCenter", LabelCn = "战区情报无人机中心",
                        W = 24, H = 16, X = 144, Y = 20,
                        DoorLocalX = 12, DoorAnchorOffsetY = -2, DoorWidthTiles = 2, Floors = 2, RoofNorthExtra = 6, JitterAllowed = true,
                    });
                }
            }

            reserved.Add(plan.PlazaRect);
            reserved.Add(plan.PowerPadRect);

            for (int i = 0; i < vPlacements.Count; i++)
            {
                var vp = vPlacements[i];
                int bx = vp.X;
                int by = vp.Y;
                if (vp.JitterAllowed)
                {
                    int jx = is2x2 ? rng.Next(-2, 3) : rng.Next(-1, 2);
                    int jy = is2x2 ? rng.Next(-2, 3) : rng.Next(-1, 2);
                    int tx = ClampInt(vp.X + jx, 12, fw - 12 - vp.W);
                    int ty = ClampInt(vp.Y + jy, 14, fh - 16 - vp.H);
                    bool seamSafe = !is2x2 || !((tx < cw + 4 && tx + vp.W > cw - 4) || (ty < ch + 5 && ty + vp.H > ch - 5));
                    if (seamSafe && IsRectFreeAsymmetric(tx, ty, vp.W, vp.H, reserved, 3, 4, vp.RoofNorthExtra + 2))
                    {
                        bx = tx;
                        by = ty;
                    }
                }

                var rect = new GridRect(bx, by, vp.W, vp.H);
                reserved.Add(rect);

                // Reserve 18m south armored vehicle tarmac directly in front of Hangar 8m MegaDoor(s)
                if (IsTwinHangar(vp.BlueprintTag))
                {
                    reserved.Add(new GridRect(
                        Math.Max(10, bx + 2),
                        Math.Max(10, by - 18),
                        26,
                        18));
                }
                else if (vp.BlueprintTag == "Voxel_HeavyHangar")
                {
                    reserved.Add(new GridRect(
                        Math.Max(10, bx + 4),
                        Math.Max(10, by - 18),
                        10,
                        18));
                }
                else
                {
                    int dh = Math.Max(2, vp.DoorWidthTiles / 2 + 1);
                    reserved.Add(new GridRect(
                        Math.Max(10, bx + vp.DoorLocalX - dh),
                        Math.Max(10, by - 4),
                        dh * 2 + 1,
                        4));
                }

                var bp = VoxelBlueprintCatalog.GetBlueprint(vp.BlueprintTag);
                for (int yy = by; yy < by + vp.H; yy++)
                {
                    for (int xx = bx; xx < bx + vp.W; xx++)
                    {
                        bool inside = bp == null || bp.HasCell(bp.FloorCells, xx - bx, yy - by);
                        if (inside) plan.BuildingMask[xx, yy] = true;
                    }
                }

                int clearEws = 4;
                int clearNorth = Math.Max(6, vp.RoofNorthExtra + 2);
                int cx0 = ClampInt(bx - clearEws, 9, fw - 10);
                int cy0 = ClampInt(by - (IsHeavyOrTwinHangar(vp.BlueprintTag) ? 19 : clearEws), 9, fh - 10);
                int cx1 = ClampInt(bx + vp.W - 1 + clearEws, 9, fw - 10);
                int cy1 = ClampInt(by + vp.H - 1 + clearNorth, 9, fh - 10);
                for (int yy = cy0; yy <= cy1; yy++)
                    for (int xx = cx0; xx <= cx1; xx++)
                        plan.BuildingClearanceMask[xx, yy] = true;

                int doorAx = ClampInt(bx + vp.DoorLocalX, 4, fw - 5);
                int doorAy = ClampInt(by + vp.DoorAnchorOffsetY, 4, fh - 5);
                int bSeed = unchecked(plan.Seed + (i + 1) * 4129);

                var bSpec = new PlacedBuildingSpec
                {
                    BuildingId = "bldg_" + plan.Buildings.Count,
                    RoleTag = vp.RoleTag,
                    LabelCn = vp.LabelCn,
                    X = bx,
                    Y = by,
                    W = vp.W,
                    H = vp.H,
                    RoofNorthExtra = vp.RoofNorthExtra,
                    DoorWidthTiles = vp.DoorWidthTiles,
                    Floors = vp.Floors,
                    Subdivide = true,
                    IsModular = false,
                    IsVoxelFortress = true,
                    VoxelBlueprintTag = vp.BlueprintTag,
                    InteriorVariant = Math.Abs(bSeed) % 3,
                    Seed = bSeed,
                    DoorAnchor = new GridPoint(doorAx, doorAy),
                    QuadrantDx = (bx + vp.W / 2) >= cw ? 1 : 0,
                    QuadrantDy = (by + vp.H / 2) >= ch ? 1 : 0,
                };
                BuildInteriorAndRooftopLayout(bSpec);
                plan.Buildings.Add(bSpec);
            }
        }

        private static void PopulateVoxelFortressInterior(PlacedBuildingSpec spec)
        {
            var bp = VoxelBlueprintCatalog.GetBlueprint(spec.VoxelBlueprintTag);
            if (bp == null) return;

            void ResolveVoxelLoot(string pid, out InteriorLootKind lKind, out int gridW, out int gridH)
            {
                switch (pid)
                {
                    case "prop_gun_rack":      lKind = InteriorLootKind.GunRack;        gridW = 8; gridH = 6; return;
                    case "prop_armor_stand":   lKind = InteriorLootKind.ArmorStand;     gridW = 6; gridH = 6; return;
                    case "prop_gear_cubby":    lKind = InteriorLootKind.GearCubby;      gridW = 8; gridH = 6; return;
                    case "prop_mech_rack":     lKind = InteriorLootKind.MechPartsRack;  gridW = 8; gridH = 6; return;
                    case "prop_ammo_pallet":   lKind = InteriorLootKind.AmmoPallet;     gridW = 8; gridH = 6; return;
                    case "prop_welder_cart":   lKind = InteriorLootKind.ToolCart;       gridW = 8; gridH = 6; return;
                    case "prop_fire_safety":   lKind = InteriorLootKind.FireCabinet;    gridW = 6; gridH = 5; return;
                    case "prop_officer_desk":  lKind = InteriorLootKind.OfficerDesk;    gridW = 8; gridH = 5; return;
                    case "prop_server_rack":   lKind = InteriorLootKind.ServerRack;     gridW = 6; gridH = 5; return;
                    case "prop_drone_bench":   lKind = InteriorLootKind.DroneBench;     gridW = 8; gridH = 5; return;
                    case "prop_hv_switchgear": lKind = InteriorLootKind.SwitchgearCab;  gridW = 6; gridH = 5; return;
                    case "prop_med_triage":    lKind = InteriorLootKind.MedTriageDesk;  gridW = 6; gridH = 5; return;
                    case "prop_med_iv_cart":   lKind = InteriorLootKind.MedIvCart;      gridW = 6; gridH = 5; return;
                    case "prop_rec_desk":      lKind = InteriorLootKind.BarracksRecDesk;gridW = 6; gridH = 5; return;
                    default:                   lKind = InteriorLootKind.None;           gridW = 8; gridH = 6; return;
                }
            }

            void MapPropSemantics(
                string pid, bool firstBunkBed, bool isFloorLayer,
                out float fw, out float fh, out InteriorInteractKind kind, out bool hasCol)
            {
                fw = 1.6f; fh = 1.0f; kind = InteriorInteractKind.None; hasCol = !isFloorLayer;
                switch (pid)
                {
                    case "prop_mech_bay_floor": fw = 5.8f; fh = 4.8f; hasCol = false; break;
                    case "prop_cable_trench":   fw = 2.0f; fh = 0.8f; hasCol = false; break;
                    case "prop_laser_emitter":  fw = 0.7f; fh = 0.6f; hasCol = false; break;
                    case "prop_sec_console":    fw = 1.75f; fh = 1.15f; kind = InteriorInteractKind.CommandSecurityHack; break;
                    case "prop_sand_table":     fw = 2.25f; fh = 1.35f; kind = InteriorInteractKind.CommandTacticalMap; break;
                    case "prop_hangar_diag":    fw = 1.50f; fh = 1.15f; kind = InteriorInteractKind.HangarVehicleMechBay; break;
                    case "prop_weapon_bench":   fw = 1.95f; fh = 1.15f; kind = InteriorInteractKind.ArmoryWeaponBench; break;
                    case "prop_bunk_bed":
                        fw = 1.18f; fh = 1.85f;
                        kind = firstBunkBed ? InteriorInteractKind.BarracksRestBed : InteriorInteractKind.None;
                        break;
                    case "prop_water_ration":   fw = 1.12f; fh = 1.10f; kind = InteriorInteractKind.BarracksFoodWater; break;
                    case "prop_breaker_on":
                    case "prop_breaker_off":    fw = 1.00f; fh = 0.95f; kind = InteriorInteractKind.PowerBreakerSwitch; break;
                    case "prop_charger_station":fw = 1.44f; fh = 1.15f; kind = InteriorInteractKind.PowerBatteryCharger; break;
                    case "prop_med_surgical":   fw = 2.05f; fh = 1.25f; kind = InteriorInteractKind.MedSurgicalHeal; break;
                    case "prop_monitor_wall":   fw = 1.90f; fh = 0.72f; break;
                    case "prop_roster_board":   fw = 1.65f; fh = 0.70f; break;
                    case "prop_iron_banner":    fw = 1.00f; fh = 0.80f; break;
                    case "prop_conf_table":     fw = 2.10f; fh = 1.25f; break;
                    case "prop_mess_table":     fw = 2.10f; fh = 1.20f; break;
                    case "prop_rec_desk":       fw = 1.85f; fh = 1.15f; break;
                    case "prop_coffee_corner":  fw = 1.45f; fh = 1.25f; break;
                    case "prop_diesel_gen":     fw = 1.69f; fh = 1.30f; break;
                    case "prop_transformer":    fw = 1.62f; fh = 1.25f; break;
                    case "prop_hv_switchgear":  fw = 1.31f; fh = 1.20f; break;
                    case "prop_med_cot":        fw = 2.05f; fh = 1.20f; break;
                    case "prop_med_iv_cart":    fw = 1.45f; fh = 1.15f; break;
                    case "prop_med_triage":     fw = 1.88f; fh = 1.15f; break;
                    case "prop_officer_desk":   fw = 1.95f; fh = 1.15f; break;
                    case "prop_server_rack":    fw = 1.45f; fh = 1.15f; break;
                    case "prop_gun_rack":       fw = 1.38f; fh = 1.15f; break;
                    case "prop_armor_stand":    fw = 1.06f; fh = 1.05f; break;
                    case "prop_ammo_pallet":    fw = 1.75f; fh = 1.20f; break;
                    case "prop_gear_cubby":     fw = 1.80f; fh = 1.15f; break;
                    case "prop_mech_rack":      fw = 1.72f; fh = 1.15f; break;
                    case "prop_drone_bench":    fw = 1.95f; fh = 1.20f; break;
                    case "prop_welder_cart":    fw = 2.00f; fh = 1.25f; break;
                    case "prop_fire_safety":    fw = 1.55f; fh = 1.20f; break;
                }
            }

            bool usedBunkInteract = false;
            void AppendPropList(List<VoxelPropDef> src, int standVz)
            {
                for (int i = 0; i < src.Count; i++)
                {
                    var vp = src[i];
                    if (vp == null || string.IsNullOrEmpty(vp.PropId)) continue;
                    bool isFirstBed = vp.PropId == "prop_bunk_bed" && !usedBunkInteract;
                    if (isFirstBed) usedBunkInteract = true;

                    MapPropSemantics(vp.PropId, isFirstBed, vp.IsFloorLayer,
                        out float fw, out float fh, out var iKind, out bool hasCol);

                    InteriorLootKind lKind = InteriorLootKind.None;
                    int gw = 8, gh = 6;
                    if (!vp.IsFloorLayer && iKind == InteriorInteractKind.None)
                    {
                        ResolveVoxelLoot(vp.PropId, out lKind, out gw, out gh);
                        if (lKind != InteriorLootKind.None)
                            iKind = InteriorInteractKind.LootContainer;
                    }

                    spec.InteriorProps.Add(new InteriorPropSpec
                    {
                        PropId = vp.PropId,
                        LabelCn = string.IsNullOrEmpty(vp.LabelCn) ? vp.PropId : vp.LabelCn,
                        LocalX = vp.Lx,
                        LocalY = vp.Ly,
                        FootprintW = fw,
                        FootprintH = fh,
                        Direction = ((vp.Dir % 4) + 4) % 4,
                        StandVz = standVz,
                        IsFloorLayer = vp.IsFloorLayer,
                        HasCollision = hasCol,
                        InteractKind = iKind,
                        LootKind = lKind,
                        LootGridW = gw,
                        LootGridH = gh,
                    });
                }
            }

            AppendPropList(bp.Props1F, 0);
            AppendPropList(bp.Props2F, 6);

            if (bp.Lasers.Count > 0)
            {
                var lz = bp.Lasers[0];
                spec.HasLaserTripwire = true;
                spec.LaserLocalX0 = lz.X0;
                spec.LaserLocalX1 = lz.X1;
                spec.LaserLocalY = lz.Y;
            }

            bool IsSpotBadForStorage(int tx, int ty)
            {
                if (!bp.HasCell(bp.FloorCells, tx, ty)) return true;
                // Keep 1-tile boundary clearance inside walls
                if (!bp.HasCell(bp.FloorCells, tx - 1, ty) || !bp.HasCell(bp.FloorCells, tx + 1, ty) ||
                    !bp.HasCell(bp.FloorCells, tx, ty - 1) || !bp.HasCell(bp.FloorCells, tx, ty + 1))
                    return true;
                float fx = tx + 0.5f, fy = ty + 0.5f;
                for (int i = 0; i < bp.ClearNoPropZones1F.Count; i++)
                {
                    var nz = bp.ClearNoPropZones1F[i];
                    if (fx >= nz.X0 - 0.5f && fx <= nz.X1 + 0.5f && fy >= nz.Y0 - 0.5f && fy <= nz.Y1 + 0.5f)
                        return true;
                }
                for (int i = 0; i < bp.Stairs.Count; i++)
                {
                    var st = bp.Stairs[i];
                    if (fx >= st.X - 1.2f && fx <= st.X + st.W + 1.2f &&
                        fy >= st.Y - 1.5f && fy <= st.Y + st.Len + 1.5f)
                        return true;
                }
                for (int i = 0; i < bp.Doors.Count; i++)
                {
                    var dr = bp.Doors[i];
                    if (fx >= dr.X - 1.2f && fx <= dr.X + dr.W + 1.2f && Math.Abs(fy - dr.Y) < 2.2f)
                        return true;
                }
                for (int i = 0; i < spec.InteriorProps.Count; i++)
                {
                    var p = spec.InteriorProps[i];
                    if (p.StandVz != 0 || p.IsFloorLayer || !p.HasCollision) continue;
                    if (Math.Abs(fx - p.LocalX) < p.EffectiveFootprintW * 0.5f + 0.7f &&
                        Math.Abs(fy - p.LocalY) < 1.15f)
                        return true;
                }
                for (int i = 0; i < spec.StorageSlots.Count; i++)
                {
                    if (spec.StorageSlots[i].LocalX == tx && spec.StorageSlots[i].LocalY == ty) return true;
                }
                return false;
            }

            void AddSafeVoxelStorage(int prefX, int prefY, StorageSlotKind kind, bool isStorage, string titleCn, bool isVault)
            {
                int cx = ClampInt(prefX, 1, Math.Max(1, spec.W - 2));
                int cy = ClampInt(prefY, 1, Math.Max(1, spec.H - 2));
                bool found = !IsSpotBadForStorage(cx, cy);
                for (int r = 1; r <= 5 && !found; r++)
                {
                    for (int dy = -r; dy <= r && !found; dy++)
                    {
                        for (int dx = -r; dx <= r && !found; dx++)
                        {
                            if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                            int nx = ClampInt(cx + dx, 1, Math.Max(1, spec.W - 2));
                            int ny = ClampInt(cy + dy, 1, Math.Max(1, spec.H - 2));
                            if (!IsSpotBadForStorage(nx, ny)) { cx = nx; cy = ny; found = true; }
                        }
                    }
                }
                if (!found) return;
                spec.StorageSlots.Add(new StorageSlotSpec
                {
                    LocalX = cx, LocalY = cy, Kind = kind, IsStorage = isStorage, TitleCn = titleCn,
                });
                if (isVault) spec.VaultLocalTile = new GridPoint(cx, cy);
            }

            switch (spec.VoxelBlueprintTag)
            {
                case "Voxel_HQCommandTower":
                    AddSafeVoxelStorage(4, 15, StorageSlotKind.MilitaryLocker, true, "总司令部·加密战备保险柜", true);
                    AddSafeVoxelStorage(23, 15, StorageSlotKind.Shelf, false, "战区司令部机要档案架", false);
                    break;
                case "Voxel_MainCommand":
                    AddSafeVoxelStorage(3, 11, StorageSlotKind.MilitaryLocker, true, "指挥主楼·军官加密保险柜", true);
                    AddSafeVoxelStorage(18, 12, StorageSlotKind.Shelf, false, "指挥中心情报资料架", false);
                    break;
                case "Voxel_HeavyHangar":
                    AddSafeVoxelStorage(22, 13, StorageSlotKind.ToolBox, true, "机库东翼精密工兵零件箱", false);
                    AddSafeVoxelStorage(21, 11, StorageSlotKind.MilitaryLocker, true, "机甲驾驶员装备柜", false);
                    break;
                case "Voxel_BarracksMed":
                    AddSafeVoxelStorage(4, 10, StorageSlotKind.MilitaryLocker, true, "步兵连内务装备箱", false);
                    AddSafeVoxelStorage(19, 13, StorageSlotKind.MedBox, true, "野战救护所恒温药柜", false);
                    break;
                case "Voxel_PowerFortress":
                    AddSafeVoxelStorage(13, 8, StorageSlotKind.ToolBox, true, "高压配电堡垒工具箱", false);
                    AddSafeVoxelStorage(2, 5, StorageSlotKind.Shelf, false, "备用继电线缆货架", false);
                    break;
                case "Voxel_TitanTwinHangar":
                    AddSafeVoxelStorage(16, 17, StorageSlotKind.ToolBox, true, "泰坦双联总库精密工兵箱", false);
                    AddSafeVoxelStorage(26, 17, StorageSlotKind.MilitaryLocker, true, "重装机甲驾驶官装备柜", false);
                    break;
                case "Voxel_ArmoryVaultBunker":
                    AddSafeVoxelStorage(12, 13, StorageSlotKind.VaultCrate, true, "铁幕军械主金库·重装保险柜", true);
                    AddSafeVoxelStorage(3, 2, StorageSlotKind.MilitaryLocker, true, "战备弹药与军械补给柜", false);
                    break;
                case "Voxel_IntelDroneCenter":
                    AddSafeVoxelStorage(9, 13, StorageSlotKind.MilitaryLocker, true, "无人机编队加密存储柜", false);
                    AddSafeVoxelStorage(14, 13, StorageSlotKind.ToolBox, true, "雷达飞控维护工具箱", false);
                    break;
                case "Voxel_FieldHospital":
                    AddSafeVoxelStorage(6, 13, StorageSlotKind.MedBox, true, "创伤总院战备急救药柜", false);
                    AddSafeVoxelStorage(17, 13, StorageSlotKind.MedBox, true, "手术室恒温血浆与医疗箱", false);
                    break;
                case "Voxel_ReactorSubstation":
                    AddSafeVoxelStorage(18, 13, StorageSlotKind.ToolBox, true, "聚变堆检修工程工具箱", false);
                    AddSafeVoxelStorage(3, 2, StorageSlotKind.MilitaryLocker, true, "变电站防辐射值班装备柜", false);
                    break;
                case "Voxel_EliteGarrisonMess":
                    AddSafeVoxelStorage(11, 14, StorageSlotKind.MilitaryLocker, true, "近卫精锐作战连武器柜", false);
                    AddSafeVoxelStorage(21, 13, StorageSlotKind.MilitaryLocker, true, "精锐军官补给储物柜", false);
                    break;
                case "Voxel_WatchBastionGatehouse":
                    AddSafeVoxelStorage(9, 12, StorageSlotKind.MilitaryLocker, true, "防卫堡垒重火器备弹箱", false);
                    AddSafeVoxelStorage(15, 11, StorageSlotKind.ToolBox, true, "堡垒工事维修工具箱", false);
                    break;
            }
        }

        private static void BuildInteriorAndRooftopLayout(PlacedBuildingSpec spec)
        {
            if (spec == null) return;
            var bRng = new Random(spec.Seed ^ 0x5A3C19);
            int w = spec.W;
            int h = spec.H;
            int v = spec.InteriorVariant;
            float northY = h - 2.08f;
            float doorCenter = w * 0.5f;
            int doorTileL = Math.Max(1, w / 2 - Math.Max(2, spec.DoorWidthTiles) / 2);
            int doorTileR = doorTileL + Math.Max(2, spec.DoorWidthTiles) - 1;

            if (spec.IsVoxelFortress && !string.IsNullOrEmpty(spec.VoxelBlueprintTag))
            {
                PopulateVoxelFortressInterior(spec);
                return;
            }

            int ChooseSafeVerticalSplitX(int preferredX)
            {
                int minX = w <= 9 ? 2 : 3;
                int maxX = w <= 9 ? Math.Max(minX, w - 3) : Math.Max(minX, w - 4);
                int bestX = -1;
                int bestScore = int.MaxValue;
                for (int cx = minX; cx <= maxX; cx++)
                {
                    if (cx >= doorTileL && cx <= doorTileR) continue;
                    int distScore = Math.Abs(cx - preferredX) * 10 + (cx > doorTileR ? 0 : 1);
                    if (distScore < bestScore)
                    {
                        bestScore = distScore;
                        bestX = cx;
                    }
                }
                if (bestX >= 0) return bestX;
                return Math.Min(w - 2, doorTileR + 1);
            }

            void AddWall(bool horiz, int sx, int sy, int span, int doorOff = -1)
            {
                if (span <= 1) return;
                if (!horiz && sy <= 2 && sx >= doorTileL && sx <= doorTileR)
                {
                    sx = ChooseSafeVerticalSplitX(sx);
                }
                spec.InteriorWalls.Add(new InteriorWallSpec
                {
                    Horizontal = horiz,
                    StartX = sx,
                    StartY = sy,
                    SpanTiles = span,
                    DoorAtOffset = doorOff,
                });
            }

            bool OverlapsWallOrDoor(float lx, float ly, float fw, float fh)
            {
                float x0 = lx - fw * 0.45f, x1 = lx + fw * 0.45f;
                float y0 = ly - 0.15f, y1 = ly + fh * 0.72f;
                float dHalf = Math.Max(1.0f, spec.DoorWidthTiles * 0.5f) + 0.5f;
                // Reserve clear walk-in apron directly north of south entrance door
                if (x1 > doorCenter - dHalf && x0 < doorCenter + dHalf && y0 < 2.25f)
                    return true;

                for (int i = 0; i < spec.InteriorWalls.Count; i++)
                {
                    var iw = spec.InteriorWalls[i];
                    if (iw.Horizontal)
                    {
                        float wy = iw.StartY;
                        if (y1 > wy - 0.55f && y0 < wy + 0.85f && x1 > iw.StartX && x0 < iw.StartX + iw.SpanTiles)
                        {
                            // Keep 2-tile doorway + 0.7m apron on both sides unobstructed
                            if (iw.DoorAtOffset >= 0)
                            {
                                float dx0 = iw.StartX + iw.DoorAtOffset - 0.55f;
                                float dx1 = iw.StartX + iw.DoorAtOffset + 2.55f;
                                if (x1 > dx0 && x0 < dx1) return true;
                            }
                            return true;
                        }
                    }
                    else
                    {
                        float wx = iw.StartX;
                        if (x1 > wx - 0.55f && x0 < wx + 0.55f && y1 > iw.StartY && y0 < iw.StartY + iw.SpanTiles)
                            return true;
                        if (iw.DoorAtOffset >= 0 && x1 > wx - 1.35f && x0 < wx + 1.35f)
                        {
                            float dy0 = iw.StartY + iw.DoorAtOffset - 0.45f;
                            float dy1 = iw.StartY + iw.DoorAtOffset + 2.45f;
                            if (y1 > dy0 && y0 < dy1) return true;
                        }
                    }
                }
                return false;
            }

            bool OverlapsProp(float lx, float ly, float fw)
            {
                for (int i = 0; i < spec.InteriorProps.Count; i++)
                {
                    var p = spec.InteriorProps[i];
                    if (p.IsFloorLayer || !p.HasCollision) continue;
                    if (Math.Abs(lx - p.LocalX) < (fw + p.EffectiveFootprintW) * 0.44f &&
                        Math.Abs(ly - p.LocalY) < 1.15f)
                        return true;
                }
                return false;
            }

            void ResolveAutoLootSpec(string pid, out InteriorLootKind lKind, out int gridW, out int gridH)
            {
                switch (pid)
                {
                    case "prop_gun_rack":     lKind = InteriorLootKind.GunRack;        gridW = 8; gridH = 6; return;
                    case "prop_armor_stand":  lKind = InteriorLootKind.ArmorStand;     gridW = 6; gridH = 6; return;
                    case "prop_gear_cubby":   lKind = InteriorLootKind.GearCubby;      gridW = 8; gridH = 6; return;
                    case "prop_mech_rack":    lKind = InteriorLootKind.MechPartsRack;  gridW = 8; gridH = 6; return;
                    case "prop_ammo_pallet":  lKind = InteriorLootKind.AmmoPallet;     gridW = 8; gridH = 6; return;
                    case "prop_welder_cart":  lKind = InteriorLootKind.ToolCart;       gridW = 8; gridH = 6; return;
                    case "prop_fire_safety":  lKind = InteriorLootKind.FireCabinet;    gridW = 6; gridH = 5; return;
                    case "prop_officer_desk": lKind = InteriorLootKind.OfficerDesk;    gridW = 8; gridH = 5; return;
                    case "prop_server_rack":  lKind = InteriorLootKind.ServerRack;     gridW = 6; gridH = 5; return;
                    case "prop_drone_bench":  lKind = InteriorLootKind.DroneBench;     gridW = 8; gridH = 5; return;
                    case "prop_hv_switchgear":lKind = InteriorLootKind.SwitchgearCab;  gridW = 6; gridH = 5; return;
                    case "prop_med_triage":   lKind = InteriorLootKind.MedTriageDesk;  gridW = 6; gridH = 5; return;
                    case "prop_med_iv_cart":  lKind = InteriorLootKind.MedIvCart;      gridW = 6; gridH = 5; return;
                    case "prop_rec_desk":     lKind = InteriorLootKind.BarracksRecDesk;gridW = 6; gridH = 5; return;
                    default:                  lKind = InteriorLootKind.None;           gridW = 8; gridH = 6; return;
                }
            }

            void AddProp(
                string propId, string cn, float lx, float ly,
                float fw, float fh, bool floorLayer, bool hasCol,
                InteriorInteractKind kind = InteriorInteractKind.None, int dir = 0)
            {
                int normDir = ((dir % 4) + 4) % 4;
                float effW = (normDir == 2 || normDir == 3) ? fh : fw;
                float effH = (normDir == 2 || normDir == 3) ? fw : fh;
                float safeX = ClampFloat(lx, 0.9f + effW * 0.40f, w - 0.9f - effW * 0.40f);
                float safeY = ClampFloat(ly, floorLayer ? 1.15f : 1.40f, floorLayer ? h - 1.50f : northY);
                if (!floorLayer && (OverlapsWallOrDoor(safeX, safeY, effW, effH) || (hasCol && OverlapsProp(safeX, safeY, effW))))
                {
                    for (int step = 1; step <= 6; step++)
                    {
                        float altR = safeX + step * 0.45f;
                        float altL = safeX - step * 0.45f;
                        if (altR <= w - 0.9f - effW * 0.40f && !OverlapsWallOrDoor(altR, safeY, effW, effH) && (!hasCol || !OverlapsProp(altR, safeY, effW)))
                        {
                            safeX = altR; break;
                        }
                        if (altL >= 0.9f + effW * 0.40f && !OverlapsWallOrDoor(altL, safeY, effW, effH) && (!hasCol || !OverlapsProp(altL, safeY, effW)))
                        {
                            safeX = altL; break;
                        }
                    }
                }

                InteriorLootKind lootKind = InteriorLootKind.None;
                int lootW = 8, lootH = 6;
                InteriorInteractKind finalKind = kind;
                if (!floorLayer && finalKind == InteriorInteractKind.None)
                {
                    ResolveAutoLootSpec(propId, out lootKind, out lootW, out lootH);
                    if (lootKind != InteriorLootKind.None)
                    {
                        finalKind = InteriorInteractKind.LootContainer;
                    }
                }

                spec.InteriorProps.Add(new InteriorPropSpec
                {
                    PropId = propId,
                    LabelCn = cn,
                    LocalX = safeX,
                    LocalY = safeY,
                    FootprintW = fw,
                    FootprintH = fh,
                    Direction = normDir,
                    IsFloorLayer = floorLayer,
                    HasCollision = !floorLayer && hasCol,
                    InteractKind = finalKind,
                    LootKind = lootKind,
                    LootGridW = lootW,
                    LootGridH = lootH,
                });
            }

            void AddStorage(int sx, int sy, StorageSlotKind kind, bool isStorage, string titleCn)
            {
                int cx = ClampInt(sx, 1, w - 2);
                int cy = ClampInt(sy, 2, h - 3);
                for (int i = 0; i < spec.StorageSlots.Count; i++)
                {
                    if (spec.StorageSlots[i].LocalX == cx && spec.StorageSlots[i].LocalY == cy) return;
                }
                bool BadSpot(int tx, int ty)
                {
                    float fx = tx + 0.5f, fy = ty + 0.35f;
                    if (OverlapsWallOrDoor(fx, fy, 1.0f, 1.0f)) return true;
                    for (int i = 0; i < spec.InteriorProps.Count; i++)
                    {
                        var p = spec.InteriorProps[i];
                        if (p.IsFloorLayer || !p.HasCollision) continue;
                        if (Math.Abs(fx - p.LocalX) < p.EffectiveFootprintW * 0.45f + 0.45f && Math.Abs(fy - p.LocalY) < 0.95f)
                            return true;
                    }
                    return false;
                }
                if (BadSpot(cx, cy))
                {
                    bool found = false;
                    for (int r = 1; r <= 3 && !found; r++)
                    {
                        for (int dy = -r; dy <= r && !found; dy++)
                        {
                            for (int dx = -r; dx <= r && !found; dx++)
                            {
                                int nx = ClampInt(cx + dx, 1, w - 2);
                                int ny = ClampInt(cy + dy, 2, h - 3);
                                if (!BadSpot(nx, ny))
                                {
                                    bool dup = false;
                                    for (int i = 0; i < spec.StorageSlots.Count; i++)
                                        if (spec.StorageSlots[i].LocalX == nx && spec.StorageSlots[i].LocalY == ny) dup = true;
                                    if (!dup) { cx = nx; cy = ny; found = true; }
                                }
                            }
                        }
                    }
                }
                spec.StorageSlots.Add(new StorageSlotSpec
                {
                    LocalX = cx,
                    LocalY = cy,
                    Kind = kind,
                    IsStorage = isStorage,
                    TitleCn = titleCn,
                });
            }

            switch (spec.RoleTag)
            {
                case "MainCommand": // 14x10 Landmark, 3 distinct interior schemes + 4-dir wall-aligned props
                    if (v == 0)
                    {
                        AddWall(true, 1, 5, 12, 2);   // North-South divider across full hall, door at x=3..4 (clear of splitX=6)
                        AddWall(false, 6, 5, 4, 1);   // Separate NW Security Comms vs NE Officer Suite, door at y=6..7
                        AddProp("prop_server_rack", "服务器数据机柜", 2.0f, northY, 1.4f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_monitor_wall", "多联监控大屏", 4.1f, northY + 0.1f, 1.8f, 0.7f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_sec_console", "安防总控终端", 2.0f, 6.1f, 1.6f, 1.1f, false, true, InteriorInteractKind.CommandSecurityHack, 2);
                        AddProp("prop_officer_desk", "军官指挥办公桌", 8.6f, northY, 1.8f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_iron_banner", "铁幕军旗立杆", 11.2f, northY, 1.0f, 0.9f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_coffee_corner", "休息角与绿植", 12.2f, 6.1f, 1.3f, 0.9f, false, true, InteriorInteractKind.None, 3);
                        AddProp("prop_sand_table", "战术地形沙盘", 3.5f, 2.5f, 2.1f, 1.2f, false, true, InteriorInteractKind.CommandTacticalMap, 0);
                        AddProp("prop_conf_table", "战术会议桌椅", 11.0f, 2.5f, 2.0f, 1.2f, false, true, InteriorInteractKind.None, 2);
                        AddStorage(12, 8, StorageSlotKind.MilitaryLocker, true, "指挥中心·军官加密保险柜");
                        AddStorage(4, 3, StorageSlotKind.Shelf, false, "作战档案资料架");
                        spec.VaultLocalTile = new GridPoint(12, 8);
                    }
                    else if (v == 1)
                    {
                        AddWall(false, 4, 2, 7, 2);   // West wing door at y=4..6
                        AddWall(false, 10, 2, 7, 2);  // East wing door at y=4..6
                        AddProp("prop_conf_table", "战术会议桌椅", 2.1f, northY - 0.1f, 1.9f, 1.1f, false, true, InteriorInteractKind.None, 2);
                        AddProp("prop_coffee_corner", "休息角与绿植", 2.1f, 2.3f, 1.3f, 0.9f, false, true, InteriorInteractKind.None, 2);
                        AddProp("prop_server_rack", "服务器数据机柜", 5.2f, northY, 1.4f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_monitor_wall", "多联监控大屏", 7.1f, northY + 0.1f, 1.8f, 0.7f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_sec_console", "安防总控终端", 8.8f, 6.4f, 1.6f, 1.1f, false, true, InteriorInteractKind.CommandSecurityHack, 3);
                        AddProp("prop_sand_table", "战术地形沙盘", 7.0f, 3.6f, 2.1f, 1.2f, false, true, InteriorInteractKind.CommandTacticalMap, 0);
                        AddProp("prop_iron_banner", "铁幕军旗立杆", 11.6f, northY, 1.0f, 0.9f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_officer_desk", "军官指挥办公桌", 12.1f, 6.2f, 1.8f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddStorage(12, 2, StorageSlotKind.MilitaryLocker, true, "司令部·保密军需保险柜");
                        AddStorage(5, 6, StorageSlotKind.Shelf, false, "情报档案柜");
                        spec.VaultLocalTile = new GridPoint(12, 2);
                    }
                    else
                    {
                        AddWall(false, 9, 1, 8, 3);   // East executive suite, door at y=4..6
                        AddWall(true, 1, 5, 8, 4);    // NW server bay vs SW map plaza, door at x=5..7
                        AddProp("prop_monitor_wall", "多联监控大屏", 3.0f, northY + 0.1f, 1.8f, 0.7f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_server_rack", "服务器数据机柜", 7.2f, northY, 1.4f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_sec_console", "安防总控终端", 2.2f, 6.4f, 1.6f, 1.1f, false, true, InteriorInteractKind.CommandSecurityHack, 2);
                        AddProp("prop_sand_table", "战术地形沙盘", 3.5f, 2.4f, 2.1f, 1.2f, false, true, InteriorInteractKind.CommandTacticalMap, 0);
                        AddProp("prop_iron_banner", "铁幕军旗立杆", 1.8f, 2.5f, 1.0f, 0.9f, false, true, InteriorInteractKind.None, 2);
                        AddProp("prop_officer_desk", "军官指挥办公桌", 11.4f, northY, 1.8f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_conf_table", "战术会议桌椅", 11.4f, 2.6f, 1.9f, 1.1f, false, true, InteriorInteractKind.None, 3);
                        AddProp("prop_coffee_corner", "休息角与绿植", 12.3f, 6.3f, 1.3f, 0.9f, false, true, InteriorInteractKind.None, 3);
                        AddStorage(10, 8, StorageSlotKind.MilitaryLocker, true, "铁幕指挥官加密箱");
                        AddStorage(10, 2, StorageSlotKind.Desk, false, "机要传真工作桌");
                        spec.VaultLocalTile = new GridPoint(10, 8);
                    }
                    break;

                case "Hangar": // 16x10 Landmark, 3 distinct interior schemes + 4-dir wall-aligned props
                    if (v == 0)
                    {
                        AddWall(false, 11, 2, 7, 2); // East drone & parts workshop
                        AddProp("prop_mech_bay_floor", "重装检修泊位框", 5.8f, 2.0f, 5.8f, 4.8f, true, false);
                        AddProp("prop_hangar_diag", "载具机甲检修终端", 2.0f, northY, 1.5f, 1.1f, false, true, InteriorInteractKind.HangarVehicleMechBay, 2);
                        AddProp("prop_mech_rack", "机甲装甲备件架", 4.8f, northY, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_welder_cart", "工具车与焊气瓶", 9.0f, northY - 1.2f, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddProp("prop_drone_bench", "无人机机械犬调试台", 13.5f, northY, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_cable_trench", "地面电缆盖板槽", 13.4f, 5.2f, 2.0f, 0.8f, true, false);
                        AddProp("prop_ammo_pallet", "弹药箱堆叠栈板", 13.6f, 2.6f, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddStorage(14, 6, StorageSlotKind.ToolBox, true, "机库精密工兵零件箱");
                        AddStorage(12, 8, StorageSlotKind.MilitaryLocker, true, "机师装备补给柜");
                    }
                    else if (v == 1)
                    {
                        AddWall(false, 5, 2, 7, 2); // West mechanic workshop
                        AddProp("prop_mech_bay_floor", "重装检修泊位框", 10.2f, 2.0f, 5.8f, 4.8f, true, false);
                        AddProp("prop_welder_cart", "工具车与焊气瓶", 2.5f, northY, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 2);
                        AddProp("prop_drone_bench", "无人机机械犬调试台", 2.7f, 2.3f, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 1);
                        AddProp("prop_hangar_diag", "载具机甲检修终端", 7.4f, northY, 1.5f, 1.1f, false, true, InteriorInteractKind.HangarVehicleMechBay, 0);
                        AddProp("prop_mech_rack", "机甲装甲备件架", 10.2f, northY, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_fire_safety", "消防柜与灭火器", 14.0f, northY - 0.6f, 1.6f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddProp("prop_cable_trench", "地面电缆盖板槽", 10.2f, 7.2f, 2.0f, 0.8f, true, false);
                        AddProp("prop_ammo_pallet", "弹药箱堆叠栈板", 13.8f, 2.6f, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddStorage(1, 5, StorageSlotKind.ToolBox, true, "重装维护工具柜");
                        AddStorage(14, 5, StorageSlotKind.MilitaryLocker, true, "外骨骼配件库");
                    }
                    else
                    {
                        AddWall(true, 1, 6, 14, 6); // North back bay workshops with central wide opening
                        AddProp("prop_mech_bay_floor", "重装检修泊位框", 8.0f, 1.7f, 5.8f, 4.4f, true, false);
                        AddProp("prop_hangar_diag", "载具机甲检修终端", 2.3f, northY, 1.5f, 1.1f, false, true, InteriorInteractKind.HangarVehicleMechBay, 2);
                        AddProp("prop_mech_rack", "机甲装甲备件架", 4.8f, northY, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_welder_cart", "工具车与焊气瓶", 10.6f, northY, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 0);
                        AddProp("prop_drone_bench", "无人机机械犬调试台", 13.6f, northY, 1.9f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddProp("prop_ammo_pallet", "弹药箱堆叠栈板", 2.2f, 2.5f, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 2);
                        AddProp("prop_fire_safety", "消防柜与灭火器", 13.6f, 2.5f, 1.6f, 1.0f, false, true, InteriorInteractKind.None, 3);
                        AddStorage(14, 5, StorageSlotKind.ToolBox, true, "重型构件补给箱");
                        AddStorage(2, 5, StorageSlotKind.MilitaryLocker, true, "机甲飞行员装备柜");
                    }
                    break;

                case "ArmoryVault": // Modular random size: South security airlock + Infrared Laser Tripwire + Armory/Workbench zones
                {
                    int splitX = ChooseSafeVerticalSplitX(w / 2);
                    int hDoorOff = ClampInt(doorTileL - 1, 0, Math.Max(0, w - 4));
                    AddWall(true, 1, 3, w - 2, hDoorOff);
                    AddWall(false, splitX, 3, h - 4, 1);

                    spec.HasLaserTripwire = true;
                    spec.LaserLocalX0 = 1.4f;
                    spec.LaserLocalX1 = w - 1.4f;
                    spec.LaserLocalY = 2.45f;
                    AddProp("prop_laser_emitter", "红外警戒发射器", 1.35f, 2.35f, 0.7f, 0.6f, false, false, InteriorInteractKind.None, 2);
                    AddProp("prop_laser_emitter", "红外警戒发射器", w - 1.35f, 2.35f, 0.7f, 0.6f, false, false, InteriorInteractKind.None, 3);

                    AddProp("prop_gun_rack", "立式步枪枪架", 2.1f, northY, 1.3f, 1.0f, false, true, InteriorInteractKind.None, 0);
                    if (splitX >= 5) AddProp("prop_gun_rack", "立式步枪枪架", 3.6f, northY, 1.3f, 1.0f, false, true, InteriorInteractKind.None, 0);
                    AddProp("prop_armor_stand", "防弹衣展示架", 1.9f, Math.Max(4.2f, northY - 2.3f), 1.0f, 0.9f, false, true, InteriorInteractKind.None, 2);

                    AddProp("prop_weapon_bench", "军用枪械维护台", w - 2.2f, northY, 1.9f, 1.1f, false, true, InteriorInteractKind.ArmoryWeaponBench, 0);
                    AddProp("prop_ammo_pallet", "弹药箱堆叠栈板", w - 2.1f, Math.Max(4.2f, northY - 2.4f), 1.7f, 1.0f, false, true, InteriorInteractKind.None, 3);
                    if (h >= 10) AddProp("prop_fire_safety", "消防柜与灭火器", splitX + 1.6f, Math.Max(4.2f, northY - 2.4f), 1.6f, 1.0f, false, true, InteriorInteractKind.None, 2);

                    int vx = ClampInt(splitX - 1, 2, w - 3);
                    int vy = Math.Max(3, h - 3);
                    spec.VaultLocalTile = new GridPoint(vx, vy);
                    AddStorage(splitX + 1, vy, StorageSlotKind.MilitaryLocker, true, "军械库·步枪枪柜");
                    AddStorage(w - 2, 4, StorageSlotKind.ToolBox, true, "军械维护工具箱");
                    break;
                }

                case "PowerHouse": // Modular random size: West Generator Hall + East Control/Switchgear & Charger Room
                {
                    int splitX = ChooseSafeVerticalSplitX(w / 2);
                    AddWall(false, splitX, 1, h - 2, Math.Max(1, (h - 2) / 2 - 1));
                    AddProp("prop_diesel_gen", "军绿柴油发电机", 2.2f, northY, 1.6f, 1.1f, false, true, InteriorInteractKind.None, 0);
                    AddProp("prop_cable_trench", "地面电缆盖板槽", 2.5f, Math.Max(3.1f, northY * 0.52f), 2.0f, 0.8f, true, false, InteriorInteractKind.None, 0);
                    AddProp("prop_transformer", "工业稳压变压器", 2.1f, 2.0f, 1.5f, 1.1f, false, true, InteriorInteractKind.None, 1);

                    AddProp("prop_hv_switchgear", "高压开关配电柜", splitX + 1.5f, northY, 1.3f, 1.0f, false, true, InteriorInteractKind.None, 0);
                    AddProp("prop_charger_station", "军用大功率充电桩", w - 1.8f, northY, 1.4f, 1.1f, false, true, InteriorInteractKind.PowerBatteryCharger, 3);
                    AddProp("prop_breaker_on", "主配电紧急拉闸开关", w - 1.7f, 2.2f, 1.0f, 0.9f, false, true, InteriorInteractKind.PowerBreakerSwitch, 3);
                    AddProp("prop_fire_safety", "消防柜与灭火器", 2.1f, 4.35f, 1.5f, 1.0f, false, true, InteriorInteractKind.None, 2);
                    AddStorage(w - 2, 4, StorageSlotKind.ToolBox, true, "高压电工零件箱");
                    AddStorage(1, 4, StorageSlotKind.Shelf, false, "备品线缆货架");
                    break;
                }

                case "MedPost": // Modular random size: Treatment Surgical Bay + Observation Ward
                {
                    int splitX = ChooseSafeVerticalSplitX(w / 2);
                    AddWall(false, splitX, 1, h - 2, Math.Max(1, (h - 2) / 2 - 1));
                    AddProp("prop_med_surgical", "通电野战急救台", 2.3f, northY, 1.9f, 1.1f, false, true, InteriorInteractKind.MedSurgicalHeal, 0);
                    AddProp("prop_med_iv_cart", "输液监护推车", 1.9f, 4.0f, 1.3f, 1.0f, false, true, InteriorInteractKind.None, 2);
                    AddProp("prop_med_triage", "分诊登记桌", Math.Min(splitX - 1.3f, 2.5f), 1.9f, 1.7f, 1.0f, false, true, InteriorInteractKind.None, 1);

                    AddProp("prop_med_cot", "围帘野战病床", w - 2.0f, northY, 1.9f, 1.1f, false, true, InteriorInteractKind.None, 3);
                    AddProp("prop_med_cot", "围帘野战病床", w - 2.0f, 2.2f, 1.9f, 1.1f, false, true, InteriorInteractKind.None, 3);
                    AddStorage(w - 2, h / 2, StorageSlotKind.MedBox, true, "恒温药品冷藏柜");
                    AddStorage(1, 5, StorageSlotKind.MedBox, true, "战地急救药箱");
                    break;
                }

                case "Barracks": // Modular random size: Dormitory Bays + Mess Hall & Rec Corner
                default:
                {
                    int splitX = ChooseSafeVerticalSplitX(w / 2);
                    AddWall(false, splitX, 1, h - 2, Math.Max(1, (h - 2) / 2 - 1));

                    int bedCols = splitX >= 7 ? 3 : 2;
                    for (int bc = 0; bc < bedCols; bc++)
                    {
                        float bx = 1.95f + bc * 2.15f;
                        if (bx > splitX - 1.3f) break;
                        AddProp(
                            "prop_bunk_bed",
                            bc == 0 ? "军用行军床铺" : "双层军用行军床",
                            bx, northY - 0.1f, 1.15f, 1.7f, false, true,
                            bc == 0 ? InteriorInteractKind.BarracksRestBed : InteriorInteractKind.None,
                            bc == 0 ? 0 : 2);
                    }
                    AddProp("prop_gear_cubby", "背囊军靴置物架", 2.2f, 2.0f, 1.8f, 1.0f, false, true, InteriorInteractKind.None, 1);

                    AddProp("prop_roster_board", "值班排班黑板", splitX + 2.0f, northY + 0.1f, 1.7f, 0.8f, false, true, InteriorInteractKind.None, 0);
                    AddProp("prop_water_ration", "保温饮水餐箱", w - 1.7f, northY, 1.1f, 1.0f, false, true, InteriorInteractKind.BarracksFoodWater, 3);
                    AddProp("prop_mess_table", "食堂长条餐桌", splitX + 2.3f, Math.Max(2.6f, northY * 0.52f), 2.0f, 1.1f, false, true, InteriorInteractKind.None, 0);
                    AddProp("prop_rec_desk", "电视收音机休息桌", w - 2.1f, 2.1f, 1.8f, 1.0f, false, true, InteriorInteractKind.None, 3);
                    if (h >= 10) AddProp("prop_coffee_corner", "休息角圆桌", splitX + 1.8f, 2.0f, 1.3f, 0.9f, false, true, InteriorInteractKind.None, 2);

                    AddStorage(splitX - 1, 2, StorageSlotKind.MilitaryLocker, true, "士兵内务储物柜");
                    AddStorage(w - 2, h - 3, StorageSlotKind.MilitaryLocker, true, "连队备品储物柜");
                    break;
                }
            }

            // Scatter 2..4 modular rooftop props on roofs (MedPost gets crisp AC/solar without covering roof cross)
            if (spec.IsModular)
            {
                string[] pool = spec.RoleTag == "MedPost"
                    ? new[] { "mod_rooftop_ac", "mod_rooftop_solar" }
                    : new[] { "mod_rooftop_ac", "mod_rooftop_vent", "mod_rooftop_dish", "mod_rooftop_solar", "mod_rooftop_sandbag" };
                int cwPx = w * 32;
                int chPx = (h + spec.RoofNorthExtra) * 32;
                int roofBotPx = chPx - 98;
                int cnt = bRng.Next(2, w >= 14 ? 5 : 4);
                var usedRects = new List<GridRect>();
                for (int rIdx = 0; rIdx < cnt; rIdx++)
                {
                    string spName = pool[bRng.Next(pool.Length)];
                    for (int tries = 0; tries < 10; tries++)
                    {
                        int rxPx = bRng.Next(28, Math.Max(32, cwPx - 78));
                        int ryPx = bRng.Next(26, Math.Max(34, roofBotPx - 58));
                        if (spec.RoleTag == "MedPost" && Math.Abs(rxPx - cwPx / 2 + 22) < 42 && Math.Abs(ryPx - roofBotPx / 2 + 20) < 42)
                            continue;
                        var cand = new GridRect(rxPx, ryPx, 52, 44);
                        bool clash = false;
                        for (int u = 0; u < usedRects.Count; u++)
                        {
                            var ur = usedRects[u];
                            if (cand.X < ur.X + ur.W + 12 && cand.X + cand.W + 12 > ur.X &&
                                cand.Y < ur.Y + ur.H + 10 && cand.Y + cand.H + 10 > ur.Y)
                            {
                                clash = true;
                                break;
                            }
                        }
                        if (!clash)
                        {
                            usedRects.Add(cand);
                            spec.RooftopProps.Add(new RooftopPropSpec
                            {
                                SpriteName = spName,
                                OffsetXpx = rxPx,
                                OffsetYpx = ryPx,
                            });
                            break;
                        }
                    }
                }
            }
        }

        private static float ClampFloat(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static bool TryFindClearRectInRegion(
            CitadelLayoutPlan plan, List<GridRect> reserved,
            int w, int h, int doorW,
            int minX, int minY, int maxX, int maxY,
            int attrX, int attrY, int padX, int padSouth, int padNorth,
            int cw, int ch, Random rng, out GridRect result)
        {
            result = default;
            int bestScore = int.MaxValue;
            bool found = false;

            int limX = maxX - w;
            int limY = maxY - h;
            if (limX < minX || limY < minY) return false;

            bool IsSpotValid(int x, int y)
            {
                if (plan.Is2x2)
                {
                    if ((x < cw + 4 && x + w > cw - 4) || (y < ch + 5 && y + h > ch - 5))
                        return false;
                }
                return IsRectFreeAsymmetric(x, y, w, h, reserved, padX, padSouth, padNorth);
            }

            // Phase 1: Randomized exploration attracted to preferred sector/angle
            for (int attempt = 0; attempt < 160; attempt++)
            {
                int x, y;
                if (attempt < 80)
                {
                    int span = 16 + (attempt / 2);
                    x = rng.Next(Math.Max(minX, attrX - w / 2 - span), Math.Min(limX, attrX - w / 2 + span) + 1);
                    y = rng.Next(Math.Max(minY, attrY - h / 2 - span), Math.Min(limY, attrY - h / 2 + span) + 1);
                }
                else
                {
                    x = rng.Next(minX, limX + 1);
                    y = rng.Next(minY, limY + 1);
                }

                if (!IsSpotValid(x, y)) continue;

                int dist = Math.Abs(x + w / 2 - attrX) + Math.Abs(y + h / 2 - attrY);
                if (dist < bestScore)
                {
                    bestScore = dist;
                    result = new GridRect(x, y, w, h);
                    found = true;
                }
            }

            if (found) return true;

            // Phase 2: Deterministic exhaustive scan guarantee (step 2, then step 1) so required buildings never drop
            for (int step = 2; step >= 1 && !found; step--)
            {
                for (int y = minY; y <= limY; y += step)
                {
                    for (int x = minX; x <= limX; x += step)
                    {
                        if (!IsSpotValid(x, y)) continue;
                        int dist = Math.Abs(x + w / 2 - attrX) + Math.Abs(y + h / 2 - attrY);
                        if (dist < bestScore)
                        {
                            bestScore = dist;
                            result = new GridRect(x, y, w, h);
                            found = true;
                        }
                    }
                }
            }

            return found;
        }

        private static bool IsRectFreeAsymmetric(
            int x, int y, int w, int h, List<GridRect> reserved, int padX, int padSouth, int padNorth)
        {
            for (int i = 0; i < reserved.Count; i++)
            {
                var r = reserved[i];
                if (x < r.X + r.W + padX &&
                    x + w + padX > r.X &&
                    y < r.Y + r.H + padNorth &&
                    y + h + padSouth > r.Y)
                {
                    return false;
                }
            }
            return true;
        }

        private static void BuildOrganicYardMask(CitadelLayoutPlan plan, Random rng)
        {
            int fw = plan.FullW;
            int fh = plan.FullH;
            bool ortho = plan.Style != null && plan.Style.OrthogonalBastionPerimeter;
            int edgeMargin = ortho ? 8 : 4;

            void StampInflatedRect(int rx, int ry, int rw, int rh, int pad, int chamfer)
            {
                int x0 = Math.Max(edgeMargin, rx - pad);
                int y0 = Math.Max(edgeMargin, ry - pad);
                int x1 = Math.Min(fw - 1 - edgeMargin, rx + rw - 1 + pad);
                int y1 = Math.Min(fh - 1 - edgeMargin, ry + rh - 1 + pad);
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        if (chamfer > 0)
                        {
                            int dx = Math.Min(x - x0, x1 - x);
                            int dy = Math.Min(y - y0, y1 - y);
                            if (dx + dy < chamfer) continue;
                        }
                        plan.YardMask[x, y] = true;
                    }
                }
            }

            if (ortho)
            {
                StampInflatedRect(plan.PlazaRect.X, plan.PlazaRect.Y, plan.PlazaRect.W, plan.PlazaRect.H, 8, 0);
                StampInflatedRect(plan.PowerPadRect.X, plan.PowerPadRect.Y, plan.PowerPadRect.W, plan.PowerPadRect.H, 6, 0);
            }
            else
            {
                StampInflatedRect(plan.PlazaRect.X, plan.PlazaRect.Y, plan.PlazaRect.W, plan.PlazaRect.H, 10, 4);
                StampInflatedRect(plan.PowerPadRect.X, plan.PowerPadRect.Y, plan.PowerPadRect.W, plan.PowerPadRect.H, 8, 3);
            }

            var centers = new List<GridPoint>
            {
                new GridPoint(plan.PlazaRect.CenterX, plan.PlazaRect.CenterY),
                new GridPoint(plan.PowerPadRect.CenterX, plan.PowerPadRect.CenterY),
            };

            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                int pad = ortho ? rng.Next(5, 8) : rng.Next(7, 11);
                int chamf = ortho ? 0 : rng.Next(3, 6);
                StampInflatedRect(b.X, b.Y, b.W, b.H, pad, chamf);
                centers.Add(new GridPoint(b.X + b.W / 2, b.Y + b.H / 2));
            }

            // Stamp BuildingClearanceMask + 1-tile outer ring so perimeter walls sit STRICTLY outside clearance
            EnforceBuildingClearanceOnYard(plan, edgeMargin);

            // Connect building/plaza lobes along MST corridors
            int n = centers.Count;
            var inTree = new bool[n];
            inTree[0] = true;
            for (int step = 1; step < n; step++)
            {
                int bestU = 0, bestV = 1, bestD = int.MaxValue;
                for (int u = 0; u < n; u++)
                {
                    if (!inTree[u]) continue;
                    for (int v = 0; v < n; v++)
                    {
                        if (inTree[v]) continue;
                        int d = Math.Abs(centers[u].X - centers[v].X) + Math.Abs(centers[u].Y - centers[v].Y);
                        if (d < bestD) { bestD = d; bestU = u; bestV = v; }
                    }
                }
                inTree[bestV] = true;
                if (ortho)
                    StampOrthogonalCorridor(plan, centers[bestU], centers[bestV], 5, edgeMargin);
                else
                    StampThickCorridor(plan, centers[bestU], centers[bestV], rng.Next(6, 9), edgeMargin);
            }

            int midX = plan.PlazaRect.CenterX;
            int midY = plan.PlazaRect.CenterY;
            if (ortho)
            {
                // Fill unified compound courtyard bounding hull so perimeter walls never cave deeply inward exposing wild dirt
                int minAllX = Math.Min(plan.PlazaRect.X, plan.PowerPadRect.X);
                int minAllY = Math.Min(plan.PlazaRect.Y, plan.PowerPadRect.Y);
                int maxAllX = Math.Max(plan.PlazaRect.X + plan.PlazaRect.W - 1, plan.PowerPadRect.X + plan.PowerPadRect.W - 1);
                int maxAllY = Math.Max(plan.PlazaRect.Y + plan.PlazaRect.H - 1, plan.PowerPadRect.Y + plan.PowerPadRect.H - 1);
                for (int i = 0; i < plan.Buildings.Count; i++)
                {
                    var b = plan.Buildings[i];
                    if (b.X < minAllX) minAllX = b.X;
                    if (b.Y < minAllY) minAllY = b.Y;
                    if (b.X + b.W - 1 > maxAllX) maxAllX = b.X + b.W - 1;
                    if (b.Y + b.H - 1 > maxAllY) maxAllY = b.Y + b.H - 1;
                }

                if (!plan.Is2x2)
                {
                    // Multi-wing asymmetric bastion footprint: envelope each building + plaza + power pad + connecting concourses
                    // so the compound breaks out of the boxy square silhouette while avoiding narrow wild dirt pockets inside walls.
                    for (int i = 0; i < plan.Buildings.Count; i++)
                    {
                        var b = plan.Buildings[i];
                        StampInflatedRect(b.X, b.Y, b.W, b.H, 4, 0);
                        if (b.VoxelBlueprintTag == "Voxel_HeavyHangar")
                        {
                            int ax0 = ClampInt(b.X + 1, edgeMargin, fw - edgeMargin - 1);
                            int ax1 = ClampInt(b.X + b.W - 2, edgeMargin, fw - edgeMargin - 1);
                            int ay0 = ClampInt(b.Y - 21, edgeMargin, fh - edgeMargin - 1);
                            int ay1 = ClampInt(b.Y, edgeMargin, fh - edgeMargin - 1);
                            for (int yy = ay0; yy <= ay1; yy++)
                                for (int xx = ax0; xx <= ax1; xx++)
                                    plan.YardMask[xx, yy] = true;
                        }
                        StampOrthogonalCorridor(plan, new GridPoint(midX, midY), new GridPoint(b.X + b.W / 2, b.Y + b.H / 2), 6, edgeMargin);
                    }
                    StampInflatedRect(plan.PlazaRect.X, plan.PlazaRect.Y, plan.PlazaRect.W, plan.PlazaRect.H, 5, 0);
                    StampInflatedRect(plan.PowerPadRect.X, plan.PowerPadRect.Y, plan.PowerPadRect.W, plan.PowerPadRect.H, 4, 0);
                    StampOrthogonalCorridor(plan, new GridPoint(midX, midY), new GridPoint(plan.PowerPadRect.CenterX, plan.PowerPadRect.CenterY), 5, edgeMargin);

                    // Protrude a fortified bastion barbican wing toward the main approach gate side
                    int gx0 = ClampInt(midX - 9, edgeMargin, fw - edgeMargin - 1);
                    int gx1 = ClampInt(midX + 9, edgeMargin, fw - edgeMargin - 1);
                    int gy0 = ClampInt(midY - 9, edgeMargin, fh - edgeMargin - 1);
                    int gy1 = ClampInt(midY + 9, edgeMargin, fh - edgeMargin - 1);
                    if (plan.GateSide == 0)
                        for (int yy = edgeMargin + 1; yy <= ClampInt(minAllY + 6, edgeMargin + 1, fh - edgeMargin - 1); yy++)
                            for (int xx = gx0; xx <= gx1; xx++) plan.YardMask[xx, yy] = true;
                    else if (plan.GateSide == 1)
                        for (int yy = ClampInt(maxAllY - 6, edgeMargin, fh - edgeMargin - 2); yy <= fh - edgeMargin - 2; yy++)
                            for (int xx = gx0; xx <= gx1; xx++) plan.YardMask[xx, yy] = true;
                    else if (plan.GateSide == 2)
                        for (int yy = gy0; yy <= gy1; yy++)
                            for (int xx = edgeMargin + 1; xx <= ClampInt(minAllX + 6, edgeMargin + 1, fw - edgeMargin - 1); xx++) plan.YardMask[xx, yy] = true;
                    else
                        for (int yy = gy0; yy <= gy1; yy++)
                            for (int xx = ClampInt(maxAllX - 6, edgeMargin, fw - edgeMargin - 2); xx <= fw - edgeMargin - 2; xx++) plan.YardMask[xx, yy] = true;

                    // Seal narrow <= 14-tile concave slots between adjacent wings while preserving wide corner setbacks
                    for (int pass = 0; pass < 2; pass++)
                    {
                        for (int yy = edgeMargin; yy < fh - edgeMargin; yy++)
                        {
                            int lastTrue = -1;
                            for (int xx = edgeMargin; xx < fw - edgeMargin; xx++)
                            {
                                if (plan.YardMask[xx, yy])
                                {
                                    if (lastTrue >= 0 && xx - lastTrue > 1 && xx - lastTrue <= 15)
                                        for (int fx = lastTrue + 1; fx < xx; fx++) plan.YardMask[fx, yy] = true;
                                    lastTrue = xx;
                                }
                            }
                        }
                        for (int xx = edgeMargin; xx < fw - edgeMargin; xx++)
                        {
                            int lastTrue = -1;
                            for (int yy = edgeMargin; yy < fh - edgeMargin; yy++)
                            {
                                if (plan.YardMask[xx, yy])
                                {
                                    if (lastTrue >= 0 && yy - lastTrue > 1 && yy - lastTrue <= 15)
                                        for (int fy = lastTrue + 1; fy < yy; fy++) plan.YardMask[xx, fy] = true;
                                    lastTrue = yy;
                                }
                            }
                        }
                    }
                }
                else
                {
                    for (int qdx = 0; qdx <= 1; qdx++)
                    {
                        for (int qdy = 0; qdy <= 1; qdy++)
                        {
                            int qx0 = int.MaxValue, qy0 = int.MaxValue, qx1 = int.MinValue, qy1 = int.MinValue;
                            for (int i = 0; i < plan.Buildings.Count; i++)
                            {
                                var b = plan.Buildings[i];
                                if (b.QuadrantDx != qdx || b.QuadrantDy != qdy) continue;
                                if (b.X < qx0) qx0 = b.X;
                                if (b.Y < qy0) qy0 = b.Y;
                                if (b.X + b.W - 1 > qx1) qx1 = b.X + b.W - 1;
                                if (b.Y + b.H - 1 > qy1) qy1 = b.Y + b.H - 1;
                            }
                            if (qx0 <= qx1 && qy0 <= qy1)
                                StampInflatedRect(qx0, qy0, qx1 - qx0 + 1, qy1 - qy0 + 1, 3, 0);
                        }
                    }

                    int coreX0 = minAllX + 4;
                    int coreY0 = minAllY + 4;
                    int coreX1 = maxAllX - 4;
                    int coreY1 = maxAllY - 4;
                    if (coreX0 <= coreX1 && coreY0 <= coreY1)
                        StampInflatedRect(coreX0, coreY0, coreX1 - coreX0 + 1, coreY1 - coreY0 + 1, 0, 0);
                }

                int halfSpan = plan.Is2x2 ? 11 : 9;
                int depth = 13;
                if (plan.GateSide == 0)
                {
                    int bx = ClampInt(midX + rng.Next(-6, 7), edgeMargin + halfSpan + 4, fw - edgeMargin - halfSpan - 5);
                    StampInflatedRect(bx - halfSpan, edgeMargin, halfSpan * 2 + 1, depth, 0, 0);
                    StampOrthogonalCorridor(plan, centers[0], new GridPoint(bx, edgeMargin + 6), 5, edgeMargin);
                }
                else if (plan.GateSide == 1)
                {
                    int bx = ClampInt(midX + rng.Next(-6, 7), edgeMargin + halfSpan + 4, fw - edgeMargin - halfSpan - 5);
                    StampInflatedRect(bx - halfSpan, fh - edgeMargin - depth, halfSpan * 2 + 1, depth, 0, 0);
                    StampOrthogonalCorridor(plan, centers[0], new GridPoint(bx, fh - edgeMargin - 7), 5, edgeMargin);
                }
                else if (plan.GateSide == 2)
                {
                    int by = ClampInt(midY + rng.Next(-6, 7), edgeMargin + halfSpan + 4, fh - edgeMargin - halfSpan - 5);
                    StampInflatedRect(edgeMargin, by - halfSpan, depth, halfSpan * 2 + 1, 0, 0);
                    StampOrthogonalCorridor(plan, centers[0], new GridPoint(edgeMargin + 6, by), 5, edgeMargin);
                }
                else
                {
                    int by = ClampInt(midY + rng.Next(-6, 7), edgeMargin + halfSpan + 4, fh - edgeMargin - halfSpan - 5);
                    StampInflatedRect(fw - edgeMargin - depth, by - halfSpan, depth, halfSpan * 2 + 1, 0, 0);
                    StampOrthogonalCorridor(plan, centers[0], new GridPoint(fw - edgeMargin - 7, by), 5, edgeMargin);
                }

                QuantizeToMacroOrthogonalGrid(plan.YardMask, plan.BuildingClearanceMask, fw, fh, edgeMargin, cellSize: 4);
                EnforceBuildingClearanceOnYard(plan, edgeMargin);
                FloodFillInteriorHoles(plan.YardMask, fw, fh);
                EnforceOrthogonalMinimumRun(plan.YardMask, plan.BuildingClearanceMask, fw, fh, edgeMargin, 8);
                EnforceBuildingClearanceOnYard(plan, edgeMargin);
                FloodFillInteriorHoles(plan.YardMask, fw, fh);
            }
            else
            {
                GridPoint gateBastion;
                if (plan.GateSide == 0) gateBastion = new GridPoint(ClampInt(midX + rng.Next(-10, 11), 22, fw - 22), 11);
                else if (plan.GateSide == 1) gateBastion = new GridPoint(ClampInt(midX + rng.Next(-10, 11), 22, fw - 22), fh - 12);
                else if (plan.GateSide == 2) gateBastion = new GridPoint(11, ClampInt(midY + rng.Next(-10, 11), 22, fh - 22));
                else gateBastion = new GridPoint(fw - 12, ClampInt(midY + rng.Next(-10, 11), 22, fh - 22));

                StampInflatedRect(gateBastion.X - 6, gateBastion.Y - 6, 12, 12, 3, 2);
                StampThickCorridor(plan, centers[0], gateBastion, 7, edgeMargin);

                SmoothYardMask(plan, edgeMargin);
                EnforceBuildingClearanceOnYard(plan, edgeMargin);
            }
        }

        private static void EnforceBuildingClearanceOnYard(CitadelLayoutPlan plan, int edgeMargin)
        {
            int fw = plan.FullW;
            int fh = plan.FullH;
            for (int y = edgeMargin; y < fh - edgeMargin; y++)
            {
                for (int x = edgeMargin; x < fw - edgeMargin; x++)
                {
                    if (!plan.BuildingClearanceMask[x, y]) continue;
                    // Include 1-tile outer collar around BuildingClearanceMask inside YardMask
                    // so perimeter boundary walls sit strictly OUTSIDE BuildingClearanceMask!
                    int x0 = Math.Max(edgeMargin, x - 1);
                    int x1 = Math.Min(fw - 1 - edgeMargin, x + 1);
                    int y0 = Math.Max(edgeMargin, y - 1);
                    int y1 = Math.Min(fh - 1 - edgeMargin, y + 1);
                    for (int yy = y0; yy <= y1; yy++)
                        for (int xx = x0; xx <= x1; xx++)
                            plan.YardMask[xx, yy] = true;
                }
            }
        }

        private static void QuantizeToMacroOrthogonalGrid(
            bool[,] mask, bool[,] clearMask, int fw, int fh, int edgeMargin, int cellSize)
        {
            int innerW = fw - edgeMargin * 2;
            int innerH = fh - edgeMargin * 2;
            int mw = Math.Max(1, innerW / cellSize);
            int mh = Math.Max(1, innerH / cellSize);
            var macro = new bool[mw, mh];

            for (int my = 0; my < mh; my++)
            {
                int y0 = edgeMargin + my * cellSize;
                int y1 = Math.Min(fh - edgeMargin, y0 + cellSize);
                for (int mx = 0; mx < mw; mx++)
                {
                    int x0 = edgeMargin + mx * cellSize;
                    int x1 = Math.Min(fw - edgeMargin, x0 + cellSize);
                    int hits = 0;
                    bool hasClear = false;
                    for (int y = y0; y < y1; y++)
                    {
                        for (int x = x0; x < x1; x++)
                        {
                            if (clearMask[x, y]) hasClear = true;
                            if (mask[x, y]) hits++;
                        }
                    }
                    if (hasClear || hits >= 4) macro[mx, my] = true;
                }
            }

            var closed = (bool[,])macro.Clone();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int my = 1; my < mh - 1; my++)
                {
                    for (int mx = 1; mx < mw - 1; mx++)
                    {
                        if (closed[mx, my]) continue;
                        int n4 = (closed[mx - 1, my] ? 1 : 0) + (closed[mx + 1, my] ? 1 : 0) +
                                 (closed[mx, my - 1] ? 1 : 0) + (closed[mx, my + 1] ? 1 : 0);
                        if (n4 >= 3 || (closed[mx - 1, my] && closed[mx + 1, my]) || (closed[mx, my - 1] && closed[mx, my + 1]))
                            macro[mx, my] = true;
                    }
                }
                closed = (bool[,])macro.Clone();
            }

            Array.Clear(mask, 0, mask.Length);
            for (int my = 0; my < mh; my++)
            {
                int y0 = edgeMargin + my * cellSize;
                int y1 = Math.Min(fh - edgeMargin, y0 + cellSize);
                for (int mx = 0; mx < mw; mx++)
                {
                    if (!macro[mx, my]) continue;
                    int x0 = edgeMargin + mx * cellSize;
                    int x1 = Math.Min(fw - edgeMargin, x0 + cellSize);
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                            mask[x, y] = true;
                }
            }

            for (int y = edgeMargin; y < fh - edgeMargin; y++)
                for (int x = edgeMargin; x < fw - edgeMargin; x++)
                    if (clearMask[x, y]) mask[x, y] = true;
        }

        private static void StampOrthogonalCorridor(CitadelLayoutPlan plan, GridPoint a, GridPoint b, int halfW, int edgeMargin)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int minX1 = Math.Max(edgeMargin, Math.Min(a.X, b.X) - halfW);
            int maxX1 = Math.Min(fw - 1 - edgeMargin, Math.Max(a.X, b.X) + halfW);
            int minY1 = Math.Max(edgeMargin, a.Y - halfW);
            int maxY1 = Math.Min(fh - 1 - edgeMargin, a.Y + halfW);
            for (int y = minY1; y <= maxY1; y++)
                for (int x = minX1; x <= maxX1; x++)
                    plan.YardMask[x, y] = true;

            int minX2 = Math.Max(edgeMargin, b.X - halfW);
            int maxX2 = Math.Min(fw - 1 - edgeMargin, b.X + halfW);
            int minY2 = Math.Max(edgeMargin, Math.Min(a.Y, b.Y) - halfW);
            int maxY2 = Math.Min(fh - 1 - edgeMargin, Math.Max(a.Y, b.Y) + halfW);
            for (int y = minY2; y <= maxY2; y++)
                for (int x = minX2; x <= maxX2; x++)
                    plan.YardMask[x, y] = true;
        }

        private static void FloodFillInteriorHoles(bool[,] mask, int fw, int fh)
        {
            var visited = new bool[fw, fh];
            var q = new Queue<int>(fw * 4);
            void EnqueueIfOut(int x, int y)
            {
                if (x < 0 || x >= fw || y < 0 || y >= fh) return;
                if (visited[x, y] || mask[x, y]) return;
                visited[x, y] = true;
                q.Enqueue(y * fw + x);
            }

            for (int x = 0; x < fw; x++) { EnqueueIfOut(x, 0); EnqueueIfOut(x, fh - 1); }
            for (int y = 0; y < fh; y++) { EnqueueIfOut(0, y); EnqueueIfOut(fw - 1, y); }

            while (q.Count > 0)
            {
                int idx = q.Dequeue();
                int x = idx % fw;
                int y = idx / fw;
                EnqueueIfOut(x - 1, y);
                EnqueueIfOut(x + 1, y);
                EnqueueIfOut(x, y - 1);
                EnqueueIfOut(x, y + 1);
            }

            for (int y = 0; y < fh; y++)
            {
                for (int x = 0; x < fw; x++)
                {
                    if (!mask[x, y] && !visited[x, y]) mask[x, y] = true;
                }
            }
        }

        private static void EnforceOrthogonalMinimumRun(
            bool[,] mask, bool[,] clearMask, int fw, int fh, int edgeMargin, int minRun)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                bool changed = false;

                for (int y = edgeMargin; y < fh - edgeMargin; y++)
                {
                    int x = edgeMargin;
                    while (x < fw - edgeMargin)
                    {
                        bool val = mask[x, y];
                        int start = x;
                        while (x < fw - edgeMargin && mask[x, y] == val) x++;
                        int run = x - start;
                        if (run >= minRun) continue;

                        if (!val && start > edgeMargin && x < fw - edgeMargin)
                        {
                            for (int k = start; k < x; k++) mask[k, y] = true;
                            changed = true;
                        }
                        else if (val)
                        {
                            bool hasClear = false;
                            for (int k = start; k < x; k++)
                            {
                                if (clearMask[k, y] || clearMask[k, y - 1] || clearMask[k, y + 1])
                                {
                                    hasClear = true;
                                    break;
                                }
                            }
                            if (!hasClear)
                            {
                                bool adjInside = false;
                                for (int k = start; k < x; k++)
                                    if (mask[k, y - 1] && mask[k, y + 1]) { adjInside = true; break; }
                                if (!adjInside)
                                {
                                    for (int k = start; k < x; k++) mask[k, y] = false;
                                    changed = true;
                                }
                            }
                        }
                    }
                }

                for (int x = edgeMargin; x < fw - edgeMargin; x++)
                {
                    int y = edgeMargin;
                    while (y < fh - edgeMargin)
                    {
                        bool val = mask[x, y];
                        int start = y;
                        while (y < fh - edgeMargin && mask[x, y] == val) y++;
                        int run = y - start;
                        if (run >= minRun) continue;

                        if (!val && start > edgeMargin && y < fh - edgeMargin)
                        {
                            for (int k = start; k < y; k++) mask[x, k] = true;
                            changed = true;
                        }
                        else if (val)
                        {
                            bool hasClear = false;
                            for (int k = start; k < y; k++)
                            {
                                if (clearMask[x, k] || clearMask[x - 1, k] || clearMask[x + 1, k])
                                {
                                    hasClear = true;
                                    break;
                                }
                            }
                            if (!hasClear)
                            {
                                bool adjInside = false;
                                for (int k = start; k < y; k++)
                                    if (mask[x - 1, k] && mask[x + 1, k]) { adjInside = true; break; }
                                if (!adjInside)
                                {
                                    for (int k = start; k < y; k++) mask[x, k] = false;
                                    changed = true;
                                }
                            }
                        }
                    }
                }

                if (!changed) break;
            }
        }

        private static void StampThickCorridor(CitadelLayoutPlan plan, GridPoint a, GridPoint b, int halfW, int edgeMargin)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int steps = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) + 1;
            for (int s = 0; s <= steps; s++)
            {
                float t = steps > 0 ? s / (float)steps : 0f;
                int cx = (int)Math.Round(a.X + (b.X - a.X) * t);
                int cy = (int)Math.Round(a.Y + (b.Y - a.Y) * t);
                for (int dy = -halfW; dy <= halfW; dy++)
                {
                    int yy = cy + dy;
                    if (yy < edgeMargin || yy >= fh - edgeMargin) continue;
                    for (int dx = -halfW; dx <= halfW; dx++)
                    {
                        int xx = cx + dx;
                        if (xx < edgeMargin || xx >= fw - edgeMargin) continue;
                        if (Math.Abs(dx) + Math.Abs(dy) <= halfW + 3)
                            plan.YardMask[xx, yy] = true;
                    }
                }
            }
        }

        private static void SmoothYardMask(CitadelLayoutPlan plan, int edgeMargin)
        {
            int fw = plan.FullW, fh = plan.FullH;
            var buf = new bool[fw, fh];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = edgeMargin; y < fh - edgeMargin; y++)
                {
                    for (int x = edgeMargin; x < fw - edgeMargin; x++)
                    {
                        int n = 0;
                        if (plan.YardMask[x - 1, y]) n++;
                        if (plan.YardMask[x + 1, y]) n++;
                        if (plan.YardMask[x, y - 1]) n++;
                        if (plan.YardMask[x, y + 1]) n++;
                        bool cur = plan.YardMask[x, y];
                        buf[x, y] = cur ? (n >= 2) : (n >= 3);
                    }
                }
                for (int y = edgeMargin; y < fh - edgeMargin; y++)
                {
                    for (int x = edgeMargin; x < fw - edgeMargin; x++)
                    {
                        plan.YardMask[x, y] = buf[x, y] || plan.BuildingClearanceMask[x, y];
                    }
                }
            }
        }

        private static void PlaceGatesOnContour(CitadelLayoutPlan plan, Random rng)
        {
            int fw = plan.FullW, fh = plan.FullH;

            GridPoint FindExtremumOnSide(int side, int prefCenter, int minRunClearance)
            {
                bool ortho = plan.Style != null && plan.Style.OrthogonalBastionPerimeter;
                if (!ortho)
                {
                    int bX = fw / 2, bY = fh / 2;
                    int bDist = int.MaxValue;
                    if (side == 0)
                    {
                        for (int y = 4; y < fh / 2; y++)
                        {
                            bool any = false;
                            for (int x = 8; x < fw - 8; x++)
                            {
                                if (!plan.YardMask[x, y]) continue;
                                any = true;
                                int d = Math.Abs(x - prefCenter);
                                if (d < bDist) { bDist = d; bX = x; bY = y; }
                            }
                            if (any && bDist < 28) break;
                        }
                    }
                    else if (side == 1)
                    {
                        for (int y = fh - 5; y >= fh / 2; y--)
                        {
                            bool any = false;
                            for (int x = 8; x < fw - 8; x++)
                            {
                                if (!plan.YardMask[x, y]) continue;
                                any = true;
                                int d = Math.Abs(x - prefCenter);
                                if (d < bDist) { bDist = d; bX = x; bY = y; }
                            }
                            if (any && bDist < 28) break;
                        }
                    }
                    else if (side == 2)
                    {
                        for (int x = 4; x < fw / 2; x++)
                        {
                            bool any = false;
                            for (int y = 8; y < fh - 8; y++)
                            {
                                if (!plan.YardMask[x, y]) continue;
                                any = true;
                                int d = Math.Abs(y - prefCenter);
                                if (d < bDist) { bDist = d; bX = x; bY = y; }
                            }
                            if (any && bDist < 28) break;
                        }
                    }
                    else
                    {
                        for (int x = fw - 5; x >= fw / 2; x--)
                        {
                            bool any = false;
                            for (int y = 8; y < fh - 8; y++)
                            {
                                if (!plan.YardMask[x, y]) continue;
                                any = true;
                                int d = Math.Abs(y - prefCenter);
                                if (d < bDist) { bDist = d; bX = x; bY = y; }
                            }
                            if (any && bDist < 28) break;
                        }
                    }
                    return new GridPoint(bX, bY);
                }

                int bestX = fw / 2, bestY = fh / 2;
                int bestScore = int.MinValue;
                if (side <= 1)
                {
                    int yStart = side == 0 ? 4 : fh - 5;
                    int yEnd = fh / 2;
                    int yStep = side == 0 ? 1 : -1;
                    for (int y = yStart; side == 0 ? y < yEnd : y >= yEnd; y += yStep)
                    {
                        int x = 8;
                        while (x < fw - 8)
                        {
                            bool exposed = plan.YardMask[x, y] && !plan.YardMask[x, y + (side == 0 ? -1 : 1)];
                            if (!exposed) { x++; continue; }
                            int segStart = x;
                            while (x < fw - 8 && plan.YardMask[x, y] && !plan.YardMask[x, y + (side == 0 ? -1 : 1)]) x++;
                            int len = x - segStart;
                            if (len < minRunClearance) continue;

                            int candX = ClampInt(prefCenter, segStart + minRunClearance / 2, x - 1 - minRunClearance / 2);
                            int outerDepthBias = side == 0 ? (fh - y) * 3 : y * 3;
                            int wingBonus = Math.Min(len, 28) * 2;
                            int sc = outerDepthBias + wingBonus - Math.Abs(candX - prefCenter);
                            if (sc > bestScore) { bestScore = sc; bestX = candX; bestY = y; }
                        }
                        if (bestScore > int.MinValue && Math.Abs(y - yStart) >= 12) break;
                    }
                }
                else
                {
                    int xStart = side == 2 ? 4 : fw - 5;
                    int xEnd = fw / 2;
                    int xStep = side == 2 ? 1 : -1;
                    for (int x = xStart; side == 2 ? x < xEnd : x >= xEnd; x += xStep)
                    {
                        int y = 8;
                        while (y < fh - 8)
                        {
                            bool exposed = plan.YardMask[x, y] && !plan.YardMask[x + (side == 2 ? -1 : 1), y];
                            if (!exposed) { y++; continue; }
                            int segStart = y;
                            while (y < fh - 8 && plan.YardMask[x, y] && !plan.YardMask[x + (side == 2 ? -1 : 1), y]) y++;
                            int len = y - segStart;
                            if (len < minRunClearance) continue;

                            int candY = ClampInt(prefCenter, segStart + minRunClearance / 2, y - 1 - minRunClearance / 2);
                            int outerDepthBias = side == 2 ? (fw - x) * 3 : x * 3;
                            int wingBonus = Math.Min(len, 28) * 2;
                            int sc = outerDepthBias + wingBonus - Math.Abs(candY - prefCenter);
                            if (sc > bestScore) { bestScore = sc; bestX = x; bestY = candY; }
                        }
                        if (bestScore > int.MinValue && Math.Abs(x - xStart) >= 12) break;
                    }
                }
                return new GridPoint(bestX, bestY);
            }

            int prefMain = (plan.GateSide <= 1) ? plan.PlazaRect.CenterX : plan.PlazaRect.CenterY;
            plan.MainGateCenter = FindExtremumOnSide(plan.GateSide, prefMain, plan.Is2x2 ? 17 : 15);

            if (plan.Is2x2)
            {
                int sideA = (plan.GateSide == 0 || plan.GateSide == 1) ? 2 : 0;
                int sideB = (plan.GateSide == 0 || plan.GateSide == 1) ? 3 : 1;
                plan.SideGateCenters.Add(FindExtremumOnSide(sideA, sideA <= 1 ? fw / 2 : fh / 2, 13));
                plan.SideGateCenters.Add(FindExtremumOnSide(sideB, sideB <= 1 ? fw / 2 : fh / 2, 13));
            }
        }

        private static void CarveSmartRoadNetwork(CitadelLayoutPlan plan)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int total = fw * fh;

            var blocked = new bool[fw, fh];
            for (int y = 1; y < fh - 1; y++)
            {
                for (int x = 1; x < fw - 1; x++)
                {
                    if (plan.BuildingMask[x, y])
                    {
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                blocked[x + dx, y + dy] = true;
                    }
                }
            }

            var nodes = new List<GridPoint>();
            var isMainTrunk = new List<bool>();

            // Keep PowerPadRect protected from roads cutting right through generators/transformers
            int ppX0 = ClampInt(plan.PowerPadRect.X, 1, fw - 2);
            int ppX1 = ClampInt(plan.PowerPadRect.X + plan.PowerPadRect.W - 1, 1, fw - 2);
            int ppY0 = ClampInt(plan.PowerPadRect.Y, 1, fh - 2);
            int ppY1 = ClampInt(plan.PowerPadRect.Y + plan.PowerPadRect.H - 1, 1, fh - 2);
            for (int py = ppY0; py <= ppY1; py++)
                for (int px = ppX0; px <= ppX1; px++)
                    blocked[px, py] = true;

            var plazaPt = new GridPoint(plan.PlazaRect.CenterX, plan.PlazaRect.CenterY);
            var mgIn = StepPointInward(plan.MainGateCenter, plan.GateSide, 3, fw, fh);
            int powerAccessY = ClampInt(plan.PowerPadRect.Y - 1, 2, fh - 3);
            if (plan.BuildingMask[plan.PowerPadRect.CenterX, powerAccessY] || plan.WallMask[plan.PowerPadRect.CenterX, powerAccessY])
                powerAccessY = ClampInt(plan.PowerPadRect.Y + plan.PowerPadRect.H, 2, fh - 3);
            var powerPt = new GridPoint(plan.PowerPadRect.CenterX, powerAccessY);

            nodes.Add(plazaPt); isMainTrunk.Add(true);
            nodes.Add(mgIn); isMainTrunk.Add(true);
            nodes.Add(powerPt); isMainTrunk.Add(true);

            for (int i = 0; i < plan.SideGateCenters.Count; i++)
            {
                nodes.Add(plan.SideGateCenters[i]);
                isMainTrunk.Add(true);
            }

            void UnblockDoorPocket(int cx, int cy)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    for (int oy = -2; oy <= 1; oy++)
                    {
                        int ux = cx + ox, uy = cy + oy;
                        if (ux > 0 && ux < fw - 1 && uy > 0 && uy < fh - 1 && !plan.BuildingMask[ux, uy])
                            blocked[ux, uy] = false;
                    }
                }
            }

            var apronExitNodes = new List<GridPoint>();
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                var d = b.DoorAnchor;
                int primaryEx = ClampInt(d.X, 2, fw - 3);
                int primaryEy = ClampInt(b.Y - 2, 2, fh - 3);
                var primaryNode = new GridPoint(primaryEx, primaryEy);
                blocked[primaryNode.X, primaryNode.Y] = false;
                UnblockDoorPocket(primaryNode.X, primaryNode.Y);
                if (primaryNode.Y + 1 < fh - 1 && !plan.BuildingMask[primaryNode.X, primaryNode.Y + 1])
                    blocked[primaryNode.X, primaryNode.Y + 1] = false;

                nodes.Add(primaryNode);
                isMainTrunk.Add(b.RoleTag == "MainCommand" || b.RoleTag == "Hangar" || b.RoleTag == "ArmoryVault");

                if (IsTwinHangar(b.VoxelBlueprintTag))
                {
                    int apronExitY = ClampInt(b.Y - 19, 2, fh - 3);
                    foreach (int exitOffX in new[] { 7, 22 })
                    {
                        var apronExit = new GridPoint(ClampInt(b.X + exitOffX, 2, fw - 3), apronExitY);
                        if (!plan.BuildingMask[apronExit.X, apronExit.Y] && !plan.WallMask[apronExit.X, apronExit.Y])
                        {
                            blocked[apronExit.X, apronExit.Y] = false;
                            nodes.Add(apronExit);
                            isMainTrunk.Add(true);
                            apronExitNodes.Add(apronExit);
                        }
                    }
                }
                else if (b.VoxelBlueprintTag == "Voxel_HeavyHangar")
                {
                    int apronExitY = ClampInt(b.Y - 19, 2, fh - 3);
                    var apronExit = new GridPoint(ClampInt(b.X + 8, 2, fw - 3), apronExitY);
                    if (!plan.BuildingMask[apronExit.X, apronExit.Y] && !plan.WallMask[apronExit.X, apronExit.Y])
                    {
                        blocked[apronExit.X, apronExit.Y] = false;
                        nodes.Add(apronExit);
                        isMainTrunk.Add(true);
                        apronExitNodes.Add(apronExit);
                    }
                }
            }

            for (int i = 0; i < nodes.Count; i++) blocked[nodes[i].X, nodes[i].Y] = false;

            var heap = new MinHeap(total * 4);
            var gScore = new int[total];
            var closed = new bool[total];
            var parent = new int[total];
            var dirArr = new sbyte[total];

            int n = nodes.Count;
            var linked = new bool[n];
            linked[0] = true; // Rooted at Central Plaza so arteries radiate naturally

            for (int step = 1; step < n; step++)
            {
                int bestU = 0, bestV = 1, bestDist = int.MaxValue;
                for (int u = 0; u < n; u++)
                {
                    if (!linked[u]) continue;
                    for (int v = 0; v < n; v++)
                    {
                        if (linked[v]) continue;
                        int d = Math.Abs(nodes[u].X - nodes[v].X) + Math.Abs(nodes[u].Y - nodes[v].Y);
                        if (d < bestDist) { bestDist = d; bestU = u; bestV = v; }
                    }
                }
                linked[bestV] = true;
                bool wide = isMainTrunk[bestU] && isMainTrunk[bestV];
                RunAStarRoadSegment(plan, nodes[bestU], nodes[bestV], wide ? 2 : 1, blocked, heap, gScore, closed, parent, dirArr);
            }

            // Explicit main trunk linking Main Gate straight to Central Plaza
            RunAStarRoadSegment(plan, mgIn, plazaPt, 2, blocked, heap, gScore, closed, parent, dirArr);

            // Connect every building's 1F doors with a clean south front service lane and recessed threshold spur
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                var bp = b.IsVoxelFortress ? VoxelBlueprintCatalog.GetBlueprint(b.VoxelBlueprintTag) : null;
                if (bp != null && bp.Doors != null && bp.Doors.Count > 0)
                {
                    int minDx = int.MaxValue, maxDx = int.MinValue;
                    for (int di = 0; di < bp.Doors.Count; di++)
                    {
                        var dr = bp.Doors[di];
                        if (dr.Floor != 1) continue;
                        int lx0 = ClampInt(b.X + dr.X, 1, fw - 2);
                        int lx1 = ClampInt(b.X + dr.X + Math.Max(0, dr.W - 1), 1, fw - 2);
                        if (lx0 < minDx) minDx = lx0;
                        if (lx1 > maxDx) maxDx = lx1;

                        int ty0 = ClampInt(b.Y - 2, 1, fh - 2);
                        int ty1 = ClampInt(b.Y + Math.Max(0, dr.Y) - 1, 1, fh - 2);
                        for (int ry = ty0; ry <= ty1; ry++)
                            for (int rx = lx0; rx <= lx1; rx++)
                                if (!plan.BuildingMask[rx, ry] && !plan.WallMask[rx, ry])
                                    plan.RoadMask[rx, ry] = true;
                    }
                    if (minDx <= maxDx)
                    {
                        int laneY0 = ClampInt(b.Y - 2, 1, fh - 2);
                        int laneY1 = ClampInt(b.Y - 1, 1, fh - 2);
                        for (int ry = laneY0; ry <= laneY1; ry++)
                            for (int rx = minDx; rx <= maxDx; rx++)
                                if (!plan.BuildingMask[rx, ry] && !plan.WallMask[rx, ry])
                                    plan.RoadMask[rx, ry] = true;
                    }
                }
            }

            // Stamp center 6m asphalt taxi lane(s) inside Hangar 18m concrete apron, leaving concrete pads on sides
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                if (b == null || !IsHeavyOrTwinHangar(b.VoxelBlueprintTag)) continue;
                int ay0 = ClampInt(b.Y - 19, 2, fh - 3);
                int ay1 = ClampInt(b.Y - 1, 2, fh - 3);
                void StampTaxiBand(int offX0, int offX1)
                {
                    int tx0 = ClampInt(b.X + offX0, 2, fw - 3);
                    int tx1 = ClampInt(b.X + offX1, 2, fw - 3);
                    for (int ry = ay0; ry <= ay1; ry++)
                        for (int rx = tx0; rx <= tx1; rx++)
                            if (!plan.BuildingMask[rx, ry] && !plan.WallMask[rx, ry])
                                plan.RoadMask[rx, ry] = true;
                }
                if (IsTwinHangar(b.VoxelBlueprintTag))
                {
                    StampTaxiBand(4, 9);
                    StampTaxiBand(20, 25);
                }
                else
                {
                    StampTaxiBand(6, 11);
                }
            }

            StampApproachRoad(plan, plan.MainGateCenter, plan.GateSide, 2, connectToEdgeMidpoint: true);
            for (int i = 0; i < plan.SideGateCenters.Count; i++)
            {
                int side = (plan.GateSide <= 1) ? (i == 0 ? 2 : 3) : (i == 0 ? 0 : 1);
                StampApproachRoad(plan, plan.SideGateCenters[i], side, 1, connectToEdgeMidpoint: false);
            }

            for (int y = 0; y < fh; y++)
                for (int x = 0; x < fw; x++)
                    if (plan.BuildingMask[x, y]) plan.RoadMask[x, y] = false;

            // Keep PowerPadRect center clear of overlapping asphalt roads
            for (int py = ppY0 + 1; py <= ppY1 - 1; py++)
                for (int px = ppX0 + 1; px <= ppX1 - 1; px++)
                    plan.RoadMask[px, py] = false;

            // Seal tiny <= 3-tile wide non-road pockets completely sandwiched between parallel road lanes into sidewalk islands
            var microIslandFill = new bool[fw, fh];
            for (int y = 2; y < fh - 2; y++)
            {
                for (int x = 2; x < fw - 2; x++)
                {
                    if (!plan.YardMask[x, y] || plan.RoadMask[x, y] || plan.BuildingMask[x, y]) continue;
                    bool roadLR = (plan.RoadMask[x - 1, y] || plan.RoadMask[x - 2, y]) && (plan.RoadMask[x + 1, y] || plan.RoadMask[x + 2, y]);
                    bool roadUD = (plan.RoadMask[x, y - 1] || plan.RoadMask[x, y - 2]) && (plan.RoadMask[x, y + 1] || plan.RoadMask[x, y + 2]);
                    if (roadLR && roadUD) microIslandFill[x, y] = true;
                }
            }

            // Populate paved pedestrian SidewalkMask borders along roads, plaza perimeter, and building fronts
            for (int y = 1; y < fh - 1; y++)
            {
                for (int x = 1; x < fw - 1; x++)
                {
                    if (!plan.YardMask[x, y] || plan.RoadMask[x, y] || plan.BuildingMask[x, y]) continue;
                    bool adjRoad = plan.RoadMask[x - 1, y] || plan.RoadMask[x + 1, y] || plan.RoadMask[x, y - 1] || plan.RoadMask[x, y + 1];
                    if (adjRoad || microIslandFill[x, y]) plan.SidewalkMask[x, y] = true;
                }
            }
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                bool isHeavyHangar = b.VoxelBlueprintTag == "Voxel_HeavyHangar";
                bool isTwinHangar = IsTwinHangar(b.VoxelBlueprintTag);
                int sx0 = ClampInt(b.X, 1, fw - 2);
                int sx1 = ClampInt(b.X + b.W - 1, 1, fw - 2);
                int sy0 = ClampInt(b.Y - 2, 1, fh - 2);
                int sy1 = ClampInt(b.Y - 1, 1, fh - 2);
                for (int sy = sy0; sy <= sy1; sy++)
                {
                    for (int sx = sx0; sx <= sx1; sx++)
                    {
                        if (isTwinHangar && ((sx >= b.X + 2 && sx <= b.X + 11) || (sx >= b.X + 18 && sx <= b.X + 27))) continue;
                        if (isHeavyHangar && sx >= b.X + 4 && sx <= b.X + 13) continue;
                        if (plan.YardMask[sx, sy] && !plan.RoadMask[sx, sy] && !plan.BuildingMask[sx, sy])
                            plan.SidewalkMask[sx, sy] = true;
                    }
                }
            }
            int px0 = ClampInt(plan.PlazaRect.X - 1, 1, fw - 2);
            int px1 = ClampInt(plan.PlazaRect.X + plan.PlazaRect.W, 1, fw - 2);
            int py0 = ClampInt(plan.PlazaRect.Y - 1, 1, fh - 2);
            int py1 = ClampInt(plan.PlazaRect.Y + plan.PlazaRect.H, 1, fh - 2);
            for (int py = py0; py <= py1; py++)
            {
                for (int px = px0; px <= px1; px++)
                {
                    bool ring = px == px0 || px == px1 || py == py0 || py == py1;
                    if (ring && plan.YardMask[px, py] && !plan.RoadMask[px, py] && !plan.BuildingMask[px, py])
                        plan.SidewalkMask[px, py] = true;
                }
            }
        }

        private static void RunAStarRoadSegment(
            CitadelLayoutPlan plan, GridPoint start, GridPoint goal, int brushRadius,
            bool[,] blocked, MinHeap heap, int[] gScore, bool[] closed, int[] parent, sbyte[] dirArr)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int total = fw * fh;
            for (int i = 0; i < total; i++) { gScore[i] = int.MaxValue; closed[i] = false; parent[i] = -1; dirArr[i] = -1; }
            heap.Clear();

            int startIdx = start.Y * fw + start.X;
            int goalIdx = goal.Y * fw + goal.X;
            gScore[startIdx] = 0;
            heap.Push(startIdx, (Math.Abs(goal.X - start.X) + Math.Abs(goal.Y - start.Y)) * 10);

            int[] ddx = { 1, -1, 0, 0 };
            int[] ddy = { 0, 0, 1, -1 };
            bool reached = false;

            while (heap.Count > 0)
            {
                int cur = heap.Pop();
                if (cur == goalIdx) { reached = true; break; }
                if (closed[cur]) continue;
                closed[cur] = true;

                int cx = cur % fw;
                int cy = cur / fw;
                sbyte prevDir = dirArr[cur];
                int curG = gScore[cur];

                for (sbyte d = 0; d < 4; d++)
                {
                    int nx = cx + ddx[d];
                    int ny = cy + ddy[d];
                    if (nx < 4 || nx >= fw - 4 || ny < 4 || ny >= fh - 4) continue;
                    int nIdx = ny * fw + nx;
                    if (closed[nIdx]) continue;
                    if (blocked[nx, ny] && nIdx != goalIdx) continue;

                    int stepCost = plan.RoadMask[nx, ny] ? 3 : (plan.YardMask[nx, ny] ? 10 : 950);
                    if (prevDir >= 0 && prevDir != d) stepCost += 14;

                    int ng = curG + stepCost;
                    if (ng < gScore[nIdx])
                    {
                        gScore[nIdx] = ng;
                        parent[nIdx] = cur;
                        dirArr[nIdx] = d;
                        int h = (Math.Abs(goal.X - nx) + Math.Abs(goal.Y - ny)) * 9;
                        heap.Push(nIdx, ng + h);
                    }
                }
            }

            if (!reached) return;

            int trace = goalIdx;
            while (trace >= 0)
            {
                int tx = trace % fw;
                int ty = trace / fw;
                for (int dy = -brushRadius; dy <= brushRadius; dy++)
                {
                    int yy = ty + dy;
                    if (yy < 1 || yy >= fh - 1) continue;
                    for (int dx = -brushRadius; dx <= brushRadius; dx++)
                    {
                        int xx = tx + dx;
                        if (xx < 1 || xx >= fw - 1) continue;
                        if (!plan.BuildingMask[xx, yy])
                        {
                            plan.RoadMask[xx, yy] = true;
                            plan.YardMask[xx, yy] = true;
                        }
                    }
                }
                trace = parent[trace];
            }
        }

        private static void StampApproachRoad(CitadelLayoutPlan plan, GridPoint gate, int side, int halfW, bool connectToEdgeMidpoint)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int stepX = side == 2 ? -1 : (side == 3 ? 1 : 0);
            int stepY = side == 0 ? -1 : (side == 1 ? 1 : 0);
            int x = gate.X, y = gate.Y;

            void PaintRoadDot(int cx, int cy, int r)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    int ry = cy + dy;
                    if (ry < 0 || ry >= fh) continue;
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int rx = cx + dx;
                        if (rx < 0 || rx >= fw) continue;
                        if (!plan.BuildingMask[rx, ry])
                            plan.RoadMask[rx, ry] = true;
                    }
                }
            }

            int maxOut = Math.Max(fw, fh);
            int outsideStartK = -1;
            for (int k = -4; k <= maxOut; k++)
            {
                int cx = x + stepX * k;
                int cy = y + stepY * k;
                if (cx < 0 || cx >= fw || cy < 0 || cy >= fh) break;
                if (k > 1 && outsideStartK < 0 && !plan.YardMask[cx, cy])
                    outsideStartK = k;
                for (int perp = -halfW; perp <= halfW; perp++)
                {
                    int rx = cx + (stepX == 0 ? perp : 0);
                    int ry = cy + (stepY == 0 ? perp : 0);
                    if (rx >= 0 && rx < fw && ry >= 0 && ry < fh && !plan.BuildingMask[rx, ry])
                    {
                        plan.RoadMask[rx, ry] = true;
                    }
                }
            }

            if (!connectToEdgeMidpoint) return;

            int midX = fw / 2;
            int midY = fh / 2;
            if (side == 0 || side == 1)
            {
                int elbowY = side == 0
                    ? ClampInt(outsideStartK >= 0 ? Math.Min(y - outsideStartK - 2, 4) : 3, 2, Math.Max(2, y - 3))
                    : ClampInt(outsideStartK >= 0 ? Math.Max(y + outsideStartK + 2, fh - 5) : fh - 4, Math.Min(fh - 3, y + 3), fh - 3);
                if (side == 0)
                {
                    while (elbowY > 2 && plan.YardMask[midX, elbowY]) elbowY--;
                }
                else
                {
                    while (elbowY < fh - 3 && plan.YardMask[midX, elbowY]) elbowY++;
                }

                int x0 = Math.Min(x, midX), x1 = Math.Max(x, midX);
                for (int px = x0; px <= x1; px++) PaintRoadDot(px, elbowY, 2);

                int yEnd = side == 0 ? 0 : fh - 1;
                int ys0 = Math.Min(elbowY, yEnd), ys1 = Math.Max(elbowY, yEnd);
                for (int py = ys0; py <= ys1; py++) PaintRoadDot(midX, py, 2);
            }
            else
            {
                int elbowX = side == 2
                    ? ClampInt(outsideStartK >= 0 ? Math.Min(x - outsideStartK - 2, 4) : 3, 2, Math.Max(2, x - 3))
                    : ClampInt(outsideStartK >= 0 ? Math.Max(x + outsideStartK + 2, fw - 5) : fw - 4, Math.Min(fw - 3, x + 3), fw - 3);
                if (side == 2)
                {
                    while (elbowX > 2 && plan.YardMask[elbowX, midY]) elbowX--;
                }
                else
                {
                    while (elbowX < fw - 3 && plan.YardMask[elbowX, midY]) elbowX++;
                }

                int y0 = Math.Min(y, midY), y1 = Math.Max(y, midY);
                for (int py = y0; py <= y1; py++) PaintRoadDot(elbowX, py, 2);

                int xEnd = side == 2 ? 0 : fw - 1;
                int xs0 = Math.Min(elbowX, xEnd), xs1 = Math.Max(elbowX, xEnd);
                for (int px = xs0; px <= xs1; px++) PaintRoadDot(px, midY, 2);
            }
        }

        private static GridPoint StepPointInward(GridPoint p, int side, int dist, int fw, int fh)
        {
            int x = p.X, y = p.Y;
            if (side == 0) y += dist;
            else if (side == 1) y -= dist;
            else if (side == 2) x += dist;
            else x -= dist;
            return new GridPoint(ClampInt(x, 5, fw - 6), ClampInt(y, 5, fh - 6));
        }

        private static void BuildContourWallsAndSearchlights(CitadelLayoutPlan plan, string siteId, Random rng)
        {
            int fw = plan.FullW, fh = plan.FullH;
            bool ortho = plan.Style != null && plan.Style.OrthogonalBastionPerimeter;
            var contourPts = new List<GridPoint>();

            // Exact 8-connected outer boundary of YardMask (never enter BuildingClearanceMask)
            for (int y = 2; y < fh - 2; y++)
            {
                for (int x = 2; x < fw - 2; x++)
                {
                    if (!plan.YardMask[x, y]) continue;
                    if (plan.BuildingClearanceMask[x, y]) continue;
                    bool isBoundary = false;
                    for (int dy = -1; dy <= 1 && !isBoundary; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (!plan.YardMask[x + dx, y + dy]) { isBoundary = true; break; }
                    if (!isBoundary) continue;

                    plan.WallMask[x, y] = true;
                }
            }

            if (ortho)
            {
                void PunchGateOpening(GridPoint g, int halfGap, bool horizPreferred)
                {
                    int hScore = 0, vScore = 0;
                    for (int d = -4; d <= 4; d++)
                    {
                        int hx = ClampInt(g.X + d, 1, fw - 2);
                        int hy = ClampInt(g.Y, 1, fh - 2);
                        if (plan.WallMask[hx, hy]) hScore++;
                        int vx = ClampInt(g.X, 1, fw - 2);
                        int vy = ClampInt(g.Y + d, 1, fh - 2);
                        if (plan.WallMask[vx, vy]) vScore++;
                    }
                    bool cutAlongX = (hScore != vScore) ? (hScore > vScore) : horizPreferred;
                    if (cutAlongX)
                    {
                        for (int y = Math.Max(1, g.Y - 3); y <= Math.Min(fh - 2, g.Y + 3); y++)
                            for (int x = Math.Max(1, g.X - halfGap); x <= Math.Min(fw - 2, g.X + halfGap); x++)
                                plan.WallMask[x, y] = false;
                    }
                    else
                    {
                        for (int y = Math.Max(1, g.Y - halfGap); y <= Math.Min(fh - 2, g.Y + halfGap); y++)
                            for (int x = Math.Max(1, g.X - 3); x <= Math.Min(fw - 2, g.X + 3); x++)
                                plan.WallMask[x, y] = false;
                    }
                }

                PunchGateOpening(plan.MainGateCenter, plan.Is2x2 ? 5 : 4, plan.GateSide <= 1);
                for (int s = 0; s < plan.SideGateCenters.Count; s++)
                {
                    PunchGateOpening(plan.SideGateCenters[s], 3, plan.GateSide > 1);
                }

                for (int y = 2; y < fh - 2; y++)
                {
                    for (int x = 2; x < fw - 2; x++)
                    {
                        if (!plan.WallMask[x, y]) continue;
                        if (!plan.WallMask[x - 1, y] && !plan.WallMask[x + 1, y] &&
                            !plan.WallMask[x, y - 1] && !plan.WallMask[x, y + 1])
                        {
                            plan.WallMask[x, y] = false;
                        }
                    }
                }

                var classified = new bool[fw, fh];
                int wallIdx = 0;

                bool NearAnyGate(int wx, int wy)
                {
                    if (Math.Abs(wx - plan.MainGateCenter.X) + Math.Abs(wy - plan.MainGateCenter.Y) <= 14) return true;
                    for (int s = 0; s < plan.SideGateCenters.Count; s++)
                    {
                        var sg = plan.SideGateCenters[s];
                        if (Math.Abs(wx - sg.X) + Math.Abs(wy - sg.Y) <= 12) return true;
                    }
                    return false;
                }

                for (int y = 2; y < fh - 2; y++)
                {
                    for (int x = 2; x < fw - 2; x++)
                    {
                        if (!plan.WallMask[x, y]) continue;
                        bool hasL = plan.WallMask[x - 1, y];
                        bool hasR = plan.WallMask[x + 1, y];
                        bool hasD = plan.WallMask[x, y - 1];
                        bool hasU = plan.WallMask[x, y + 1];
                        bool hasH = hasL || hasR;
                        bool hasV = hasD || hasU;
                        int deg = (hasL ? 1 : 0) + (hasR ? 1 : 0) + (hasD ? 1 : 0) + (hasU ? 1 : 0);

                        if (hasH && hasV)
                        {
                            classified[x, y] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.CornerPillar,
                                GridX = x,
                                GridY = y,
                                SpanTiles = 1,
                                CenterPx = x + 0.5f,
                                CenterPy = y + 0.5f,
                            });
                        }
                        else if (deg == 1 && NearAnyGate(x, y))
                        {
                            classified[x, y] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.GatePillar,
                                GridX = x,
                                GridY = y,
                                SpanTiles = 1,
                                CenterPx = x + 0.5f,
                                CenterPy = y + 0.5f,
                            });
                        }
                    }
                }

                for (int y = 2; y < fh - 2; y++)
                {
                    int x = 2;
                    while (x < fw - 2)
                    {
                        bool eligible = plan.WallMask[x, y] && !classified[x, y] &&
                                        (plan.WallMask[x - 1, y] || plan.WallMask[x + 1, y]);
                        if (!eligible) { x++; continue; }

                        int runStart = x;
                        while (x < fw - 2 && plan.WallMask[x, y] && !classified[x, y] &&
                               (plan.WallMask[x - 1, y] || plan.WallMask[x + 1, y]))
                        {
                            x++;
                        }
                        int runLen = x - runStart;
                        int cur = runStart;
                        while (runLen >= 2)
                        {
                            classified[cur, y] = true;
                            classified[cur + 1, y] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.Horizontal2m,
                                GridX = cur,
                                GridY = y,
                                SpanTiles = 2,
                                CenterPx = cur + 1.0f,
                                CenterPy = y + 0.5f,
                            });
                            cur += 2;
                            runLen -= 2;
                        }
                        if (runLen == 1)
                        {
                            classified[cur, y] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.Horizontal1m,
                                GridX = cur,
                                GridY = y,
                                SpanTiles = 1,
                                CenterPx = cur + 0.5f,
                                CenterPy = y + 0.5f,
                            });
                        }
                    }
                }

                for (int x = 2; x < fw - 2; x++)
                {
                    int y = 2;
                    while (y < fh - 2)
                    {
                        bool eligible = plan.WallMask[x, y] && !classified[x, y] &&
                                        (plan.WallMask[x, y - 1] || plan.WallMask[x, y + 1]);
                        if (!eligible) { y++; continue; }

                        int runStart = y;
                        while (y < fh - 2 && plan.WallMask[x, y] && !classified[x, y] &&
                               (plan.WallMask[x, y - 1] || plan.WallMask[x, y + 1]))
                        {
                            y++;
                        }
                        int runLen = y - runStart;
                        int cur = runStart;
                        while (runLen >= 2)
                        {
                            classified[x, cur] = true;
                            classified[x, cur + 1] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.Vertical2m,
                                GridX = x,
                                GridY = cur,
                                SpanTiles = 2,
                                CenterPx = x + 0.5f,
                                CenterPy = cur + 1.0f,
                            });
                            cur += 2;
                            runLen -= 2;
                        }
                        if (runLen == 1)
                        {
                            classified[x, cur] = true;
                            plan.PerimeterWalls.Add(new PerimeterWallSpec
                            {
                                Id = "wall_" + wallIdx++,
                                Kind = PerimeterWallPieceKind.Vertical1m,
                                GridX = x,
                                GridY = cur,
                                SpanTiles = 1,
                                CenterPx = x + 0.5f,
                                CenterPy = cur + 0.5f,
                            });
                        }
                    }
                }

                for (int y = 2; y < fh - 2; y++)
                    for (int x = 2; x < fw - 2; x++)
                        if (plan.WallMask[x, y]) contourPts.Add(new GridPoint(x, y));
            }
            else
            {
                for (int y = 2; y < fh - 2; y++)
                {
                    for (int x = 2; x < fw - 2; x++)
                    {
                        if (!plan.WallMask[x, y]) continue;
                        int mainGateHalf = plan.Is2x2 ? 6 : 4;
                        if (Math.Abs(x - plan.MainGateCenter.X) <= mainGateHalf &&
                            Math.Abs(y - plan.MainGateCenter.Y) <= mainGateHalf)
                        {
                            plan.WallMask[x, y] = false;
                            continue;
                        }
                        bool nearSideGate = false;
                        for (int s = 0; s < plan.SideGateCenters.Count; s++)
                        {
                            var sg = plan.SideGateCenters[s];
                            if (Math.Abs(x - sg.X) <= 3 && Math.Abs(y - sg.Y) <= 3) { nearSideGate = true; break; }
                        }
                        if (nearSideGate) { plan.WallMask[x, y] = false; continue; }
                        contourPts.Add(new GridPoint(x, y));
                    }
                }
            }

            BuildCleanAndNoZombieMasks(plan);

            // Pick salient perimeter corners & gate flanks for rotating 3D searchlights (never inside buildings or roof overhang)
            int targetLights = plan.Is2x2 ? 8 : 4;
            int minSep = plan.Is2x2 ? 34 : 26;
            float yardCx = plan.PlazaRect.CenterX;
            float yardCy = plan.PlazaRect.CenterY;

            var scored = new List<(GridPoint Pt, int Score)>(contourPts.Count);
            for (int i = 0; i < contourPts.Count; i++)
            {
                var p = contourPts[i];
                int outN = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (!plan.YardMask[p.X + dx, p.Y + dy]) outN++;
                int gateBonus = (Math.Abs(p.X - plan.MainGateCenter.X) + Math.Abs(p.Y - plan.MainGateCenter.Y) <= 14) ? 5 : 0;
                scored.Add((p, outN * 3 + gateBonus));
            }
            scored.Sort((a, b) => b.Score.CompareTo(a.Score));

            var chosenTowers = new List<GridPoint>();
            for (int i = 0; i < scored.Count && chosenTowers.Count < targetLights; i++)
            {
                var pt = scored[i].Pt;
                bool far = true;
                for (int k = 0; k < chosenTowers.Count; k++)
                {
                    int dx = pt.X - chosenTowers[k].X;
                    int dy = pt.Y - chosenTowers[k].Y;
                    if (dx * dx + dy * dy < minSep * minSep) { far = false; break; }
                }
                if (!far) continue;

                float toInX = yardCx - pt.X;
                float toInY = yardCy - pt.Y;
                float len = (float)Math.Sqrt(toInX * toInX + toInY * toInY);
                if (len < 1f) continue;
                int sx = ClampInt((int)Math.Round(pt.X + (toInX / len) * 2.6f), 6, fw - 7);
                int sy = ClampInt((int)Math.Round(pt.Y + (toInY / len) * 2.6f), 6, fh - 7);
                if (!plan.YardMask[sx, sy] || plan.BuildingMask[sx, sy] || plan.WallMask[sx, sy]) continue;

                chosenTowers.Add(pt);
                float baseAng = (float)(Math.Atan2(yardCy - sy, yardCx - sx) * 180.0 / Math.PI);
                plan.Searchlights.Add(new SearchlightLayoutSpec
                {
                    Id = siteId + "_sl_" + chosenTowers.Count,
                    WorldLocalX = sx + 0.5f,
                    WorldLocalY = sy + 0.5f,
                    BaseAngleDeg = baseAng,
                    SweepHalfDeg = 46f,
                    SweepSpeed = 0.65f + (chosenTowers.Count % 3) * 0.14f,
                    Phase = chosenTowers.Count * 1.25f,
                });
            }
        }

        private static void BuildCleanAndNoZombieMasks(CitadelLayoutPlan plan)
        {
            int fw = plan.FullW, fh = plan.FullH;
            int cleanR = Math.Max(0, plan.Style != null ? plan.Style.CleanGroundBufferTiles : 4);
            int noZomR = Math.Max(cleanR, plan.Style != null ? plan.Style.NoZombieBufferTiles : 8);

            void DilateChebyshev(bool[,] dst, Func<int, int, bool> isSeed, int radius)
            {
                int total = fw * fh;
                var dist = new int[total];
                var qx = new int[total];
                var qy = new int[total];
                int head = 0, tail = 0;

                for (int y = 0; y < fh; y++)
                {
                    int row = y * fw;
                    for (int x = 0; x < fw; x++)
                    {
                        if (isSeed(x, y))
                        {
                            dist[row + x] = 0;
                            dst[x, y] = true;
                            if (radius > 0)
                            {
                                qx[tail] = x;
                                qy[tail] = y;
                                tail++;
                            }
                        }
                        else
                        {
                            dist[row + x] = int.MaxValue;
                        }
                    }
                }

                while (head < tail)
                {
                    int cx = qx[head];
                    int cy = qy[head];
                    head++;
                    int cd = dist[cy * fw + cx];
                    if (cd >= radius) continue;
                    int nd = cd + 1;

                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = cy + dy;
                        if (ny < 0 || ny >= fh) continue;
                        int nrow = ny * fw;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = cx + dx;
                            if (nx < 0 || nx >= fw) continue;
                            int ni = nrow + nx;
                            if (nd < dist[ni])
                            {
                                dist[ni] = nd;
                                dst[nx, ny] = true;
                                if (nd < radius)
                                {
                                    qx[tail] = nx;
                                    qy[tail] = ny;
                                    tail++;
                                }
                            }
                        }
                    }
                }
            }

            DilateChebyshev(
                plan.CleanGroundMask,
                (x, y) => plan.YardMask[x, y] || plan.WallMask[x, y] || plan.RoadMask[x, y],
                cleanR);

            bool IsNoZombieSeed(int x, int y)
            {
                if (plan.YardMask[x, y] || plan.WallMask[x, y]) return true;
                if (!plan.RoadMask[x, y]) return false;
                if (Math.Abs(x - plan.MainGateCenter.X) + Math.Abs(y - plan.MainGateCenter.Y) <= 14) return true;
                for (int s = 0; s < plan.SideGateCenters.Count; s++)
                {
                    var sg = plan.SideGateCenters[s];
                    if (Math.Abs(x - sg.X) + Math.Abs(y - sg.Y) <= 12) return true;
                }
                return false;
            }

            DilateChebyshev(plan.NoZombieMask, IsNoZombieSeed, noZomR);
        }

        private static void PopulatePerimeterLawnsAndTrimSidewalks(CitadelLayoutPlan plan)
        {
            int fw = plan.FullW, fh = plan.FullH;
            for (int y = 0; y < fh; y++)
            {
                for (int x = 0; x < fw; x++)
                {
                    if (plan.WallMask[x, y] || plan.BuildingMask[x, y])
                        plan.SidewalkMask[x, y] = false;
                }
            }

            var rawLawn = new bool[fw, fh];
            for (int y = 2; y < fh - 2; y++)
            {
                for (int x = 2; x < fw - 2; x++)
                {
                    if (!plan.YardMask[x, y] || plan.BuildingMask[x, y] || plan.BuildingClearanceMask[x, y]) continue;
                    if (plan.WallMask[x, y] || plan.RoadMask[x, y] || plan.SidewalkMask[x, y]) continue;
                    if (x >= plan.PlazaRect.X - 1 && x <= plan.PlazaRect.X + plan.PlazaRect.W &&
                        y >= plan.PlazaRect.Y - 1 && y <= plan.PlazaRect.Y + plan.PlazaRect.H) continue;
                    if (x >= plan.PowerPadRect.X - 1 && x <= plan.PowerPadRect.X + plan.PowerPadRect.W &&
                        y >= plan.PowerPadRect.Y - 1 && y <= plan.PowerPadRect.Y + plan.PowerPadRect.H) continue;

                    bool nearRoad = false;
                    for (int dy = -2; dy <= 2 && !nearRoad; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int rx = x + dx, ry = y + dy;
                            if (rx >= 0 && rx < fw && ry >= 0 && ry < fh && plan.RoadMask[rx, ry])
                            {
                                nearRoad = true;
                                break;
                            }
                        }
                    }
                    if (nearRoad) continue;

                    bool nearWall = false;
                    for (int dy = -5; dy <= 5 && !nearWall; dy++)
                    {
                        for (int dx = -5; dx <= 5; dx++)
                        {
                            int wx = x + dx, wy = y + dy;
                            if (wx >= 0 && wx < fw && wy >= 0 && wy < fh && plan.WallMask[wx, wy])
                            {
                                nearWall = true;
                                break;
                            }
                        }
                    }
                    if (nearWall) rawLawn[x, y] = true;
                }
            }

            for (int y = 1; y < fh - 1; y++)
            {
                for (int x = 1; x < fw - 1; x++)
                {
                    if (!rawLawn[x, y]) continue;
                    int nb = 0;
                    if (rawLawn[x - 1, y]) nb++;
                    if (rawLawn[x + 1, y]) nb++;
                    if (rawLawn[x, y - 1]) nb++;
                    if (rawLawn[x, y + 1]) nb++;
                    plan.LawnMask[x, y] = nb >= 2;
                }
            }
        }

        private static void PlaceFixturesAndGarrison(CitadelLayoutPlan plan, Random rng)
        {
            PopulatePerimeterLawnsAndTrimSidewalks(plan);
            int fw = plan.FullW, fh = plan.FullH;
            var propTaken = new bool[fw, fh];

            void ReserveArea(int cx, int cy, int radX, int radY)
            {
                for (int dy = -radY; dy <= radY; dy++)
                {
                    int yy = cy + dy;
                    if (yy < 0 || yy >= fh) continue;
                    for (int dx = -radX; dx <= radX; dx++)
                    {
                        int xx = cx + dx;
                        if (xx >= 0 && xx < fw) propTaken[xx, yy] = true;
                    }
                }
            }

            void ReserveRect(int x0, int y0, int x1, int y1)
            {
                int rx0 = ClampInt(x0, 0, fw - 1);
                int ry0 = ClampInt(y0, 0, fh - 1);
                int rx1 = ClampInt(x1, 0, fw - 1);
                int ry1 = ClampInt(y1, 0, fh - 1);
                for (int yy = ry0; yy <= ry1; yy++)
                    for (int xx = rx0; xx <= rx1; xx++)
                        propTaken[xx, yy] = true;
            }

            for (int y = 0; y < fh; y++)
            {
                for (int x = 0; x < fw; x++)
                {
                    if (plan.WallMask[x, y]) propTaken[x, y] = true;
                }
            }
            // Reserve each building footprint + 1-tile side/south apron + roof overhang north zone + south door corridor
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                ReserveRect(b.X - 1, b.Y - 1, b.X + b.W, b.Y + b.H + b.RoofNorthExtra);
                int doorHalf = Math.Max(1, b.DoorWidthTiles / 2 + 1);
                ReserveRect(b.DoorAnchor.X - doorHalf, b.Y - 4, b.DoorAnchor.X + doorHalf, b.Y);
                if (IsTwinHangar(b.VoxelBlueprintTag))
                    ReserveRect(b.X + 1, b.Y - 19, b.X + 28, b.Y);
                else if (b.VoxelBlueprintTag == "Voxel_HeavyHangar")
                    ReserveRect(b.X + 3, b.Y - 19, b.X + 14, b.Y);
            }
            for (int i = 0; i < plan.Searchlights.Count; i++)
            {
                ReserveArea((int)Math.Floor(plan.Searchlights[i].WorldLocalX), (int)Math.Floor(plan.Searchlights[i].WorldLocalY), 2, 2);
            }
            for (int y = 0; y < fh; y++)
            {
                for (int x = 0; x < fw; x++)
                {
                    if (!plan.RoadMask[x, y]) continue;
                    bool nearEdge = x < 10 || x >= fw - 10 || y < 10 || y >= fh - 10;
                    if (nearEdge || !plan.YardMask[x, y]) ReserveArea(x, y, 1, 1);
                }
            }

            bool IsClearTile(int x, int y)
            {
                if (x < 3 || x >= fw - 3 || y < 3 || y >= fh - 3) return false;
                return plan.YardMask[x, y] && !plan.BuildingMask[x, y] && !plan.WallMask[x, y] && !propTaken[x, y];
            }

            bool IsClearLooseTile(int x, int y)
            {
                if (x < 3 || x >= fw - 3 || y < 3 || y >= fh - 3) return false;
                return plan.YardMask[x, y] && !plan.BuildingMask[x, y] && !plan.WallMask[x, y];
            }

            bool IsFreePropTile(int x, int y, bool allowOutsideYard = false, bool allowOnRoadMargin = false)
            {
                if (x < 3 || x >= fw - 3 || y < 3 || y >= fh - 3) return false;
                if (!allowOutsideYard && !plan.YardMask[x, y]) return false;
                if (plan.BuildingMask[x, y] || plan.WallMask[x, y] || propTaken[x, y]) return false;
                if (plan.LawnMask[x, y]) return false;
                if (!allowOnRoadMargin && (plan.RoadMask[x, y] || plan.SidewalkMask[x, y])) return false;
                return true;
            }

            GridPoint FindNearestClear(int tx, int ty, int maxR = 14)
            {
                if (IsClearTile(tx, ty)) return new GridPoint(tx, ty);
                for (int r = 1; r <= maxR; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                            if (IsClearTile(tx + dx, ty + dy)) return new GridPoint(tx + dx, ty + dy);
                        }
                    }
                }
                for (int r = 1; r <= maxR; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                            if (IsClearLooseTile(tx + dx, ty + dy)) return new GridPoint(tx + dx, ty + dy);
                        }
                    }
                }
                return new GridPoint(plan.PlazaRect.CenterX, plan.PlazaRect.CenterY);
            }

            bool TryFindPropSpot(int tx, int ty, int maxR, out GridPoint pt, bool allowOutsideYard = false, bool allowRoad = false)
            {
                pt = new GridPoint(tx, ty);
                if (IsFreePropTile(tx, ty, allowOutsideYard, allowRoad)) return true;
                for (int r = 1; r <= maxR; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                            if (IsFreePropTile(tx + dx, ty + dy, allowOutsideYard, allowRoad))
                            {
                                pt = new GridPoint(tx + dx, ty + dy);
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            // 1. Open-air Power Substation Generator right in center of PowerPadRect (outside buildings)
            plan.PowerGenTile = FindNearestClear(plan.PowerPadRect.CenterX, plan.PowerPadRect.CenterY);
            ReserveArea(plan.PowerGenTile.X, plan.PowerGenTile.Y, 2, 2);

            // 2. Dual-Track Vault Crates placed INDOORS inside ArmoryVault (and MainCommand for 2x2 HQ!),
            //    using collision-free VaultLocalTile coordinates pre-reserved during interior partitioning
            for (int i = 0; i < plan.Buildings.Count; i++)
            {
                var b = plan.Buildings[i];
                if (b.RoleTag == "ArmoryVault")
                {
                    int vx = b.VaultLocalTile.X >= 0 ? (b.X + b.VaultLocalTile.X) : (b.X + b.W / 2 - 1);
                    int vy = b.VaultLocalTile.Y >= 0 ? (b.Y + b.VaultLocalTile.Y) : (b.Y + b.H - 2);
                    plan.VaultTiles.Add(new GridPoint(vx, vy));
                    if (plan.VaultTiles.Count >= (plan.Is2x2 ? 2 : 1)) break;
                }
            }
            if (plan.Is2x2 && plan.VaultTiles.Count < 2)
            {
                for (int i = 0; i < plan.Buildings.Count; i++)
                {
                    var b = plan.Buildings[i];
                    if (b.RoleTag == "MainCommand")
                    {
                        int vx = b.VaultLocalTile.X >= 0 ? (b.X + b.VaultLocalTile.X) : (b.X + b.W - 2);
                        int vy = b.VaultLocalTile.Y >= 0 ? (b.Y + b.VaultLocalTile.Y) : (b.Y + b.H - 2);
                        plan.VaultTiles.Add(new GridPoint(vx, vy));
                        break;
                    }
                }
            }
            if (plan.VaultTiles.Count == 0)
            {
                var vt = FindNearestClear(plan.PlazaRect.X + 2, plan.PlazaRect.Y + 2);
                plan.VaultTiles.Add(vt);
                ReserveArea(vt.X, vt.Y, 1, 1);
            }

            // 3. Tactical Sandbag Fortification Lines
            void AddSandbag(int x, int y, bool horiz)
            {
                if (!TryFindPropSpot(x, y, 5, out var pt, allowOutsideYard: false, allowRoad: false))
                    return;
                for (int i = 0; i < plan.SandbagSegments.Count; i++)
                {
                    var ex = plan.SandbagSegments[i];
                    if (Math.Abs(ex.X - pt.X) <= 1 && Math.Abs(ex.Y - pt.Y) <= 1) return;
                }
                string sbId = "sb_" + plan.SandbagSegments.Count;
                plan.SandbagSegments.Add(new SandbagLayoutSpec { Id = sbId, X = pt.X, Y = pt.Y, Horizontal = horiz });
                plan.SandbagTiles.Add(pt);
                ReserveArea(pt.X, pt.Y, horiz ? 1 : 0, horiz ? 0 : 1);
            }

            var mgIn = StepPointInward(plan.MainGateCenter, plan.GateSide, 6, fw, fh);
            bool horizGate = (plan.GateSide <= 1);
            if (horizGate)
            {
                AddSandbag(mgIn.X - 5, mgIn.Y, true);
                AddSandbag(mgIn.X - 7, mgIn.Y, true);
                AddSandbag(mgIn.X + 5, mgIn.Y, true);
                AddSandbag(mgIn.X + 7, mgIn.Y, true);
                AddSandbag(mgIn.X - 6, mgIn.Y + (plan.GateSide == 0 ? 3 : -3), false);
                AddSandbag(mgIn.X + 6, mgIn.Y + (plan.GateSide == 0 ? 3 : -3), false);
            }
            else
            {
                AddSandbag(mgIn.X, mgIn.Y - 5, false);
                AddSandbag(mgIn.X, mgIn.Y - 7, false);
                AddSandbag(mgIn.X, mgIn.Y + 5, false);
                AddSandbag(mgIn.X, mgIn.Y + 7, false);
                AddSandbag(mgIn.X + (plan.GateSide == 2 ? 3 : -3), mgIn.Y - 6, true);
                AddSandbag(mgIn.X + (plan.GateSide == 2 ? 3 : -3), mgIn.Y + 6, true);
            }

            AddSandbag(plan.PlazaRect.X, plan.PlazaRect.Y - 1, true);
            AddSandbag(plan.PlazaRect.X + 2, plan.PlazaRect.Y - 1, true);
            AddSandbag(plan.PlazaRect.X + plan.PlazaRect.W - 2, plan.PlazaRect.Y - 1, true);
            AddSandbag(plan.PlazaRect.X, plan.PlazaRect.Y + plan.PlazaRect.H, true);
            AddSandbag(plan.PlazaRect.X + plan.PlazaRect.W - 2, plan.PlazaRect.Y + plan.PlazaRect.H, true);
            AddSandbag(plan.PlazaRect.X - 1, plan.PlazaRect.CenterY, false);
            AddSandbag(plan.PlazaRect.X + plan.PlazaRect.W, plan.PlazaRect.CenterY, false);

            AddSandbag(plan.PowerPadRect.X, plan.PowerPadRect.Y - 1, true);
            AddSandbag(plan.PowerPadRect.X + plan.PowerPadRect.W - 1, plan.PowerPadRect.CenterY, false);

            for (int i = 0; i < plan.Buildings.Count && plan.SandbagSegments.Count < (plan.Is2x2 ? 34 : 18); i++)
            {
                var d = plan.Buildings[i].DoorAnchor;
                bool h = (i % 2 == 0);
                AddSandbag(d.X + (h ? -4 : rng.Next(-5, 6)), d.Y - 2, h);
            }

            // 4. Radar / Comms Towers
            int targetRadars = plan.Is2x2 ? 2 : 1;
            GridPoint[] radarTargets = plan.Is2x2
                ? new[]
                {
                    new GridPoint(plan.PowerPadRect.X - 4, plan.PowerPadRect.Y + 4),
                    new GridPoint(plan.PlazaRect.X + plan.PlazaRect.W + 5, plan.PlazaRect.Y + 2)
                }
                : new[] { new GridPoint(plan.PowerPadRect.CenterX - 4, plan.PowerPadRect.CenterY + 3) };
            for (int r = 0; r < targetRadars; r++)
            {
                if (TryFindPropSpot(radarTargets[r].X, radarTargets[r].Y, 10, out var rPt, false, false))
                {
                    plan.RadarTowers.Add(new PropLayoutSpec { Id = "radar_" + r, X = rPt.X, Y = rPt.Y });
                    ReserveArea(rPt.X, rPt.Y, 2, 2);
                }
            }

            // 5. Explosive Military Fuel Barrels
            void AddBarrelPair(int cx, int cy, int maxB)
            {
                if (plan.FuelBarrels.Count >= maxB) return;
                if (TryFindPropSpot(cx, cy, 5, out var b1, false, false))
                {
                    plan.FuelBarrels.Add(new PropLayoutSpec { Id = "brl_" + plan.FuelBarrels.Count, X = b1.X, Y = b1.Y });
                    ReserveArea(b1.X, b1.Y, 0, 0);
                    if (plan.FuelBarrels.Count < maxB && TryFindPropSpot(b1.X + (rng.Next(2) == 0 ? 2 : -2), b1.Y + rng.Next(-1, 2), 2, out var b2, false, false))
                    {
                        plan.FuelBarrels.Add(new PropLayoutSpec { Id = "brl_" + plan.FuelBarrels.Count, X = b2.X, Y = b2.Y });
                        ReserveArea(b2.X, b2.Y, 0, 0);
                    }
                }
            }

            int maxBarrels = plan.Is2x2 ? 22 : 10;
            AddBarrelPair(mgIn.X - 8, mgIn.Y + 1, maxBarrels);
            AddBarrelPair(mgIn.X + 8, mgIn.Y + 1, maxBarrels);
            AddBarrelPair(plan.PowerGenTile.X + 4, plan.PowerGenTile.Y - 2, maxBarrels);
            AddBarrelPair(plan.PlazaRect.X - 3, plan.PlazaRect.CenterY + 2, maxBarrels);
            for (int i = 0; i < plan.Buildings.Count && plan.FuelBarrels.Count < maxBarrels; i++)
            {
                var b = plan.Buildings[i];
                AddBarrelPair(b.X + b.W + 2, b.Y + 2, maxBarrels);
            }

            // 6. Anti-Tank Steel Hedgehogs
            void AddHedgehog(int x, int y, bool outside)
            {
                if (!TryFindPropSpot(x, y, 5, out var hp, allowOutsideYard: outside, allowRoad: false)) return;
                plan.Hedgehogs.Add(new PropLayoutSpec { Id = "hdg_" + plan.Hedgehogs.Count, X = hp.X, Y = hp.Y });
                ReserveArea(hp.X, hp.Y, 1, 1);
            }
            var mgOut = StepPointInward(plan.MainGateCenter, plan.GateSide ^ 1, 3, fw, fh);
            if (horizGate)
            {
                AddHedgehog(mgOut.X - 5, mgOut.Y, true);
                AddHedgehog(mgOut.X - 7, mgOut.Y + 1, true);
                AddHedgehog(mgOut.X + 5, mgOut.Y, true);
                AddHedgehog(mgOut.X + 7, mgOut.Y + 1, true);
            }
            else
            {
                AddHedgehog(mgOut.X, mgOut.Y - 5, true);
                AddHedgehog(mgOut.X + 1, mgOut.Y - 7, true);
                AddHedgehog(mgOut.X, mgOut.Y + 5, true);
                AddHedgehog(mgOut.X + 1, mgOut.Y + 7, true);
            }
            int maxHedgehogs = plan.Is2x2 ? 14 : 7;
            for (int i = 0; i < plan.Searchlights.Count && plan.Hedgehogs.Count < maxHedgehogs; i++)
            {
                var sl = plan.Searchlights[i];
                AddHedgehog((int)Math.Round(sl.WorldLocalX) + rng.Next(-3, 4), (int)Math.Round(sl.WorldLocalY) + rng.Next(-3, 4), false);
            }

            // 7. Military Ammo Supply Stacks
            int maxAmmoStacks = plan.Is2x2 ? 10 : 5;
            for (int i = 0; i < plan.SandbagSegments.Count && plan.AmmoCrateStacks.Count < maxAmmoStacks; i += 3)
            {
                var sb = plan.SandbagSegments[i];
                int ox = sb.Horizontal ? 0 : 2;
                int oy = sb.Horizontal ? 2 : 0;
                if (TryFindPropSpot(sb.X + ox, sb.Y + oy, 3, out var ap, false, false))
                {
                    plan.AmmoCrateStacks.Add(new PropLayoutSpec { Id = "ammo_" + plan.AmmoCrateStacks.Count, X = ap.X, Y = ap.Y });
                    ReserveArea(ap.X, ap.Y, 1, 1);
                }
            }

            // 8. Garrison Patrol & Guard Posts aligned to South DoorAnchors
            void AddPost(string role, int slotIdx, GridPoint p, float rad, bool isBoss = false, bool isTrainer = false, string trainingZoneId = null)
            {
                var clear = FindNearestClear(p.X, p.Y, 10);
                plan.Garrisons.Add(new GarrisonLayoutSpec
                {
                    RoleId = role,
                    TacticalSlotIndex = slotIdx,
                    WorldLocalX = clear.X + 0.5f,
                    WorldLocalY = clear.Y + 0.5f,
                    PatrolRadius = rad,
                    IsBossPost = isBoss,
                    IsDogTrainerPost = isTrainer,
                    TrainingZoneId = trainingZoneId,
                });
            }

            if (!plan.Is2x2)
            {
                AddPost("iron_shield_trooper", 6, mgIn, 5f);
                AddPost("iron_commando", 0, new GridPoint(plan.PlazaRect.CenterX - 2, plan.PlazaRect.CenterY), 6f);
                AddPost("iron_grenadier", 3, new GridPoint(plan.PlazaRect.CenterX + 3, plan.PlazaRect.CenterY - 2), 6f);
                AddPost("iron_emp_eng", 2, plan.PowerGenTile, 5f);
                if (plan.Buildings.Count > 0) AddPost("iron_sniper", 1, plan.Buildings[0].DoorAnchor, 4f);
                if (plan.Buildings.Count > 1) AddPost("iron_shield_trooper", 6, plan.Buildings[1].DoorAnchor, 5f);
                if (plan.Buildings.Count > 2) AddPost("iron_juggernaut", 3, plan.Buildings[2].DoorAnchor, 4f);
            }
            else
            {
                AddPost("iron_shield_trooper", 6, new GridPoint(mgIn.X - 3, mgIn.Y), 6f);
                AddPost("iron_shield_trooper", 6, new GridPoint(mgIn.X + 3, mgIn.Y), 6f);
                AddPost("iron_emp_eng", 2, plan.PowerGenTile, 5f);
                AddPost("iron_shield_trooper", 6, new GridPoint(plan.PowerGenTile.X + 4, plan.PowerGenTile.Y - 3), 5f);
                AddPost("iron_commander_boss", 7, new GridPoint(plan.PlazaRect.CenterX, plan.PlazaRect.CenterY), 6f, true);
                AddPost("iron_shield_trooper", 6, new GridPoint(plan.PlazaRect.CenterX - 5, plan.PlazaRect.CenterY - 4), 5f);
                AddPost("iron_grenadier", 3, new GridPoint(plan.PlazaRect.CenterX + 5, plan.PlazaRect.CenterY - 4), 5f);

                string[] poolRoles =
                {
                    "iron_commando", "iron_grenadier", "iron_sniper", "iron_juggernaut",
                    "iron_emp_eng", "iron_shield_trooper", "iron_sniper", "iron_commando"
                };
                int[] poolSlots = { 0, 3, 1, 3, 2, 6, 1, 0 };
                for (int k = 0; k < poolRoles.Length && k < plan.Buildings.Count; k++)
                {
                    AddPost(poolRoles[k], poolSlots[k], plan.Buildings[k % plan.Buildings.Count].DoorAnchor, 5.5f);
                }
            }

            // 9. Iron Order K9 Military War Hound Training Grounds inside open yard
            GridPoint trainerPt;
            int seedTrX = plan.PlazaRect.CenterX + (plan.Is2x2 ? 7 : 5);
            int seedTrY = plan.PlazaRect.CenterY - (plan.Is2x2 ? 4 : 3);
            if (!TryFindPropSpot(seedTrX, seedTrY, 10, out trainerPt, allowOutsideYard: false, allowRoad: false))
            {
                trainerPt = FindNearestClear(plan.PlazaRect.CenterX + 3, plan.PlazaRect.CenterY - 2, 12);
            }

            GridPoint dummyPt;
            if (!TryFindPropSpot(trainerPt.X + 5, trainerPt.Y + 1, 6, out dummyPt, allowOutsideYard: false, allowRoad: false))
            {
                dummyPt = FindNearestClear(trainerPt.X + 4, trainerPt.Y, 8);
            }
            if (Math.Abs(dummyPt.X - trainerPt.X) <= 1 && Math.Abs(dummyPt.Y - trainerPt.Y) <= 1)
            {
                dummyPt = FindNearestClear(trainerPt.X + 5, trainerPt.Y + 3, 10);
            }

            bool dummyHoriz = Math.Abs(dummyPt.X - trainerPt.X) >= Math.Abs(dummyPt.Y - trainerPt.Y);
            AddSandbag(dummyPt.X, dummyPt.Y, !dummyHoriz);
            ReserveArea(trainerPt.X, trainerPt.Y, 1, 1);

            var wpA = FindNearestClear(trainerPt.X + 2, trainerPt.Y + 4, 8);
            var wpB = FindNearestClear(dummyPt.X - 1, dummyPt.Y - 4, 8);
            var wpC = FindNearestClear(trainerPt.X - 3, trainerPt.Y + 2, 8);

            string zoneId = "k9_" + plan.Seed + "_0";
            var k9Zone = new DogTrainingZoneLayoutSpec
            {
                ZoneId = zoneId,
                TrainerLocalX = trainerPt.X + 0.5f,
                TrainerLocalY = trainerPt.Y + 0.5f,
                TargetLocalX = dummyPt.X + 0.5f,
                TargetLocalY = dummyPt.Y + 0.5f,
                DogCount = plan.Is2x2 ? 3 : 2,
            };
            k9Zone.WaypointsLocal.Add(new LocalPoint2D(wpA.X + 0.5f, wpA.Y + 0.5f));
            k9Zone.WaypointsLocal.Add(new LocalPoint2D(wpB.X + 0.5f, wpB.Y + 0.5f));
            k9Zone.WaypointsLocal.Add(new LocalPoint2D(wpC.X + 0.5f, wpC.Y + 0.5f));
            plan.DogTrainingZones.Add(k9Zone);

            AddPost("iron_commando", 0, trainerPt, 1.6f, isBoss: false, isTrainer: true, trainingZoneId: zoneId);
        }

        private static float GateToAngleDeg(int gateSide)
        {
            switch (gateSide & 3)
            {
                case 0: return 270f;
                case 1: return 90f;
                case 2: return 180f;
                default: return 0f;
            }
        }

        private static int ClampInt(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
