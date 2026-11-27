using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TIndustry.Shared;

/// <summary>
/// The game methods agents call on a <see cref="SimHost"/> (simulation engine, and the client's channel): look
/// (<c>stato</c>, <c>area</c>, <c>trova</c>, <c>eventi</c>), act with the player's commands (<c>piazza</c>,
/// <c>smonta</c>, <c>ruota</c>, <c>sblocca</c>, <c>vendi</c>, <c>vendita_automatica</c>, <c>potenzia_core</c>, <c>collega</c>),
/// fly the drone (<c>muovi</c>: a held direction, or a cell it flies to tick by tick) and mine by hand (<c>scava</c>),
/// move time (<c>avanza</c>)
/// and save the journal (<c>diario</c>). Commands go through <see cref="SimHost.Submit"/>. With
/// <c>tickPerComando</c> (simulation engine) a command call also runs the tick that applies it, so its answer
/// carries the outcome; without it (game engine, where the frames run the ticks) the call answers
/// <c>inAttesa</c> and <see cref="TryFinishPending"/> gives the outcome after the next tick.
/// Every <c>ok:false</c> is an <see cref="AgentException"/>: a <see cref="RefusalCode"/> name or one of
/// <see cref="AgentCodes"/>; no other exception leaves <see cref="Call"/>.
/// </summary>
public sealed class AgentGame : IDisposable
{
    public const int MaxAreaEdge = RemovalArea.MaxEdge;
    public const int MaxListItems = 200;
    public const int MaxBufferedEvents = 500;
    public const int MaxAdvanceTicks = 60 * SimulationClock.TickRate * 10;
    private const int RecentRefusals = 10;
    private const int ListedQueueItems = 20;
    private const int PlayerId = 0;

    /// <summary><c>muovi {cella}</c> without <c>maxTick</c>: a minute of flight (1350 cells for the alpha); a longer trip asks for more.</summary>
    public const int DefaultMoveTicks = 60 * SimulationClock.TickRate;

    /// <summary><c>muovi {cella}</c> has arrived once the drone's centre is this close to the cell's centre.</summary>
    public const float ArrivalDistance = 0.5f;

    /// <summary>
    /// Dead zone of each axis while flying to a cell: half of it is wider than one tick of the fastest drone
    /// (gamma, 26.6 cells/s = 0.44 per tick), so the drone never overshoots back and forth, and inside it on both
    /// axes it is within <see cref="ArrivalDistance"/>.
    /// </summary>
    private const float SteerDeadZone = 0.25f;

    /// <summary>Methods that change the game, its time or the brush: the journal keeps only these.</summary>
    public static readonly IReadOnlySet<string> JournaledMethods = new HashSet<string>(StringComparer.Ordinal)
    {
        "piazza", "smonta", "ruota", "sblocca", "vendi", "vendita_automatica", "potenzia_core", "collega", "filtro", "avanza",
        "muovi", "scava"
    };

    private static readonly Regex JournalName = new("^[A-Za-z0-9][A-Za-z0-9_-]{0,59}(\\.json)?\\z", RegexOptions.CultureInvariant);

    // Windows device names: a file named so (any extension) opens the device instead.
    private static readonly Regex ReservedName = new(
        "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\\.|\\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    internal static readonly (char Symbol, string Meaning)[] Legend =
    [
        ('C', "Core"), ('?', "cantiere"), ('*', "piano di costruzione"),
        ('^', "nastro verso nord"), ('>', "nastro verso est"), ('v', "nastro verso sud"), ('<', "nastro verso ovest"),
        ('+', "incrocio"), ('R', "router"), ('F', "selezionatore"), ('I', "selezionatore invertito"), ('=', "ponte"),
        ('M', "minatore"), ('N', "minatore avanzato"), ('S', "forno"), ('A', "assemblatore"), ('G', "generatore"),
        ('E', "estrattore"), ('P', "nodo di energia"), ('Q', "nodo di energia T2"), ('L', "lampada"),
        ('B', "batteria"), ('K', "contenitore"), ('V', "deposito"), ('$', "schermo di borsa"),
        ('W', "fonderia avanzata"), ('H', "pressa grande"), ('X', "separatore"), ('Y', "plastificatore"),
        ('T', "trapano a impatto"), ('O', "overflow gate"), ('U', "underflow gate"),
        ('8', "nastro a pacchi verso nord"), ('6', "nastro a pacchi verso est"), ('2', "nastro a pacchi verso sud"),
        ('4', "nastro a pacchi verso ovest"), ('Z', "ponte lungo"), ('D', "pannello solare"),
        ('J', "pannello solare grande"), ('%', "generatore a combustione"), ('&', "batteria grande"),
        ('!', "struttura senza simbolo"),
        ('#', "parete"), ('~', "acqua profonda"), (',', "acqua bassa"), ('s', "pavimento di sabbia"),
        ('i', "giacimento di ferro"), ('r', "giacimento di rame"), ('k', "giacimento di carbone"),
        ('p', "giacimento di piombo"), ('t', "giacimento di titanio"), ('.', "suolo libero")
    ];

    private readonly SimHost host;
    private readonly FactoryContent content;
    private readonly CampaignCatalog? campaign;
    private readonly string? journalDirectory;
    private readonly bool tickPerCommand;
    private readonly List<SimCommand> awaiting = [];
    private readonly List<Outcome> resolved = [];
    private readonly Queue<JsonObject> unreadEvents = new();
    private readonly Queue<JsonObject> refusals = new();
    private readonly Action<SimCommand> onApplied;
    private int droppedEvents;
    private SaleResolved? lastSale;
    private Direction brush = Direction.East;
    private (List<SimCommand> Commands, Func<List<Outcome>, JsonObject> Build)? pending;
    private bool disposed;

    /// <param name="setup">How the game was made (journal header, for <c>rigioca</c>).</param>
    /// <param name="campaign">Catalog of the campaign levels, for the objectives in <c>stato</c>.</param>
    /// <param name="journalDirectory">The only folder <c>diario {nome}</c> writes into (the session's temporary profile).</param>
    /// <param name="tickPerComando">True for the simulation engine: each command call runs its tick.</param>
    public AgentGame(
        SimHost host,
        FactoryContent content,
        AgentGameSetup? setup = null,
        CampaignCatalog? campaign = null,
        string? journalDirectory = null,
        bool tickPerComando = true)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        this.campaign = campaign;
        this.journalDirectory = journalDirectory;
        tickPerCommand = tickPerComando;
        Journal = new AgentJournal { Setup = setup is null ? null : setup with { TickPerCommand = tickPerComando } };
        onApplied = c => Resolve(c, null, host.LastCommandMoneyDelta);
        host.CommandApplied += onApplied;
        host.CommandRejected += OnRejected;
        host.EventRaised += OnEvent;
    }

    public AgentJournal Journal { get; }

    public SimHost Host => host;

    /// <summary>
    /// The real game: the client's own placement direction (what the HUD shows and R turns), read by <c>stato</c> and
    /// <c>piazza</c>; with it <see cref="RotateBrush"/> turns the client's. Null: the agent's own brush (simulation).
    /// </summary>
    public Func<Direction>? ReadBrush { get; init; }

    public Action? RotateBrush { get; init; }

    /// <summary>What <see cref="Replay(AgentJournal, SimHost, CampaignCatalog?, string?)"/> could not replay exactly.</summary>
    public IReadOnlyList<string> ReplayWarnings { get; private set; } = [];

    private Direction Brush => ReadBrush?.Invoke() ?? brush;

    /// <summary>Adds an event of the transport (a game loaded, a person at the window) to what <c>eventi</c> answers.</summary>
    public void Note(JsonObject e) => Buffer(e);

    /// <summary>Takes over the unread events of <paramref name="previous"/> (the game of the same session before it changed).</summary>
    public void CarryEventsFrom(AgentGame previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        foreach (var e in previous.unreadEvents)
        {
            Buffer(e);
        }

        droppedEvents += previous.droppedEvents;
    }

