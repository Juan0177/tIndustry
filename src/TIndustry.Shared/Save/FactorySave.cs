using System.Text.Json;
using System.Text.Json.Serialization;

namespace TIndustry.Shared;

/// <summary>
/// Full game state as stored in the canonical snapshot (see <see cref="Snapshot"/>). Version 23: a replacement site
/// remembers a list of replaced blocks, each with its state (<see cref="SiteSaveDto.Replaced"/>: every 1×1 logistics block
/// replaces another, a sorter's filter and turns, a router's state and a stack conveyor's packs come back when it is
/// cancelled; a building replaces the buildings of its family inside its footprint, with a smelter's buffers, a
/// generator's fuels and a battery's charge); since 22 the stack conveyor's
/// packs (<see cref="ItemSaveDto.Count"/>), the wait of the pack being formed (<see cref="BeltSaveDto.StackWaitTicks"/>),
/// the long bridge's power (<see cref="BeltSaveDto.PowerId"/>), the solar panels (<see cref="SolarPanels"/>), the
/// combustion generator (<see cref="GeneratorSaveDto.DefinitionId"/>, its pieces per fuel in
/// <see cref="GeneratorSaveDto.Fuels"/>) and the large battery (<see cref="BatterySaveDto.DefinitionId"/>);
/// since 21 the machines of the
/// wider research (<see cref="Machines"/>: advanced smelter, graphite press, separator, plasticizer, each with its
/// <see cref="CraftSaveDto.DefinitionId"/>), the impact drill among the <see cref="Miners"/> (by its
/// <see cref="MinerSaveDto.DefinitionId"/>) and each miner's covered cells (<see cref="MinerSaveDto.CoveredDepositTiles"/>);
/// since 20 the stock-exchange
/// screen (<see cref="MarketScreen"/>: cell, watched item and last "sell all" shown); since 19 the drone flown by its
/// player (<see cref="BuilderSaveDto"/>: held input, hand-mining cell and progress, hold); since 18 the Mindustry-style logistics (junction queues, router item and turn, sorter turns and optional filter,
/// extractor accumulator and turns); since 17 the power network's
/// lasers (<see cref="PowerLinks"/>) and each battery's charge (<see cref="BatterySaveDto.Charge"/>), with no shared
/// power buffer any more; since 16 the world's time
/// (<see cref="GameRulesSaveDto.DayNight"/>, <see cref="FirstBuildTick"/>, <see cref="FirstAttackRaised"/>); since 15 the
/// Core grows by tiers (<see cref="CoreTier"/>, <see cref="CoreStartX"/>/<see cref="CoreStartY"/>), containers and vaults
/// (<see cref="Storages"/>) and the market with the auto-sell rate (<see cref="Market"/>). Older versions are not read
/// (the game is not out yet): they get <see cref="SaveLoadError.OlderVersion"/>.
/// </summary>
public sealed class FactorySaveData
{
    public const int CurrentVersion = 23;

    /// <summary>Oldest version still read: only the current one.</summary>
    public const int MinReadableVersion = 23;

    /// <summary><see cref="Generator"/> of a campaign map file (<see cref="MapId"/> names it).</summary>
    public const string CampaignGenerator = "campagna";

    public int Version { get; set; } = CurrentVersion;
    public long NextItemId { get; set; } = 1;
    /// <summary>Next stable building id.</summary>
    public long NextEntityId { get; set; }
    /// <summary>Fixed simulation ticks elapsed.</summary>
    public long CurrentTick { get; set; }

    /// <summary>Tick of the first block placed, when the world's time starts (<see cref="GameState.FirstBuildTick"/>); null before.</summary>
    public long? FirstBuildTick { get; set; }

    /// <summary>The first attack was raised (<see cref="GameState.FirstAttackRaised"/>): written only when true.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FirstAttackRaised { get; set; }
    public long CoreDeliveredItems { get; set; }
    /// <summary>Top-left cell of the Core.</summary>
    public int CoreX { get; set; }
    public int CoreY { get; set; }
    /// <summary>Edge of the Core: must be the size of <see cref="CoreTier"/>, or the save is unreadable.</summary>
    public int CoreSize { get; set; }
    /// <summary>Core tier (index in <see cref="FactoryContent.CoreTiers"/>: 0 shard, 1 foundation, 2 nucleus).</summary>
    public int CoreTier { get; set; }
    /// <summary>
    /// Top-left cell of the Core the game started with (<see cref="GameState.CoreStart"/>): the terrain generators made
    /// the map around it, so the terrain is regenerated from it whatever the Core has grown into.
    /// </summary>
    public int CoreStartX { get; set; }
    public int CoreStartY { get; set; }
    public int Money { get; set; }
    public Dictionary<string, int> Materials { get; set; } = new(StringComparer.Ordinal);
    public List<string> UnlockedStructures { get; set; } = [];
    public int StartingMoney { get; set; }
    public int SaleIncome { get; set; }
    public Dictionary<string, int> SoldByItem { get; set; } = new(StringComparer.Ordinal);
    public string? ActiveCampaignLevelId { get; set; }
    /// <summary>The market (prices, phases, random stream, history, auto-sell); a save without it is unreadable.</summary>
    public MarketSaveDto? Market { get; set; }
    /// <summary>Terrain seed (0 = no terrain).</summary>
    public int Seed { get; set; }
    public int MapWidth { get; set; }
    public int MapHeight { get; set; }

