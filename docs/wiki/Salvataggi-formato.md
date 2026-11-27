# Formato dei salvataggi

Come è fatto un salvataggio, quali versioni si leggono e cosa fare quando il formato cambia.

## Dove stanno

La radice dei dati del giocatore è `GameDataPaths.Root`: `%LOCALAPPDATA%/tIndustry` su Windows, `~/.local/share/tIndustry` su Linux, oppure la cartella indicata da `TINDUSTRY_DATA_DIR`. Sotto ci sono `godot-saves/` (i salvataggi) e `campaignProgress.json`. Le impostazioni (`settings.json`) seguono un'altra regola, descritta in [ARCHITETTURA.md](https://github.com/Juan0177/tIndustry/blob/main/docs/ARCHITETTURA.md#salvataggi-e-impostazioni).

Nelle prove usa sempre un profilo temporaneo (vedi [Compilare e avviare](Compilare-e-avviare)): i salvataggi veri non si toccano.

## Com'è fatto

Un salvataggio è un file JSON (`SaveFileData` / `FactorySaveStore`, in `src/TIndustry.Shared/Save/FactorySave.cs`) con:

- i metadati mostrati nell'elenco (fondi, seme, mappa, livello);
- l'**istantanea canonica** della simulazione, in base64 (la stessa usata per il checksum, vedi [Architettura](Architettura)).

Contiene solo lo stato applicato: comandi in coda e orologio non sono salvati. Porta anche le regole della partita, i droni con la loro coda di piani, i cantieri a metà, il livello del CORE, i magazzini, lo schermo di borsa, le macchine della Ricerca allargata e la sua logistica ed energia (gate, pacchi, ponte lungo, pannelli solari, generatori a combustione e batterie grandi) e, nei cantieri di sostituzione, i blocchi tolti col loro stato.

La scrittura è atomica: prima `<slot>.json.tmp`, poi la rinomina sullo slot.

## Versioni

