namespace TIndustry.Shared;

/// <summary>
/// A player's request to change the game. Queued by <see cref="SimHost.Submit"/>, validated and
/// applied at the start of tick <see cref="Tick"/>; the outcome comes back as an event.
/// </summary>
public abstract record SimCommand(int PlayerId)
{
    /// <summary>Tick at whose start the command is applied (0 = "next tick", set on submit).</summary>
    public long Tick { get; init; }
}

/// <summary>
/// Buildings and logistics pieces placed by <see cref="PlaceBuilding"/> (belts use <see cref="PlaceBelt"/>).
/// <see cref="CoreFoundation"/> and <see cref="CoreNucleus"/> upgrade the Core: they are placed only over it, at
/// <see cref="Factory.CoreUpgradeSpec"/>.
/// </summary>
public enum BuildingKind
{
    Junction,
    Router,
    Sorter,
    Bridge,
    Miner,
    MinerAdvanced,
    Smelter,
    Assembler,
    Generator,
    Extractor,
    PowerNode,
    PowerNodeT2,
    Lamp,
    CoreFoundation,
    CoreNucleus,
    Container,
    Vault,
    Battery,
    SorterInverted,
    MarketScreen,
    SmelterAdvanced,
    GraphitePress,
    Separator,
    Plasticizer,
    ImpactDrill,
    OverflowGate,
    UnderflowGate,
    BridgeLong,
    Solar,
    SolarLarge,
    CombustionGenerator,
    BatteryLarge
}

/// <summary>
/// Replaces <see cref="Factory.TryPlaceBelt"/>. <paramref name="Crossing"/>: the belt is part of a dragged line, so
/// over a plain belt perpendicular to it a junction takes the belt's place (<see cref="Factory.BeltCrossingAt"/>).
/// </summary>
public sealed record PlaceBelt(
    int PlayerId,
    GridPosition Position,
    Direction Direction,
    string ConveyorId,
    bool Crossing = false) : SimCommand(PlayerId);

/// <summary>
/// Replaces the <c>TryPlace…</c> methods for junction, router, sorters, bridge, miners, forno,
/// assembler, generator, extractor and power nodes. <paramref name="RecipeId"/> applies to forno /
/// assembler (null = today's default recipe); <paramref name="FilterItemId"/> to the sorters / extractor (null = no
/// filter on a sorter; an unknown item is refused).
/// </summary>
public sealed record PlaceBuilding(
    int PlayerId,
    BuildingKind Kind,
    GridPosition Origin,
    Direction Direction,
    string? RecipeId = null,
    string? FilterItemId = null) : SimCommand(PlayerId);

/// <summary>
/// Takes away what stands on <paramref name="Tile"/> (see <see cref="SimHost"/> for the order). A single
/// right-click toggles: a second Remove on a block marked for dismantling takes the mark off. With
/// <paramref name="OnlyMark"/> (the removal rectangle, <see cref="RemovalArea"/>) it only marks or cancels build plans and sites and
/// never takes a dismantling mark off, so overlapping rectangles keep all their marks.
/// </summary>
public sealed record Remove(int PlayerId, GridPosition Tile, bool OnlyMark = false) : SimCommand(PlayerId);

/// <summary>Replaces <see cref="Factory.TryUnlockStructure"/>.</summary>
public sealed record UnlockStructure(int PlayerId, string StructureId) : SimCommand(PlayerId);

/// <summary>Replaces <see cref="Factory.TrySellFromWallet"/>.</summary>
public sealed record Sell(int PlayerId, string ItemId, int Amount) : SimCommand(PlayerId);

/// <summary>Sells the whole stock of one item at the price of the moment ("Vendi tutto").</summary>
public sealed record SellAll(int PlayerId, string ItemId) : SimCommand(PlayerId);

/// <summary>Turns auto-sell on or off for one market item (refused for an item outside the market).</summary>
public sealed record SetAutoSell(int PlayerId, string ItemId, bool Enabled) : SimCommand(PlayerId);

