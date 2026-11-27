# Domande frequenti

Risposte rapide ai problemi più comuni in partita, ricavate da come il gioco funziona davvero.

## Perché il nastro non prende gli oggetti dal lato?

Quasi sempre è un **Nastro rinforzato**: prende dagli altri nastri da ogni lato, ma da edifici, router, selezionatori, ponti e incroci **solo da dietro**. Usa un nastro normale (T1, T2, T3) dove vuoi raccogliere dai lati. Un'altra causa: un nastro non prende mai dal nastro che ha **di fronte** (due nastri testa a testa). Vedi [Logistica](Logistica).

## Perché il minatore non produce?

- Non è su un giacimento, o ne copre poche celle: con 2 celle su 4 va a metà velocità.
- Il **titanio** si scava solo col **Minatore T2**.
- Non ha dove mettere il minerale: serve un nastro accanto che **si allontani** dal minatore (un nastro che punta verso di lui non riceve nulla), oppure un forno, un assemblatore o il CORE a contatto diretto.
- Il nastro d'uscita è pieno perché più avanti la linea è bloccata.

## Perché il forno è fermo?

- Non ha **né carbone né corrente**. Portagli carbone con un nastro (1 Carbone ogni 6 secondi di lavoro) oppure collegalo a un generatore acceso (vedi [Energia](Energia)).
- Non ha gli ingredienti di una ricetta: per esempio 2 Ferro grezzo per una lastra.
- Sul nastro d'ingresso c'è un oggetto che il forno non usa (il Rame grezzo, per dire): resta lì e ferma tutto il resto. Separa i flussi con un selezionatore.
- Non può far uscire le lastre: manca un nastro che si allontani, o è pieno.

## Perché il forno non va più veloce con la corrente?

Il blocco deve stare nella **stessa rete** di un generatore acceso: o lo **tocca**, o è collegato con un laser a un nodo (raggio 6 celle il Nodo T1, 10 il Nodo T2, misurato fra i bordi) e i nodi si passano la corrente in catena. Un nodo ha un numero massimo di collegamenti (6 il T1, 10 il T2): clicca il nodo e poi il blocco per collegarlo a mano. Il generatore deve avere carbone, altrimenti è spento. Se la corrente della rete non basta, tutte le sue macchine rallentano insieme; il forno con carbone torna a bruciarlo. Una Batteria aiuta a coprire i buchi (vedi [Energia](Energia)).

## Perché il drone non finisce il blocco?

Il cantiere è fermo perché nel CORE **mancano i materiali**: passaci sopra col mouse ("Mancano: …") o guarda il riquadro della coda in alto a sinistra, che diventa ambra. Riparte da solo quando i materiali arrivano. Se hai acceso la **vendita automatica** nel Mercato, quello che arriva al CORE si vende subito e il magazzino non cresce. Vedi [Costruzione](Costruzione).

## Perché non riesco a piazzare un blocco qui?

L'anteprima rossa con la X ha il motivo scritto in basso:

| Motivo | Cosa fare |
|---|---|
| C'è una parete | Spostati, o scavalcala con un ponte |
| Acqua profonda | Costruisci sull'acqua bassa vicino alle rive, o scavalca con un ponte |
| Non puoi costruire sul CORE | Spostati di una cella |
| Cella occupata o non valida | C'è già un blocco, un piano o un cantiere. Un blocco della stessa famiglia si sostituisce piazzandoci sopra solo se sta tutto dentro l'impronta nuova e le altre celle sono libere |
| Serve il Minatore T2 per il titanio | Sblocca il Minatore T2 nella Ricerca |
| … bloccato: sbloccalo in Ricerca (T) | Sbloccalo con `T` |

## Come potenzio nastri, minatori e batterie?

Piazza il blocco nuovo **sopra** quello vecchio, come in Mindustry: l'anteprima diventa verde con un doppio contorno e paghi solo la differenza. Vale fra tutti i blocchi logistici 1×1 (non i ponti) e dentro le famiglie minatori, forni, generatori e batterie. Per un'intera linea di nastri fai **doppio clic** su un nastro e scegli il tier nella scheda che compare. Vedi [Costruzione](Costruzione#sostituire-piazzando-sopra).

## Perché smontando non mi torna niente?

Dal livello 4 della campagna lo smontaggio rimborsa il **50%**, arrotondato per eccesso materiale per materiale: un Nastro T1 costa 1 Ferro grezzo e al 50% rende comunque 1. Nella partita libera e nei livelli 1–3 il rimborso è del 100%. Annullare un cantiere non finito rende sempre tutto quello speso.

## Perché il selezionatore manda tutto di lato?

Va dritto solo l'oggetto uguale al **filtro** (l'icona al centro); tutti gli altri escono **a sinistra e a destra alternando** (se un lato non accetta, l'altro). Senza filtro manda proprio tutto ai lati. Il filtro si sceglie col cursore: un **clic** sul selezionatore apre la griglia delle icone, dove si può scegliere qualsiasi oggetto, oppure **Nessuno**. Il selezionatore invertito fa il contrario. Vedi [Logistica](Logistica).

## Perché il prezzo di vendita è cambiato?

Ogni oggetto ha un prezzo suo che si muove sempre fra il valore base B e 1,6×B, e ogni 10-20 minuti ha un picco fino a 3×B. In più ogni pezzo che vendi abbassa un po' il prezzo (lo 0,04% di B, mai sotto B), che in 2 minuti torna al suo andamento. Se in 2 minuti vendi 5.000 pezzi o più dello stesso oggetto, quell'oggetto crolla: per 20 minuti vale circa B e non ha picchi. Per guadagnare di più aspetta un picco, oppure vendi a poco a poco. La vendita automatica vende sempre al prezzo minimo, senza muovere il mercato. Vedi [Economia e Ricerca](Economia-e-Ricerca) e [Mercato come una borsa](Mercato-come-una-borsa).

## Come metto in pausa?

Premi `Spazio`: la partita si ferma e al centro compare «In pausa»; premilo di nuovo per riprendere. Quello che ordini in pausa (piazzare, smontare, vendere) parte alla ripresa. Anche `Esc` col cursore ferma la partita: si apre la Home (e la Continua si salva) finché non premi **Riprendi** o di nuovo `Esc`. Ricerca, Mercato e Campagna da soli lasciano scorrere il tempo.

## Vedi anche

- [Logistica](Logistica)
- [Produzione](Produzione)
- [Costruzione](Costruzione)

<!-- navigazione: generata da tools/dev/wiki_navigazione.py -->

---

[← Pagina precedente: Salvataggi](Salvataggi) · [Torna alla Home](Home)

<!-- /navigazione -->
