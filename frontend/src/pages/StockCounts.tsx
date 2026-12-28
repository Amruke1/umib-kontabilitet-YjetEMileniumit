import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { NumericInput } from '../NumericInput'
import type { Product } from '../api/catalog'
import { apiRequest } from '../api/http'
import type { Role } from '../types/User'
import './inventory.css'

type Count = {
  id: number
  productId: number
  sku: string
  name: string
  date: string
  status: 'draft' | 'posted' | 'cancelled'
  expectedStock: number
  countedStock: number
  difference: number
  reason: string
  createdBy: string
  createdAt: string
  finalizedBy: string | null
  finalizedAt: string | null
  requiresUnitCost?: boolean
  unitCost?: number
  valueDelta?: number
}
const quantity = new Intl.NumberFormat('sq-XK', { maximumFractionDigits: 4 })
const money = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR' })
const labels = { draft: 'Draft', posted: 'Postuar', cancelled: 'Anuluar' }
const today = () => new Date().toLocaleDateString('sv-SE')
const errorMessage = (reason: unknown) => reason instanceof Error ? reason.message : 'Kërkesa dështoi.'
const post = (path: string, body?: unknown) => apiRequest<Count>(path, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, ...(body === undefined ? {} : { body: JSON.stringify(body) }),
})

