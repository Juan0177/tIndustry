namespace TIndustry.Shared;

/// <summary>
/// Craft machine: belt intake → timed recipe → emit onto outward belts.
/// Used for the forno, the assembler and the machines of the «Ricerca allargata» (advanced smelter, graphite press,
/// separator, plasticizer); its profile (<see cref="PowerMode"/>, <see cref="CraftSpeedPercent"/>, from the building
/// of content.json) and the power share of its network set the speed.
/// Multi-recipe: auto-picks the first available recipe whose inputs are buffered (Raylib parity). The available
/// recipes are those of its building whose research is done (<see cref="SetAvailableRecipes"/>). A recipe with
/// <see cref="RecipeDefinition.RandomOutput"/> makes one piece per craft (<see cref="PickRandomOutput(RecipeDefinition, long, long, long)"/>).
/// </summary>
public sealed class Crafter
{
    public const int Size = 2;
    public const int FootprintArea = Size * Size;
    public const int OutputTileCount = Size * 4;
    public const string SmelterBuildingId = "smelter";
    public const string AssemblerBuildingId = "assembler";
    public const string SmelterAdvancedId = "smelter-advanced";
    public const string GraphitePressId = "graphite-press";
    public const string SeparatorId = "separator";
    public const string PlasticizerId = "plasticizer";

    /// <summary>Legacy alias — prefer <see cref="SmelterBuildingId"/>.</summary>
    public const string BuildingId = SmelterBuildingId;

    public const string FuelItemId = "coal";
    public const int FuelBufferCapacity = 8;
    /// <summary>Seconds of coal-only craft time from one fuel unit (Raylib parity).</summary>
    public const float SecondsPerFuel = 6f;

    private readonly Dictionary<string, int> inputBuffer = new(StringComparer.Ordinal);
    private readonly Queue<string> outputQueue = new();
    private RecipeDefinition activeRecipe;

    public Crafter(
        GridPosition position,
        Direction direction,
        RecipeDefinition recipe,
        string buildingId = SmelterBuildingId,
        IReadOnlyList<RecipeDefinition>? availableRecipes = null,
        long id = 0,
        CraftPowerMode? powerMode = null,
        int craftSpeedPercent = 100)
    {
        Id = id;
        Position = position;
        Direction = direction;
        AvailableRecipes = availableRecipes is { Count: > 0 }
            ? availableRecipes
            : [recipe];
        activeRecipe = AvailableRecipes.FirstOrDefault(r => r.Id == recipe.Id) ?? AvailableRecipes[0];
        DefinitionId = string.IsNullOrWhiteSpace(buildingId) ? SmelterBuildingId : buildingId;
        PowerMode = powerMode ?? DefaultPowerMode(DefinitionId);
        CraftSpeedPercent = Math.Max(1, craftSpeedPercent);
    }

    /// <summary>
    /// A craft machine of <paramref name="buildingId"/> with the profile of its content definition
    /// (<see cref="FactoryContent.RecipesFor"/>, <see cref="BuildingDefinition.PowerMode"/>,
    /// <see cref="BuildingDefinition.CraftSpeedPercent"/>); a building without recipes in the content keeps the
    /// <see cref="DefaultPowerMode"/> at 1×.
    /// </summary>
    public static Crafter Create(
        FactoryContent content,
        GridPosition position,
        Direction direction,
        RecipeDefinition recipe,
        string buildingId,
        long id = 0)
    {
        var definition = content.FindBuilding(buildingId);
        return definition is { IsCrafter: true }
            ? new Crafter(position, direction, recipe, buildingId, content.RecipesFor(buildingId), id,
                definition.PowerMode, definition.CraftSpeedPercent)
            : new Crafter(position, direction, recipe, buildingId, null, id);
    }

    /// <summary>The power mode of a crafter built without a profile: the assembler boosts, every other burns coal or uses power.</summary>
    public static CraftPowerMode DefaultPowerMode(string buildingId) =>
        buildingId == AssemblerBuildingId ? CraftPowerMode.Boost : CraftPowerMode.CoalOrPower;

    /// <summary>Stable entity id assigned by <see cref="Factory"/> at creation (saved).</summary>
    public long Id { get; }

