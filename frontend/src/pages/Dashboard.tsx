import { useEffect, useRef, useState } from 'react'
import { apiRequest } from '../api/http'
import { getDocuments } from '../api/inventory'
import type { InventoryDocument } from '../api/inventory'
import Icon from '../Icon'
import { AnimatedCounter } from '../components/Motion'
import type { Page } from '../navigation'
import type { Role } from '../types/User'
import type { Customer } from '../types/Customer'

type Reports = {
  income: { revenue: number; cost: number; expenses: number; profit: number }
  cashFlow: { closingCash: number }
  receivables: { total: number; overdue: number }
}
type PaidDocument = { id: number; total: number; paid: number; balance: number }
const euro = (amount: number) => new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 }).format(amount)
const dateLabel = (date: string) => {
  const [year, month, day] = date.slice(0, 10).split('-')
  const months = ['jan', 'shk', 'mar', 'pri', 'maj', 'qer', 'kor', 'gsh', 'sht', 'tet', 'nën', 'dhj']
  return `${day} ${months[Number(month) - 1] ?? month} ${year}`
}
const today = () => new Date().toLocaleDateString('sv-SE')
const labels: Record<string, string> = { draft: 'Draft', reserved: 'Rezervuar', ready: 'Konfirmuar', posted: 'Postuar', cancelled: 'Anuluar', reversed: 'Kthyer' }

