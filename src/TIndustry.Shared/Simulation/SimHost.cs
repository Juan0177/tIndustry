namespace TIndustry.Shared;

/// <summary>
/// Local server: queues player commands, runs fixed ticks and reports each command's outcome.
/// At the start of every tick it applies that tick's commands in arrival order, validating each
/// against the state at that moment (so in co-op a command can fail because another player
/// spent the resources first), then advances the simulation one <see cref="Factory.Step"/>.
/// </summary>
public sealed class SimHost
{
    private readonly Factory factory;
    private readonly SimulationClock clock = new();
    private readonly List<SimCommand> pending = [];

    public SimHost(Factory factory)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    /// <summary>Canonical snapshot bytes of the current state.</summary>
    public byte[] CreateSnapshot() => Snapshot.Write(factory.State);

    /// <summary>FNV-1a 64 of the canonical snapshot.</summary>
    public ulong Checksum() => Snapshot.Checksum(CreateSnapshot());

    /// <summary>
    /// Host resuming from a snapshot (empty command queue, fresh clock); <paramref name="mapsDirectory"/> is the
    /// folder of the campaign map files.
    /// </summary>
    public static SimHost FromSnapshot(FactoryContent content, byte[] snapshot, string? mapsDirectory = null) =>
        new(new Factory(Snapshot.Read(content, snapshot, mapsDirectory)));

    /// <summary>Read-only view of the game for graphics and HUD.</summary>
    public IGameView State => factory;

    /// <summary>
    /// Commands submitted but not yet applied, in submit order (read-only). The client uses it to
    /// derive the "effective" value of a toggle/cycle when the same input arrives twice in one tick.
    /// </summary>
    public IReadOnlyList<SimCommand> Pending => pending.AsReadOnly();

    /// <summary>
    /// Change in money caused by the command currently being reported by <see cref="CommandApplied"/>
    /// (its own effect only, e.g. one sale's proceeds). Meaningful inside that event only.
    /// </summary>
    public int LastCommandMoneyDelta { get; private set; }

    /// <summary>Raised when a command has been applied (before that tick's step).</summary>
    public event Action<SimCommand>? CommandApplied;

    /// <summary>Raised with the refusal (code and arguments) when a command is refused; the state is unchanged.</summary>
    public event Action<SimCommand, Refusal>? CommandRejected;

    /// <summary>
    /// Raised after each tick for every <see cref="SimEvent"/> the systems queued during it, in order
    /// (plans dropped, sites finished). Same handler-exception policy as <see cref="CommandApplied"/>.
    /// </summary>
    public event Action<SimEvent>? EventRaised;

    /// <summary>Queues <paramref name="command"/>; with <c>Tick == 0</c> it is applied on the next tick.</summary>
    public void Submit(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Tick == 0)
        {
            command = command with { Tick = factory.CurrentTick + 1 };
        }

