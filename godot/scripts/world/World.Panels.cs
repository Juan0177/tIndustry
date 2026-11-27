using Godot;
using TIndustry.Shared;

namespace TIndustry.Godot;

/// <summary>HUD panels and overlays (Ricerca, Mercato, Campagna, Home, Salvataggi, Impostazioni, Tutorial, FPS/risorse).</summary>
public partial class World
{
    /// <summary>The HUD's root Control (<see cref="UiScale.RootOf"/>): parent of every HUD control and panel.</summary>
    internal Control UiRoot => UiScale.RootOf(GetNode<CanvasLayer>("Hud"));

    private void EnsureHud()
    {
        var hudRoot = UiRoot;
        // Demote legacy debug label if present.
        if (hudRoot.HasNode("Status"))
        {
            hudRoot.GetNode("Status").QueueFree();
        }

        if (hudRoot.HasNode("FactoryHud"))
        {
            _hud = hudRoot.GetNode<Hud>("FactoryHud");
        }
        else
        {
            _hud = new Hud { Name = "FactoryHud" };
            hudRoot.AddChild(_hud);
        }

        _hud.ToolChosen += OnHudToolChosen;
        _hud.ResearchRequested += ToggleResearch;
        _hud.MercatoRequested += ToggleMercato;
        _hud.CampaignRequested += ToggleCampaign;
        _hud.BuildQueueFocusRequested += FocusCameraOn;
        _hud.MenuRequested += () =>
        {
            AutoSaveContinue(quiet: true);
            _home?.Open(inGame: true);
        };
        _hud.SetSelectedTool(Hud.ToolKind.None);
        _hud.SetDirectionLabel(_placeDir);
    }

    /// <summary>The filter card of sorters and extractors (<see cref="FilterPanel"/>), over the HUD but under the panels.</summary>
    private void EnsureFilterPanel()
    {
        var hudRoot = UiRoot;
        _filterPanel = hudRoot.GetNodeOrNull<FilterPanel>("FilterPanel");
        if (_filterPanel is null)
        {
            _filterPanel = new FilterPanel { Name = "FilterPanel" };
            hudRoot.AddChild(_filterPanel);
        }

        _filterPanel.FilterChosen += (tile, itemId) => SubmitCommand(new SetBlockFilter(LocalPlayer, tile, itemId));
    }

    /// <summary>
    /// The block covering <paramref name="cell"/> takes a filter (sorter, inverted sorter, extractor) or follows an item
    /// (the market screen): its anchor cell (the screen's origin), its structure id and its filter as the player will
    /// see it, the last filter already sent this tick included.
    /// </summary>
    private bool TryGetFilterBlock(GridPosition cell, out GridPosition anchor, out string structureId, out string? filter)
    {
        anchor = cell;
        structureId = "";
        filter = null;
        if (_view is null)
        {
            return false;
        }

        if (_view.Belts.TryGetValue(cell, out var belt) && belt.Kind == LogisticsKind.Sorter)
        {
            structureId = belt.Definition.Id;
            filter = belt.FilterItemId;
        }
        else if (_view.Extractors.FirstOrDefault(e => e.Position == cell) is { } extractor)
        {
            structureId = Extractor.BuildingId;
            filter = extractor.FilterItemId;
        }
        else if (_view.MarketScreen is { } screen && screen.Occupies(cell))
        {
            anchor = screen.Position;
            structureId = MarketScreen.BuildingId;
            filter = screen.WatchedItemId;
        }
        else
        {
            return false;
        }

        var at = anchor;
        if (PendingCommands.OfType<SetBlockFilter>().LastOrDefault(c => c.Tile == at) is { } pending)
        {
            filter = pending.ItemId;
        }

        return true;
    }

    /// <summary>True when the filter card is open on the block with a filter covering <paramref name="cell"/>.</summary>
    private bool FilterPanelOpenOn(GridPosition cell) =>
        _filterPanel is { IsOpen: true, Tile: { } tile } && TryGetFilterBlock(cell, out var anchor, out _, out _) && anchor == tile;

    /// <summary>Side in cells of the block with a filter on <paramref name="anchor"/> (the market screen is 2×2).</summary>
    private int FilterBlockSize(GridPosition anchor) =>
        _view?.MarketScreen is { } screen && screen.Position == anchor ? MarketScreen.Size : 1;

