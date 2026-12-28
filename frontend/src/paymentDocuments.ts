// The selected document is fetched separately. Keep it visible even if it
// predates the first page, but use the actual paged list for cursor requests.
export function visiblePaymentDocuments<T extends { id: number; kind: string }>(page: T[], selected: T | null, kind: string): T[] {
  if (!selected || selected.kind !== kind) return page
  if (!page.some(document => document.id === selected.id)) return [selected, ...page]
  return page.map(document => document.id === selected.id ? selected : document)
}
