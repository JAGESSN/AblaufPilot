export type Kind = 'ask' | 'build';
const QUESTION = /^(und |and |also |but |aber )?(wie|was|wo|woher|wohin|wann|warum|wieso|weshalb|wer|wof(ü|ue)r|womit|wodurch|welche[rsnm]?|worin|gibt|geht|muss|brauche?|darf|ist|sind|hat|kann|kostet|bedeutet|how|what|where|when|why|who|which|is|are|does|do|did|can|could|must|should|has|have|am) /i;
const EXPLAIN = /^(bitte |please )?(erkl(ä|ae)r|zeig(e)? mir,? (wie|wo|was)|sag mir|f(ü|ue)hr mich|hilfe|ich (will|m(ö|oe)chte) wissen|explain|show me (how|where|what)|tell me|guide me|walk me|help)/i;
const PLEASE = /^(bitte |please )?((kannst|k(ö|oe)nntest|w(ü|ue)rdest) du|(can|could|would|will) you)\b/i;
/** A question about the program, or a flow to be built? The user can switch with one click, so a wrong guess costs little. */
export function kindOf(text: string): Kind {
  const s = text.trim();
  if (EXPLAIN.test(s)) return 'ask';
  // "Can you rename all files?" asks for work, "Can it rename files?" asks about the program.
  if (PLEASE.test(s)) return 'build';
  return s.endsWith('?') || QUESTION.test(s) ? 'ask' : 'build';
}
