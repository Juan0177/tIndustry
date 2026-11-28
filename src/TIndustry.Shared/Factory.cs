namespace TIndustry.Shared;

/// <summary>
/// Playable factory simulation: miners → belts → forni/assemblatori → core stock.
/// Power: generators, nodes, batteries and consumers form networks (<see cref="PowerGrid"/>), each with its own
/// balance (<see cref="PowerSystem"/>).
/// </summary>
public sealed class Factory : IGameView
{
    /// <summary>The whole simulation state; <see cref="Simulation.Step"/> advances it.</summary>
    public GameState State { get; }

    private long nextItemId
    {
        get => State.NextItemId;
        set => State.NextItemId = value;
    }

    private long nextEntityId
    {
        get => State.NextEntityId;
        set => State.NextEntityId = value;
    }

    private List<Miner> miners => State.Miners;
    private List<Crafter> smelters => State.Smelters;
    private List<Crafter> assemblers => State.Assemblers;
    private List<Crafter> machines => State.Machines;
    private List<Generator> generators => State.Generators;
    private List<Extractor> extractors => State.Extractors;
    private List<PowerNode> powerNodes => State.PowerNodes;
    private List<Lamp> lamps => State.Lamps;
    private List<Battery> batteries => State.Batteries;
    private List<SolarPanel> solarPanels => State.SolarPanels;
    private List<StorageBlock> storages => State.Storages;

    public Factory(
        FactoryContent content,
        BeltGrid belts,
        IReadOnlySet<GridPosition> coreTiles,
        EconomyWallet? wallet = null,
        ResearchState? research = null,
        EconomySession? session = null)
    {
        var resolvedWallet = wallet ?? new EconomyWallet();
        State = new GameState(
            content,
            belts,
            coreTiles,
            resolvedWallet,
            research ?? ResearchState.CreateNew(content),
            session ?? new EconomySession(resolvedWallet.Money));
        BeltDefinition = belts.DefaultDefinition
            ?? content.RequireConveyor("conveyor-basic");
        JunctionDefinition = content.RequireConveyor("junction");
        RouterDefinition = content.RequireConveyor("router");
        SorterDefinition = content.RequireConveyor("sorter");
        SorterInvertedDefinition = content.RequireConveyor("sorter-inverted");
        OverflowGateDefinition = content.RequireConveyor(OverflowGateId);
        UnderflowGateDefinition = content.RequireConveyor(UnderflowGateId);
        BridgeDefinition = content.RequireConveyor("conveyor-bridge");
        BridgeLongDefinition = content.RequireConveyor(BridgeLongId);
    }