    private IGameView View => host.State;

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        host.CommandApplied -= onApplied;
        host.CommandRejected -= OnRejected;
        host.EventRaised -= OnEvent;
    }

    /// <summary>Makes the game of <paramref name="journal"/>'s header again and replays the journal on it.</summary>
    public static AgentGame Replay(
        AgentJournal journal,
        FactoryContent content,
        CampaignCatalog? campaign = null,
        string? mapsDirectory = null,
        string? journalDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var setup = journal.Setup
            ?? throw new AgentException(AgentCodes.ParametriNonValidi, "Il diario non dice come era fatta la partita.");
        return Replay(journal, setup.CreateHost(content, campaign, mapsDirectory), campaign, journalDirectory);
    }

    /// <summary>Runs <paramref name="journal"/> again on <paramref name="host"/> (a new game), at the same ticks.</summary>
    public static AgentGame Replay(
        AgentJournal journal, SimHost host, CampaignCatalog? campaign = null, string? journalDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(host);
        var game = new AgentGame(
            host, host.State.Content, journal.Setup, campaign, journalDirectory, journal.Setup?.TickPerCommand ?? true);
        var warnings = new List<string>(journal.Warnings);
        foreach (var entry in journal.Entries)
        {
            AdvanceTo(host, entry.Tick);
            Tolerated(() => game.TryFinishPending(out _));
            if (entry.Replayable == false)
            {
                warnings.Add($"Tick {entry.Tick}: '{entry.Method}' fatto nel gioco vero, non rigiocabile.");
                continue;
            }

            Tolerated(() => game.Call(entry.Method, entry.Params));
        }

        Tolerated(() => game.TryFinishPending(out _));
        // The real game's time goes on after the last call (esegui, real time): replay it up to the journal's end.
        if (journal.EndTick is { } end && end > host.State.CurrentTick)
        {
            AdvanceTo(host, end);
            Tolerated(() => game.TryFinishPending(out _));
        }

        game.Journal.Warnings.AddRange(warnings);
        game.ReplayWarnings = warnings;
        return game;
    }

    private static void AdvanceTo(SimHost host, long tick)
    {
        var gap = tick - host.State.CurrentTick;
        if (gap is < 0 or > int.MaxValue)
        {
            throw new AgentException(AgentCodes.ParametriNonValidi, $"Diario fuori ordine al tick {tick}.");
        }

        host.AdvanceTicks((int)gap);
    }

    /// <summary>
    /// A refused call was refused the first time too (a command SimHost refused took its tick; a line PlacementLine
    /// refused whole sent nothing and takes none, then as now); an internal error is not.
    /// </summary>
    private static void Tolerated(Action call)
    {
        try
        {
            call();
        }
        catch (AgentException ex) when (ex.Code != AgentCodes.ErroreInterno)
        {
        }
    }

    /// <summary>One request as a response line: never throws.</summary>
    public AgentResponse Handle(AgentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return AgentResponse.Success(request.Id, Call(request.Method, request.Params));
        }
        catch (AgentException ex)
        {
            if (ex.Detail is not null)
            {
                LastInternalError = ex.Detail;
            }

            return AgentResponse.Failure(request.Id, ex);
        }
    }

    /// <summary>Full text (stack included) of the last <c>ErroreInterno</c> answered by <see cref="Handle"/>, for the transport's log.</summary>
    public string? LastInternalError { get; private set; }

    public JsonElement Call(string method, JsonElement @params)
    {
        var p = @params.ValueKind == JsonValueKind.Undefined ? AgentProtocol.EmptyObject : @params;
        var tick = View.CurrentTick;
        var journal = JournaledMethods.Contains(method);
        try
        {
            if (p.ValueKind != JsonValueKind.Object)
            {
                throw Bad("I parametri devono essere un oggetto.");
            }

            // The brush is not journaled in the real game (the player's R): the entry keeps the one the line used
            // (`pennello`, not `direzione`, which would fix the direction of every cell).
            if (method == "piazza" && !Has(p, "direzione") && !Has(p, "pennello"))
            {
                var withBrush = JsonNode.Parse(p.GetRawText())!.AsObject();
                withBrush["pennello"] = DirectionName(Brush);
                p = JsonSerializer.SerializeToElement(withBrush);
            }

            var result = JsonSerializer.SerializeToElement(Dispatch(method, p));
            if (journal)
            {
                Journal.Add(tick, method, p);
            }

            return result;
        }
        catch (AgentException ex)
        {
            // Bad parameters change nothing and stay out. A refusal is journaled: a command SimHost refused took its
            // tick; a line PlacementLine refused whole sent nothing, but stays as the agent's attempt (its replay
            // refuses it the same way and changes nothing either).
            if (journal && ex.Code != AgentCodes.ParametriNonValidi)
            {
                Journal.Add(tick, method, p);
            }

            throw;
        }
        catch (Exception ex)
        {
            if (journal && View.CurrentTick != tick)
            {
                Journal.Add(tick, method, p);
            }

            throw Internal(ex);
        }
    }

    /// <summary>
    /// Without <c>tickPerComando</c>: the outcome of the last command call once its tick has run (true), or false while
    /// it has not. Throws like <see cref="Call"/> (the refusal code) when the command was refused.
    /// </summary>
    public bool TryFinishPending(out JsonElement result)
    {
        result = default;
        if (pending is not { } call || !call.Commands.All(c => resolved.Any(o => o.Command.Equals(c))))
        {
            return false;
        }

        pending = null;
        try
        {
            result = JsonSerializer.SerializeToElement(Finish(call.Commands, call.Build));
            return true;
        }
        catch (AgentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw Internal(ex);
        }
    }

    /// <summary>Short text for the agent; the full exception (stack included) in <see cref="AgentException.Detail"/> for logs.</summary>
    private static AgentException Internal(Exception ex) =>
        new(AgentCodes.ErroreInterno, $"{ex.GetType().Name}: {ex.Message}") { Detail = ex.ToString() };

    private JsonObject Dispatch(string method, JsonElement p) => method switch
    {
        "stato" => Stato(),
        "area" => Area(p),
        "trova" => Trova(p),
        "eventi" => Eventi(),
        "catalogo" => Catalogo(),
        "piazza" => Piazza(p),
        "smonta" => Has(p, "cella") ? Single(new Remove(PlayerId, MapCell(p, "cella"))) : SmontaArea(p),
        "ruota" => Ruota(),
        "sblocca" => Single(new UnlockStructure(PlayerId, Str(p, "struttura"))),
        "vendi" => Vendi(p),
        "vendita_automatica" => VenditaAutomatica(p),
        "potenzia_core" => Single(CoreUpgradeCommand(), r => r["livello"] = View.CoreTier),
        "collega" => Collega(p),
        "filtro" => Filtro(p),
        "avanza" => Avanza(p),
        "muovi" => Muovi(p),
        "scava" => Single(new SetMining(PlayerId, Has(p, "cella") ? MapCell(p, "cella") : null), r => r["drone"] = DroneJson()),
        "diario" => Diario(p),
        _ => throw Bad($"Metodo sconosciuto: {method}.")
    };

    /// <summary>
    /// <c>potenzia_core</c>: the next tier's block over the Core, where the growth rule puts it (the player's own
    /// <see cref="PlaceBuilding"/>). At the last tier the nucleus again, which the simulation refuses as
    /// <see cref="RefusalCode.CoreMaxTier"/>.
    /// </summary>
    private PlaceBuilding CoreUpgradeCommand()
    {
        var spec = View.CoreUpgradeSpec();
        return spec is null
            ? new PlaceBuilding(PlayerId, BuildingKind.CoreNucleus, default, Direction.East)
            : new PlaceBuilding(PlayerId, spec.Kind!.Value, spec.Origin, spec.Direction);
    }

    /// <summary>
    /// <c>collega {nodo, blocco}</c>: the player's click on a selected node and then a block (<see cref="TogglePowerLink"/>):
    /// takes the laser away when it is there, else adds it. Both are cells; an empty cell sends id 0, so the simulation
    /// gives the reason (<c>InvalidCommand</c> when <c>nodo</c> is not a node, <c>PowerLinkNotPowerBlock</c>,
    /// <c>PowerLinkSameBlock</c>, <c>PowerLinkOutOfRange</c>, <c>PowerLinkNoFreeSlots</c>). Answers
    /// <c>{tick, collegato, collegamenti, massimo}</c>: whether the laser is there now and the node's lasers used and allowed.
    /// </summary>
    private JsonObject Collega(JsonElement p)
    {
        var nodeCell = MapCell(p, "nodo");
        var blockCell = MapCell(p, "blocco");
        var nodeId = EntityAt(nodeCell);
        var blockId = EntityAt(blockCell);
        return Single(new TogglePowerLink(PlayerId, nodeId, blockId), r =>
        {
            var (a, b) = nodeId < blockId ? (nodeId, blockId) : (blockId, nodeId);
            r["collegato"] = View.PowerLinks.Contains((a, b));
            r["collegamenti"] = View.PowerLinks.Count(l => l.A == nodeId || l.B == nodeId);
            if (View.PowerNodes.FirstOrDefault(n => n.Id == nodeId) is { } node)
            {
                r["massimo"] = PowerGrid.MaxLinksOf(content, node);
            }
        });
    }

    /// <summary>
    /// <c>filtro {cella, oggetto?}</c>: the player's choice in the filter panel of a sorter, an inverted sorter, an
    /// extractor or the market screen (the item it follows) (<see cref="SetBlockFilter"/>); without <c>oggetto</c> (or
    /// null) the block has no filter. Answers the filter now
    /// (<c>filtro</c>, null = none) or the refusal (<c>InvalidCommand</c>: a block without a filter, an empty cell or an
    /// unknown item).
    /// </summary>
    private JsonObject Filtro(JsonElement p)
    {
        var cell = MapCell(p, "cella");
        return Single(
            new SetBlockFilter(PlayerId, cell, OptStr(p, "oggetto")),
            r => r["filtro"] = View.Belts.TryGetValue(cell, out var block)
                ? block.FilterItemId
                : View.MarketScreen is { } screen && screen.Occupies(cell)
                    ? screen.WatchedItemId
                    : View.Extractors.FirstOrDefault(e => e.Occupies(cell))?.FilterItemId);
    }

    /// <summary>Entity id of the block on <paramref name="cell"/>; 0 when there is none.</summary>
    private long EntityAt(GridPosition cell) => View.TryGetSpecAt(cell, out _, out var id) ? id : 0;

    /// <summary>
    /// The power for <c>stato</c>, in units: totals over every network, the lasers, and each network (<c>reti</c>, by
    /// lowest member id) with its blocks, the cell of its top-left block, generation and demand per second, satisfaction
    /// in percent and its batteries' charge and capacity.
    /// </summary>
    private JsonObject EnergyJson()
    {
        static double Units(long charge) => charge / (double)BuildingDefinition.ChargePerUnit;
        static double PerSecond(long rate) => rate / 1000.0;

        // The top-left block of each network, so an agent can find it on the map.
        var cellOf = new Dictionary<int, GridPosition>();
        foreach (var (_, _, origin, _) in Buildings())
        {
            if (View.PowerNetworkOf(origin) is { } net
                && (!cellOf.TryGetValue(net.Index, out var best) || (origin.Y, origin.X).CompareTo((best.Y, best.X)) < 0))
            {
                cellOf[net.Index] = origin;
            }
        }

        var networks = View.PowerNetworks.Select(n =>
        {
            var item = new JsonObject { ["blocchi"] = n.MemberCount };
            if (cellOf.TryGetValue(n.Index, out var cell))
            {
                item["cella"] = CellJson(cell);
            }

            item["generazionePerSecondo"] = PerSecond(n.ProducedRate);
            item["richiestaPerSecondo"] = PerSecond(n.RequestedRate);
            item["soddisfazione"] = n.SatisfactionBp / 100.0;
            item["accumulata"] = Units(n.Stored);
            item["capacita"] = Units(n.Capacity);
            return item;
        }).ToList();

        var energy = new JsonObject
        {
            ["accumulata"] = Units(View.PowerNetworks.Sum(n => n.Stored)),
            ["capacita"] = Units(View.PowerNetworks.Sum(n => n.Capacity)),
            ["generazionePerSecondo"] = PerSecond(View.PowerNetworks.Sum(n => n.ProducedRate)),
            ["laser"] = View.PowerLinks.Count
        };
        PutNewest(energy, "reti", networks, newest: false, truncatedKey: "retiTroncate");
        return energy;
    }

    /// <summary>
    /// <c>vendita_automatica {oggetto, accesa, solo_a_pieno?}</c>: the item's auto-sell switch and, when
    /// <c>solo_a_pieno</c> is given, its "only when the Core is full" box too (two commands in the same tick, like two
    /// clicks of the player in the Mercato row). The first refusal is the answer.
    /// </summary>
    private JsonObject VenditaAutomatica(JsonElement p)
    {
        var item = Str(p, "oggetto");
        var on = RequiredBool(p, "accesa");
        List<SimCommand> commands = [new SetAutoSell(PlayerId, item, on)];
        if (OptBool(p, "solo_a_pieno") is { } whenFull)
        {
            commands.Add(new SetAutoSellWhenFull(PlayerId, item, whenFull));
        }

        return Command(commands, o =>
        {
            var result = Accepted(o[0], null);
            foreach (var outcome in o.Skip(1))
            {
                Accepted(outcome, null);
            }

            return result;
        });
    }

    private JsonObject Vendi(JsonElement p)
    {
        var item = Str(p, "oggetto");
        SimCommand command = OptBool(p, "tutto") == true ? new SellAll(PlayerId, item) : new Sell(PlayerId, item, Int(p, "quantita"));
        lastSale = null;
        return Command([command], o => Accepted(o[0], r =>
        {
            r["incasso"] = o[0].MoneyDelta;
            r["soldi"] = View.Wallet.Money;
            if (lastSale is { } sale)
            {
                PutSaleFlags(r, sale);
            }
        }));
    }

    private static void PutSaleFlags(JsonObject e, SaleResolved sale)
    {
        if (sale.Crash)
        {
            e["crollo"] = true;
        }

        if (sale.Attempt)
        {
            e["tentativo"] = true;
        }

        if (sale.Jackpot)
        {
            e["jackpot"] = true;
        }
    }

    /// <summary>
    /// The stock-exchange screen for <c>stato</c>: null when there is none, otherwise its top-left cell, whether it is
    /// active (touching the Core), the item it follows (null = none) and the last "sell all" it shows (null = none yet).
    /// </summary>
    private JsonObject? ScreenJson()
    {
        if (View.MarketScreen is not { } screen)
        {
            return null;
        }

        return new JsonObject
        {
            ["cella"] = CellJson(screen.Position),
            ["attivo"] = screen.Active,
            ["oggetto"] = screen.WatchedItemId,
            ["ultimo_esito"] = screen.LastResult is { } last
                ? new JsonObject
                {
                    ["oggetto"] = last.ItemId,
                    ["incasso"] = last.Income,
                    ["led"] = last.Led switch
                    {
                        ScreenLed.Blue => "blu",
                        ScreenLed.Purple => "viola",
                        _ => "giallo"
                    },
                    ["jackpot"] = last.Jackpot,
                    ["tick"] = last.Tick
                }
                : null
        };
    }

    /// <summary>
    /// The Finance modules of <paramref name="itemId"/> on its <c>stato</c> entry, each only when researched and with the
    /// screen active (<see cref="IGameView.MarketInsight"/>): <c>previsione</c> (its non-null keys and
    /// <c>vendi_ora</c>), <c>percentuale</c> over B and <c>probabilita_jackpot</c> in whole percent.
    /// </summary>
    private void AddInsight(JsonObject entry, string itemId)
    {
        var insight = View.MarketInsight(itemId);
        if (View.MarketScreen is { Active: true } && View.Research.IsUnlocked(MarketInsight.ForecastNodeId))
        {
            var forecast = new JsonObject();
            if (insight.SecondsToSpike is { } toSpike)
            {
                forecast["secondi_al_picco"] = toSpike;
            }

            forecast["vendi_ora"] = insight.SellNow;
            if (insight.SecondsToCrashEnd is { } toCrashEnd)
            {
                forecast["fine_crollo_secondi"] = toCrashEnd;
            }

            if (insight.SecondsSellAllBlocked is { } blocked)
            {
                forecast["vendi_tutto_bloccato_secondi"] = blocked;
            }

            entry["previsione"] = forecast;
        }

        if (insight.PercentOverB is { } percent)
        {
            entry["percentuale"] = percent;
        }

        if (insight.JackpotChancePercent is { } chance)
        {
            entry["probabilita_jackpot"] = chance;
        }
    }

    private static string PhaseName(MarketPhase phase) => phase switch
    {
        MarketPhase.Normal => "normale",
        MarketPhase.SpikeRise => "salita",
        MarketPhase.SpikeHold => "picco",
        MarketPhase.SpikeFall => "discesa",
        _ => "crollo"
    };

    /// <summary>
    /// The world's time for <c>stato</c>: mode, phase, light (0–1000) and whole seconds to the next change (rounded up,
    /// as the HUD counts; absent when nothing is counted).
    /// </summary>
    private JsonObject TimeJson()
    {
        var time = new JsonObject
        {
            ["modo"] = AgentRulesSetup.DayNightName(View.DayNight),
            ["fase"] = View.DayNightPhase switch
            {
                DayNightPhase.Dusk => "tramonto",
                DayNightPhase.Night => "notte",
                DayNightPhase.Dawn => "alba",
                _ => "giorno"
            },
            ["luce"] = View.Light
        };
        if (View.TicksToNextChange is { } ticks)
        {
            time["secondiAlCambio"] = (ticks + SimulationClock.TickRate - 1) / SimulationClock.TickRate;
        }

        return time;
    }

    private JsonObject Stato()
    {
        var resources = new JsonObject();
        foreach (var (item, amount) in View.Wallet.MaterialsSnapshot().OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            resources[item] = amount;
        }

        var research = new JsonArray();
        foreach (var id in View.Research.UnlockedIds.Order(StringComparer.Ordinal))
        {
            research.Add(id);
        }

        var logistics = View.Belts.Values.GroupBy(b => b.Kind).ToDictionary(g => g.Key, g => g.Count());
        var plans = View.PlansOf(PlayerId);
        var result = new JsonObject
        {
            ["tick"] = View.CurrentTick,
            ["soldi"] = View.Wallet.Money,
            ["risorse"] = resources,
            ["energia"] = EnergyJson(),
            ["ricerca"] = research,
            ["potenziamenti"] = UpgradesJson(),
            ["edifici"] = new JsonObject
            {
                ["minatori"] = View.Miners.Count,
                ["forni"] = View.Smelters.Count,
                ["assemblatori"] = View.Assemblers.Count,
                ["macchine"] = View.Machines.Count,
                ["generatori"] = View.Generators.Count,
                ["estrattori"] = View.Extractors.Count,
                ["nodi"] = View.PowerNodes.Count,
                ["lampade"] = View.Lamps.Count,
                ["pannelliSolari"] = View.SolarPanels.Count,
                ["nastri"] = logistics.GetValueOrDefault(LogisticsKind.Belt),
                ["incroci"] = logistics.GetValueOrDefault(LogisticsKind.Junction),
                ["router"] = logistics.GetValueOrDefault(LogisticsKind.Router),
                ["selezionatori"] = logistics.GetValueOrDefault(LogisticsKind.Sorter),
                ["gate"] = logistics.GetValueOrDefault(LogisticsKind.Gate),
                ["nastriAPacchi"] = logistics.GetValueOrDefault(LogisticsKind.Stack),
                // Each bridge has two end cells.
                ["ponti"] = logistics.GetValueOrDefault(LogisticsKind.Bridge) / 2
            },
            ["costruzione"] = new JsonObject
            {
                ["piani"] = plans.Count,
                ["cantieri"] = View.Sites.Count,
                ["primiPiani"] = Array(plans.Take(ListedQueueItems).Select(plan =>
                {
                    var item = CellJson(plan.Spec.Origin);
                    item["struttura"] = plan.Spec.StructureId;
                    item["rimozione"] = plan.Breaking;
                    return item;
                })),
                ["primiCantieri"] = Array(View.Sites.Take(ListedQueueItems).Select(site =>
                {
                    var item = CellJson(site.Spec.Origin);
                    item["struttura"] = site.Spec.StructureId;
                    item["progresso"] = site.Progress;
                    item["smontaggio"] = site.Deconstructing;
                    return item;
                }))
            },
            ["core"] = new JsonObject
            {
                ["livello"] = View.CoreTier,
                // The same maximum for every item: the tier's plus the linked containers and vaults.
                ["massimo"] = View.CoreCapacity(View.MarketItems.Count > 0 ? View.MarketItems[0].ItemId : ""),
                ["consegnati"] = View.CoreDeliveredItems
            },
            ["mercato"] = Array(View.MarketItems.Where(m => m.AutoSell || View.Wallet.MaterialCount(m.ItemId) > 0).Select(m =>
            {
                var entry = new JsonObject
                {
                    ["oggetto"] = m.ItemId,
                    ["prezzo"] = m.UnitIncome,
                    ["prezzoB"] = Math.Round(m.PriceMilli / 1000.0, 2),
                    ["fase"] = PhaseName(m.Phase),
                    ["automatica"] = m.AutoSell
                };
                if (m.AutoSellWhenFull)
                {
                    entry["soloAPieno"] = true;
                }

                if (m.CrashSecondsLeft > 0)
                {
                    entry["crolloSecondi"] = m.CrashSecondsLeft;
                }

                AddInsight(entry, m.ItemId);
                return entry;
            })),
            ["schermo"] = ScreenJson(),
            ["tempo"] = TimeJson(),
            ["livelloCampagna"] = View.ActiveCampaignLevelId,
            ["direzione"] = DirectionName(Brush),
            ["drone"] = DroneJson(),
            ["rifiuti"] = Array(refusals),
            ["impronta"] = host.Checksum().ToString("x16", System.Globalization.CultureInfo.InvariantCulture)
        };

        // Where to start: the Core's lowest corner (smallest y, then x) and the map's edges.
        if (View.CoreTiles.Count > 0)
        {
            var corner = View.CoreTiles.OrderBy(t => t.Y).ThenBy(t => t.X).First();
            result["core"]!["cella"] = CellJson(corner);
        }

        if (View.SellAllCooldownSeconds is > 0 and var wait)
        {
            result["attesaVendiTutto"] = wait;
        }

        if (View.Terrain is { } terrain)
        {
            result["mappa"] = new JsonObject { ["larghezza"] = terrain.Width, ["altezza"] = terrain.Height };
        }

        if (View.ActiveCampaignLevelId is { } levelId && campaign?.Find(levelId) is { } level)
        {
            result["obiettivi"] = Array((level.Objectives ?? []).Select(o =>
            {
                var current = CampaignProgress.GetObjectiveCurrent(o, View.Wallet, View.Session, View.Research);
                var target = CampaignProgress.GetObjectiveTarget(o);
                var item = new JsonObject { ["tipo"] = ObjectiveName(o.Type) };
                if (o.ItemId is not null)
                {
                    item["oggetto"] = o.ItemId;
                }

                if (o.StructureId is not null)
                {
                    item["struttura"] = o.StructureId;
                }

                item["attuale"] = current;
                item["richiesto"] = target;
                item["fatto"] = current >= target;
                return item;
            }));
            result["livelloCompletato"] =
                CampaignProgress.AreAllObjectivesComplete(level, View.Wallet, View.Session, View.Research);
        }

        return result;
    }

    private static string ObjectiveName(CampaignObjectiveType type) => type switch
    {
        CampaignObjectiveType.EarnMoney => "guadagna",
        CampaignObjectiveType.StockItem => "accumula",
        CampaignObjectiveType.UnlockResearch => "ricerca",
        CampaignObjectiveType.SellItem => "vendi",
        _ => type.ToString()
    };

    private JsonObject Area(JsonElement p)
    {
        var terrain = Terrain();
        var from = Cell(p, "da");
        var to = Cell(p, "a");
        var (x0, x1) = (Math.Min(from.X, to.X), Math.Max(from.X, to.X));
        var (y0, y1) = (Math.Min(from.Y, to.Y), Math.Max(from.Y, to.Y));
        if ((long)x1 - x0 + 1 > MaxAreaEdge || (long)y1 - y0 + 1 > MaxAreaEdge)
        {
            throw Bad($"Area al massimo {MaxAreaEdge}×{MaxAreaEdge} celle.");
        }

        if (!terrain.InBounds(new GridPosition(x0, y0)) || !terrain.InBounds(new GridPosition(x1, y1)))
        {
            throw Bad($"Area fuori dalla mappa ({terrain.Width}×{terrain.Height}).");
        }

        // One pass over the buildings and sites instead of a lookup per cell.
        var buildings = new Dictionary<GridPosition, char>();
        foreach (var (id, kind, origin, direction) in Buildings())
        {
            foreach (var tile in View.Footprint(new BuildSpec(id, kind, origin, direction)))
            {
                buildings[tile] = KindSymbol(kind);
            }
        }

        var sites = View.Sites.SelectMany(s => s.Tiles).ToHashSet();
        var withItems = Has(p, "oggetti") && Required(p, "oggetti").ValueKind == JsonValueKind.True;
        var used = new HashSet<char>();
        var rows = new JsonArray();
        var shapes = new List<JsonObject>();
        var items = new List<JsonObject>();
        var filters = new List<JsonObject>();
        var row = new char[x1 - x0 + 1];
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                var cell = new GridPosition(x, y);
                var symbol = Symbol(terrain, cell, buildings, sites);
                row[x - x0] = symbol;
                used.Add(symbol);
                if (symbol == 'E' && View.Extractors.FirstOrDefault(e => e.Occupies(cell)) is { } extractor)
                {
                    var filter = CellJson(cell);
                    filter["filtro"] = extractor.FilterItemId;
                    filters.Add(filter);
                }

                if (!View.Belts.TryGetValue(cell, out var belt) || symbol == 'C')
                {
                    continue;
                }

                if (belt.Kind == LogisticsKind.Belt && BeltShape(cell) is { } shape)
                {
                    shapes.Add(shape);
                }

                if (belt.Kind == LogisticsKind.Sorter)
                {
                    var filter = CellJson(cell);
                    filter["filtro"] = belt.FilterItemId;
                    filters.Add(filter);
                }

                if (withItems && belt.Items.Count > 0)
                {
                    var item = CellJson(cell);
                    item["n"] = belt.Items.Sum(i => i.Count); // pieces: a stack conveyor's pack counts all of its own
                    item["tipi"] = new JsonArray(belt.Items.Select(i => i.ItemId).Distinct().Order(StringComparer.Ordinal)
                        .Select(id => (JsonNode)JsonValue.Create(id)!).ToArray());
                    items.Add(item);
                }
            }

            rows.Add(new string(row));
        }

        var legend = new JsonObject();
        foreach (var (symbol, meaning) in Legend.Where(l => used.Contains(l.Symbol)))
        {
            legend[symbol.ToString()] = meaning;
        }

        var result = new JsonObject
        {
            ["da"] = CellJson(new GridPosition(x0, y0)),
            ["a"] = CellJson(new GridPosition(x1, y1)),
            ["righe"] = rows,
            ["legenda"] = legend
        };
        PutNewest(result, "forme", shapes, newest: false, truncatedKey: "formeTroncate");
        if (filters.Count > 0)
        {
            PutNewest(result, "filtri", filters, newest: false, truncatedKey: "filtriTroncati");
        }
        if (withItems)
        {
            PutNewest(result, "oggetti", items, newest: false, truncatedKey: "oggettiTroncati");
        }

        return result;
    }

    /// <summary>
    /// The belt's drawn shape when it is not straight (straight is the default and is left out): curva, t, or a side
    /// join (unione-sinistra / unione-destra: the dot block; unione-doppia: belts on both sides; unione-edificio-doppia:
    /// both sides with a building); <c>ingresso</c> is the heading of the item coming in.
    /// </summary>
    private JsonObject? BeltShape(GridPosition cell)
    {
        var shape = View.GetBeltShape(cell);
        if (shape == TIndustry.Shared.BeltShape.Straight)
        {
            return null;
        }

        var item = CellJson(cell);
        item["forma"] = shape switch
        {
            TIndustry.Shared.BeltShape.Corner => "curva",
            TIndustry.Shared.BeltShape.T => "t",
            TIndustry.Shared.BeltShape.JoinLeft => "unione-sinistra",
            TIndustry.Shared.BeltShape.JoinRight => "unione-destra",
            TIndustry.Shared.BeltShape.JoinBoth => "unione-doppia",
            TIndustry.Shared.BeltShape.JoinBuildingBoth => "unione-edificio-doppia",
            _ => shape.ToString()
        };
        if (View.TryGetBeltIncomingDirection(cell, out var incoming))
        {
            item["ingresso"] = DirectionName(incoming);
        }

        return item;
    }

    private char Symbol(TerrainMap terrain, GridPosition cell, Dictionary<GridPosition, char> buildings, HashSet<GridPosition> sites)
    {
        if (View.CoreTiles.Contains(cell))
        {
            return 'C';
        }

        if (sites.Contains(cell))
        {
            return '?';
        }

        if (View.Belts.TryGetValue(cell, out var belt))
        {
            return belt.Kind switch
            {
                LogisticsKind.Belt => belt.Direction switch
                {
                    Direction.North => '^',
                    Direction.East => '>',
                    Direction.South => 'v',
                    Direction.West => '<',
                    _ => '!'
                },
                LogisticsKind.Junction => KindSymbol(BuildingKind.Junction),
                LogisticsKind.Router => KindSymbol(BuildingKind.Router),
                LogisticsKind.Sorter => KindSymbol(belt.Definition.Inverted ? BuildingKind.SorterInverted : BuildingKind.Sorter),
                LogisticsKind.Bridge => KindSymbol(BuildSpec.KindFor(belt.Definition.Id) ?? BuildingKind.Bridge),
                LogisticsKind.Gate => KindSymbol(belt.Definition.Inverted ? BuildingKind.UnderflowGate : BuildingKind.OverflowGate),
                // The stack conveyor: the arrows of a numeric keypad.
                LogisticsKind.Stack => belt.Direction switch
                {
                    Direction.North => '8',
                    Direction.East => '6',
                    Direction.South => '2',
                    Direction.West => '4',
                    _ => '!'
                },
                _ => '!'
            };
        }

        if (buildings.TryGetValue(cell, out var symbol))
        {
            return symbol;
        }

        if (View.IsPlannedTile(cell))
        {
            return '*';
        }

        var tile = terrain[cell];
        if (tile.Wall != WallKind.None)
        {
            return '#';
        }

        if (tile.Floor == FloorKind.DeepWater)
        {
            return '~';
        }

        return tile.Deposit switch
        {
            DepositKind.Iron => 'i',
            DepositKind.Copper => 'r',
            DepositKind.Coal => 'k',
            DepositKind.Lead => 'p',
            DepositKind.Titanium => 't',
            _ => tile.Floor switch
            {
                FloorKind.ShallowWater => ',',
                FloorKind.Sand or FloorKind.DarkSand => 's',
                _ => '.'
            }
        };
    }

    internal static char KindSymbol(BuildingKind kind) => kind switch
    {
        BuildingKind.Junction => '+',
        BuildingKind.Router => 'R',
        BuildingKind.Sorter => 'F',
        BuildingKind.SorterInverted => 'I',
        BuildingKind.Bridge => '=',
        BuildingKind.Miner => 'M',
        BuildingKind.MinerAdvanced => 'N',
        BuildingKind.Smelter => 'S',
        BuildingKind.Assembler => 'A',
        BuildingKind.Generator => 'G',
        BuildingKind.Extractor => 'E',
        BuildingKind.PowerNode => 'P',
        BuildingKind.PowerNodeT2 => 'Q',
        BuildingKind.Lamp => 'L',
        BuildingKind.Battery => 'B',
        BuildingKind.CoreFoundation or BuildingKind.CoreNucleus => 'C',
        BuildingKind.Container => 'K',
        BuildingKind.Vault => 'V',
        BuildingKind.MarketScreen => '$',
        BuildingKind.SmelterAdvanced => 'W',
        BuildingKind.GraphitePress => 'H',
        BuildingKind.Separator => 'X',
        BuildingKind.Plasticizer => 'Y',
        BuildingKind.ImpactDrill => 'T',
        BuildingKind.OverflowGate => 'O',
        BuildingKind.UnderflowGate => 'U',
        BuildingKind.BridgeLong => 'Z',
        BuildingKind.Solar => 'D',
        BuildingKind.SolarLarge => 'J',
        BuildingKind.CombustionGenerator => '%',
        BuildingKind.BatteryLarge => '&',
        _ => '!'
    };

    private JsonObject Trova(JsonElement p)
    {
        var what = Str(p, "cosa");
        var from = MapCell(p, "cella");
        var max = OptInt(p, "max") ?? 10;
        if (max is < 1 or > MaxListItems)
        {
            throw Bad($"max tra 1 e {MaxListItems}.");
        }

        var found = new List<GridPosition>();
        if (DepositFor(what) is { } deposit)
        {
            var terrain = Terrain();
            for (var y = 0; y < terrain.Height; y++)
            {
                for (var x = 0; x < terrain.Width; x++)
                {
                    if (terrain[x, y].Deposit == deposit)
                    {
                        found.Add(new GridPosition(x, y));
                    }
                }
            }
        }
        else if (content.FindStructure(what) is not null)
        {
            found.AddRange(StructureOrigins().Where(s => s.Id == what).Select(s => s.Origin));
        }
        else
        {
            throw Bad($"'{what}' non è un giacimento né una struttura.");
        }

        var results = new JsonArray();
        foreach (var cell in found.OrderBy(c => Distance(c, from)).ThenBy(c => c.Y).ThenBy(c => c.X).Take(max))
        {
            var item = CellJson(cell);
            item["distanza"] = Distance(cell, from);
            results.Add(item);
        }

        return new JsonObject { ["cosa"] = what, ["trovati"] = found.Count, ["risultati"] = results };
    }

    // Both cells are on the map (at most 2000 a side), so the sum fits an int.
    private static int Distance(GridPosition a, GridPosition b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    /// <summary>A deposit by its kind name (<c>Iron</c>) or its ore id (<c>iron-ore</c>); null otherwise.</summary>
    private static DepositKind? DepositFor(string what)
    {
        foreach (var kind in Enum.GetValues<DepositKind>())
        {
            if (kind != DepositKind.None
                && (string.Equals(kind.ToString(), what, StringComparison.OrdinalIgnoreCase)
                    || TerrainMap.ItemIdForDeposit(kind) == what))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>Every building (not belt pieces) with what its footprint needs.</summary>
    private IEnumerable<(string Id, BuildingKind Kind, GridPosition Origin, Direction Direction)> Buildings()
    {
        foreach (var m in View.Miners)
        {
            yield return (m.DefinitionId, BuildSpec.KindFor(m.DefinitionId) ?? BuildingKind.Miner, m.Position, m.Direction);
        }

        foreach (var c in View.Smelters.Concat(View.Assemblers).Concat(View.Machines))
        {
            yield return (c.DefinitionId, BuildSpec.KindFor(c.DefinitionId) ?? BuildingKind.Smelter, c.Position, c.Direction);
        }

        foreach (var g in View.Generators)
        {
            var kind = g.DefinitionId == Generator.CombustionId ? BuildingKind.CombustionGenerator : BuildingKind.Generator;
            yield return (g.DefinitionId, kind, g.Position, g.Direction);
        }

        foreach (var e in View.Extractors)
        {
            yield return (Extractor.BuildingId, BuildingKind.Extractor, e.Position, e.Direction);
        }

        foreach (var n in View.PowerNodes)
        {
            yield return (n.DefinitionId, n.DefinitionId == PowerNode.Tier2Id ? BuildingKind.PowerNodeT2 : BuildingKind.PowerNode,
                n.Position, Direction.East);
        }

        foreach (var l in View.Lamps)
        {
            yield return (Lamp.BuildingId, BuildingKind.Lamp, l.Position, Direction.East);
        }

        foreach (var b in View.Batteries)
        {
            var kind = b.DefinitionId == Battery.LargeId ? BuildingKind.BatteryLarge : BuildingKind.Battery;
            yield return (b.DefinitionId, kind, b.Position, Direction.East);
        }

        foreach (var p in View.SolarPanels)
        {
            var kind = p.DefinitionId == SolarPanel.LargeId ? BuildingKind.SolarLarge : BuildingKind.Solar;
            yield return (p.DefinitionId, kind, p.Position, Direction.East);
        }

        foreach (var s in View.Storages)
        {
            yield return (s.StructureId, s.Kind, s.Origin, Direction.East);
        }

        if (View.MarketScreen is { } screen)
        {
            yield return (MarketScreen.BuildingId, BuildingKind.MarketScreen, screen.Position, Direction.East);
        }
    }

    private IEnumerable<(string Id, GridPosition Origin)> StructureOrigins()
    {
        foreach (var b in Buildings())
        {
            yield return (b.Id, b.Origin);
        }

        foreach (var (cell, belt) in View.Belts)
        {
            // A bridge counts once, at its entry (the only piece whose spec lookup matters).
            if (belt.Kind != LogisticsKind.Bridge
                || (View.TryGetSpecAt(cell, out var spec, out _) && spec.Origin == cell))
            {
                yield return (belt.Definition.Id, cell);
            }
        }
    }

    private JsonObject Eventi()
    {
        var result = new JsonObject();
        PutNewest(result, "eventi", unreadEvents.ToList(), newest: true, extraTruncated: droppedEvents);
        unreadEvents.Clear();
        droppedEvents = 0;
        return result;
    }

    /// <summary>
    /// Every structure of the content: id, name, kind, build cost, unlock cost, prerequisites, unlocked and, for a
    /// campaign reward, its chapter (<c>premio</c>).
    /// </summary>
    private JsonObject Catalogo()
    {
        var list = new JsonArray();
        foreach (var s in content.Structures.Where(s => !s.IsStub).OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            var building = content.FindBuilding(s.Id);
            var conveyor = content.FindConveyor(s.Id);
            var item = new JsonObject
            {
                ["id"] = s.Id,
                ["nome"] = s.DisplayName,
                ["tipo"] = s.Kind,
                ["costo"] = Cost(building?.MoneyCost ?? conveyor?.MoneyCost ?? 0,
                    building?.BuildCost ?? conveyor?.EffectiveBuildCost ?? []),
                ["sblocco"] = s.Unlock is { } unlock ? Cost(unlock.Money, unlock.Materials) : null,
                ["prerequisiti"] = new JsonArray(s.Prerequisites.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
                ["sbloccato"] = View.Research.IsUnlocked(s.Id)
            };
            if (s.CampaignReward is { } chapter)
            {
                // The chapter of the campaign that gives it (in the campaign it is not for sale: CampaignRewardOnly).
                item["premio"] = chapter;
            }

            list.Add(item);
        }

        return new JsonObject { ["strutture"] = list };
    }

    private static JsonObject Cost(int money, IEnumerable<ResourceAmount> items)
    {
        var cost = new JsonObject { ["soldi"] = money };
        foreach (var item in items)
        {
            cost[item.ItemId] = item.Amount;
        }

        return cost;
    }

    /// <summary>
    /// What is missing for <paramref name="refusal"/>: the shortfall the game computed (InsufficientResources), or for
    /// Locked and UnlockUnaffordable the part of the unlock cost and of the prerequisites the player does not have; for
    /// CampaignRewardOnly the chapter that gives the node (<c>premio</c>).
    /// </summary>
    private JsonObject? Missing(Refusal refusal, SimCommand command)
    {
        // UnlockUnaffordable does not name its structure: the command does.
        refusal = refusal.StructureId is null && command is UnlockStructure unlockCommand
            ? refusal with { StructureId = unlockCommand.StructureId }
            : refusal;
        var missing = new JsonObject();
        if (refusal.MissingMoney > 0)
        {
            missing["soldi"] = refusal.MissingMoney;
        }

        foreach (var item in refusal.MissingItems ?? [])
        {
            missing[item.ItemId] = item.Amount;
        }

        if (refusal.Code is RefusalCode.Locked or RefusalCode.UnlockUnaffordable
            && refusal.StructureId is { } id && content.FindStructure(id) is { } structure)
        {
            var unlock = structure.Unlock;
            if (unlock is not null && unlock.Money > View.Wallet.Money)
            {
                missing["soldi"] = unlock.Money - View.Wallet.Money;
            }

            foreach (var item in unlock?.Materials ?? [])
            {
                if (item.Amount > View.Wallet.MaterialCount(item.ItemId))
                {
                    missing[item.ItemId] = item.Amount - View.Wallet.MaterialCount(item.ItemId);
                }
            }

            var prerequisites = structure.Prerequisites.Where(p => !View.Research.IsUnlocked(p)).ToList();
            if (prerequisites.Count > 0)
            {
                missing["prerequisiti"] = new JsonArray(prerequisites.Select(p => (JsonNode)JsonValue.Create(p)!).ToArray());
            }
        }

        if (refusal.Code is RefusalCode.CampaignRewardOnly
            && refusal.StructureId is { } rewardId && content.FindStructure(rewardId)?.CampaignReward is { } chapter)
        {
            // Not money: the chapter of the campaign whose end gives the node.
            missing["premio"] = chapter;
        }

        return missing.Count > 0 ? missing : null;
    }

    private JsonObject Piazza(JsonElement p)
    {
        var structureId = OptStr(p, "tipo") ?? ConveyorOfTier(OptInt(p, "tier") ?? throw Bad("Serve 'tipo' o 'tier'."));
        if (BuildSpec.KindFor(structureId) is null && content.FindConveyor(structureId) is null)
        {
            throw Bad($"Struttura sconosciuta: {structureId}.");
        }

        // `direzione` is R pressed during the drag (every cell faces it); without it the line follows the drag.
        var fixedDirection = OptStr(p, "direzione") is { } d ? ParseDirection(d) : (Direction?)null;
        var brush = fixedDirection ?? (OptStr(p, "pennello") is { } b ? ParseDirection(b) : Brush);
        GridPosition anchor, cursor;
        if (Has(p, "cella"))
        {
            anchor = cursor = MapCell(p, "cella");
        }
        else
        {
            anchor = MapCell(p, "da");
            cursor = MapCell(p, "a");
            // The player's line stops at MaxCells: an agent is told rather than given a shorter line.
            if (Math.Max(Math.Abs((long)cursor.X - anchor.X), Math.Abs((long)cursor.Y - anchor.Y)) + 1 > PlacementLine.MaxCells)
            {
                throw Bad($"Linea al massimo di {PlacementLine.MaxCells} celle.");
            }
        }

        // The player's line (PlacementLine), cell by cell: the cells it already refuses are not sent.
        var line = PlacementLine.Plan(View, new LineRequest(
            PlayerId, structureId, anchor, cursor, brush, FixedDirection: fixedDirection is not null,
            Shape: OptBool(p, "diagonale") == true ? LineShape.Diagonal : LineShape.Straight,
            RecipeId: OptStr(p, "ricetta"), FilterItemId: OptStr(p, "filtro")));
        var commands = PlacementLine.Commands(line);
        if (commands.Count == 0)
        {
            if (line.FirstOrDefault(c => c.Refusal is not null) is { } first)
            {
                throw Refused(first.Refusal!.Value, first.Command!);
            }

            // Nothing to send and nothing refused (only spanned cells): nothing happens.
            return new JsonObject { ["tick"] = View.CurrentTick, ["celle"] = new JsonArray(), ["rifiuti"] = new JsonArray() };
        }

        // The blocks each command replaces (Mindustry's replace), read before the commands change the cells: a logistics
        // block's id, or the ids of the buildings of its family a building replaces (a list, top row first).
        var replaces = new Dictionary<GridPosition, JsonNode>();
        foreach (var command in commands)
        {
            var spec = command is PlaceBelt belt ? BuildSpec.FromCommand(belt) : BuildSpec.FromCommand((PlaceBuilding)command);
            // Only a plain belt crosses (SimHost.ApplyPlaceBelt): a stack conveyor replaces the junction.
            var crossing = command is PlaceBelt { Crossing: true }
                && View.Content.FindConveyor(spec.StructureId)?.Kind == LogisticsKind.Belt
                && (View.BeltCrossingAt(spec.Origin, spec.Direction) == BeltCrossing.Junction
                    || (View.Belts.TryGetValue(spec.Origin, out var under) && under.Kind == LogisticsKind.Junction));
            if (crossing || View.ReplacedBy(spec) is not { Count: > 0 } old)
            {
                continue;
            }

            replaces[spec.Origin] = BuildSpec.FamilyOf(spec.StructureId) >= 0
                ? new JsonArray(old.Select(o => (JsonNode)JsonValue.Create(o.StructureId)!).ToArray())
                : JsonValue.Create(old[0].StructureId)!;
        }

        return Command(commands, outcomes =>
        {
            var placed = new JsonArray();
            var refused = new JsonArray();
            (Refusal Refusal, SimCommand Command)? firstRefusal = null;
            var next = 0;
            foreach (var placement in line)
            {
                var cell = CellJson(placement.Cell);
                if (placement.Refusal is { } foreseen)
                {
                    firstRefusal ??= (foreseen, placement.Command!);
                    cell["codice"] = foreseen.ToString();
                    refused.Add(cell);
                    continue;
                }

                if (placement.Spanned || placement.Command is null)
                {
                    continue;
                }

                var outcome = outcomes[next++];
                if (outcome.Refusal is not { } refusal)
                {
                    cell["direzione"] = DirectionName(placement.Direction);
                    if (outcome.Command is PlaceBelt { Crossing: true } crossing && JunctionAt(crossing.Position))
                    {
                        cell["incrocio"] = true;
                    }

                    if (replaces.Remove(placement.Cell, out var replaced))
                    {
                        cell["sostituisce"] = replaced;
                    }

                    // The line's automatic bridge (its spanned cells are not listed).
                    if (outcome.Command is PlaceBuilding { Kind: BuildingKind.Bridge } && BuildSpec.KindFor(structureId) is null)
                    {
                        cell["ponte"] = true;
                    }

                    placed.Add(cell);
                }
                else
                {
                    firstRefusal ??= (refusal, outcome.Command);
                    cell["codice"] = refusal.Code.ToString();
                    if (Missing(refusal, outcome.Command) is { } missing)
                    {
                        cell["mancano"] = missing;
                    }

                    refused.Add(cell);
                }
            }

            if (placed.Count == 0 && firstRefusal is { } first)
            {
                throw Refused(first.Refusal, first.Command);
            }

            return new JsonObject { ["tick"] = View.CurrentTick, ["celle"] = placed, ["rifiuti"] = refused };
        });
    }

    /// <summary>
    /// <c>smonta {da, a}</c>: the player's removal rectangle (<see cref="RemovalArea"/>), one marking remove per block,
    /// site or plan in it. Answers the cells sent and accepted, and the refused ones with their code.
    /// </summary>
    private JsonObject SmontaArea(JsonElement p)
    {
        var from = MapCell(p, "da");
        var to = MapCell(p, "a");
        // The player's rectangle stops at MaxEdge: an agent is told rather than given a smaller one.
        if (Math.Abs((long)to.X - from.X) + 1 > RemovalArea.MaxEdge || Math.Abs((long)to.Y - from.Y) + 1 > RemovalArea.MaxEdge)
        {
            throw Bad($"Rettangolo al massimo {RemovalArea.MaxEdge}×{RemovalArea.MaxEdge} celle.");
        }

        var commands = RemovalArea.Commands(View, PlayerId, from, to);
        if (commands.Count == 0)
        {
            return new JsonObject { ["tick"] = View.CurrentTick, ["celle"] = new JsonArray() };
        }

        return Command(commands, outcomes =>
        {
            var removed = new JsonArray();
            var refused = new JsonArray();
            foreach (var outcome in outcomes)
            {
                var cell = CellJson(((Remove)outcome.Command).Tile);
                if (outcome.Refusal is { } refusal)
                {
                    cell["codice"] = refusal.Code.ToString();
                    refused.Add(cell);
                }
                else
                {
                    removed.Add(cell);
                }
            }

            if (removed.Count == 0)
            {
                throw Refused(outcomes[0].Refusal!, outcomes[0].Command);
            }

            return new JsonObject { ["tick"] = View.CurrentTick, ["celle"] = removed, ["rifiuti"] = refused };
        });
    }

    /// <summary>A junction stands, is being built or is planned on <paramref name="cell"/> (an automatic crossing).</summary>
    private bool JunctionAt(GridPosition cell)
    {
        var junction = BuildSpec.StructureIdFor(BuildingKind.Junction);
        return (View.Belts.TryGetValue(cell, out var belt) && belt.Kind == LogisticsKind.Junction)
            || View.Sites.Any(s => s.Spec.Origin == cell && s.Spec.StructureId == junction)
            || View.PlansOf(PlayerId).Any(plan => plan.Spec.Origin == cell && plan.Spec.StructureId == junction);
    }

    // The armored belt shares tier 2 with conveyor-fast: `tier` names the plain belt, the armored one is asked by `tipo`,
    // as the stack conveyor (tier 4).
    private string ConveyorOfTier(int tier) =>
        content.Conveyors.FirstOrDefault(c => c.Tier == tier && c.Kind == LogisticsKind.Belt && !c.IsArmoredBelt && BuildSpec.KindFor(c.Id) is null)?.Id
        ?? throw Bad($"Nessun nastro di livello {tier}.");

    private JsonObject Ruota()
    {
        // Like the player's R: turns the brush clockwise (in the real game the player's own); later placements
        // without `direzione` use it.
        if (RotateBrush is { } rotate)
        {
            rotate();
        }
        else
        {
            brush = DirectionMath.Right(brush);
        }

        return new JsonObject { ["direzione"] = DirectionName(Brush) };
    }

    private JsonObject Avanza(JsonElement p)
    {
        var ticks = Int(p, "tick");
        if (ticks is < 0 or > MaxAdvanceTicks)
        {
            throw Bad($"tick tra 0 e {MaxAdvanceTicks}.");
        }

        var before = View.CurrentTick;
        host.AdvanceTicks(ticks);
        return new JsonObject { ["tickPrima"] = before, ["tick"] = View.CurrentTick };
    }

    /// <summary>
    /// <c>muovi {dx, dy}</c>: the held input (<see cref="SetDroneInput"/>, −1, 0 or 1 per axis), like a held key: the
    /// drone keeps flying until another <c>muovi</c>. <c>muovi {cella, maxTick?}</c>: flies to the cell's centre,
    /// steering with <see cref="SetDroneInput"/> one tick at a time (like <c>avanza</c>, it runs those ticks itself),
    /// until the drone is within <see cref="ArrivalDistance"/> or <c>maxTick</c> ticks have passed, then releases the
    /// input (one more tick). Deterministic, so <c>rigioca</c> flies the same. <c>rilascia: false</c> (the real game's
    /// bridge, on every slice of a long flight but the last) keeps the input held after <c>maxTick</c> ticks instead of
    /// releasing it, so the drone flies on into the next slice without stopping and without the extra tick; on arrival
    /// the input is released all the same.
    /// </summary>
    private JsonObject Muovi(JsonElement p)
    {
        var toCell = Has(p, "cella");
        if (toCell == (Has(p, "dx") || Has(p, "dy")))
        {
            throw Bad("Dai 'cella' (la cella da raggiungere) oppure 'dx' e 'dy' (-1, 0, 1: la direzione tenuta).");
        }

        if (!toCell)
        {
            var dx = OptInt(p, "dx") ?? 0;
            var dy = OptInt(p, "dy") ?? 0;
            if (dx is < -1 or > 1 || dy is < -1 or > 1)
            {
                throw Bad("'dx' e 'dy' valgono -1, 0 o 1.");
            }

            return Single(new SetDroneInput(PlayerId, dx, dy), r => r["drone"] = DroneJson());
        }

        var target = MapCell(p, "cella");
        var limit = OptInt(p, "maxTick") ?? DefaultMoveTicks;
        if (limit is < 1 or > MaxAdvanceTicks)
        {
            throw Bad($"'maxTick' tra 1 e {MaxAdvanceTicks}.");
        }

        var release = OptBool(p, "rilascia") ?? true;
        if (pending is not null)
        {
            throw Bad("Comando in corso: aspetta il suo esito prima di mandarne un altro.");
        }

        if (Drone() is null)
        {
            throw Bad("La partita non ha un drone.");
        }

        var (x, y) = (target.X + 0.5f, target.Y + 0.5f);
        var before = View.CurrentTick;
        var flown = 0;
        bool arrived;
        while (true)
        {
            var drone = Drone()!;
            arrived = BuilderSystem.Distance(drone, x, y) <= ArrivalDistance;
            if (!arrived && !release && flown >= limit)
            {
                break; // out of ticks, the input stays held for the next slice
            }

            var input = arrived || flown >= limit ? (0, 0) : (Steer(x - drone.X), Steer(y - drone.Y));
            if (input != (drone.InputX, drone.InputY))
            {
                host.Submit(new SetDroneInput(PlayerId, input.Item1, input.Item2));
            }
            else if (input == (0, 0) || flown > limit)
            {
                break; // released (the second check only guards against an input the simulation would not take)
            }

            host.AdvanceTicks(1);
            flown++;
        }

        var stopped = Drone()!;
        return new JsonObject
        {
            ["tickPrima"] = before,
            ["tick"] = View.CurrentTick,
            ["arrivato"] = arrived,
            ["distanza"] = Math.Round(BuilderSystem.Distance(stopped, x, y), 2),
            ["drone"] = DroneJson()
        };
    }

    private static int Steer(float delta) => delta > SteerDeadZone ? 1 : delta < -SteerDeadZone ? -1 : 0;

    /// <summary>
    /// The bonus of each upgrade group now (<see cref="Upgrades"/>; level 2 replaces level 1, 0 without either): percent,
    /// or cells for <c>raggio</c>.
    /// </summary>
    private JsonObject UpgradesJson()
    {
        var research = View.Research;
        return new JsonObject
        {
            ["costruzione"] = Upgrades.DroneBuildPercent(research),
            ["stiva"] = Upgrades.DroneHoldPercent(research),
            ["raggio"] = Upgrades.DroneRangeCells(research),
            ["scavo"] = Upgrades.DroneMinePercent(research),
            ["minatori"] = Upgrades.MinerPercent(research),
            ["macchine"] = Upgrades.MachinePercent(research),
            ["magazzino"] = Upgrades.StoragePercent(research)
        };
    }

    private BuilderUnit? Drone() => View.Builders.FirstOrDefault(b => b.OwnerPlayerId == PlayerId);

    /// <summary>The player's drone: centre (tiles), held input, hold, mined cell and build range.</summary>
    private JsonObject? DroneJson()
    {
        if (Drone() is not { } drone)
        {
            return null;
        }

        var unit = View.EffectiveUnit; // with the research's drone upgrades
        return new JsonObject
        {
            ["x"] = Math.Round(drone.X, 2),
            ["y"] = Math.Round(drone.Y, 2),
            ["ingresso"] = new JsonObject { ["dx"] = drone.InputX, ["dy"] = drone.InputY },
            ["stiva"] = new JsonObject
            {
                ["oggetto"] = drone.HoldCount > 0 ? drone.HoldItemId : null,
                ["quantita"] = drone.HoldCount,
                ["capienza"] = unit.HoldCapacity
            },
            ["scavo"] = drone.MiningTile is { } tile ? CellJson(tile) : null,
            ["raggio"] = Math.Round(unit.BuildRange, 2)
        };
    }

    private JsonObject Diario(JsonElement p)
    {
        var result = new JsonObject();
        Journal.EndTick = View.CurrentTick;
        if (OptStr(p, "nome") is { } name)
        {
            if (journalDirectory is null)
            {
                throw Bad("Questa sessione non ha una cartella per i diari.");
            }

            if (!JournalName.IsMatch(name) || ReservedName.IsMatch(name))
            {
                throw Bad("'nome' è un nome di file semplice (lettere, cifre, - e _), senza cartelle.");
            }

            var path = Path.Combine(journalDirectory, name.EndsWith(".json", StringComparison.Ordinal) ? name : name + ".json");
            Journal.Save(path);
            result["percorso"] = path;
        }

        var items = Journal.Entries.Select(e => new JsonObject
        {
            ["tick"] = e.Tick,
            ["metodo"] = e.Method,
            ["parametri"] = JsonNode.Parse(e.Params.GetRawText())
        }).ToList();
        PutNewest(result, "voci", items, newest: true);
        result["fine"] = Journal.EndTick;
        // Without a header rigioca refuses the journal; the warnings say where a replay may differ.
        result["rigiocabile"] = Journal.Setup is not null;
        if (Journal.Warnings.Count > 0)
        {
            result["avvisi"] = new JsonArray(Journal.Warnings.Select(w => (JsonNode)JsonValue.Create(w)!).ToArray());
        }

        return result;
    }

    /// <summary>One command: <c>{tick}</c> (plus <paramref name="fill"/>) when applied, else its refusal.</summary>
    private JsonObject Single(SimCommand command, Action<JsonObject>? fill = null) =>
        Command([command], o => Accepted(o[0], fill));

    private JsonObject Accepted(Outcome outcome, Action<JsonObject>? fill)
    {
        if (outcome.Refusal is not null)
        {
            throw Refused(outcome.Refusal, outcome.Command);
        }

        var result = new JsonObject { ["tick"] = View.CurrentTick };
        fill?.Invoke(result);
        return result;
    }

    /// <summary>
    /// Submits <paramref name="commands"/> for the next tick. With a tick per command it runs that tick and returns
    /// <paramref name="build"/> of the outcomes (in submit order); otherwise it answers <c>inAttesa</c>.
    /// </summary>
    private JsonObject Command(IReadOnlyList<SimCommand> commands, Func<List<Outcome>, JsonObject> build)
    {
        if (pending is not null)
        {
            throw Bad("Comando in corso: aspetta il suo esito prima di mandarne un altro.");
        }

        var tick = View.CurrentTick + 1;
        var stamped = commands.Select(c => c with { Tick = tick }).ToList();
        awaiting.AddRange(stamped);
        foreach (var command in stamped)
        {
            host.Submit(command);
        }

        if (!tickPerCommand)
        {
            pending = (stamped, build);
            return new JsonObject { ["tick"] = tick, ["inAttesa"] = true };
        }

        host.AdvanceTicks(1);
        return Finish(stamped, build);
    }

    private JsonObject Finish(List<SimCommand> stamped, Func<List<Outcome>, JsonObject> build)
    {
        var outcomes = new List<Outcome>();
        foreach (var command in stamped)
        {
            var i = resolved.FindIndex(o => o.Command.Equals(command));
            if (i < 0)
            {
                throw new InvalidOperationException($"Esito mancante per {command}.");
            }

            outcomes.Add(resolved[i]);
            resolved.RemoveAt(i);
        }

        return build(outcomes);
    }

    /// <summary>Keeps the outcome only of commands this instance submitted (the player's own go elsewhere).</summary>
    private void Resolve(SimCommand command, Refusal? refusal, int moneyDelta)
    {
        var i = awaiting.IndexOf(command);
        if (i >= 0)
        {
            awaiting.RemoveAt(i);
            resolved.Add(new Outcome(command, refusal, moneyDelta));
        }
    }

    private void OnRejected(SimCommand command, Refusal refusal)
    {
        Resolve(command, refusal, 0);
        var e = new JsonObject
        {
            // The journal's convention: the tick when the command was sent (it applied in the next one).
            ["tick"] = command.Tick - 1,
            ["tipo"] = "rifiuto",
            ["comando"] = ToolName(command),
            ["codice"] = refusal.Code.ToString()
        };
        if (CellOf(command) is { } cell)
        {
            e["cella"] = CellJson(cell);
        }

        if (Missing(refusal, command) is { } missing)
        {
            e["mancano"] = missing;
        }

        refusals.Enqueue(e);
        if (refusals.Count > RecentRefusals)
        {
            refusals.Dequeue();
        }

        Buffer(e);
    }

    private void OnEvent(SimEvent simEvent)
    {
        var e = new JsonObject { ["tick"] = View.CurrentTick, ["giocatore"] = simEvent.PlayerId };
        switch (simEvent)
        {
            case PlanDropped dropped:
                e["tipo"] = "pianoScartato";
                e["codice"] = dropped.Reason.ToString();
                e["struttura"] = dropped.Plan.Spec.StructureId;
                e["cella"] = CellJson(dropped.Plan.Spec.Origin);
                break;
            case ConstructFinished finished:
                e["tipo"] = "costruito";
                e["cantiere"] = finished.SiteId;
                PutSpec(e, finished.Spec);
                break;
            case DeconstructFinished taken:
                e["tipo"] = "smontato";
                e["cantiere"] = taken.SiteId;
                PutSpec(e, taken.Spec);
                break;
            case FirstAttackDue:
                e["tipo"] = "primoAttacco";
                break;
            case SaleResolved sale:
                e["tipo"] = "vendita";
                e["oggetto"] = sale.ItemId;
                e["pezzi"] = sale.Pieces;
                e["incasso"] = sale.Income;
                PutSaleFlags(e, sale);
                if (sale.PlayerId == PlayerId)
                {
                    lastSale = sale;
                }
                break;
            default:
                e["tipo"] = "altro";
                e["nome"] = simEvent.GetType().Name;
                break;
        }

        Buffer(e);
    }

    private static void PutSpec(JsonObject e, BuildSpec? spec)
    {
        if (spec is not null)
        {
            e["struttura"] = spec.StructureId;
            e["cella"] = CellJson(spec.Origin);
        }
    }

    private void Buffer(JsonObject e)
    {
        unreadEvents.Enqueue(e);
        if (unreadEvents.Count > MaxBufferedEvents)
        {
            unreadEvents.Dequeue();
            droppedEvents++;
        }
    }

    /// <summary>The agents' tool that sends <paramref name="command"/> (the client sends the others).</summary>
    private static string ToolName(SimCommand command) => command switch
    {
        PlaceBuilding building when BuildSpec.IsCoreUpgrade(building.Kind) => "potenzia_core",
        PlaceBelt or PlaceBuilding => "piazza",
        Remove => "smonta",
        UnlockStructure => "sblocca",
        Sell or SellAll => "vendi",
        SetAutoSell or SetAutoSellWhenFull => "vendita_automatica",
        SetBlockFilter => "filtro",
        TogglePowerLink => "collega",
        SetDroneInput => "muovi",
        SetMining => "scava",
        _ => "altro"
    };

    private static GridPosition? CellOf(SimCommand command) => command switch
    {
        PlaceBelt belt => belt.Position,
        PlaceBuilding building => building.Origin,
        Remove remove => remove.Tile,
        SetBlockFilter filter => filter.Tile,
        SetMining mining => mining.Tile,
        _ => null
    };

    /// <summary>
    /// Puts at most <see cref="MaxListItems"/> of <paramref name="items"/> (the newest, or the first) under
    /// <paramref name="key"/>, and how many were left out (plus <paramref name="extraTruncated"/>) under the truncation key.
    /// </summary>
    private static void PutNewest(
        JsonObject target, string key, IReadOnlyList<JsonObject> items, bool newest, int extraTruncated = 0,
        string truncatedKey = "troncato")
    {
        var skipped = Math.Max(0, items.Count - MaxListItems);
        target[key] = Array(newest ? items.Skip(skipped) : items.Take(MaxListItems));
        if (skipped + extraTruncated > 0)
        {
            target[truncatedKey] = skipped + extraTruncated;
        }
    }

    // A node has one parent: buffered nodes are copied into each answer.
    private static JsonArray Array(IEnumerable<JsonNode> items) => new(items.Select(i => i.DeepClone()).ToArray());

    private AgentException Refused(Refusal refusal, SimCommand command)
    {
        var message = $"Comando rifiutato: {refusal.Code}";
        if (refusal.StructureId is not null)
        {
            message += $" ({refusal.StructureId})";
        }

        if (refusal.MissingMoney > 0)
        {
            message += $", mancano {refusal.MissingMoney} soldi";
        }

        foreach (var item in refusal.MissingItems ?? [])
        {
            message += $", mancano {item.Amount} {item.ItemId}";
        }

        return new AgentException(refusal.Code.ToString(), message + ".") { Missing = Missing(refusal, command) };
    }

    private static AgentException Bad(string message) => new(AgentCodes.ParametriNonValidi, message);

    private TerrainMap Terrain() => View.Terrain ?? throw Bad("La partita non ha una mappa.");

    private static JsonObject CellJson(GridPosition cell) => new() { ["x"] = cell.X, ["y"] = cell.Y };

    internal static string DirectionName(Direction direction) => direction switch
    {
        Direction.North => "nord",
        Direction.East => "est",
        Direction.South => "sud",
        _ => "ovest"
    };

    private static Direction ParseDirection(string text) => text.ToLowerInvariant() switch
    {
        "north" or "nord" => Direction.North,
        "east" or "est" => Direction.East,
        "south" or "sud" => Direction.South,
        "west" or "ovest" => Direction.West,
        _ => throw Bad($"Direzione sconosciuta: {text}.")
    };

    private static bool Has(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    private static JsonElement Required(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : throw Bad($"Manca il parametro '{name}'.");

    private static int Int(JsonElement p, string name) =>
        Required(p, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number)
            ? number
            : throw Bad($"'{name}' deve essere un numero intero.");

    private static int? OptInt(JsonElement p, string name) => Has(p, name) ? Int(p, name) : null;

    private static bool? OptBool(JsonElement p, string name) =>
        !Has(p, name) ? null
        : Required(p, name).ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Bad($"'{name}' deve essere true o false.")
        };

    private static string Str(JsonElement p, string name) =>
        Required(p, name) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text
            ? text
            : throw Bad($"'{name}' deve essere un testo.");

    private static bool RequiredBool(JsonElement p, string name) =>
        OptBool(p, name) ?? throw Bad($"Manca il parametro '{name}'.");

    private static string? OptStr(JsonElement p, string name) => Has(p, name) ? Str(p, name) : null;

    private static GridPosition Cell(JsonElement p, string name)
    {
        var value = Required(p, name);
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Bad($"'{name}' deve essere una cella {{x, y}}.");
        }

        return new GridPosition(Int(value, "x"), Int(value, "y"));
    }

    /// <summary>A cell that must lie on the map.</summary>
    private GridPosition MapCell(JsonElement p, string name)
    {
        var cell = Cell(p, name);
        var terrain = Terrain();
        return terrain.InBounds(cell) ? cell : throw Bad($"'{name}' fuori dalla mappa ({terrain.Width}×{terrain.Height}).");
    }

    private readonly record struct Outcome(SimCommand Command, Refusal? Refusal, int MoneyDelta);
}
