import type { Result, Run, Side, View } from './store';

/** What the program looks like at one moment. A stop compares the present with the moment it began. */
export interface Now {
  view: View; flow: string | null; flows: number; steps: number; actions: string[]; elements: number; breaks: number; text: string;
  side: Side; drawer: 'log' | 'issues' | null; run: Run['state'] | null; current?: string; result: Result | null;
  provider: string; model: string; agents: boolean; help: boolean; printing: boolean;
  /** How many controls with this name are on the page. */
  see: (name: string) => number; triggers: number; secrets: number;
}
type Words = [title: string, text: string];
export interface Stop {
  /** data-tour of the real control. */
  at: string; de: Words; en: Words;
  /** The user has done it. first is the moment the tour began. Without it only the button leads on. */
  done?: (now: Now, then: Now, first: Now) => boolean;
  /** Also offers a button to go on. */
  next?: true;
  /** Waits until typing has paused. */
  settle?: true;
  when?: (now: Now) => boolean;
  /** Where to resume when the control has gone, for example because its menu was closed. */
  back?: string;
  lost?: [de: string, en: string];
}
export interface Tour { id: string; de: string; en: string; how: RegExp; pages: string[]; stops: Stop[] }

const MORE = { next: true } as const;
const page = (id: View, de: string, en: string): Stop[] => [
  { at: 'back', de: ['Zurück zur Übersicht', 'Klick auf den Pfeil. Dein Flow ist schon gespeichert.'], en: ['Back to the overview', 'Click the arrow. Your flow is already saved.'], done: n => n.view !== 'designer' },
  { at: 'nav-' + id, de: ['Öffne ' + de, 'Klick links auf den Eintrag.'], en: ['Open ' + en, 'Click the entry on the left.'], done: n => n.view === id, back: 'back' },
];
const flow: Stop[] = [
  { at: 'nav-flows', de: ['Öffne die Flows', 'Klick links auf den Eintrag.'], en: ['Open the flows', 'Click the entry on the left.'], done: n => n.view === 'flows' || n.view === 'designer' },
  { at: 'new-flow', de: ['Öffne einen Flow', 'Leg hier einen neuen an oder klick auf einen vorhandenen.'], en: ['Open a flow', 'Create a new one here, or click an existing one.'], done: n => n.view === 'designer', back: 'nav-flows' },
];

