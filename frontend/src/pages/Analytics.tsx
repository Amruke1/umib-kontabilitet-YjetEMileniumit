import { useEffect, useState } from 'react'
import { apiRequest } from '../api/http'
import { analyticsCsvCell, barGeometry, calendarMonths, chartRange } from '../analyticsMath'
import './inventory.css'
import './analytics.css'

type Sort = 'revenue' | 'quantity' | 'profit'
type Filters = { from: string; to: string; sort: Sort }
type Month = {
  month: string; revenue: number; cost: number; expenses: number; profit: number; netCash: number; invoices: number
}
type Product = {
  productId: number; sku: string; name: string; soldQuantity: number; returnedQuantity: number; netQuantity: number
  netRevenue: number; cost: number | null; grossProfit: number | null; margin: number | null; missingCostLines: number
}
type Report = Filters & {
  summary: { revenue: number; salesRevenue: number; cost: number; expenses: number; gross: number; profit: number; margin: number | null; netCash: number; invoices: number }
  months: Month[]; products: Product[]
  productTotals: { count: number; revenue: number; cost: number | null; revenueDifference: number; costDifference: number | null; missingCostLines: number }
}
type Series = { label: string; color: string; get: (m: Month) => number }

const euro = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 })
const quantity = new Intl.NumberFormat('sq-XK', { maximumFractionDigits: 4 })
const compact = new Intl.NumberFormat('en-GB', { notation: 'compact', maximumFractionDigits: 1 })
const money = (value: number | null) => value === null ? '—' : euro.format(value)
const percent = (value: number | null) => value === null ? '—' : quantity.format(value) + '%'
const monthsAl = ['Jan', 'Shk', 'Mar', 'Pri', 'Maj', 'Qer', 'Kor', 'Gus', 'Sht', 'Tet', 'Nën', 'Dhj']
const monthLabel = (date: string) => monthsAl[Number(date.slice(5, 7)) - 1] + ' ' + date.slice(2, 4)
const today = () => new Date().toLocaleDateString('sv-SE')
const initial = (): Filters => ({ from: today().slice(0, 4) + '-01-01', to: today(), sort: 'revenue' })
const financeSeries: Series[] = [
  { label: 'Të ardhurat', color: 'revenue', get: m => m.revenue },
  { label: 'Kosto + shpenzime', color: 'cost', get: m => m.cost + m.expenses },
  { label: 'Fitimi para tatimit', color: 'profit', get: m => m.profit },
]
const cashSeries: Series[] = [{ label: 'Ndryshimi neto i parasë', color: 'cash', get: m => m.netCash }]
const sortLabels: Record<Sort, string> = { revenue: 'Shitjet neto', quantity: 'Sasia neto', profit: 'Fitimi bruto' }