export default function Dashboard({ role, customers, customersLoading, customersAvailable, onNavigate }: {
  role: Role; customers: Customer[]; customersLoading: boolean; customersAvailable: boolean
  onNavigate: (page: Page, documentId?: number) => void
}) {
  const finance = role === 'Administrator' || role === 'Accountant'
  const [report, setReport] = useState<Reports | null>(null)
  const [products, setProducts] = useState<number | null>(null)
  const [documents, setDocuments] = useState<InventoryDocument[] | null>(null)
  const [payments, setPayments] = useState<PaidDocument[]>([])
  const [loading, setLoading] = useState(true)
  const [errors, setErrors] = useState<string[]>([])
  const [attempt, setAttempt] = useState(0)
  const [selected, setSelected] = useState<InventoryDocument | null>(null)
  const dialog = useRef<HTMLDialogElement>(null)
  const invoices = useRef<HTMLDivElement>(null)
  const from = `${today().slice(0, 4)}-01-01`, to = today()
  useEffect(() => {
    const controller = new AbortController()
    const { signal } = controller
    const tasks: [string, Promise<unknown>][] = [
      ['Artikujt', apiRequest<unknown[]>('/api/products', { signal }).then(rows => { if (!signal.aborted) setProducts(rows.length) })],
      ['Dokumentet', getDocuments('sale', undefined, signal).then(rows => { if (!signal.aborted) setDocuments(rows) })],
    ]
    if (finance) {
      tasks.push(['Raporti financiar', apiRequest<Reports>(`/api/accounting/reports?${new URLSearchParams({ from, to })}`, { signal }).then(result => { if (!signal.aborted) setReport(result) })])
      tasks.push(['Pagesat', apiRequest<PaidDocument[]>('/api/payments/documents?kind=sale', { signal }).then(rows => { if (!signal.aborted) setPayments(rows) })])
    }
    Promise.allSettled(tasks.map(([, task]) => task)).then(results => {
      if (signal.aborted) return
      setErrors(results.flatMap((result, index) => result.status === 'rejected' ? [`${tasks[index][0]}: ${result.reason instanceof Error ? result.reason.message : 'Nuk u ngarkua.'}`] : []))
      setLoading(false)
    })
    return () => controller.abort()
  }, [finance, attempt, from, to])
  useEffect(() => {
    if (!selected || !dialog.current) return
    const previouslyFocused = document.activeElement as HTMLElement | null
    const modal = dialog.current
    modal.showModal()
    return () => { modal.close(); previouslyFocused?.focus() }
  }, [selected])
  const metric = (title: string, value: number | null, icon: string, color: string, detail: string, destination: Page, currency = true, featured = false) =>
    <button className={`bento-card ${color} ${featured ? 'featured' : ''}`} onClick={() => onNavigate(destination)} key={title}>
      <span className="bento-top"><span className="bento-icon"><Icon name={icon} /></span><Icon name="arrow" /></span>
      <span className="bento-title">{title}</span>
      <strong>{loading && value === null ? <span className="skeleton skeleton-number" /> : value === null ? '—' : <AnimatedCounter value={value} currency={currency} />}</strong>
      <span className="bento-detail">{detail}</span>
      {featured && <span className="balance-decoration" aria-hidden="true"><span /><span /><span /><span /></span>}
    </button>
  const paymentStatus = (document: InventoryDocument) => {
    const paid = payments.find(item => item.id === document.id)
    if (paid && document.status === 'posted') return paid.balance <= 0 ? { label: 'E paguar', type: 'paid' } : document.dueDate < to ? { label: 'E vonuar', type: 'overdue' } : { label: 'Në pritje', type: 'pending' }
    return { label: labels[document.status] ?? document.status, type: document.status === 'draft' ? 'draft' : 'pending' }
  }
  return <div className="dashboard-page">
    <div className="dashboard-heading"><div><p className="eyebrow">BIZNESI JUAJ, NË NJË VËSHTRIM</p><h1>{finance ? 'Përmbledhja financiare' : 'Përmbledhja e biznesit'}</h1><p>Një pasqyrë e aktivitetit të biznesit tuaj.</p></div><span className="dashboard-date"><Icon name="calendar" />{dateLabel(to)}</span></div>
    {errors.length > 0 && <div className="message error" role="alert">{errors.map(error => <p key={error}>{error}</p>)}<button className="text-button" onClick={() => { setLoading(true); setReport(null); setProducts(null); setAttempt(value => value + 1) }}>Provo përsëri</button></div>}
    <div className="bento-grid">
      {finance && <>
        {metric('Gjendja e parasë', report?.cashFlow.closingCash ?? null, 'payments', 'lavender', 'Saldo e arkës dhe bankës, deri sot', 'reports', true, true)}
        {metric('Të hyrat', report?.income.revenue ?? null, 'trending', 'mint', 'Nga fillimi i vitit · postime kontabël', 'reports')}
        {metric('Kosto dhe shpenzime', report ? report.income.cost + report.income.expenses : null, 'purchases', 'pink', 'Nga fillimi i vitit', 'reports')}
        {metric('Për t’u arkëtuar', report?.receivables.total ?? null, 'orders', 'yellow', 'Saldo e dokumenteve të hapura', 'payments')}
      </>}
      {role !== 'Warehouse' && metric('Klientët', customersAvailable ? customers.length : null, 'customers', 'blue', customersLoading ? 'Duke ngarkuar regjistrin…' : 'Në regjistrin e biznesit', 'customers', false)}
      {metric('Artikujt', products, 'products', 'neutral', 'Katalogu i produkteve', 'products', false)}
      {!finance && metric('Dokumente të fundit', documents?.length ?? null, 'orders', 'lavender', 'Deri në 50 porosi të fundit', 'orders', false, true)}
      {!finance && <button className="bento-card yellow workflow-card" onClick={() => onNavigate('stock')}><span className="bento-icon"><Icon name="stock" /></span><span className="bento-title">Gjithçka në vendin e vet.</span><strong>Magazina</strong><span className="bento-detail">Kontrolloni gjendjen dhe lëvizjet e stokut.</span><Icon name="arrow" /></button>}
    </div>
    <div className="section-heading"><div><h2>Faturat dhe porositë e fundit</h2><p>Dokumentet dhe aktivitetet tuaja më të fundit.</p></div><div className="invoice-controls"><button aria-label="Dokumentet e mëparshme" className="circle-button" onClick={() => invoices.current?.scrollBy({ left: -320, behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' })}><Icon name="back" /></button><button aria-label="Dokumentet e radhës" className="circle-button" onClick={() => invoices.current?.scrollBy({ left: 320, behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' })}><Icon name="arrow" /></button><button className="text-button" onClick={() => onNavigate('orders')}>Shiko të gjitha</button></div></div>
    <div className="invoice-strip" ref={invoices} aria-label="Dokumentet e fundit" tabIndex={0}>
      {loading && documents === null ? [1, 2, 3].map(item => <div className="invoice-card skeleton-card" key={item}><span className="skeleton skeleton-avatar" /><span className="skeleton" /><span className="skeleton" /></div>) : documents === null ? <div className="dashboard-empty"><h3>Dokumentet nuk u ngarkuan.</h3><p>Provoni përsëri për të parë regjistrimet.</p></div> : documents.length === 0 ? <div className="dashboard-empty"><Icon name="orders" /><h3>Nuk ka ende dokumente.</h3><p>Dokumentet e regjistruara do të shfaqen këtu.</p><button onClick={() => onNavigate('orders')}>Hap porositë</button></div> : documents.slice(0, 8).map(document => {
        const status = paymentStatus(document)
        return <article className="invoice-card" key={document.id}><span className="invoice-avatar" aria-hidden="true">{document.partyName?.split(/\s+/).map(part => part[0]).slice(0, 2).join('') || <Icon name="orders" />}</span><h3>{document.partyName ?? 'Dokument i magazinës'}</h3><p className="invoice-reference">{document.reference || `Dokumenti #${document.id}`}</p><div className={`invoice-total ${status.type}`}><span className="status-badge">{status.label}</span><strong>{document.total === undefined ? 'Sipas rolit tuaj' : euro(document.total)}</strong></div><dl className="invoice-dates"><div><dt>Data</dt><dd>{dateLabel(document.date)}</dd></div><div><dt>Afati</dt><dd>{dateLabel(document.dueDate)}</dd></div></dl><div className="invoice-actions"><button className="circle-button dark" aria-label={`Shiko dokumentin ${document.reference || document.id}`} title="Shiko dokumentin" onClick={() => setSelected(document)}><Icon name="eye" /></button>{finance && document.status === 'posted' && <button className="circle-button dark" aria-label={`Pagesat e dokumentit ${document.id}`} title="Regjistro pagesë" onClick={() => onNavigate('payments', document.id)}><Icon name="payments" /></button>}</div></article>
      })}
    </div>
    <dialog className="document-modal" ref={dialog} onCancel={() => setSelected(null)} onClose={() => setSelected(null)} onClick={event => { if (event.target === event.currentTarget) setSelected(null) }}>
      {selected && <div className="modal-content"><div className="section-heading"><div><p className="eyebrow">DOKUMENTI #{selected.id}</p><h2>{selected.reference}</h2><p>{selected.partyName}</p></div><button className="circle-button" aria-label="Mbyll dokumentin" onClick={() => setSelected(null)}><Icon name="close" /></button></div><span className={`status-badge ${paymentStatus(selected).type}`}>{paymentStatus(selected).label}</span><dl className="invoice-dates"><div><dt>Data</dt><dd>{dateLabel(selected.date)}</dd></div><div><dt>Afati</dt><dd>{dateLabel(selected.dueDate)}</dd></div></dl><div className="table-scroll"><table><thead><tr><th>Artikulli</th><th>Sasia</th>{selected.total !== undefined && <th>Shuma</th>}</tr></thead><tbody>{selected.lines.map(line => <tr key={line.productId}><td>{line.name}</td><td>{line.quantity}</td>{selected.total !== undefined && <td>{line.amount === undefined ? '—' : euro(line.amount)}</td>}</tr>)}</tbody></table></div>{selected.total !== undefined && <p className="document-total">Gjithsej <strong>{euro(selected.total)}</strong></p>}</div>}
    </dialog>
  </div>
}