    /// <summary>
    /// Terrain generator: <c>"classico"</c>, <c>"biomi-1"</c> (also called <c>"biomi"</c>)
    /// (regenerated with <see cref="MapGenSettings.Normal"/> of <see cref="MapSize"/> and <see cref="Seed"/>) or
    /// <c>"campagna"</c> (the map file <see cref="MapId"/>).
    /// </summary>
    public string Generator { get; set; } = ClassicTerrainGenerator.Name;

    /// <summary>Edge of a <c>"biomi-1"</c> map; 0 for the other generators.</summary>
    public int MapSize { get; set; }

    /// <summary>
    /// <see cref="TerrainMap.TerrainHash"/> of the terrain when saved. A terrain regenerated from a generator
    /// must match it, or the load fails; null when there is no terrain.
    /// </summary>
    public ulong? TerrainHash { get; set; }

    /// <summary>Campaign map id (<c>data/maps/&lt;id&gt;.png</c>) of a <c>"campagna"</c> map; null otherwise.</summary>
    public string? MapId { get; set; }

    public List<MinerSaveDto> Miners { get; set; } = [];
    public List<CraftSaveDto> Smelters { get; set; } = [];
    public List<CraftSaveDto> Assemblers { get; set; } = [];
    /// <summary>
    /// Craft machines other than the forno and the assembler (<see cref="Factory.Machines"/>), in id order, each with
    /// its <see cref="CraftSaveDto.DefinitionId"/>: null when there are none. A definition that is not such a machine
    /// makes the save unreadable.
    /// </summary>
    public List<CraftSaveDto>? Machines { get; set; }
    public List<GeneratorSaveDto> Generators { get; set; } = [];
    public List<ExtractorSaveDto> Extractors { get; set; } = [];
    public List<PowerNodeSaveDto> PowerNodes { get; set; } = [];
    /// <summary>Lamps: null when there are none.</summary>
    public List<LampSaveDto>? Lamps { get; set; }
    /// <summary>Batteries: null when there are none.</summary>
    public List<BatterySaveDto>? Batteries { get; set; }
    /// <summary>
    /// Solar panels (small and large, by <see cref="SolarPanelSaveDto.DefinitionId"/>), in id order: null when there are
    /// none. Another definition makes the save unreadable.
    /// </summary>
    public List<SolarPanelSaveDto>? SolarPanels { get; set; }
    /// <summary>
    /// Lasers of the power network as entity id pairs (<c>A &lt; B</c>, ordered by A then B, like
    /// <see cref="PowerGrid.Links"/>): null when there are none. Each must join two power blocks of this save, at least
    /// one of them a node, once; otherwise the save is unreadable.
    /// </summary>
    public List<PowerLinkSaveDto>? PowerLinks { get; set; }
    /// <summary>Containers and vaults, in id order: null when there are none.</summary>
    public List<StorageSaveDto>? Storages { get; set; }
    /// <summary>The finished market screen: null when there is none.</summary>
    public MarketScreenSaveDto? MarketScreen { get; set; }
    public List<BeltSaveDto> Belts { get; set; } = [];
    public GameRulesSaveDto Rules { get; set; } = new();
    /// <summary>Construction drones, in id order.</summary>
    public List<BuilderSaveDto> Builders { get; set; } = [];
    /// <summary>Construction and deconstruction sites, in id order.</summary>
    public List<SiteSaveDto> Sites { get; set; } = [];
}

public sealed class GameRulesSaveDto
{
    public int RefundPercent { get; set; } = 100;
    public bool InstantBuild { get; set; }
    /// <summary>World's time: the <see cref="DayNightMode"/> name; an absent key reads as <c>Cycle</c>; an explicit null or an unknown name makes the save unreadable.</summary>
    public string? DayNight { get; set; } = nameof(DayNightMode.Cycle);
}