    /// <summary>
    /// A click with no block selected on a block with a filter: its card opens (the same block again closes it). The
    /// market screen offers only the items the Market trades.
    /// </summary>
    private void ToggleFilterPanel(GridPosition anchor, string structureId, string? filter)
    {
        if (_filterPanel is null || _view is null)
        {
            return;
        }

        if (_filterPanel.IsOpen && _filterPanel.Tile == anchor)
        {
            _filterPanel.Close();
            return;
        }

        IReadOnlyList<string> items = structureId == MarketScreen.BuildingId
            ? _view.MarketItems.Select(i => i.ItemId).ToList()
            : _view.Content.ItemIds;
        _filterPanel.Open(anchor, structureId, filter, items, _view.Content);
        SyncFilterPanel();
    }

    /// <summary>
    /// Per frame: the filter card follows its block on screen, and closes when the block is gone, another tool is in
    /// hand, a panel covers the game or the HUD is hidden.
    /// </summary>
    private void SyncFilterPanel()
    {
        if (_filterPanel is not { IsOpen: true, Tile: { } tile })
        {
            return;
        }

        if (!HudVisible || PanelOpen || _tool != BuildTool.None || !TryGetFilterBlock(tile, out var anchor, out _, out _)
            || anchor != tile)
        {
            _filterPanel.Close();
            return;
        }

        // World → viewport (camera) → HUD root units (the HUD layer is scaled by the UI scale).
        var canvas = GetViewport().GetCanvasTransform();
        var scale = UiScale.Factor;
        var size = FilterBlockSize(tile);
        var top = canvas * new Vector2((tile.X + size * 0.5f) * TileSize, tile.Y * TileSize) / scale;
        var bottom = canvas * new Vector2((tile.X + size * 0.5f) * TileSize, (tile.Y + size) * TileSize) / scale;
        var area = UiRoot.Size;
        if (bottom.Y < 0f || top.Y > area.Y || top.X < 0f || top.X > area.X)
        {
            _filterPanel.Close(); // the block left the screen: the card is not pinned to an edge
            return;
        }

        _filterPanel.PlaceNear(top, bottom);
    }

    /// <summary>The card of a belt path selected with a double click (<see cref="BeltPathPanel"/>), under the panels.</summary>
    private void EnsureBeltPathPanel()
    {
        var hudRoot = UiRoot;
        _beltPathPanel = hudRoot.GetNodeOrNull<BeltPathPanel>("BeltPathPanel");
        if (_beltPathPanel is null)
        {
            _beltPathPanel = new BeltPathPanel { Name = "BeltPathPanel" };
            hudRoot.AddChild(_beltPathPanel);
        }

        _beltPathPanel.ReplaceChosen += ReplaceBeltPath;
    }

    // What the belt path card's buttons were made from (the belts of its cells, the unlocked belts): rebuilt on a change.
    // What the belt path card's options were built from: each cell's conveyor and whether each conveyor is unlocked
    // (in the content's order). Compared every frame with plain loops, so the options are rebuilt only when they change.
    private ConveyorDefinition?[] _beltPathDefinitions = [];
    private bool[] _beltPathUnlocked = [];

    /// <summary>The cells a path is made of: belts of any tier and stack conveyors, nothing else (<see cref="BeltPath"/>).</summary>
    private static bool IsPathBelt(BeltGridCell cell) => cell.Kind is LogisticsKind.Belt or LogisticsKind.Stack;

    /// <summary>
    /// A double click with no block selected on a belt (<see cref="LogisticsKind.Belt"/> or <see cref="LogisticsKind.Stack"/>):
    /// its whole path (<see cref="BeltPath.Walk"/>) is selected and its card opens by the cell. False anywhere else (the
    /// double click then is two clicks, as before).
    /// </summary>
    private bool TryOpenBeltPath(GridPosition cell)
    {
        if (_beltPathPanel is null || _view is null || PanelOpen || !GameInPlay || !HudVisible || _tool != BuildTool.None)
        {
            return false;
        }

        var cells = BeltPath.Walk(_view.Belts, cell);
        if (cells.Count == 0)
        {
            return false;
        }

        _filterPanel?.Close(); // one card at a time
        _selectedNode = null;
        BeltPathInputsChanged(cells);
        _beltPathPanel.Open(cell, cells, BeltPathOptions(cells), _view.Content);
        SyncBeltPathPanel();
        return true;
    }