function MonthlyChart({ months, series, title, description }: { months: Month[]; series: Series[]; title: string; description: string }) {
  const range = chartRange(months.flatMap(m => series.map(s => s.get(m))))
  const empty = range.max === 0 && range.min === 0
  const ticks = [0, .25, .5, .75, 1]
  return <section className="panel analytics-panel">
    <h2>{title}</h2><p>{description}</p>
    <div className="analytics-legend">{series.map(s => <span key={s.color}><i className={'analytics-color ' + s.color} />{s.label}</span>)}</div>
    {empty ? <p className="analytics-empty" role="status">Nuk ka lëvizje për këtë tregues në intervalin e zgjedhur.</p> : <div className="analytics-chart-scroll" tabIndex={0} role="region" aria-label={title}>
      <div className="analytics-chart" style={{ minWidth: Math.max(260, 68 + months.length * (series.length > 1 ? 68 : 49)) }} aria-hidden="true">
        <div className="analytics-axis">
          {ticks.map(tick => <span key={tick} style={{ bottom: tick * 100 + '%' }}>{compact.format(range.min + tick * range.span)}</span>)}
        </div>
        <div className="analytics-plot">
          {ticks.map(tick => <div className="analytics-gridline" key={tick} style={{ bottom: tick * 100 + '%' }} />)}
          <div className="analytics-zero" style={{ bottom: range.zero + '%' }} />
          <div className="analytics-groups">
            {months.map(month => <div className="analytics-group" key={month.month}>
              <div className="analytics-columns">{series.map(s => {
                const value = s.get(month)
                const bar = barGeometry(value, range)
                return <div className="analytics-slot" key={s.color}><div className={'analytics-bar ' + s.color + (value < 0 ? ' negative' : '')}
                  style={{ bottom: bar.bottom + '%', height: bar.height + '%' }} title={monthLabel(month.month) + ' · ' + s.label + ': ' + money(value)} /></div>
              })}</div>
              <span className="analytics-month">{monthLabel(month.month)}</span>
            </div>)}
          </div>
        </div>
      </div>
    </div>}
    <details className="analytics-details"><summary>Shiko vlerat mujore (EUR)</summary>
      <div className="table-scroll" tabIndex={0} role="region" aria-label={title + ' — tabela'}>
        <table><thead><tr><th>Muaji</th>{series.map(s => <th key={s.color}>{s.label}</th>)}</tr></thead>
          <tbody>{months.map(m => <tr key={m.month}><th scope="row">{monthLabel(m.month)}</th>{series.map(s => <td key={s.color}>{money(s.get(m))}</td>)}</tr>)}</tbody></table>
      </div>
    </details>
  </section>
}

function ProductChart({ report }: { report: Report }) {
  const get = (p: Product) => report.sort === 'quantity' ? p.netQuantity : report.sort === 'profit' ? p.grossProfit : p.netRevenue
  const rows = report.products.slice(0, 5)
  const range = chartRange(rows.map(row => get(row) ?? 0))
  const format = (value: number | null) => report.sort === 'quantity' ? value === null ? '—' : quantity.format(value) : money(value)
  return <section className="panel analytics-panel">
    <h2>5 produktet kryesore</h2><p>Sipas: {sortLabels[report.sort]}</p>
    {rows.length === 0 ? <p className="analytics-empty">Nuk ka shitje apo kthime të postuara.</p> : <div className="analytics-top-products">
      {rows.map(product => {
        const value = get(product)
        const bar = barGeometry(value ?? 0, range)
        return <div key={product.productId} className="analytics-product">
          <div><strong title={product.name}>{product.name}</strong><span>{format(value)}</span></div>
          <div className="analytics-product-track" aria-hidden="true">
            <div className="analytics-product-zero" style={{ left: range.zero + '%' }} />
            {value !== null && <div className={'analytics-product-bar ' + (value < 0 ? 'negative' : 'revenue')} style={{ left: bar.bottom + '%', width: bar.height + '%' }} />}
          </div><small>{product.sku}</small>
        </div>
      })}
    </div>}
  </section>
}