public sealed class LampSaveDto
{
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>
/// The market screen: id, top-left cell, watched item and last "sell all" shown (whether it is active is recomputed from
/// the Core). An item the market does not know makes the save unreadable.
/// </summary>
public sealed class MarketScreenSaveDto
{
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary><see cref="Shared.MarketScreen.WatchedItemId"/>: null when none is chosen.</summary>
    public string? WatchedItemId { get; set; }
    /// <summary><see cref="Shared.MarketScreen.LastResult"/>: null before the first "sell all" with the screen active.</summary>
    public ScreenSaleResultSaveDto? LastResult { get; set; }
}

/// <summary>A <see cref="ScreenSaleResult"/>: <see cref="Led"/> is the <see cref="ScreenLed"/> name; an unknown one makes the save unreadable.</summary>
public sealed class ScreenSaleResultSaveDto
{
    public string ItemId { get; set; } = "";
    public long Income { get; set; }
    public string Led { get; set; } = nameof(ScreenLed.Blue);
    public bool Jackpot { get; set; }
    public long Tick { get; set; }
}

public sealed class BatterySaveDto
{
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }

    /// <summary>Its definition (<see cref="Battery.DefinitionId"/>); null = <see cref="Battery.BuildingId"/>.</summary>
    public string? DefinitionId { get; set; }

    /// <summary>Stored energy, sixty-thousandths of a unit (<see cref="Battery.Charge"/>).</summary>
    public long Charge { get; set; }
}

/// <summary>A solar panel: id, top-left cell and definition (what it produces is recomputed every tick).</summary>
public sealed class SolarPanelSaveDto
{
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary><see cref="SolarPanel.SmallId"/> or <see cref="SolarPanel.LargeId"/>.</summary>
    public string DefinitionId { get; set; } = SolarPanel.SmallId;
}

/// <summary>One laser of the power network: the entity ids of its two ends, <c>A &lt; B</c>.</summary>
public sealed class PowerLinkSaveDto
{
    public long A { get; set; }
    public long B { get; set; }
}

/// <summary>A container or vault: kind name, origin and, when standalone, its contents in ordinal item order.</summary>
public sealed class StorageSaveDto
{
    public long Id { get; set; }
    /// <summary><see cref="BuildingKind"/> name (<c>Container</c> or <c>Vault</c>).</summary>
    public string Kind { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Pieces per item of a standalone block, written in ordinal key order; null when empty (linked blocks are).</summary>
    public Dictionary<string, int>? Items { get; set; }
}

public sealed class BuildSpecSaveDto
{
    public string StructureId { get; set; } = string.Empty;
    /// <summary>Building kind name; null for a plain belt.</summary>
    public string? Kind { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Direction { get; set; } = "East";
    public string? RecipeId { get; set; }
    public string? FilterItemId { get; set; }
}

public sealed class BuildPlanSaveDto
{
    public BuildSpecSaveDto Spec { get; set; } = new();
    public bool Breaking { get; set; }
}

public sealed class BuilderSaveDto
{
    public long Id { get; set; }
    public int Owner { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Rotation { get; set; }
    /// <summary>Held input direction (−1, 0, 1 per axis), since v19.</summary>
    public int InputX { get; set; }
    public int InputY { get; set; }
    public long? CurrentSiteId { get; set; }
    /// <summary>Deposit cell mined by hand (since v19); null when not mining.</summary>
    public GridCellSaveDto? MiningTile { get; set; }
    /// <summary>Hand-mining progress towards the next piece (<see cref="UnitDefinition.MineProgressPerPiece"/> = one).</summary>
    public long MiningProgress { get; set; }
    /// <summary>Item in the hold; null when it is empty.</summary>
    public string? HoldItemId { get; set; }
    public int HoldCount { get; set; }
    /// <summary>Build queue in queue order (first = current).</summary>
    public List<BuildPlanSaveDto> Plans { get; set; } = [];
}

/// <summary>The market of a save: random stream, sell-all cooldown and one entry per item.</summary>
public sealed class MarketSaveDto
{
    public ulong RandomState { get; set; }
    public ulong RandomInc { get; set; }
    public long SellAllBlockedUntilTick { get; set; }
    public List<MarketItemSaveDto> Items { get; set; } = [];
}

/// <summary>Price state of one market item (see <see cref="MarketItemState"/>), history included.</summary>
public sealed class MarketItemSaveDto
{
    public string ItemId { get; set; } = "";
    public int TrendMilli { get; set; }
    public int PriceMilli { get; set; }
    public MarketPhase Phase { get; set; }
    public long PhaseStartTick { get; set; }
    public int SpikeTopMilli { get; set; }
    public int SpikeFromMilli { get; set; }
    public long NextSpikeTick { get; set; }
    public int StepFromMilli { get; set; }
    public int StepTargetMilli { get; set; }
    public long CrashEndTick { get; set; }
    public int CrashJitterMilli { get; set; }
    public long CrashDipEndTick { get; set; }
    public int CrashDipMilli { get; set; }
    public long BoostEndTick { get; set; }
    public int SaleDropMicro { get; set; }
    public long SaleRecoveryEndTick { get; set; }
    public int[] WindowPieces { get; set; } = [];
    public long WindowSecond { get; set; }
    public int PityMisses { get; set; }
    public bool AutoSell { get; set; }
    public bool AutoSellWhenFull { get; set; }
    /// <summary>Fraction of a piece owed by the auto-sell rate, in sixtieths of a piece (0..59).</summary>
    public int AutoSellCarry { get; set; }
    public List<int> History { get; set; } = [];
}

/// <summary>
/// A construction site. The cost is not saved (recomputed from the spec); the cells are, because a
/// bridge keeps the exit chosen when the site started. <c>Missing</c> is transient and not saved.
/// </summary>
public sealed class SiteSaveDto
{
    public long Id { get; set; }
    public BuildSpecSaveDto Spec { get; set; } = new();
    public List<GridCellSaveDto> Tiles { get; set; } = [];
    public float Progress { get; set; }