| Versione | Stato |
|---|---|
| **23** | Corrente e unica che si legge (`FactorySaveData.CurrentVersion` e `MinReadableVersion`): un cantiere di sostituzione ricorda **un elenco** di blocchi tolti (`Replaced`, scritto solo per i cantieri di sostituzione, mai vuoto), ognuno con la sua descrizione (`Spec`, filtro del selezionatore compreso), i suoi oggetti (`Items`, il primo davanti) e il suo stato, scritto solo se non è a riposo: per selezionatori e gate i turni (`SorterTurns`), per il router il lato da provare, l'attesa e il lato da cui veniva l'oggetto (`RouterTurn`, `RouterWaitTicks`, `RouterFrom`), per il nastro a pacchi l'attesa del pacco (`StackWaitTicks`); per gli edifici di una famiglia i buffer, l'avanzamento e il carbone del forno o della fonderia avanzata (`Crafter`), i combustibili e la combustione del generatore (`Generator`) e la carica della batteria (`Charge`). Prima `Replaced` era un oggetto solo, il nastro tolto da un cambio di tier. Al caricamento una sostituzione non più valida (un blocco tolto che non è più logistica 1×1 o della famiglia, che esce dall'impronta, uno stato del tipo sbagliato) fa sparire il cantiere e manda al CORE quello che aveva preso e il contenuto dei blocchi tolti; un pacco fuori misura in un blocco tolto rende il file illeggibile |
| 22 | Rifiutata con il codice `OlderVersion` (aggiungeva la logistica e l'energia della Ricerca allargata, piano 2 (i gate tengono il loro turno di sinistra e destra nei turni del selezionatore, `SorterTurns`, senza campi nuovi): i pacchi del nastro a pacchi (`Count` di un oggetto sul nastro, da 2 a 10, assente per 1; solo sulle celle `conveyor-stack`) e l'attesa del pacco in formazione sulla prima cella della linea (`StackWaitTicks`, da 1 a 59, assente per 0); sull'entrata del ponte lungo (`bridge-long`) l'id della sua corrente (`PowerId`, a cui puntano i laser dei nodi) e la sua quota di corrente dell'ultimo bilancio (`PowerSatisfactionBp`, da 1 a 10 000, assente per 0: i nastri del tick dopo si muovono prima del bilancio); i pannelli solari (`SolarPanels`: id, cella e `DefinitionId` `solar` o `solar-large`, assente se non ce ne sono; la produzione si ricalcola a ogni tick); nei generatori il tipo (`DefinitionId` `combustion-generator`, assente per il generatore) e, se tengono un combustibile diverso dal primo della loro lista, i pezzi di ogni combustibile (`Fuels`: `ItemId` e `Count` nell'ordine del contenuto, assente se sono tutti del primo; `FuelBuffer` resta il totale); nelle batterie il tipo (`DefinitionId` `battery-large`, assente per la batteria). Un pacco fuori misura, un pacco su un nastro normale, un'attesa fuori misura, una corrente su una cella che non è l'entrata di un ponte lungo, un pannello solare, un generatore o una batteria di un altro tipo rendono il file illeggibile; un ponte con gli estremi di due ponti diversi (o più lontani della sua portata) si carica senza quel ponte) |
| 21 | Rifiutata con il codice `OlderVersion` (aggiungeva le macchine della Ricerca allargata (`Machines`: fonderia avanzata, pressa grande, separatore, plastificatore, ognuna con `DefinitionId`, ricetta, avanzamento e pezzi fatti `ItemsCrafted`, da cui dipende la sequenza del separatore), il trapano a impatto fra i `Miners` (per `DefinitionId`) e le celle coperte di ogni minatore (`CoveredDepositTiles`, limitate all'impronta; senza il campo, l'impronta intera). Una macchina con una definizione che non è una di queste quattro rende il file illeggibile; `Machines` mancava quando non ce n'erano) |
| 20 | Rifiutata con il codice `OlderVersion` (aggiungeva lo schermo di borsa (`MarketScreen`: id e cella, oggetto seguito `WatchedItemId`, ultimo esito del «Vendi tutto» `LastResult` con oggetto, incasso, LED `Blue`/`Purple`/`Yellow`, jackpot e tick; un LED o un oggetto che il Mercato non conosce rendevano il file illeggibile) |
| 19 | Rifiutata con il codice `OlderVersion` (aggiungeva il drone guidato dal giocatore: ingresso tenuto (`InputX`, `InputY`), cella e avanzamento dello scavo a mano (`MiningTile`, `MiningProgress`) e stiva (`HoldItemId`, `HoldCount`)) |
| 18 | Rifiutata con il codice `OlderVersion` (aggiungeva la logistica come Mindustry: code dell'incrocio, oggetto e turno del router, turni e filtro opzionale dei selezionatori e dell'estrattore) |
| 17 | Rifiutata con il codice `OlderVersion` (aggiungeva i laser della rete di corrente (`PowerLinks`, coppie di id) e la carica di ogni batteria (`Batteries`); toglie la riserva unica di corrente (`PowerBuffer`, `PowerCapacity`)) |
| 16 | Rifiutata con il codice `OlderVersion` (sostituisce la notte fissa con il tempo del mondo (`Rules.DayNight`: `Cycle`, `AlwaysDay` o `AlwaysNight`) e aggiunge il tick del primo blocco (`FirstBuildTick`) e se il primo attacco è già scattato (`FirstAttackRaised`)) |
| 15 | Rifiutata con il codice `OlderVersion` (aggiungeva il livello del CORE (`CoreTier`), i container e i vault (`Storages`, col contenuto dei depositi a sé), la spunta «solo a CORE pieno» e l'accumulatore della vendita automatica per oggetto) |
| 14 e precedenti | Rifiutate con il codice `OlderVersion` («versione non più supportata»): il codice di conversione è stato tolto |

**Regola: cambiare il formato vuol dire alzare `CurrentVersion`.** Un campo nuovo, un campo tolto o un significato diverso richiedono una versione nuova e, se possibile, la lettura di quelle precedenti.

## Il terreno non si salva

Il terreno è dato, non stato: il salvataggio dice come rifarlo.

- `"classico"`: rigenerato da seme e misura col generatore classico;
- `"biomi-1"` (o `"biomi"` nei primi v12): rigenerato con `MapGenSettings.Normal(misura, seme)`;
- `"campagna"`: riletto dal file della mappa `MapId` in `data/maps/`, che deve avere ancora la stessa misura.

Se il terreno rigenerato ha un'impronta diversa da quella salvata, o la mappa manca, è cambiata o il generatore è sconosciuto, il caricamento si ferma con un errore: la fabbrica non finisce mai su un altro terreno. Per questo **un generatore pubblicato non si modifica mai**: una generazione diversa è un generatore nuovo con un nome nuovo (vedi [Mappe e terreno](Mappe-e-terreno)).

## Errori di caricamento

Ogni caricamento fallito dà un `SaveLoadFailure` con un codice `SaveLoadError` (`OlderVersion`, `Unreadable`, e i casi della mappa come `UnknownGenerator`, `TerrainChanged`, `CampaignMapMissing`, `CampaignMapChanged`…). Il client lo traduce con la chiave `salvataggi.errore.<Code>`. La partita in corso non cambia. Al caricamento anche i cantieri vengono validati: uno non più costruibile sparisce e rende al Core quanto aveva preso.

## Per approfondire

- [docs/ARCHITETTURA.md, Salvataggi e impostazioni](https://github.com/Juan0177/tIndustry/blob/main/docs/ARCHITETTURA.md#salvataggi-e-impostazioni)
- [src/TIndustry.Shared/Save/FactorySave.cs](https://github.com/Juan0177/tIndustry/blob/main/src/TIndustry.Shared/Save/FactorySave.cs)
- [ADR 0002](https://github.com/Juan0177/tIndustry/blob/main/docs/decisioni/0002-sincronizzazione-ibrida.md) (istantanea) e [ADR 0005](https://github.com/Juan0177/tIndustry/blob/main/docs/decisioni/0005-mappe-seme-e-file.md) (terreno per nome)
- [Architettura](Architettura) · [Mappe e terreno](Mappe-e-terreno) · [Test e playtest](Test-e-playtest)

<!-- navigazione: generata da tools/dev/wiki_navigazione.py -->

---

[← Pagina precedente: Contenuti e dati](Contenuti-e-dati) · [Torna alla Home](Home) · [Pagina successiva: Arte generata →](Arte-generata)

<!-- /navigazione -->