function exportCsv(report: Report) {
  const s = report.summary
  const totals = report.productTotals
  const rows: (string | number | null)[][] = [
    ['Analitika e biznesit', report.from, report.to],
    ['Të ardhurat', s.revenue], ['Kostoja', s.cost], ['Shpenzimet e tjera', s.expenses],
    ['Fitimi para tatimit', s.profit], ['Marzhi para tatimit (%)', s.margin],
    ['Ndryshimi neto i parasë', s.netCash], ['Fatura të postuara', s.invoices],
    ['Muaji', 'Të ardhurat', 'Kostoja', 'Shpenzimet', 'Fitimi', 'Ndryshimi neto i parasë', 'Faturat'],
    ...report.months.map(m => [m.month, m.revenue, m.cost, m.expenses, m.profit, m.netCash, m.invoices]),
    ['Produkte të shfaqura', report.products.length, 'Produkte gjithsej', totals.count, 'Renditja', sortLabels[report.sort]],
    ['SKU', 'Produkti', 'Sasia e shitur', 'Kthimet', 'Sasia neto', 'Shitjet neto', 'Kostoja neto', 'Fitimi bruto', 'Marzhi (%)', 'Rreshta pa kosto'],
    ...report.products.map(p => [p.sku, p.name, p.soldQuantity, p.returnedQuantity, p.netQuantity, p.netRevenue, p.cost, p.grossProfit, p.margin, p.missingCostLines]),
    ['Shitjet neto të të gjitha produkteve', totals.revenue], ['Kostoja e të gjitha produkteve', totals.cost],
    ['Diferenca e të ardhurave kundrejt 4000', totals.revenueDifference], ['Diferenca e kostos kundrejt 5000', totals.costDifference],
    ['Rreshta pa kosto të verifikueshme', totals.missingCostLines],
  ]
  const url = URL.createObjectURL(new Blob(['\uFEFF', rows.map(row => row.map(analyticsCsvCell).join(',')).join('\r\n')], { type: 'text/csv;charset=utf-8' }))
  const link = document.createElement('a')
  link.href = url; link.download = `analitika-${report.from}-${report.to}.csv`
  document.body.appendChild(link); link.click(); link.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export default function Analytics() {
  const [draft, setDraft] = useState<Filters>(initial)
  const [filters, setFilters] = useState<Filters>(initial)
  const [report, setReport] = useState<Report | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const valid = !!draft.from && !!draft.to && draft.from <= draft.to && calendarMonths(draft.from, draft.to) <= 24

  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Report>('/api/analytics?' + new URLSearchParams(filters), { signal: controller.signal })
      .then(result => { if (!controller.signal.aborted) setReport(result) })
      .catch(reason => { if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : 'Analitika nuk u ngarkua.') })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [filters])

  function load(next: Filters) {
    setLoading(true); setError(''); setReport(null); setFilters({ ...next })
  }

  const s = report?.summary
  return <div className="analytics-page">
    <div className="page-heading"><div><h1>Analitika e biznesit</h1><p>Performanca financiare dhe e shitjeve nga regjistrimet e postuara.</p></div></div>
    <section className="panel analytics-panel">
      <form className="inventory-form" onSubmit={event => { event.preventDefault(); if (valid) load(draft) }}>
        <div className="inventory-fields">
          <label>Nga data<input type="date" required value={draft.from} max={draft.to || undefined} onChange={e => setDraft(old => ({ ...old, from: e.target.value }))} /></label>
          <label>Deri më<input type="date" required value={draft.to} min={draft.from || undefined} onChange={e => setDraft(old => ({ ...old, to: e.target.value }))} /></label>
          <label>Rendit produktet sipas<select value={draft.sort} onChange={e => setDraft(old => ({ ...old, sort: e.target.value as Sort }))}>
            {Object.entries(sortLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label>
        </div>
        {!valid && <p className="message error" role="alert">Zgjidhni data të vlefshme, deri në 24 muaj kalendarikë.</p>}
        <div className="inventory-actions">
          <button type="submit" disabled={!valid || loading}>{loading ? 'Duke ngarkuar…' : 'Gjenero analitikën'}</button>
          <button type="button" className="secondary" disabled={loading} onClick={() => { const next = initial(); setDraft(next); load(next) }}>Këtë vit</button>
          <button type="button" className="secondary" disabled={loading} onClick={() => { const next = { ...initial(), from: today().slice(0, 7) + '-01' }; setDraft(next); load(next) }}>Këtë muaj</button>
          <button type="button" className="secondary" disabled={!report || loading} onClick={() => { if (report) exportCsv(report) }}>Eksporto CSV</button>
        </div>
      </form>
    </section>
    {error && <p className="message error" role="alert">{error}</p>}
    {loading && <p role="status">Duke ngarkuar treguesit e biznesit…</p>}
    {s && report && <>
      <p className="analytics-period">Intervali: <strong>{report.from} – {report.to}</strong> · EUR</p>
      <div className="analytics-kpis">
        {[
          { label: 'Të ardhurat', value: money(s.revenue), detail: 'Pa TVSH, sipas ditarit', color: 'revenue' },
          { label: 'Kosto + shpenzime', value: money(s.cost + s.expenses), detail: 'KMSH dhe shpenzimet e tjera', color: 'cost' },
          { label: 'Fitimi para tatimit', value: money(s.profit), detail: 'Të ardhurat minus shpenzimet', color: s.profit < 0 ? 'negative' : 'profit' },
          { label: 'Marzhi para tatimit', value: percent(s.margin), detail: 'Fitimi / të ardhurat', color: s.profit < 0 ? 'negative' : 'profit' },
          { label: 'Ndryshimi neto i parasë', value: money(s.netCash), detail: 'Lëvizjet e arkës dhe bankës', color: 'cash' },
          { label: 'Fatura të postuara', value: quantity.format(s.invoices), detail: 'Pa draftet dhe kreditnotat', color: 'revenue' },
        ].map(kpi => <article className={'stat-card analytics-kpi ' + kpi.color} key={kpi.label}>
          <p>{kpi.label}</p><strong>{kpi.value}</strong><small>{kpi.detail}</small></article>)}
      </div>
      <MonthlyChart months={report.months} series={financeSeries} title="Performanca mujore" description="Të ardhurat, kostoja dhe rezultati para tatimit nga ditarët e postuar." />
      <div className="analytics-split">
        <MonthlyChart months={report.months} series={cashSeries} title="Lëvizja e parasë" description="Ndryshimi neto i arkës dhe bankës; jo saldoja e tyre." />
        <ProductChart report={report} />
      </div>
      <section className="panel analytics-panel">
        <h2>Rentabiliteti i produkteve</h2>
        <p>Shitjet dhe kostot historike pas kthimeve, pa TVSH. Emrat dhe SKU-të janë nga katalogu aktual.</p>
        <div className="analytics-product-summary">
          <div><span>Shitjet neto të të gjitha produkteve</span><strong>{money(report.productTotals.revenue)}</strong></div>
          <div><span>Kostoja neto</span><strong>{money(report.productTotals.cost)}</strong></div>
          <div><span>Produkte me lëvizje shitjeje</span><strong>{report.productTotals.count}</strong></div>
        </div>
        {report.productTotals.missingCostLines > 0 && <p className="message error" role="alert">Për {report.productTotals.missingCostLines} rreshta mungon kostoja historike e verifikueshme. Fitimi për produktet përkatëse nuk llogaritet.</p>}
        {(report.productTotals.revenueDifference !== 0 || (report.productTotals.costDifference !== null && report.productTotals.costDifference !== 0)) &&
          <p className="message error" role="alert">Diferencë ndaj ditarit: shitjet (4000) {money(report.productTotals.revenueDifference)}, kostoja (5000) {money(report.productTotals.costDifference)}. Kërkohet kontroll.</p>}
        <p className="muted">Shfaqen {report.products.length} nga {report.productTotals.count} produkte sipas {sortLabels[report.sort].toLowerCase()}.</p>
        {report.products.length === 0 ? <p className="analytics-empty">Nuk ka shitje apo kthime në këtë interval.</p> : <div className="table-scroll" role="region" aria-label="Rentabiliteti i produkteve" tabIndex={0}>
          <table className="analytics-product-table"><thead><tr><th>Produkti</th><th>Shitur</th><th>Kthyer</th><th>Sasia neto</th><th>Shitjet neto</th><th>Kosto neto</th><th>Fitimi bruto</th><th>Marzhi</th></tr></thead>
            <tbody>{report.products.map(p => <tr key={p.productId}>
              <td><strong>{p.name}</strong><small>{p.sku}</small></td><td>{quantity.format(p.soldQuantity)}</td><td>{quantity.format(p.returnedQuantity)}</td><td>{quantity.format(p.netQuantity)}</td>
              <td>{money(p.netRevenue)}</td><td>{money(p.cost)}</td><td className={p.grossProfit !== null && p.grossProfit < 0 ? 'analytics-loss' : ''}>{money(p.grossProfit)}</td><td>{percent(p.margin)}</td>
            </tr>)}</tbody></table>
        </div>}
        <p className="muted analytics-note">Fitimi bruto i produktit nuk përfshin shpenzimet e përgjithshme. Kreditnotat zbriten në datën e postimit; një muaj mund të ketë shitje ose kosto neto negative.</p>
      </section>
    </>}
  </div>
}