export const TOURS: Tour[] = [
  { id: 'first', de: 'Dein erster Flow', en: 'Your first flow', how: /erste[nrs]? (eigenen )?flow|loslegen|anfangen|einstieg|flow (anlegen|erstellen)|first flow|get(ting)? started|(create|make) a (new )?flow/i, pages: ['01-erste-schritte#dein-erster-flow', '01-first-steps#your-first-flow'], stops: [
    ...page('flows', 'die Flows', 'the flows'),
    { at: 'new-flow', de: ['Leg einen Flow an', 'Klick auf Neuer Flow.'], en: ['Create a flow', 'Click New flow.'], done: (n, t) => !!n.flow && n.flow !== t.flow, back: 'back' },
    { at: 'title', de: ['Gib ihm einen Namen', 'Schreib den Namen und drück die Eingabetaste.'], en: ['Give it a name', 'Type the name and press Enter.'], done: (n, t) => !!n.flow && n.flow !== t.flow, ...MORE },
    { at: 'search', de: ['Füg eine Aktion ein', 'Tippe „Meldung“ und drück die Eingabetaste. Doppelklick und Ziehen gehen auch.'], en: ['Add an action', 'Type "message" and press Enter. Double-clicking and dragging work too.'], done: n => n.actions.includes('dialog.message') },
    { at: 'param-text', de: ['Schreib einen Text', 'Er steht später in der Meldung, zum Beispiel „Hallo!“.'], en: ['Write a text', 'The message will show it, for example "Hello!".'], done: n => !!n.text.trim(), settle: true, lost: ['Klick in der Mitte auf „Meldung anzeigen“, dann ist das Feld wieder da.', 'Click "Display message" in the middle to bring the field back.'] },
    { at: 'play', de: ['Starte den Flow', 'Klick auf Starten oder drück F5. Die Meldung öffnet sich, bestätige sie mit OK.'], en: ['Run the flow', 'Click Run or press F5. The message opens, confirm it with OK.'], done: (n, t) => !!n.result?.ok && n.result !== t.result },
    { at: 'log', de: ['Dein Flow läuft', 'Hier im Protokoll steht, was er getan hat. Speichern musst du nicht, jede Änderung ist gesichert.'], en: ['Your flow works', 'The log here shows what it did. There is no need to save, every change is kept.'] },
  ] },
  { id: 'record', de: 'Aufzeichnen, was du tust', en: 'Record what you do', how: /^(?!.*\b(sap|fiori)\b)(?=.*(aufzeichn|aufnehm|aufnahme|nehme? .*\bauf\b|recorder|\brecord))/i, pages: ['04-ui-elemente#aufzeichnen', '04-ui-elements#recording'], stops: [
    ...flow,
    { at: 'record', de: ['Klick auf Aufzeichnen', 'Leg dir vorher das Programm bereit, das der Flow bedienen soll.'], en: ['Click Record', 'Have the program ready that the flow should use.'], done: (n, _, f) => !!n.see('record-app') || n.steps > f.steps, back: 'nav-flows' },
    { at: 'record-app', de: ['Mach es einmal vor', 'Wähl Windows-Programm oder Webseite. AblaufPilot tritt zur Seite, unten zählt eine Leiste mit. Klick dort auf Fertig.'], en: ['Show it once', 'Choose Windows app or Web page. AblaufPilot steps aside and a bar at the bottom counts along. Click Done there.'], done: (n, _, f) => n.steps > f.steps, back: 'record' },
    { at: 'row', de: ['Deine Schritte', 'Klick auf eine Zeile, um sie rechts zu ändern. Kennwörter werden nie aufgezeichnet.'], en: ['Your steps', 'Click a line to change it on the right. Passwords are never recorded.'], ...MORE, back: 'nav-flows' },
    { at: 'play', de: ['Jetzt kann er es allein', 'Starten spielt alles ab. Lass Maus und Tastatur dabei los. Strg+Umschalt+F12 stoppt von überall.'], en: ['Now it can do it alone', 'Run plays everything back. Keep your hands off mouse and keyboard. Ctrl+Shift+F12 stops it from anywhere.'] },
  ] },
  { id: 'element', de: 'Ein UI-Element wählen', en: 'Pick a UI element', how: /^(?!.*\b(sap|fiori)\b)(?=.*(element.*(wähl|zeig|anleg|hinzu|speicher)|(wähl|zeig).*element|(pick|add|choose|select).*element))/i, pages: ['04-ui-elemente#ein-element-von-hand-wählen', '04-ui-elements#picking-an-element-by-hand', '04-ui-elemente#elemente-verwalten', '04-ui-elements#managing-elements'], stops: [
    ...flow,
    { at: 'tab-elements', de: ['Öffne Elemente', 'Hier sammelt der Flow die Knöpfe und Felder, die er bedient.'], en: ['Open Elements', 'The flow keeps the buttons and fields it uses here.'], done: n => n.side === 'elements', back: 'nav-flows' },
    { at: 'element-add', de: ['Klick auf das Plus', 'Das Programm mit dem Knopf sollte schon offen sein.'], en: ['Click the plus', 'The program with the button should already be open.'], done: (n, _, f) => !!n.see('element-app') || n.elements > f.elements, back: 'tab-elements' },
    { at: 'element-app', de: ['Zeig auf den Knopf', 'Wähl, wo er ist. Ein blauer Rahmen folgt der Maus. Halt Strg und klick. Esc bricht ab.'], en: ['Point at the button', 'Choose where it is. A blue frame follows the mouse. Hold Ctrl and click. Esc cancels.'], done: (n, _, f) => n.elements > f.elements, back: 'element-add' },
    { at: 'element', de: ['Das Element ist da', 'Ein Klick darauf zeigt Namen und Beschreibung. Umbenennen passt alle Stellen im Flow an.'], en: ['The element is here', 'Click it to see name and description. Renaming updates every place in the flow.'], ...MORE, back: 'tab-elements' },
    { at: 'search', de: ['So benutzt du es', 'Füg zum Beispiel „UI-Element anklicken“ ein und wähl den Namen im Feld aus.'], en: ['How to use it', 'Add "Click UI element", for example, and choose the name in its field.'] },
  ] },
  { id: 'sap', de: 'Mit SAP arbeiten', en: 'Work with SAP', how: /^(?!.*(zeitplan|schedul|auslöser|trigger|fehler|error|kennw|passw|zugangs|credential|assist|agent)).*\b(sap|fiori)\b/i, pages: ['18-sap#sap-gui', '18-sap#sap-fiori'], stops: [
    ...flow,
    { at: 'record', de: ['Klick auf Aufzeichnen', 'Öffne vorher SAP und melde dich an. Nichts davon wird gespeichert.'], en: ['Click Record', 'Open SAP and sign in first. None of that is stored.'], done: (n, _, f) => !!n.see('record-app') || n.steps > f.steps, back: 'nav-flows' },
    { at: 'record-app', de: ['Wähl SAP GUI oder SAP Fiori', 'SAP GUI ist das Windows-Programm, Fiori läuft im Browser. Mach den Ablauf einmal vor und klick unten auf Fertig.'], en: ['Choose SAP GUI or SAP Fiori', 'SAP GUI is the Windows program, Fiori runs in the browser. Show the task once and click Done at the bottom.'], done: (n, _, f) => n.steps > f.steps, back: 'record' },
    { at: 'row', de: ['Deine Schritte', 'Klick auf eine Zeile, um Werte rechts zu ändern, zum Beispiel eine Belegnummer.'], en: ['Your steps', 'Click a line to change values on the right, such as a document number.'], ...MORE, back: 'nav-flows' },
    { at: 'search', de: ['Weitere SAP-Aktionen', 'Such nach „SAP“. So findest du Anmelden, Tabelle auslesen und Meldung lesen.'], en: ['More SAP actions', 'Search for "SAP" to find sign in, read table and read message.'] },
  ] },
  { id: 'errors', de: 'Einen Fehler suchen', en: 'Find an error', how: /fehler.*(find|such)|(find|such).*fehler|haltepunkt|debug|breakpoint|(find|trace).*(error|mistake|bug)|einzelschritt|step by step/i, pages: ['07-fehler#einen-flow-ausprobieren', '07-errors#trying-out-a-flow', '07-fehler#das-protokoll', '07-errors#the-log'], stops: [
    ...flow,
    { at: 'search', de: ['Der Flow ist noch leer', 'Füg erst eine Aktion ein, zum Beispiel „Warten“.'], en: ['The flow is still empty', 'Add an action first, for example "Wait".'], done: n => n.steps > 0, back: 'nav-flows' },
    { at: 'issues', de: ['Öffne die Hinweise', 'Was AblaufPilot schon vor dem Start auffällt, steht hier.'], en: ['Open the issues', 'This is what AblaufPilot notices before you run.'], done: n => n.drawer === 'issues', back: 'nav-flows' },
    { at: 'drawer', de: ['Hinweise lesen', 'Ein Klick auf einen Hinweis springt zur Aktion.'], en: ['Read the issues', 'Click one to jump to its action.'], ...MORE, back: 'issues' },
    { at: 'line', de: ['Setz einen Haltepunkt', 'Klick auf die Zeilennummer. Vor dieser Aktion hält der Flow an.'], en: ['Set a breakpoint', 'Click the line number. The flow pauses before this action.'], done: n => n.breaks > 0, back: 'nav-flows' },
    { at: 'play', de: ['Starte den Flow', 'Er läuft wirklich, aber nur bis zum Haltepunkt.'], en: ['Run the flow', 'It really runs, but only up to the breakpoint.'], done: n => n.run === 'paused', ...MORE, back: 'nav-flows' },
    { at: 'tab-vars', de: ['Sieh dir die Werte an', 'Unter Variablen steht, womit der Flow gerade arbeitet.'], en: ['Look at the values', 'Variables shows what the flow is working with.'], done: n => n.side === 'vars', back: 'nav-flows' },
    { at: 'step', de: ['Geh einen Schritt weiter', 'Einzelschritt oder F10 führt genau eine Aktion aus.'], en: ['Go one step further', 'Step or F10 runs exactly one action.'], done: (n, t) => !!t.run && (n.run === null || (n.run === 'paused' && n.current !== t.current)), ...MORE, back: 'nav-flows' },
    { at: 'log', de: ['Lies das Protokoll', 'Es zeigt Start, Ende, Warnungen und Fehler. Bei einem Fehler steht daneben Erklären.'], en: ['Read the log', 'It shows start, end, warnings and errors. After an error, Explain appears next to it.'], done: n => n.drawer === 'log', back: 'nav-flows' },
    { at: 'play', de: ['Weiterlaufen lassen', 'F5 setzt fort, Umschalt+F5 stoppt. Ein Klick auf die Zeilennummer nimmt den Haltepunkt weg.'], en: ['Let it continue', 'F5 resumes, Shift+F5 stops. Click the line number to remove the breakpoint.'] },
  ] },
  { id: 'schedule', de: 'Einen Zeitplan anlegen', en: 'Create a schedule', how: /zeitplan|zeitgesteuert|jeden (tag|morgen|abend)|täglich|auslöser (an|ein|er)|automatisch start|von allein|schedul|every (day|morning)|daily|(create|add|set up) a trigger/i, pages: ['08-ausloeser#auslöser-anlegen', '08-triggers#creating-a-trigger', '08-ausloeser#zeitplan', '08-triggers#schedule'], stops: [
    { at: 'nav-flows', de: ['Du brauchst einen Flow', 'Klick links auf Flows.'], en: ['You need a flow', 'Click Flows on the left.'], when: n => !n.flows, done: n => n.view === 'flows' || n.view === 'designer' },
    { at: 'new-flow', de: ['Leg einen Flow an', 'Der Zeitplan startet ihn später. Füllen kannst du ihn danach.'], en: ['Create a flow', 'The schedule will run it later. You can fill it afterwards.'], when: n => !n.flows, done: n => n.flows > 0 },
    ...page('triggers', 'die Auslöser', 'the triggers'),
    { at: 'trigger-new', de: ['Klick auf Neuer Auslöser', 'Ein kleines Formular öffnet sich.'], en: ['Click New trigger', 'A small form opens.'], done: n => !!n.see('trigger-flow'), back: 'back' },
    { at: 'trigger-flow', de: ['Welcher Flow?', 'Wähl den Flow, der starten soll.'], en: ['Which flow?', 'Choose the flow that should run.'], ...MORE, back: 'trigger-new' },
    { at: 'trigger-when', de: ['Wann?', 'Stell Zeitplan und Uhrzeit ein. Darunter siehst du die nächsten Läufe.'], en: ['When?', 'Set the schedule and the time. The next runs appear below.'], ...MORE, back: 'trigger-new' },
    { at: 'trigger-save', de: ['Klick auf Sichern', 'Ab dann gilt der Zeitplan.'], en: ['Click Save', 'The schedule is active from then on.'], done: (n, t) => n.triggers > t.triggers, back: 'trigger-new' },
    { at: 'trigger', de: ['Der Zeitplan steht', 'Er arbeitet, solange AblaufPilot läuft, auch im Infobereich. Der Schalter pausiert ihn.'], en: ['The schedule is set', 'It works while AblaufPilot is running, also from the tray. The switch pauses it.'], back: 'back' },
  ] },
  { id: 'secrets', de: 'Zugangsdaten sichern', en: 'Store credentials', how: /zugangsdaten|kennw(o|ö)rt|passw(o|ö)rt|credential|password/i, pages: ['12-datenschutz#zugangsdaten', '12-privacy#credentials'], stops: [
    ...page('settings', 'die Einstellungen', 'the settings'),
    { at: 'secret-add', de: ['Klick auf das Plus', 'Zugangsdaten liegen getrennt von deinen Flows.'], en: ['Click the plus', 'Credentials are kept apart from your flows.'], done: n => !!n.see('secret-form'), back: 'back' },
    { at: 'secret-form', de: ['Füll das Formular aus', 'Name, Benutzername, Kennwort, dann Sichern. Windows verschlüsselt das Kennwort für dein Konto.'], en: ['Fill in the form', 'Name, user name, password, then Save. Windows encrypts the password for your account.'], done: (n, t) => n.secrets > t.secrets, back: 'secret-add' },
    { at: 'secret', de: ['So benutzt du sie', 'Füg im Flow „Zugangsdaten lesen“ ein und wähl diesen Namen. Danach gibt es %UserName% und %Password%.'], en: ['How to use them', 'Add "Get credential" to a flow and choose this name. Then %UserName% and %Password% are available.'], back: 'back' },
  ] },
  { id: 'assistant', de: 'Den Assistenten einrichten', en: 'Set up the assistant', how: /(assistent|\bki\b|modell|ollama|gemma|openai|openrouter|nvidia|gemini|api-schlüssel).*(einricht|einschalt|aktivier|install|lade)|(einricht|einschalt|aktivier|install).*(assistent|\bki\b|modell|ollama)|(set up|turn on|enable|install).*(assistant|\bai\b|model|ollama|openai|openrouter|nvidia|gemini|api key)/i, pages: ['09-assistent#einrichten-auf-diesem-pc', '09-assistant#setting-it-up-on-this-pc', '09-assistent#mit-claude', '09-assistant#with-claude', '09-assistent#mit-anderen-anbietern', '09-assistant#with-other-providers', '09-assistent#eigene-adresse', '09-assistant#own-address'], stops: [
    ...page('settings', 'die Einstellungen', 'the settings'),
    { at: 'ai-provider', de: ['Wo soll die KI laufen?', 'Auf diesem PC bleibt alles bei dir, dafür brauchst du Ollama. Bei einem Anbieter geht dein Text dorthin, und das kann Geld kosten.'], en: ['Where should the AI run?', 'On this PC everything stays with you, this needs Ollama. At a provider your text goes there, and that may cost money.'], done: n => n.provider !== 'off', back: 'back' },
    { at: 'ai-model', de: ['Wähl ein Modell', 'Darunter steht, was zu deinem PC passt. Fehlt es noch, klick auf Laden. Wird nichts gefunden, installier zuerst Ollama von ollama.com.'], en: ['Choose a model', 'Below you see what fits your PC. If it is missing, click Download. If nothing is found, install Ollama from ollama.com first.'], when: n => n.provider === 'ollama', done: n => !!n.model, settle: true, ...MORE, back: 'back' },
    { at: 'ai-key', de: ['Hinterleg den Schlüssel', 'AblaufPilot speichert ihn verschlüsselt. Vor jedem Senden siehst du den Text.'], en: ['Add the key', 'AblaufPilot stores it encrypted. You see the text before anything is sent.'], when: n => !['off', 'ollama', 'own'].includes(n.provider), ...MORE, back: 'back' },
    { at: 'ai-model', de: ['Wähl ein Modell', 'Mit Schlüssel erscheinen die Namen zur Auswahl. Bei Claude kannst du das Feld leer lassen.'], en: ['Choose a model', 'With a key the names appear to choose from. For Claude you can leave the field empty.'], when: n => !['off', 'ollama'].includes(n.provider), done: n => !!n.model, settle: true, ...MORE, back: 'back' },
    { at: 'assistant', de: ['Öffne den Assistenten', 'Er ist auf jeder Seite da, auch mit Strg+I.'], en: ['Open the assistant', 'It is there on every page, also with Ctrl+I.'], done: n => !!n.see('ask'), back: 'back' },
    { at: 'ask', de: ['Frag oder beschreib', 'Stell eine Frage zum Programm oder schreib, was ein Flow tun soll.'], en: ['Ask or describe', 'Ask about the program, or write what a flow should do.'], back: 'assistant' },
  ] },
  { id: 'agent', de: 'Einen KI-Agenten verbinden', en: 'Connect an AI agent', how: /agent|claude code|codex|hermes|\bmcp\b/i, pages: ['10-agenten#einrichten', '10-agents#setting-it-up'], stops: [
    ...page('settings', 'die Einstellungen', 'the settings'),
    { at: 'agents-on', de: ['Erlaub den Zugriff', 'Agenten können dann Flows lesen, bauen und ändern. Was sie lesen, geht an ihren Anbieter.'], en: ['Allow access', 'Agents can then read, build and change flows. What they read goes to their provider.'], done: n => n.agents, back: 'back' },
    { at: 'agents-level', de: ['Was dürfen sie starten?', 'Mit Fragen entscheidest du vor jedem Start. Das ist die sichere Wahl.'], en: ['What may they run?', 'With Ask you decide before each run. That is the safe choice.'], ...MORE, back: 'back' },
    { at: 'agents-setup', de: ['Kopier die Einrichtung', 'Wähl deinen Agenten und kopier den Text. Darunter steht, wohin er gehört.'], en: ['Copy the setup', 'Choose your agent and copy the text. Below it says where it belongs.'], ...MORE, back: 'back' },
    { at: 'agents-on', de: ['Probier es aus', 'Starte den Agenten neu und bitte ihn um einen Flow. Ist er verbunden, steht es hier.'], en: ['Try it out', 'Restart the agent and ask it for a flow. Once it is connected, you see it here.'], back: 'back' },
  ] },
  { id: 'print', de: 'Das Handbuch drucken', en: 'Print the manual', how: /druck|ausdruck|\bprint/i, pages: ['01-erste-schritte#hilfe-finden', '01-first-steps#finding-help', '15-tastenkuerzel#in-der-hilfe', '15-keyboard#in-the-help'], stops: [
    { at: 'help', de: ['Öffne die Hilfe', 'Klick hier oder drück F1.'], en: ['Open the help', 'Click here or press F1.'], done: n => n.help },
    { at: 'print', de: ['Klick auf Drucken', 'Oder drück Strg+P.'], en: ['Click Print', 'Or press Ctrl+P.'], done: n => !!n.see('print-menu') || n.printing, back: 'help' },
    { at: 'print-menu', de: ['Wie viel?', 'Nimm ein Kapitel oder das ganze Handbuch. Im Druckdialog kannst du es auch als PDF speichern.'], en: ['How much?', 'Take one chapter or the whole manual. The print dialog can also save it as a PDF.'], done: n => n.printing, back: 'print' },
    { at: 'print', de: ['Das war es', 'F1 schließt die Hilfe wieder.'], en: ['That is all', 'F1 closes the help again.'], back: 'help' },
  ] },
];

const HOW = /^(und |and |bitte |please )*(wie|wo|zeig|führ|how|where|show|guide|walk|teach|hilf|help)/i;
export const tourAt = (chapter: string, slug: string) => TOURS.find(t => t.pages.includes(chapter + '#' + slug));
/** The tour that shows what was asked. Tours are never invented, only picked. */
export const tourFor = (question: string, places: { chapter: string; slug: string }[] = []) =>
  (HOW.test(question.trim()) ? TOURS.find(t => t.how.test(question)) : undefined) ?? (places[0] && tourAt(places[0].chapter, places[0].slug));