    public GridPosition Position { get; private set; }
    public Direction Direction { get; private set; }
    /// <summary>The recipes it can start (those of its building whose research is done), in content order.</summary>
    public IReadOnlyList<RecipeDefinition> AvailableRecipes { get; private set; }
    public RecipeDefinition Recipe => activeRecipe;
    public string DefinitionId { get; }
    /// <summary>Convenience: this is the assembler block (its speed and power come from <see cref="PowerMode"/>).</summary>
    public bool IsAssembler => DefinitionId == AssemblerBuildingId;
    /// <summary>How it uses power (from its building's profile).</summary>
    public CraftPowerMode PowerMode { get; }
    /// <summary>Its speed in percent of the recipes' durations (100 = 1×), on top of the power mode.</summary>
    public int CraftSpeedPercent { get; }

    /// <summary>
    /// The research's machine upgrade on its speed, percent (<see cref="Upgrades.MachinePercent"/>; 0 for the machines out of
    /// the group, <see cref="Upgrades.GetsMachineBonus"/>), set by <see cref="CraftingSystem"/> every tick. The speed is
    /// multiplied by <c>(100 + BonusPercent) / 100f</c>: exactly 1 at 0.
    /// </summary>
    public int BonusPercent { get; internal set; }
    /// <summary>Coal-or-power gate (the forno): only these take coal as fuel.</summary>
    public bool UsesCoalOrPower => PowerMode == CraftPowerMode.CoalOrPower;
    public float Progress { get; private set; }
    public bool IsCrafting { get; private set; }
    /// <summary>True only on ticks where the craft actually progressed (derived, never saved). <see cref="IsCrafting"/> stays true while stalled.</summary>
    public bool IsWorking { get; private set; }
    public bool IsPowered { get; private set; }
    public int FuelBuffer { get; private set; }
    public float BurnRemaining { get; private set; }
    public bool IsBurningFuel => BurnRemaining > 0f;
    public long ItemsCrafted { get; private set; }
    public IReadOnlyDictionary<string, int> InputBuffer => inputBuffer;
    public IReadOnlyCollection<string> OutputQueue => outputQueue;
    public int EjectIndex { get; private set; }

    /// <summary>Whether the output buffer holds a finished <paramref name="itemId"/> (an extractor can take it).</summary>
    public bool HasOutput(string itemId) => outputQueue.Contains(itemId);

    /// <summary>Takes the first finished <paramref name="itemId"/> out of the output buffer (order of the rest kept); false when there is none.</summary>
    internal bool TryTakeOutput(string itemId)
    {
        if (!outputQueue.Contains(itemId))
        {
            return false;
        }

        var count = outputQueue.Count;
        var removed = false;
        for (var i = 0; i < count; i++)
        {
            var id = outputQueue.Dequeue();
            if (!removed && id == itemId)
            {
                removed = true;
                continue;
            }

            outputQueue.Enqueue(id);
        }

        return true;
    }

