/** The combination as it is stored. keyCode follows the keyboard layout and, unlike key, does not change with Alt or Shift. */
export function hotkeyOf(e: { keyCode: number; ctrlKey: boolean; altKey: boolean; shiftKey: boolean; metaKey: boolean }): string | null {
  const c = e.keyCode, k = (c >= 65 && c <= 90) || (c >= 48 && c <= 57) ? String.fromCharCode(c) : c >= 112 && c <= 135 ? 'F' + (c - 111) : null;
  return k && [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win', k].filter(Boolean).join('+');
}