    /// <summary>
    /// Taken from the Core so far, one line per cost item in ordinal order (money: no item id). Mapped onto
    /// the recomputed cost by item id, so a content update that changes the cost lines cannot move them.
    /// </summary>
    public List<CostLineSaveDto>? SpentByItem { get; set; }

    /// <summary>Given back so far, same lines as <see cref="SpentByItem"/>.</summary>
    public List<CostLineSaveDto>? RefundedByItem { get; set; }

    /// <summary>Ticks in a row the site has been stalled while worked on.</summary>
    public int StalledTicks { get; set; }

    public bool Deconstructing { get; set; }
    /// <summary>Refund share in basis points (0–10000).</summary>
    public int RefundBasisPoints { get; set; }
    public int Owner { get; set; }

    /// <summary>The blocks a replacement site took away (written only for replacement sites; <see cref="ConstructSite.Replaced"/>).</summary>
    public List<ReplacedSaveDto>? Replaced { get; set; }
}

/// <summary>
/// A block taken away by a replacement site (<see cref="ReplacedBlock"/>): its spec (a sorter's filter included), its
/// items (front first) and its state, each field written only when not at rest.
/// </summary>
public sealed class ReplacedSaveDto
{
    public BuildSpecSaveDto Spec { get; set; } = new();
    public List<ItemSaveDto> Items { get; set; } = [];

    /// <summary>Sorter or gate: the four turn bits (<see cref="BeltGridCell.SorterTurns"/>); null = 0.</summary>
    public int? SorterTurns { get; set; }

    /// <summary>Router: first side to try (<see cref="BeltGridCell.RouterTurn"/>); null = 0.</summary>
    public int? RouterTurn { get; set; }

    /// <summary>Router: ticks its item has waited (<see cref="BeltGridCell.RouterWaitTicks"/>); null = 0.</summary>
    public int? RouterWaitTicks { get; set; }

    /// <summary>Router: the side its item came from (<see cref="BeltGridCell.RouterFrom"/>); null = unknown.</summary>
    public string? RouterFrom { get; set; }

    /// <summary>Stack conveyor: the wait of the pack being formed (<see cref="BeltGridCell.StackWaitTicks"/>); null = 0.</summary>
    public int? StackWaitTicks { get; set; }

    /// <summary>A forno or advanced smelter: its buffers and craft (<see cref="ReplacedCrafterState"/>); null for other blocks.</summary>
    public ReplacedCrafterSaveDto? Crafter { get; set; }

    /// <summary>A generator: its fuels and burn (<see cref="ReplacedGeneratorState"/>); null for other blocks.</summary>
    public ReplacedGeneratorSaveDto? Generator { get; set; }

