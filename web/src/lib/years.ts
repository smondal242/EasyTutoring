/**
 * Year levels. A class teaches exactly one (Kindergarten = 0, then Year 1 to Year 12), chosen from this fixed list.
 * The server enforces the same range (Core/Rules/ClassCatalogRules.cs): keep the two in step.
 */
export const YEARS: number[] = Array.from({ length: 13 }, (_, i) => i)

export const yearLabel = (year: number) => (year === 0 ? 'Kindergarten' : `Year ${year}`)

/**
 * Reads the free text a family was registered with ("Year 5", "yr5", "5", "Kindergarten") as a year level,
 * or null when it cannot be read (the filter is then simply left for the parent to choose).
 */
export function parseYear(text: string | null | undefined): number | null {
  const t = (text ?? '').trim().toLowerCase()
  if (!t) return null
  if (t === 'k' || /\b(kindergarten|kindy|kinder)\b/.test(t)) return 0
  const m = /\b(?:year|yr)\.?\s*(\d{1,2})\b/.exec(t) ?? /^(\d{1,2})$/.exec(t)
  if (!m) return null
  const n = Number(m[1])
  return n >= 0 && n <= 12 ? n : null
}
