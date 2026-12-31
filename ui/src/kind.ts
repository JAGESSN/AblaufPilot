export type Kind = 'ask' | 'build';
const QUESTION = /^(und |and |also |but |aber )?(wie|was|wo|woher|wohin|wann|warum|wieso|weshalb|wer|wof(ü|ue)r|womit|wodurch|welche[rsnm]?|worin|gibt|geht|muss|brauche?|darf|ist|sind|hat|kann|kostet|bedeutet|how|what|where|when|why|who|which|is|are|does|do(?= (?:i|you|we|they|the|my|all|flows)\b)|did|can|could|must|should|has|have(?= (?:i|you|we)\b)|am) /i;
const EXPLAIN = /^(bitte |please )?(erkl(ä|ae)r|zeig(e)? mir,? (wie(?! ?viel)|wo|was)|sag mir(?! bescheid)|f(ü|ue)hr mich|hilfe|ich (will|m(ö|oe)chte) wissen|explain|show me (how(?! (?:many|much))|where|what)|tell me(?! when)|guide me|walk me|help)/i;
const PLEASE = /^(bitte |please )?((kannst|k(ö|oe)nntest|w(ü|ue)rdest) du|(can|could|would|will) you)\b/i;
const THANKS = /^((ok(ay)?|ja|yes|alles klar|(vielen|herzlichen|besten) dank|danke?( (dir|sehr|schön|schoen|vielmals))?|thanks( a lot)?|thank you( (so|very) much)?|super|perfekt|perfect|prima|toll|klasse|great|nice|cool|sehr gut|gut( so)?|good|(das |es |so |jetzt )*(passt|klappt|funktioniert|stimmt)( das| es| so| jetzt)*|(das |so )*ist (gut|super|perfekt|prima)( so)?|(that|it|this)( is|'s|’s)? (good|great|perfect|fine|works)( now)?)[\s,.!:;)-]*(und |and )?)+$/i;
/** "Thanks, that is fine" asks for nothing. "Yes" alone may answer something, so there it needs more. */
export const isThanks = (text: string) => THANKS.test(text.trim()) && !/^(ja|yes|ok(ay)?)\W*$/i.test(text.trim());
/** A question about the program, or a flow to be built? The user can switch with one click, so a wrong guess costs little. */
export function kindOf(text: string): Kind {
  const s = text.trim();
  if (EXPLAIN.test(s) || isThanks(s)) return 'ask';
  // "Can you rename all files?" asks for work, "Can it rename files?" asks about the program.
  if (PLEASE.test(s)) return /\b(erkl(ä|ae)r\w*|sagen|explain|tell me|show me how)\b/i.test(s) ? 'ask' : 'build';
  // "When the file is missing, show a message" is a condition.
  if (!s.includes('?') && /^(ist|sind|hat|gibt|is|are|has|when)\b[^,]*, *\S/i.test(s)) return 'build';
  // "How much space is left? If less than 10 GB, warn me" asks for work after the question.
  if (/^(wie ?viel|how (much|many))[^?]*\?\s+(wenn|falls|dann|if|then|when)\b[^?]*$/i.test(s)) return 'build';
  return s.endsWith('?') || QUESTION.test(s) ? 'ask' : 'build';
}