    /// <summary>A battery: its charge (<see cref="ReplacedBatteryState"/>); null for other blocks.</summary>
    public long? Charge { get; set; }
}

/// <summary>The state of a replaced craft machine (<see cref="ReplacedCrafterState"/>), as a <see cref="CraftSaveDto"/> keeps it.</summary>
public sealed class ReplacedCrafterSaveDto
{
    public float Progress { get; set; }
    public bool IsCrafting { get; set; }
    public Dictionary<string, int>? InputBuffer { get; set; }
    public List<string>? OutputQueue { get; set; }
    public int EjectIndex { get; set; }
    public long ItemsCrafted { get; set; }
    public int FuelBuffer { get; set; }
    public float BurnRemaining { get; set; }
}

/// <summary>The state of a replaced generator (<see cref="ReplacedGeneratorState"/>): pieces per fuel in content order and the burn.</summary>
public sealed class ReplacedGeneratorSaveDto
{
    public List<FuelCountSaveDto>? Fuels { get; set; }
    public float BurnRemaining { get; set; }
    public long FuelConsumed { get; set; }
}

/// <summary>One cost line of a site: <see cref="ItemId"/> null means money.</summary>
public sealed class CostLineSaveDto
{
    public string? ItemId { get; set; }
    public int Amount { get; set; }
}

public sealed class GridCellSaveDto
{
    public int X { get; set; }
    public int Y { get; set; }
}

public sealed class ExtractorSaveDto
{
    /// <summary>Stable building id.</summary>
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Ignored on load: the extractor has no direction (written as North).</summary>
    public string Direction { get; set; } = "North";
    /// <summary>The filter; null = none (any item in turn).</summary>
    public string? FilterItemId { get; set; }
    /// <summary><see cref="Extractor.Accumulator"/>.</summary>
    public int Accumulator { get; set; }
    /// <summary><see cref="Extractor.SourceTurn"/>.</summary>
    public int SourceTurn { get; set; }
    /// <summary><see cref="Extractor.DestinationTurn"/>.</summary>
    public int DestinationTurn { get; set; }
    /// <summary><see cref="Extractor.LastItemId"/>; null = none yet.</summary>
    public string? LastItemId { get; set; }
    /// <summary><see cref="Extractor.ItemsExtracted"/>.</summary>
    public long ItemsExtracted { get; set; }
}

public sealed class PowerNodeSaveDto
{
    /// <summary>Stable building id.</summary>
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string DefinitionId { get; set; } = PowerNode.Tier1Id;
}

public sealed class MinerSaveDto
{
    /// <summary>Stable building id.</summary>
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Direction { get; set; } = "East";
    public float Progress { get; set; }
    public int EjectIndex { get; set; }
    public string OutputItemId { get; set; } = Miner.DefaultOutputItemId;
    public string DefinitionId { get; set; } = Miner.BasicId;
    /// <summary>
    /// Cells of its footprint on what it digs (<see cref="Miner.CoveredDepositTiles"/>, fixed when placed), clamped to
    /// the footprint on load; null (an absent key) is the whole footprint.
    /// </summary>
    public int? CoveredDepositTiles { get; set; }
}

public sealed class CraftSaveDto
{
    /// <summary>Stable building id.</summary>
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Direction { get; set; } = "East";
    public string RecipeId { get; set; } = "smelt-iron";
    public string DefinitionId { get; set; } = Crafter.SmelterBuildingId;
    public float Progress { get; set; }
    public bool IsCrafting { get; set; }
    public Dictionary<string, int> InputBuffer { get; set; } = new(StringComparer.Ordinal);
    public List<string> OutputQueue { get; set; } = [];
    public int EjectIndex { get; set; }
    public long ItemsCrafted { get; set; }
    public int FuelBuffer { get; set; }
    public float BurnRemaining { get; set; }
}

public sealed class GeneratorSaveDto
{
    /// <summary>Stable building id.</summary>
    public long Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Direction { get; set; } = "East";

    /// <summary>Its definition (<see cref="Generator.DefinitionId"/>); null = <see cref="Generator.BuildingId"/>.</summary>
    public string? DefinitionId { get; set; }

    /// <summary>Pieces held, of all its fuels together; all of its first fuel when <see cref="Fuels"/> is null.</summary>
    public int FuelBuffer { get; set; }

    /// <summary>Pieces held of each fuel, in content order; null when they are all of its first fuel.</summary>
    public List<FuelCountSaveDto>? Fuels { get; set; }
    public float BurnRemaining { get; set; }
    public long FuelConsumed { get; set; }
}

/// <summary>Pieces of one fuel held by a generator.</summary>
public sealed class FuelCountSaveDto
{
    public string ItemId { get; set; } = "";
    public int Count { get; set; }
}

public sealed class BeltSaveDto
{
    public int X { get; set; }
    public int Y { get; set; }
    public string Direction { get; set; } = "East";
    public string DefinitionId { get; set; } = "conveyor-basic";

    /// <summary>Router: first side to try (<see cref="BeltGridCell.RouterTurn"/>); null on other cells.</summary>
    public int? RouterTurn { get; set; }

    /// <summary>Router holding an item: ticks it has waited (<see cref="BeltGridCell.RouterWaitTicks"/>); null otherwise.</summary>
    public int? RouterWaitTicks { get; set; }

    /// <summary>Router holding an item: the side it came from (<see cref="BeltGridCell.RouterFrom"/>); null otherwise.</summary>
    public string? RouterFrom { get; set; }

    public int? BridgePartnerX { get; set; }
    public int? BridgePartnerY { get; set; }

    /// <summary>Sorter filter (<see cref="BeltGridCell.FilterItemId"/>); null = none, and on other cells.</summary>
    public string? FilterItemId { get; set; }

