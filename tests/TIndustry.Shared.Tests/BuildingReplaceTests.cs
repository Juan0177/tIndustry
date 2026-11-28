using System.Text;
using System.Text.Json;
using TIndustry.Shared;
using Xunit;

namespace TIndustry.Shared.Tests;

/// <summary>
/// A building placed over buildings of its own family replaces them, as in Mindustry: the miners (T1, T2, impact drill),
/// the smelters (forno, advanced smelter), the generators (generator, combustion generator) and the batteries (battery,
/// large battery). Every old block must lie wholly inside the new footprint and every other cell of it must be free.
/// The new block pays only the part of its cost the old ones do not cover; it takes the contents it accepts (inputs,
/// outputs and fuel of a smelter, fuel of a generator, the summed charge of the batteries) and the rest goes to the Core.
/// Lasers to the old blocks are lost; cancelling puts every old block back with its state.
/// </summary>
[Collection(SaveStoreCollection.Name)]
public sealed class BuildingReplaceTests
{
    private const int Player = 0;
    private const int MapSize = 40;
    private const string Coal = "coal";
    private const string Graphite = "graphite";
    private const string IronOre = "iron-ore";
    private const string LeadOre = "lead-ore";
    private const string IronPlate = "iron-plate";

    /// <summary>Everything the four families cost, plus the fuels and ores they hold.</summary>
    private static readonly string[] Items =
    [
        IronOre, LeadOre, IronPlate, "copper-wire", "lead-plate", "titanium-plate", "silicon", Graphite, Coal
    ];

    private static readonly FactoryContent Content =
        FactoryContent.Load(Path.Combine(AppContext.BaseDirectory, "data", "content.json"));

    private static readonly GridPosition CoreOrigin = new(30, 30);

    /// <summary>Where the replaced blocks stand: about 14 cells from the drone at the Core, two cells from anything.</summary>
    private static readonly GridPosition At = new(20, 20);

    /// <summary>Three single batteries inside the 3×3 at <see cref="At"/>, none touching another (three networks).</summary>
    private static readonly GridPosition[] BatteryCells = [new(20, 20), new(22, 20), new(21, 22)];

    private static readonly long[] BatteryCharges = [10_000_000, 20_000_000, 30_000_000];

    /// <summary>
    /// A 40×40 stone sandbox (Core at 30,30) with a 3×3 <paramref name="deposit"/> at <see cref="At"/>, everything
    /// unlocked, <paramref name="stock"/> of every cost item and no coal in the Core; with <paramref name="terrain"/> false,
    /// no terrain at all (miners then cover their whole footprint).
    /// </summary>
    private static (Factory Factory, SimHost Host, List<Refusal> Refusals) NewHost(
        bool instantBuild, DepositKind deposit = DepositKind.Iron, int stock = 300, bool terrain = true)
    {
        var factory = NewGame.Sandbox(
            Content, CoreOrigin, mapWidth: MapSize, mapHeight: MapSize, rules: new GameRules(InstantBuild: instantBuild));
        factory.UnlockAllForDemo();
        foreach (var structure in Content.Structures)
        {
            factory.Research.ForceUnlock(structure.Id);
        }

        var tiles = new TerrainTile[MapSize, MapSize];
        for (var x = 0; x < MapSize; x++)
        {
            for (var y = 0; y < MapSize; y++)
            {
                var ore = x >= At.X && x < At.X + 3 && y >= At.Y && y < At.Y + 3 ? deposit : DepositKind.None;
                tiles[x, y] = new TerrainTile(FloorKind.Stone, WallKind.None, ore);
            }
        }

        // A painted terrain cannot be saved (a save regenerates it): the save tests go without one.
        factory.Terrain = terrain ? TerrainMap.FromTiles(tiles) : null;
        foreach (var item in Items)
        {
            var have = factory.Wallet.MaterialCount(item);
            if (have > 0)
            {
                Assert.True(factory.Wallet.TryRemoveMaterial(item, have));
            }

            if (item is not Coal && stock > 0)
            {
                factory.Wallet.AddMaterial(item, stock);
            }
        }

        factory.Wallet.AddMoney(-factory.Wallet.Money);
        var host = new SimHost(factory);
        var refusals = new List<Refusal>();
        host.CommandRejected += (_, refusal) => refusals.Add(refusal);
        return (factory, host, refusals);
    }