/// <summary>Turns "only when the Core is full" on or off for the auto-sell of one market item (refused for an item outside the market).</summary>
public sealed record SetAutoSellWhenFull(int PlayerId, string ItemId, bool Enabled) : SimCommand(PlayerId);

/// <summary>
/// Sets the filter of the block on <paramref name="Tile"/> (a sorter, an inverted sorter or an extractor), the player's choice in
/// the filter panel; <paramref name="ItemId"/> null = no filter. Refused (<see cref="RefusalCode.InvalidCommand"/>) on
/// a block without a filter, an empty tile or an item the game does not know (<see cref="FactoryContent.IsKnownItem"/>).
/// </summary>
public sealed record SetBlockFilter(int PlayerId, GridPosition Tile, string? ItemId) : SimCommand(PlayerId);

/// <summary>
/// Adds the laser from the power node <paramref name="FromNodeId"/> to the power block <paramref name="ToEntityId"/>,
/// or takes it away when it is there (spec «Rete di corrente»). Refused with <see cref="RefusalCode.PowerLinkOutOfRange"/>,
/// <see cref="RefusalCode.PowerLinkNoFreeSlots"/>, <see cref="RefusalCode.PowerLinkNotPowerBlock"/> or
/// <see cref="RefusalCode.PowerLinkSameBlock"/>; <see cref="RefusalCode.InvalidCommand"/> when the first id is not a node.
/// </summary>
public sealed record TogglePowerLink(int PlayerId, long FromNodeId, long ToEntityId) : SimCommand(PlayerId);

/// <summary>
/// Sets the held input direction of <paramref name="PlayerId"/>'s drone (WASD): each of <paramref name="Dx"/> and
/// <paramref name="Dy"/> is −1, 0 or 1, kept until the next command; the diagonal is normalized. Other values, or a
/// player without a drone, are refused with <see cref="RefusalCode.InvalidCommand"/>.
/// </summary>
public sealed record SetDroneInput(int PlayerId, int Dx, int Dy) : SimCommand(PlayerId);

/// <summary>
/// Points <paramref name="PlayerId"/>'s drone at the deposit on <paramref name="Tile"/> to mine it by hand (spec «Scavo a
/// mano»), or stops mining when <paramref name="Tile"/> is null. Refused with <see cref="RefusalCode.MiningNoDeposit"/>
/// (no deposit, or outside the map), <see cref="RefusalCode.MiningNotMineable"/> (an ore the drone's tier cannot dig),
/// <see cref="RefusalCode.MiningOutOfRange"/> (farther than the build range), <see cref="RefusalCode.MiningCovered"/> (the
/// Core, a building, a belt or a site stands on it), <see cref="RefusalCode.MiningHoldOtherItem"/> (the hold carries
/// another item) or <see cref="RefusalCode.MiningHoldFull"/> (the hold is full and cannot unload now);
/// <see cref="RefusalCode.InvalidCommand"/> for a player without a drone.
/// </summary>
public sealed record SetMining(int PlayerId, GridPosition? Tile) : SimCommand(PlayerId);

/// <summary>
/// Why <see cref="SimHost"/> refused a command (<see cref="SimHost.CommandRejected"/>) or the drone dropped a plan
/// (<see cref="PlanDropped"/>). The simulation has no language: the client turns each code into its own text.
/// </summary>
public enum RefusalCode
{
    /// <summary>
    /// Malformed command (unknown id, non-positive amount, a filter on a block without one or with an unknown item):
    /// the client never sends one.
    /// </summary>
    InvalidCommand,

    /// <summary>Not enough money or materials; <see cref="Refusal.MissingMoney"/> and <see cref="Refusal.MissingItems"/> say how much.</summary>
    InsufficientResources,

    /// <summary>Placement on a CORE tile.</summary>
    OnCore,

    /// <summary>Placement on an occupied cell, outside the map or on another player's plan.</summary>
    Occupied,