    /// <summary>Sorter: the four turn bits, one per direction of travel (<see cref="BeltGridCell.SorterTurns"/>); null = 0.</summary>
    public int? SorterTurns { get; set; }

    /// <summary>
    /// Stack conveyor: ticks the pack being formed on the loading cell has waited (<see cref="BeltGridCell.StackWaitTicks"/>,
    /// below <see cref="BeltGrid.StackWaitTicks"/>); null = 0, and on other cells.
    /// </summary>
    public int? StackWaitTicks { get; set; }

    /// <summary>
    /// Entry of a powered bridge (the long bridge): the id of its power entity (<see cref="BridgePower.Id"/>), so the node
    /// lasers that point at it survive the load; null on every other cell (the exit included).
    /// </summary>
    public long? PowerId { get; set; }

    /// <summary>
    /// Entry of a powered bridge: the share of power it got in the last balance (<see cref="BridgePower.SatisfactionBp"/>,
    /// 1–10 000; null = 0). The next tick's belts move before its balance, so a loaded game must start from it.
    /// </summary>
    public int? PowerSatisfactionBp { get; set; }

    public List<ItemSaveDto> Items { get; set; } = [];
}

public sealed class ItemSaveDto
{
    public long Id { get; set; }
    public string ItemId { get; set; } = "";

    /// <summary>Pieces of a stack conveyor's pack (<see cref="TransportedItem.Count"/>, 2 to <see cref="BeltGrid.StackPackSize"/>); null = 1.</summary>
    public int? Count { get; set; }

    public float Progress { get; set; }
    public string? Travel { get; set; }

    /// <summary>Ticks spent inside a junction queue (<see cref="TransportedItem.JunctionTicks"/>); null elsewhere.</summary>
    public int? JunctionTicks { get; set; }
}

/// <summary>
/// Save file (one JSON file per slot): the fields the slot list needs, plus the canonical snapshot
/// (<see cref="Snapshot"/>, base64) holding the whole game state. The pending command queue and the
/// simulation clock are not saved: a save is the applied state at a tick boundary.
/// </summary>
public sealed class SaveFileData
{
    public int Version { get; set; } = FactorySaveData.CurrentVersion;
    public int Money { get; set; }
    /// <summary>Terrain seed (0 = no terrain).</summary>
    public int Seed { get; set; }
    public int MapWidth { get; set; }
    public int MapHeight { get; set; }
    public string? ActiveCampaignLevelId { get; set; }
    /// <summary>Terrain generator for the slot list (<see cref="FactorySaveData.Generator"/>).</summary>
    public string? Generator { get; set; }
    /// <summary>Campaign map file of a <c>"campagna"</c> save (<see cref="FactorySaveData.MapId"/>).</summary>
    public string? MapId { get; set; }
    /// <summary>Canonical snapshot bytes, base64.</summary>
    public string? Snapshot { get; set; }
}

/// <summary>Why a save did not load (<see cref="FactorySaveStore.TryLoadSlot"/>); the client turns it into text.</summary>
public enum SaveLoadError
{
    /// <summary>Damaged file, unknown version or bad snapshot.</summary>
    Unreadable,

    /// <summary>Saved by an older, unsupported version.</summary>
    OlderVersion,

    /// <summary>The saved map size does not fit its generator; <see cref="SaveLoadFailure.Argument"/> = "W×H".</summary>
    MapInvalidSize,

    /// <summary>The save names a generator this version does not have; argument = its name.</summary>
    UnknownGenerator,

    /// <summary>The regenerated terrain differs from the saved one; argument = the generator name.</summary>
    TerrainChanged,

    /// <summary>A campaign save without the name of its map.</summary>
    CampaignMapUnnamed,

    /// <summary>The campaign map name is not a plain file name; argument = the name.</summary>
    CampaignMapBadName,

    /// <summary>The folder of the campaign maps (data/maps) was not found; argument = the map id.</summary>
    MapsFolderMissing,

    /// <summary>The campaign map file is missing or invalid; argument = the map id.</summary>
    CampaignMapMissing,

