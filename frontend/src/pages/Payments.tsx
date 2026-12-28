import { NumericInput } from '../NumericInput'
import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { apiRequest } from '../api/http'
import { visiblePaymentDocuments } from '../paymentDocuments'
import './inventory.css'

type Document = { id: number; kind: 'sale' | 'purchase'; partyName: string; reference: string; date: string; dueDate: string; total: number; paid: number; balance: number; credited: number; refunded: number }
type Payment = { id: number; documentId: number; date: string; amount: number; method: 'cash' | 'bank'; reference: string; reversed: boolean }
const money = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR' })
const today = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth()+1).padStart(2,'0')}-${String(d.getDate()).padStart(2,'0')}` }
const errorMessage = (reason: unknown) => reason instanceof Error ? reason.message : 'Kërkesa dështoi.'
const post = <T,>(path: string, data: unknown) => apiRequest<T>(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data) })

export default function Payments({ initialDocumentId }: { initialDocumentId?: number }) {
  const [kind, setKind] = useState<'sale' | 'purchase'>('sale')
  const [documents, setDocuments] = useState<Document[]>([])
  const [selected, setSelected] = useState<number | null>(initialDocumentId ?? null)
  const [selectedDocument, setSelectedDocument] = useState<Document | null>(null)
  const [history, setHistory] = useState<Payment[]>([])
  const [date, setDate] = useState(today)
  const [amount, setAmount] = useState('')
  const [method, setMethod] = useState<'bank' | 'cash'>('bank')
  const [reference, setReference] = useState('')
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [refresh, setRefresh] = useState(0)
  const [busy, setBusy] = useState(false)
  const [loading, setLoading] = useState(true)
  const [historyLoading, setHistoryLoading] = useState(initialDocumentId !== undefined)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [more, setMore] = useState(false)
  const [historyMore, setHistoryMore] = useState(false)
  const current = selectedDocument?.id === selected ? selectedDocument : documents.find(d => d.id === selected)
  const visibleDocuments = visiblePaymentDocuments(documents, selectedDocument, kind)

  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Document[]>(`/api/payments/documents?kind=${kind}`, { signal: controller.signal }).then(rows => {
      if (controller.signal.aborted) return
      setDocuments(rows); setMore(rows.length === 50)
    }).catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [kind, refresh])
  useEffect(() => {
    const controller = new AbortController()
    if (selected !== null) {
      Promise.all([
        apiRequest<Payment[]>(`/api/payments/document/${selected}`, { signal: controller.signal }),
        apiRequest<Document>(`/api/payments/documents/${selected}`, { signal: controller.signal }),
      ]).then(([rows, document]) => {
        if (!controller.signal.aborted) {
          setHistory(rows); setHistoryMore(rows.length === 50)
          setSelectedDocument(document)
          setDate(value => value < document.date ? document.date : value)
        }
      }).catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
        .finally(() => { if (!controller.signal.aborted) setHistoryLoading(false) })
    }
    return () => controller.abort()
  }, [selected, refresh])

  function reload() { setLoading(true); setHistoryLoading(selected !== null); setHistory([]); setRefresh(v => v + 1) }
  function choose(d: Document) {
    setSelected(d.id); setSelectedDocument(d); setHistory([]); setHistoryLoading(d.id !== selected); setHistoryMore(false)
    setDate(today() < d.date ? d.date : today()); setAmount(''); setReference(''); setRequestId(crypto.randomUUID()); setError(''); setMessage('')
    if (d.id === selected) { setHistoryLoading(true); setRefresh(v => v + 1) }
  }
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!current || busy || loading || historyLoading) return
    setBusy(true); setError(''); setMessage('')
    try {
      const payment = await post<Payment>('/api/payments', { requestId, documentId: current.id, date, amount: Number(amount), method, reference })
      setRequestId(crypto.randomUUID()); setAmount(''); setReference(''); setMessage(`Pagesa #${payment.id} u regjistrua.`); reload()
    } catch (reason) { setError(errorMessage(reason)) }
    finally { setBusy(false) }
  }
  async function reverse(payment: Payment) {
    if (busy || !window.confirm(`Të kundërregjistrohet pagesa #${payment.id} me datën ${date}?`)) return
    setBusy(true); setError(''); setMessage('')
    try { await post<Payment>(`/api/payments/${payment.id}/reverse`, { date }); setMessage('Pagesa u kundërregjistrua.'); reload() }
    catch (reason) { setError(errorMessage(reason)) }
    finally { setBusy(false) }
  }
  async function loadMore(historyPage: boolean) {
    const last = historyPage ? history.at(-1) : documents.at(-1)
    if (!last || busy) return
    setBusy(true)
    try {
      if (historyPage && selected !== null) {
        const rows = await apiRequest<Payment[]>(`/api/payments/document/${selected}?beforeId=${last.id}`)
        setHistory(old => [...old, ...rows]); setHistoryMore(rows.length === 50)
      } else if (!historyPage) {
        const rows = await apiRequest<Document[]>(`/api/payments/documents?kind=${kind}&beforeId=${last.id}`)
        setDocuments(old => [...old, ...rows]); setMore(rows.length === 50)
      }
    } catch (reason) { setError(errorMessage(reason)) }
    finally { setBusy(false) }
  }
  return <>
    <div className="page-heading"><div><h1>Pagesat</h1><p>Arkëtimet, pagesat e furnitorëve dhe detyrimet e mbetura.</p></div></div>
    <section className="panel inventory-document">
      <div className="inventory-actions">
        <button type="button" className={kind === 'sale' ? undefined : 'secondary'} disabled={busy} onClick={() => { if(kind !== 'sale') { setKind('sale'); setSelected(null); setSelectedDocument(null); setDocuments([]); setHistory([]); setHistoryLoading(false); setLoading(true); setError(''); setMessage('') } }}>Arkëtimet nga klientët</button>
        <button type="button" className={kind === 'purchase' ? undefined : 'secondary'} disabled={busy} onClick={() => { if(kind !== 'purchase') { setKind('purchase'); setSelected(null); setSelectedDocument(null); setDocuments([]); setHistory([]); setHistoryLoading(false); setLoading(true); setError(''); setMessage('') } }}>Pagesat e furnitorëve</button>
        <button type="button" className="secondary" disabled={busy || loading} onClick={reload}>Rifresko</button>
      </div>
    </section>
    {error && <p className="message error" role="alert">{error}</p>}
    {message && <p className="message success" role="status">{message}</p>}
    {loading && <p role="status">Duke ngarkuar dokumentet…</p>}
    {!loading && !visibleDocuments.length && <p className="empty">Nuk ka dokumente të postuara. Posto një blerje ose shitje për të vazhduar.</p>}
    {visibleDocuments.length > 0 && <div className="inventory-list">{visibleDocuments.map(d => <article className="panel inventory-document" key={d.id}>
      <header><div><h2>#{d.id} · {d.partyName}</h2><p>{d.reference} · {d.date} · Afati {d.dueDate}</p></div><span className="count">{d.balance === 0 ? 'Paguar' : d.paid > 0 ? 'Pjesërisht' : 'Pa paguar'}</span></header>
      <div className="inventory-fields" style={{ marginTop: 12 }}><span>Totali: <strong>{money.format(d.total)}</strong></span><span>Paguar: <strong>{money.format(d.paid)}</strong></span><span>Mbetja: <strong>{money.format(d.balance)}</strong></span></div>
      {d.credited > 0 && <p>Kreditnota: {money.format(d.credited)} · Rimbursuar: {money.format(d.refunded)}</p>}
      <div className="inventory-actions"><button type="button" className="secondary" disabled={busy || loading} onClick={() => choose(d)}>{selected === d.id ? 'Rifresko detajet' : 'Hap pagesat'}</button></div>
      {selected === d.id && <div style={{ marginTop: 16 }}>
        <form className="customer-form inventory-form" onSubmit={submit}>
          <h2>Pagesë e re · Dokumenti #{d.id}</h2>
          <fieldset disabled={busy || loading || historyLoading}>
            <div className="inventory-fields">
              <label>Data e pagesës / kundërregjistrimit<input type="date" required min={d.date} value={date} onChange={e => setDate(e.target.value)} /></label>
              <label>Shuma (€)<NumericInput type="number" required min="0.01" max={d.balance} step="0.01" value={amount} disabled={d.balance <= 0} onChange={e => setAmount(e.target.value)} /></label>
              <label>Metoda<select value={method} onChange={e => setMethod(e.target.value as 'bank' | 'cash')}><option value="bank">Bankë</option><option value="cash">Arkë</option></select></label>
              <label>Referenca<input required maxLength={100} value={reference} onChange={e => setReference(e.target.value)} /></label>
            </div>
            <div className="inventory-actions"><button disabled={d.balance <= 0}>Regjistro pagesën</button></div>
          </fieldset>
        </form>
        <h2>Historiku i pagesave</h2>
        {historyLoading && <p role="status">Duke ngarkuar pagesat…</p>}
        {!historyLoading && !history.length && <p className="empty">Nuk ka pagesa.</p>}
        {history.map(p => <div key={p.id} className="inventory-actions"><span>#{p.id} · {p.date} · {p.reference} · {p.method === 'bank' ? 'Bankë' : 'Arkë'} · <strong>{money.format(p.amount)}</strong> · {p.reversed ? 'Kundërregjistruar' : 'Aktive'}</span>{!p.reversed && <button type="button" className="secondary" disabled={busy || loading || !date || date < p.date} onClick={() => void reverse(p)}>Kundërregjistro</button>}</div>)}
        {historyMore && <button type="button" className="secondary inventory-more" disabled={busy} onClick={() => void loadMore(true)}>Pagesat më të vjetra</button>}
      </div>}
    </article>)}</div>}
    {more && <button type="button" className="secondary inventory-more" disabled={busy || loading} onClick={() => void loadMore(false)}>Dokumentet më të vjetra</button>}
  </>
}