    private static BuildSpec Spec(string id, GridPosition origin) =>
        new(id, BuildSpec.KindFor(id), origin, Direction.East);

    private static void Put(Factory factory, string id, GridPosition origin) =>
        Assert.True(factory.PlaceInstant(Spec(id, origin), charge: false), $"{id} su {origin}");

    private static void Place(SimHost host, string id, GridPosition origin)
    {
        host.Submit(new PlaceBuilding(Player, BuildSpec.KindFor(id)!.Value, origin, Direction.East));
        host.AdvanceTicks(1);
    }

    private static void RunUntil(SimHost host, Func<bool> done, int maxTicks = 20_000)
    {
        for (var t = 0; t < maxTicks && !done(); t++)
        {
            host.AdvanceTicks(1);
        }

        Assert.True(done(), "condition not reached");
    }

    private static bool Idle(Factory factory) => factory.Sites.Count == 0 && factory.PlansOf(Player).Count == 0;

    /// <summary>Places <paramref name="id"/> at <paramref name="origin"/> and waits until the drone is done (at once with instant build).</summary>
    private static void Replace(SimHost host, Factory factory, string id, GridPosition origin)
    {
        Place(host, id, origin);
        RunUntil(host, () => Idle(factory));
    }

    private static Dictionary<string, int> Stock(Factory factory)
    {
        var stock = Items.ToDictionary(i => i, factory.Wallet.MaterialCount, StringComparer.Ordinal);
        stock["$"] = factory.Wallet.Money;
        return stock;
    }

    /// <summary>The blocks (id, kind, cell, contents that matter here), plans, sites and stock: all but the tick.</summary>
    private static string Layout(Factory factory) => string.Join(
        "|",
        factory.Miners.Select(m => $"M{m.Id}:{m.DefinitionId}@{m.Position}")
            .Concat(factory.Smelters.Concat(factory.Machines).Select(c =>
                $"C{c.Id}:{c.DefinitionId}@{c.Position}:{c.FuelBuffer}:{string.Join(",", c.OutputQueue)}"))
            .Concat(factory.Generators.Select(g => $"G{g.Id}:{g.DefinitionId}@{g.Position}:{g.FuelBuffer}"))
            .Concat(factory.Batteries.Select(b => $"B{b.Id}:{b.DefinitionId}@{b.Position}:{b.Charge}"))
            .Concat(factory.Lamps.Select(l => $"L{l.Id}@{l.Position}"))
            .Concat([$"plans={factory.PlansOf(Player).Count}", $"sites={factory.Sites.Count}"])
            .Concat(Stock(factory).Select(kv => $"{kv.Key}={kv.Value}")));

    private static int Line(IReadOnlyList<CostEntry> cost, string? itemId) =>
        cost.Where(e => e.ItemId == itemId).Sum(e => e.Amount);

    /// <summary>
    /// The stock after <paramref name="newId"/> replaced <paramref name="oldIds"/> at a full refund: the new block pays
    /// what the old ones do not cover and the rest of their cost comes back, so per line <c>before − new + Σ old</c>,
    /// plus <paramref name="toCore"/> (contents that did not fit).
    /// </summary>
    private static Dictionary<string, int> AfterReplace(
        Factory factory,
        Dictionary<string, int> before,
        string[] oldIds,
        string newId,
        params (string ItemId, int Amount)[] toCore) =>
        before.ToDictionary(
            kv => kv.Key,
            kv =>
            {
                var itemId = kv.Key == "$" ? null : kv.Key;
                var oldTotal = oldIds.Sum(id => Line(factory.CostOf(Spec(id, At)), itemId));
                var newLine = Line(factory.CostOf(Spec(newId, At)), itemId);
                return kv.Value - newLine + oldTotal + toCore.Where(c => c.ItemId == kv.Key).Sum(c => c.Amount);
            },
            StringComparer.Ordinal);