    /// <summary>The campaign map file changed size since the save; argument = the map id.</summary>
    CampaignMapChanged
}

/// <summary>
/// A failed load: its <paramref name="Code"/>, the id or name it is about (<paramref name="Argument"/>) and an Italian
/// <paramref name="Detail"/> for the log and the tests.
/// </summary>
public sealed record SaveLoadFailure(SaveLoadError Code, string? Argument, string Detail);

/// <summary>
/// The terrain of a save cannot be rebuilt (campaign map file missing or changed, unknown generator):
/// <see cref="Code"/> and <see cref="Argument"/> say why; the message is Italian detail for the log.
/// </summary>
public sealed class SaveMapException(SaveLoadError code, string? argument, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public SaveLoadError Code { get; } = code;

    public string? Argument { get; } = argument;
}

/// <summary>One save slot row for Gestione salvataggi.</summary>
public sealed class SaveSlotInfo
{
    public required string Id { get; init; }
    public required string Path { get; init; }
    public DateTime ModifiedUtc { get; init; }
    public int Money { get; init; }
    public int Seed { get; init; }
    public int MapWidth { get; init; }
    public int MapHeight { get; init; }
    public string? ActiveCampaignLevelId { get; init; }
    /// <summary>Terrain generator (<c>"classico"</c>, <c>"biomi"</c>, <c>"campagna"</c>), null when the file does not say.</summary>
    public string? Generator { get; init; }
    /// <summary>Campaign map file of a campaign save.</summary>
    public string? MapId { get; init; }
}

/// <summary>JSON slots under LocalAppData/tIndustry/godot-saves/.</summary>
public static class FactorySaveStore
{
    public const string ContinueSlotId = "continua";
    public const string QuickSlotId = "slot-1";

    /// <summary>Continua as it was before this session's first autosave replaced it (see <see cref="ContinueAutoSave"/>).</summary>
    public const string ContinueBackupSlotId = "continua.prev";

    /// <summary><see cref="TryLoad"/> error for a save of an older, unsupported version (the client shows its own text).</summary>
    public const string OlderVersionMessage = "Salvataggio di una versione precedente: non compatibile.";

    /// <summary><see cref="TryLoad"/> error for a damaged or unknown file (the client shows its own text).</summary>
    public const string UnreadableMessage = "Salvataggio non leggibile.";

    /// <summary>Save JSON format (also used by tests to compare captures byte for byte).</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <summary>Tests point this at a temp dir so they never touch the player's real slots.</summary>
    public static string? SavesDirectoryOverride { get; set; }

    public static string SavesDirectory =>
        SavesDirectoryOverride ?? Path.Combine(GameDataPaths.Root, "godot-saves");

    public static string SlotPath(string slotId)
    {
        var safe = string.IsNullOrWhiteSpace(slotId) ? ContinueSlotId : slotId.Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(c, '_');
        }

        return Path.Combine(SavesDirectory, $"{safe}.json");
    }

    public static string ContinueBackupPath => SlotPath(ContinueBackupSlotId);

    /// <summary>Copies the current Continua to <see cref="ContinueBackupPath"/>; false when there is none.</summary>
    public static bool BackupContinue()
    {
        var path = SlotPath(ContinueSlotId);
        if (!File.Exists(path))
        {
            return false;
        }

        AtomicFile.Copy(path, ContinueBackupPath);
        return true;
    }

    public static string CreateSlotId() =>
        $"slot-{DateTime.UtcNow:yyyyMMdd-HHmmss}";

    public static bool Exists(string slotId) => File.Exists(SlotPath(slotId));

    public static IReadOnlyList<SaveSlotInfo> ListSlots()
    {
        var list = new List<SaveSlotInfo>();
        if (!Directory.Exists(SavesDirectory))
        {
            return list;
        }

        foreach (var path in Directory.EnumerateFiles(SavesDirectory, "*.json"))
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue; // never list leftover "<slot>.json.tmp" files from an interrupted write
            }

            if (ReadSlotInfoAt(path) is { } info)
            {
                list.Add(info);
            }
        }

        return list
            .OrderBy(s => s.Id == ContinueSlotId ? 0 : 1)
            .ThenByDescending(s => s.ModifiedUtc)
            .ToList();
    }

    /// <summary>The list row of one slot, reading only its file; null when it is missing or unreadable.</summary>
    public static SaveSlotInfo? ReadSlotInfo(string slotId) =>
        Exists(slotId) ? ReadSlotInfoAt(SlotPath(slotId)) : null;

    private static SaveSlotInfo? ReadSlotInfoAt(string path)
    {
        try
        {
            var data = JsonSerializer.Deserialize<SaveFileData>(File.ReadAllText(path), JsonOptions);
            if (data is null)
            {
                return null;
            }

            return new SaveSlotInfo
            {
                Id = Path.GetFileNameWithoutExtension(path),
                Path = path,
                ModifiedUtc = File.GetLastWriteTimeUtc(path),
                Money = data.Money,
                Seed = data.Seed,
                MapWidth = data.MapWidth,
                MapHeight = data.MapHeight,
                ActiveCampaignLevelId = data.ActiveCampaignLevelId,
                Generator = data.Generator,
                MapId = data.MapId
            };
        }
        catch
        {
            return null; // corrupt / unsupported files are skipped (Raylib parity)
        }
    }

