import { useState } from 'react'
import { apiRequest } from '../api/http'
import './financial-reports.css'

type AmountRow = { code: string; name: string; category: string; amount: number }
type OpenDocument = { id: number; partyName: string; reference: string; date: string; dueDate: string; total: number; paid: number; balance: number }
type OpenReport = { total: number; ledger: number; difference: number; overdue: number; documents: OpenDocument[] }
type Reports = {
  from: string; to: string
  balanceSheet: { assets: number; liabilities: number; bookedEquity: number; unclosedProfit: number; equity: number; difference: number; accounts: AmountRow[] }
  income: { revenue: number; cost: number; gross: number; expenses: number; profit: number; grossMargin: number | null; profitMargin: number | null; accounts: AmountRow[] }
  cashFlow: { openingCash: number; closingCash: number; operating: number; financing: number; investing: number; unclassified: number; unclassifiedCount: number; net: number; difference: number }
  receivables: OpenReport; payables: OpenReport
  vat: { rates: { rate: number; salesNet: number; salesVat: number; purchaseNet: number; purchaseVat: number }[];
    outputVat: number; inputVat: number; netVat: number; difference: number; outputDifference: number; inputDifference: number }
}
type Row = [string, number]
const today = () => new Date().toLocaleDateString('sv-SE')
const euro = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 4 })
const percent = (n: number | null) => n === null ? '—' : `${n.toFixed(2)}%`
const categoryLabels: Record<string, string> = { asset: 'Aktive', liability: 'Detyrime', equity: 'Kapital', revenue: 'Të ardhura', expense: 'Shpenzime' }
function sections(r: Reports): { title: string; rows: Row[] }[] {
  const b = r.balanceSheet, i = r.income, c = r.cashFlow
  return [
    { title: 'Bilanci i gjendjes', rows: [['Aktivet gjithsej', b.assets], ['Detyrimet gjithsej', b.liabilities], ['Kapitali i regjistruar', b.bookedEquity], ['Rezultati i pambyllur kumulativ', b.unclosedProfit], ['Ekuiteti gjithsej', b.equity], ['Detyrimet + ekuiteti', b.liabilities + b.equity], ['Diferenca', b.difference]] },
    { title: 'Pasqyra e të ardhurave', rows: [['Të ardhurat', i.revenue], ['Kostoja e mallrave të shitura', i.cost], ['Fitimi bruto', i.gross], ['Shpenzimet e tjera', i.expenses], ['Fitimi para tatimit', i.profit]] },
    { title: 'Rrjedha e parasë', rows: [['Saldo fillestare', c.openingCash], ['Aktivitetet operative', c.operating], ['Aktivitetet investuese', c.investing], ['Aktivitetet financuese', c.financing], ['Pa klasifikim', c.unclassified], ['Ndryshimi neto', c.net], ['Saldo përfundimtare', c.closingCash], ['Diferenca', c.difference]] },
    ...([['Arkëtimet', r.receivables], ['Detyrimet', r.payables]] as const).map(([title, a]) => ({ title, rows: [['Dokumentet e hapura', a.total], ['Saldo kontabël', a.ledger], ['Nga këto të vonuara', a.overdue], ['Diferenca', a.difference]] as Row[] })),
  ]
}
function csvCell(value: string | number) {
  if (typeof value === 'number') return value.toFixed(4)
  let index = 0
  while (index < value.length && (value.charCodeAt(index) <= 31 || /\s/.test(value.charAt(index)))) index++
  const formula = index < value.length && '=+-@'.includes(value.charAt(index))
  const safe = formula || ['\t', '\r', '\n'].includes(value.charAt(0)) ? `'${value}` : value
  return `"${safe.replaceAll('"', '""')}"`
}
function exportReports(r: Reports) {
  const rows: (string | number)[][] = [['Raportet financiare', r.from, r.to], ['Raporti', 'Treguesi', 'EUR']]
  for (const s of sections(r)) for (const [label, amount] of s.rows) rows.push([s.title, label, amount])
  rows.push(['Marzhi bruto (%)', r.income.grossMargin ?? 'N/A'], ['Marzhi para tatimit (%)', r.income.profitMargin ?? 'N/A'])
  rows.push(['Raporti', 'Kodi', 'Llogaria', 'Kategoria', 'EUR'])
  for (const [title, accounts] of [['Bilanci i gjendjes', r.balanceSheet.accounts], ['Pasqyra e të ardhurave', r.income.accounts]] as const)
    for (const a of accounts) rows.push([title, a.code, a.name, categoryLabels[a.category] ?? a.category, a.amount])
  rows.push(['Raporti', 'ID', 'Pala', 'Referenca', 'Data', 'Afati', 'Totali EUR', 'Paguar EUR', 'Mbetur EUR'])
  for (const [title, report] of [['Arkëtimet', r.receivables], ['Detyrimet', r.payables]] as const)
    for (const d of report.documents) rows.push([title, d.id, d.partyName, d.reference, d.date, d.dueDate, d.total, d.paid, d.balance])
  rows.push(['TVSH', 'Norma', 'Shitje neto', 'TVSH e shitjeve', 'Blerje neto', 'TVSH e blerjeve'])
  for (const rate of r.vat.rates) rows.push(['TVSH', rate.rate, rate.salesNet, rate.salesVat, rate.purchaseNet, rate.purchaseVat])
  rows.push(['TVSH e pagueshme', r.vat.outputVat], ['TVSH e zbritshme', r.vat.inputVat], ['TVSH neto', r.vat.netVat],
    ['Diferenca e TVSH-së së shitjeve', r.vat.outputDifference], ['Diferenca e TVSH-së së blerjeve', r.vat.inputDifference])
  rows.push(['Shënim', 'Rrjedha neto e parasë sipas ditarit; plani aktual nuk ka llogari investuese. Postimet e përziera mund të mbeten pa klasifikim.'])
  const blob = new Blob(['\uFEFF', rows.map(row => row.map(csvCell).join(',')).join('\r\n')], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url; link.download = `raportet-${r.from}-${r.to}.csv`
  document.body.appendChild(link); link.click(); link.remove(); setTimeout(() => URL.revokeObjectURL(url), 1000)
}
function AmountTable({ rows }: { rows: Row[] }) {
  return <table className="report-amounts"><tbody>{rows.map(([label, value]) => <tr key={label}><th scope="row">{label}</th><td>{euro.format(value)}</td></tr>)}</tbody></table>
}
function AccountDetails({ accounts }: { accounts: AmountRow[] }) {
  return <details><summary>Shiko llogaritë</summary><div className="table-scroll"><table><thead><tr><th>Kodi</th><th>Llogaria</th><th>Kategoria</th><th>Shuma</th></tr></thead><tbody>{accounts.map(a => <tr key={a.code}><td>{a.code}</td><td>{a.name}</td><td>{categoryLabels[a.category] ?? a.category}</td><td className="report-number">{euro.format(a.amount)}</td></tr>)}</tbody></table></div></details>
}
function Outstanding({ title, report, to }: { title: string; report: OpenReport; to: string }) {
  return <article className="panel report-panel"><h3>{title} më {to}</h3>
    <AmountTable rows={[["Dokumentet e hapura", report.total], ['Saldo kontabël', report.ledger], ['Nga këto të vonuara', report.overdue], ['Diferenca', report.difference]]} />
    <p className={`message ${report.difference === 0 ? 'success' : 'error'}`} role="status">{report.difference === 0 ? 'Dokumentet përputhen me llogarinë kontabël.' : 'Kujdes: dokumentet nuk përputhen me llogarinë kontabël.'}</p>
    <div className="table-scroll" tabIndex={0} role="region" aria-label={title}><table><thead><tr><th>ID</th><th>Pala / referenca</th><th>Data</th><th>Afati</th><th>Totali</th><th>Paguar</th><th>Mbetur</th><th>Statusi</th></tr></thead><tbody>{report.documents.map(d => <tr key={d.id}><td>#{d.id}</td><td>{d.partyName}<br />{d.reference}</td><td className="report-number">{d.date}</td><td className="report-number">{d.dueDate}</td><td className="report-number">{euro.format(d.total)}</td><td className="report-number">{euro.format(d.paid)}</td><td className="report-number">{euro.format(d.balance)}</td><td>{d.balance < 0 ? 'Kontrollo saldon' : d.dueDate < to ? 'Vonesë' : 'Hapur'}</td></tr>)}</tbody></table></div>
    {report.documents.length === 0 && <p className="empty">Nuk ka dokumente të hapura.</p>}
  </article>
}
export default function FinancialReports() {
  const [from, setFrom] = useState(() => `${today().slice(0, 4)}-01-01`)
  const [to, setTo] = useState(today)
  const [result, setResult] = useState<Reports | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function load() {
    if (busy || !from || !to || from > to) return
    setBusy(true); setResult(null); setError('')
    try { setResult(await apiRequest<Reports>(`/api/accounting/reports?${new URLSearchParams({ from, to })}`)) }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Raporti nuk u ngarkua.') }
    finally { setBusy(false) }
  }
  return <section className="panel inventory-document financial-reports" style={{ marginTop: 16 }}>
    <h2>Raportet financiare</h2><p>Raportim nga ditarët e postuar. Bilanci, arkëtimet dhe detyrimet janë kumulative deri në datën përfundimtare; të ardhurat dhe rrjedha e parasë i përkasin intervalit të zgjedhur.</p>
    <form onSubmit={e => { e.preventDefault(); void load() }}><div className="inventory-fields">
      <label>Nga<input required type="date" value={from} disabled={busy} onChange={e => { setFrom(e.target.value); setResult(null) }} /></label>
      <label>Deri<input required type="date" value={to} min={from} disabled={busy} onChange={e => { setTo(e.target.value); setResult(null) }} /></label>
    </div><div className="inventory-actions"><button disabled={busy || !from || !to || from > to}>{busy ? 'Duke ngarkuar…' : 'Gjenero raportet'}</button><button type="button" className="secondary" disabled={!result || busy} onClick={() => { if (result) exportReports(result) }}>Eksporto CSV</button></div></form>
    {error && <p className="message error" role="alert">{error}</p>}
    {result && <>
      <p className="muted">Intervali: {result.from} – {result.to}</p>
      <div className="report-kpis">{([['Aktivet', euro.format(result.balanceSheet.assets)], ['Fitimi para tatimit', euro.format(result.income.profit)], ['Paraja në fund', euro.format(result.cashFlow.closingCash)], ['Marzhi para tatimit', percent(result.income.profitMargin)]]).map(([label, value]) => <article key={label} className="stat-card"><p>{label}</p><strong>{value}</strong></article>)}</div>
      <div className="report-grid">{sections(result).slice(0, 3).map((s, i) => <article key={s.title} className="panel report-panel"><h3>{s.title}</h3><AmountTable rows={s.rows} />
        {i === 0 && <><p className={`message ${result.balanceSheet.difference === 0 ? 'success' : 'error'}`}>{result.balanceSheet.difference === 0 ? 'Aktivet = detyrimet + ekuiteti.' : 'Bilanci nuk pajtohet.'}</p><AccountDetails accounts={result.balanceSheet.accounts} /></>}
        {i === 1 && <><p>Marzhi bruto: <strong>{percent(result.income.grossMargin)}</strong> · Marzhi para tatimit: <strong>{percent(result.income.profitMargin)}</strong></p><AccountDetails accounts={result.income.accounts} /></>}
        {i === 2 && <><p className={`message ${result.cashFlow.difference === 0 && result.cashFlow.unclassifiedCount === 0 ? 'success' : 'error'}`}>{result.cashFlow.difference !== 0 ? 'Rrjedha e parasë nuk pajtohet.' : result.cashFlow.unclassifiedCount > 0 ? `${result.cashFlow.unclassifiedCount} ditarë me lëvizje neto të paklasifikuara. Kërkohet kontroll.` : 'Rrjedha e parasë pajtohet me saldon e arkës dhe bankës.'}</p><p className="muted">Rrjedha neto sipas ditarit; transferet arkë–bankë anulohen. Plani aktual nuk ka llogari investuese. Postimet me kategori të përziera mbeten pa klasifikim.</p></>}
      </article>)}</div>
      <Outstanding title="Llogaritë e arkëtueshme" report={result.receivables} to={result.to} />
      <Outstanding title="Llogaritë e pagueshme" report={result.payables} to={result.to} />
      <article className="panel report-panel"><h3>Raporti i TVSH-së</h3>
        <p>Normat 0%, 8% dhe 18% për intervalin; kreditnotat zbriten sipas datës së kthimit.</p>
        <div className="table-scroll"><table><thead><tr><th>Norma</th><th>Shitje neto</th><th>TVSH e shitjeve</th><th>Blerje neto</th><th>TVSH e blerjeve</th></tr></thead>
          <tbody>{result.vat.rates.map(rate => <tr key={rate.rate}><td>{rate.rate}%</td><td>{euro.format(rate.salesNet)}</td><td>{euro.format(rate.salesVat)}</td><td>{euro.format(rate.purchaseNet)}</td><td>{euro.format(rate.purchaseVat)}</td></tr>)}</tbody></table></div>
        <AmountTable rows={ [['TVSH e pagueshme', result.vat.outputVat], ['TVSH e zbritshme', result.vat.inputVat], ['TVSH neto', result.vat.netVat],
          ['Diferenca e TVSH-së së shitjeve', result.vat.outputDifference], ['Diferenca e TVSH-së së blerjeve', result.vat.inputDifference]] } />
        <p className={`message ${result.vat.outputDifference === 0 && result.vat.inputDifference === 0 ? 'success' : 'error'}`}>{result.vat.outputDifference === 0 && result.vat.inputDifference === 0 ? 'TVSH-ja përputhet me ditarin kontabël.' : 'TVSH-ja nuk përputhet me ditarin.'}</p>
      </article>
      <p className="muted">Raporte menaxheriale për planin aktual kontabël, jo deklarata tatimore apo pasqyra të audituara. Eksporti CSV përdor presjen si ndarës dhe UTF-8.</p>
    </>}
  </section>
}