    /// <summary>
    /// Replaces the recipes it can start and take inputs for (<see cref="Factory.RecipesAvailableTo"/>, after a
    /// research unlock or a restore). A recipe under way finishes; an idle machine whose shown recipe is no longer
    /// available shows the first available one.
    /// </summary>
    public void SetAvailableRecipes(IReadOnlyList<RecipeDefinition> recipes)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        AvailableRecipes = recipes;
        if (!IsCrafting && recipes.Count > 0 && !recipes.Any(r => r.Id == activeRecipe.Id))
        {
            activeRecipe = recipes[0];
        }
    }

    /// <summary>
    /// The piece a <see cref="RecipeDefinition.RandomOutput"/> craft of this machine makes now, with the game's
    /// <paramref name="seed"/>, its <see cref="Id"/> and <see cref="ItemsCrafted"/>.
    /// </summary>
    public string PickRandomOutput(RecipeDefinition recipe, long seed) =>
        PickRandomOutput(recipe, seed, Id, ItemsCrafted);

    /// <summary>
    /// The piece of a <see cref="RecipeDefinition.RandomOutput"/> recipe (its output amounts are the weights):
    /// <c>SplitMix64(seed ^ (id × 0x9E3779B97F4A7C15) ^ itemsCrafted)</c> modulo the sum of the weights, then the
    /// outputs walked in content order. Integers only: the same game draws the same pieces everywhere.
    /// </summary>
    public static string PickRandomOutput(RecipeDefinition recipe, long seed, long id, long itemsCrafted)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ulong total = 0;
        foreach (var output in recipe.Outputs)
        {
            total += (ulong)Math.Max(0, output.Amount);
        }

        if (total == 0)
        {
            throw new InvalidOperationException($"Ricetta '{recipe.Id}': nessun peso per l'uscita a caso.");
        }

        var roll = SplitMix64(unchecked((ulong)seed ^ ((ulong)id * GoldenGamma) ^ (ulong)itemsCrafted)) % total;
        foreach (var output in recipe.Outputs)
        {
            var weight = (ulong)Math.Max(0, output.Amount);
            if (roll < weight)
            {
                return output.ItemId;
            }

            roll -= weight;
        }

        return recipe.Outputs[^1].ItemId; // unreachable: roll < total
    }

    private const ulong GoldenGamma = 0x9E3779B97F4A7C15UL;

    private static ulong SplitMix64(ulong x)
    {
        unchecked
        {
            x += GoldenGamma;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }

    public void Relocate(GridPosition position, Direction direction)
    {
        Position = position;
        Direction = direction;
    }

    public void RestoreCraftState(
        float progress,
        bool isCrafting,
        IReadOnlyDictionary<string, int>? inputs,
        IEnumerable<string>? outputs,
        int ejectIndex,
        long itemsCrafted = 0,
        int fuelBuffer = 0,
        float burnRemaining = 0f)
    {
        Progress = Math.Clamp(progress, 0f, 1f);
        IsCrafting = isCrafting;
        inputBuffer.Clear();
        if (inputs is not null)
        {
            foreach (var (id, amount) in inputs)
            {
                if (amount > 0)
                {
                    inputBuffer[id] = amount;
                }
            }
        }

        outputQueue.Clear();
        if (outputs is not null)
        {
            foreach (var id in outputs)
            {
                outputQueue.Enqueue(id);
            }
        }

        EjectIndex = ((ejectIndex % OutputTileCount) + OutputTileCount) % OutputTileCount;
        ItemsCrafted = Math.Max(0, itemsCrafted);
        if (UsesCoalOrPower)
        {
            FuelBuffer = Math.Clamp(fuelBuffer, 0, FuelBufferCapacity);
            BurnRemaining = Math.Max(0f, burnRemaining);
        }
        else
        {
            FuelBuffer = 0;
            BurnRemaining = 0f;
        }
    }

    /// <summary>Puts a finished <paramref name="itemId"/> at the end of the output queue (a replaced machine's pieces).</summary>
    internal void AddOutput(string itemId) => outputQueue.Enqueue(itemId);

    /// <summary>Whether <see cref="TryAcceptFuel"/> would take one <paramref name="itemId"/> (changes nothing).</summary>
    public bool CanAcceptFuel(string itemId) =>
        UsesCoalOrPower && itemId == FuelItemId && FuelBuffer < FuelBufferCapacity;

    public bool TryAcceptFuel(string itemId)
    {
        if (!CanAcceptFuel(itemId))
        {
            return false;
        }

        FuelBuffer++;
        return true;
    }

    /// <summary>Demo/self-test: fill coal buffer so forno can craft without a live gen.</summary>
    public void SeedFuel(int units = FuelBufferCapacity)
    {
        if (!UsesCoalOrPower)
        {
            return;
        }

        FuelBuffer = Math.Clamp(units, 0, FuelBufferCapacity);
    }

    public IEnumerable<GridPosition> OccupiedTiles()
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                yield return new GridPosition(Position.X + x, Position.Y + y);
            }
        }
    }

    public bool Occupies(GridPosition tile)
    {
        foreach (var t in OccupiedTiles())
        {
            if (t.Equals(tile))
            {
                return true;
            }
        }

        return false;
    }

    public GridPosition OutputTileAt(int index)
    {
        var i = ((index % OutputTileCount) + OutputTileCount) % OutputTileCount;
        var edge = DirectionMath.All[i / Size];
        var offset = i % Size;
        return edge switch
        {
            Direction.North => new GridPosition(Position.X + offset, Position.Y - 1),
            Direction.East => new GridPosition(Position.X + Size, Position.Y + offset),
            Direction.South => new GridPosition(Position.X + offset, Position.Y + Size),
            Direction.West => new GridPosition(Position.X - 1, Position.Y + offset),
            _ => Position
        };
    }

    public bool TryAccept(string itemId)
    {
        if (!CanAccept(itemId))
        {
            return false;
        }

        inputBuffer[itemId] = inputBuffer.GetValueOrDefault(itemId) + 1;
        return true;
    }

    /// <summary>Whether <see cref="TryAccept"/> would take one <paramref name="itemId"/> (changes nothing).</summary>
    public bool CanAccept(string itemId)
    {
        var maxNeeded = 0;
        foreach (var recipe in AvailableRecipes)
        {
            var needed = recipe.Inputs.FirstOrDefault(entry => entry.ItemId == itemId);
            if (needed is not null)
            {
                maxNeeded = Math.Max(maxNeeded, needed.Amount);
            }
        }

        if (maxNeeded <= 0)
        {
            return false;
        }

        var have = inputBuffer.GetValueOrDefault(itemId);
        // Cap buffer at 4× the largest single-recipe need (matches prior single-recipe headroom).
        return have < maxNeeded * 4;
    }

    /// <summary>Pull ready items from belts that point into the footprint.</summary>
    public int AcceptFromBelts(BeltGrid belts)
    {
        var accepted = 0;
        foreach (var cell in belts.Cells.Values)
        {
            // A belt hands over at its output tile, a junction at the far side of each queue.
            for (var index = 0; index < cell.OutputTargetCount; index++)
            {
                var target = cell.OutputTarget(index);
                if (!Occupies(target))
                {
                    continue;
                }

                while (cell.PeekOutputToward(target) is { } item)
                {
                    var took = UsesCoalOrPower && item.ItemId == FuelItemId
                        ? TryAcceptFuel(item.ItemId)
                        : TryAccept(item.ItemId);
                    if (!took)
                    {
                        break;
                    }

                    cell.RemoveOutputToward(target);
                    accepted++;
                }
            }
        }

        return accepted;
    }

    /// <summary>
    /// First half of a tick (<see cref="PowerDemandSystem"/>, before the power balance): takes what the belts bring and
    /// starts a recipe when it can, so <see cref="WantsPower"/> says whether it works this tick.
    /// </summary>
    public void TakeInputs(BeltGrid belts)
    {
        AcceptFromBelts(belts);
        if (!IsCrafting)
        {
            TryStartCraft();
        }
    }

    /// <summary>
    /// True while a recipe is under way: the machine asks its network for its power use this tick (never with
    /// <see cref="CraftPowerMode.None"/>).
    /// </summary>
    public bool WantsPower => IsCrafting && PowerMode != CraftPowerMode.None;

    /// <summary>Forno only: coal in the buffer or burning, so it can work without power.</summary>
    public bool HasCoal => UsesCoalOrPower && (FuelBuffer > 0 || BurnRemaining > 0f);

    /// <summary>
    /// True when this machine's power use is in its network's demand this tick (set by the power systems, never
    /// saved): a machine that did not ask gets no power.
    /// </summary>
    public bool PowerRequested { get; internal set; }

    /// <summary>
    /// True when the forno, given <paramref name="powerBp"/>, burns coal instead (1.2 × s &lt; 1 and coal at hand).
    /// </summary>
    public bool PrefersCoal(int powerBp) => HasCoal && 12L * powerBp < 100_000;

    /// <summary>
    /// One tick with <paramref name="powerBp"/> (0–10 000) of its power use, by <see cref="PowerMode"/>. Boost
    /// (assembler): always works, speed 1 + 0.2 × s. Coal or power (forno): speed 1.2 × s with power; with coal and
    /// 1.2 × s &lt; 1 it burns coal at speed 1; without either it stalls. Required: speed s, stalled at 0. None: speed 1.
    /// Every speed is then × <see cref="CraftSpeedPercent"/> / 100 and × (100 + <see cref="BonusPercent"/>) / 100. <paramref name="randomSeed"/> is the game's seed
    /// (<see cref="TerrainMap.Seed"/>, 0 without terrain) for the recipes with a random output.
    /// </summary>
    public void Tick(
        float deltaSeconds,
        BeltGrid belts,
        ref long nextItemId,
        int powerBp = 0,
        Func<string, bool>? tryDeliverAdjacent = null,
        long randomSeed = 0)
    {
        TakeInputs(belts);

        var bp = Math.Clamp(powerBp, 0, 10_000);
        IsPowered = false;
        IsWorking = false;
        if (IsCrafting)
        {
            var canAdvance = false;
            var speed = 1f;
            switch (PowerMode)
            {
                case CraftPowerMode.CoalOrPower:
                    if (PrefersCoal(bp) && TickFuel(deltaSeconds))
                    {
                        canAdvance = true;
                    }
                    else if (bp > 0)
                    {
                        canAdvance = true;
                        IsPowered = true;
                        speed = 12f * bp / 100_000f;
                    }

                    break;
                case CraftPowerMode.Boost:
                    canAdvance = true;
                    IsPowered = bp > 0;
                    speed = 1f + bp / 50_000f;
                    break;
                case CraftPowerMode.Required:
                    if (bp > 0)
                    {
                        canAdvance = true;
                        IsPowered = true;
                        speed = bp / 10_000f;
                    }

                    break;
                default:
                    canAdvance = true;
                    break;
            }

            if (canAdvance)
            {
                IsWorking = true;
                // × 1 exactly at 100%: the forno and the assembler keep their arithmetic.
                AdvanceCraft(deltaSeconds * (speed * (CraftSpeedPercent / 100f) * Upgrades.Factor(BonusPercent)), randomSeed);
            }
        }

        EmitOutputs(belts, ref nextItemId, tryDeliverAdjacent);
    }

    private void EmitOutputs(
        BeltGrid belts,
        ref long nextItemId,
        Func<string, bool>? tryDeliverAdjacent)
    {
        while (outputQueue.Count > 0)
        {
            var itemId = outputQueue.Peek();
            if (tryDeliverAdjacent?.Invoke(itemId) == true)
            {
                outputQueue.Dequeue();
                continue;
            }

            if (!TryInsertOutward(belts, itemId, ref nextItemId))
            {
                return;
            }

            outputQueue.Dequeue();
        }
    }

    /// <summary>Burns coal; true while forno can craft on carbone this tick.</summary>
    public bool TickFuel(float deltaSeconds)
    {
        if (!UsesCoalOrPower)
        {
            return false;
        }

        if (BurnRemaining <= 0f)
        {
            if (FuelBuffer <= 0)
            {
                return false;
            }

            FuelBuffer--;
            BurnRemaining = SecondsPerFuel;
        }

        BurnRemaining = Math.Max(0f, BurnRemaining - deltaSeconds);
        return true;
    }

    private void AdvanceCraft(float deltaSeconds, long randomSeed)
    {
        if (!IsCrafting)
        {
            return;
        }

        Progress += deltaSeconds / Math.Max(0.05f, Recipe.DurationSeconds);
        if (Progress < 1f)
        {
            return;
        }

        if (Recipe.RandomOutput)
        {
            // One piece, drawn before the count moves on (the count is part of the draw).
            outputQueue.Enqueue(PickRandomOutput(Recipe, randomSeed));
            ItemsCrafted++;
        }
        else
        {
            foreach (var output in Recipe.Outputs)
            {
                for (var n = 0; n < output.Amount; n++)
                {
                    outputQueue.Enqueue(output.ItemId);
                }

                ItemsCrafted += output.Amount;
            }
        }

        IsCrafting = false;
        Progress = 0f;
    }

    private bool TryStartCraft()
    {
        if (IsCrafting || outputQueue.Count > 0)
        {
            return false;
        }

        RecipeDefinition? chosen = null;
        foreach (var recipe in AvailableRecipes)
        {
            if (recipe.Inputs.All(entry => inputBuffer.GetValueOrDefault(entry.ItemId) >= entry.Amount))
            {
                chosen = recipe;
                break;
            }
        }

        if (chosen is null)
        {
            return false;
        }

        activeRecipe = chosen;
        foreach (var entry in chosen.Inputs)
        {
            var left = inputBuffer.GetValueOrDefault(entry.ItemId) - entry.Amount;
            if (left <= 0)
            {
                inputBuffer.Remove(entry.ItemId);
            }
            else
            {
                inputBuffer[entry.ItemId] = left;
            }
        }

        IsCrafting = true;
        Progress = 0f;
        return true;
    }

    private bool TryInsertOutward(BeltGrid belts, string itemId, ref long nextItemId)
    {
        var start = EjectIndex;
        for (var step = 0; step < OutputTileCount; step++)
        {
            var slot = (start + step) % OutputTileCount;
            var outputPosition = OutputTileAt(slot);
            if (!belts.TryGet(outputPosition, out var cell))
            {
                continue;
            }

            // Outward: next cell after belt must not re-enter footprint (a junction sends it on away from the building, a
            // router, a sorter or a gate never hands it back where it came from).
            var next = outputPosition.Step(cell.Direction);
            if (cell.Kind is not (LogisticsKind.Junction or LogisticsKind.Router) && !cell.PassesThrough && Occupies(next))
            {
                continue;
            }

            // Source: the footprint tile beside the output tile (an armored belt checks it).
            var source = outputPosition.Step(DirectionMath.Opposite(DirectionMath.All[slot / Size]));
            if (!belts.TryInsert(outputPosition, new TransportedItem(nextItemId, itemId), source: source))
            {
                continue;
            }

            nextItemId++;
            EjectIndex = (slot + 1) % OutputTileCount;
            return true;
        }

        return false;
    }
}