    /// <summary>Placement on a cell with a wall (<see cref="TerrainTile.Wall"/>).</summary>
    Wall,

    /// <summary>Placement on deep water (<see cref="FloorKind.DeepWater"/>); bridges span it.</summary>
    DeepWater,

    /// <summary>
    /// A T1 miner on cells whose only ore is harder than its tier (titanium): Mindustry refuses a drill that cannot dig
    /// what lies under it.
    /// </summary>
    NeedsAdvancedMiner,

    /// <summary>The structure (<see cref="Refusal.StructureId"/>) is not researched yet.</summary>
    Locked,

    /// <summary><see cref="PlanDropped"/>: the structure was locked when the drone reached the plan.</summary>
    LockedByResearch,

    /// <summary>Research: already unlocked.</summary>
    AlreadyUnlocked,

    /// <summary>Research: prerequisites missing.</summary>
    MissingPrerequisites,

    /// <summary>Research: cannot pay the unlock.</summary>
    UnlockUnaffordable,

    /// <summary>Market: sale failed (not enough stock).</summary>
    SellFailed,

    /// <summary>Remove on an empty tile (the client shows nothing).</summary>
    NothingToRemove,

    /// <summary>Market: "sell all" is locked after a missed jackpot attempt; <see cref="Refusal.WaitSeconds"/> is the wait left.</summary>
    SellAllCooldown,

    /// <summary>Core upgrade: the next tier (<see cref="Refusal.StructureId"/>) is not researched yet.</summary>
    CoreUpgradeLocked,

    /// <summary>Core upgrade: one is already planned or being built (one at a time).</summary>
    CoreUpgradeInProgress,

    /// <summary>
    /// Core upgrade: a new cell is taken (building, belt, site, plan) or not buildable (wall, deep water), or the
    /// block is not where the growth rule puts it (<see cref="Factory.CoreUpgradeSpec"/>).
    /// </summary>
    CoreUpgradeBlocked,

    /// <summary>Core upgrade: a new cell is outside the map.</summary>
    CoreUpgradeOutOfMap,

    /// <summary>Core upgrade: the Core is already at the last tier (nucleus).</summary>
    CoreMaxTier,

    /// <summary>Power laser: the block is farther than the node's range (between two nodes, than both ranges).</summary>
    PowerLinkOutOfRange,

    /// <summary>Power laser: the node (or the other node) has no free link left.</summary>
    PowerLinkNoFreeSlots,

    /// <summary>Power laser: the target is not a power block (or does not exist, or is still being built).</summary>
    PowerLinkNotPowerBlock,

    /// <summary>Power laser: from a node to itself.</summary>
    PowerLinkSameBlock,

    /// <summary>Hand mining: the cell has no deposit (or is outside the map).</summary>
    MiningNoDeposit,

    /// <summary>Hand mining: the drone of this Core tier cannot dig this ore (titanium needs the gamma).</summary>
    MiningNotMineable,

    /// <summary>Hand mining: the cell is farther from the drone than its build range.</summary>
    MiningOutOfRange,

    /// <summary>Hand mining: the hold carries another item (one kind at a time); it empties within 6 cells of the Core.</summary>
    MiningHoldOtherItem,

    /// <summary>Hand mining: the Core, a building, a belt or a construction site stands on the deposit.</summary>
    MiningCovered,

    /// <summary>Hand mining: the hold is full and the drone cannot unload it now (too far from the Core, or the Core is full).</summary>
    MiningHoldFull,

    /// <summary>Market screen: none of its cells touches a Core cell edge to edge.</summary>
    MarketScreenNotTouchingCore,

    /// <summary>Market screen: there is already one (finished, being built or planned): one per game.</summary>
    MarketScreenAlreadyPresent,

    /// <summary>
    /// Research, in the campaign: the node (<see cref="Refusal.StructureId"/>) is the reward of a chapter
    /// (<see cref="StructureDefinition.CampaignReward"/>), given when the chapter closes and never sold.
    /// </summary>
    CampaignRewardOnly,