    private static void PutBatteries(Factory factory)
    {
        for (var i = 0; i < BatteryCells.Length; i++)
        {
            Put(factory, Battery.BuildingId, BatteryCells[i]);
            factory.Batteries.Single(b => b.Position == BatteryCells[i]).Charge = BatteryCharges[i];
        }
    }

    private static void AssertBatteriesBack(Factory factory)
    {
        Assert.Equal(BatteryCells.Length, factory.Batteries.Count);
        for (var i = 0; i < BatteryCells.Length; i++)
        {
            var battery = factory.Batteries.Single(b => b.Position == BatteryCells[i]);
            Assert.Equal(Battery.BuildingId, battery.DefinitionId);
            Assert.Equal(BatteryCharges[i], battery.Charge);
        }
    }

    /// <summary>A forno at rest that cannot start a recipe: one iron ore, one lead ore, three coal and two plates to hand out.</summary>
    private static Crafter PutForno(Factory factory)
    {
        Put(factory, Crafter.SmelterBuildingId, At);
        var forno = factory.Smelters.Single();
        forno.RestoreCraftState(
            0f, false, new Dictionary<string, int> { [IronOre] = 1, [LeadOre] = 1 }, [IronPlate, IronPlate], 3, fuelBuffer: 3);
        return forno;
    }

