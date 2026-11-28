/**
 * Creates the Google Form of the test release survey (questions in docs/questionario-anteprima.md).
 * Paste into a new project at https://script.google.com, run creaModulo, allow the permissions:
 * the log (Execution log) prints the link to put in QuestionnaireUrl (godot/scripts/ui/panels/HomePanel.cs)
 * and the editor link. Run it once: every run makes a new form.
 */
function creaModulo() {
  var form = FormApp.create('tIndustry, versione di prova');
  form.setDescription(
    'Grazie per aver provato tIndustry! Bastano 5 minuti. ' +
    'Le domande con l\'asterisco sono obbligatorie, le altre puoi saltarle.');
  form.setCollectEmail(false);
  form.setLimitOneResponsePerUser(false);
  form.setAllowResponseEdits(false);
  form.setProgressBar(true);
  form.setConfirmationMessage('Grazie! Le tue risposte ci aiutano a migliorare il gioco.');

  function scelta(titolo, opzioni, obbligatoria, aiuto) {
    var item = form.addMultipleChoiceItem().setTitle(titolo).setChoiceValues(opzioni).setRequired(obbligatoria);
    if (aiuto) item.setHelpText(aiuto);
  }
  function testo(titolo, aiuto) {
    var item = form.addParagraphTextItem().setTitle(titolo);
    if (aiuto) item.setHelpText(aiuto);
  }
  function scala(titolo, basso, alto) {
    form.addScaleItem().setTitle(titolo).setBounds(1, 5).setLabels(basso, alto).setRequired(true);
  }

  form.addSectionHeaderItem().setTitle('1 · Chi sei come giocatore');
  scelta('Quanto giochi ai gestionali o ai giochi di fabbriche (Mindustry, Factorio, Satisfactory, Shapez…)?',
    ['Mai o quasi mai', 'Ogni tanto', 'Spesso', 'Sono il mio genere preferito'], true);
  scelta('Su che sistema hai giocato?', ['Windows', 'Linux', 'Altro'], true);
  scelta('Quanto hai giocato in tutto?', ['Meno di 15 minuti', '15–60 minuti', '1–3 ore', 'Più di 3 ore'], true);

  form.addPageBreakItem().setTitle('2 · Primi passi');
  scelta('Avvio e installazione: è andato tutto liscio?',
    ['Sì, l\'ho estratto e avviato subito', 'Ci ho messo un po\', ma ci sono riuscito',
     'No, ho avuto problemi (raccontali più avanti)'], true);
  scala('Quanto è stato chiaro il tutorial (o il primo livello della campagna)?',
    'Non ci ho capito niente', 'Chiarissimo');
  testo('C\'è stato un momento in cui non sapevi cosa fare?');

  form.addPageBreakItem().setTitle('3 · Il gioco');
  scala('Quanto ti sei divertito?', 'Per niente', 'Tantissimo');
  form.addGridItem()
    .setTitle('Come ti sono sembrati questi aspetti?')
    .setRows(['Costruire col drone', 'Nastri e logistica', 'Energia e rete di corrente',
              'Mercato e vendite (borsa, jackpot)', 'Ricerca e potenziamenti', 'Campagna e obiettivi',
              'Grafica', 'Velocità del gioco'])
    .setColumns(['Ottimo', 'Buono', 'Così così', 'Da rifare', 'Non l\'ho provato']);
  testo('Cosa ti è piaciuto di più?');
  testo('Cosa ti ha dato più fastidio o ti è sembrato più confuso?');
  scelta('Il mercato che si muove come una borsa: ti è sembrato interessante o una distrazione?',
    ['Interessante, è la parte che lo rende diverso', 'Carino, ma non ci ho fatto molto caso',
     'Una distrazione dalla fabbrica', 'Non ci sono arrivato'], false);

  form.addPageBreakItem().setTitle('4 · Problemi e idee');
  scelta('Hai trovato bug, blocchi o crash?',
    ['No', 'Sì, piccoli', 'Sì, gravi (il gioco si è chiuso o non potevo andare avanti)'], true);
  testo('Se sì: cosa stavi facendo e cosa è successo?',
    'Se il gioco si è chiuso, il log è in %APPDATA%\\Godot\\app_userdata\\tIndustry\\logs su Windows ' +
    'o in ~/.local/share/godot/app_userdata/tIndustry/logs su Linux: puoi incollarne le ultime righe.');
  testo('Problemi con avvio, prestazioni o schermo (lentezza, scatti, testi tagliati)?');
  scelta('Rigiocheresti a una versione successiva?', ['Sì, sicuramente', 'Forse', 'No'], true);
  testo('Un\'idea, un blocco o una funzione che aggiungeresti?');
  testo('Altro da dire?');

  Logger.log('Link per gli amici (QuestionnaireUrl): ' + form.getPublishedUrl());
  Logger.log('Modifica il modulo: ' + form.getEditUrl());
}