export default function StockCounts({ role, products, onRefresh }: { role: Role; products: Product[]; onRefresh: () => void }) {
  const finance = role === 'Administrator' || role === 'Accountant'
  const [selected, setSelected] = useState<Product | null>(null)
  const [date, setDate] = useState(today)
  const [counted, setCounted] = useState('')
  const [reason, setReason] = useState('')
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [rows, setRows] = useState<Count[]>([])
  const [cost, setCost] = useState<Record<number, string>>({})
  const [busy, setBusy] = useState(false)
  const [loading, setLoading] = useState(true)
  const [more, setMore] = useState(false)
  const [refresh, setRefresh] = useState(0)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const diff = selected && counted !== '' ? Number(counted) - selected.stock : null

  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Count[]>('/api/stock-counts', { signal: controller.signal }).then(data => {
      if (!controller.signal.aborted) { setRows(data); setMore(data.length === 50) }
    }).catch(e => { if (!controller.signal.aborted) setError(errorMessage(e)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [refresh])

  function clearForm() {
    setSelected(null); setCounted(''); setReason(''); setRequestId(crypto.randomUUID())
  }
  function reload() {
    setLoading(true); setRefresh(v => v + 1); onRefresh()
  }
  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy || loading || !selected || counted === '' || !reason.trim() || !date) return
    setBusy(true); setError(''); setMessage('')
    try {
      const saved = await post('/api/stock-counts', {
        requestId, productId: selected.id, date, expectedStock: selected.stock,
        countedStock: Number(counted), reason,
      })
      setMessage(`Numërimi #${saved.id} u ruajt. Stoku nuk ndryshon deri në postim.`)
      clearForm(); reload()
    } catch (e) { setError(errorMessage(e)) }
    finally { setBusy(false) }
  }
  async function finalize(row: Count, action: 'post' | 'cancel') {
    if (busy || loading || !finance) return
    const entered = cost[row.id] ?? ''
    if (action === 'post' && row.requiresUnitCost &&
        (!entered || !Number.isFinite(Number(entered)) || Number(entered) <= 0)) {
      setError('Shkruani koston pozitive për njësi.'); return
    }
    const question = action === 'cancel' ? `Të anulohet numërimi #${row.id}?`
      : `Të postohet numërimi #${row.id}? Ky veprim përditëson stokun dhe nuk mund të anulohet.`
    if (!window.confirm(question)) return
    setBusy(true); setError(''); setMessage('')
    try {
      await post(`/api/stock-counts/${row.id}/${action}`, action === 'post' ? { unitCost: row.requiresUnitCost ? Number(entered) : null } : undefined)
      setMessage(action === 'post' ? `Numërimi #${row.id} u postua.` : `Numërimi #${row.id} u anulua.`)
      setCost(old => { const next = { ...old }; delete next[row.id]; return next })
      reload()
    } catch (e) { setError(errorMessage(e)) }
    finally { setBusy(false) }
  }
  async function loadMore() {
    const last = rows.at(-1)
    if (!last || busy || loading) return
    setBusy(true); setError('')
    try {
      const data = await apiRequest<Count[]>(`/api/stock-counts?beforeId=${last.id}`)
      setRows(old => [...old, ...data]); setMore(data.length === 50)
    } catch (e) { setError(errorMessage(e)) }
    finally { setBusy(false) }
  }

  return <section className="panel inventory-document" style={{ marginBottom: 16 }}>
    <h2>Numërimi fizik i inventarit</h2>
    <p>Regjistroni sasinë e numëruar në magazinë. Vetëm administratori ose kontabilisti mund të postojë diferencën.</p>
    <form className="inventory-form" onSubmit={create}>
      <fieldset disabled={busy || loading}>
        <div className="inventory-fields" style={{ marginTop: 16 }}>
          <label>Produkti<select required value={selected?.id ?? ''} onChange={e => {
            setSelected(products.find(p => p.id === Number(e.target.value)) ?? null); setCounted('')
          }}>
            <option value="">Zgjidh produktin</option>
            {products.filter(p => p.active).map(p => <option key={p.id} value={p.id}>{p.sku} · {p.name}</option>)}
          </select></label>
          <label>Data<input type="date" required value={date} onChange={e => setDate(e.target.value)} /></label>
          <label>Sasia në sistem<input readOnly value={selected ? quantity.format(selected.stock) : '—'} /></label>
          <label>Sasia e numëruar<NumericInput type="number" required min="0" max="9999999999.9999" step="0.0001" value={counted} onChange={e => setCounted(e.target.value)} /></label>
        </div>
        {selected && <p>Rezervuar: {quantity.format(selected.reserved)}{diff !== null && <> · Diferenca: <strong>{diff > 0 ? '+' : ''}{quantity.format(diff)}</strong></>}</p>}
        <label>Arsyeja / shënimet<input required maxLength={300} value={reason} onChange={e => setReason(e.target.value)} placeholder="P.sh. kontroll periodik i magazinës" /></label>
        <div className="inventory-actions">
          <button disabled={!selected || counted === '' || !reason.trim()}>Ruaj numërimin</button>
          <button type="button" className="secondary" onClick={() => {
            if (!selected || window.confirm('Të pastrohet formulari? Kontrolloni listën përpara një numërimi të ri.')) {
              clearForm(); setError(''); reload()
            }
          }}>Rifresko / numërim i ri</button>
        </div>
      </fieldset>
    </form>
    {message && <p className="message success" role="status">{message}</p>}
    {error && <p className="message error" role="alert">{error}</p>}
    <h3 style={{ marginTop: 20 }}>Historiku i numërimeve</h3>
    {loading ? <p role="status">Duke ngarkuar…</p> : rows.length === 0 ? <p className="empty">Nuk ka numërime të regjistruara.</p> :
      <div className="table-scroll" tabIndex={0} role="region" aria-label="Historiku i numërimeve fizike">
        <table>
          <thead><tr><th>Numërimi</th><th>Produkti</th><th>Sistemi</th><th>Numëruar</th><th>Diferenca</th>{finance && <th>Vlera</th>}<th>Statusi</th>{finance && <th>Veprimet</th>}</tr></thead>
          <tbody>{rows.map(row => <tr key={row.id}>
            <td><strong>#{row.id}</strong><div>{row.date}</div><small>{row.createdBy}{row.finalizedBy && ` · ${row.finalizedBy}`}</small></td>
            <th scope="row">{row.sku} · {row.name}<div style={{ fontWeight: 400, overflowWrap: 'anywhere' }}>{row.reason}</div></th>
            <td>{quantity.format(row.expectedStock)}</td><td>{quantity.format(row.countedStock)}</td>
            <td>{row.difference > 0 ? '+' : ''}{quantity.format(row.difference)}</td>
            {finance && <td>{row.valueDelta === undefined ? '—' : money.format(row.valueDelta)}</td>}
            <td><span className="count document-status" data-status={row.status}>{labels[row.status]}</span></td>
            {finance && <td>{row.status === 'draft' && <>
              {row.requiresUnitCost && <label>Kosto/njësi (EUR)<NumericInput type="number" min="0.0001" max="9999999999.9999" step="0.0001" disabled={busy} value={cost[row.id] ?? ''} onChange={e => setCost(old => ({ ...old, [row.id]: e.target.value }))} /></label>}
              <div className="inventory-actions" style={{ marginTop: 6 }}>
                <button type="button" disabled={busy || (row.requiresUnitCost && !cost[row.id])} onClick={() => void finalize(row, 'post')}>Posto</button>
                <button type="button" className="secondary" disabled={busy} onClick={() => void finalize(row, 'cancel')}>Anulo</button>
              </div>
            </>}</td>}
          </tr>)}</tbody>
        </table>
      </div>}
    {!loading && more && <button type="button" className="secondary inventory-more" disabled={busy} onClick={() => void loadMore()}>Shiko më të vjetrat</button>}
  </section>
}
