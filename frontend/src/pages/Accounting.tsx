import { useEffect, useState } from 'react'
import { apiRequest } from '../api/http'
import './inventory.css'
import ManualAccounting from './ManualAccounting'
import FinancialReports from './FinancialReports'
import { PeriodManagement, Ledger } from './AccountingManagement'

type Account = { id: number; code: string; name: string; category: string; active: boolean; debit: number; credit: number; closingDebit: number; closingCredit: number }
type Trial = { asOf: string | null; accounts: Account[]; totalDebit: number; totalCredit: number; difference: number; totalClosingDebit: number; totalClosingCredit: number; balanced: boolean }
type Journal = { id: number; date: string; description: string; source: string; createdBy: string; debit: number; credit: number }
type JournalPage = { entries: Journal[]; nextBeforeId: number | null }
type Line = { id: number; code: string; name: string; debit: number; credit: number }
type Tab = 'accounts' | 'journals' | 'trial' | 'periods' | 'manual' | 'ledger' | 'reports'
const labels: Record<string, string> = { asset: 'Aktive', liability: 'Detyrime', equity: 'Kapital', revenue: 'Të ardhura', expense: 'Shpenzime' }
const money = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR' })
const errorMessage = (reason: unknown) => reason instanceof Error ? reason.message : 'Të dhënat nuk u ngarkuan.'
const tabs: { id: Tab; label: string }[] = [{ id: 'accounts', label: 'Plani kontabël' }, { id: 'journals', label: 'Ditari kontabël' }, { id: 'trial', label: 'Bilanci provues' }, { id: 'periods', label: 'Periudhat' }, { id: 'manual', label: 'Ditari manual' }, { id: 'ledger', label: 'Libri kryesor' }, { id: 'reports', label: 'Raportet financiare' }]

export default function Accounting({ initialTab = 'accounts' }: { initialTab?: Tab }) {
  const [tab, setTab] = useState<Tab>(initialTab)
  const [refresh, setRefresh] = useState(0)
  return <>
    <div className="page-heading"><div><h1>Kontabiliteti</h1><p>Plani kontabël, ditari i postuar dhe kontrolli i saldove.</p></div></div>
    <section className="panel inventory-document"><div className="inventory-actions">
      {tabs.map(t => <button key={t.id} type="button" aria-pressed={tab === t.id} className={tab === t.id ? undefined : 'secondary'} onClick={() => setTab(t.id)}>{t.label}</button>)}
      <button type="button" className="secondary" onClick={() => setRefresh(n => n + 1)}>Rifresko</button>
    </div></section>
    {(tab === 'accounts' || tab === 'trial') && <Balances key={`${tab}-${refresh}`} showTrial={tab === 'trial'} />}
    {tab === 'journals' && <Journals key={refresh} />}
    {tab === 'periods' && <PeriodManagement key={refresh} />}
    {tab === 'manual' && <ManualAccounting key={refresh} />}
    {tab === 'ledger' && <Ledger key={refresh} />}
    {tab === 'reports' && <FinancialReports key={refresh} />}
  </>
}

function Balances({ showTrial }: { showTrial: boolean }) {
  const [asOf, setAsOf] = useState('')
  const [search, setSearch] = useState('')
  const [result, setResult] = useState<Trial | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Trial>(`/api/accounting/trial-balance${asOf ? `?asOf=${encodeURIComponent(asOf)}` : ''}`, { signal: controller.signal })
      .then(data => { if (!controller.signal.aborted) setResult(data) })
      .catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [asOf])
  const query = search.trim().toLowerCase()
  const rows = result?.accounts.filter(a => `${a.code} ${a.name} ${labels[a.category] ?? a.category}`.toLowerCase().includes(query)) ?? []
  return <section className="panel inventory-document" style={{ marginTop: 16 }}>
    <h2>{showTrial ? 'Bilanci provues kumulativ' : 'Plani kontabël'}</h2>
    <p>{showTrial ? 'Lëvizjet dhe saldot debit/kredit deri në datën e zgjedhur. Pa datë përfshihen të gjitha postimet.' : 'Llogaritë dhe kategoritë që përdoren nga sistemi. Vetëm lexim.'}</p>
    <div className="inventory-fields">
      <label>Kërko llogari<input type="search" placeholder="Kodi ose emri" value={search} onChange={e => setSearch(e.target.value)} /></label>
      {showTrial && <label>Deri më (opsionale)<input type="date" value={asOf} onChange={e => { setLoading(true); setResult(null); setError(''); setAsOf(e.target.value) }} /></label>}
    </div>
    {error && <p className="message error" role="alert">{error}</p>}
    {loading && <p role="status">Duke ngarkuar llogaritë…</p>}
    {!loading && result && <>
      {showTrial && <>
        <div className="stats-grid" style={{ marginTop: 16 }}>
          {[['Lëvizje debit', result.totalDebit], ['Lëvizje kredit', result.totalCredit], ['Diferenca', result.difference]].map(([label, amount]) => <article key={label} className="stat-card"><p>{label}</p><strong>{money.format(Number(amount))}</strong></article>)}
        </div>
        <p role="status" className={`message ${result.balanced ? 'success' : 'error'}`}>{result.balanced ? 'Ditari është i balancuar në total.' : 'Kujdes: debiti dhe krediti nuk përputhen.'}</p>
      </>}
      <div className="table-scroll" tabIndex={0} role="region" aria-label={showTrial ? 'Bilanci provues' : 'Plani kontabël'}>
        <table><thead><tr><th>Kodi</th><th>Llogaria</th><th>Kategoria</th>{showTrial ? <><th>Debit</th><th>Kredit</th><th>Saldo debit</th><th>Saldo kredit</th></> : <th>Statusi</th>}</tr></thead>
          <tbody>{rows.map(a => <tr key={a.id}><th scope="row">{a.code}</th><td>{a.name}</td><td>{labels[a.category] ?? a.category}</td>{showTrial ? <><td>{money.format(a.debit)}</td><td>{money.format(a.credit)}</td><td>{money.format(a.closingDebit)}</td><td>{money.format(a.closingCredit)}</td></> : <td>{a.active ? 'Aktive' : 'Joaktive'}</td>}</tr>)}</tbody>
          {showTrial && <tfoot><tr><th colSpan={3}>Totali (të gjitha llogaritë)</th><td>{money.format(result.totalDebit)}</td><td>{money.format(result.totalCredit)}</td><td>{money.format(result.totalClosingDebit)}</td><td>{money.format(result.totalClosingCredit)}</td></tr></tfoot>}
        </table>
      </div>
      {rows.length === 0 && <p className="empty">Nuk u gjet asnjë llogari.</p>}
    </>}
  </section>
}