    /// <summary>
    /// One option per unlocked belt, in the content's order: what replacing the path's cells that are not of it costs
    /// (<see cref="Construction.ReplacementDifference"/> over <see cref="IGameView.ReplacedBy"/>, the simulation's own
    /// rule) and how many cells it would replace (a planned cell is not).
    /// </summary>
    private List<BeltPathOption> BeltPathOptions(IReadOnlyList<GridPosition> cells)
    {
        var options = new List<BeltPathOption>();
        if (_view is null)
        {
            return options;
        }

        foreach (var conveyor in _view.Content.Conveyors)
        {
            if (conveyor.Kind is not (LogisticsKind.Belt or LogisticsKind.Stack) || !_view.IsStructureUnlocked(conveyor.Id))
            {
                continue;
            }

            var replacements = new List<(BuildSpec Spec, IReadOnlyList<BuildSpec> Replaced)>();
            foreach (var cell in cells)
            {
                if (!_view.Belts.TryGetValue(cell, out var belt) || belt.Definition.Id == conveyor.Id)
                {
                    continue;
                }

                var spec = new BuildSpec(conveyor.Id, null, cell, belt.Direction);
                if (_view.ReplacedBy(spec) is { Count: > 0 } replaced)
                {
                    replacements.Add((spec, replaced));
                }
            }

            options.Add(new BeltPathOption(conveyor.Id, Construction.ReplacementDifference(_view.Content, replacements),
                replacements.Count));
        }

        return options;
    }

    /// <summary>
    /// True when the path's conveyors or the unlocked conveyors differ from the last call (the first call on a new path
    /// too); the call remembers them. No allocation unless the path's length or the content changes.
    /// </summary>
    private bool BeltPathInputsChanged(IReadOnlyList<GridPosition> cells)
    {
        if (_view is null)
        {
            return false;
        }

        var changed = false;
        if (_beltPathDefinitions.Length != cells.Count)
        {
            _beltPathDefinitions = new ConveyorDefinition?[cells.Count];
            changed = true;
        }

        for (var i = 0; i < cells.Count; i++)
        {
            var definition = _view.Belts.TryGetValue(cells[i], out var belt) ? belt.Definition : null;
            if (!ReferenceEquals(definition, _beltPathDefinitions[i]))
            {
                _beltPathDefinitions[i] = definition;
                changed = true;
            }
        }

        var conveyors = _view.Content.Conveyors;
        if (_beltPathUnlocked.Length != conveyors.Count)
        {
            _beltPathUnlocked = new bool[conveyors.Count];
            changed = true;
        }

        for (var i = 0; i < conveyors.Count; i++)
        {
            var unlocked = _view.IsStructureUnlocked(conveyors[i].Id);
            if (unlocked != _beltPathUnlocked[i])
            {
                _beltPathUnlocked[i] = unlocked;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// The card's choice: one <see cref="PlaceBelt"/> per cell of the path not already of <paramref name="conveyorId"/>,
    /// each with its own direction (a replacement, <see cref="BeltOverBelt.Replace"/>), sent as a dragged line is: the
    /// refusals of the cells that cannot change say why once.
    /// </summary>
    private void ReplaceBeltPath(IReadOnlyList<GridPosition> cells, string conveyorId)
    {
        if (_view is null || !GameInPlay)
        {
            return;
        }

        _lineToasts.Clear();
        foreach (var cell in cells)
        {
            if (_view.Belts.TryGetValue(cell, out var belt) && IsPathBelt(belt) && belt.Definition.Id != conveyorId)
            {
                SubmitCommand(new PlaceBelt(LocalPlayer, cell, belt.Direction, conveyorId), quietWhenBlocked: true);
            }
        }
    }

    /// <summary>
    /// Per frame: the belt path card follows the cell it was opened on, its buttons follow the path's belts and the
    /// unlocked ones; it closes when a cell of the path is no longer a belt, another tool is in hand, a panel covers the
    /// game, the HUD is hidden or the cell leaves the screen.
    /// </summary>
    private void SyncBeltPathPanel()
    {
        if (_beltPathPanel is not { IsOpen: true, StartCell: { } anchor })
        {
            return;
        }

        var cells = _beltPathPanel.Cells;
        if (_view is null || !HudVisible || PanelOpen || _tool != BuildTool.None
            || cells.Any(c => !_view.Belts.TryGetValue(c, out var belt) || !IsPathBelt(belt)))
        {
            _beltPathPanel.Close();
            return;
        }

        if (BeltPathInputsChanged(cells))
        {
            _beltPathPanel.SetOptions(BeltPathOptions(cells));
        }

        // World → viewport (camera) → HUD root units, as the filter card.
        var canvas = GetViewport().GetCanvasTransform();
        var scale = UiScale.Factor;
        var top = canvas * new Vector2((anchor.X + 0.5f) * TileSize, anchor.Y * TileSize) / scale;
        var bottom = canvas * new Vector2((anchor.X + 0.5f) * TileSize, (anchor.Y + 1) * TileSize) / scale;
        var area = UiRoot.Size;
        if (bottom.Y < 0f || top.Y > area.Y || top.X < 0f || top.X > area.X)
        {
            _beltPathPanel.Close(); // the cell left the screen: the card is not pinned to an edge
            return;
        }

        _beltPathPanel.PlaceNear(top, bottom);
    }

    private void EnsureResearchPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("ResearchPanel"))
        {
            _research = hudRoot.GetNode<ResearchPanel>("ResearchPanel");
        }
        else
        {
            _research = new ResearchPanel { Name = "ResearchPanel" };
            hudRoot.AddChild(_research);
        }

        _research.UnlockedChanged += () =>
        {
            SyncResearchLocks();
            CheckCampaignComplete();
            if (_view is not null)
            {
                _hud?.ShowToast(Testi.T("ricerca.sbloccato"));
            }
        };
    }

    private void EnsureMercatoPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("MercatoPanel"))
        {
            _mercato = hudRoot.GetNode<MercatoPanel>("MercatoPanel");
        }
        else
        {
            _mercato = new MercatoPanel { Name = "MercatoPanel" };
            hudRoot.AddChild(_mercato);
        }

