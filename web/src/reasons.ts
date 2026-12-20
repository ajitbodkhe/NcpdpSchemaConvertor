import type { Reason } from './api/types'

/** One reason as a line of text, with its position, path and file when set. */
export function describeReason(reason: Reason): string {
  const where = [
    reason.line != null ? `line ${reason.line}${reason.column != null ? `, column ${reason.column}` : ''}` : null,
    reason.path,
    reason.file ? `${reason.file}${reason.rule ? ` ${reason.rule}` : ''}` : null,
  ].filter(Boolean)
  return where.length > 0 ? `${reason.message} (${where.join('; ')})` : reason.message
}
