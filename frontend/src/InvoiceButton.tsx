import { useState } from 'react'
import { getDocument, type InventoryDocument } from './api/inventory'

export function InvoiceButton({ sale }: { sale: InventoryDocument }) {
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState(false)

  async function download() {
    if (saving) return
    setSaving(true)
    setFailed(false)
    try {
      const [{ createInvoice }, current] = await Promise.all([import('./invoice'), getDocument(sale.id)])
      const pdf = await createInvoice(current)
      await pdf.save(`Fatura-${sale.id}.pdf`, { returnPromise: true })
    } catch {
      setFailed(true)
    } finally {
      setSaving(false)
    }
  }

  if (!sale.seller) return <p>Plotësoni profilin e biznesit për të shkarkuar faturën.</p>
  return <div className="inventory-actions">
    <button type="button" className="secondary" disabled={saving} onClick={download}
      aria-label={`Shkarko faturën PDF për porosinë ${sale.id}`}>
      {saving ? 'Duke përgatitur faturën…' : 'Shkarko faturën PDF'}
    </button>
    {failed && <p role="alert">Fatura nuk u krijua. Rifreskoni porositë dhe provoni përsëri.</p>}
  </div>
}