    /// <summary>Writes the applied state of <paramref name="host"/> (not its queued commands) to the slot.</summary>
    public static void Save(string slotId, SimHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var view = host.State;
        var file = new SaveFileData
        {
            Version = FactorySaveData.CurrentVersion,
            Money = view.Wallet.Money,
            Seed = view.Terrain?.Seed ?? 0,
            MapWidth = view.Terrain?.Width ?? 0,
            MapHeight = view.Terrain?.Height ?? 0,
            ActiveCampaignLevelId = view.ActiveCampaignLevelId,
            Generator = view.Terrain is null ? null : Factory.SavedGenerator(view.Terrain),
            MapId = Factory.CampaignMapId(view.Terrain),
            Snapshot = Convert.ToBase64String(host.CreateSnapshot())
        };
        GameDataPaths.CreateDirectory(SavesDirectory);
        AtomicFile.WriteAllText(SlotPath(slotId), JsonSerializer.Serialize(file, JsonOptions));
    }

    /// <summary>
    /// <see cref="TryLoadSlot"/> with the reason as its Italian detail (<see cref="SaveLoadFailure.Detail"/>), or null
    /// for a missing slot.
    /// </summary>
    public static bool TryLoad(
        FactoryContent content, string slotId, out SimHost? host, out string? error, string? mapsDirectory = null)
    {
        var ok = TryLoadSlot(content, slotId, out host, out var failure, mapsDirectory);
        error = failure?.Detail;
        return ok;
    }

    /// <summary>
    /// Loads a slot into a new host (empty command queue, fresh clock); never throws.
    /// <paramref name="failure"/> says why it did not load, or is null for a missing slot.
    /// <paramref name="mapsDirectory"/> is the folder of the campaign map files (needed by campaign saves).
    /// </summary>
    public static bool TryLoadSlot(
        FactoryContent content, string slotId, out SimHost? host, out SaveLoadFailure? failure, string? mapsDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            var file = ReadFile(slotId);
            host = SimHost.FromSnapshot(content, Convert.FromBase64String(file.Snapshot!), mapsDirectory);
            failure = null;
            return true;
        }
        catch (Exception ex)
        {
            failure = FailureOf(ex);
        }

        host = null;
        return false;
    }

    /// <summary>
    /// Reads and validates a save file anywhere on disk (envelope only: version, snapshot present); never throws.
    /// <paramref name="failure"/> says why it is not usable, or is null for a missing file.
    /// </summary>
    public static bool TryReadSaveFile(string path, out SaveFileData? data, out SaveLoadFailure? failure)
    {
        try
        {
            data = ReadSaveFile(path);
            failure = null;
            return true;
        }
        catch (Exception ex)
        {
            data = null;
            failure = FailureOf(ex);
            return false;
        }
    }

    private static SaveLoadFailure? FailureOf(Exception ex) => ex switch
    {
        SaveMapException map => new SaveLoadFailure(map.Code, map.Argument, map.Message),
        // Only "older version" has its own reason; technical detail (future version, bad snapshot)
        // collapses into "unreadable".
        InvalidDataException { Message: OlderVersionMessage } =>
            new SaveLoadFailure(SaveLoadError.OlderVersion, null, OlderVersionMessage),
        FileNotFoundException => null, // missing file: callers show their own "no save" text
        _ => new SaveLoadFailure(SaveLoadError.Unreadable, null, UnreadableMessage)
    };

    private static SaveFileData ReadFile(string slotId) => ReadSaveFile(SlotPath(slotId));

    /// <summary>Reads and validates the file envelope (version, snapshot present).</summary>
    private static SaveFileData ReadSaveFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Save non trovato: {path}");
        }

        var data = JsonSerializer.Deserialize<SaveFileData>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException(UnreadableMessage);
        if (data.Version >= 1 && data.Version < FactorySaveData.MinReadableVersion)
        {
            throw new InvalidDataException(OlderVersionMessage);
        }

        if (data.Version < 1 || data.Version > FactorySaveData.CurrentVersion)
        {
            throw new InvalidDataException($"Versione save non supportata: {data.Version}");
        }

        if (string.IsNullOrEmpty(data.Snapshot))
        {
            throw new InvalidDataException(UnreadableMessage);
        }

        return data;
    }

    public static void Delete(string slotId)
    {
        var path = SlotPath(slotId);
        if (File.Exists(path))
        {
            GameDataPaths.EnsureWritable(path);
            File.Delete(path);
        }
    }

    /// <summary>Copy continua (or any source) into a new timestamped slot; null if the source is not loadable.</summary>
    public static string? DuplicateSlot(string sourceSlotId)
    {
        try
        {
            ReadFile(sourceSlotId);
        }
        catch (Exception)
        {
            return null;
        }

        var id = CreateSlotId();
        AtomicFile.Copy(SlotPath(sourceSlotId), SlotPath(id));
        return id;
    }
}