    /// <summary>Wraps an existing state (used by snapshots); definitions come from its content.</summary>
    internal Factory(GameState state)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        BeltDefinition = state.Belts.DefaultDefinition
            ?? state.Content.RequireConveyor("conveyor-basic");
        JunctionDefinition = state.Content.RequireConveyor("junction");
        RouterDefinition = state.Content.RequireConveyor("router");
        SorterDefinition = state.Content.RequireConveyor("sorter");
        SorterInvertedDefinition = state.Content.RequireConveyor("sorter-inverted");
        OverflowGateDefinition = state.Content.RequireConveyor(OverflowGateId);
        UnderflowGateDefinition = state.Content.RequireConveyor(UnderflowGateId);
        BridgeDefinition = state.Content.RequireConveyor("conveyor-bridge");
        BridgeLongDefinition = state.Content.RequireConveyor(BridgeLongId);
    }

    public FactoryContent Content => State.Content;
    public BeltGrid Belts => State.Belts;
    public ConveyorDefinition BeltDefinition { get; }
    public ConveyorDefinition JunctionDefinition { get; }
    public ConveyorDefinition RouterDefinition { get; }
    public ConveyorDefinition SorterDefinition { get; }

    public ConveyorDefinition SorterInvertedDefinition { get; }

    /// <summary>Content id of the overflow gate (<see cref="LogisticsKind.Gate"/>).</summary>
    public const string OverflowGateId = "overflow-gate";

    /// <summary>Content id of the underflow gate (<see cref="LogisticsKind.Gate"/>, inverted).</summary>
    public const string UnderflowGateId = "underflow-gate";

    public ConveyorDefinition OverflowGateDefinition { get; }
    public ConveyorDefinition UnderflowGateDefinition { get; }
    public ConveyorDefinition BridgeDefinition { get; }

    /// <summary>Content id of the long bridge (<see cref="LogisticsKind.Bridge"/> with a power use and a longer reach).</summary>
    public const string BridgeLongId = "bridge-long";

    public ConveyorDefinition BridgeLongDefinition { get; }

    /// <summary>The definition a bridge spec places: the long bridge's or the plain one's.</summary>
    private ConveyorDefinition BridgeDefinitionOf(BuildSpec spec) =>
        spec.Kind == BuildingKind.BridgeLong ? BridgeLongDefinition : BridgeDefinition;
    public IReadOnlySet<GridPosition> CoreTiles => State.CoreTiles;
    public int CoreTier => State.CoreTier;

    /// <summary>The builder drone of the Core's tier with the research upgrades (<see cref="GameState.EffectiveUnit"/>).</summary>
    public UnitDefinition EffectiveUnit => State.EffectiveUnit;
    public int CoreCapacity(string itemId) => State.Storage.Capacity(itemId);
    public EconomyWallet Wallet => State.Wallet;
    public ResearchState Research => State.Research;
    public EconomySession Session => State.Session;
    public string? ActiveCampaignLevelId
    {
        get => State.ActiveCampaignLevelId;
        set => State.ActiveCampaignLevelId = value;
    }

    public IReadOnlyList<(long A, long B)> PowerLinks => State.PowerGrid.Links;

    public IReadOnlyList<PowerNetworkView> PowerNetworks =>
        State.PowerGrid.Networks.Select(PowerNetworkView.Of).ToList();

    public PowerNetworkView? PowerNetworkOf(GridPosition tile) =>
        TryGetSpecAt(tile, out _, out var id) && State.PowerGrid.NetworkOf(id) is { } network
            ? PowerNetworkView.Of(network)
            : null;

    public IReadOnlyList<PowerBlock> PowerBlocks => PowerGrid.Blocks(State);

    public PowerBlock? PowerBlockAt(GridPosition tile) =>
        TryGetSpecAt(tile, out _, out var id) ? PowerGrid.FindBlock(State, id) : null;

    public PowerNodeLinks? PowerNodeLinksOf(long nodeId) =>
        powerNodes.Find(n => n.Id == nodeId) is { } node
            ? new PowerNodeLinks(
                node.Id,
                State.PowerGrid.LinksOf(node.Id),
                PowerGrid.MaxLinksOf(Content, node),
                PowerGrid.RangeOf(Content, node))
            : null;

    public bool PowerLinkInRange(long fromNodeId, long toEntityId) =>
        powerNodes.Find(n => n.Id == fromNodeId) is { } from
        && PowerGrid.FindBlock(State, toEntityId) is { } to
        && LinkReaches(from, to);

    public TerrainMap? Terrain
    {
        get => State.Terrain;
        set => State.Terrain = value;
    }

    public long CoreDeliveredItems
    {
        get => State.CoreDeliveredItems;
        private set => State.CoreDeliveredItems = value;
    }

    public IReadOnlyList<Miner> Miners => miners;
    public IReadOnlyList<Crafter> Smelters => smelters;
    public IReadOnlyList<Crafter> Assemblers => assemblers;

    /// <summary>The other craft machines (advanced smelter, graphite press, separator, plasticizer), in id order.</summary>
    public IReadOnlyList<Crafter> Machines => machines;
    public IReadOnlyList<Generator> Generators => generators;
    public IReadOnlyList<Extractor> Extractors => extractors;
    public IReadOnlyList<PowerNode> PowerNodes => powerNodes;
    public IReadOnlyList<Lamp> Lamps => lamps;
    public IReadOnlyList<BridgePower> BridgePowers => State.BridgePowers;
    public IReadOnlyList<Battery> Batteries => batteries;
    public IReadOnlyList<SolarPanel> SolarPanels => solarPanels;

    /// <summary>The finished stock-exchange screen (one per game), or null; active when it touches the Core.</summary>
    public MarketScreen? MarketScreen => State.MarketScreen;

    /// <summary>
    /// Recomputes whether the market screen is active (finished and touching the Core) and
    /// <see cref="GameState.HasMarketScreen"/>. Factory calls it after every change of the screen or of the Core.
    /// </summary>
    public void RefreshMarketScreen() => State.RefreshMarketScreen();

    /// <summary>Lasers and power networks.</summary>
    public PowerGrid PowerGrid => State.PowerGrid;
    public IReadOnlyList<StorageBlock> Storages => storagesView ??= storages.AsReadOnly();
    private IReadOnlyList<StorageBlock>? storagesView;
    public GameRules Rules => State.Rules;

    /// <inheritdoc cref="GameRules.DayNight"/>
    public DayNightMode DayNight => State.Rules.DayNight;

    public DayNightPhase DayNightPhase => DayNightClock.PhaseAt(State.Rules.DayNight, State.FirstBuildTick, State.CurrentTick);

    public int Light => DayNightClock.LightAt(State.Rules.DayNight, State.FirstBuildTick, State.CurrentTick);

    public long? TicksToNextChange =>
        DayNightClock.TicksToNextChange(State.Rules.DayNight, State.FirstBuildTick, State.CurrentTick);

    public long? FirstBuildTick => State.FirstBuildTick;

    /// <summary>
    /// A block was placed (a site opened or an instant placement accepted from a player's command): the world's time
    /// starts now, the first time only (<see cref="GameState.FirstBuildTick"/>).
    /// </summary>
    internal void NoteFirstBuild() => State.FirstBuildTick ??= State.CurrentTick;

    public long NextItemId => nextItemId;
    public long NextEntityId => nextEntityId;

    /// <summary>Fixed ticks simulated so far (<see cref="SimulationClock.TickSeconds"/> each).</summary>
    public long CurrentTick
    {
        get => State.CurrentTick;
        private set => State.CurrentTick = value;
    }

    IReadOnlyDictionary<GridPosition, BeltGridCell> IGameView.Belts => Belts.Cells;
    IWalletView IGameView.Wallet => Wallet;
    IResearchView IGameView.Research => Research;
    ISessionView IGameView.Session => Session;

    public bool IsBeltCorner(GridPosition position) => GetBeltShape(position) == BeltShape.Corner;

    public BeltShape GetBeltShape(GridPosition position) =>
        BeltIncoming().TryGetValue(position, out var entry) ? entry.Shape : BeltShape.Straight;

    public bool IsJunctionSideConnected(GridPosition position, Direction side) =>
        BeltIncoming().TryGetValue(position, out var entry) && (entry.JunctionSides & (1 << (int)side)) != 0;

    /// <summary>
    /// Mindustry's auto-junction: a dragged belt line facing <paramref name="direction"/> that crosses a plain belt
    /// perpendicular to it puts a junction there, so both lines keep flowing. Only where the junction behaves like the
    /// belt it replaces: the crossed belt is straight (not a corner or T; the dragged line joining its side is
    /// fine), fed from behind by logistics only (no building feeds it) and hands over to a logistics cell ahead (not the Core or a building);
    /// the cell has no plan (not marked for removal). Whether the cell lies inside the dragged line is the line's call
    /// (<see cref="PlacementLine"/>, <see cref="BeltLine.IsInterior"/>): two crossings in a row both become junctions.
    /// Routers, sorters, bridges, junctions and parallel belts are never crossings.
    /// </summary>
    public BeltCrossing BeltCrossingAt(GridPosition position, Direction direction)
    {
        if (!Belts.TryGet(position, out var cell)
            || cell.Kind != LogisticsKind.Belt
            || cell.Direction == direction
            || cell.Direction == DirectionMath.Opposite(direction)
            || GetBeltShape(position) is BeltShape.Corner or BeltShape.T
            || IsPlannedTile(position)
            || !Belts.Contains(position.Step(cell.Direction)))
        {
            return BeltCrossing.None;
        }

        BeltIncoming(); // builds the building-feed lookup used below
        var logistics = Belts.Feeders(position, cell.Direction, null);
        var all = Belts.Feeders(position, cell.Direction, buildingFeeds);
        if (!logistics.Back || all != logistics)
        {
            return BeltCrossing.None;
        }

        return IsStructureUnlocked(BuildSpec.StructureIdFor(BuildingKind.Junction)!)
            ? BeltCrossing.Junction
            : BeltCrossing.None;
    }

    /// <summary>
    /// Mindustry's replace for the 1×1 logistics blocks (<see cref="IsReplaceableLogistics"/>: belts of every tier, the
    /// armored and the stack conveyor too, junction, router, both sorters and both gates; never a bridge):
    /// <see cref="BeltOverBelt.None"/> unless <paramref name="cell"/> holds one that no plan, mark for removal or site
    /// touches and <paramref name="conveyorId"/> (a structure id) is one too; then <see cref="BeltOverBelt.Replace"/>
    /// (another id), <see cref="BeltOverBelt.Rotate"/> (the same belt or stack conveyor facing another way) or
    /// <see cref="BeltOverBelt.Same"/> (the same id otherwise: a router, a sorter, a gate or a junction has no direction).
    /// A building of a family (<see cref="BuildSpec.FamilyOf"/>: miners, smelters, generators, batteries) with its origin
    /// on <paramref name="cell"/> follows <see cref="BuildingOver"/> instead (never <see cref="BeltOverBelt.Rotate"/>).
    /// </summary>
    public BeltOverBelt BeltOverBeltAt(GridPosition cell, Direction direction, string conveyorId) =>
        BeltOverBeltAt(cell, direction, conveyorId, ignoring: null);

    /// <summary>True for the logistics kinds that replace one another by placing over: every 1×1 one, not the bridge.</summary>
    public static bool IsReplaceableLogistics(LogisticsKind kind) => kind is not LogisticsKind.Bridge;

    /// <summary>True while the build plan's cell still answers <see cref="BeltOverBelt.Replace"/>, the plan itself aside.</summary>
    internal bool IsReplacePlan(BuildPlan plan) =>
        !plan.Breaking
        && BeltOverBeltAt(plan.Spec.Origin, plan.Spec.Direction, plan.Spec.StructureId, plan) == BeltOverBelt.Replace;

    private BeltOverBelt BeltOverBeltAt(GridPosition cell, Direction direction, string structureId, BuildPlan? ignoring)
    {
        if (BuildSpec.FamilyOf(structureId) >= 0)
        {
            return BuildingOver(new BuildSpec(structureId, BuildSpec.KindFor(structureId), cell, direction), ignoring, checkPlans: true)
                .Outcome;
        }

        if (!Belts.TryGet(cell, out var old)
            || !IsReplaceableLogistics(old.Kind)
            || Content.FindConveyor(structureId) is not { } conveyor
            || !IsReplaceableLogistics(conveyor.Kind)
            || State.Builders.Any(b => b.Plans.Any(p =>
                !ReferenceEquals(p, ignoring) && !p.Breaking && Footprint(p.Spec).Contains(cell)))
            || TryGetSiteAt(cell, out _)
            || State.Builders.Any(b => b.Plans.Any(p => p.Breaking && p.Spec.Origin == cell)))
        {
            return BeltOverBelt.None;
        }

        return !string.Equals(old.Definition.Id, structureId, StringComparison.Ordinal) ? BeltOverBelt.Replace
            : old.HasDirection && old.Direction != direction ? BeltOverBelt.Rotate
            : BeltOverBelt.Same;
    }

    /// <summary>
    /// Mindustry's replace for the buildings of a family (<see cref="BuildSpec.FamilyOf"/>): every building touching the
    /// footprint of <paramref name="spec"/> is of its family and lies wholly inside it, there is at least one, and every
    /// other cell of the footprint is free as for a normal placement (no Core, belt, building, site, wall or deep water);
    /// no site stands on it and, with <paramref name="checkPlans"/>, no build plan (other than
    /// <paramref name="ignoring"/>) touches it and no old block is marked for removal. Then
    /// <see cref="BeltOverBelt.Same"/> (one old block of the same id on the same origin: nothing to do) or
    /// <see cref="BeltOverBelt.Replace"/> with the old blocks' specs, top row first; but a new block its placement rules
    /// refuse there (a miner whose tier cannot dig the ore) gives <see cref="BeltOverBelt.None"/> and that refusal in
    /// <c>Rule</c>. Anything else is <see cref="BeltOverBelt.None"/> with no rule: placed (or refused) as usual.
    /// </summary>
    private (BeltOverBelt Outcome, IReadOnlyList<BuildSpec> Old, RefusalCode? Rule) BuildingOver(
        BuildSpec spec, BuildPlan? ignoring, bool checkPlans)
    {
        var family = BuildSpec.FamilyOf(spec.StructureId);
        if (family < 0 || !IsValidSpec(spec))
        {
            return (BeltOverBelt.None, [], null);
        }

        var footprint = Footprint(spec);
        var old = new List<BuildSpec>();
        var covered = new HashSet<GridPosition>(); // lookup only, never iterated
        foreach (var tile in footprint)
        {
            if (covered.Contains(tile) || !TryGetSpecAt(tile, out var under, out _))
            {
                continue;
            }

            if (BuildSpec.FamilyOf(under.StructureId) != family)
            {
                return (BeltOverBelt.None, [], null);
            }

            var tiles = Footprint(under);
            if (!tiles.All(footprint.Contains))
            {
                return (BeltOverBelt.None, [], null);
            }

            old.Add(under);
            covered.UnionWith(tiles);
        }

        if (old.Count == 0
            || footprint.Any(tile => TryGetSiteAt(tile, out _)
                || (!covered.Contains(tile)
                    && (tile.X < 0 || tile.Y < 0 || TerrainBlocks(tile) || CoreTiles.Contains(tile)
                        || Belts.Contains(tile) || IsBuildingTile(tile))))
            || (checkPlans && State.Builders.Any(b => b.Plans.Any(p =>
                !ReferenceEquals(p, ignoring)
                && (p.Breaking ? covered.Contains(p.Spec.Origin) : Footprint(p.Spec).Any(footprint.Contains))))))
        {
            return (BeltOverBelt.None, [], null);
        }

        if (old is [var only]
            && string.Equals(only.StructureId, spec.StructureId, StringComparison.Ordinal)
            && only.Origin == spec.Origin)
        {
            return (BeltOverBelt.Same, [], null);
        }

        if (BuildSpec.IsMiner(spec.Kind) && MinerTooWeak(spec.Origin, spec.StructureId))
        {
            return (BeltOverBelt.None, [], RefusalCode.NeedsAdvancedMiner);
        }

        return (BeltOverBelt.Replace, old, null);
    }

    /// <summary>
    /// The specs of the blocks placing <paramref name="spec"/> replaces (<see cref="BeltOverBelt.Replace"/> of
    /// <see cref="BeltOverBeltAt(GridPosition, Direction, string)"/>): the 1×1 logistics block under its origin, or the
    /// buildings of its family inside its footprint (top row first). Empty when it replaces nothing.
    /// </summary>
    public IReadOnlyList<BuildSpec> ReplacedBy(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return BeltOverBeltAt(spec.Origin, spec.Direction, spec.StructureId) == BeltOverBelt.Replace
            ? ReplacedSpecsUnder(spec)
            : [];
    }

    /// <summary>
    /// The specs of the blocks <paramref name="spec"/> would replace, build plans aside (a starting site's own plan
    /// covers the cells): the logistics cell under its origin, or the buildings of its family (<see cref="BuildingOver"/>).
    /// Empty when there is none.
    /// </summary>
    private IReadOnlyList<BuildSpec> ReplacedSpecsUnder(BuildSpec spec)
    {
        if (BuildSpec.FamilyOf(spec.StructureId) >= 0)
        {
            return BuildingOver(spec, ignoring: null, checkPlans: false) is (BeltOverBelt.Replace, var old, _) ? old : [];
        }

        return Belts.TryGet(spec.Origin, out var cell) && IsReplaceableLogistics(cell.Kind)
            && TryGetSpecAt(spec.Origin, out var under, out _)
                ? [under]
                : [];
    }

    /// <summary>
    /// Takes away without refund the blocks <paramref name="spec"/> replaces (<see cref="ReplacedSpecsUnder"/>), returning
    /// each with its spec, its items (front first, positions, junction queues and packs kept) and its state. False,
    /// changing nothing, when there is none.
    /// </summary>
    internal bool TryTakeForReplacement(BuildSpec spec, out IReadOnlyList<ReplacedBlock> taken)
    {
        taken = [];
        var specs = ReplacedSpecsUnder(spec);
        if (specs.Count == 0)
        {
            return false;
        }

        var blocks = new List<ReplacedBlock>(specs.Count);
        foreach (var oldSpec in specs)
        {
            var block = TakeSnapshot(oldSpec);
            if (block is null || !RemoveInstant(oldSpec.Origin, refund: false))
            {
                // Cannot happen (each old block stands on its origin): what was taken comes back as it was.
                RestoreReplaced(blocks);
                return false;
            }

            blocks.Add(block);
        }

        taken = blocks;
        return true;
    }

    /// <summary>
    /// The block <paramref name="oldSpec"/> stands for as a replacement keeps it: a logistics cell's items and state, a
    /// craft machine's buffers, a generator's fuel, a battery's charge (a miner has nothing beyond its spec). Null when it
    /// is not there.
    /// </summary>
    private ReplacedBlock? TakeSnapshot(BuildSpec oldSpec)
    {
        if (BuildSpec.FamilyOf(oldSpec.StructureId) < 0)
        {
            return Belts.TryGet(oldSpec.Origin, out var cell)
                ? new ReplacedBlock(oldSpec, cell.Items.Select(CopyItem).ToList(), LogisticsStateOf(cell))
                : null;
        }

        if (!TryGetSpecAt(oldSpec.Origin, out _, out var entityId))
        {
            return null;
        }

        ReplacedState? state = null;
        if (CraftMachines().FirstOrDefault(c => c.Id == entityId) is { } crafter)
        {
            state = new ReplacedCrafterState(
                crafter.Progress,
                crafter.IsCrafting,
                crafter.InputBuffer
                    .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                    .Select(kv => new ResourceAmount(kv.Key, kv.Value))
                    .ToList(),
                crafter.OutputQueue.ToList(),
                crafter.EjectIndex,
                crafter.ItemsCrafted,
                crafter.FuelBuffer,
                crafter.BurnRemaining);
        }
        else if (generators.Find(g => g.Id == entityId) is { } generator)
        {
            state = new ReplacedGeneratorState(
                generator.FuelCounts().Select(f => new ResourceAmount(f.ItemId, f.Count)).ToList(),
                generator.BurnRemaining,
                generator.FuelConsumed);
        }
        else if (batteries.Find(b => b.Id == entityId) is { } battery)
        {
            state = new ReplacedBatteryState(battery.Charge);
        }

        return new ReplacedBlock(oldSpec, [], state);
    }

    /// <summary>A copy of <paramref name="item"/> that keeps what a save keeps (not the carry of the tick).</summary>
    private static TransportedItem CopyItem(TransportedItem item) =>
        new(item.Id, item.ItemId, item.Progress, item.Travel) { Count = item.Count, JunctionTicks = item.JunctionTicks };

    /// <summary>The state of a logistics cell beyond its spec and items; null when it is all at rest (0).</summary>
    private static ReplacedLogisticsState? LogisticsStateOf(BeltGridCell cell)
    {
        var state = cell.Kind switch
        {
            LogisticsKind.Router => new ReplacedLogisticsState(
                RouterTurn: cell.RouterTurn, RouterWaitTicks: cell.RouterWaitTicks, RouterFrom: cell.RouterFrom),
            LogisticsKind.Sorter or LogisticsKind.Gate => new ReplacedLogisticsState(SorterTurns: cell.SorterTurns),
            LogisticsKind.Stack => new ReplacedLogisticsState(StackWaitTicks: cell.StackWaitTicks),
            _ => null
        };
        return state == new ReplacedLogisticsState() ? null : state;
    }

    /// <summary>
    /// Ends a replacement on the new block of <paramref name="spec"/>: it keeps the items of <paramref name="taken"/> it
    /// can hold through its normal acceptance (<see cref="KeepItems"/>) and the others go to the Core; the old cost beyond
    /// the credit comes back at each old block's refund share (<see cref="RefundBasisPointsFor"/>, rounded up once per line).
    /// </summary>
    internal void SettleReplacement(BuildSpec spec, IReadOnlyList<ReplacedBlock> taken)
    {
        if (BuildSpec.FamilyOf(spec.StructureId) >= 0)
        {
            SettleBuilding(spec, taken);
        }
        else
        {
            ItemsToCore(Belts.TryGet(spec.Origin, out var cell)
                ? KeepItems(cell, taken)
                : taken.SelectMany(b => b.Items).ToList());
        }

        RefundExcess(spec, taken);
    }

    /// <summary>
    /// Hands the contents of the replaced buildings of <paramref name="taken"/> to the new one on the origin of
    /// <paramref name="spec"/>, old block by old block in order; what it does not take goes to the Core. A craft machine
    /// takes the inputs its recipes accept (those of a craft under way come back first: the craft starts over), the
    /// coal its fuel buffer accepts and the finished pieces one of its recipes makes; the progress and the burn under way
    /// are lost. A generator takes the fuels it burns up to its buffer; the burn under way is lost. A battery takes the
    /// summed charge up to its capacity: the excess is lost, like the surplus of a full network. A miner has nothing to
    /// hand over: the new one digs what its own footprint covers.
    /// </summary>
    private void SettleBuilding(BuildSpec spec, IReadOnlyList<ReplacedBlock> taken)
    {
        var toCore = new List<ResourceAmount>();
        if (CraftMachines().FirstOrDefault(c => c.Position == spec.Origin) is { } crafter)
        {
            foreach (var old in taken)
            {
                if (old.State is not ReplacedCrafterState state)
                {
                    toCore.AddRange(ContentsOf(old));
                    continue;
                }

                var under = state.IsCrafting && old.Spec.RecipeId is { } recipeId ? Content.FindRecipe(recipeId) : null;
                foreach (var input in (under?.Inputs ?? []).Concat(state.Inputs))
                {
                    Hand(input.ItemId, input.Amount, crafter.TryAccept);
                }

                Hand(Crafter.FuelItemId, state.FuelBuffer, crafter.TryAcceptFuel);
                foreach (var output in state.Outputs)
                {
                    if (crafter.AvailableRecipes.Any(r => r.Outputs.Any(o => o.ItemId == output)))
                    {
                        crafter.AddOutput(output);
                    }
                    else
                    {
                        toCore.Add(new ResourceAmount(output, 1));
                    }
                }
            }
        }
        else if (generators.Find(g => g.Position == spec.Origin) is { } generator)
        {
            foreach (var old in taken)
            {
                if (old.State is ReplacedGeneratorState state)
                {
                    foreach (var fuel in state.Fuels)
                    {
                        Hand(fuel.ItemId, fuel.Amount, generator.TryAcceptFuel);
                    }
                }
                else
                {
                    toCore.AddRange(ContentsOf(old));
                }
            }
        }
        else if (batteries.Find(b => b.Position == spec.Origin) is { } battery)
        {
            var charge = taken.Sum(old => old.State is ReplacedBatteryState state ? Math.Max(0, state.Charge) : 0);
            battery.Charge = Math.Min(charge, Battery.CapacityOf(Content, battery.DefinitionId));
        }
        else
        {
            // A miner (nothing to hand over), or the new block is missing (cannot happen): nothing is lost.
            toCore.AddRange(taken.SelectMany(ContentsOf));
        }

        foreach (var (itemId, amount) in toCore.Where(c => c.Amount > 0))
        {
            State.Storage.Return(itemId, amount);
        }

        // The battery's charge (and every new block) counts in its network from now on.
        PowerBlocksChanged();

        void Hand(string itemId, int amount, Func<string, bool> accept)
        {
            var left = Math.Max(0, amount);
            while (left > 0 && accept(itemId))
            {
                left--;
            }

            if (left > 0)
            {
                toCore.Add(new ResourceAmount(itemId, left));
            }
        }
    }

    /// <summary>
    /// Every piece a replaced block holds, for the Core when it cannot come back: its items (a pack counts its pieces), a
    /// craft machine's inputs (a craft under way included), coal and finished pieces, a generator's fuels.
    /// </summary>
    private IEnumerable<ResourceAmount> ContentsOf(ReplacedBlock old)
    {
        foreach (var item in old.Items)
        {
            yield return new ResourceAmount(item.ItemId, item.Count);
        }

        switch (old.State)
        {
            case ReplacedCrafterState crafter:
                if (crafter.IsCrafting && old.Spec.RecipeId is { } recipeId && Content.FindRecipe(recipeId) is { } recipe)
                {
                    foreach (var input in recipe.Inputs)
                    {
                        yield return input;
                    }
                }

                foreach (var input in crafter.Inputs)
                {
                    yield return input;
                }

                yield return new ResourceAmount(Crafter.FuelItemId, crafter.FuelBuffer);
                foreach (var output in crafter.Outputs)
                {
                    yield return new ResourceAmount(output, 1);
                }

                break;
            case ReplacedGeneratorState generator:
                foreach (var fuel in generator.Fuels)
                {
                    yield return fuel;
                }

                break;
        }
    }

    /// <summary>Puts every piece of <paramref name="taken"/> in the Core's stock, even over its maximum (a dropped replacement).</summary>
    private void ContentsToCore(IEnumerable<ReplacedBlock> taken)
    {
        foreach (var (itemId, amount) in taken.SelectMany(ContentsOf))
        {
            if (amount > 0)
            {
                State.Storage.Return(itemId, amount);
            }
        }
    }

    /// <summary>
    /// Puts into the new <paramref name="cell"/> the items of <paramref name="taken"/> it holds by its normal acceptance,
    /// in order, and returns the others. A belt: single pieces, front first, each kept where it was but never past the
    /// cell nor closer than the spacing to the one ahead, up to its capacity (a pack is no belt item). A junction: each
    /// single piece in the queue of its way (a belt's or stack's direction, the way it crossed a junction, away from the
    /// side it came into a router), up to <see cref="BeltGridCell.JunctionQueueLength"/> per queue. A router: the first
    /// single piece, which it never hands back to the side it came from. A stack conveyor's loading cell: the single
    /// pieces that join the pack its first one starts (<see cref="BeltGridCell.CanLoad"/>); any other stack cell, a sorter
    /// and a gate hold nothing.
    /// </summary>
    private static List<TransportedItem> KeepItems(BeltGridCell cell, IReadOnlyList<ReplacedBlock> taken)
    {
        var rest = new List<TransportedItem>();
        var kept = new List<TransportedItem>();
        foreach (var old in taken)
        {
            foreach (var item in old.Items)
            {
                if (item.Count == 1 && TryKeep(item, old))
                {
                    continue;
                }

                rest.Add(item);
            }
        }

        switch (cell.Kind)
        {
            case LogisticsKind.Belt or LogisticsKind.Junction:
                cell.RestoreState(kept);
                break;
            case LogisticsKind.Router when kept is [var held]:
                cell.RestoreState(kept);
                cell.RestoreRouter(0, 0, held.Travel is { } way ? DirectionMath.Opposite(way) : null);
                held.Travel = null;
                break;
        }

        return rest;

        bool TryKeep(TransportedItem item, ReplacedBlock old)
        {
            var def = cell.Definition;
            switch (cell.Kind)
            {
                case LogisticsKind.Belt:
                {
                    var limit = kept.Count == 0 ? 1f : kept[^1].Progress - def.ItemSpacing;
                    if (kept.Count >= def.Capacity || limit < 0f)
                    {
                        return false;
                    }

                    item.Progress = Math.Clamp(item.Progress, 0f, limit);
                    item.Travel = null;
                    item.JunctionTicks = null;
                    kept.Add(item);
                    return true;
                }
                case LogisticsKind.Junction:
                {
                    if (WayOf(item, old) is not { } way
                        || kept.Count(k => k.Travel == way) >= BeltGridCell.JunctionQueueLength)
                    {
                        return false;
                    }

                    // Its crossing so far is what its progress says (BeltCell.RestoreItems).
                    item.Travel = way;
                    item.JunctionTicks = null;
                    kept.Add(item);
                    return true;
                }
                case LogisticsKind.Router:
                {
                    if (kept.Count > 0)
                    {
                        return false;
                    }

                    // Travel holds the way it was going until the router state is set (above).
                    item.Travel = WayOf(item, old);
                    item.JunctionTicks = null;
                    item.Progress = 0f;
                    kept.Add(item);
                    return true;
                }
                case LogisticsKind.Stack:
                    // TryLoad starts the pack with the first piece and counts the next ones into it.
                    return cell.IsStackLoader && cell.TryLoad(item);
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// The way <paramref name="item"/> was travelling in the replaced <paramref name="old"/> block: a belt's or a stack
    /// conveyor's direction, its junction queue, away from the side it came into a router; null when unknown.
    /// </summary>
    private static Direction? WayOf(TransportedItem item, ReplacedBlock old) =>
        old.Spec.Kind switch
        {
            null => old.Spec.Direction, // a belt or a stack conveyor
            BuildingKind.Junction => item.Travel,
            BuildingKind.Router => old.State is ReplacedLogisticsState { RouterFrom: { } from }
                ? DirectionMath.Opposite(from)
                : null,
            _ => null
        };

    /// <summary>
    /// Gives back the old cost of <paramref name="taken"/> beyond the credit of <paramref name="spec"/>: the credit
    /// (<see cref="Construction.Credit"/> against all the old blocks together) is used block by block in order, and what
    /// each block has left comes back at its own refund share, rounded up once per line.
    /// </summary>
    private void RefundExcess(BuildSpec spec, IReadOnlyList<ReplacedBlock> taken)
    {
        var newCost = CostOf(spec);
        var left = Construction.Credit(newCost, Construction.CostOfAll(Content, taken.Select(b => b.Spec)));
        foreach (var old in taken)
        {
            var basisPoints = RefundBasisPointsFor(old.Spec);
            foreach (var line in CostOf(old.Spec))
            {
                var used = 0;
                for (var i = 0; i < newCost.Count; i++)
                {
                    if (string.Equals(newCost[i].ItemId, line.ItemId, StringComparison.Ordinal))
                    {
                        used = Math.Min(line.Amount, left[i]);
                        left[i] -= used;
                    }
                }

                var back = Construction.RefundShare(line.Amount - used, basisPoints);
                if (back <= 0)
                {
                    continue;
                }

                if (line.ItemId is { } itemId)
                {
                    State.Storage.AddClamped(itemId, back);
                }
                else
                {
                    Wallet.AddMoney(back);
                }
            }
        }
    }

    /// <summary>
    /// Puts the blocks of a cancelled replacement back, free, with all their items and their state. The site kept the
    /// cells and a loaded <see cref="ConstructSite.Replaced"/> is checked (<see cref="IsReplaceable"/>), so this always
    /// succeeds; should it not, the items go to the Core rather than vanish.
    /// </summary>
    internal void RestoreReplaced(IReadOnlyList<ReplacedBlock> taken)
    {
        foreach (var old in taken)
        {
            if (!PlaceInstant(old.Spec, charge: false))
            {
                ContentsToCore([old]);
                continue;
            }

            if (Belts.TryGet(old.Spec.Origin, out var cell))
            {
                cell.RestoreState(old.Items, filter: old.Spec.FilterItemId);
                if (old.State is ReplacedLogisticsState state)
                {
                    cell.RestoreRouter(state.RouterTurn, state.RouterWaitTicks, state.RouterFrom);
                    cell.RestoreSorter(state.SorterTurns);
                    cell.RestoreStackWait(state.StackWaitTicks);
                }

                continue;
            }

            // A building comes back with a new entity id and no lasers (those to it went when it was taken).
            switch (old.State)
            {
                case ReplacedCrafterState state
                    when CraftMachines().FirstOrDefault(c => c.Position == old.Spec.Origin) is { } crafter:
                {
                    var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var input in state.Inputs)
                    {
                        inputs[input.ItemId] = input.Amount;
                    }

                    crafter.RestoreCraftState(
                        state.Progress, state.IsCrafting, inputs, state.Outputs, state.EjectIndex, state.ItemsCrafted,
                        state.FuelBuffer, state.BurnRemaining);
                    break;
                }
                case ReplacedGeneratorState state when generators.Find(g => g.Position == old.Spec.Origin) is { } generator:
                    generator.RestoreFuels(
                        state.Fuels.Select(f => (f.ItemId, f.Amount)), state.BurnRemaining, state.FuelConsumed);
                    break;
                case ReplacedBatteryState state when batteries.Find(b => b.Position == old.Spec.Origin) is { } battery:
                    battery.Charge = state.Charge;
                    PowerBlocksChanged();
                    break;
            }
        }
    }

    /// <summary>
    /// Whether a loaded site of <paramref name="site"/> can put <paramref name="taken"/> back: both are 1×1 logistics
    /// blocks of different ids (<see cref="IsReplaceableLogistics"/>), the old one alone, on the site's cell, a valid spec
    /// of its kind (the kind its id names), with items and state of that kind. Content may have dropped or changed a block.
    /// </summary>
    private bool IsReplaceable(BuildSpec site, IReadOnlyList<ReplacedBlock> taken)
    {
        if (BuildSpec.FamilyOf(site.StructureId) >= 0)
        {
            return IsReplaceableBuilding(site, taken);
        }

        if (taken is not [var old]
            || Content.FindConveyor(site.StructureId) is not { } newDef
            || !IsReplaceableLogistics(newDef.Kind)
            || Content.FindConveyor(old.Spec.StructureId) is not { } def
            || !IsReplaceableLogistics(def.Kind)
            || string.Equals(def.Id, newDef.Id, StringComparison.Ordinal)
            || old.Spec.Origin != site.Origin
            || old.Spec.Kind != BuildSpec.KindFor(old.Spec.StructureId)
            || !IsValidSpec(old.Spec))
        {
            return false;
        }

        // A pack only on a stack conveyor; a router holds one piece; a sorter or a gate nothing.
        var packSize = def.Kind == LogisticsKind.Stack ? BeltGrid.StackPackSize : 1;
        var most = def.Kind switch
        {
            LogisticsKind.Router => 1,
            LogisticsKind.Sorter or LogisticsKind.Gate => 0,
            LogisticsKind.Junction => BeltGridCell.JunctionQueueLength * DirectionMath.All.Length,
            _ => def.Capacity
        };
        if (old.Items.Count > most || old.Items.Any(i => i.Count < 1 || i.Count > packSize))
        {
            return false;
        }

        return old.State is not ReplacedLogisticsState state
            || (state.SorterTurns is >= 0 and <= 0b1111
                && (state.SorterTurns == 0 || def.Kind is LogisticsKind.Sorter or LogisticsKind.Gate)
                && state.RouterTurn >= 0 && state.RouterTurn < DirectionMath.All.Length
                && state.RouterWaitTicks is >= 0 and <= BeltGridCell.RouterTicks
                && (def.Kind == LogisticsKind.Router || (state.RouterTurn == 0 && state.RouterWaitTicks == 0 && state.RouterFrom is null))
                && state.StackWaitTicks >= 0 && state.StackWaitTicks < BeltGrid.StackWaitTicks
                && (state.StackWaitTicks == 0 || def.Kind == LogisticsKind.Stack));
    }

    /// <summary>
    /// Whether a loaded site of <paramref name="site"/> (a building of a family) can put <paramref name="taken"/> back:
    /// one or more valid specs of its family, each the kind its id names, wholly inside the site's footprint and not
    /// overlapping, not the same block on the same origin alone, holding no items and a state of their kind within its
    /// bounds (a craft machine's buffers, a generator's fuels of its own, a battery's charge up to its capacity).
    /// </summary>
    private bool IsReplaceableBuilding(BuildSpec site, IReadOnlyList<ReplacedBlock> taken)
    {
        var family = BuildSpec.FamilyOf(site.StructureId);
        if (taken.Count == 0
            || site.Kind != BuildSpec.KindFor(site.StructureId)
            || !IsValidSpec(site)
            || (taken is [var alone]
                && string.Equals(alone.Spec.StructureId, site.StructureId, StringComparison.Ordinal)
                && alone.Spec.Origin == site.Origin))
        {
            return false;
        }

        var footprint = Footprint(site);
        var covered = new HashSet<GridPosition>(); // lookup only
        foreach (var old in taken)
        {
            var spec = old.Spec;
            if (BuildSpec.FamilyOf(spec.StructureId) != family
                || spec.Kind != BuildSpec.KindFor(spec.StructureId)
                || !IsValidSpec(spec)
                || old.Items.Count > 0)
            {
                return false;
            }

            foreach (var tile in Footprint(spec))
            {
                if (!footprint.Contains(tile) || !covered.Add(tile))
                {
                    return false;
                }
            }

            var valid = old.State switch
            {
                null => true,
                ReplacedCrafterState s => BuildSpec.IsCrafter(spec.Kind)
                    && s.Progress is >= 0f and <= 1f
                    && s.BurnRemaining >= 0f && !float.IsInfinity(s.BurnRemaining)
                    && s.FuelBuffer is >= 0 and <= Crafter.FuelBufferCapacity
                    && s.EjectIndex >= 0 && s.ItemsCrafted >= 0
                    && s.Inputs.All(i => i.Amount >= 0 && Content.IsKnownItem(i.ItemId))
                    && s.Outputs.All(Content.IsKnownItem),
                ReplacedGeneratorState s => Generator.IsGeneratorId(spec.StructureId)
                    && s.BurnRemaining >= 0f && !float.IsInfinity(s.BurnRemaining) && s.FuelConsumed >= 0
                    && s.Fuels.All(f => f.Amount >= 0
                        && Generator.FuelsOf(Content, spec.StructureId).Any(d => d.ItemId == f.ItemId))
                    && s.Fuels.Sum(f => (long)f.Amount) <= Generator.FuelBufferCapacity,
                ReplacedBatteryState s => Battery.IsBatteryId(spec.StructureId)
                    && s.Charge >= 0 && s.Charge <= Battery.CapacityOf(Content, spec.StructureId),
                _ => false
            };
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Puts each item back in the Core's stock, even over its maximum (no sale, not counted as delivered).</summary>
    private void ItemsToCore(IEnumerable<TransportedItem> items)
    {
        foreach (var item in items)
        {
            State.Storage.Return(item.ItemId, item.Count);
        }
    }

    /// <summary>
    /// Instant replacement of the blocks under <paramref name="spec"/> (<see cref="BeltOverBelt.Replace"/>), all or
    /// nothing: pays the new cost less the credit (else <see cref="RefusalCode.InsufficientResources"/> with only that
    /// difference missing, nothing changed), then settles as a finished site does (<see cref="SettleReplacement"/>).
    /// </summary>
    internal Refusal? TryReplaceInstant(BuildSpec spec)
    {
        var oldSpecs = ReplacedSpecsUnder(spec);
        if (oldSpecs.Count == 0)
        {
            return RefusalCode.Occupied;
        }

        var cost = CostOf(spec);
        var credit = Construction.Credit(cost, Construction.CostOfAll(Content, oldSpecs));
        var money = 0;
        var materials = new List<ResourceAmount>();
        for (var i = 0; i < cost.Count; i++)
        {
            var due = cost[i].Amount - credit[i];
            if (cost[i].ItemId is { } itemId)
            {
                if (due > 0)
                {
                    materials.Add(new ResourceAmount(itemId, due));
                }
            }
            else
            {
                money = due;
            }
        }

        // Paid first: a failed charge changes nothing, so an upgrade is never free.
        if (ShortfallOf(money, materials, spec.StructureId) is { } shortfall)
        {
            return shortfall;
        }

        if (!TryCharge(money, materials))
        {
            return new Refusal(RefusalCode.InsufficientResources, spec.StructureId);
        }

        if (!TryTakeForReplacement(spec, out var taken))
        {
            Refund(money, materials, putBack: true);
            return RefusalCode.Occupied;
        }

        if (!PlaceInstant(spec, charge: false))
        {
            // Cannot happen: the cell was just freed. Put the old blocks back and the payment too.
            RestoreReplaced(taken);
            Refund(money, materials, putBack: true);
            return RefusalCode.Occupied;
        }

        SettleReplacement(spec, taken);
        return null;
    }

    /// <summary>Turns the belt on <paramref name="cell"/> in place, keeping its items (the shape cache follows the grid's version).</summary>
    internal bool TryRotateBelt(GridPosition cell, Direction direction) => Belts.TryOrient(cell, direction);

    /// <summary>
    /// Instant auto-junction: takes the belt on <paramref name="tile"/> away and places <paramref name="junction"/>,
    /// paid; the belt is refunded as a removal would. All or nothing: when the junction cannot stand, the belt comes
    /// back and nothing is paid or refunded.
    /// </summary>
    internal bool TryReplaceBeltWithJunction(GridPosition tile, BuildSpec junction)
    {
        if (!TryGetSpecAt(tile, out var belt, out _) || belt.Kind is not null || !RemoveInstant(tile, refund: false))
        {
            return false;
        }

        if (!PlaceInstant(junction, charge: true))
        {
            PlaceInstant(belt with { Origin = tile }, charge: false);
            return false;
        }

        Refund(belt);
        return true;
    }

    public bool TryGetBeltIncomingDirection(GridPosition position, out Direction incoming)
    {
        BeltIncoming().TryGetValue(position, out var entry);
        incoming = entry.Incoming ?? default;
        return entry.Incoming is not null;
    }

    // Shape cache: the client asks per belt item per frame, so the answers are computed once per layout change.
    // JunctionSides: bit (int)Direction set for each connected side of a junction.
    private readonly Dictionary<GridPosition, (Direction? Incoming, BeltShape Shape, int JunctionSides)> beltIncoming = new();
    private readonly Dictionary<GridPosition, (GridPosition Origin, int Size, Direction? Out)> ejectorTiles = new();
    private Func<GridPosition, GridPosition, bool>? buildingFeeds;
    // Tiles of buildings that exchange items with belts (miners, crafters, extractors, generators, storage, the Core): belts
    // blend with them (visual only). Lamps and power nodes have no item I/O.
    private readonly HashSet<GridPosition> blendTiles = new();
    private Func<GridPosition, GridPosition, bool>? buildingBlends;
    private int buildingsVersion;
    private (int Belts, int Buildings, int CoreTier) beltIncomingVersion = (-1, -1, -1);

    private Dictionary<GridPosition, (Direction? Incoming, BeltShape Shape, int JunctionSides)> BeltIncoming()
    {
        // The Core tier too: a finished upgrade (placed through another Factory over the same state) grows the Core.
        var version = (Belts.Version, buildingsVersion, State.CoreTier);
        if (version == beltIncomingVersion)
        {
            return beltIncoming;
        }

        ejectorTiles.Clear();
        foreach (var miner in miners)
        {
            AddEjector(miner.Position, miner.Size, null);
        }

        foreach (var crafter in smelters)
        {
            AddEjector(crafter.Position, Crafter.Size, null);
        }

        foreach (var crafter in assemblers)
        {
            AddEjector(crafter.Position, Crafter.Size, null);
        }

        foreach (var crafter in machines)
        {
            AddEjector(crafter.Position, Crafter.Size, null);
        }

        foreach (var extractor in extractors)
        {
            AddEjector(extractor.Position, Extractor.Size, null); // it puts items on every side
        }

        blendTiles.Clear();
        blendTiles.UnionWith(ejectorTiles.Keys);
        blendTiles.UnionWith(CoreTiles);
        foreach (var storage in storages)
        {
            blendTiles.UnionWith(storage.OccupiedTiles());
        }

        foreach (var generator in generators)
        {
            for (var y = 0; y < Generator.Size; y++)
            {
                for (var x = 0; x < Generator.Size; x++)
                {
                    blendTiles.Add(new GridPosition(generator.Position.X + x, generator.Position.Y + y));
                }
            }
        }

        beltIncoming.Clear();
        buildingFeeds ??= BuildingEjectsInto;
        buildingBlends ??= (source, _) => blendTiles.Contains(source);
        foreach (var (position, cell) in Belts.Cells)
        {
            // One feeder lookup per cell gives both the incoming flow and the shape (visual: buildings blend by
            // capability, as in Mindustry, not by whether they eject into this belt right now).
            var (back, left, right) = Belts.Feeders(position, cell.Direction, buildingBlends);
            Direction? incoming = BeltGrid.IncomingFrom(cell.Direction, back, left, right, out var dir) ? dir : null;
            var shape = cell.Kind == LogisticsKind.Belt
                ? BeltGrid.ShapeFrom(back, left, right, Belts.BuildingFeeders(position, cell.Direction, buildingBlends))
                : BeltShape.Straight;
            var sides = 0;
            if (cell.Kind == LogisticsKind.Junction)
            {
                foreach (var side in JunctionSideOrder)
                {
                    sides |= Belts.IsJunctionSideConnected(position, side, buildingFeeds, State.TakesItemsAt)
                        ? 1 << (int)side
                        : 0;
                }
            }

            if (incoming is not null || shape != BeltShape.Straight || sides != 0)
            {
                beltIncoming[position] = (incoming, shape, sides);
            }
        }

        beltIncomingVersion = version;
        return beltIncoming;
    }

    private static readonly Direction[] JunctionSideOrder =
        [Direction.North, Direction.East, Direction.South, Direction.West];

    private void AddEjector(GridPosition origin, int size, Direction? output)
    {
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                ejectorTiles[new GridPosition(origin.X + x, origin.Y + y)] = (origin, size, output);
            }
        }
    }

    /// <summary>
    /// True when the building on <paramref name="source"/> would eject items into the logistics cell at
    /// <paramref name="target"/> (an adjacent tile), with the same outward rule the buildings use when ticking.
    /// Only miners, crafters and extractors output items (not the Core, generators, power nodes or lamps).
    /// </summary>
    private bool BuildingEjectsInto(GridPosition source, GridPosition target)
    {
        if (!ejectorTiles.TryGetValue(source, out var building) || !Belts.TryGet(target, out var cell))
        {
            return false;
        }

        var next = target.Step(cell.Direction);
        if (building.Out is { } output && !target.Equals(source.Step(output)))
        {
            return false;
        }

        // A junction sends the item on away from the building, a router, a sorter and a gate never back to it: their
        // direction is unused.
        return cell.Kind is LogisticsKind.Junction or LogisticsKind.Router || cell.PassesThrough
            || !BuildingIo.Occupies(building.Origin, building.Size, next);
    }

    // Read-only wrappers: the view must not be cast back to the live lists.
    public IReadOnlyList<BuilderUnit> Builders => buildersView ??= State.Builders.AsReadOnly();
    public IReadOnlyList<ConstructSite> Sites => sitesView ??= State.Sites.AsReadOnly();
    private IReadOnlyList<BuilderUnit>? buildersView;
    private IReadOnlyList<ConstructSite>? sitesView;

    public bool TryGetSiteAt(GridPosition tile, out ConstructSite site)
    {
        foreach (var candidate in State.Sites)
        {
            if (candidate.Occupies(tile))
            {
                site = candidate;
                return true;
            }
        }

        site = null!;
        return false;
    }

    /// <summary>Plans of <paramref name="playerId"/>'s drones, in drone id then queue order.</summary>
    public IReadOnlyList<BuildPlan> PlansOf(int playerId)
    {
        var plans = new List<BuildPlan>();
        foreach (var builder in State.Builders)
        {
            if (builder.OwnerPlayerId == playerId)
            {
                plans.AddRange(builder.Plans);
            }
        }

        return plans;
    }

    public IReadOnlyList<GridPosition> PlanTiles(BuildPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.Breaking)
        {
            return Footprint(plan.Spec);
        }

        return TryGetSpecAt(plan.Spec.Origin, out var target, out _)
            ? Footprint(target)
            : [plan.Spec.Origin];
    }

    /// <summary>
    /// The site standing for build plan <paramref name="plan"/>: the site under construction with the same spec
    /// (taken apart too, once cancelled). A plan sent to the back of the queue while stalled keeps its site on
    /// the map; null for a breaking plan or a plan not started yet.
    /// </summary>
    public ConstructSite? SiteOfPlan(BuildPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Breaking)
        {
            return null;
        }

        foreach (var site in State.Sites)
        {
            if (site.Spec == plan.Spec)
            {
                return site;
            }
        }

        return null;
    }

    /// <summary>First drone of <paramref name="playerId"/> (lowest id), or null.</summary>
    public BuilderUnit? BuilderOf(int playerId)
    {
        foreach (var builder in State.Builders)
        {
            if (builder.OwnerPlayerId == playerId)
            {
                return builder;
            }
        }

        return null;
    }

    /// <summary>Adds a drone for <paramref name="ownerPlayerId"/> at the centre of the Core (new games).</summary>
    public BuilderUnit AddBuilder(int ownerPlayerId)
    {
        var (x, y) = CoreCentre();
        var builder = new BuilderUnit(nextEntityId++, ownerPlayerId, x, y);
        State.Builders.Add(builder);
        return builder;
    }

    /// <summary>Centre of the Core's cells, in tiles (0, 0 without a Core).</summary>
    public (float X, float Y) CoreCentre()
    {
        if (CoreTiles.Count == 0)
        {
            return (0f, 0f);
        }

        var (minX, minY, maxX, maxY) = CoreBounds();
        return ((minX + maxX + 1) / 2f, (minY + maxY + 1) / 2f);
    }

    private (int MinX, int MinY, int MaxX, int MaxY) CoreBounds()
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var t in CoreTiles)
        {
            minX = Math.Min(minX, t.X);
            minY = Math.Min(minY, t.Y);
            maxX = Math.Max(maxX, t.X);
            maxY = Math.Max(maxY, t.Y);
        }

        return (minX, minY, maxX, maxY);
    }

    /// <summary>
    /// Centre of <paramref name="spec"/>'s block, in tiles (a bridge: its entry cell).
    /// </summary>
    public (float X, float Y) SpecCentre(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var half = FootprintSize(spec) / 2f;
        return (spec.Origin.X + half, spec.Origin.Y + half);
    }

    /// <summary>
    /// Centre of the cells <paramref name="site"/> really covers (a bridge: midway between its ends). The
    /// drone works within range of this point, whichever cell its plan was made on.
    /// </summary>
    public static (float X, float Y) SiteCentre(ConstructSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        if (site.Tiles.Count == 0)
        {
            return (site.Spec.Origin.X + 0.5f, site.Spec.Origin.Y + 0.5f);
        }

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var t in site.Tiles)
        {
            minX = Math.Min(minX, t.X);
            minY = Math.Min(minY, t.Y);
            maxX = Math.Max(maxX, t.X);
            maxY = Math.Max(maxY, t.Y);
        }

        return ((minX + maxX + 1) / 2f, (minY + maxY + 1) / 2f);
    }

    /// <summary>
    /// The point the build range is measured to for <paramref name="plan"/>: the centre of the site already
    /// standing for it (a breaking plan: the site on its clicked cell), else the centre of the cells it covers
    /// (<see cref="PlanTiles"/>), which is where its site will stand.
    /// </summary>
    public (float X, float Y) PlanWorkCentre(BuildPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var site = plan.Breaking
            ? (TryGetSiteAt(plan.Spec.Origin, out var standing) ? standing : null)
            : SiteOfPlan(plan);
        if (site is not null)
        {
            return SiteCentre(site);
        }

        if (!plan.Breaking && !BuildSpec.IsBridge(plan.Spec.Kind))
        {
            return SpecCentre(plan.Spec); // a square block: no need to list its cells
        }

        var tiles = PlanTiles(plan);
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var t in tiles)
        {
            minX = Math.Min(minX, t.X);
            minY = Math.Min(minY, t.Y);
            maxX = Math.Max(maxX, t.X);
            maxY = Math.Max(maxY, t.Y);
        }

        return ((minX + maxX + 1) / 2f, (minY + maxY + 1) / 2f);
    }

    /// <summary>
    /// True when <paramref name="plan"/> is within <paramref name="builder"/>'s build range (the unit of the Core's
    /// tier with the research upgrades, <see cref="GameState.EffectiveUnit"/>): the distance from the drone's centre to
    /// <see cref="PlanWorkCentre"/> is at most its <c>BuildRange</c>.
    /// </summary>
    public bool IsPlanInRange(BuilderUnit builder, BuildPlan plan)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var (x, y) = PlanWorkCentre(plan);
        return BuilderSystem.Distance(builder, x, y) <= State.EffectiveUnit.BuildRange;
    }

    /// <summary>
    /// Why <paramref name="playerId"/>'s drone could not start mining <paramref name="tile"/> by hand now
    /// (<see cref="SetMining"/>), or null when it could; <see cref="RefusalCode.InvalidCommand"/> without a drone.
    /// </summary>
    public RefusalCode? MiningRefusal(int playerId, GridPosition tile) =>
        BuilderOf(playerId) is { } builder
            ? HandMiningSystem.Refusal(this, builder, tile)
            : RefusalCode.InvalidCommand;

    /// <summary>
    /// True when <paramref name="builder"/> digs its <see cref="BuilderUnit.MiningTile"/> now (graphics: the mining laser):
    /// the cell is within build range (<see cref="HandMiningSystem"/>'s rule), the drone is not building and its hold has
    /// room. False while mining waits or with no target.
    /// </summary>
    public bool IsMiningNow(BuilderUnit builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var unit = State.EffectiveUnit;
        return builder.MiningTile is { } tile && builder.CurrentSiteId is null && builder.HoldCount < unit.HoldCapacity
            && HandMiningSystem.InRange(builder, tile, unit.BuildRange);
    }

    /// <summary>
    /// True when <paramref name="builder"/> has a <see cref="BuilderUnit.MiningTile"/> but mining waits because the
    /// drone's current site is stuck for materials (<see cref="ConstructSite.Missing"/>, stalled for
    /// <see cref="Construction.StuckTicks"/> in a row, so a site short for a tick between deliveries does not count):
    /// Mindustry's rule keeps mining paused while the drone holds a site, so the client tells the player to cancel the
    /// plan or fly away.
    /// </summary>
    public bool IsMiningHeldByStalledSite(BuilderUnit builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.MiningTile is null || builder.CurrentSiteId is not { } siteId)
        {
            return false;
        }

        foreach (var site in State.Sites)
        {
            if (site.Id == siteId)
            {
                return site is { Deconstructing: false, Missing: not null } && site.StalledTicks >= Construction.StuckTicks;
            }
        }

        return false;
    }

    /// <summary>
    /// True when a pending (non-breaking) plan of any player covers <paramref name="tile"/>. Breaking
    /// plans stand on something that exists, so they never reserve cells.
    /// </summary>
    public bool IsPlannedTile(GridPosition tile)
    {
        foreach (var builder in State.Builders)
        {
            foreach (var plan in builder.Plans)
            {
                if (!plan.Breaking && Footprint(plan.Spec).Contains(tile))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Primary / first miner (compat for HUD).</summary>
    public Miner? Miner => miners.Count > 0 ? miners[0] : null;

    public FactorySaveData Capture()
    {
        // The Core's real edge (a hand-made Core of another size is saved as it is and refused on load).
        var coreSize = (int)Math.Round(Math.Sqrt(CoreTiles.Count));

        return new FactorySaveData
        {
            Version = FactorySaveData.CurrentVersion,
            NextItemId = nextItemId,
            NextEntityId = nextEntityId,
            CurrentTick = CurrentTick,
            FirstBuildTick = State.FirstBuildTick,
            FirstAttackRaised = State.FirstAttackRaised,
            CoreDeliveredItems = CoreDeliveredItems,
            CoreX = State.CoreOrigin.X,
            CoreY = State.CoreOrigin.Y,
            CoreSize = coreSize,
            CoreTier = CoreTier,
            CoreStartX = State.CoreStart.X,
            CoreStartY = State.CoreStart.Y,
            Money = Wallet.Money,
            Materials = SortedByKey(Wallet.MaterialsSnapshot()),
            UnlockedStructures = Research.UnlockedIds.OrderBy(id => id, StringComparer.Ordinal).ToList(),
            SaleIncome = Session.SaleIncome,
            SoldByItem = SortedByKey(Session.SoldByItem),
            StartingMoney = Session.StartingMoney,
            ActiveCampaignLevelId = ActiveCampaignLevelId,
            Market = State.Exchange.Capture(),
            Seed = Terrain?.Seed ?? 0,
            MapWidth = Terrain?.Width ?? 0,
            MapHeight = Terrain?.Height ?? 0,
            Generator = SavedGenerator(Terrain),
            MapSize = Terrain is { Generator: MapGenerator.Name } biomes ? biomes.Width : 0,
            TerrainHash = Terrain?.Hash,
            MapId = CampaignMapId(Terrain),
            // Canonical order (ids, then belt cells by Y, X) so captures compare byte for byte.
            Miners = miners.OrderBy(m => m.Id).Select(m => new MinerSaveDto
            {
                Id = m.Id,
                X = m.Position.X,
                Y = m.Position.Y,
                Direction = m.Direction.ToString(),
                Progress = m.Progress,
                EjectIndex = m.EjectIndex,
                OutputItemId = m.OutputItemId,
                DefinitionId = m.DefinitionId,
                CoveredDepositTiles = m.CoveredDepositTiles
            }).ToList(),
            Smelters = smelters.OrderBy(s => s.Id).Select(CaptureCraft).ToList(),
            Assemblers = assemblers.OrderBy(a => a.Id).Select(CaptureCraft).ToList(),
            // Null when empty: a game without the new machines keeps its snapshot.
            Machines = machines.Count > 0 ? machines.OrderBy(m => m.Id).Select(CaptureCraft).ToList() : null,
            Generators = generators.OrderBy(g => g.Id).Select(g => new GeneratorSaveDto
            {
                Id = g.Id,
                X = g.Position.X,
                Y = g.Position.Y,
                Direction = g.Direction.ToString(),
                // Null for the generator: old snapshots keep their bytes.
                DefinitionId = g.DefinitionId == Generator.BuildingId ? null : g.DefinitionId,
                FuelBuffer = g.FuelBuffer,
                // Only when it holds a fuel other than its first: otherwise FuelBuffer pieces of the first fuel say it all.
                Fuels = g.HoldsOnlyFirstFuel
                    ? null
                    : g.FuelCounts().Select(f => new FuelCountSaveDto { ItemId = f.ItemId, Count = f.Count }).ToList(),
                BurnRemaining = g.BurnRemaining,
                FuelConsumed = g.FuelConsumed
            }).ToList(),
            Extractors = extractors.OrderBy(e => e.Id).Select(e => new ExtractorSaveDto
            {
                Id = e.Id,
                X = e.Position.X,
                Y = e.Position.Y,
                Direction = e.Direction.ToString(),
                FilterItemId = e.FilterItemId,
                Accumulator = e.Accumulator,
                SourceTurn = e.SourceTurn,
                DestinationTurn = e.DestinationTurn,
                LastItemId = e.LastItemId,
                ItemsExtracted = e.ItemsExtracted
            }).ToList(),
            PowerNodes = powerNodes.OrderBy(n => n.Id).Select(n => new PowerNodeSaveDto
            {
                Id = n.Id,
                X = n.Position.X,
                Y = n.Position.Y,
                DefinitionId = n.DefinitionId
            }).ToList(),
            Lamps = lamps.Count == 0
                ? null
                : lamps.OrderBy(l => l.Id).Select(l => new LampSaveDto { Id = l.Id, X = l.Position.X, Y = l.Position.Y }).ToList(),
            Batteries = batteries.Count == 0
                ? null
                : batteries.OrderBy(b => b.Id).Select(b => new BatterySaveDto
                {
                    Id = b.Id,
                    X = b.Position.X,
                    Y = b.Position.Y,
                    // Null for the battery: old snapshots keep their bytes.
                    DefinitionId = b.DefinitionId == Battery.BuildingId ? null : b.DefinitionId,
                    Charge = b.Charge
                }).ToList(),
            SolarPanels = solarPanels.Count == 0
                ? null
                : solarPanels.OrderBy(p => p.Id).Select(p => new SolarPanelSaveDto
                {
                    Id = p.Id,
                    X = p.Position.X,
                    Y = p.Position.Y,
                    DefinitionId = p.DefinitionId
                }).ToList(),
            PowerLinks = State.PowerGrid.Links.Count == 0
                ? null
                : State.PowerGrid.Links.Select(l => new PowerLinkSaveDto { A = l.A, B = l.B }).ToList(),
            Storages = storages.Count == 0
                ? null
                : storages.OrderBy(s => s.Id).Select(s => new StorageSaveDto
                {
                    Id = s.Id,
                    Kind = s.Kind.ToString(),
                    X = s.Origin.X,
                    Y = s.Origin.Y,
                    Items = s.ContentsInOrder() is { Count: > 0 } contents
                        ? SortedByKey(contents.Select(c => new KeyValuePair<string, int>(c.ItemId, c.Count)))
                        : null
                }).ToList(),
            MarketScreen = State.MarketScreen is { } screen
                ? new MarketScreenSaveDto
                {
                    Id = screen.Id,
                    X = screen.Position.X,
                    Y = screen.Position.Y,
                    WatchedItemId = screen.WatchedItemId,
                    LastResult = screen.LastResult is { } last
                        ? new ScreenSaleResultSaveDto
                        {
                            ItemId = last.ItemId,
                            Income = last.Income,
                            Led = last.Led.ToString(),
                            Jackpot = last.Jackpot,
                            Tick = last.Tick
                        }
                        : null
                }
                : null,
            Rules = new GameRulesSaveDto
            {
                RefundPercent = State.Rules.RefundPercent,
                InstantBuild = State.Rules.InstantBuild,
                DayNight = State.Rules.DayNight.ToString()
            },
            Builders = State.Builders.OrderBy(b => b.Id).Select(b => new BuilderSaveDto
            {
                Id = b.Id,
                Owner = b.OwnerPlayerId,
                X = b.X,
                Y = b.Y,
                Rotation = b.Rotation,
                InputX = b.InputX,
                InputY = b.InputY,
                CurrentSiteId = b.CurrentSiteId,
                MiningTile = b.MiningTile is { } mining ? new GridCellSaveDto { X = mining.X, Y = mining.Y } : null,
                MiningProgress = b.MiningProgress,
                HoldItemId = b.HoldCount > 0 ? b.HoldItemId : null,
                HoldCount = b.HoldCount,
                Plans = b.Plans.Select(p => new BuildPlanSaveDto { Spec = CaptureSpec(p.Spec), Breaking = p.Breaking }).ToList()
            }).ToList(),
            Sites = State.Sites.OrderBy(site => site.Id).Select(site => new SiteSaveDto
            {
                Id = site.Id,
                Spec = CaptureSpec(site.Spec),
                Tiles = site.Tiles.Select(t => new GridCellSaveDto { X = t.X, Y = t.Y }).ToList(),
                Progress = site.Progress,
                SpentByItem = CaptureCostLines(site.Cost, site.Spent),
                RefundedByItem = CaptureCostLines(site.Cost, site.Refunded),
                StalledTicks = site.StalledTicks,
                Deconstructing = site.Deconstructing,
                RefundBasisPoints = site.RefundBasisPoints,
                Owner = site.OwnerPlayerId,
                Replaced = site.Replaced?.Select(CaptureReplaced).ToList()
            }).ToList(),
            // BeltGrid.Cells already enumerates in canonical (Y, X) order.
            Belts = Belts.Cells.Values.Select(c => new BeltSaveDto
            {
                X = c.Position.X,
                Y = c.Position.Y,
                Direction = c.Direction.ToString(),
                DefinitionId = c.Definition.Id,
                RouterTurn = c.Kind == LogisticsKind.Router ? c.RouterTurn : null,
                RouterWaitTicks = c.Kind == LogisticsKind.Router && c.Items.Count > 0 ? c.RouterWaitTicks : null,
                RouterFrom = c.Kind == LogisticsKind.Router ? c.RouterFrom?.ToString() : null,
                BridgePartnerX = c.BridgePartner?.X,
                BridgePartnerY = c.BridgePartner?.Y,
                FilterItemId = c.Kind == LogisticsKind.Sorter ? c.FilterItemId : null,
                SorterTurns = c.PassesThrough && c.SorterTurns != 0 ? c.SorterTurns : null,
                StackWaitTicks = c.Kind == LogisticsKind.Stack && c.StackWaitTicks != 0 ? c.StackWaitTicks : null,
                PowerId = BridgePowerAt(c.Position)?.Id,
                PowerSatisfactionBp = BridgePowerAt(c.Position) is { SatisfactionBp: > 0 } power ? power.SatisfactionBp : null,
                Items = c.Items.Select(CaptureItem).ToList()
            }).ToList()
        };
    }

    private static ReplacedSaveDto CaptureReplaced(ReplacedBlock old)
    {
        var state = old.State as ReplacedLogisticsState;
        return new ReplacedSaveDto
        {
            Spec = CaptureSpec(old.Spec),
            Items = old.Items.Select(CaptureItem).ToList(),
            // Only what differs from a block at rest: an old belt's replacement keeps its bytes.
            SorterTurns = state is { SorterTurns: not 0 } ? state.SorterTurns : null,
            RouterTurn = state is { RouterTurn: not 0 } ? state.RouterTurn : null,
            RouterWaitTicks = state is { RouterWaitTicks: not 0 } ? state.RouterWaitTicks : null,
            RouterFrom = state?.RouterFrom?.ToString(),
            StackWaitTicks = state is { StackWaitTicks: not 0 } ? state.StackWaitTicks : null,
            Crafter = old.State is ReplacedCrafterState crafter
                ? new ReplacedCrafterSaveDto
                {
                    Progress = crafter.Progress,
                    IsCrafting = crafter.IsCrafting,
                    InputBuffer = SortedByKey(crafter.Inputs.Select(i => new KeyValuePair<string, int>(i.ItemId, i.Amount))),
                    OutputQueue = crafter.Outputs.ToList(),
                    EjectIndex = crafter.EjectIndex,
                    ItemsCrafted = crafter.ItemsCrafted,
                    FuelBuffer = crafter.FuelBuffer,
                    BurnRemaining = crafter.BurnRemaining
                }
                : null,
            Generator = old.State is ReplacedGeneratorState generator
                ? new ReplacedGeneratorSaveDto
                {
                    Fuels = generator.Fuels.Select(f => new FuelCountSaveDto { ItemId = f.ItemId, Count = f.Amount }).ToList(),
                    BurnRemaining = generator.BurnRemaining,
                    FuelConsumed = generator.FuelConsumed
                }
                : null,
            Charge = old.State is ReplacedBatteryState battery ? battery.Charge : null
        };
    }

    private static ReplacedBlock RestoreReplaced(ReplacedSaveDto dto)
    {
        var spec = RestoreSpec(dto.Spec);
        var items = dto.Items.Select(RestoreItem).ToList();
        // A building's state (one kind per family), else a logistics cell's; IsReplaceable checks it against the spec.
        if (dto.Crafter is { } crafter)
        {
            return new ReplacedBlock(spec, items, new ReplacedCrafterState(
                crafter.Progress,
                crafter.IsCrafting,
                (crafter.InputBuffer ?? [])
                    .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                    .Select(kv => new ResourceAmount(kv.Key, kv.Value))
                    .ToList(),
                crafter.OutputQueue ?? [],
                crafter.EjectIndex,
                crafter.ItemsCrafted,
                crafter.FuelBuffer,
                crafter.BurnRemaining));
        }

        if (dto.Generator is { } generator)
        {
            return new ReplacedBlock(spec, items, new ReplacedGeneratorState(
                (generator.Fuels ?? []).Select(f => new ResourceAmount(f.ItemId, f.Count)).ToList(),
                generator.BurnRemaining,
                generator.FuelConsumed));
        }

        if (dto.Charge is { } charge)
        {
            return new ReplacedBlock(spec, items, new ReplacedBatteryState(charge));
        }

        var state = new ReplacedLogisticsState(
            dto.SorterTurns ?? 0,
            dto.RouterTurn ?? 0,
            dto.RouterWaitTicks ?? 0,
            ParseRouterFrom(dto.RouterFrom),
            dto.StackWaitTicks ?? 0);
        return new ReplacedBlock(spec, items, state == new ReplacedLogisticsState() ? null : state);
    }

    private static ItemSaveDto CaptureItem(TransportedItem it) => new()
    {
        Id = it.Id,
        ItemId = it.ItemId,
        Count = it.Count != 1 ? it.Count : null,
        Progress = it.Progress,
        Travel = it.Travel?.ToString(),
        JunctionTicks = it.JunctionTicks
    };

    private static TransportedItem RestoreItem(ItemSaveDto it) => new(
        it.Id,
        it.ItemId,
        it.Progress,
        string.IsNullOrWhiteSpace(it.Travel) ? null : ParseDirection(it.Travel))
    {
        JunctionTicks = it.JunctionTicks,
        Count = it.Count ?? 1
    };

    private static BuildSpecSaveDto CaptureSpec(BuildSpec spec) => new()
    {
        StructureId = spec.StructureId,
        Kind = spec.Kind?.ToString(),
        X = spec.Origin.X,
        Y = spec.Origin.Y,
        Direction = spec.Direction.ToString(),
        RecipeId = spec.RecipeId,
        FilterItemId = spec.FilterItemId
    };

    /// <summary>One line per cost item, money (no item id) first, then materials in ordinal id order.</summary>
    private static List<CostLineSaveDto> CaptureCostLines(IReadOnlyList<CostEntry> cost, IReadOnlyList<int> values) =>
        cost.Select((entry, i) => new CostLineSaveDto { ItemId = entry.ItemId, Amount = values[i] })
            .OrderBy(line => line.ItemId is not null)
            .ThenBy(line => line.ItemId, StringComparer.Ordinal)
            .ToList();

    /// <summary>Saved per-item lines of a site (none when absent).</summary>
    private static List<(string? ItemId, int Amount)> SavedCostLines(List<CostLineSaveDto>? byItem) =>
        (byItem ?? []).Select(line => (line.ItemId, line.Amount)).ToList();

    /// <summary>Amount of the saved line for <paramref name="itemId"/> (0 when the save has none).</summary>
    private static int SavedAmount(List<(string? ItemId, int Amount)> lines, string? itemId)
    {
        foreach (var line in lines)
        {
            if (string.Equals(line.ItemId, itemId, StringComparison.Ordinal))
            {
                return line.Amount;
            }
        }

        return 0;
    }

    private static BuildSpec RestoreSpec(BuildSpecSaveDto dto) => new(
        dto.StructureId,
        Enum.TryParse<BuildingKind>(dto.Kind, ignoreCase: true, out var kind) ? kind : null,
        new GridPosition(dto.X, dto.Y),
        ParseDirection(dto.Direction),
        dto.RecipeId,
        dto.FilterItemId);

    private static Dictionary<string, int> SortedByKey(IEnumerable<KeyValuePair<string, int>> source)
    {
        // Fresh dictionary filled in ordinal key order: enumerates (and serializes) in that order.
        var sorted = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var kv in source.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            sorted[kv.Key] = kv.Value;
        }

        return sorted;
    }

    private static CraftSaveDto CaptureCraft(Crafter craft) => new()
    {
        Id = craft.Id,
        X = craft.Position.X,
        Y = craft.Position.Y,
        Direction = craft.Direction.ToString(),
        RecipeId = craft.Recipe.Id,
        DefinitionId = craft.DefinitionId,
        Progress = craft.Progress,
        IsCrafting = craft.IsCrafting,
        InputBuffer = SortedByKey(craft.InputBuffer),
        OutputQueue = craft.OutputQueue.ToList(),
        EjectIndex = craft.EjectIndex,
        ItemsCrafted = craft.ItemsCrafted,
        FuelBuffer = craft.FuelBuffer,
        BurnRemaining = craft.BurnRemaining
    };

    /// <summary>
    /// Rebuilds a factory from a save; the terrain is regenerated with the saved generator, or read from the
    /// campaign map file in <paramref name="mapsDirectory"/>.
    /// </summary>
    /// <exception cref="SaveMapException">The terrain cannot be rebuilt (code, argument and Italian detail).</exception>
    public static Factory Restore(FactoryContent content, FactorySaveData data, string? mapsDirectory = null)
    {
        var belts = new BeltGrid();
        // Every saved cell by its position, so a bridge end can check that its partner is the same bridge (lookups only).
        var savedAt = new Dictionary<GridPosition, BeltSaveDto>();
        foreach (var cell in data.Belts)
        {
            savedAt[new GridPosition(cell.X, cell.Y)] = cell;
        }

        foreach (var cell in data.Belts)
        {
            var def = content.FindConveyor(cell.DefinitionId)
                ?? content.RequireConveyor("conveyor-basic");
            var dir = ParseDirection(cell.Direction);
            var items = cell.Items.Select(RestoreItem).ToList();
            // A pack (more than one piece) only on a stack conveyor, never over its size; the wait only below its end.
            var packSize = def.Kind == LogisticsKind.Stack ? BeltGrid.StackPackSize : 1;
            if (items.Any(i => i.Count < 1 || i.Count > packSize))
            {
                throw new InvalidDataException($"Pacco non valido sul nastro {cell.X},{cell.Y}.");
            }

            if (cell.StackWaitTicks is { } wait
                && (def.Kind != LogisticsKind.Stack || wait < 0 || wait >= BeltGrid.StackWaitTicks))
            {
                throw new InvalidDataException($"Attesa del pacco non valida sul nastro {cell.X},{cell.Y}: {wait}.");
            }

            GridPosition? partner = null;
            if (cell.BridgePartnerX is { } bx && cell.BridgePartnerY is { } by)
            {
                partner = new GridPosition(bx, by);
            }

            // A bridge the current rules would not allow (older saves reached 5 cells; a long entry with a plain exit) is
            // not placed, both ends.
            if (def.Kind == LogisticsKind.Bridge
                && (partner is not { } end
                    || !BeltGrid.IsBridgeSpan(new GridPosition(cell.X, cell.Y), end, def.MaxSpan)
                    || !savedAt.TryGetValue(end, out var endCell)
                    || content.FindConveyor(endCell.DefinitionId) != def))
            {
                continue;
            }

            if (cell.PowerId is not null || cell.PowerSatisfactionBp is not null)
            {
                var entry = partner is { } exit
                    && BeltGrid.IsBridgeEntry(new GridPosition(cell.X, cell.Y), dir, exit, def.MaxSpan);
                if (!def.IsPoweredBridge || !entry || cell.PowerSatisfactionBp is < 1 or > PowerSystem.FullBp)
                {
                    throw new InvalidDataException($"Corrente del ponte non valida sul nastro {cell.X},{cell.Y}.");
                }
            }

            belts.TryRestore(
                new GridPosition(cell.X, cell.Y),
                dir,
                def,
                items,
                partner,
                cell.FilterItemId);
            if (def.Kind == LogisticsKind.Router)
            {
                belts.Cells[new GridPosition(cell.X, cell.Y)].RestoreRouter(
                    cell.RouterTurn ?? 0,
                    cell.RouterWaitTicks ?? 0,
                    ParseRouterFrom(cell.RouterFrom));
            }

            if (def.Kind is LogisticsKind.Sorter or LogisticsKind.Gate)
            {
                if (cell.SorterTurns is < 0 or > 0b1111)
                {
                    throw new InvalidDataException($"Turni del selezionatore non validi: {cell.SorterTurns}.");
                }

                belts.Cells[new GridPosition(cell.X, cell.Y)].RestoreSorter(cell.SorterTurns ?? 0);
            }

            if (def.Kind == LogisticsKind.Stack)
            {
                belts.Cells[new GridPosition(cell.X, cell.Y)].RestoreStackWait(cell.StackWaitTicks ?? 0);
            }
        }

        if (data.CoreTier < 0 || data.CoreTier >= content.CoreTiers.Count)
        {
            throw new InvalidDataException($"Livello del CORE {data.CoreTier} inesistente.");
        }

        if (data.CoreSize != content.CoreTiers[data.CoreTier].Size)
        {
            throw new InvalidDataException(
                $"CORE di lato {data.CoreSize} al livello {data.CoreTier} (lato {content.CoreTiers[data.CoreTier].Size}).");
        }

        if (data.Market is null)
        {
            throw new InvalidDataException("Salvataggio senza mercato.");
        }

        var core = CoreStockSink.MakeCoreTiles(new GridPosition(data.CoreX, data.CoreY), data.CoreSize);
        var wallet = new EconomyWallet(data.Money, data.Materials);
        var research = ResearchState.FromSaved(data.UnlockedStructures, content);
        var session = new EconomySession(data.StartingMoney);
        session.Restore(data.StartingMoney, data.SaleIncome, data.SoldByItem);
        var factory = new Factory(content, belts, core, wallet, research, session)
        {
            nextItemId = Math.Max(1, data.NextItemId),
            CurrentTick = Math.Max(0, data.CurrentTick),
            CoreDeliveredItems = Math.Max(0, data.CoreDeliveredItems),
            ActiveCampaignLevelId = data.ActiveCampaignLevelId
        };
        // The cells are the saved ones (CoreSize, checked against the tier above); the tier and start are restored here.
        factory.State.CoreTier = data.CoreTier;
        factory.State.CoreStart = new GridPosition(data.CoreStartX, data.CoreStartY);
        factory.State.Rules = new GameRules(
            Math.Clamp(data.Rules.RefundPercent, 0, 100),
            data.Rules.InstantBuild,
            RestoreDayNight(data.Rules.DayNight));
        if (data.FirstBuildTick is < 0 || data.FirstBuildTick > factory.CurrentTick)
        {
            throw new InvalidDataException($"Primo blocco al tick {data.FirstBuildTick}, dopo il tick {factory.CurrentTick}.");
        }

        factory.State.FirstBuildTick = data.FirstBuildTick;
        factory.State.FirstAttackRaised = data.FirstAttackRaised;
        // Before the sites: restoring a site checks the terrain under it. The terrain was generated around the
        // starting shard, whatever the Core has grown into since.
        factory.Terrain = RestoreTerrain(content, data, StartingShard(content, data), mapsDirectory);
        CheckRegeneratedTerrain(data, factory.Terrain);

        // After the terrain: its setter reseeds the market.
        factory.State.Exchange.Restore(data.Market, content.MarketRules, factory.CurrentTick);

        // Defensive: a building without a stable id (0) gets a fresh one in list order.
        var maxSavedId = data.Miners.Select(d => d.Id)
            .Concat(data.Smelters.Select(d => d.Id))
            .Concat(data.Assemblers.Select(d => d.Id))
            .Concat((data.Machines ?? []).Select(d => d.Id))
            .Concat(data.Generators.Select(d => d.Id))
            .Concat(data.Extractors.Select(d => d.Id))
            .Concat(data.PowerNodes.Select(d => d.Id))
            .Concat((data.Lamps ?? []).Select(d => d.Id))
            .Concat(data.Belts.Select(d => d.PowerId ?? 0))
            .Concat((data.Batteries ?? []).Select(d => d.Id))
            .Concat((data.SolarPanels ?? []).Select(d => d.Id))
            .Concat((data.Storages ?? []).Select(d => d.Id))
            .Concat(data.Builders.Select(d => d.Id))
            .Concat(data.Sites.Select(d => d.Id))
            .Concat(data.MarketScreen is { } screen ? [screen.Id] : [])
            .DefaultIfEmpty(0)
            .Max();
        factory.nextEntityId = Math.Max(Math.Max(1, data.NextEntityId), maxSavedId + 1);
        long RestoredId(long savedId) => savedId > 0 ? savedId : factory.nextEntityId++;

        foreach (var m in data.Miners)
        {
            // The cells it digs were fixed when placed: a partly covered miner keeps its efficiency.
            var area = Miner.SizeFor(m.DefinitionId) * Miner.SizeFor(m.DefinitionId);
            var miner = new Miner(
                new GridPosition(m.X, m.Y),
                ParseDirection(m.Direction),
                coveredDepositTiles: m.CoveredDepositTiles is { } covered ? Math.Clamp(covered, 0, area) : null,
                outputItemId: m.OutputItemId,
                definitionId: m.DefinitionId,
                id: RestoredId(m.Id));
            miner.RestoreProgress(m.Progress, m.EjectIndex);
            factory.miners.Add(miner);
        }

        foreach (var s in data.Smelters)
        {
            factory.smelters.Add(RestoreCraft(content, s, Crafter.SmelterBuildingId, RestoredId(s.Id)));
        }

        foreach (var a in data.Assemblers)
        {
            factory.assemblers.Add(RestoreCraft(content, a, Crafter.AssemblerBuildingId, RestoredId(a.Id)));
        }

        foreach (var m in data.Machines ?? [])
        {
            if (m is null || !IsMachineId(content, m.DefinitionId))
            {
                throw new InvalidDataException($"Macchina sconosciuta nel salvataggio: \"{m?.DefinitionId}\".");
            }

            factory.machines.Add(RestoreCraft(content, m, m.DefinitionId, RestoredId(m.Id)));
        }

        foreach (var g in data.Generators)
        {
            var definitionId = g.DefinitionId ?? Generator.BuildingId;
            if (!Generator.IsGeneratorId(definitionId))
            {
                throw new InvalidDataException($"Generatore di tipo sconosciuto: '{definitionId}'.");
            }

            var gen = new Generator(
                new GridPosition(g.X, g.Y), ParseDirection(g.Direction), RestoredId(g.Id), definitionId,
                Generator.FuelsOf(content, definitionId));
            if (g.Fuels is { } fuels)
            {
                gen.RestoreFuels(fuels.Select(f => (f.ItemId, f.Count)), g.BurnRemaining, g.FuelConsumed);
            }
            else
            {
                gen.RestoreFuel(g.FuelBuffer, g.BurnRemaining, g.FuelConsumed);
            }

            factory.generators.Add(gen);
        }

        foreach (var e in data.Extractors)
        {
            // The saved direction is ignored: the extractor has none.
            var ex = new Extractor(new GridPosition(e.X, e.Y), e.FilterItemId, RestoredId(e.Id));
            ex.RestoreState(e.Accumulator, e.SourceTurn, e.DestinationTurn, e.LastItemId, e.ItemsExtracted);
            factory.extractors.Add(ex);
        }

        foreach (var n in data.PowerNodes)
        {
            factory.powerNodes.Add(new PowerNode(new GridPosition(n.X, n.Y), n.DefinitionId, RestoredId(n.Id)));
        }

        foreach (var l in data.Lamps ?? [])
        {
            factory.lamps.Add(new Lamp(new GridPosition(l.X, l.Y), RestoredId(l.Id)));
        }

        // The power entity of every powered bridge restored above, on its entry (a dropped bridge has none).
        foreach (var (position, cell) in factory.Belts.Cells)
        {
            if (cell.Definition.IsPoweredBridge
                && cell.BridgePartner is { } partner
                && BeltGrid.IsBridgeEntry(position, cell.Direction, partner, cell.Definition.MaxSpan))
            {
                var saved = savedAt.GetValueOrDefault(position);
                factory.State.BridgePowers.Add(new BridgePower(position, RestoredId(saved?.PowerId ?? 0))
                {
                    SatisfactionBp = saved?.PowerSatisfactionBp ?? 0
                });
            }
        }

        foreach (var b in data.Batteries ?? [])
        {
            var definitionId = b.DefinitionId ?? Battery.BuildingId;
            if (!Battery.IsBatteryId(definitionId))
            {
                throw new InvalidDataException($"Batteria di tipo sconosciuto: '{definitionId}'.");
            }

            factory.batteries.Add(new Battery(new GridPosition(b.X, b.Y), RestoredId(b.Id), definitionId)
            {
                Charge = Math.Clamp(b.Charge, 0, Battery.CapacityOf(content, definitionId))
            });
        }

        foreach (var p in data.SolarPanels ?? [])
        {
            if (!SolarPanel.IsSolarId(p.DefinitionId))
            {
                throw new InvalidDataException($"Pannello solare di tipo sconosciuto: '{p.DefinitionId}'.");
            }

            factory.solarPanels.Add(new SolarPanel(new GridPosition(p.X, p.Y), p.DefinitionId, RestoredId(p.Id)));
        }

        foreach (var s in data.Storages ?? [])
        {
            if (!Enum.TryParse<BuildingKind>(s.Kind, out var kind) || !BuildSpec.IsStorage(kind))
            {
                throw new InvalidDataException($"Magazzino di tipo sconosciuto: '{s.Kind}'.");
            }

            var storage = factory.NewStorage(kind, new GridPosition(s.X, s.Y), RestoredId(s.Id));
            foreach (var (itemId, count) in (s.Items ?? []).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                storage.Return(itemId, count);
            }

            factory.storages.Add(storage);
        }

        if (data.MarketScreen is { } savedScreen)
        {
            factory.State.MarketScreen = new MarketScreen(new GridPosition(savedScreen.X, savedScreen.Y), RestoredId(savedScreen.Id))
            {
                WatchedItemId = savedScreen.WatchedItemId is { } watched
                    ? KnownMarketItem(factory.State, watched, "Oggetto seguito dallo schermo")
                    : null,
                LastResult = savedScreen.LastResult is { } last
                    ? new ScreenSaleResult(
                        KnownMarketItem(factory.State, last.ItemId, "Esito dello schermo"),
                        last.Income,
                        ParseScreenLed(last.Led),
                        last.Jackpot,
                        last.Tick)
                    : null
            };
        }

        foreach (var b in data.Builders.OrderBy(b => b.Id))
        {
            var builder = new BuilderUnit(b.Id, b.Owner, b.X, b.Y)
            {
                Rotation = b.Rotation,
                InputX = Math.Clamp(b.InputX, -1, 1),
                InputY = Math.Clamp(b.InputY, -1, 1),
                CurrentSiteId = b.CurrentSiteId,
                MiningTile = b.MiningTile is { } mining ? new GridPosition(mining.X, mining.Y) : null,
                MiningProgress = Math.Clamp(b.MiningProgress, 0, UnitDefinition.MineProgressPerPiece - 1)
            };
            // The research and the tier are restored above: the hold of a save with the hold upgrade is not cut.
            var hold = factory.State.EffectiveUnit.HoldCapacity;
            if (b.HoldCount > 0 && content.IsKnownItem(b.HoldItemId) && hold > 0)
            {
                // Never more than the hold of the Core's tier: a hand-edited save cannot create items out of nothing.
                builder.HoldItemId = b.HoldItemId;
                builder.HoldCount = Math.Min(b.HoldCount, hold);
            }

            builder.PlanQueue.AddRange(b.Plans.Select(p => new BuildPlan(RestoreSpec(p.Spec), p.Breaking)));
            factory.State.Builders.Add(builder);
        }

        foreach (var d in data.Sites.OrderBy(d => d.Id))
        {
            factory.RestoreSite(d);
        }

        // A drone whose current site is gone starts its first plan again.
        foreach (var builder in factory.State.Builders)
        {
            if (builder.CurrentSiteId is { } siteId && !factory.State.Sites.Any(site => site.Id == siteId))
            {
                builder.CurrentSiteId = null;
            }
        }

        SortById(factory.miners, m => m.Id);
        SortById(factory.smelters, s => s.Id);
        SortById(factory.assemblers, a => a.Id);
        SortById(factory.machines, m => m.Id);
        SortById(factory.generators, g => g.Id);
        SortById(factory.extractors, e => e.Id);
        SortById(factory.powerNodes, n => n.Id);
        SortById(factory.lamps, l => l.Id);
        SortById(factory.batteries, b => b.Id);
        SortById(factory.solarPanels, p => p.Id);
        SortById(factory.State.BridgePowers, b => b.Id);
        SortById(factory.storages, s => s.Id);
        // The recipes gated by research follow the restored research.
        factory.RefreshAvailableRecipes();
        // Which storage blocks touch the Core (the saved Core cells and tier are set above).
        factory.State.Storage.RecomputeLinks();
        factory.RefreshMarketScreen();
        // The saved lasers, then the networks from them and from contact.
        factory.RestorePowerLinks(data.PowerLinks);
        factory.State.PowerGrid.Rebuild(factory.State);
        PowerSystem.RefreshSolarRates(factory.State); // panels show the light of the loaded tick before the first step
        factory.buildingsVersion++; // buildings were added straight to the lists: drop any cached corners
        return factory;
    }

    /// <summary>
    /// Puts back the saved lasers. Each must join two different power blocks of the save, at least one a node, and
    /// appear once: otherwise the save is unreadable (no laser may point at an id that does not exist after a load).
    /// </summary>
    private void RestorePowerLinks(List<PowerLinkSaveDto>? saved)
    {
        var grid = State.PowerGrid;
        grid.ClearLinks();
        if (saved is null || saved.Count == 0)
        {
            return;
        }

        var kindOf = new Dictionary<long, PowerBlockKind>();
        foreach (var block in PowerGrid.Blocks(State))
        {
            kindOf[block.Id] = block.Kind;
        }

        foreach (var link in saved)
        {
            if (link is null || !kindOf.TryGetValue(link.A, out var a) || !kindOf.TryGetValue(link.B, out var b))
            {
                throw new InvalidDataException($"Laser verso un blocco di corrente che non c'è: {link?.A}–{link?.B}.");
            }

            if (link.A == link.B)
            {
                throw new InvalidDataException($"Laser da un blocco a sé stesso: {link.A}.");
            }

            if (a != PowerBlockKind.Node && b != PowerBlockKind.Node)
            {
                throw new InvalidDataException($"Laser senza nodo: {link.A}–{link.B}.");
            }

            if (!grid.AddLink(link.A, link.B))
            {
                throw new InvalidDataException($"Laser ripetuto: {link.A}–{link.B}.");
            }
        }
    }

    /// <summary>Generator name stored in a save for <paramref name="terrain"/> (see <see cref="FactorySaveData.Generator"/>).</summary>
    internal static string SavedGenerator(TerrainMap? terrain) =>
        terrain is null ? ClassicTerrainGenerator.Name
        : CampaignMapId(terrain) is not null ? FactorySaveData.CampaignGenerator
        : terrain.Generator;

    internal static string? CampaignMapId(TerrainMap? terrain) =>
        terrain is not null && terrain.Generator.StartsWith(CampaignMapFile.GeneratorPrefix, StringComparison.Ordinal)
            ? terrain.Generator[CampaignMapFile.GeneratorPrefix.Length..]
            : null;

    /// <summary>
    /// Terrain of a save (null when it has none): the classic or biome generator from seed and size, or the
    /// campaign map file, which must still have the saved size.
    /// </summary>
    private static TerrainMap? RestoreTerrain(
        FactoryContent content,
        FactorySaveData data,
        (GridPosition Origin, int Size) shard,
        string? mapsDirectory)
    {
        var (core, coreSize) = shard;
        var coreTiles = CoreStockSink.MakeCoreTiles(core, coreSize);
        switch (data.Generator)
        {
            case ClassicTerrainGenerator.Name:
            {
                if (data.MapWidth < 12 || data.MapHeight < 8)
                {
                    return null;
                }

                var w = Math.Min(data.MapWidth, MaxMapEdge);
                var h = Math.Min(data.MapHeight, MaxMapEdge);
                return TerrainMap.Generate(w, h, data.Seed, coreTiles, ResolveStarterDeposit(core, coreSize, w, h));
            }

            case MapGenerator.Name:
            case MapGenerator.UnversionedName:
            {
                var edge = data.MapSize;
                if (edge < 8 || edge > MaxMapEdge || data.MapWidth != edge || data.MapHeight != edge)
                {
                    throw new SaveMapException(SaveLoadError.MapInvalidSize, $"{data.MapWidth}×{data.MapHeight}",
                        $"Mappa del salvataggio non valida: misura {data.MapSize} per {data.MapWidth}×{data.MapHeight}.");
                }

                return MapGenerator.Generate(
                    MapGenSettings.Normal((MapSize)edge, data.Seed),
                    coreTiles,
                    ResolveStarterDeposit(core, coreSize, edge, edge));
            }

            case FactorySaveData.CampaignGenerator:
                return LoadCampaignTerrain(content, data, mapsDirectory);

            default:
                throw new SaveMapException(SaveLoadError.UnknownGenerator, data.Generator,
                    $"Generatore di mappa sconosciuto nel salvataggio: '{data.Generator}'.");
        }
    }

    /// <summary>
    /// The Core the game started with (origin and edge), from which the terrain generators made the map: the saved
    /// start (<see cref="FactorySaveData.CoreStartX"/>, <see cref="FactorySaveData.CoreStartY"/>) with the shard's edge.
    /// </summary>
    internal static (GridPosition Origin, int Size) StartingShard(FactoryContent content, FactorySaveData data) =>
        (new GridPosition(data.CoreStartX, data.CoreStartY), content.CoreTiers[0].Size);

    /// <summary>
    /// A terrain regenerated from a generator (classic or biomes) must be the saved one: a generator changed
    /// after the save would otherwise put the factory on other walls, water and deposits. Campaign maps are
    /// files and keep their own rule (same size; an edited map loads). Saves without a hash are not checked.
    /// </summary>
    private static void CheckRegeneratedTerrain(FactorySaveData data, TerrainMap? terrain)
    {
        if (data.TerrainHash is not { } saved || terrain is null
            || data.Generator == FactorySaveData.CampaignGenerator || terrain.Hash == saved)
        {
            return;
        }

        throw new SaveMapException(SaveLoadError.TerrainChanged, data.Generator,
            $"Il terreno rigenerato non corrisponde al salvataggio (generatore '{data.Generator}', seme {data.Seed}): "
            + "la partita è di una versione con un generatore di mappe diverso.");
    }

    /// <summary>The campaign map file of a save; it must still have the saved size.</summary>
    private static TerrainMap LoadCampaignTerrain(FactoryContent content, FactorySaveData data, string? mapsDirectory)
    {
        if (string.IsNullOrWhiteSpace(data.MapId))
        {
            throw new SaveMapException(SaveLoadError.CampaignMapUnnamed, null, "Salvataggio della campagna senza il nome della mappa.");
        }

        // A plain file name inside the maps folder, never a path (hand-edited saves): the map files' own rule.
        try
        {
            CampaignMapFile.CheckId(data.MapId);
        }
        catch (ArgumentException ex)
        {
            throw new SaveMapException(SaveLoadError.CampaignMapBadName, data.MapId,
                $"Nome della mappa della campagna non valido: '{data.MapId}'.", ex);
        }

        if (mapsDirectory is null)
        {
            throw new SaveMapException(SaveLoadError.MapsFolderMissing, data.MapId,
                $"Mappa della campagna '{data.MapId}' non disponibile: cartella delle mappe non trovata.");
        }

        TerrainMap map;
        try
        {
            map = CampaignMapFile.Load(mapsDirectory, data.MapId, content, out _);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new SaveMapException(SaveLoadError.CampaignMapMissing, data.MapId,
                $"Mappa della campagna '{data.MapId}' mancante o non valida. {ex.Message}", ex);
        }

        if (map.Width != data.MapWidth || map.Height != data.MapHeight)
        {
            throw new SaveMapException(SaveLoadError.CampaignMapChanged, data.MapId,
                $"La mappa della campagna '{data.MapId}' è cambiata: {map.Width}×{map.Height} invece di "
                + $"{data.MapWidth}×{data.MapHeight}.");
        }

        return map;
    }

    /// <summary>
    /// Restores one saved site, validating what a hand-edited or content-drifted save could carry: progress
    /// within [0, 1], refund share within [0, 10000] basis points, spent/refunded within [0, cost] and mapped
    /// by item id, cells recomputed when none were saved. A site whose spec is no longer buildable, or whose
    /// cells are outside the map, on a wall or on deep water, or a miner site on ore its tier cannot dig, is dropped
    /// with its plan, and what it took from
    /// the Core goes back (its refund share, less what was refunded).
    /// </summary>
    private void RestoreSite(SiteSaveDto d)
    {
        var spec = RestoreSpec(d.Spec);
        var refundBasisPoints = Math.Clamp(d.RefundBasisPoints, 0, Construction.FullRefundBasisPoints);
        var savedCost = CostOf(spec);
        var spent = SavedCostLines(d.SpentByItem);
        var refunded = SavedCostLines(d.RefundedByItem);
        // Cost is recomputed; cells are restored as saved (a bridge keeps its chosen exit).
        var tiles = !IsValidSpec(spec) ? null
            : d.Tiles.Count > 0 ? d.Tiles.Select(t => new GridPosition(t.X, t.Y)).ToList()
            : Footprint(spec);
        // A T1 site on titanium only (saved before the ore-hardness rule) could never finish: dropped the same way.
        var tooWeak = tiles is not null
            && !d.Deconstructing
            && BuildSpec.IsMiner(spec.Kind)
            && MinerTooWeak(spec.Origin, spec.StructureId);
        // A replacement site must be able to put its blocks back (content may have dropped or changed one).
        var replaced = d.Replaced is { Count: > 0 } saved ? saved.Select(RestoreReplaced).ToList() : null;
        if (replaced is not null && replaced.SelectMany(b => b.Items).Any(i => i.Count < 1 || i.Count > BeltGrid.StackPackSize))
        {
            throw new InvalidDataException("Pacco non valido in un blocco sostituito.");
        }

        var badReplaced = replaced is not null && !IsReplaceable(spec, replaced);
        if (tiles is null || tiles.Any(TerrainBlocks) || tooWeak || badReplaced)
        {
            // The blocks a dropped replacement site held are gone: their items go to the Core.
            if (replaced is not null)
            {
                ContentsToCore(replaced);
            }

            foreach (var (itemId, amount) in spent)
            {
                var back = Construction.RefundShare(amount, refundBasisPoints)
                    - Math.Max(0, SavedAmount(refunded, itemId));
                Credit(itemId, back);
            }

            DropPlansOfSite(d.Id, spec);
            return;
        }

        // Spent lines the recomputed cost no longer has (plates of a site saved before raw-ore costs) are not
        // lost: what was spent and not yet refunded goes back to the Core.
        foreach (var (itemId, amount) in spent)
        {
            if (!savedCost.Any(c => string.Equals(c.ItemId, itemId, StringComparison.Ordinal)))
            {
                Credit(itemId, Math.Max(0, amount) - Math.Max(0, SavedAmount(refunded, itemId)));
            }
        }

        var site = new ConstructSite(d.Id, spec, tiles, savedCost, d.Owner)
        {
            Progress = float.IsNaN(d.Progress) ? 0f : Math.Clamp(d.Progress, 0f, 1f),
            Deconstructing = d.Deconstructing,
            RefundBasisPoints = refundBasisPoints,
            StalledTicks = Math.Clamp(d.StalledTicks, 0, Construction.StuckTicks),
            Replaced = replaced
        };
        for (var i = 0; i < site.Cost.Count; i++)
        {
            var amount = site.Cost[i].Amount;
            site.SpentLines[i] = Math.Clamp(SavedAmount(spent, site.Cost[i].ItemId), 0, amount);
            site.RefundedLines[i] = Math.Clamp(SavedAmount(refunded, site.Cost[i].ItemId), 0, amount);
        }

        State.Sites.Add(site);

        void Credit(string? itemId, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            // Pieces taken from the Core and never delivered: they come back whole, even above the maximum.
            if (itemId is null)
            {
                Wallet.AddMoney(amount);
            }
            else
            {
                State.Storage.Return(itemId, amount);
            }
        }
    }

    /// <summary>Removes the plan of a dropped site: the current plan of the drone working on it, else a waiting build plan for it.</summary>
    private void DropPlansOfSite(long siteId, BuildSpec spec)
    {
        foreach (var builder in State.Builders)
        {
            if (builder.CurrentSiteId == siteId)
            {
                builder.CurrentSiteId = null;
                if (builder.PlanQueue.Count > 0)
                {
                    builder.PlanQueue.RemoveAt(0);
                }

                return;
            }
        }

        foreach (var builder in State.Builders)
        {
            var index = builder.PlanQueue.FindIndex(plan => !plan.Breaking && plan.Spec == spec);
            if (index >= 0)
            {
                builder.PlanQueue.RemoveAt(index);
                return;
            }
        }
    }

    /// <summary>Systems iterate buildings in ascending id order (stable sort keeps list order on ties).</summary>
    private static void SortById<T>(List<T> list, Func<T, long> id)
    {
        var sorted = list.OrderBy(id).ToList();
        list.Clear();
        list.AddRange(sorted);
    }

    /// <summary>
    /// True for a craft machine of <see cref="Machines"/>: a crafter of the content that is neither the forno nor the
    /// assembler.
    /// </summary>
    private static bool IsMachineId(FactoryContent content, string? id) =>
        id is not (null or Crafter.SmelterBuildingId or Crafter.AssemblerBuildingId)
        && content.FindBuilding(id) is { IsCrafter: true };

    private static Crafter RestoreCraft(FactoryContent content, CraftSaveDto dto, string fallbackId, long id)
    {
        var recipe = content.FindRecipe(dto.RecipeId)
            ?? content.FindRecipe(fallbackId switch
            {
                Crafter.AssemblerBuildingId => "craft-copper-wire",
                Crafter.SmelterBuildingId => "smelt-iron",
                // A new machine falls back on its first recipe, like a fresh one.
                _ => content.RecipesFor(fallbackId).FirstOrDefault()?.Id ?? "smelt-iron"
            })
            ?? throw new InvalidDataException($"Ricetta '{dto.RecipeId}' mancante nel save.");
        var buildingId = string.IsNullOrWhiteSpace(dto.DefinitionId) ? fallbackId : dto.DefinitionId;
        var craft = Crafter.Create(
            content,
            new GridPosition(dto.X, dto.Y),
            ParseDirection(dto.Direction),
            recipe,
            buildingId,
            id);
        craft.RestoreCraftState(
            dto.Progress,
            dto.IsCrafting,
            dto.InputBuffer,
            dto.OutputQueue,
            dto.EjectIndex,
            dto.ItemsCrafted,
            dto.FuelBuffer,
            dto.BurnRemaining);
        return craft;
    }

    /// <summary>The saved world's time (<see cref="GameRulesSaveDto.DayNight"/>): an explicit null or unknown name is unreadable (an absent key never gets here: the property defaults to <c>Cycle</c>).</summary>
    private static DayNightMode RestoreDayNight(string? name) =>
        Enum.TryParse<DayNightMode>(name, ignoreCase: false, out var mode) && Enum.IsDefined(mode) && !int.TryParse(name, out _)
            ? mode
            : throw new InvalidDataException($"Tempo del mondo sconosciuto nel salvataggio: \"{name}\".");

    /// <summary>A screen's saved LED colour: exactly a <see cref="ScreenLed"/> name.</summary>
    /// <exception cref="InvalidDataException">Any other text (a damaged save).</exception>
    private static ScreenLed ParseScreenLed(string? value) => value switch
    {
        nameof(ScreenLed.Blue) => ScreenLed.Blue,
        nameof(ScreenLed.Purple) => ScreenLed.Purple,
        nameof(ScreenLed.Yellow) => ScreenLed.Yellow,
        _ => throw new InvalidDataException($"LED dello schermo sconosciuto: «{value}».")
    };

    /// <summary><paramref name="itemId"/> when the market knows it.</summary>
    /// <exception cref="InvalidDataException">An item the market does not know (a damaged save).</exception>
    private static string KnownMarketItem(GameState state, string? itemId, string what) =>
        itemId is not null && state.Exchange.Find(itemId) is not null
            ? itemId
            : throw new InvalidDataException($"{what}: oggetto «{itemId}» sconosciuto al mercato.");

    /// <summary>A router's saved side of arrival: null, or exactly a <see cref="Direction"/> name.</summary>
    /// <exception cref="InvalidDataException">Any other text (a damaged save).</exception>
    private static Direction? ParseRouterFrom(string? value)
    {
        if (value is null)
        {
            return null;
        }

        foreach (var dir in DirectionMath.All)
        {
            if (string.Equals(dir.ToString(), value, StringComparison.Ordinal))
            {
                return dir;
            }
        }

        throw new InvalidDataException($"Lato d'arrivo del router non valido: «{value}».");
    }

    private static Direction ParseDirection(string? value) =>
        Enum.TryParse<Direction>(value, ignoreCase: true, out var dir) ? dir : Direction.East;

    /// <summary>Phase C seed: miner → belts → forno → belts → core (plates stock).</summary>
    public static Factory CreatePhaseCDemo(FactoryContent content, string beltId = "conveyor-basic")
    {
        var beltDef = content.RequireConveyor(beltId);
        var recipe = content.FindRecipe("smelt-iron")
            ?? throw new InvalidDataException("Ricetta smelt-iron mancante.");
        var grid = new BeltGrid();
        var core = CoreStockSink.MakeCoreTiles(new GridPosition(9, 14), content.CoreTiers[0].Size);
        var factory = new Factory(content, grid, core);
        factory.UnlockAllForDemo();

        // Miner 2×2 at (2,7); forno 2×2 at (6,7).
        factory.TryPlaceMiner(new GridPosition(2, 7), Direction.East);
        factory.TryPlaceSmelter(new GridPosition(6, 7), Direction.East, recipe);
        SeedSmelterFuel(factory);

        // Feed: (4,8)(5,8) → into forno west edge (6,8).
        grid.PlacePath(
        [
            new GridPosition(4, 8),
            new GridPosition(5, 8)
        ], beltDef);
        // Orient last feed cell into smelter.
        grid.TryOrient(new GridPosition(5, 8), Direction.East);

        // Output: east of forno then L south into core.
        grid.PlacePath(
        [
            new GridPosition(8, 8),
            new GridPosition(9, 8),
            new GridPosition(10, 8),
            new GridPosition(10, 9),
            new GridPosition(10, 10),
            new GridPosition(10, 11),
            new GridPosition(10, 12),
            new GridPosition(10, 13)
        ], beltDef);

        return factory;
    }

    /// <summary>
    /// Phase D seed: iron miner→forno→plates + copper miner → assemblatore
    /// (<c>craft-copper-wire</c>) → wire → core.
    /// </summary>
    public static Factory CreatePhaseDDemo(FactoryContent content, string beltId = "conveyor-basic")
    {
        var beltDef = content.RequireConveyor(beltId);
        var smelt = content.FindRecipe("smelt-iron")
            ?? throw new InvalidDataException("Ricetta smelt-iron mancante.");
        var wire = content.FindRecipe("craft-copper-wire")
            ?? throw new InvalidDataException("Ricetta craft-copper-wire mancante.");
        var grid = new BeltGrid();
        var core = CoreStockSink.MakeCoreTiles(new GridPosition(9, 14), content.CoreTiers[0].Size);
        var factory = new Factory(content, grid, core);
        factory.UnlockAllForDemo();

        // Iron miner (2,7) → forno (6,7) → plates east toward assembler (12,7).
        factory.TryPlaceMiner(new GridPosition(2, 7), Direction.East, "iron-ore");
        factory.TryPlaceSmelter(new GridPosition(6, 7), Direction.East, smelt);
        factory.TryPlaceAssembler(new GridPosition(12, 7), Direction.East, wire);
        // Copper miner south of iron row.
        factory.TryPlaceMiner(new GridPosition(2, 10), Direction.East, "copper-ore");
        SeedSmelterFuel(factory);

        // Iron ore feed into forno.
        grid.PlacePath(
        [
            new GridPosition(4, 8),
            new GridPosition(5, 8)
        ], beltDef);
        grid.TryOrient(new GridPosition(5, 8), Direction.East);

        // Plates: forno east → into assembler west edge (12,8).
        grid.PlacePath(
        [
            new GridPosition(8, 8),
            new GridPosition(9, 8),
            new GridPosition(10, 8),
            new GridPosition(11, 8)
        ], beltDef);
        grid.TryOrient(new GridPosition(11, 8), Direction.East);

        // Copper ore: miner → east then north into assembler south edge (12,9).
        grid.PlacePath(
        [
            new GridPosition(4, 11),
            new GridPosition(5, 11),
            new GridPosition(6, 11),
            new GridPosition(7, 11),
            new GridPosition(8, 11),
            new GridPosition(9, 11),
            new GridPosition(10, 11),
            new GridPosition(11, 11),
            new GridPosition(12, 11),
            new GridPosition(12, 10),
            new GridPosition(12, 9)
        ], beltDef);
        grid.TryOrient(new GridPosition(12, 9), Direction.North);

        // Wire out: assembler east (14,8) → south → west into core north (10,13).
        grid.PlacePath(
        [
            new GridPosition(14, 8),
            new GridPosition(14, 9),
            new GridPosition(14, 10),
            new GridPosition(14, 11),
            new GridPosition(14, 12),
            new GridPosition(14, 13),
            new GridPosition(13, 13),
            new GridPosition(12, 13),
            new GridPosition(11, 13),
            new GridPosition(10, 13)
        ], beltDef);
        grid.TryOrient(new GridPosition(10, 13), Direction.South);

        return factory;
    }

    /// <summary>
    /// Phase E seed: Phase D craft loop + junction pass-through on plates + router fork on wire.
    /// </summary>
    public static Factory CreatePhaseEDemo(FactoryContent content, string beltId = "conveyor-basic")
    {
        var beltDef = content.RequireConveyor(beltId);
        var junctionDef = content.RequireConveyor("junction");
        var routerDef = content.RequireConveyor("router");
        var smelt = content.FindRecipe("smelt-iron")
            ?? throw new InvalidDataException("Ricetta smelt-iron mancante.");
        var wire = content.FindRecipe("craft-copper-wire")
            ?? throw new InvalidDataException("Ricetta craft-copper-wire mancante.");
        var grid = new BeltGrid();
        var core = CoreStockSink.MakeCoreTiles(new GridPosition(9, 14), content.CoreTiers[0].Size);
        var factory = new Factory(content, grid, core);
        factory.UnlockAllForDemo();

        factory.TryPlaceMiner(new GridPosition(2, 7), Direction.East, "iron-ore");
        factory.TryPlaceSmelter(new GridPosition(6, 7), Direction.East, smelt);
        factory.TryPlaceAssembler(new GridPosition(12, 7), Direction.East, wire);
        factory.TryPlaceMiner(new GridPosition(2, 10), Direction.East, "copper-ore");
        SeedSmelterFuel(factory);

        // Iron ore → forno.
        grid.PlacePath([new GridPosition(4, 8), new GridPosition(5, 8)], beltDef);
        grid.TryOrient(new GridPosition(5, 8), Direction.East);

        // Plates → junction (10,8) pass-through → (11,8) into assembler.
        grid.PlacePath([new GridPosition(8, 8), new GridPosition(9, 8)], beltDef);
        grid.TryOrient(new GridPosition(9, 8), Direction.East);
        Require(grid.TryPlaceFree(new GridPosition(10, 8), Direction.East, junctionDef), "junction seed");
        grid.PlacePath([new GridPosition(11, 8)], beltDef);
        grid.TryOrient(new GridPosition(11, 8), Direction.East);

        // Copper → assembler south (same corridor as Phase D).
        grid.PlacePath(
        [
            new GridPosition(4, 11),
            new GridPosition(5, 11),
            new GridPosition(6, 11),
            new GridPosition(7, 11),
            new GridPosition(8, 11),
            new GridPosition(9, 11),
            new GridPosition(10, 11),
            new GridPosition(11, 11),
            new GridPosition(12, 11),
            new GridPosition(12, 10),
            new GridPosition(12, 9)
        ], beltDef);
        grid.TryOrient(new GridPosition(12, 9), Direction.North);

        // Wire → router fork (West and East arms; the feeding belt is never handed anything back).
        grid.PlacePath([new GridPosition(14, 8), new GridPosition(14, 9)], beltDef);
        grid.TryOrient(new GridPosition(14, 9), Direction.South);
        Require(grid.TryPlaceFree(new GridPosition(14, 10), Direction.North, routerDef), "router seed");

        // West arm → core (route east of copper column).
        grid.PlacePath(
        [
            new GridPosition(13, 10),
            new GridPosition(13, 11),
            new GridPosition(13, 12),
            new GridPosition(13, 13),
            new GridPosition(12, 13),
            new GridPosition(11, 13),
            new GridPosition(10, 13)
        ], beltDef);
        grid.TryOrient(new GridPosition(10, 13), Direction.South);

        // East arm dead-end (proves fork).
        grid.PlacePath([new GridPosition(15, 10), new GridPosition(16, 10)], beltDef);
        grid.TryOrient(new GridPosition(16, 10), Direction.East);

        return factory;
    }

    /// <summary>
    /// Phase F seed: Phase E loop + coal miner → generator adjacent to forno (powered craft).
    /// </summary>
    public static Factory CreatePhaseFDemo(FactoryContent content, string beltId = "conveyor-basic")
    {
        var factory = CreatePhaseEDemo(content, beltId);
        var beltDef = factory.BeltDefinition;

        // Generator north of forno (6,7) → adjacent on south edge.
        Require(factory.TryPlaceGenerator(new GridPosition(6, 5), Direction.East), "generator seed");
        // Coal miner west of generator.
        Require(factory.TryPlaceMiner(new GridPosition(2, 4), Direction.East, "coal"), "coal miner");
        factory.Belts.PlacePath(
        [
            new GridPosition(4, 5),
            new GridPosition(5, 5)
        ], beltDef);
        factory.Belts.TryOrient(new GridPosition(5, 5), Direction.East);

        return factory;
    }

    /// <summary>
    /// Sorter + bridge demo: Phase F loop + Mindustry sorter fork + thin bridge span (decision 14).
    /// </summary>
    public static Factory CreateSorterBridgeDemo(FactoryContent content, string beltId = "conveyor-basic")
    {
        var factory = CreatePhaseFDemo(content, beltId);
        var beltDef = factory.BeltDefinition;

        // Sorter corridor (north of craft loop): feed → sorter → match east / overflow N+S.
        factory.Belts.PlacePath(
        [
            new GridPosition(16, 2),
            new GridPosition(17, 2)
        ], beltDef);
        factory.Belts.TryOrient(new GridPosition(17, 2), Direction.East);
        Require(factory.TryPlaceSorter(new GridPosition(18, 2), Direction.East), "sorter seed");
        factory.Belts.PlacePath([new GridPosition(19, 2), new GridPosition(20, 2)], beltDef);
        factory.Belts.TryOrient(new GridPosition(20, 2), Direction.East);
        factory.Belts.PlacePath([new GridPosition(18, 1)], beltDef); // overflow left of East = North
        factory.Belts.TryOrient(new GridPosition(18, 1), Direction.North);
        factory.Belts.PlacePath([new GridPosition(18, 3)], beltDef); // overflow right of East = South
        factory.Belts.TryOrient(new GridPosition(18, 3), Direction.South);

        // Bridge span 2 over mid (16,12)→(18,12); mid stays empty for thin-span visual.
        // Underpass: belt corridor south of mid (proves mid freeness without covering the span).
        Require(factory.TryPlaceBridge(new GridPosition(16, 12), Direction.East), "bridge seed");
        factory.Belts.PlacePath(
        [
            new GridPosition(15, 12)
        ], beltDef);
        factory.Belts.TryOrient(new GridPosition(15, 12), Direction.East);
        factory.Belts.PlacePath(
        [
            new GridPosition(19, 12),
            new GridPosition(20, 12)
        ], beltDef);
        factory.Belts.TryOrient(new GridPosition(20, 12), Direction.East);
        // Parallel underpass corridor (y=13) — mid (17,12) remains empty for decision-14 thin span.
        factory.Belts.PlacePath(
        [
            new GridPosition(16, 13),
            new GridPosition(17, 13),
            new GridPosition(18, 13)
        ], beltDef);
        factory.Belts.TryOrient(new GridPosition(18, 13), Direction.East);

        return factory;
    }

    public bool CanOccupy(GridPosition position) => CanOccupyFootprint(position, 1);

    public bool CanOccupyFootprint(GridPosition origin, int size)
    {
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var tile = new GridPosition(origin.X + x, origin.Y + y);
                if (tile.X < 0 || tile.Y < 0 || TerrainBlocks(tile))
                {
                    return false;
                }

                if (CoreTiles.Contains(tile) || Belts.Contains(tile) || IsBuildingTile(tile))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// True when the terrain forbids building on <paramref name="tile"/>: outside the map, a wall or deep
    /// water. Without a terrain (demo factory) nothing blocks.
    /// </summary>
    private bool TerrainBlocks(GridPosition tile) =>
        Terrain is { } terrain && (!terrain.InBounds(tile) || terrain[tile].BlocksBuilding);

    /// <summary>
    /// Refusal for building on <paramref name="cells"/>, in this order: Core, wall, deep water,
    /// otherwise <see cref="RefusalCode.Occupied"/>.
    /// </summary>
    public RefusalCode RefusalReason(IEnumerable<GridPosition> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var list = cells as IReadOnlyCollection<GridPosition> ?? cells.ToList();
        if (list.Any(CoreTiles.Contains))
        {
            return RefusalCode.OnCore;
        }

        if (Terrain is { } terrain)
        {
            if (list.Any(c => terrain.InBounds(c) && terrain[c].Wall != WallKind.None))
            {
                return RefusalCode.Wall;
            }

            if (list.Any(c => terrain.InBounds(c) && terrain[c].Floor == FloorKind.DeepWater))
            {
                return RefusalCode.DeepWater;
            }
        }

        return RefusalCode.Occupied;
    }

    /// <summary>True when a building or a construction site covers <paramref name="tile"/>.</summary>
    public bool IsBuildingTile(GridPosition tile)
    {
        foreach (var site in State.Sites)
        {
            if (site.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var miner in miners)
        {
            foreach (var t in miner.OccupiedTiles())
            {
                if (t.Equals(tile))
                {
                    return true;
                }
            }
        }

        foreach (var craft in CraftMachines())
        {
            if (craft.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var gen in generators)
        {
            if (gen.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var ex in extractors)
        {
            if (ex.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var node in powerNodes)
        {
            if (node.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var lamp in lamps)
        {
            if (lamp.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var battery in batteries)
        {
            if (battery.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var panel in solarPanels)
        {
            if (panel.Occupies(tile))
            {
                return true;
            }
        }

        foreach (var storage in storages)
        {
            if (storage.Occupies(tile))
            {
                return true;
            }
        }

        return State.MarketScreen?.Occupies(tile) == true;
    }

    /// <summary>Unlock all placeables so seeded demos keep working under gates.</summary>
    public void UnlockAllForDemo()
    {
        foreach (var id in ResearchState.DemoStructureIds)
        {
            Research.ForceUnlock(id);
        }

        RefreshAvailableRecipes();

        // Seed layouts call TryPlace* (now charged) — stock enough for demo footprints.
        EnsureDemoBuildStock();
    }

    /// <summary>Demos without a live generator: top up forno coal so craft can run.</summary>
    public static void SeedSmelterFuel(Factory factory, int units = Crafter.FuelBufferCapacity)
    {
        foreach (var sm in factory.Smelters)
        {
            sm.SeedFuel(units);
        }
    }

    public bool IsStructureUnlocked(string structureId) => Research.IsUnlocked(structureId);

    /// <summary>
    /// True when <paramref name="structure"/> is a campaign reward (<see cref="StructureDefinition.CampaignReward"/>)
    /// and this is a campaign game: then only <see cref="GrantCampaignReward"/> unlocks it.
    /// </summary>
    public bool IsCampaignRewardOnly(StructureDefinition structure) =>
        ResearchState.IsCampaignRewardOnly(structure, inCampaign: ActiveCampaignLevelId is not null);

    /// <summary>Buys a research node with the wallet; false (nothing spent) when it cannot, or is a campaign reward in the campaign.</summary>
    public bool TryUnlockStructure(string structureId)
    {
        var structure = Content.FindStructure(structureId);
        if (structure is null || IsCampaignRewardOnly(structure) || !Research.TryUnlock(structure, Wallet))
        {
            return false;
        }

        AfterUnlock();
        return true;
    }

    /// <summary>
    /// Gives the campaign reward <paramref name="nodeId"/> (<see cref="StructureDefinition.CampaignReward"/>) for free,
    /// without its prerequisites, in any game; saved with the other unlocks. False, changing nothing, for an unknown
    /// id, a node that is not a reward or one already unlocked.
    /// </summary>
    public bool GrantCampaignReward(string nodeId)
    {
        var structure = Content.FindStructure(nodeId);
        if (structure?.CampaignReward is null || Research.IsUnlocked(structure.Id))
        {
            return false;
        }

        Research.ForceUnlock(structure.Id);
        AfterUnlock();
        return true;
    }

    // What follows any unlock: a recipe node (kind "recipe") opens its recipe on the machines already built.
    private void AfterUnlock() => RefreshAvailableRecipes();

    /// <summary>
    /// The recipes of <paramref name="buildingId"/> (<see cref="FactoryContent.RecipesFor"/>) without those whose
    /// research node (<see cref="RecipeDefinition.Research"/>) is not unlocked yet, in content order.
    /// </summary>
    public IReadOnlyList<RecipeDefinition> RecipesAvailableTo(string buildingId) =>
        Content.RecipesFor(buildingId)
            .Where(r => r.Research is null || Research.IsUnlocked(r.Research))
            .ToList();

    /// <summary>
    /// Gives every craft machine the recipes it can run now (<see cref="RecipesAvailableTo"/>): after a research
    /// unlock and after a restore.
    /// </summary>
    public void RefreshAvailableRecipes()
    {
        foreach (var craft in CraftMachines())
        {
            craft.SetAvailableRecipes(RecipesAvailableTo(craft.DefinitionId));
        }
    }

    /// <summary>Sells stocked materials at the price of the moment (see <see cref="MarketSales.Sell"/>).</summary>
    public bool TrySellFromWallet(string itemId, int amount, int playerId) =>
        amount > 0 && State.Exchange.Find(itemId) is { } item
        && MarketSales.Sell(State, item, amount, sellAll: false, playerId) is not null;

    /// <summary>Sells the whole stock of one item (the "Vendi tutto" button).</summary>
    public bool TrySellAll(string itemId, int playerId) =>
        SellAllWaitTicks() == 0 && State.Exchange.Find(itemId) is { } item && Wallet.MaterialCount(itemId) is var stock and > 0
        && MarketSales.Sell(State, item, stock, sellAll: true, playerId) is not null;

    /// <summary>Ticks left before "sell all" works again after a missed jackpot attempt (0 when it is free).</summary>
    public long SellAllWaitTicks() => Math.Max(0, State.Exchange.SellAllBlockedUntilTick - State.CurrentTick);

    public IReadOnlyList<MarketItemView> MarketItems => State.Exchange.Items.Select(ViewOf).ToArray();

    public MarketItemView? MarketItem(string itemId) => State.Exchange.Find(itemId) is { } item ? ViewOf(item) : null;

    public int SellAllCooldownSeconds => (int)((SellAllWaitTicks() + SimulationClock.TickRate - 1) / SimulationClock.TickRate);

    public MarketInsight MarketInsight(string itemId) => Shared.MarketInsight.Of(State, itemId);

    private MarketItemView ViewOf(MarketItemState item) => new(
        item.ItemId, item.BaseValue, item.PriceMilli, MarketMath.UnitIncome(item.BaseValue, item.PriceMilli), item.Phase,
        item.Phase == MarketPhase.Crash
            ? (int)Math.Max(0, (item.CrashEndTick - CurrentTick + SimulationClock.TickRate - 1) / SimulationClock.TickRate)
            : 0,
        item.AutoSell, item.AutoSellWhenFull, item.HistoryMilli.ToArray());

    // ---- Core upgrade (the next tier's block, placed over the Core) ----

    /// <summary>
    /// The block that upgrades the Core to the next tier, where the growth rule puts it: the foundation at the shard's
    /// origin (one more column right, one more row down), the nucleus one cell up and left of the foundation's
    /// origin (one more row up, one more column left: centred on the starting shard). Null at the last tier.
    /// </summary>
    public BuildSpec? CoreUpgradeSpec()
    {
        var next = CoreTier + 1;
        if (next >= Content.CoreTiers.Count || next > 2)
        {
            return null;
        }

        var kind = next == 1 ? BuildingKind.CoreFoundation : BuildingKind.CoreNucleus;
        var origin = State.CoreOrigin;
        if (next == 2)
        {
            origin = new GridPosition(origin.X - 1, origin.Y - 1);
        }

        return new BuildSpec(BuildSpec.StructureIdFor(kind)!, kind, origin, Direction.East);
    }

    /// <summary>The cells the next upgrade adds to the Core, row by row (empty at the last tier).</summary>
    public IReadOnlyList<GridPosition> CoreUpgradeNewTiles() =>
        CoreUpgradeSpec() is { } spec ? Footprint(spec) : [];

    /// <summary>
    /// Why the Core cannot be upgraded now, in this order: <see cref="RefusalCode.CoreMaxTier"/>,
    /// <see cref="RefusalCode.CoreUpgradeInProgress"/> (a plan or a site under construction),
    /// <see cref="RefusalCode.CoreUpgradeLocked"/> (with the structure id), <see cref="RefusalCode.CoreUpgradeOutOfMap"/>,
    /// <see cref="RefusalCode.CoreUpgradeBlocked"/> (a new cell taken, planned or not buildable); null when it can be
    /// placed. Resources are not checked: the site waits for them (instant build checks them on placing).
    /// </summary>
    public Refusal? CoreUpgradeRefusal()
    {
        if (CoreUpgradeSpec() is not { } spec)
        {
            return RefusalCode.CoreMaxTier;
        }

        if (IsCoreUpgradeUnderWay())
        {
            return RefusalCode.CoreUpgradeInProgress;
        }

        if (!IsStructureUnlocked(spec.StructureId))
        {
            return new Refusal(RefusalCode.CoreUpgradeLocked, spec.StructureId);
        }

        if (CorePlacementRefusal(spec) is { } placement)
        {
            return placement;
        }

        return Footprint(spec).Any(IsPlannedTile) ? RefusalCode.CoreUpgradeBlocked : null;
    }

    /// <summary>True when a Core upgrade is planned (not breaking) or its site is being built.</summary>
    private bool IsCoreUpgradeUnderWay()
    {
        foreach (var site in State.Sites)
        {
            if (!site.Deconstructing && BuildSpec.IsCoreUpgrade(site.Spec.Kind))
            {
                return true;
            }
        }

        foreach (var builder in State.Builders)
        {
            foreach (var plan in builder.Plans)
            {
                if (!plan.Breaking && BuildSpec.IsCoreUpgrade(plan.Spec.Kind))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Where a Core block may stand: null when <paramref name="spec"/> is the next upgrade (<see cref="CoreUpgradeSpec"/>)
    /// and its new cells are inside the map and free (no Core, building, belt, site, wall or deep water); otherwise
    /// <see cref="RefusalCode.CoreMaxTier"/>, <see cref="RefusalCode.CoreUpgradeBlocked"/> (wrong block or origin, a
    /// cell taken) or <see cref="RefusalCode.CoreUpgradeOutOfMap"/>. Plans are not looked at (the drone's own plan
    /// covers the cells when it starts the site).
    /// </summary>
    private RefusalCode? CorePlacementRefusal(BuildSpec spec)
    {
        if (CoreUpgradeSpec() is not { } next)
        {
            return RefusalCode.CoreMaxTier;
        }

        if (spec.Kind != next.Kind || spec.Origin != next.Origin)
        {
            return RefusalCode.CoreUpgradeBlocked;
        }

        var tiles = Footprint(next);
        if (tiles.Any(t => t.X < 0 || t.Y < 0 || (Terrain is { } terrain && !terrain.InBounds(t))))
        {
            return RefusalCode.CoreUpgradeOutOfMap;
        }

        // Like Mindustry, every block on the new cells (the market screen too) blocks the growth until it is cleared.
        return tiles.All(CanOccupy) ? null : RefusalCode.CoreUpgradeBlocked;
    }

    /// <summary>The Core tier whose block or structure id is <paramref name="structureId"/> (1 or 2), or -1.</summary>
    private int CoreTierFor(string structureId)
    {
        for (var tier = 1; tier < Content.CoreTiers.Count; tier++)
        {
            if (string.Equals(Content.CoreTiers[tier].Id, structureId, StringComparison.Ordinal))
            {
                return tier;
            }
        }

        return -1;
    }

    /// <summary>
    /// Finishes a Core upgrade: the Core takes the new tier's size at <paramref name="spec"/>'s origin (its stock stays,
    /// maximum, auto-sell rate and drone follow the tier) and linked storage is recomputed. With
    /// <paramref name="charge"/> the tier's build cost is paid first (fails, unchanged, when the Core is short).
    /// </summary>
    private bool PlaceCoreUpgrade(BuildSpec spec, bool charge)
    {
        if (CorePlacementRefusal(spec) is not null)
        {
            return false;
        }

        var tier = BuildSpec.CoreTierOf(spec.Kind);
        if (charge && !TryCharge(0, Content.CoreTiers[tier].BuildCost))
        {
            return false;
        }

        // SetCore recomputes the Core's cells, the linked storage blocks and the market screen.
        State.SetCore(spec.Origin, tier);
        buildingsVersion++;
        return true;
    }

    /// <summary>Longest map edge (the "enorme" normal map); campaign and restored maps are clamped to it.</summary>
    public const int MaxMapEdge = 2000;

    public static GridPosition CenteredCoreOrigin(int mapWidth, int mapHeight, int coreSize = 3) =>
        new(
            Math.Max(0, (Math.Max(coreSize, mapWidth) - coreSize) / 2),
            Math.Max(0, (Math.Max(coreSize, mapHeight) - coreSize) / 2));

    public static (int Width, int Height) ResolveCampaignMapSize(CampaignLevelDefinition level)
    {
        var w = Math.Max(12, level.MapWidth);
        var h = Math.Max(8, level.MapHeight);
        w = Math.Min(w, MaxMapEdge);
        h = Math.Min(h, MaxMapEdge);
        return (w, h);
    }

    internal static GridPosition ResolveStarterDeposit(
        GridPosition coreOrigin, int coreSize, int mapWidth, int mapHeight)
    {
        // Prefer west of core (Raylib-style), clamped into map.
        var x = Math.Clamp(coreOrigin.X - Miner.T1Size - 2, 1, Math.Max(1, mapWidth - Miner.T1Size - 1));
        var y = Math.Clamp(coreOrigin.Y, 1, Math.Max(1, mapHeight - Miner.T1Size - 1));
        // Avoid overlapping the core footprint.
        if (x + Miner.T1Size > coreOrigin.X && x < coreOrigin.X + coreSize
            && y + Miner.T1Size > coreOrigin.Y && y < coreOrigin.Y + coreSize)
        {
            x = Math.Max(1, coreOrigin.X - Miner.T1Size - 1);
        }

        return new GridPosition(x, y);
    }

    public static string? StructureIdForTool(string toolKey) => toolKey switch
    {
        "belt" => "conveyor-basic",
        "belt-fast" => "conveyor-fast",
        "belt-express" => "conveyor-express",
        "belt-armored" => "conveyor-armored",
        "belt-stack" => "conveyor-stack",
        "miner" => "miner",
        "miner-advanced" => "miner-advanced",
        "smelter" => "smelter",
        "assembler" => "assembler",
        Crafter.SmelterAdvancedId => Crafter.SmelterAdvancedId,
        Crafter.GraphitePressId => Crafter.GraphitePressId,
        Crafter.SeparatorId => Crafter.SeparatorId,
        Crafter.PlasticizerId => Crafter.PlasticizerId,
        Miner.ImpactDrillId => Miner.ImpactDrillId,
        "junction" => "junction",
        "router" => "router",
        "generator" => "generator",
        "sorter" => "sorter",
        "sorter-inverted" => "sorter-inverted",
        OverflowGateId => OverflowGateId,
        UnderflowGateId => UnderflowGateId,
        "bridge" => "conveyor-bridge",
        BridgeLongId => BridgeLongId,
        "extractor" => "extractor",
        "power-node" => "power-node",
        "power-node-t2" => "power-node-t2",
        "lamp" => Lamp.BuildingId,
        "battery" => Battery.BuildingId,
        Generator.CombustionId => Generator.CombustionId,
        Battery.LargeId => Battery.LargeId,
        SolarPanel.SmallId => SolarPanel.SmallId,
        SolarPanel.LargeId => SolarPanel.LargeId,
        "container" => "container",
        "vault" => "vault",
        "market-screen" => MarketScreen.BuildingId,
        _ => null
    };

    private bool RequireUnlocked(string structureId) => Research.IsUnlocked(structureId);

    /// <summary>True if wallet covers money + materials for a structure (bridge = ×2 heads).</summary>
    public bool CanAffordStructure(string structureId, int multiplicity = 1)
    {
        multiplicity = Math.Max(1, multiplicity);
        if (Content.FindBuilding(structureId) is { } building)
        {
            return Wallet.CanAfford(
                building.MoneyCost * multiplicity,
                ScaleAmounts(building.BuildCost, multiplicity));
        }

        if (Content.FindConveyor(structureId) is { } conveyor)
        {
            return Wallet.CanAfford(
                conveyor.MoneyCost * multiplicity,
                ScaleAmounts(conveyor.EffectiveBuildCost, multiplicity));
        }

        if (CoreTierFor(structureId) is var tier and > 0)
        {
            return Wallet.CanAfford(0, Content.CoreTiers[tier].BuildCost);
        }

        return true;
    }

    /// <summary>
    /// What is missing to build <paramref name="structureId"/> <paramref name="multiplicity"/> times: a
    /// <see cref="RefusalCode.InsufficientResources"/> refusal with the missing money and materials, or null when
    /// affordable (or unknown).
    /// </summary>
    public Refusal? Shortfall(string structureId, int multiplicity = 1)
    {
        multiplicity = Math.Max(1, multiplicity);
        int money;
        IReadOnlyList<ResourceAmount> mats;
        if (Content.FindBuilding(structureId) is { } building)
        {
            money = building.MoneyCost * multiplicity;
            mats = ScaleAmounts(building.BuildCost, multiplicity);
        }
        else if (Content.FindConveyor(structureId) is { } conveyor)
        {
            money = conveyor.MoneyCost * multiplicity;
            mats = ScaleAmounts(conveyor.EffectiveBuildCost, multiplicity);
        }
        else if (CoreTierFor(structureId) is var tier and > 0)
        {
            money = 0;
            mats = Content.CoreTiers[tier].BuildCost;
        }
        else
        {
            return null;
        }

        return ShortfallOf(money, mats, structureId);
    }

    /// <summary>Missing money and materials to pay <paramref name="money"/> and <paramref name="mats"/>; null when affordable.</summary>
    private Refusal? ShortfallOf(int money, IReadOnlyList<ResourceAmount> mats, string? structureId)
    {
        if (Wallet.CanAfford(money, mats))
        {
            return null;
        }

        var missing = new List<ResourceAmount>();
        foreach (var entry in mats)
        {
            var have = Wallet.MaterialCount(entry.ItemId);
            if (have < entry.Amount)
            {
                missing.Add(new ResourceAmount(entry.ItemId, entry.Amount - have));
            }
        }

        return new Refusal(RefusalCode.InsufficientResources, structureId, Math.Max(0, money - Wallet.Money), missing);
    }

    private bool TryCharge(int money, IReadOnlyList<ResourceAmount> materials) =>
        Wallet.TrySpend(money, materials);

    /// <summary>
    /// Gives back the <paramref name="refundPercent"/> share of a cost. A refund (removal) enters the Core up to the
    /// maximum (<see cref="CoreStorage.AddClamped"/>); with <paramref name="putBack"/> it is a payment taken back by a
    /// failed operation and enters whole (<see cref="CoreStorage.Return"/>).
    /// </summary>
    private void Refund(int money, IReadOnlyList<ResourceAmount> materials, int refundPercent = 100, bool putBack = false)
    {
        var pct = Math.Clamp(refundPercent, 0, 100);
        if (pct <= 0)
        {
            return;
        }

        Wallet.AddMoney(Construction.RefundShare(money, pct * 100));
        foreach (var entry in materials)
        {
            var amount = Construction.RefundShare(entry.Amount, pct * 100);
            if (amount <= 0)
            {
                continue;
            }

            if (putBack)
            {
                State.Storage.Return(entry.ItemId, amount);
            }
            else
            {
                State.Storage.AddClamped(entry.ItemId, amount);
            }
        }
    }

    private bool TryChargeConveyor(ConveyorDefinition def, int multiplicity = 1)
    {
        multiplicity = Math.Max(1, multiplicity);
        return TryCharge(
            def.MoneyCost * multiplicity,
            ScaleAmounts(def.EffectiveBuildCost, multiplicity));
    }

    private void RefundConveyor(ConveyorDefinition def, int multiplicity = 1, bool putBack = false) =>
        Refund(
            def.MoneyCost * Math.Max(1, multiplicity),
            ScaleAmounts(def.EffectiveBuildCost, Math.Max(1, multiplicity)),
            refundPercent: 100,
            putBack);

    private bool TryChargeBuilding(string buildingId)
    {
        var cost = Content.FindBuilding(buildingId);
        return cost is null || TryCharge(cost.MoneyCost, cost.BuildCost);
    }

    private void RefundBuilding(string buildingId)
    {
        var cost = Content.FindBuilding(buildingId);
        if (cost is null)
        {
            return;
        }

        Refund(cost.MoneyCost, cost.BuildCost, cost.RefundPercent);
    }

    private static IReadOnlyList<ResourceAmount> ScaleAmounts(
        IReadOnlyList<ResourceAmount> amounts, int multiplicity)
    {
        if (multiplicity == 1 || amounts.Count == 0)
        {
            return amounts;
        }

        var scaled = new ResourceAmount[amounts.Count];
        for (var i = 0; i < amounts.Count; i++)
        {
            scaled[i] = new ResourceAmount(amounts[i].ItemId, amounts[i].Amount * multiplicity);
        }

        return scaled;
    }

    /// <summary>Demo / self-test stock so seed layouts can place without a prior Mercato loop.</summary>
    public void EnsureDemoBuildStock(
        int ironPlates = 200,
        int copperWire = 80,
        int copperOre = 40,
        int money = 0,
        int logistics = 200)
    {
        void TopUp(string itemId, int target)
        {
            var need = Math.Max(0, target - Wallet.MaterialCount(itemId));
            if (need > 0)
            {
                Wallet.AddMaterial(itemId, need);
            }
        }

        TopUp("iron-plate", ironPlates);
        TopUp("copper-wire", copperWire);
        TopUp("copper-ore", copperOre);
        // Logistics, miners and smelters are paid in raw ore (Mindustry's copper/lead/titanium), the top belts also
        // in graphite and silicon.
        foreach (var itemId in new[] { "iron-ore", "lead-ore", "titanium-ore", "graphite", "silicon" })
        {
            TopUp(itemId, logistics);
        }

        if (money > Wallet.Money)
        {
            Wallet.AddMoney(money - Wallet.Money);
        }
    }

    public bool TryPlaceBelt(GridPosition position, Direction direction, string? conveyorId = null)
    {
        var id = string.IsNullOrWhiteSpace(conveyorId) ? BuildSpec.DefaultConveyorId : conveyorId;
        if (!RequireUnlocked(id))
        {
            return false;
        }

        var def = Content.FindConveyor(id) ?? Content.RequireConveyor(BuildSpec.DefaultConveyorId);
        return PlaceBelt(position, direction, def, charge: true);
    }

    public bool TryPlaceJunction(GridPosition position, Direction direction) =>
        RequireUnlocked("junction")
        && PlaceLogistics(position, direction, JunctionDefinition, charge: true);

    public bool TryPlaceRouter(GridPosition position, Direction direction) =>
        RequireUnlocked("router")
        && PlaceLogistics(position, direction, RouterDefinition, charge: true);

    /// <summary>A sorter (no direction: <paramref name="direction"/> is ignored); null filter = none.</summary>
    public bool TryPlaceSorter(GridPosition position, Direction direction, string? filterItemId = null) =>
        RequireUnlocked("sorter")
        && PlaceLogistics(position, direction, SorterDefinition, charge: true, filterItemId);

    /// <summary>An inverted sorter (no direction: <paramref name="direction"/> is ignored); null filter = none.</summary>
    public bool TryPlaceSorterInverted(GridPosition position, Direction direction, string? filterItemId = null) =>
        RequireUnlocked("sorter-inverted")
        && PlaceLogistics(position, direction, SorterInvertedDefinition, charge: true, filterItemId);

    public bool TryPlaceBridge(GridPosition entry, Direction direction) =>
        RequireUnlocked("conveyor-bridge")
        && PlaceBridge(entry, direction, BridgeDefinition, charge: true, exit: null);

    public bool TryRemoveBelt(GridPosition position)
    {
        if (!Belts.TryGet(position, out var cell))
        {
            return false;
        }

        var def = cell.Definition;
        var multiplicity = cell.Kind == LogisticsKind.Bridge ? 2 : 1;
        if (!RemoveLogisticsCell(position))
        {
            return false;
        }

        RefundConveyor(def, multiplicity);
        return true;
    }

    public bool TryPlaceMiner(
        GridPosition origin,
        Direction direction,
        string outputItemId = Miner.DefaultOutputItemId,
        string definitionId = Miner.BasicId)
    {
        var id = string.IsNullOrWhiteSpace(definitionId) ? Miner.BasicId : definitionId;
        return RequireUnlocked(id) && PlaceMiner(origin, direction, outputItemId, id, charge: true);
    }

    public bool TryPlaceSmelter(GridPosition origin, Direction direction, RecipeDefinition? recipe = null) =>
        RequireUnlocked(Crafter.SmelterBuildingId)
        && PlaceCrafter(origin, direction, recipe, Crafter.SmelterBuildingId, charge: true);

    public bool TryPlaceAssembler(GridPosition origin, Direction direction, RecipeDefinition? recipe = null) =>
        RequireUnlocked(Crafter.AssemblerBuildingId)
        && PlaceCrafter(origin, direction, recipe, Crafter.AssemblerBuildingId, charge: true);

    public bool TryPlaceGenerator(GridPosition origin, Direction direction = Direction.East) =>
        RequireUnlocked(Generator.BuildingId) && PlaceGenerator(origin, direction, Generator.BuildingId, charge: true);

    /// <summary>Places an extractor (no direction) with <paramref name="filterItemId"/> (null = none, any item in turn).</summary>
    public bool TryPlaceExtractor(GridPosition origin, string? filterItemId = null) =>
        RequireUnlocked(Extractor.BuildingId) && PlaceExtractor(origin, filterItemId, charge: true);

    public bool TryPlacePowerNode(GridPosition origin, string definitionId = PowerNode.Tier1Id)
    {
        var id = definitionId == PowerNode.Tier2Id ? PowerNode.Tier2Id : PowerNode.Tier1Id;
        return RequireUnlocked(id) && PlacePowerNode(origin, id, charge: true);
    }

    public bool TryPlaceLamp(GridPosition origin) =>
        RequireUnlocked(Lamp.BuildingId) && PlaceLamp(origin, charge: true);

    public bool TryRemoveBuildingAt(GridPosition tile)
    {
        if (!TryRemoveBuildingEntity(tile, out var buildingId))
        {
            return false;
        }

        RefundBuilding(buildingId);
        return true;
    }

    // ---- Spec primitives (construction sites, commands) ----

    /// <summary>Cells <paramref name="spec"/> covers: its square, or both ends of a bridge.</summary>
    public IReadOnlyList<GridPosition> Footprint(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (BuildSpec.IsBridge(spec.Kind))
        {
            // An existing bridge covers its own ends; a new one ends on the first free cell in range.
            if (Belts.TryGet(spec.Origin, out var cell)
                && cell.Kind == LogisticsKind.Bridge
                && cell.BridgePartner is { } partner)
            {
                return [spec.Origin, partner];
            }

            return FindBridgeExit(spec.Origin, spec.Direction, BridgeDefinitionOf(spec).MaxSpan) is { } exit
                ? [spec.Origin, exit]
                : [spec.Origin];
        }

        var size = FootprintSize(spec);
        var tiles = new List<GridPosition>(size * size);
        // A Core block covers only the cells it adds: its square less the previous tier's Core, which the growth
        // rule puts at the same origin (foundation over the shard) or one cell down and right (nucleus over the
        // foundation). Fixed by the spec alone, so a plan, its site and a saved site agree.
        var previous = (Origin: default(GridPosition), Size: 0);
        if (BuildSpec.CoreTierOf(spec.Kind) is var tier and > 0)
        {
            var shift = tier >= 2 ? 1 : 0;
            previous = (new GridPosition(spec.Origin.X + shift, spec.Origin.Y + shift), Content.CoreTiers[tier - 1].Size);
        }

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var tile = new GridPosition(spec.Origin.X + x, spec.Origin.Y + y);
                if (previous.Size > 0
                    && tile.X >= previous.Origin.X && tile.X < previous.Origin.X + previous.Size
                    && tile.Y >= previous.Origin.Y && tile.Y < previous.Origin.Y + previous.Size)
                {
                    continue;
                }

                tiles.Add(tile);
            }
        }

        return tiles;
    }

    /// <summary>
    /// Whole cost of <paramref name="spec"/> (bridge = both ends): money first when &gt; 0, then
    /// materials in ordinal id order.
    /// </summary>
    public IReadOnlyList<CostEntry> CostOf(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Construction.CostOf(Content, spec);
    }

    /// <summary>
    /// Share of the cost given back when the finished <paramref name="spec"/> is taken apart, in basis
    /// points (0–10000): the game's <see cref="GameRules.RefundPercent"/> × the building's own refund
    /// percent. Each cost line then gives back <c>ceil(amount × basisPoints / 10000)</c> (rounded up once, <see cref="Construction.RefundShare"/>).
    /// </summary>
    public int RefundBasisPointsFor(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var own = spec.Kind is not null && Content.FindBuilding(spec.StructureId) is { } building
            ? building.RefundPercent
            : 100;
        return Math.Clamp(State.Rules.RefundPercent, 0, 100) * Math.Clamp(own, 0, 100);
    }

    /// <summary>
    /// True when <paramref name="spec"/> names something buildable: a known conveyor (belt specs), the
    /// structure id of its kind, for forno / assembler a recipe of that machine (or none), and a filter (if any) that is
    /// an item of the game (<see cref="FactoryContent.IsKnownItem"/>).
    /// </summary>
    public bool IsValidSpec(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Kind is not { } kind)
        {
            return Content.FindConveyor(spec.StructureId) is not null;
        }

        if (!string.Equals(BuildSpec.StructureIdFor(kind), spec.StructureId, StringComparison.Ordinal))
        {
            return false;
        }

        if (spec.FilterItemId is { } filter && !Content.IsKnownItem(filter))
        {
            return false;
        }

        if (spec.RecipeId is { } recipeId && BuildSpec.IsCrafter(kind))
        {
            return FindRecipeFor(kind, recipeId) is not null;
        }

        return true;
    }

    private RecipeDefinition? FindRecipeFor(BuildingKind kind, string recipeId)
    {
        var available = BuildSpec.StructureIdFor(kind) is { } buildingId ? Content.RecipesFor(buildingId) : [];
        return available.FirstOrDefault(r => string.Equals(r.Id, recipeId, StringComparison.Ordinal));
    }

    /// <summary>
    /// True when <paramref name="spec"/> is valid (<see cref="IsValidSpec"/>) and its cells are free
    /// (no Core, building, belt, site, wall or deep water, inside the map; a miner needs an ore it can dig or
    /// no ore at all, see <see cref="MinerTooWeak"/>). Does not check research or resources.
    /// <paramref name="reason"/> is the refusal (null when placeable).
    /// </summary>
    public bool CanPlace(BuildSpec spec, out RefusalCode? reason)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (!IsValidSpec(spec))
        {
            reason = RefusalCode.InvalidCommand;
            return false;
        }

        if (BuildSpec.IsCoreUpgrade(spec.Kind))
        {
            reason = CorePlacementRefusal(spec);
            return reason is null;
        }

        var ok = spec.Kind switch
        {
            null or BuildingKind.Junction or BuildingKind.Router or BuildingKind.Sorter or BuildingKind.SorterInverted
                or BuildingKind.OverflowGate or BuildingKind.UnderflowGate =>
                !Belts.Contains(spec.Origin) && CanOccupy(spec.Origin),
            BuildingKind.Bridge or BuildingKind.BridgeLong =>
                !Belts.Contains(spec.Origin)
                && CanOccupy(spec.Origin)
                && FindBridgeExit(spec.Origin, spec.Direction, BridgeDefinitionOf(spec).MaxSpan) is not null,
            _ => CanOccupyFootprint(spec.Origin, FootprintSize(spec))
        };
        if (ok && BuildSpec.IsMiner(spec.Kind)
            && MinerTooWeak(spec.Origin, spec.StructureId))
        {
            reason = RefusalCode.NeedsAdvancedMiner;
            return false;
        }

        if (ok && spec.Kind == BuildingKind.MarketScreen && MarketScreenRefusal(spec, countPlans: false) is { } screen)
        {
            reason = screen;
            return false;
        }

        reason = ok ? null : RefusalReason(spec);
        return ok;
    }

    /// <summary>
    /// Why a market screen cannot stand at <paramref name="spec"/> beyond its cells being free, in this order:
    /// <see cref="RefusalCode.MarketScreenAlreadyPresent"/> (a finished screen, a screen site being built and, with
    /// <paramref name="countPlans"/>, a screen plan of any drone) and <see cref="RefusalCode.MarketScreenNotTouchingCore"/>
    /// (no cell next to a Core cell edge to edge); null when it may stand there. A drone starting its own plan does not
    /// count plans (its plan is the one).
    /// </summary>
    public RefusalCode? MarketScreenRefusal(BuildSpec spec, bool countPlans)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (State.MarketScreen is not null
            || State.Sites.Any(site => site.Spec.Kind == BuildingKind.MarketScreen && !site.Deconstructing)
            || (countPlans && State.Builders.Any(b => b.Plans.Any(p => !p.Breaking && p.Spec.Kind == BuildingKind.MarketScreen))))
        {
            return RefusalCode.MarketScreenAlreadyPresent;
        }

        return MarketScreen.TouchesCore(spec.Origin, CoreTiles) ? null : RefusalCode.MarketScreenNotTouchingCore;
    }

    /// <summary>
    /// Refusal for <paramref name="spec"/> (see <see cref="RefusalReason(IEnumerable{GridPosition})"/>).
    /// A bridge whose entry is free but has no exit says why: a wall or deep water on the exit cells, when that
    /// is what blocks them; otherwise "occupied".
    /// </summary>
    public RefusalCode RefusalReason(BuildSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (BuildSpec.IsCoreUpgrade(spec.Kind))
        {
            return CorePlacementRefusal(spec) ?? RefusalCode.CoreUpgradeBlocked;
        }

        if (spec.Kind == BuildingKind.MarketScreen
            && CanOccupyFootprint(spec.Origin, MarketScreen.Size)
            && MarketScreenRefusal(spec, countPlans: false) is { } screen)
        {
            return screen;
        }

        var reason = RefusalReason(Footprint(spec));
        // Over the buildings of its family: the new block's own rule (a miner on ore its tier cannot dig).
        if (reason == RefusalCode.Occupied
            && BuildSpec.FamilyOf(spec.StructureId) >= 0
            && BuildingOver(spec, ignoring: null, checkPlans: false).Rule is { } rule)
        {
            return rule;
        }

        if (reason == RefusalCode.Occupied
            && BuildSpec.IsMiner(spec.Kind)
            && CanOccupyFootprint(spec.Origin, FootprintSize(spec))
            && MinerTooWeak(spec.Origin, spec.StructureId))
        {
            return RefusalCode.NeedsAdvancedMiner;
        }

        if (reason == RefusalCode.Occupied
            && BuildSpec.IsBridge(spec.Kind)
            && !Belts.Contains(spec.Origin)
            && CanOccupy(spec.Origin)
            && FindBridgeExit(spec.Origin, spec.Direction, BridgeDefinitionOf(spec).MaxSpan) is null)
        {
            var exits = new List<GridPosition>();
            for (var span = BeltGridCell.MinBridgeSpan; span <= BridgeDefinitionOf(spec).MaxSpan; span++)
            {
                exits.Add(spec.Origin.Step(spec.Direction, span));
            }

            var exitReason = RefusalReason(exits);
            if (exitReason is RefusalCode.Wall or RefusalCode.DeepWater)
            {
                return exitReason;
            }
        }

        return reason;
    }

    /// <summary>
    /// Places <paramref name="spec"/> now. With <paramref name="charge"/> it pays like the matching
    /// <c>TryPlace…</c> (fails, unchanged, when the wallet is short); without it nothing is paid.
    /// Returns false, changing nothing, when the spec is invalid or its cells are not. Research is not checked.
    /// </summary>
    public bool PlaceInstant(BuildSpec spec, bool charge) => PlaceInstant(spec, charge, bridgeExit: null);

    /// <summary><see cref="PlaceInstant(BuildSpec, bool)"/> with a bridge forced to end on <paramref name="bridgeExit"/>.</summary>
    internal bool PlaceInstant(BuildSpec spec, bool charge, GridPosition? bridgeExit)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (!IsValidSpec(spec))
        {
            return false;
        }

        var origin = spec.Origin;
        var dir = spec.Direction;
        switch (spec.Kind)
        {
            case null:
                return Content.FindConveyor(spec.StructureId) is { } conveyor
                    && PlaceBelt(origin, dir, conveyor, charge);
            case BuildingKind.Junction:
                return PlaceLogistics(origin, dir, JunctionDefinition, charge);
            case BuildingKind.Router:
                return PlaceLogistics(origin, dir, RouterDefinition, charge);
            case BuildingKind.Sorter:
                return PlaceLogistics(origin, dir, SorterDefinition, charge, spec.FilterItemId);
            case BuildingKind.SorterInverted:
                return PlaceLogistics(origin, dir, SorterInvertedDefinition, charge, spec.FilterItemId);
            case BuildingKind.OverflowGate:
                return PlaceLogistics(origin, dir, OverflowGateDefinition, charge);
            case BuildingKind.UnderflowGate:
                return PlaceLogistics(origin, dir, UnderflowGateDefinition, charge);
            case BuildingKind.Bridge:
            case BuildingKind.BridgeLong:
                return PlaceBridge(origin, dir, BridgeDefinitionOf(spec), charge, bridgeExit);
            case BuildingKind.Miner:
                return PlaceMiner(origin, dir, Miner.DefaultOutputItemId, Miner.BasicId, charge);
            case BuildingKind.MinerAdvanced:
                return PlaceMiner(origin, dir, Miner.DefaultOutputItemId, Miner.AdvancedId, charge);
            case BuildingKind.ImpactDrill:
                return PlaceMiner(origin, dir, Miner.DefaultOutputItemId, Miner.ImpactDrillId, charge);
            case BuildingKind.Smelter:
            case BuildingKind.Assembler:
            case BuildingKind.SmelterAdvanced:
            case BuildingKind.GraphitePress:
            case BuildingKind.Separator:
            case BuildingKind.Plasticizer:
            {
                var buildingId = BuildSpec.StructureIdFor(spec.Kind.Value)!;
                // IsValidSpec guarantees a non-null RecipeId names a recipe of this machine.
                var recipe = spec.RecipeId is { } recipeId ? FindRecipeFor(spec.Kind.Value, recipeId) : null;

                return PlaceCrafter(origin, dir, recipe, buildingId, charge);
            }
            case BuildingKind.Generator:
                return PlaceGenerator(origin, dir, Generator.BuildingId, charge);
            case BuildingKind.CombustionGenerator:
                return PlaceGenerator(origin, dir, Generator.CombustionId, charge);
            case BuildingKind.Extractor:
                return PlaceExtractor(origin, spec.FilterItemId, charge);
            case BuildingKind.PowerNode:
                return PlacePowerNode(origin, PowerNode.Tier1Id, charge);
            case BuildingKind.PowerNodeT2:
                return PlacePowerNode(origin, PowerNode.Tier2Id, charge);
            case BuildingKind.Lamp:
                return PlaceLamp(origin, charge);
            case BuildingKind.Battery:
                return PlaceBattery(origin, Battery.BuildingId, charge);
            case BuildingKind.BatteryLarge:
                return PlaceBattery(origin, Battery.LargeId, charge);
            case BuildingKind.Solar:
                return PlaceSolarPanel(origin, SolarPanel.SmallId, charge);
            case BuildingKind.SolarLarge:
                return PlaceSolarPanel(origin, SolarPanel.LargeId, charge);
            case BuildingKind.CoreFoundation:
            case BuildingKind.CoreNucleus:
                return PlaceCoreUpgrade(spec, charge);
            case BuildingKind.Container:
            case BuildingKind.Vault:
                return PlaceStorage(spec, charge);
            case BuildingKind.MarketScreen:
                return PlaceMarketScreen(origin, charge);
            default:
                return false;
        }
    }

    /// <summary>
    /// The spec of the building or belt piece on <paramref name="tile"/> (a bridge reads from its entry)
    /// and its entity id (0 for belt pieces, which have none; a powered bridge answers with its power entity, <see cref="BridgePower"/>).
    /// </summary>
    public bool TryGetSpecAt(GridPosition tile, out BuildSpec spec, out long entityId)
    {
        foreach (var m in miners)
        {
            if (m.OccupiedTiles().Contains(tile))
            {
                var kind = BuildSpec.KindFor(m.DefinitionId) ?? BuildingKind.Miner;
                spec = new BuildSpec(m.DefinitionId, kind, m.Position, m.Direction);
                entityId = m.Id;
                return true;
            }
        }

        foreach (var c in CraftMachines())
        {
            if (c.Occupies(tile))
            {
                var kind = BuildSpec.KindFor(c.DefinitionId) ?? BuildingKind.Smelter;
                spec = new BuildSpec(c.DefinitionId, kind, c.Position, c.Direction, c.Recipe.Id);
                entityId = c.Id;
                return true;
            }
        }

        foreach (var g in generators)
        {
            if (g.Occupies(tile))
            {
                var kind = g.DefinitionId == Generator.CombustionId ? BuildingKind.CombustionGenerator : BuildingKind.Generator;
                spec = new BuildSpec(g.DefinitionId, kind, g.Position, g.Direction);
                entityId = g.Id;
                return true;
            }
        }

        foreach (var e in extractors)
        {
            if (e.Occupies(tile))
            {
                spec = new BuildSpec(
                    Extractor.BuildingId, BuildingKind.Extractor, e.Position, e.Direction, FilterItemId: e.FilterItemId);
                entityId = e.Id;
                return true;
            }
        }

        foreach (var n in powerNodes)
        {
            if (n.Occupies(tile))
            {
                var kind = n.DefinitionId == PowerNode.Tier2Id ? BuildingKind.PowerNodeT2 : BuildingKind.PowerNode;
                spec = new BuildSpec(n.DefinitionId, kind, n.Position, Direction.East);
                entityId = n.Id;
                return true;
            }
        }

        foreach (var l in lamps)
        {
            if (l.Occupies(tile))
            {
                spec = new BuildSpec(Lamp.BuildingId, BuildingKind.Lamp, l.Position, Direction.East);
                entityId = l.Id;
                return true;
            }
        }

        foreach (var b in batteries)
        {
            if (b.Occupies(tile))
            {
                var kind = b.DefinitionId == Battery.LargeId ? BuildingKind.BatteryLarge : BuildingKind.Battery;
                spec = new BuildSpec(b.DefinitionId, kind, b.Position, Direction.East);
                entityId = b.Id;
                return true;
            }
        }

        foreach (var p in solarPanels)
        {
            if (p.Occupies(tile))
            {
                var kind = p.DefinitionId == SolarPanel.LargeId ? BuildingKind.SolarLarge : BuildingKind.Solar;
                spec = new BuildSpec(p.DefinitionId, kind, p.Position, Direction.East);
                entityId = p.Id;
                return true;
            }
        }

        foreach (var s in storages)
        {
            if (s.Occupies(tile))
            {
                spec = new BuildSpec(s.StructureId, s.Kind, s.Origin, Direction.East);
                entityId = s.Id;
                return true;
            }
        }

        if (State.MarketScreen is { } screen && screen.Occupies(tile))
        {
            spec = new BuildSpec(MarketScreen.BuildingId, BuildingKind.MarketScreen, screen.Position, Direction.East);
            entityId = screen.Id;
            return true;
        }

        if (Belts.TryGet(tile, out var cell))
        {
            entityId = 0;
            var id = cell.Definition.Id;
            switch (cell.Kind)
            {
                case LogisticsKind.Junction:
                    spec = new BuildSpec(id, BuildingKind.Junction, tile, cell.Direction);
                    return true;
                case LogisticsKind.Router:
                    spec = new BuildSpec(id, BuildingKind.Router, tile, cell.Direction);
                    return true;
                case LogisticsKind.Sorter:
                    spec = new BuildSpec(
                        id,
                        cell.Definition.Inverted ? BuildingKind.SorterInverted : BuildingKind.Sorter,
                        tile,
                        cell.Direction,
                        FilterItemId: cell.FilterItemId);
                    return true;
                case LogisticsKind.Gate:
                    spec = new BuildSpec(
                        id,
                        cell.Definition.Inverted ? BuildingKind.UnderflowGate : BuildingKind.OverflowGate,
                        tile,
                        cell.Direction);
                    return true;
                case LogisticsKind.Bridge when cell.BridgePartner is { } partner:
                    var entry = IsAhead(tile, cell.Direction, partner, cell.Definition.MaxSpan) ? tile : partner;
                    spec = new BuildSpec(id, BuildSpec.KindFor(id) ?? BuildingKind.Bridge, entry, cell.Direction);
                    // A powered bridge (the long one) is a power block: both ends answer with its id, for the lasers.
                    entityId = BridgePowerAt(entry)?.Id ?? 0;
                    return true;
                default:
                    spec = new BuildSpec(id, null, tile, cell.Direction);
                    return true;
            }
        }

        spec = null!;
        entityId = 0;
        return false;
    }

    /// <summary>
    /// Removes the building or belt piece on <paramref name="tile"/> now. With <paramref name="refund"/>
    /// it gives back <c>ceil(amount × </c><see cref="RefundBasisPointsFor"/><c> / 10000)</c> per cost line.
    /// </summary>
    public bool RemoveInstant(GridPosition tile, bool refund)
    {
        if (!TryGetSpecAt(tile, out var spec, out _))
        {
            return false;
        }

        var removed = spec.Kind is null or BuildingKind.Junction or BuildingKind.Router
            or BuildingKind.Sorter or BuildingKind.SorterInverted or BuildingKind.Bridge or BuildingKind.BridgeLong
            or BuildingKind.OverflowGate or BuildingKind.UnderflowGate
            ? RemoveLogisticsCell(tile)
            : TryRemoveBuildingEntity(tile, out _);
        if (!removed)
        {
            return false;
        }

        if (refund)
        {
            Refund(spec);
        }

        return true;
    }

    /// <summary>Gives back <c>ceil(amount × </c><see cref="RefundBasisPointsFor"/><c> / 10000)</c> per cost line of <paramref name="spec"/>.</summary>
    private void Refund(BuildSpec spec)
    {
        var basisPoints = RefundBasisPointsFor(spec);
        foreach (var entry in CostOf(spec))
        {
            var amount = Construction.RefundShare(entry.Amount, basisPoints);
            if (entry.ItemId is { } itemId)
            {
                State.Storage.AddClamped(itemId, amount);
            }
            else if (amount > 0)
            {
                Wallet.AddMoney(amount);
            }
        }
    }

    private int FootprintSize(BuildSpec spec) => spec.Kind switch
    {
        BuildingKind.Miner or BuildingKind.MinerAdvanced => Miner.T1Size,
        BuildingKind.ImpactDrill => Miner.ImpactDrillSize,
        BuildingKind.Smelter or BuildingKind.Assembler or BuildingKind.SmelterAdvanced or BuildingKind.GraphitePress
            or BuildingKind.Separator or BuildingKind.Plasticizer => Crafter.Size,
        BuildingKind.Generator or BuildingKind.CombustionGenerator => Generator.Size,
        BuildingKind.Extractor => Extractor.Size,
        BuildingKind.BatteryLarge => Battery.LargeSize,
        BuildingKind.PowerNodeT2 => 2,
        BuildingKind.Solar => SolarPanel.SmallSize,
        BuildingKind.SolarLarge => SolarPanel.LargeSize,
        BuildingKind.CoreFoundation or BuildingKind.CoreNucleus => Content.CoreTiers[BuildSpec.CoreTierOf(spec.Kind)].Size,
        BuildingKind.Container or BuildingKind.Vault => StorageBlock.SizeOf(spec.Kind),
        BuildingKind.MarketScreen => MarketScreen.Size,
        _ => 1
    };

    /// <summary>
    /// First free bridge end <see cref="BeltGridCell.MinBridgeSpan"/> to <paramref name="maxSpan"/> cells ahead of
    /// <paramref name="entry"/> (same rule as <see cref="BeltGrid.TryPlaceBridge"/>).
    /// </summary>
    private GridPosition? FindBridgeExit(GridPosition entry, Direction direction, int maxSpan)
    {
        for (var span = BeltGridCell.MinBridgeSpan; span <= maxSpan; span++)
        {
            var candidate = entry.Step(direction, span);
            if (!Belts.Contains(candidate) && CanOccupy(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool IsAhead(GridPosition from, Direction direction, GridPosition target, int maxSpan)
    {
        for (var span = 1; span <= maxSpan; span++)
        {
            if (from.Step(direction, span).Equals(target))
            {
                return true;
            }
        }

        return false;
    }

    private bool PlaceBelt(GridPosition position, Direction direction, ConveyorDefinition def, bool charge)
    {
        if (Belts.Cells.ContainsKey(position) || !CanOccupy(position))
        {
            return false;
        }

        if (charge && !TryChargeConveyor(def))
        {
            return false;
        }

        if (!Belts.TryPlaceFree(position, direction, def, CanOccupy))
        {
            if (charge)
            {
                RefundConveyor(def, putBack: true);
            }

            return false;
        }

        return true;
    }

    private bool PlaceLogistics(
        GridPosition position,
        Direction direction,
        ConveyorDefinition def,
        bool charge,
        string? sorterFilter = null)
    {
        if (Belts.Cells.ContainsKey(position)
            || !CanOccupy(position)
            || (charge && !TryChargeConveyor(def)))
        {
            return false;
        }

        if (!Belts.TryPlaceFree(position, direction, def, CanOccupy))
        {
            if (charge)
            {
                RefundConveyor(def, putBack: true);
            }

            return false;
        }

        if (def.Kind == LogisticsKind.Sorter
            && Belts.TryGet(position, out var cell)
            && cell.Kind == LogisticsKind.Sorter)
        {
            cell.SetFilterItem(sorterFilter);
        }

        return true;
    }

    /// <summary>
    /// Bridge of <paramref name="definition"/> from <paramref name="entry"/>; <paramref name="exit"/> forces the far end
    /// (finished sites). A powered bridge (the long one) gets its power entity on the entry (<see cref="BridgePower"/>).
    /// </summary>
    private bool PlaceBridge(
        GridPosition entry, Direction direction, ConveyorDefinition definition, bool charge, GridPosition? exit)
    {
        if (charge && !TryChargeConveyor(definition, multiplicity: 2))
        {
            return false;
        }

        Func<GridPosition, bool> canOccupy = exit is { } forced
            ? p => CanOccupy(p) && (p.Equals(entry) || p.Equals(forced))
            : CanOccupy;
        if (!Belts.TryPlaceBridge(entry, direction, definition, canOccupy))
        {
            if (charge)
            {
                RefundConveyor(definition, multiplicity: 2, putBack: true);
            }

            return false;
        }

        if (definition.IsPoweredBridge)
        {
            State.BridgePowers.Add(new BridgePower(entry, nextEntityId++));
            PowerBlocksChanged();
        }

        return true;
    }

    /// <summary>The power entity of the powered bridge whose entry is <paramref name="entry"/>, or null.</summary>
    private BridgePower? BridgePowerAt(GridPosition entry) => State.BridgePowers.Find(b => b.Entry == entry);

    /// <summary>
    /// Takes the logistics cell on <paramref name="tile"/> away (both ends of a bridge); a powered bridge's power entity
    /// goes with it, with its lasers, and the networks are recomputed.
    /// </summary>
    private bool RemoveLogisticsCell(GridPosition tile)
    {
        var partner = Belts.TryGet(tile, out var cell) ? cell.BridgePartner : null;
        if (!Belts.TryRemove(tile))
        {
            return false;
        }

        var removedPower = false;
        foreach (var end in partner is { } other ? new[] { tile, other } : [tile])
        {
            if (BridgePowerAt(end) is { } power)
            {
                State.BridgePowers.Remove(power);
                State.PowerGrid.RemoveLinksOf(power.Id);
                removedPower = true;
            }
        }

        if (removedPower)
        {
            PowerBlocksChanged();
        }

        return true;
    }

    private const string SandItemId = "sand";

    private bool PlaceMiner(
        GridPosition origin,
        Direction direction,
        string outputItemId,
        string definitionId,
        bool charge)
    {
        var size = Miner.SizeFor(definitionId);
        var covered = size * size;
        var itemId = outputItemId;
        if (Terrain is { } terrain)
        {
            if (MinerTooWeak(origin, definitionId))
            {
                return false;
            }

            // Ores harder than the miner's tier do not count: a T1 on iron + titanium digs the iron cells only.
            var majority = terrain.MajorityDeposit(origin, size, d => Content.MinerCanDig(definitionId, d));
            if (majority != DepositKind.None)
            {
                covered = terrain.CountDepositTiles(origin, size, majority);
                itemId = TerrainMap.ItemIdForDeposit(majority);
            }
            else if (terrain.CountSandTiles(origin, size) is > 0 and var sandTiles)
            {
                // No diggable deposit: the sand floor underneath is dug instead.
                covered = sandTiles;
                itemId = SandItemId;
            }
            else
            {
                covered = 0;
            }
        }

        if (!CanOccupyFootprint(origin, size) || (charge && !TryChargeBuilding(definitionId)))
        {
            return false;
        }

        buildingsVersion++;
        miners.Add(new Miner(origin, direction, covered, itemId, definitionId, nextEntityId++));
        if (definitionId is Miner.AdvancedId or Miner.ImpactDrillId)
        {
            PowerBlocksChanged();
        }
        return true;
    }

    /// <summary>
    /// True when the footprint at <paramref name="origin"/> has ore but none that <paramref name="minerId"/> can
    /// dig (a T1 on titanium only). A footprint without ore is not refused, as before, and neither is one with
    /// sand floor cells (the miner digs the sand instead).
    /// </summary>
    private bool MinerTooWeak(GridPosition origin, string minerId)
    {
        if (Terrain is not { } terrain)
        {
            return false;
        }

        var size = Miner.SizeFor(minerId);
        var anyOre = false;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var p = new GridPosition(origin.X + x, origin.Y + y);
                if (!terrain.InBounds(p) || terrain[p].Deposit == DepositKind.None)
                {
                    continue;
                }

                if (Content.MinerCanDig(minerId, terrain[p].Deposit))
                {
                    return false;
                }

                anyOre = true;
            }
        }

        return anyOre && terrain.CountSandTiles(origin, size) == 0;
    }

    private bool PlaceCrafter(
        GridPosition origin,
        Direction direction,
        RecipeDefinition? recipe,
        string buildingId,
        bool charge)
    {
        var recipes = RecipesAvailableTo(buildingId);
        // The forno and the assembler start on their classic recipe; every other machine on its first one.
        var defaultRecipeId = buildingId switch
        {
            Crafter.AssemblerBuildingId => "craft-copper-wire",
            Crafter.SmelterBuildingId => "smelt-iron",
            _ => recipes.FirstOrDefault()?.Id ?? "smelt-iron"
        };
        recipe ??= recipes.FirstOrDefault(r => r.Id == defaultRecipeId)
            ?? Content.FindRecipe(defaultRecipeId)
            ?? throw new InvalidDataException($"Ricetta {defaultRecipeId} mancante.");

        if (!CanOccupyFootprint(origin, Crafter.Size) || (charge && !TryChargeBuilding(buildingId)))
        {
            return false;
        }

        buildingsVersion++;
        var crafter = Crafter.Create(Content, origin, direction, recipe, buildingId, nextEntityId++);
        crafter.SetAvailableRecipes(recipes);
        var list = buildingId switch
        {
            Crafter.SmelterBuildingId => smelters,
            Crafter.AssemblerBuildingId => assemblers,
            _ => machines
        };
        list.Add(crafter);
        PowerBlocksChanged();
        return true;
    }

    private bool PlaceGenerator(GridPosition origin, Direction direction, string definitionId, bool charge)
    {
        if (!CanOccupyFootprint(origin, Generator.Size) || (charge && !TryChargeBuilding(definitionId)))
        {
            return false;
        }

        buildingsVersion++; // belts blend with generators
        generators.Add(new Generator(
            origin, direction, nextEntityId++, definitionId, Generator.FuelsOf(Content, definitionId)));
        PowerBlocksChanged();
        return true;
    }

    private bool PlaceExtractor(GridPosition origin, string? filterItemId, bool charge)
    {
        if (!CanOccupyFootprint(origin, Extractor.Size) || (charge && !TryChargeBuilding(Extractor.BuildingId)))
        {
            return false;
        }

        buildingsVersion++;
        extractors.Add(new Extractor(origin, filterItemId, nextEntityId++));
        return true;
    }

    private bool PlacePowerNode(GridPosition origin, string id, bool charge)
    {
        var size = id == PowerNode.Tier2Id ? 2 : 1;
        if (!CanOccupyFootprint(origin, size) || (charge && !TryChargeBuilding(id)))
        {
            return false;
        }

        var node = new PowerNode(origin, id, nextEntityId++);
        powerNodes.Add(node);
        AutoLinkNode(node);
        return true;
    }

    private bool PlaceLamp(GridPosition origin, bool charge)
    {
        if (!CanOccupyFootprint(origin, Lamp.Size) || (charge && !TryChargeBuilding(Lamp.BuildingId)))
        {
            return false;
        }

        lamps.Add(new Lamp(origin, nextEntityId++));
        PowerBlocksChanged();
        return true;
    }

    private bool PlaceBattery(GridPosition origin, string definitionId, bool charge)
    {
        if (!CanOccupyFootprint(origin, Battery.SizeFor(definitionId)) || (charge && !TryChargeBuilding(definitionId)))
        {
            return false;
        }

        batteries.Add(new Battery(origin, nextEntityId++, definitionId));
        PowerBlocksChanged();
        return true;
    }

    private bool PlaceSolarPanel(GridPosition origin, string definitionId, bool charge)
    {
        if (!CanOccupyFootprint(origin, SolarPanel.SizeFor(definitionId)) || (charge && !TryChargeBuilding(definitionId)))
        {
            return false;
        }

        solarPanels.Add(new SolarPanel(origin, definitionId, nextEntityId++));
        PowerBlocksChanged();
        return true;
    }

    /// <summary>
    /// Places the market screen (one per game) and recomputes whether it is active. Contact with the Core is checked
    /// on placing (<see cref="MarketScreenRefusal"/>), not here: a site finished after the Core changed still stands.
    /// </summary>
    private bool PlaceMarketScreen(GridPosition origin, bool charge)
    {
        if (State.MarketScreen is not null
            || !CanOccupyFootprint(origin, MarketScreen.Size)
            || (charge && !TryChargeBuilding(MarketScreen.BuildingId)))
        {
            return false;
        }

        buildingsVersion++;
        State.MarketScreen = new MarketScreen(origin, nextEntityId++);
        RefreshMarketScreen();
        return true;
    }

    /// <summary>Recomputes the power networks after a power block was placed or taken away.</summary>
    private void PowerBlocksChanged() => State.PowerGrid.Rebuild(State);

    /// <summary>
    /// Automatic lasers of a node that has just been built (spec «Rete di corrente»): first to the nodes in reach (its
    /// range or theirs), nearest first and the lower id on a tie, while both have free links; then to the power blocks
    /// in its range that are not already on its network, nearest first, while it has free links. A consumer already on
    /// a network with a generator or a battery gets no laser: it has power. A generator or a battery does (one per
    /// network: once linked, the rest of that network is on the node's own).
    /// </summary>
    public void AutoLinkNode(PowerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var grid = State.PowerGrid;
        grid.Rebuild(State);
        var range = PowerGrid.RangeOf(Content, node);
        var maxLinks = PowerGrid.MaxLinksOf(Content, node);
        var others = PowerGrid.Blocks(State)
            .Where(b => b.Id != node.Id)
            .Select(b => (Block: b, Gap: PowerGrid.EdgeGapSquared(node.Position, node.Size, b.Origin, b.Size)))
            .OrderBy(c => c.Gap)
            .ThenBy(c => c.Block.Id)
            .ToList();

        foreach (var (block, _) in others)
        {
            if (grid.LinksOf(node.Id) >= maxLinks)
            {
                break;
            }

            if (block.Kind != PowerBlockKind.Node || powerNodes.Find(n => n.Id == block.Id) is not { } other)
            {
                continue;
            }

            var reaches = PowerGrid.Reaches(node, range, block)
                || PowerGrid.Reaches(other, PowerGrid.RangeOf(Content, other), NodeBlock(node));
            if (reaches && grid.LinksOf(other.Id) < PowerGrid.MaxLinksOf(Content, other))
            {
                grid.AddLink(node.Id, other.Id);
            }
        }

        grid.Rebuild(State);
        foreach (var (block, _) in others)
        {
            if (grid.LinksOf(node.Id) >= maxLinks)
            {
                return;
            }

            if (block.Kind == PowerBlockKind.Node || !PowerGrid.Reaches(node, range, block))
            {
                continue;
            }

            var target = grid.NetworkOf(block.Id);
            if (target is null
                || ReferenceEquals(target, grid.NetworkOf(node.Id))
                || (block.Kind == PowerBlockKind.Consumer && grid.HasSource(target)))
            {
                continue;
            }

            grid.AddLink(node.Id, block.Id);
            grid.Rebuild(State);
        }
    }

    /// <summary>
    /// The "link/unlink" command: takes away the laser from <paramref name="fromNodeId"/> to <paramref name="toEntityId"/>
    /// when it is there, otherwise adds it. Null when done, else the refusal (nothing changes).
    /// </summary>
    public Refusal? TogglePowerLink(long fromNodeId, long toEntityId)
    {
        var from = powerNodes.Find(n => n.Id == fromNodeId);
        if (from is null)
        {
            return RefusalCode.InvalidCommand;
        }

        if (toEntityId == fromNodeId)
        {
            return RefusalCode.PowerLinkSameBlock;
        }

        if (PowerGrid.FindBlock(State, toEntityId) is not { } to)
        {
            return RefusalCode.PowerLinkNotPowerBlock;
        }

        var grid = State.PowerGrid;
        if (grid.HasLink(fromNodeId, toEntityId))
        {
            grid.RemoveLink(fromNodeId, toEntityId);
            grid.Rebuild(State);
            return null;
        }

        var toNode = to.Kind == PowerBlockKind.Node ? powerNodes.Find(n => n.Id == toEntityId) : null;
        if (!LinkReaches(from, to))
        {
            return RefusalCode.PowerLinkOutOfRange;
        }

        if (grid.LinksOf(fromNodeId) >= PowerGrid.MaxLinksOf(Content, from)
            || (toNode is not null && grid.LinksOf(toNode.Id) >= PowerGrid.MaxLinksOf(Content, toNode)))
        {
            return RefusalCode.PowerLinkNoFreeSlots;
        }

        grid.AddLink(fromNodeId, toEntityId);
        grid.Rebuild(State);
        return null;
    }

    /// <summary>
    /// True when a laser from <paramref name="from"/> reaches <paramref name="to"/>: within the node's range, or, for
    /// another node, within that node's range.
    /// </summary>
    private bool LinkReaches(PowerNode from, PowerBlock to)
    {
        var toNode = to.Kind == PowerBlockKind.Node ? powerNodes.Find(n => n.Id == to.Id) : null;
        return PowerGrid.Reaches(from, PowerGrid.RangeOf(Content, from), to)
            || (toNode is not null && PowerGrid.Reaches(toNode, PowerGrid.RangeOf(Content, toNode), NodeBlock(from)));
    }

    private static PowerBlock NodeBlock(PowerNode node) => new(node.Id, node.Position, node.Size, PowerBlockKind.Node);

    /// <summary>
    /// Places a container or vault and recomputes the links: touching the Core it adds its space to every item's
    /// maximum, elsewhere it keeps its own contents.
    /// </summary>
    private bool PlaceStorage(BuildSpec spec, bool charge)
    {
        var size = StorageBlock.SizeOf(spec.Kind);
        if (!CanOccupyFootprint(spec.Origin, size) || (charge && !TryChargeBuilding(spec.StructureId)))
        {
            return false;
        }

        buildingsVersion++; // belts blend with storage blocks
        storages.Add(NewStorage(spec.Kind!.Value, spec.Origin, nextEntityId++));
        State.Storage.RecomputeLinks();
        return true;
    }

    /// <summary>
    /// A storage block of <paramref name="kind"/> with the capacity of its structure in the content and the game's research
    /// (its storage upgrade raises the standalone capacity).
    /// </summary>
    private StorageBlock NewStorage(BuildingKind kind, GridPosition origin, long id)
    {
        var structureId = BuildSpec.StructureIdFor(kind)!;
        var capacity = Content.FindStructure(structureId)?.ItemCapacity
            ?? throw new InvalidDataException($"content.json: struttura {structureId} mancante.");
        return new StorageBlock(id, kind, origin, StorageBlock.SizeOf(kind), capacity, Research);
    }

    /// <summary>
    /// Removes the building on <paramref name="tile"/> without refund; returns its definition id. Its lasers go with
    /// it and the power networks are recomputed.
    /// </summary>
    private bool TryRemoveBuildingEntity(GridPosition tile, out string buildingId)
    {
        if (!TryRemoveBuildingEntityOnly(tile, out buildingId, out var entityId))
        {
            return false;
        }

        State.PowerGrid.RemoveLinksOf(entityId);
        PowerBlocksChanged();
        return true;
    }

    private bool TryRemoveBuildingEntityOnly(GridPosition tile, out string buildingId, out long entityId)
    {
        buildingsVersion++; // over-invalidating on a miss is harmless
        entityId = 0;
        for (var i = miners.Count - 1; i >= 0; i--)
        {
            if (miners[i].OccupiedTiles().Contains(tile))
            {
                entityId = miners[i].Id;
                buildingId = miners[i].DefinitionId;
                miners.RemoveAt(i);
                return true;
            }
        }

        for (var i = smelters.Count - 1; i >= 0; i--)
        {
            if (smelters[i].Occupies(tile))
            {
                entityId = smelters[i].Id;
                buildingId = Crafter.SmelterBuildingId;
                smelters.RemoveAt(i);
                return true;
            }
        }

        for (var i = assemblers.Count - 1; i >= 0; i--)
        {
            if (assemblers[i].Occupies(tile))
            {
                entityId = assemblers[i].Id;
                buildingId = Crafter.AssemblerBuildingId;
                assemblers.RemoveAt(i);
                return true;
            }
        }

        for (var i = machines.Count - 1; i >= 0; i--)
        {
            if (machines[i].Occupies(tile))
            {
                entityId = machines[i].Id;
                buildingId = machines[i].DefinitionId;
                machines.RemoveAt(i);
                return true;
            }
        }

        for (var i = generators.Count - 1; i >= 0; i--)
        {
            if (generators[i].Occupies(tile))
            {
                entityId = generators[i].Id;
                buildingId = generators[i].DefinitionId;
                generators.RemoveAt(i);
                return true;
            }
        }

        for (var i = extractors.Count - 1; i >= 0; i--)
        {
            if (extractors[i].Occupies(tile))
            {
                entityId = extractors[i].Id;
                buildingId = Extractor.BuildingId;
                extractors.RemoveAt(i);
                return true;
            }
        }

        for (var i = powerNodes.Count - 1; i >= 0; i--)
        {
            if (powerNodes[i].Occupies(tile))
            {
                entityId = powerNodes[i].Id;
                buildingId = powerNodes[i].DefinitionId;
                powerNodes.RemoveAt(i);
                return true;
            }
        }

        for (var i = lamps.Count - 1; i >= 0; i--)
        {
            if (lamps[i].Occupies(tile))
            {
                entityId = lamps[i].Id;
                buildingId = Lamp.BuildingId;
                lamps.RemoveAt(i);
                return true;
            }
        }

        for (var i = batteries.Count - 1; i >= 0; i--)
        {
            if (batteries[i].Occupies(tile))
            {
                entityId = batteries[i].Id;
                buildingId = batteries[i].DefinitionId;
                batteries.RemoveAt(i);
                return true;
            }
        }

        for (var i = solarPanels.Count - 1; i >= 0; i--)
        {
            if (solarPanels[i].Occupies(tile))
            {
                entityId = solarPanels[i].Id;
                buildingId = solarPanels[i].DefinitionId;
                solarPanels.RemoveAt(i);
                return true;
            }
        }

        for (var i = storages.Count - 1; i >= 0; i--)
        {
            if (storages[i].Occupies(tile))
            {
                // Its contents are lost; a linked block takes its space away from the Core (the stock stays).
                entityId = storages[i].Id;
                buildingId = storages[i].StructureId;
                storages.RemoveAt(i);
                State.Storage.RecomputeLinks();
                return true;
            }
        }

        if (State.MarketScreen is { } screen && screen.Occupies(tile))
        {
            entityId = screen.Id;
            buildingId = MarketScreen.BuildingId;
            State.MarketScreen = null;
            RefreshMarketScreen();
            return true;
        }

        buildingId = "";
        return false;
    }

    private IEnumerable<Crafter> CraftMachines() => State.CraftMachines();

    /// <summary>Advances the simulation by exactly one fixed tick (<see cref="SimulationClock.TickSeconds"/>).</summary>
    public void Step() => Simulation.Step(State);

    /// <summary>
    /// Direct building→building (or building→core) when footprints touch (Raylib parity).
    /// Prefer over belts for compact layouts.
    /// </summary>
    public bool TryDeliverAdjacent(
        GridPosition origin,
        int size,
        string itemId,
        Crafter? excludeCrafter = null) =>
        State.TryDeliverAdjacent(origin, size, itemId, excludeCrafter);

    /// <summary>Guard for demo/seed layouts: throws if a scripted placement fails.</summary>
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Demo seed fallito: {message}");
        }
    }
}