function Journals() {
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [filters, setFilters] = useState({ from: '', to: '' })
  const [entries, setEntries] = useState<Journal[]>([])
  const [cursor, setCursor] = useState<number | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [selected, setSelected] = useState<number | null>(null)
  const path = `/api/accounting/journals?${new URLSearchParams({ ...(filters.from ? { from: filters.from } : {}), ...(filters.to ? { to: filters.to } : {}) })}`
  useEffect(() => {
    const controller = new AbortController()
    apiRequest<JournalPage>(path, { signal: controller.signal }).then(data => {
      if (!controller.signal.aborted) { setEntries(data.entries); setCursor(data.nextBeforeId) }
    }).catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [path])
  async function more() {
    if (cursor === null || loading) return
    setLoading(true); setError('')
    try {
      const data = await apiRequest<JournalPage>(`${path}&beforeId=${cursor}`)
      setEntries(old => [...old, ...data.entries]); setCursor(data.nextBeforeId)
    } catch (reason) { setError(errorMessage(reason)) }
    finally { setLoading(false) }
  }
  return <>
    <section className="panel inventory-document" style={{ marginTop: 16 }}>
      <h2>Ditari i postuar</h2><p>Regjistrimet e pandryshueshme, të renditura sipas ID-së së postimit (më të rejat të parat).</p>
      <form onSubmit={e => { e.preventDefault(); if (from > to && to) { setError('Data fillestare duhet të jetë para datës përfundimtare.'); return } if (from === filters.from && to === filters.to) return; setError(''); setEntries([]); setCursor(null); setSelected(null); setLoading(true); setFilters({ from, to }) }}>
        <fieldset disabled={loading}><div className="inventory-fields"><label>Nga data<input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label><label>Deri më<input type="date" value={to} onChange={e => setTo(e.target.value)} /></label></div><div className="inventory-actions"><button>Filtro</button></div></fieldset>
      </form>
    </section>
    {error && <p className="message error" role="alert">{error}</p>}
    {loading && <p role="status">Duke ngarkuar ditarin…</p>}
    {!loading && !error && entries.length === 0 && <p className="empty">Nuk ka regjistrime të postuara në këtë interval.</p>}
    <div className="inventory-list">{entries.map(j => <article key={j.id} className="panel inventory-document">
      <header><div><h2>#{j.id} · {j.description}</h2><p>{j.date} · {j.source} · {j.createdBy}</p></div><span className="count">Postuar</span></header>
      <div className="inventory-fields"><span>Debit: <strong>{money.format(j.debit)}</strong></span><span>Kredit: <strong>{money.format(j.credit)}</strong></span></div>
      <div className="inventory-actions"><button type="button" className="secondary" aria-expanded={selected === j.id} onClick={() => setSelected(old => old === j.id ? null : j.id)}>{selected === j.id ? 'Mbyll detajet' : 'Shiko rreshtat'}</button></div>
      {selected === j.id && <JournalLines id={j.id} />}
    </article>)}</div>
    {cursor !== null && <button type="button" className="secondary inventory-more" disabled={loading} onClick={() => void more()}>Regjistrimet më të vjetra</button>}
  </>
}

function JournalLines({ id }: { id: number }) {
  const [lines, setLines] = useState<Line[] | null>(null)
  const [error, setError] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Line[]>(`/api/accounting/journals/${id}`, { signal: controller.signal })
      .then(data => { if (!controller.signal.aborted) setLines(data) })
      .catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
    return () => controller.abort()
  }, [id])
  if (error) return <p className="message error" role="alert">{error}</p>
  if (!lines) return <p role="status">Duke ngarkuar rreshtat…</p>
  return <div className="table-scroll" tabIndex={0} role="region" aria-label={`Rreshtat e ditarit ${id}`}><table><thead><tr><th>Kodi</th><th>Llogaria</th><th>Debit</th><th>Kredit</th></tr></thead><tbody>{lines.map(l => <tr key={l.id}><td>{l.code}</td><td>{l.name}</td><td>{money.format(l.debit)}</td><td>{money.format(l.credit)}</td></tr>)}</tbody></table></div>
}