        pending.Add(command);
    }

    /// <summary>Sub-tick fraction of the clock (<see cref="SimulationClock.Alpha"/>): visual interpolation only.</summary>
    public double TickAlpha => clock.Alpha;

    /// <summary>True when the last <see cref="Advance"/> dropped ticks over the per-frame cap (a hitch).</summary>
    public bool TicksDropped => clock.DroppedTicks;

    /// <summary>
    /// Clock speed (<see cref="SimulationClock.Speed"/>: 1, 5, 10 or 20; others throw). Frame time counts this many
    /// times and the per-frame tick cap scales with it; the ticks themselves are unchanged, so the result is too.
    /// </summary>
    public int Speed
    {
        get => clock.Speed;
        set => clock.Speed = value;
    }

    /// <summary>
    /// Accumulates frame time (× <see cref="Speed"/>) and runs the ticks due (at most
    /// <see cref="SimulationClock.MaxTicksThisFrame"/>). Returns the number of ticks run; a paused game passes 0 (or
    /// does not call it) and its submitted commands stay queued until ticks run again.
    /// </summary>
    /// <remarks>
    /// Handler-exception policy: an exception thrown by a <see cref="CommandApplied"/> /
    /// <see cref="CommandRejected"/> / <see cref="EventRaised"/> subscriber never interrupts the simulation. Every subscriber is
    /// called, every due command is applied and every tick of the frame runs; the exceptions are
    /// collected and rethrown together as one <see cref="AggregateException"/> when
    /// <see cref="Advance"/> has finished. The host stays consistent and usable afterwards.
    /// </remarks>
    public int Advance(double frameSeconds)
    {
        var ticks = clock.Accumulate(frameSeconds);
        List<Exception>? handlerErrors = null;
        for (var i = 0; i < ticks; i++)
        {
            RunTick(ref handlerErrors);
        }

        if (handlerErrors is not null)
        {
            throw new AggregateException("Un gestore di eventi di SimHost ha lanciato un'eccezione.", handlerErrors);
        }

        return ticks;
    }

    /// <summary>
    /// Runs exactly <paramref name="ticks"/> ticks now, ignoring frame time and the per-frame cap
    /// (scripted setup, tools). Same handler-exception policy as <see cref="Advance"/>.
    /// </summary>
    public int AdvanceTicks(int ticks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);
        List<Exception>? handlerErrors = null;
        for (var i = 0; i < ticks; i++)
        {
            RunTick(ref handlerErrors);
        }

        if (handlerErrors is not null)
        {
            throw new AggregateException("Un gestore di eventi di SimHost ha lanciato un'eccezione.", handlerErrors);
        }

        return ticks;
    }

    private void RunTick(ref List<Exception>? handlerErrors)
    {
        var tick = factory.CurrentTick + 1;
        // Due commands in arrival order (late ones included); later ones stay queued.
        var due = new List<SimCommand>();
        pending.RemoveAll(cmd =>
        {
            if (cmd.Tick > tick)
            {
                return false;
            }

            due.Add(cmd);
            return true;
        });

        // Events raised by commands (a sale) would be cleared by the tick: keep them for the drain below.
        var commandEvents = new List<SimEvent>();
        foreach (var command in due)
        {
            var moneyBefore = factory.Wallet.Money;
            var reason = Apply(command);
            if (reason is null)
            {
                LastCommandMoneyDelta = factory.Wallet.Money - moneyBefore;
                Raise(CommandApplied, h => h(command), ref handlerErrors);
            }
            else
            {
                Raise(CommandRejected, h => h(command, reason), ref handlerErrors);
            }

            commandEvents.AddRange(factory.State.Events);
            factory.State.Events.Clear();
        }

        factory.Step();

        var events = factory.State.Events;
        if (events.Count == 0 && commandEvents.Count == 0)
        {
            return;
        }

        // Drain first: handlers see a stable list and the next tick starts clean.
        var raised = commandEvents.Concat(events).ToArray();
        events.Clear();
        foreach (var simEvent in raised)
        {
            Raise(EventRaised, h => h(simEvent), ref handlerErrors);
        }
    }

    /// <summary>Calls each subscriber separately so one failing handler cannot skip the others.</summary>
    private static void Raise<THandler>(
        THandler? handlers, Action<THandler> invoke, ref List<Exception>? errors)
        where THandler : Delegate
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                invoke((THandler)handler);
            }
            catch (Exception ex)
            {
                (errors ??= []).Add(ex);
            }
        }
    }

    /// <summary>Validates and applies one command; returns null when applied, else the reason.</summary>
    private Refusal? Apply(SimCommand command) => command switch
    {
        PlaceBelt belt => ApplyPlaceBelt(belt),
        PlaceBuilding building => ApplyPlaceBuilding(building),
        Remove remove => ApplyRemove(remove),
        UnlockStructure unlock => ApplyUnlock(unlock),
        Sell sell => ApplySell(sell),
        SellAll sellAll => ApplySellAll(sellAll),
        SetAutoSell autoSell => ApplySetAutoSell(autoSell),
        SetAutoSellWhenFull whenFull => ApplySetAutoSellWhenFull(whenFull),
        SetBlockFilter filter => ApplySetBlockFilter(filter),
        TogglePowerLink link => factory.TogglePowerLink(link.FromNodeId, link.ToEntityId),
        SetDroneInput input => ApplySetDroneInput(input),
        SetMining mining => ApplySetMining(mining),
        _ => RefusalCode.InvalidCommand
    };

    private Refusal? ApplySetDroneInput(SetDroneInput command)
    {
        if (command.Dx is < -1 or > 1 || command.Dy is < -1 or > 1
            || factory.BuilderOf(command.PlayerId) is not { } builder)
        {
            return RefusalCode.InvalidCommand;
        }

        builder.InputX = command.Dx;
        builder.InputY = command.Dy;
        return null;
    }

    private Refusal? ApplySetMining(SetMining command)
    {
        if (factory.BuilderOf(command.PlayerId) is not { } builder)
        {
            return RefusalCode.InvalidCommand;
        }

        if (command.Tile is not { } tile)
        {
            builder.MiningTile = null;
            builder.MiningProgress = 0;
            return null;
        }

        if (HandMiningSystem.Refusal(factory, builder, tile) is { } refusal)
        {
            return refusal;
        }

        if (builder.MiningTile != tile)
        {
            builder.MiningTile = tile;
            builder.MiningProgress = 0;
        }

        return null;
    }

    private Refusal? ApplyPlaceBelt(PlaceBelt command)
    {
        var spec = BuildSpec.FromCommand(command);
        if (!factory.IsValidSpec(spec))
        {
            return RefusalCode.InvalidCommand;
        }

        // Only a plain belt's line crosses: a junction would cut a stack conveyor's line.
        var crosses = command.Crossing && factory.Content.FindConveyor(spec.StructureId)?.Kind == LogisticsKind.Belt;
        if (crosses && factory.BeltCrossingAt(spec.Origin, spec.Direction) == BeltCrossing.Junction)
        {
            return ApplyAutoJunction(command.PlayerId, spec.Origin, spec.Direction);
        }

        // A dragged belt line goes on through a junction: it already crosses, as the auto-junction would have made it.
        if (crosses
            && factory.Belts.TryGet(spec.Origin, out var crossed)
            && crossed.Kind == LogisticsKind.Junction
            && factory.BeltOverBeltAt(spec.Origin, spec.Direction, spec.StructureId) != BeltOverBelt.None)
        {
            return null;
        }

        // Logistics over logistics (a locked crossing too: the crossed line then merges into the new one).
        if (OverLogistics(spec, out var outcome))
        {
            return outcome;
        }

        if (factory.State.Rules.InstantBuild)
        {
            return CheckBuildable(spec.StructureId, multiplicity: 1)
                ?? PlacedOrRefused(factory.PlaceInstant(spec, charge: true), spec);
        }

        return QueuePlan(command.PlayerId, spec);
    }

    /// <summary>
    /// Mindustry's replace of a 1×1 logistics block by another, or of the buildings of a family by one of theirs
    /// (<see cref="Factory.BeltOverBeltAt"/>), in both build modes: the same block does nothing, the same belt facing
    /// another way turns at once, another block with instant build replaces at once (paying the difference). True when it decided the outcome; false lets the command go on
    /// (a plain placement, or a plan that the drone turns into a replacement site, <see cref="QueuePlan"/>).
    /// </summary>
    private bool OverLogistics(BuildSpec spec, out Refusal? outcome)
    {
        outcome = null;
        switch (factory.BeltOverBeltAt(spec.Origin, spec.Direction, spec.StructureId))
        {
            // The same machine asked with another recipe is no "nothing to do": it goes on to the usual Occupied refusal.
            case BeltOverBelt.Same when spec.RecipeId is { } recipe
                && factory.TryGetSpecAt(spec.Origin, out var under, out _)
                && !string.Equals(under.RecipeId, recipe, StringComparison.Ordinal):
                return false;
            case BeltOverBelt.Same:
                return true;
            case BeltOverBelt.Rotate:
                outcome = factory.TryRotateBelt(spec.Origin, spec.Direction) ? null : RefusalCode.Occupied;
                return true;
            case BeltOverBelt.Replace when factory.State.Rules.InstantBuild:
                outcome = factory.IsStructureUnlocked(spec.StructureId)
                    ? Built(factory.TryReplaceInstant(spec))
                    : new Refusal(RefusalCode.Locked, spec.StructureId);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// A junction takes the place of the belt on <paramref name="tile"/>. Instant build: the belt is removed (with
    /// today's refund) and the junction placed and paid. With plans: the drone first takes the belt apart (a
    /// breaking plan, as a Remove would queue) and then builds the junction (a plan right after it).
    /// </summary>
    private Refusal? ApplyAutoJunction(int playerId, GridPosition tile, Direction direction)
    {
        var junction = BuildSpec.FromCommand(new PlaceBuilding(playerId, BuildingKind.Junction, tile, direction));
        // Checked before anything changes: research and, in both modes, that the Core can pay the junction now
        // (a plan would otherwise take the belt apart and then wait for resources).
        if (CheckBuildable(junction.StructureId, multiplicity: 1) is { } refusal)
        {
            return refusal;
        }

        if (factory.State.Rules.InstantBuild)
        {
            return factory.TryReplaceBeltWithJunction(tile, junction) ? Built(null) : RefusalCode.Occupied;
        }

        // BeltCrossingAt already refused a planned (or marked) tile; the belt must still be there.
        if (!factory.TryGetSpecAt(tile, out var belt, out _) || IsBreakingPlanned(belt))
        {
            return RefusalCode.Occupied;
        }

        var builder = factory.BuilderOf(playerId);
        if (builder is null)
        {
            return RefusalCode.InvalidCommand;
        }

        builder.PlanQueue.Add(new BuildPlan(belt with { Origin = tile }, Breaking: true));
        builder.PlanQueue.Add(new BuildPlan(junction, Breaking: false));
        return null;
    }

    private Refusal? ApplyPlaceBuilding(PlaceBuilding command)
    {
        if (BuildSpec.StructureIdFor(command.Kind) is null)
        {
            return RefusalCode.InvalidCommand;
        }

        if (BuildSpec.IsCoreUpgrade(command.Kind))
        {
            return ApplyCoreUpgrade(command);
        }

        // Unknown recipe for forno / assembler: invalid before the research and resource checks.
        var spec = BuildSpec.FromCommand(command);
        if (!factory.IsValidSpec(spec))
        {
            return RefusalCode.InvalidCommand;
        }

        // A junction, router, sorter or gate over another 1×1 logistics block; a building over those of its family.
        if (OverLogistics(spec, out var outcome))
        {
            return outcome;
        }

        // The market screen (one per game, touching the Core) is checked in both modes, planned screens included; a
        // locked one is refused as usual below.
        if (command.Kind == BuildingKind.MarketScreen && factory.IsStructureUnlocked(spec.StructureId))
        {
            if (!factory.CanPlace(spec, out var reason))
            {
                return reason ?? RefusalCode.Occupied;
            }

            if (factory.MarketScreenRefusal(spec, countPlans: true) is { } screen)
            {
                return screen;
            }
        }

        if (!factory.State.Rules.InstantBuild)
        {
            return QueuePlan(command.PlayerId, spec);
        }

        var multiplicity = BuildSpec.IsBridge(command.Kind) ? 2 : 1;
        return CheckBuildable(spec.StructureId, multiplicity)
            ?? PlacedOrRefused(factory.PlaceInstant(spec, charge: true), spec);
    }

    /// <summary>
    /// Queues a build plan on the player's drone: the structure must be unlocked and its cells free of
    /// blocks, belts, sites and other players' plans. Resources are not checked (the site waits for them).
    /// </summary>
    private Refusal? QueuePlan(int playerId, BuildSpec spec)
    {
        if (!factory.IsStructureUnlocked(spec.StructureId))
        {
            return new Refusal(RefusalCode.Locked, spec.StructureId);
        }

        // A logistics block over another free 1×1 logistics block, or a building over the free buildings of its family
        // inside its footprint: the drone will replace them (BuilderSystem.BeginWork).
        var replaces = factory.BeltOverBeltAt(spec.Origin, spec.Direction, spec.StructureId) == BeltOverBelt.Replace;
        if (!replaces && !factory.CanPlace(spec, out var reason))
        {
            return reason ?? RefusalCode.Occupied;
        }

        foreach (var tile in factory.Footprint(spec))
        {
            if (factory.IsPlannedTile(tile))
            {
                return RefusalCode.Occupied;
            }
        }

        // A game without the player's drone cannot take plans (new games always have player 0's).
        var builder = factory.BuilderOf(playerId);
        if (builder is null)
        {
            return RefusalCode.InvalidCommand;
        }

        builder.PlanQueue.Add(new BuildPlan(spec, Breaking: false));
        return null;
    }

    /// <summary>
    /// Instant build: removes the building, else the belt piece, with today's refund. Otherwise, in order:
    /// cancels the player's not yet started plan covering the tile (a breaking plan from any cell of its
    /// block, but not with <see cref="Remove.OnlyMark"/>); cancels a site under construction (100% of what it
    /// spent comes back); leaves a site being taken apart alone (silent refusal); queues a breaking plan for a
    /// block or belt piece (once); refuses silently on an empty tile.
    /// </summary>
    private Refusal? ApplyRemove(Remove command)
    {
        var tile = command.Tile;
        if (factory.State.Rules.InstantBuild)
        {
            return factory.TryRemoveBuildingAt(tile) || factory.TryRemoveBelt(tile)
                ? null
                : RefusalCode.NothingToRemove;
        }

        var builder = factory.BuilderOf(command.PlayerId);
        if (builder is not null && TryCancelQueuedPlan(builder, tile, cancelBreaking: !command.OnlyMark))
        {
            return null;
        }

        if (factory.TryGetSiteAt(tile, out var site))
        {
            if (site.Deconstructing)
            {
                // The rectangle marks the old blocks a cancelled replacement gives back; otherwise nothing changes.
                if (command.OnlyMark && site.Replaced is { } taken && builder is not null)
                {
                    foreach (var old in taken)
                    {
                        if (!builder.Plans.Any(p => p.Breaking && p.Spec.Origin == old.Spec.Origin))
                        {
                            builder.PlanQueue.Add(new BuildPlan(old.Spec, Breaking: true));
                        }
                    }

                    return null;
                }

                return RefusalCode.NothingToRemove;
            }

            Construction.Cancel(factory.State, site);
            return null;
        }

        if (!factory.TryGetSpecAt(tile, out var spec, out _))
        {
            return RefusalCode.NothingToRemove;
        }

        if (builder is null)
        {
            return RefusalCode.InvalidCommand;
        }

        if (!IsBreakingPlanned(spec))
        {
            builder.PlanQueue.Add(new BuildPlan(spec with { Origin = tile }, Breaking: true));
        }

        return null;
    }

    /// <summary>
    /// Removes the first not yet started plan of <paramref name="builder"/> covering <paramref name="tile"/>
    /// (a breaking plan covers its whole block). A plan whose site already stands (the current one, or one
    /// sent to the back of the queue while stalled) is left to the site: cancelling the site takes it apart.
    /// </summary>
    private bool TryCancelQueuedPlan(BuilderUnit builder, GridPosition tile, bool cancelBreaking)
    {
        // The first plan has started once the drone has a site for it.
        var first = builder.CurrentSiteId is null ? 0 : 1;
        for (var i = first; i < builder.Plans.Count; i++)
        {
            var plan = builder.Plans[i];
            if (plan.Breaking ? !cancelBreaking : factory.SiteOfPlan(plan) is not null)
            {
                continue;
            }

            if (factory.PlanTiles(plan).Contains(tile))
            {
                builder.PlanQueue.RemoveAt(i);
                CancelCrossingPartner(builder, plan, first);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// An auto-junction is two plans on one tile (take the belt apart, then build the junction): cancelling either
    /// cancels the other too, unless it has already started (from index <paramref name="first"/> on).
    /// </summary>
    private void CancelCrossingPartner(BuilderUnit builder, BuildPlan cancelled, int first)
    {
        var tile = cancelled.Spec.Origin;
        for (var i = first; i < builder.Plans.Count; i++)
        {
            var plan = builder.Plans[i];
            var partner = cancelled.Breaking
                ? !plan.Breaking && plan.Spec.Kind == BuildingKind.Junction
                : cancelled.Spec.Kind == BuildingKind.Junction && plan.Breaking && plan.Spec.Kind is null;
            if (partner && plan.Spec.Origin == tile && factory.SiteOfPlan(plan) is null)
            {
                builder.PlanQueue.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>True when a breaking plan of any player already targets the block <paramref name="spec"/> describes.</summary>
    private bool IsBreakingPlanned(BuildSpec spec)
    {
        foreach (var builder in factory.State.Builders)
        {
            foreach (var plan in builder.Plans)
            {
                if (plan.Breaking
                    && factory.TryGetSpecAt(plan.Spec.Origin, out var target, out _)
                    && target == spec)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Same checks, in the same order, as the client's placement.</summary>
    private Refusal? CheckBuildable(string structureId, int multiplicity)
    {
        if (!factory.IsStructureUnlocked(structureId))
        {
            return new Refusal(RefusalCode.Locked, structureId);
        }

        if (!factory.CanAffordStructure(structureId, multiplicity))
        {
            return factory.Shortfall(structureId, multiplicity) ?? new Refusal(RefusalCode.InsufficientResources, structureId);
        }

        return null;
    }

    private Refusal? PlacedOrRefused(bool placed, BuildSpec spec) =>
        placed ? Built(null) : new Refusal(factory.RefusalReason(spec));

    /// <summary>
    /// Outcome of an instant placement: when accepted (null) a block was placed, which starts the world's time
    /// (<see cref="Factory.NoteFirstBuild"/>; with real construction the drone's site does it).
    /// </summary>
    private Refusal? Built(Refusal? outcome)
    {
        if (outcome is null)
        {
            factory.NoteFirstBuild();
        }

        return outcome;
    }

    private Refusal? ApplyUnlock(UnlockStructure command)
    {
        var structure = factory.Content.FindStructure(command.StructureId);
        if (structure is null)
        {
            return RefusalCode.InvalidCommand;
        }

        if (factory.Research.IsUnlocked(structure.Id))
        {
            return RefusalCode.AlreadyUnlocked;
        }

        if (factory.IsCampaignRewardOnly(structure))
        {
            return new Refusal(RefusalCode.CampaignRewardOnly, StructureId: structure.Id);
        }

        if (Upgrades.IsSuperseded(structure.Id, factory.Research))
        {
            return RefusalCode.UpgradeSuperseded;
        }

        if (!factory.Research.MeetsPrerequisites(structure))
        {
            return RefusalCode.MissingPrerequisites;
        }

        return factory.TryUnlockStructure(structure.Id) ? null : RefusalCode.UnlockUnaffordable;
    }

    private Refusal? ApplySell(Sell command)
    {
        if (command.Amount <= 0 || string.IsNullOrWhiteSpace(command.ItemId))
        {
            return RefusalCode.InvalidCommand;
        }

        return factory.TrySellFromWallet(command.ItemId, command.Amount, command.PlayerId) ? null : RefusalCode.SellFailed;
    }

    private Refusal? ApplySellAll(SellAll command)
    {
        // Stock and item come first: a second "sell all" of the same item finds nothing and fails plainly.
        if (factory.State.Exchange.Find(command.ItemId) is null || factory.Wallet.MaterialCount(command.ItemId) <= 0)
        {
            return RefusalCode.SellFailed;
        }

        if (factory.SellAllWaitTicks() is var wait and > 0)
        {
            return new Refusal(RefusalCode.SellAllCooldown, WaitSeconds: (int)((wait + SimulationClock.TickRate - 1) / SimulationClock.TickRate));
        }

        return factory.TrySellAll(command.ItemId, command.PlayerId) ? null : RefusalCode.SellFailed;
    }

    private Refusal? ApplySetAutoSell(SetAutoSell command)
    {
        if (factory.State.Exchange.Find(command.ItemId) is not { } item)
        {
            return RefusalCode.InvalidCommand;
        }

        item.AutoSell = command.Enabled;
        return null;
    }

    private Refusal? ApplySetAutoSellWhenFull(SetAutoSellWhenFull command)
    {
        if (factory.State.Exchange.Find(command.ItemId) is not { } item)
        {
            return RefusalCode.InvalidCommand;
        }

        item.AutoSellWhenFull = command.Enabled;
        return null;
    }

    /// <summary>
    /// The filter of a sorter, an inverted sorter or an extractor, or the item the market screen follows (null = none).
    /// Every block with a filter is a branch here; anything else, or an item the game does not know (for the screen,
    /// one the Market does not trade), is refused.
    /// </summary>
    private Refusal? ApplySetBlockFilter(SetBlockFilter command)
    {
        if (command.ItemId is { } itemId && !factory.Content.IsKnownItem(itemId))
        {
            return RefusalCode.InvalidCommand;
        }

        if (factory.Belts.TryGet(command.Tile, out var cell) && cell.Kind == LogisticsKind.Sorter)
        {
            cell.SetFilterItem(command.ItemId);
            return null;
        }

        foreach (var extractor in factory.Extractors)
        {
            if (extractor.Occupies(command.Tile))
            {
                extractor.SetFilterItem(command.ItemId);
                return null;
            }
        }

        if (factory.MarketScreen is { } screen && screen.Occupies(command.Tile))
        {
            if (command.ItemId is { } watched && factory.State.Exchange.Find(watched) is null)
            {
                return RefusalCode.InvalidCommand;
            }

            screen.WatchedItemId = command.ItemId;
            return null;
        }

        return RefusalCode.InvalidCommand;
    }

    /// <summary>
    /// Places the next Core tier's block over the Core: refused as <see cref="Factory.CoreUpgradeRefusal"/> says (last
    /// tier, one already under way, not researched, outside the map, a new cell taken), then when it is not the next
    /// tier's block (<see cref="RefusalCode.InvalidCommand"/>) or not at <see cref="Factory.CoreUpgradeSpec"/>'s origin
    /// (<see cref="RefusalCode.CoreUpgradeBlocked"/>). Instant build pays and grows the Core now (or names the
    /// shortfall); otherwise the drone gets a plan and the site takes the materials little by little.
    /// </summary>
    private Refusal? ApplyCoreUpgrade(PlaceBuilding command)
    {
        if (factory.CoreUpgradeRefusal() is { } refusal)
        {
            return refusal;
        }

        var spec = factory.CoreUpgradeSpec()!;
        if (command.Kind != spec.Kind)
        {
            return RefusalCode.InvalidCommand;
        }

        if (command.Origin != spec.Origin)
        {
            return RefusalCode.CoreUpgradeBlocked;
        }

        if (factory.State.Rules.InstantBuild)
        {
            return factory.Shortfall(spec.StructureId)
                ?? (factory.PlaceInstant(spec, charge: true) ? Built(null) : RefusalCode.CoreUpgradeBlocked);
        }

        var builder = factory.BuilderOf(command.PlayerId);
        if (builder is null)
        {
            return RefusalCode.InvalidCommand;
        }

        builder.PlanQueue.Add(new BuildPlan(spec, Breaking: false));
        return null;
    }
}
