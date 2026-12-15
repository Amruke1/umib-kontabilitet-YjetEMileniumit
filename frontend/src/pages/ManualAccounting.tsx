import { NumericInput } from '../NumericInput'
import { useState } from 'react'
import { apiRequest } from '../api/http'

type Line = { code: string; side: 'debit' | 'credit'; amount: string }
const accounts = [['1000', 'Arka'], ['1010', 'Banka'], ['3000', 'Kapitali'], ['5100', 'Qiraja'], ['5200', 'Energjia dhe shërbimet'], ['5300', 'Shpenzime të tjera operative']]
const blank = (): Line => ({ code: '', side: 'debit', amount: '' })
const today = () => new Date().toLocaleDateString('sv-SE')
const cents = (value: string) => /^\d+(\.\d{1,2})?$/.test(value) && Number(value) <= 9999999999 ? Math.round(Number(value) * 100) : 0
const euro = (n: number) => new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR' }).format(n / 100)

export default function ManualAccounting() {
  const [date, setDate] = useState(today)
  const [description, setDescription] = useState('')
  const [lines, setLines] = useState<Line[]>([blank(), { ...blank(), side: 'credit' }])
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const [reverseId, setReverseId] = useState('')
  const [reverseDate, setReverseDate] = useState(today)
  const debit = lines.filter(l => l.side === 'debit').reduce((sum, l) => sum + cents(l.amount), 0)
  const credit = lines.filter(l => l.side === 'credit').reduce((sum, l) => sum + cents(l.amount), 0)
  const valid = date && description.trim() && lines.every(l => l.code && cents(l.amount) > 0) && new Set(lines.map(l => l.code)).size === lines.length && debit > 0 && debit === credit
  function change(index: number, update: Partial<Line>) { setLines(old => old.map((l, i) => i === index ? { ...l, ...update } : l)) }
  function preset(type: 'capital' | 'expense') {
    setDescription(type === 'capital' ? 'Investim kapitali' : 'Pagesë e qirasë')
    setLines([{ code: type === 'capital' ? '1010' : '5100', side: 'debit', amount: '' }, { code: type === 'capital' ? '3000' : '1010', side: 'credit', amount: '' }])
  }
  async function post() {
    if (!valid || busy || !window.confirm('Postimi është i pandryshueshëm. Vazhdoni?')) return
    setBusy(true); setError(''); setMessage('')
    try {
      const result = await apiRequest<{ id: number }>('/api/accounting/manual', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ requestId, date, description: description.trim(), lines: lines.map(l => ({ code: l.code, debit: l.side === 'debit' ? cents(l.amount) / 100 : 0, credit: l.side === 'credit' ? cents(l.amount) / 100 : 0 })) }) })
      setMessage(`Ditari #${result.id} u postua. Shikojeni te Ditari kontabël.`)
      setRequestId(crypto.randomUUID()); setDescription(''); setLines([blank(), { ...blank(), side: 'credit' }])
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Postimi dështoi. Kontrolloni ditarin para se të provoni përsëri.') }
    finally { setBusy(false) }
  }
  async function reverse() {
    if (busy || !/^\d+$/.test(reverseId) || !reverseDate || !window.confirm('Të krijohet kundërregjistrimi?')) return
    setBusy(true); setError(''); setMessage('')
    try {
      const result = await apiRequest<{ id: number }>(`/api/accounting/manual/${reverseId}/reverse`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ date: reverseDate }) })
      setMessage(`Kundërregjistrimi #${result.id} u regjistrua.`); setReverseId('')
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Kundërregjistrimi dështoi.') }
    finally { setBusy(false) }
  }
  return <>
    {message && <p className="message success" role="status">{message}</p>}
    {error && <p className="message error" role="alert">{error}</p>}
    <section className="panel inventory-document" style={{ marginTop: 16 }}>
      <h2>Regjistrim manual</h2><p>Postoni kapitalin dhe shpenzimet operative. Llogaritë e kontrollit të klientëve, furnitorëve, inventarit, TVSH-së dhe shitjeve përdoren vetëm nga modulet përkatëse.</p>
      <div className="inventory-actions"><button type="button" className="secondary" disabled={busy} onClick={() => preset('capital')}>Investim kapitali</button><button type="button" className="secondary" disabled={busy} onClick={() => preset('expense')}>Shpenzim operativ</button></div>
      <form onSubmit={e => { e.preventDefault(); void post() }}>
        <fieldset disabled={busy}>
          <div className="inventory-fields"><label>Data<input type="date" required value={date} onChange={e => setDate(e.target.value)} /></label><label>Përshkrimi<input required maxLength={200} value={description} onChange={e => setDescription(e.target.value)} /></label></div>
          {lines.map((l, i) => <fieldset key={i}><legend>Rreshti {i + 1}</legend><div className="inventory-fields">
            <label>Llogaria<select required value={l.code} onChange={e => change(i, { code: e.target.value })}><option value="">Zgjidh llogarinë</option>{accounts.map(([code, name]) => <option key={code} value={code}>{code} – {name}</option>)}</select></label>
            <label>Debiti / krediti<select value={l.side} onChange={e => change(i, { side: e.target.value as Line['side'] })}><option value="debit">Debit</option><option value="credit">Kredit</option></select></label>
            <label>Shuma (€)<NumericInput type="number" min="0.01" max="9999999999" step="0.01" required value={l.amount} onChange={e => change(i, { amount: e.target.value })} /></label>
            {lines.length > 2 && <button type="button" className="secondary" onClick={() => setLines(old => old.filter((_, j) => j !== i))}>Hiq rreshtin</button>}
          </div></fieldset>)}
          <div className="stats-grid">{[['Debit', debit], ['Kredit', credit], ['Diferenca', debit - credit]].map(([label, amount]) => <article key={label} className="stat-card"><p>{label}</p><strong>{euro(Number(amount))}</strong></article>)}</div>
          <div className="inventory-actions"><button type="button" className="secondary" disabled={lines.length >= 6} onClick={() => setLines(old => [...old, blank()])}>Shto rresht</button><button disabled={!valid || busy}>Posto ditarin</button></div>
        </fieldset>
      </form>
      <p>Pas një gabimi lidhjeje, kontrolloni ditarin. Riprovimi i së njëjtës kërkesë nuk krijon një postim të dytë.</p>
    </section>
    <section className="panel inventory-document" style={{ marginTop: 16 }}><h2>Kundërregjistrim manual</h2><p>Shkruani ID-në e një ditari manual të postuar. Regjistrimi origjinal nuk fshihet. Për pagesat përdorni modulin Pagesat.</p>
      <form onSubmit={e => { e.preventDefault(); void reverse() }}><fieldset disabled={busy}><div className="inventory-fields"><label>ID e ditarit<NumericInput required type="number" min="1" step="1" value={reverseId} onChange={e => setReverseId(e.target.value)} /></label><label>Data<input required type="date" value={reverseDate} onChange={e => setReverseDate(e.target.value)} /></label></div><div className="inventory-actions"><button disabled={busy}>Kundërregjistro</button></div></fieldset></form>
    </section>
  </>
}