    /// <summary>Research: a level-1 upgrade whose level 2 is already unlocked (the level 2 replaces it).</summary>
    UpgradeSuperseded
}

/// <summary>Shape of a dragged belt line, for the auto-junction (<see cref="Factory.BeltCrossingAt"/>).</summary>
public static class BeltLine
{
    /// <summary>
    /// True when <paramref name="cell"/> lies inside a straight dragged line facing <paramref name="direction"/>: the
    /// line came from the cell behind it and goes on to the cell ahead (Mindustry plans on both sides of a crossing).
    /// The press cell (no <paramref name="previous"/>) and the last cell of a drag (no <paramref name="next"/>) never are.
    /// </summary>
    public static bool IsInterior(GridPosition? previous, GridPosition cell, GridPosition? next, Direction direction) =>
        previous == cell.Step(DirectionMath.Opposite(direction)) && next == cell.Step(direction);

    /// <summary>
    /// True when a dragged belt facing <paramref name="direction"/> on <paramref name="cell"/> would cross a plain belt
    /// perpendicular to it. <see cref="PlacementLine"/> makes it a crossing only when the line also goes on past it
    /// (<see cref="IsInterior"/>).
    /// </summary>
    public static bool MayCross(IGameView view, GridPosition cell, Direction direction) =>
        view.Belts.TryGetValue(cell, out var belt)
        && belt.Kind == LogisticsKind.Belt
        && belt.Direction != direction
        && belt.Direction != DirectionMath.Opposite(direction);
}

/// <summary>What a dragged belt does on a cell (<see cref="Factory.BeltCrossingAt"/>).</summary>
public enum BeltCrossing
{
    /// <summary>No crossing (or the junction is not researched): the belt is placed (or refused) as usual.</summary>
    None,

    /// <summary>A junction replaces the perpendicular belt.</summary>
    Junction
}

/// <summary>
/// What a 1×1 logistics block placed over another does (<see cref="IGameView.BeltOverBeltAt"/>): belts of every tier,
/// the armored and the stack conveyor, junction, router, both sorters and both gates; never a bridge. Also what a building
/// of a family (miners, smelters, generators, batteries) does over the buildings of its family inside its footprint.
/// </summary>
public enum BeltOverBelt
{
    /// <summary>Not a replacement (a 1×1 logistics block over a free one, a building over its family): placed (or refused) as usual.</summary>
    None,

    /// <summary>The same block in the same direction, or one without a direction (a building on its own origin): nothing to do, silently.</summary>
    Same,

    /// <summary>The same belt or stack conveyor, another direction: it turns in place, at once and free, keeping its items.</summary>
    Rotate,

    /// <summary>Another block: it replaces the old ones, paying the difference (at once with instant build, else a site).</summary>
    Replace
}

/// <summary>
/// A refusal: its <paramref name="Code"/> and the arguments the client needs to explain it. <paramref name="StructureId"/>
/// names the structure of <see cref="RefusalCode.Locked"/> and <see cref="RefusalCode.InsufficientResources"/>;
/// <paramref name="MissingMoney"/> and <paramref name="MissingItems"/> are the shortfall of
/// <see cref="RefusalCode.InsufficientResources"/> (both empty when it is unknown).
/// </summary>
public sealed record Refusal(
    RefusalCode Code,
    string? StructureId = null,
    int MissingMoney = 0,
    IReadOnlyList<ResourceAmount>? MissingItems = null,
    int WaitSeconds = 0)
{
    public static implicit operator Refusal(RefusalCode code) => new(code);

    // Value equality on the missing items too (a record compares the list by reference).
    public bool Equals(Refusal? other) =>
        other is not null
        && Code == other.Code
        && StructureId == other.StructureId
        && MissingMoney == other.MissingMoney
        && WaitSeconds == other.WaitSeconds
        && (MissingItems ?? []).SequenceEqual(other.MissingItems ?? []);

    public override int GetHashCode() => HashCode.Combine(Code, StructureId, MissingMoney);
}