    private static void AssertFornoBack(Factory factory)
    {
        var forno = Assert.Single(factory.Smelters);
        Assert.Equal(At, forno.Position);
        Assert.Equal([(IronOre, 1), (LeadOre, 1)], forno.InputBuffer.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)));
        Assert.Equal([IronPlate, IronPlate], forno.OutputQueue);
        Assert.Equal(3, forno.FuelBuffer);
        Assert.Equal(3, forno.EjectIndex);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MinerT2OverT1PaysTheDifferenceAndDigsTheSameDeposit(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, Miner.BasicId, At);
        var oldId = factory.Miners.Single().Id;
        var before = Stock(factory);

        Replace(host, factory, Miner.AdvancedId, At);

        Assert.Empty(refusals);
        var miner = Assert.Single(factory.Miners);
        Assert.Equal((Miner.AdvancedId, At), (miner.DefinitionId, miner.Position));
        Assert.Equal((IronOre, 4), (miner.OutputItemId, miner.CoveredDepositTiles));
        Assert.NotEqual(oldId, miner.Id);
        Assert.Contains(factory.PowerBlocks, b => b.Id == miner.Id);
        Assert.Equal(AfterReplace(factory, before, [Miner.BasicId], Miner.AdvancedId), Stock(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ImpactDrillOverAT2WhollyInsideReplacesIt(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild, DepositKind.Titanium);
        Put(factory, Miner.AdvancedId, new GridPosition(At.X + 1, At.Y + 1));
        var oldId = factory.Miners.Single().Id;
        var before = Stock(factory);

        Replace(host, factory, Miner.ImpactDrillId, At);

        Assert.Empty(refusals);
        var drill = Assert.Single(factory.Miners);
        Assert.Equal((Miner.ImpactDrillId, At, "titanium-ore", 9), (drill.DefinitionId, drill.Position, drill.OutputItemId, drill.CoveredDepositTiles));
        Assert.DoesNotContain(factory.PowerBlocks, b => b.Id == oldId);
        Assert.Contains(factory.PowerBlocks, b => b.Id == drill.Id);
        Assert.Equal(AfterReplace(factory, before, [Miner.AdvancedId], Miner.ImpactDrillId), Stock(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ImpactDrillOverAT2AcrossItsEdgeIsRefused(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild, DepositKind.Titanium);
        Put(factory, Miner.AdvancedId, new GridPosition(At.X + 2, At.Y + 2));
        var unchanged = Layout(factory);

        Place(host, Miner.ImpactDrillId, At);

        Assert.Equal(RefusalCode.Occupied, Assert.Single(refusals).Code);
        Assert.Equal(Miner.AdvancedId, Assert.Single(factory.Miners).DefinitionId);
        Assert.Empty(factory.PlansOf(Player));
        Assert.Empty(factory.Sites);
        Assert.Equal(unchanged, Layout(factory));
    }

    [Theory]
    [InlineData(true, Crafter.SmelterBuildingId, Generator.BuildingId)]
    [InlineData(false, Crafter.SmelterBuildingId, Generator.BuildingId)]
    [InlineData(true, Miner.ImpactDrillId, Battery.BuildingId)]
    [InlineData(true, Battery.LargeId, Lamp.BuildingId)]
    [InlineData(false, Generator.CombustionId, Crafter.SmelterAdvancedId)]
    public void ABuildingOfAnotherFamilyIsRefused(bool instantBuild, string newId, string oldId)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, oldId, At);
        var unchanged = Layout(factory);

        Place(host, newId, At);

        Assert.Equal(RefusalCode.Occupied, Assert.Single(refusals).Code);
        Assert.True(factory.TryGetSpecAt(At, out var spec, out _));
        Assert.Equal(oldId, spec.StructureId);
        Assert.Empty(factory.PlansOf(Player));
        Assert.Equal(unchanged, Layout(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOtherCellsOfTheFootprintMustBeFree(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, Battery.BuildingId, At);
        Assert.True(factory.TryPlaceBelt(new GridPosition(At.X + 2, At.Y + 2), Direction.East));
        Put(factory, Miner.BasicId, new GridPosition(At.X + 4, At.Y));

        Place(host, Battery.LargeId, At);
        // The drill over a T1 whose footprint holds a lamp too.
        Put(factory, Lamp.BuildingId, new GridPosition(At.X + 6, At.Y + 2));
        Place(host, Miner.ImpactDrillId, new GridPosition(At.X + 4, At.Y));

        Assert.Equal([RefusalCode.Occupied, RefusalCode.Occupied], refusals.Select(r => r.Code));
        Assert.Single(factory.Batteries);
        Assert.Equal(Miner.BasicId, Assert.Single(factory.Miners).DefinitionId);
        Assert.Empty(factory.PlansOf(Player));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSameBuildingOverItselfDoesNothing(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, Miner.AdvancedId, At);
        var unchanged = Layout(factory);

        Place(host, Miner.AdvancedId, At);

        Assert.Empty(refusals);
        Assert.Empty(factory.PlansOf(Player));
        Assert.Equal(unchanged, Layout(factory));

        // The same miner one cell over is not inside: occupied, as before.
        Place(host, Miner.AdvancedId, new GridPosition(At.X + 1, At.Y));
        Assert.Equal(RefusalCode.Occupied, Assert.Single(refusals).Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSameSmelterWithAnotherRecipeIsOccupied(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Assert.True(factory.PlaceInstant(Spec(Crafter.SmelterBuildingId, At) with { RecipeId = "smelt-iron" }, charge: false));

        host.Submit(new PlaceBuilding(Player, BuildingKind.Smelter, At, Direction.East, "smelt-iron"));
        host.AdvanceTicks(1);
        Assert.Empty(refusals);

        host.Submit(new PlaceBuilding(Player, BuildingKind.Smelter, At, Direction.East, "smelt-lead"));
        host.AdvanceTicks(1);
        Assert.Equal(RefusalCode.Occupied, Assert.Single(refusals).Code);
        Assert.Equal("smelt-iron", Assert.Single(factory.Smelters).Recipe.Id);
        Assert.Empty(factory.PlansOf(Player));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AT1OverAT2OnTitaniumStillNeedsTheAdvancedMiner(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild, DepositKind.Titanium);
        Put(factory, Miner.AdvancedId, At);

        Place(host, Miner.BasicId, At);

        Assert.Equal(RefusalCode.NeedsAdvancedMiner, Assert.Single(refusals).Code);
        Assert.Equal(Miner.AdvancedId, Assert.Single(factory.Miners).DefinitionId);
    }

    [Fact]
    public void InstantReplacementShortOfTheDifferenceChangesNothing()
    {
        var (factory, host, refusals) = NewHost(instantBuild: true, stock: 0);
        // The three batteries pay the lead of the large one in part (30 of 40).
        factory.Wallet.AddMaterial("lead-plate", 5);
        factory.Wallet.AddMaterial("titanium-plate", 20);
        factory.Wallet.AddMaterial("silicon", 10);
        PutBatteries(factory);
        var unchanged = Layout(factory);

        Place(host, Battery.LargeId, At);

        var refusal = Assert.Single(refusals);
        Assert.Equal(RefusalCode.InsufficientResources, refusal.Code);
        Assert.Equal([new ResourceAmount("lead-plate", 5)], refusal.MissingItems);
        Assert.Equal(unchanged, Layout(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FornoToAdvancedSmelterKeepsWhatItAcceptsAndSendsTheCoalToTheCore(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        PutForno(factory);
        var before = Stock(factory);

        Replace(host, factory, Crafter.SmelterAdvancedId, At);

        Assert.Empty(refusals);
        Assert.Empty(factory.Smelters);
        var smelter = Assert.Single(factory.Machines);
        Assert.Equal((Crafter.SmelterAdvancedId, At), (smelter.DefinitionId, smelter.Position));
        Assert.Equal([(IronOre, 1), (LeadOre, 1)], smelter.InputBuffer.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)));
        Assert.Equal([IronPlate, IronPlate], smelter.OutputQueue);
        Assert.Equal(0, smelter.FuelBuffer); // it runs on power only: the coal goes to the Core
        Assert.Equal(
            AfterReplace(factory, before, [Crafter.SmelterBuildingId], Crafter.SmelterAdvancedId, (Coal, 3)),
            Stock(factory));
    }

    [Fact]
    public void ACraftUnderWayGivesItsInputsBackAndWhatDoesNotFitGoesToTheCore()
    {
        var (factory, host, refusals) = NewHost(instantBuild: true);
        Put(factory, Crafter.SmelterBuildingId, At);
        // Smelting iron (2 ore already taken) with 7 more ore waiting: the new one holds at most 8.
        factory.Smelters.Single().RestoreCraftState(0.5f, true, new Dictionary<string, int> { [IronOre] = 7 }, null, 0);
        var before = Stock(factory);

        Replace(host, factory, Crafter.SmelterAdvancedId, At);

        Assert.Empty(refusals);
        var smelter = Assert.Single(factory.Machines);
        Assert.Equal(8, smelter.InputBuffer.GetValueOrDefault(IronOre) + (smelter.IsCrafting ? 2 : 0));
        Assert.Equal(
            AfterReplace(factory, before, [Crafter.SmelterBuildingId], Crafter.SmelterAdvancedId, (IronOre, 1)),
            Stock(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratorToCombustionKeepsItsCoal(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, Generator.BuildingId, At);
        // Burning a long piece: it takes no new coal before the site starts.
        factory.Generators.Single().RestoreFuel(5, burnRemaining: 1000f);
        var before = Stock(factory);

        Replace(host, factory, Generator.CombustionId, At);

        Assert.Empty(refusals);
        var generator = Assert.Single(factory.Generators);
        Assert.Equal(Generator.CombustionId, generator.DefinitionId);
        // The burn under way is lost; the five pieces are its own (burnt ones counted).
        Assert.Equal(5, generator.FuelCount(Coal) + generator.FuelConsumed);
        Assert.Equal(AfterReplace(factory, before, [Generator.BuildingId], Generator.CombustionId), Stock(factory));
    }

    [Fact]
    public void ACombustionGeneratorDowngradedSendsTheFuelsTheGeneratorDoesNotBurnToTheCore()
    {
        var (factory, host, refusals) = NewHost(instantBuild: true);
        Put(factory, Generator.CombustionId, At);
        factory.Generators.Single().RestoreFuels([(Coal, 3), (Graphite, 2)], burnRemaining: 1000f);
        var before = Stock(factory);

        Replace(host, factory, Generator.BuildingId, At);

        Assert.Empty(refusals);
        var generator = Assert.Single(factory.Generators);
        Assert.Equal(Generator.BuildingId, generator.DefinitionId);
        Assert.Equal(3, generator.FuelCount(Coal) + generator.FuelConsumed);
        Assert.Equal(
            AfterReplace(factory, before, [Generator.CombustionId], Generator.BuildingId, (Graphite, 2)),
            Stock(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALargeBatteryOverThreeBatteriesTakesTheirSummedCharge(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        PutBatteries(factory);
        var before = Stock(factory);

        Replace(host, factory, Battery.LargeId, At);

        Assert.Empty(refusals);
        var battery = Assert.Single(factory.Batteries);
        Assert.Equal((Battery.LargeId, At), (battery.DefinitionId, battery.Position));
        Assert.Equal(BatteryCharges.Sum(), battery.Charge);
        // The lead of the three pays 30 of the 40; their wire comes back.
        Assert.Equal(
            AfterReplace(factory, before, [Battery.BuildingId, Battery.BuildingId, Battery.BuildingId], Battery.LargeId),
            Stock(factory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LasersToTheReplacedBlockGoWithIt(bool instantBuild)
    {
        var (factory, host, refusals) = NewHost(instantBuild);
        Put(factory, Miner.AdvancedId, At);
        Put(factory, "power-node", new GridPosition(At.X - 3, At.Y));
        var t2 = factory.Miners.Single().Id;
        var node = factory.PowerNodes.Single().Id;
        Assert.Contains(factory.PowerLinks, l => (l.A == t2 || l.B == t2) && (l.A == node || l.B == node));

        Replace(host, factory, Miner.ImpactDrillId, At);

        Assert.Empty(refusals);
        var drill = Assert.Single(factory.Miners);
        Assert.Empty(factory.PowerLinks); // none to the old id, none to the new one
        Assert.NotNull(factory.PowerGrid.NetworkOf(drill.Id));
        Assert.Null(factory.PowerGrid.NetworkOf(t2));
    }

    [Fact]
    public void LasersToTheReplacedBlockAreGoneInASaveHalfwayToo()
    {
        var (factory, host, refusals) = NewHost(instantBuild: false, terrain: false);
        Put(factory, Miner.AdvancedId, At);
        Put(factory, "power-node", new GridPosition(At.X - 3, At.Y));
        var t2 = factory.Miners.Single().Id;
        Assert.NotEmpty(factory.PowerLinks);
        Place(host, Miner.ImpactDrillId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress > 0.3f);
        Assert.Empty(factory.PowerLinks);

        FactorySaveStore.Save("v23-sostituzione-laser", host);
        Assert.True(FactorySaveStore.TryLoad(Content, "v23-sostituzione-laser", out var loaded, out var error), error);
        Assert.Equal(host.Checksum(), loaded!.Checksum());
        Assert.Empty(loaded.State.PowerLinks);
        for (var t = 0; t < 20_000 && (loaded.State.Sites.Count > 0 || loaded.State.Builders[0].Plans.Count > 0); t++)
        {
            loaded.AdvanceTicks(1);
        }

        var drill = Assert.Single(loaded.State.Miners);
        Assert.Equal(Miner.ImpactDrillId, drill.DefinitionId);
        Assert.NotEqual(t2, drill.Id);
        Assert.Empty(loaded.State.PowerLinks);
        Assert.Empty(refusals);
    }

    [Fact]
    public void TheOldBlocksWorkUntilTheSiteStarts()
    {
        var (factory, host, refusals) = NewHost(instantBuild: false);
        PutBatteries(factory);
        var home = (factory.State.Builders[0].X, factory.State.Builders[0].Y);
        factory.State.Builders[0].X = -60; // out of range, upgrades included: the plan waits
        factory.State.Builders[0].Y = -60;

        Place(host, Battery.LargeId, At);
        host.AdvanceTicks(60);

        Assert.Single(factory.PlansOf(Player));
        Assert.Empty(factory.Sites);
        AssertBatteriesBack(factory);
        DroneFlight.FlyTo(host, factory, home.X, home.Y);
        RunUntil(host, () => Idle(factory));
        Assert.Equal(BatteryCharges.Sum(), Assert.Single(factory.Batteries).Charge);
        Assert.Empty(refusals);
    }

    [Fact]
    public void CancellingPutsEveryBatteryBackWithItsCharge()
    {
        var (factory, host, refusals) = NewHost(instantBuild: false);
        PutBatteries(factory);
        var before = Stock(factory);

        Place(host, Battery.LargeId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress >= 0.3f);
        Assert.Equal(3, factory.Sites[0].Replaced!.Count);
        Assert.Empty(factory.Batteries);
        host.Submit(new Remove(Player, new GridPosition(At.X + 1, At.Y + 1)));
        RunUntil(host, () => Idle(factory));

        Assert.Empty(refusals);
        AssertBatteriesBack(factory);
        Assert.Equal(before, Stock(factory));
    }

    [Fact]
    public void CancellingPutsTheFornoBackWithItsBuffers()
    {
        var (factory, host, refusals) = NewHost(instantBuild: false);
        PutForno(factory);
        var before = Stock(factory);

        Place(host, Crafter.SmelterAdvancedId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress >= 0.5f);
        host.Submit(new Remove(Player, At));
        RunUntil(host, () => Idle(factory));

        Assert.Empty(refusals);
        Assert.Empty(factory.Machines);
        AssertFornoBack(factory);
        Assert.Equal(before, Stock(factory));
    }

    /// <summary>
    /// The removal rectangle over a replacement of three batteries, pending or started: the replacement is cancelled,
    /// the three batteries come back and are marked, then taken apart with their whole refund.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RectangleOverAMultiBlockReplacementCancelsItAndMarksEveryOldBlock(bool started)
    {
        var (factory, host, refusals) = NewHost(instantBuild: false);
        PutBatteries(factory);
        var before = Stock(factory);
        var home = (factory.State.Builders[0].X, factory.State.Builders[0].Y);
        if (!started)
        {
            factory.State.Builders[0].X = -60;
            factory.State.Builders[0].Y = -60;
        }

        Place(host, Battery.LargeId, At);
        if (started)
        {
            RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress > 0.2f);
        }

        foreach (var command in RemovalArea.Commands(factory, Player, At, new GridPosition(At.X + 2, At.Y + 2)))
        {
            host.Submit(command);
        }

        host.AdvanceTicks(1);
        foreach (var cell in BatteryCells)
        {
            Assert.Contains(factory.PlansOf(Player), p => p.Breaking && p.Spec.Origin == cell && p.Spec.StructureId == Battery.BuildingId);
        }

        Assert.DoesNotContain(factory.PlansOf(Player), p => !p.Breaking && factory.SiteOfPlan(p) is null);
        DroneFlight.FlyTo(host, factory, home.X, home.Y);
        RunUntil(host, () => Idle(factory));

        Assert.Empty(refusals);
        Assert.Empty(factory.Batteries);
        var batteryCost = factory.CostOf(Spec(Battery.BuildingId, At));
        var expected = before.ToDictionary(
            kv => kv.Key,
            kv => kv.Value + 3 * Line(batteryCost, kv.Key == "$" ? null : kv.Key),
            StringComparer.Ordinal);
        Assert.Equal(expected, Stock(factory));
    }

    [Fact]
    public void AReplacementSiteOfThreeBatteriesSavedHalfwayLoadsAndCancelsBackToThem()
    {
        var (factory, host, refusals) = NewHost(instantBuild: false, terrain: false);
        PutBatteries(factory);
        var before = Stock(factory);
        Place(host, Battery.LargeId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress >= 0.4f);
        Assert.True(factory.Sites[0].Progress < 1f);

        Assert.Contains("\"charge\":30000000", Encoding.UTF8.GetString(host.CreateSnapshot()));
        FactorySaveStore.Save("v23-sostituzione-batterie", host);
        Assert.Contains("\"version\": 23", File.ReadAllText(FactorySaveStore.SlotPath("v23-sostituzione-batterie")));
        Assert.True(FactorySaveStore.TryLoad(Content, "v23-sostituzione-batterie", out var loaded, out var error), error);
        Assert.Equal(host.Checksum(), loaded!.Checksum());
        Assert.Equal(3, Assert.Single(loaded.State.Sites).Replaced!.Count);

        host.AdvanceTicks(5);
        loaded.AdvanceTicks(5);
        Assert.Equal(host.Checksum(), loaded.Checksum());
        loaded.Submit(new Remove(Player, At));
        for (var t = 0; t < 20_000 && (loaded.State.Sites.Count > 0 || loaded.State.Builders[0].Plans.Count > 0); t++)
        {
            loaded.AdvanceTicks(1);
        }

        Assert.Equal(3, loaded.State.Batteries.Count);
        for (var i = 0; i < BatteryCells.Length; i++)
        {
            Assert.Equal(BatteryCharges[i], loaded.State.Batteries.Single(b => b.Position == BatteryCells[i]).Charge);
        }

        Assert.Empty(refusals);
        var reread = Snapshot.Read(Content, loaded.CreateSnapshot());
        Assert.Equal(before["lead-plate"], reread.Wallet.MaterialCount("lead-plate"));
        Assert.Equal(before["titanium-plate"], reread.Wallet.MaterialCount("titanium-plate"));
    }

    [Fact]
    public void AReplacementSiteOfAFornoRoundTripsTheSnapshotAndCancelsBackToItsBuffers()
    {
        var (factory, host, _) = NewHost(instantBuild: false, terrain: false);
        PutForno(factory);
        Place(host, Crafter.SmelterAdvancedId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress > 0f);

        var state = Snapshot.Read(Content, host.CreateSnapshot());
        Assert.Equal(host.Checksum(), Snapshot.Checksum(Snapshot.Write(state)));
        Construction.Cancel(state, state.Sites[0]);
        for (var t = 0; t < 20_000 && state.Sites.Count > 0; t++)
        {
            Construction.Advance(state, state.Sites[0], buildSpeed: 1f);
        }

        AssertFornoBack(new Factory(state));
    }

    [Fact]
    public void AReplacementSiteOfACombustionGeneratorRoundTripsTheSnapshotAndCancelsBackToItsFuels()
    {
        var (factory, host, _) = NewHost(instantBuild: false, terrain: false);
        Put(factory, Generator.CombustionId, At);
        factory.Generators.Single().RestoreFuels([(Coal, 3), (Graphite, 2)], burnRemaining: 1000f, fuelConsumed: 4);
        Place(host, Generator.BuildingId, At);
        RunUntil(host, () => factory.Sites.Count == 1 && factory.Sites[0].Progress > 0f);

        var state = Snapshot.Read(Content, host.CreateSnapshot());
        Assert.Equal(host.Checksum(), Snapshot.Checksum(Snapshot.Write(state)));
        Construction.Cancel(state, state.Sites[0]);
        for (var t = 0; t < 20_000 && state.Sites.Count > 0; t++)
        {
            Construction.Advance(state, state.Sites[0], buildSpeed: 1f);
        }

        var generator = Assert.Single(state.Generators);
        Assert.Equal(Generator.CombustionId, generator.DefinitionId);
        Assert.Equal([(Coal, 3), (Graphite, 2)], generator.FuelCounts());
        Assert.True(generator.BurnRemaining > 900f);
        Assert.Equal(4, generator.FuelConsumed);
    }

    [Fact]
    public void ALoadedReplacementOfABuildingOfAnotherFamilyIsDroppedWithItsContentsToTheCore()
    {
        var (factory, host, _) = NewHost(instantBuild: false, terrain: false);
        PutForno(factory);
        Place(host, Crafter.SmelterAdvancedId, At);
        RunUntil(host, () => factory.Sites.Count == 1);
        var data = factory.Capture();
        var replaced = Assert.Single(data.Sites[0].Replaced!);
        replaced.Spec.StructureId = Generator.BuildingId;
        replaced.Spec.Kind = nameof(BuildingKind.Generator);
        replaced.Spec.RecipeId = null;

        var restored = Factory.Restore(Content, data);

        Assert.Empty(restored.Sites);
        Assert.Empty(restored.Generators);
        // The forno's contents are not lost: buffers and fuel go to the Core.
        Assert.Equal(3, restored.Wallet.MaterialCount(Coal));
    }

    [Fact]
    public void PiazzaOverBuildingsSaysWhatItReplaced()
    {
        var (factory, host, _) = NewHost(instantBuild: true);
        PutBatteries(factory);
        var game = new AgentGame(host, Content);

        var result = game.Call("piazza", JsonDocument.Parse("""{"tipo":"battery-large","cella":{"x":20,"y":20}}""").RootElement);

        var cell = result.GetProperty("celle")[0];
        Assert.Equal(
            [Battery.BuildingId, Battery.BuildingId, Battery.BuildingId],
            cell.GetProperty("sostituisce").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(Battery.LargeId, Assert.Single(factory.Batteries).DefinitionId);
    }
}
