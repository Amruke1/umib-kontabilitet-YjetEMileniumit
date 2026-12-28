import { useState } from 'react'
import type { BusinessProfile } from './api/business'
import type { InventoryDocument } from './api/inventory'

export function InvoiceButton({ sale, business }: {
  sale: InventoryDocument
  business?: BusinessProfile | null
}) {
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState(false)

  async function download() {
    if (saving || !business) return
    setSaving(true)
    setFailed(false)
    try {
      const { createInvoice } = await import('./invoice')
      const pdf = await createInvoice(sale, business)
      await pdf.save(`Fatura-${sale.id}.pdf`, { returnPromise: true })
    } catch {
      setFailed(true)
    } finally {
      setSaving(false)
    }
  }

  if (business === undefined) return null
  if (!business) return <p>Plotësoni profilin e biznesit për të shkarkuar faturën.</p>
  return <div className="inventory-actions">
    <button type="button" className="secondary" disabled={saving} onClick={download}
      aria-label={`Shkarko faturën PDF për porosinë ${sale.id}`}>
      {saving ? 'Duke përgatitur faturën…' : 'Shkarko faturën PDF'}
    </button>
    {failed && <p role="alert">Fatura nuk u krijua. Rifreskoni porositë dhe provoni përsëri.</p>}
  </div>
}
