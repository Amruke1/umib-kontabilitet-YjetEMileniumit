import type { InventoryDocument } from './api/inventory'

const labels: Record<InventoryDocument['status'], string> = {
  draft: 'Draft', reserved: 'Rezervuar', ready: 'Konfirmuar', posted: 'Postuar', cancelled: 'Anuluar', reversed: 'Kthyer',
}

export function paymentStatus(document: Pick<InventoryDocument, 'status' | 'dueDate' | 'paid' | 'balance' | 'credited' | 'total'>, today: string) {
  if (document.status !== 'posted' || document.paid === undefined || document.balance === undefined) {
    return { label: labels[document.status], type: document.status === 'draft' ? 'draft' : 'pending' }
  }
  if (document.credited !== undefined && document.credited > 0 && document.credited === document.total) return { label: 'E kthyer plotësisht', type: 'paid' }
  if (document.balance <= 0) return { label: 'E paguar', type: 'paid' }
  const overdue = document.dueDate < today
  if (document.paid > 0) return { label: overdue ? 'Pjesërisht e paguar · e vonuar' : 'Pjesërisht e paguar', type: overdue ? 'overdue' : 'partial' }
  return { label: overdue ? 'E papaguar · e vonuar' : 'E papaguar', type: overdue ? 'overdue' : 'pending' }
}