        _mercato.SoldChanged += () =>
        {
            UpdateHud();
            CheckCampaignComplete();
            if (_view is not null)
            {
                _hud?.ShowToast(Testi.F("mercato.venduto.fondi", _view.Wallet.Money));
            }
        };
        _mercato.AutoSellChanged += UpdateHud;
    }

    private void EnsureCampaignSelectPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("CampaignSelectPanel"))
        {
            _campaignSelect = hudRoot.GetNode<CampaignSelectPanel>("CampaignSelectPanel");
        }
        else
        {
            _campaignSelect = new CampaignSelectPanel { Name = "CampaignSelectPanel" };
            hudRoot.AddChild(_campaignSelect);
        }

        _campaignSelect.LevelChosen += level =>
            RunMapTask(() => OnCampaignLevelChosenAsync(level), m => _campaignSelect?.ShowError(m));
        _campaignSelect.Closed += () =>
        {
            if (_returnHomeAfterCampaign)
            {
                _returnHomeAfterCampaign = false;
                _home?.Open();
            }
        };
    }

    private LoadingScreen? _loading;

    /// <summary>
    /// The loading screen (<see cref="LoadingScreen"/>, see <see cref="WithLoadingAsync"/>): made last, so it covers
    /// every panel and overlay of the HUD.
    /// </summary>
    private void EnsureLoadingScreen()
    {
        var hudRoot = UiRoot;
        _loading = hudRoot.GetNodeOrNull<LoadingScreen>("LoadingScreen");
        if (_loading is null)
        {
            _loading = new LoadingScreen { Name = "LoadingScreen" };
            hudRoot.AddChild(_loading);
        }

        hudRoot.MoveChild(_loading, hudRoot.GetChildCount() - 1);
    }

    /// <summary>
    /// A level picked on the campaign list (also the scripted playtests, which call it directly): one whose map cannot
    /// load keeps the list open with the reason.
    /// </summary>
    private bool OnCampaignLevelChosen(CampaignLevelDefinition level)
    {
        if (StartCampaignLevel(level, toast: true) is { } error)
        {
            _campaignSelect?.ShowError(error);
            return false;
        }

        _returnHomeAfterCampaign = false;
        _campaignSelect?.Close();
        _home?.Close();
        return true;
    }

    /// <summary>The player's pick on the campaign list: the level opens behind the loading screen.</summary>
    private Task OnCampaignLevelChosenAsync(CampaignLevelDefinition level) =>
        WithLoadingAsync(1, async phase =>
        {
            await phase("mappa.generazione");
            return OnCampaignLevelChosen(level);
        });

    private void EnsureHomePanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("HomePanel"))
        {
            _home = hudRoot.GetNode<HomePanel>("HomePanel");
        }
        else
        {
            _home = new HomePanel { Name = "HomePanel" };
            hudRoot.AddChild(_home);
        }

        // Keep Home above other HUD so it covers dock/info while choosing.
        hudRoot.MoveChild(_home, hudRoot.GetChildCount() - 1);

        _home.ResumeChosen += () => _home?.Close();
        _home.ContinuaChosen += () => RunMapTask(OnHomeContinuaAsync, m => _home?.ShowError(m));
        _home.CampaignChosen += OnHomeCampaign;
        _home.NewGameChosen += OpenNewGamePanel;
        _home.SavesChosen += OpenSavesManager;
        _home.SettingsChosen += OpenSettings;
        _home.QuitChosen += QuitGame;
    }

    private void EnsureNewGamePanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("NewGamePanel"))
        {
            _newGame = hudRoot.GetNode<NewGamePanel>("NewGamePanel");
        }
        else
        {
            _newGame = new NewGamePanel { Name = "NewGamePanel" };
            hudRoot.AddChild(_newGame);
        }

        hudRoot.MoveChild(_newGame, hudRoot.GetChildCount() - 1);
        _newGame.StartRequested += (size, seed, dayNight) => RunMapTask(() => StartNewGameFromPanelAsync(size, seed, dayNight), ShowNewGameError);
        _newGame.Cancelled += () => _home?.Open();
    }

    /// <summary>A failed new game: on the Nuova partita panel while it is open (a toast would sit under it).</summary>
    private void ShowNewGameError(string message)
    {
        if (_newGame?.IsOpen == true)
        {
            _newGame.ShowError(message);
        }
        else
        {
            _hud?.ShowToast(message);
        }
    }

    /// <summary>Home → Nuova partita: pick size and seed (<see cref="NewGamePanel"/>), or <paramref name="seed"/> (playtests).</summary>
    private void OpenNewGamePanel() => OpenNewGamePanel(null);

    private void OpenNewGamePanel(int? seed)
    {
        _home?.Close();
        _newGame?.Open(seed);
    }

    /// <summary>
    /// The one way out of the game, for Home "Esci" and the window's close button (Godot's automatic quit on close is
    /// off, see <see cref="_Ready"/>): Continua is saved if a game was played (Raylib parity), then the tree quits.
    /// </summary>
    private void QuitGame()
    {
        // Mid-load the game behind is about to be replaced (or half attached): Continua keeps the last save.
        if (!_loadingBusy)
        {
            AutoSaveContinue(quiet: true);
        }

        GetTree().Quit();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            QuitGame();
        }
        else if (what == NotificationTranslationChanged)
        {
            // The cached power texts are in the old language.
            _selectionText = null;
            _powerTipText = null;
            _powerTipKey = null;
            _screenTipText = null;
            _screenTipKey = null;
        }
        else if (what == NotificationApplicationFocusOut)
        {
            CancelDrags(); // the release would never arrive: the drags send nothing, hand mining stops
            ReleaseDroneKeys(); // and the drone stops: no key stays held
            _windowFocused = false; // a jackpot sequence pauses until the focus comes back
        }
        else if (what == NotificationApplicationFocusIn)
        {
            _windowFocused = true;
        }
    }

    private void EnsureSavesPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("SavesPanel"))
        {
            _saves = hudRoot.GetNode<SavesPanel>("SavesPanel");
        }
        else
        {
            _saves = new SavesPanel { Name = "SavesPanel" };
            hudRoot.AddChild(_saves);
        }

        hudRoot.MoveChild(_saves, hudRoot.GetChildCount() - 1);
        _saves.SlotLoadRequested += slotId => RunMapTask(() => OnSavesSlotLoadAsync(slotId), m => _saves?.ShowStatus(m));
        _saves.SaveAsRequested += OnSavesSaveAs;
        _saves.Closed += () => _home?.Open();
        _saves.MapName = CampaignMapName;
        _saves.LevelName = CampaignLevelName;
    }

    private void OpenSavesManager()
    {
        _home?.Close();
        _research?.Close();
        _mercato?.Close();
        _campaignSelect?.Close();
        _settingsFromHome = false; // Saves goes back to the Home itself: closing Impostazioni must not reopen it under
        _settingsPanel?.Close();
        _saves?.Open();
    }

    private async Task OnSavesSlotLoadAsync(string slotId)
    {
        var loaded = await LoadGameWithScreenAsync(
            slotId, Testi.F("salvataggi.caricato", slotId), m => _saves?.ShowStatus(m), () =>
            {
                _saves?.Close();
                _home?.Close();
            });
        if (loaded)
        {
            BeginTutorialIfNeeded();
        }
    }

    private void OnSavesSaveAs()
    {
        if (_view is null)
        {
            _hud?.ShowToast(Testi.T("salvataggi.nessuna.partita"));
            return;
        }

        var id = FactorySaveStore.CreateSlotId();
        SaveGame(id, Testi.F("salvataggi.salvato.come", id));
        _saves?.NotifySavedAs(id);
    }

    /// <summary>Raylib AutoSaveContinue: write live factory to Continua when leaving play (only if a game was played).</summary>
    private void AutoSaveContinue(bool quiet = false)
    {
        try
        {
            if (!_continueAutoSave.TrySave(_host))
            {
                return; // nothing played this session: keep the existing Continua untouched
            }

            if (!quiet)
            {
                _hud?.ShowToast(Testi.T("salvataggi.continua.aggiornata"));
            }

            GD.Print($"Autosave Continua → {FactorySaveStore.SlotPath(FactorySaveStore.ContinueSlotId)}");
        }
        catch (Exception ex)
        {
            GD.PushError($"Autosave failed: {ex.Message}");
        }
    }

    private void EnsureSettingsPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("SettingsPanel"))
        {
            _settingsPanel = hudRoot.GetNode<SettingsPanel>("SettingsPanel");
        }
        else
        {
            _settingsPanel = new SettingsPanel { Name = "SettingsPanel" };
            hudRoot.AddChild(_settingsPanel);
        }

        hudRoot.MoveChild(_settingsPanel, hudRoot.GetChildCount() - 1);
        // Opened from the Home: closing it goes back to the Home.
        _settingsPanel.Closed += () =>
        {
            if (_settingsFromHome)
            {
                _settingsFromHome = false;
                _home?.Open();
            }
        };
        _settingsPanel.Applied += OnSettingsApplied;
        // The tutorial plays on the game behind (as before), not under a reopened Home.
        _settingsPanel.ReplayTutorialRequested += () =>
        {
            _home?.Close();
            BeginTutorialIfNeeded(force: true);
        };
    }

    private void EnsureTutorialPanel()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("TutorialPanel"))
        {
            _tutorial = hudRoot.GetNode<TutorialPanel>("TutorialPanel");
        }
        else
        {
            _tutorial = new TutorialPanel { Name = "TutorialPanel" };
            hudRoot.AddChild(_tutorial);
        }

        hudRoot.MoveChild(_tutorial, hudRoot.GetChildCount() - 1);
        _tutorial.Completed += () => _hud?.ShowToast(Testi.T("tutorial.completato"));
        _tutorial.Skipped += () => _hud?.ShowToast(Testi.T("tutorial.saltato"));
    }

    private void EnsureFpsOverlay()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("FpsOverlay"))
        {
            _fpsLabel = hudRoot.GetNode<Label>("FpsOverlay");
        }
        else
        {
            _fpsLabel = new Label
            {
                Name = "FpsOverlay",
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _fpsLabel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            _fpsLabel.OffsetLeft = -120;
            _fpsLabel.OffsetTop = 8;
            _fpsLabel.OffsetRight = -12;
            _fpsLabel.OffsetBottom = 32;
            _fpsLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _fpsLabel.ThemeTypeVariation = UiTheme.Avviso;
            hudRoot.AddChild(_fpsLabel);
        }

        SyncFpsOverlay();
    }

    private void EnsureResourceOverlay()
    {
        var hudRoot = UiRoot;
        if (hudRoot.HasNode("ResourceOverlay"))
        {
            _resourceLabel = hudRoot.GetNode<Label>("ResourceOverlay");
        }
        else
        {
            _resourceLabel = new Label
            {
                Name = "ResourceOverlay",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Text = "FPS —\nCPU —\nRAM —"
            };
            // Top-right: the top-left column belongs to menu / core / objectives.
            _resourceLabel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            _resourceLabel.OffsetLeft = -280;
            _resourceLabel.OffsetTop = 8;
            _resourceLabel.OffsetRight = -12;
            _resourceLabel.OffsetBottom = 140;
            _resourceLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _resourceLabel.ThemeTypeVariation = UiTheme.Avviso;
            hudRoot.AddChild(_resourceLabel);
        }

        SyncResourceOverlay();
    }

    private void SyncFpsOverlay()
    {
        if (_fpsLabel is null)
        {
            return;
        }

        // Raylib: corner FPS only when resource overlay is off; never over the Home (HudVisible).
        _fpsLabel.Visible = HudVisible && _settings.ShowFps && !_settings.ShowResourceOverlay;
    }

    private void SyncResourceOverlay()
    {
        if (_resourceLabel is null)
        {
            return;
        }

        _resourceLabel.Visible = HudVisible && _settings.ShowResourceOverlay;
    }

    private void OpenSettings()
    {
        _settingsFromHome = _home?.IsOpen == true;
        _home?.Close();
        _research?.Close();
        _mercato?.Close();
        _campaignSelect?.Close();
        _settingsPanel?.Open(_settings);
    }

    private void OnSettingsApplied()
    {
        ApplyUiScale();
        ApplyGraphicsSettings();
        SyncFpsOverlay();
        SyncResourceOverlay();
        _hud?.ShowToast(Testi.F("impostazioni.applicate.toast",
            ClientSettings.UiScaleLabel(_settings.UiScalePercent), Testi.T(_settings.VSync ? "comune.on" : "comune.off")));
    }

    /// <summary>The UI scale of the settings on the HUD (the palette redraws its icons for the new factor).</summary>
    private void ApplyUiScale()
    {
        UiScale.Apply(_settings.UiScalePercent);
        _hud?.OnUiScaleChanged();
    }

    private void BeginTutorialIfNeeded(bool force = false)
    {
        if (!force && _settings.TutorialCompleted)
        {
            return;
        }

        if (force)
        {
            _settings.TutorialCompleted = false;
            _settings.Save();
        }

        _home?.Close();
        _settingsPanel?.Close();
        _tutorialCamAnchor = null;
        _tutorialDroneAnchor = null;
        _tutorial?.Open(_settings);
    }

    /// <summary>
    /// Per-frame: hide the tutorial card under full-screen panels and auto-complete the current step
    /// once the player has done what it asks.
    /// </summary>
    private void SyncTutorial()
    {
        if (_tutorial is null || !_tutorial.IsOpen)
        {
            return;
        }

        _tutorial.SetSuppressed(PanelOpen);

        if (_view is null)
        {
            return;
        }

        var done = _tutorial.CurrentStep switch
        {
            TutorialPanel.Step.Camera => CameraMovedSinceTutorialStart() || DroneMovedSinceTutorialStart(),
            TutorialPanel.Step.Palette => _tool != BuildTool.None,
            TutorialPanel.Step.Miner => _view.Miners.Count > 0,
            TutorialPanel.Step.BeltToCore => _view.CoreDeliveredItems > 0,
            TutorialPanel.Step.Mercato => _mercato?.IsOpen == true,
            TutorialPanel.Step.Ricerca => _research?.IsOpen == true,
            TutorialPanel.Step.Forno => _view.Smelters.Count > 0,
            _ => false
        };
        if (done)
        {
            _tutorial.CompleteStep(_tutorial.CurrentStep);
        }
    }

    private Vector2? _tutorialDroneAnchor;

    /// <summary>The first step is done once the drone has flown more than two cells (WASD).</summary>
    private bool DroneMovedSinceTutorialStart()
    {
        if (LocalDrone is not { } drone)
        {
            return false;
        }

        var now = new Vector2(drone.X, drone.Y);
        _tutorialDroneAnchor ??= now;
        return _tutorialDroneAnchor.Value.DistanceTo(now) > 2f;
    }

    private bool CameraMovedSinceTutorialStart()
    {
        if (GetNodeOrNull<Camera2D>("Camera") is not { } cam)
        {
            return false;
        }

        var now = (cam.Position, cam.Zoom.X);
        _tutorialCamAnchor ??= now;
        var anchor = _tutorialCamAnchor.Value;
        return anchor.Position.DistanceTo(now.Position) > TileSize * 2 || Math.Abs(anchor.Zoom - now.X) > 0.05f;
    }
}
