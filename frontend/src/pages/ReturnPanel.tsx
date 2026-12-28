import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import type { InventoryDocument, ReturnNote } from '../api/inventory'
import { getDocument, getReturns, postReturn } from '../api/inventory'
import { NumericInput } from '../NumericInput'

const euro = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR' })
const today = () => new Date().toLocaleDateString('sv-SE')

export default function ReturnPanel({ document, onUpdated }: { document: InventoryDocument; onUpdated: (document: InventoryDocument) => void }) {
  const [notes, setNotes] = useState<ReturnNote[] | null>(null)
  const [quantities, setQuantities] = useState<Record<number, string>>({})
  const [date, setDate] = useState(() => today() < document.date ? document.date : today())
  const [reference, setReference] = useState('')
  const [method, setMethod] = useState<'' | 'cash' | 'bank'>('')
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [busy, setBusy] = useState(false)
  const [retry, setRetry] = useState(0)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    getReturns(document.id, controller.signal).then(items => { if (!controller.signal.aborted) setNotes(items) })
      .catch(reason => { if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : 'Kreditnotat nuk u ngarkuan.') })
    return () => controller.abort()
  }, [document.id, retry])
  const available = (productId: number, quantity: number) =>
    Math.max(0, Math.round((quantity - (notes ?? []).flatMap(note => note.lines).filter(line => line.productId === productId)
      .reduce((sum, line) => sum + line.quantity, 0)) * 10000) / 10000)
  const remaining = document.lines.filter(line => available(line.productId, line.quantity) > 0)
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy || !notes) return
    const lines = remaining.map(line => ({ productId: line.productId, quantity: Number(quantities[line.productId] || 0) })).filter(line => line.quantity > 0)
    if (!lines.length) { setError('Zgjidhni së paku një sasi për kthim.'); return }
    if (!window.confirm('Të postohet kreditnota me ndryshimin e stokut, TVSH-së dhe detyrimit?')) return
    setBusy(true); setError(''); setMessage('')
    try {
      const note = await postReturn(document.id, { requestId, date, reference, refundMethod: method || null, lines })
      setNotes(current => [...(current ?? []).filter(item => item.id !== note.id), note])
      setQuantities({}); setReference(''); setMethod(''); setRequestId(crypto.randomUUID())
      setMessage(`Kreditnota #${note.id} u postua. Rimbursimi: ${euro.format(note.refund)}.`)
      try { onUpdated(await getDocument(document.id)) }
      catch { setError('Kreditnota u ruajt. Rifreskoni listën për saldon e re.') }
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Kthimi dështoi.') }
    finally { setBusy(false) }
  }
  return <div className="inventory-return" style={{ marginTop: 16 }}>
    <h3>Kthimet dhe kreditnotat</h3>
    {error && <p className="message error" role="alert">{error} <button type="button" className="text-button" disabled={busy} onClick={() => { setError(''); setRetry(value => value + 1) }}>Rifresko</button></p>}
    {message && <p className="message success" role="status">{message}</p>}
    {notes === null ? <p role="status">Duke ngarkuar kreditnotat…</p> : <>
      {!notes.length && <p className="empty">Nuk ka kreditnota.</p>}
      {notes.map(note => <div key={note.id} className="panel inventory-document">
        <strong>Kreditnota #{note.id} · {note.reference}</strong><p>{note.date} · Neto {euro.format(note.net)} · TVSH {euro.format(note.vat)} · Totali {euro.format(note.total)}</p>
        {note.refund > 0 && <p>Rimbursim: {euro.format(note.refund)} · {note.refundMethod === 'cash' ? 'Arkë' : 'Bankë'}</p>}
        <ul>{note.lines.map(line => <li key={line.productId}>{document.lines.find(item => item.productId === line.productId)?.name} × {line.quantity} · TVSH {line.vatRate}%</li>)}</ul>
        <button type="button" className="secondary" onClick={async () => {
          try {
            const { createCreditNote } = await import('../invoice')
            createCreditNote(document, note).save(`kreditnote-${note.id}.pdf`)
          } catch { setError('PDF-ja e kreditnotës nuk u krijua.') }
        }}>Shkarko kreditnotën PDF</button>
      </div>)}
      {remaining.length > 0 && <form className="customer-form inventory-form" onSubmit={submit}>
        <h3>Kreditnotë e re</h3>
        <fieldset disabled={busy}>
          <div className="inventory-fields">
            <label>Data<input type="date" required min={notes.at(-1)?.date ?? document.date} value={date} onChange={e => setDate(e.target.value)} /></label>
            <label>Referenca / arsyeja<input required maxLength={100} value={reference} onChange={e => setReference(e.target.value)} /></label>
            <label>Rimbursimi (nëse ka tepricë)<select value={method} onChange={e => setMethod(e.target.value as typeof method)}><option value="">Zgjidh mënyrën</option><option value="cash">Arkë</option><option value="bank">Bankë</option></select></label>
          </div>
          <p>Shuma e kreditnotës zvogëlon borxhin. Teprica e pagesës regjistrohet si rimbursim përmes metodës së zgjedhur.</p>
          <button type="button" className="secondary" onClick={() => setQuantities(Object.fromEntries(remaining.map(line => [line.productId, String(available(line.productId, line.quantity))])))}>Kthe të gjithë sasinë e mbetur</button>
          {remaining.map(line => <label key={line.productId}>{line.name} · Deri në {available(line.productId, line.quantity)}
            <NumericInput type="number" min="0" max={available(line.productId, line.quantity)} step="0.0001" value={quantities[line.productId] ?? ''} onChange={e => setQuantities(current => ({ ...current, [line.productId]: e.target.value }))} />
          </label>)}
          <button>Posto kreditnotën</button>
        </fieldset>
      </form>}
    </>}
  </div>
}
