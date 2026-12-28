import { paymentStatus } from '../paymentStatus'
import type { BusinessProfile } from '../api/business'
import { InvoiceButton } from '../InvoiceButton'
import { NumericInput } from '../NumericInput'
import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { getCatalog } from '../api/catalog'
import type { Product } from '../api/catalog'
import { apiRequest } from '../api/http'
import { changeDocument, createDocument, editDocument, getDocuments, inventoryPageSize } from '../api/inventory'
import ReturnPanel from './ReturnPanel'
import type { DocumentKind, DocumentStatus, InventoryAction, InventoryDocument } from '../api/inventory'
import type { Role } from '../types/User'
import './inventory.css'

const statusLabels: Record<DocumentStatus, string> = {
  draft: 'Draft', reserved: 'Rezervuar', ready: 'Konfirmuar', posted: 'Postuar',
  cancelled: 'Anuluar', reversed: 'Kthyer',
}
const actionLabels: Record<InventoryAction, string> = {
  reserve: 'Rezervo stokun', confirm: 'Konfirmo sasitë', post: 'Posto', cancel: 'Anulo',
}

type Party = { id: number; name: string; active?: boolean }
type FormLine = { key: number; productId: string; quantity: string; unitPrice: string; vatRate: string }
const money = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 4 })

function localDate() {
  const now = new Date()
  return [String(now.getFullYear()), String(now.getMonth() + 1).padStart(2, '0'), String(now.getDate()).padStart(2, '0')].join('-')
}

function newLine(key: number): FormLine {
  return { key, productId: '', quantity: '1', unitPrice: '', vatRate: '' }
}

export default function InventoryDocuments({ kind, role, business }: { kind: DocumentKind; role: Role; business?: BusinessProfile | null }) {
  const purchase = kind === 'purchase'
  const canCreate = role === 'Administrator' || role === (purchase ? 'Accountant' : 'Salesperson')
  const partyLabel = purchase ? 'Furnitori' : 'Klienti'
  const [documents, setDocuments] = useState<InventoryDocument[]>([])
  const [loading, setLoading] = useState(true)
  const [moreAvailable, setMoreAvailable] = useState(false)
  const [refresh, setRefresh] = useState(0)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [products, setProducts] = useState<Product[]>([])
  const [parties, setParties] = useState<Party[]>([])
  const [partyId, setPartyId] = useState('')
  const [date, setDate] = useState(localDate)
  const [dueDate, setDueDate] = useState(localDate)
  const [reference, setReference] = useState('')
  const [lines, setLines] = useState<FormLine[]>(() => [newLine(0)])
  const [key, setKey] = useState(1)
  const [requestId, setRequestId] = useState(() => crypto.randomUUID())
  const [editing, setEditing] = useState<InventoryDocument | null>(null)
  const [returnDocument, setReturnDocument] = useState<number | null>(null)
  const [retryConflict, setRetryConflict] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    const { signal } = controller
    const list = getDocuments(kind, undefined, signal)
    const catalog = canCreate ? getCatalog('products', signal) : Promise.resolve([])
    const partyList = canCreate ? apiRequest<Party[]>(purchase ? '/api/suppliers' : '/api/customers', { signal }) : Promise.resolve([])
    Promise.all([list, catalog, partyList]).then(([rows, items, people]) => {
      if (signal.aborted) return
      setDocuments(rows)
      setMoreAvailable(rows.length === inventoryPageSize)
      setProducts(items.filter((item): item is Product => 'sku' in item && item.active))
      setParties(people.filter(party => party.active !== false))
    }).catch(reason => { if (!signal.aborted) setError(errorMessage(reason)) })
      .finally(() => { if (!signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [kind, purchase, canCreate, refresh])

  function reload() {
    setError('')
    setLoading(true)
    setRefresh(current => current + 1)
  }

  function updateLine(lineKey: number, changes: Partial<FormLine>) {
    setLines(current => current.map(line => line.key === lineKey ? { ...line, ...changes } : line))
  }

  function resetForm() {
    setEditing(null); setReference(''); setLines([newLine(0)]); setKey(1)
    setRequestId(crypto.randomUUID()); setRetryConflict(false)
  }

  function edit(document: InventoryDocument) {
    setEditing(document); setPartyId(String(document.partyId ?? '')); setDate(document.date); setDueDate(document.dueDate)
    setReference(document.reference)
    setLines(document.lines.map((line, index) => ({ key: index, productId: String(line.productId),
      quantity: String(line.quantity), unitPrice: String(line.unitPrice ?? ''), vatRate: line.vatRate ? String(line.vatRate) : purchase ? '0' : '' })))
    setKey(document.lines.length); setRetryConflict(false); setError(''); setMessage('')
    window.scrollTo({ top: 0, behavior: 'instant' })
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy || loading || !canCreate) return
    setBusy(true)
    setError('')
    setMessage('')
    try {
      const input = { kind, requestId, partyId: Number(partyId), date, dueDate, reference, draftVersion: editing?.draftVersion,
        lines: lines.map(line => ({ productId: Number(line.productId), quantity: Number(line.quantity),
          vatRate: business?.vatNumber ? Number(line.vatRate) : 0,
          unitPrice: purchase ? Number(line.unitPrice) : undefined })),
      }
      const saved = editing ? await editDocument(editing.id, input) : await createDocument(input)
      setDocuments(current => [saved, ...current.filter(item => item.id !== saved.id)].sort((a, b) => b.id - a.id))
      resetForm()
      setMessage(`Dokumenti #${saved.id} u ruajt.`)
    } catch (reason) {
      setError(errorMessage(reason))
      if (!editing) setRetryConflict(true)
    } finally {
      setBusy(false)
    }
  }

  async function act(id: number, action: InventoryAction) {
    if (busy || loading) return
    setBusy(true)
    setError('')
    setMessage('')
    try {
      const updated = await changeDocument(id, action)
      setDocuments(current => current.map(item => item.id === id ? updated : item))
      setMessage(`Dokumenti #${id} · ${statusLabels[updated.status]}.`)
    } catch (reason) {
      setError(errorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  async function loadMore() {
    const last = documents.at(-1)
    if (!last || busy) return
    setBusy(true)
    try {
      const rows = await getDocuments(kind, last.id)
      setDocuments(current => [...current, ...rows])
      setMoreAvailable(rows.length === inventoryPageSize)
    } catch (reason) {
      setError(errorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  return <>
    <div className="page-heading"><div><h1>{purchase ? 'Blerjet' : 'Porositë'}</h1>
      <p>{purchase ? 'Pranimi i postuar shton mallin në stok.' : 'Rezervo mallin për klientin dhe ndiq dorëzimin.'}</p>
    </div></div>
    {error && <div className="message error" role="alert">{error} <button type="button" className="text-button" disabled={busy || loading} onClick={reload}>Rifresko listën</button></div>}
    {message && <p className="message success" role="status">{message}</p>}
    {canCreate && (products.length === 0 || parties.length === 0) && !loading && !error &&
      <p className="message">Për një dokument të ri duhet të kesh {purchase ? 'një furnitor aktiv' : 'një klient'} dhe të paktën një produkt aktiv.</p>}
    {canCreate && <form className="customer-form inventory-form" onSubmit={submit}>
      <h2>{editing ? `Ndrysho draftin #${editing.id}` : purchase ? 'Blerje e re' : 'Porosi e re'}</h2>
      <fieldset disabled={busy || loading || products.length === 0 || parties.length === 0}>
        <div className="inventory-fields">
          <label>{partyLabel}<select required value={partyId} onChange={event => setPartyId(event.target.value)}>
            <option value="">Zgjidh {purchase ? 'furnitorin' : 'klientin'}</option>
            {parties.map(party => <option key={party.id} value={party.id}>{party.name} · #{party.id}</option>)}
          </select></label>
          <label>Referenca<input required maxLength={100} value={reference} onChange={event => setReference(event.target.value)} /></label>
          <label>Data<input type="date" required value={date} onChange={event => { const next = event.target.value; setDate(next); if (dueDate < next) setDueDate(next) }} /></label>
          <label>Afati<input type="date" required min={date} value={dueDate} onChange={event => setDueDate(event.target.value)} /></label>
        </div>
        {business?.vatNumber && <p>{purchase
          ? 'Shënoni koston neto. Përdorni 8% ose 18% vetëm kur fatura mbështet zbritjen e plotë të TVSH-së.'
          : 'Çmimet e katalogut janë pa TVSH. Zgjidhni normën për çdo produkt. Shitjet e liruara nuk mbështeten ende.'}</p>}
        {lines.map((line, index) => <fieldset className="inventory-line" key={line.key}>
          <legend>Rreshti {index + 1}</legend>
          <div className="inventory-line-fields">
            <label>Produkti<select required value={line.productId} onChange={event => updateLine(line.key, { productId: event.target.value })}>
              <option value="">Zgjidh produktin</option>
              {products.map(product => <option key={product.id} value={product.id} disabled={lines.some(other => other.key !== line.key && other.productId === String(product.id))}>
                {product.name} · {product.sku}{!purchase && product.salePrice !== undefined ? ` · ${money.format(product.salePrice)}` : ''}
              </option>)}
            </select></label>
            <label>Sasia<NumericInput required type="number" min="0.0001" max="1000000" step="0.0001" value={line.quantity} onChange={event => updateLine(line.key, { quantity: event.target.value })} /></label>
            {purchase && <label>Kosto/njësi (EUR)<NumericInput required type="number" min="0.0001" max="9999999999.9999" step="0.0001" value={line.unitPrice} onChange={event => updateLine(line.key, { unitPrice: event.target.value })} /></label>}
            {business?.vatNumber && <label>TVSH<select required value={line.vatRate} onChange={event => updateLine(line.key, { vatRate: event.target.value })}>
              <option value="" disabled>Norma</option>
              <option value="18">18%</option>
              <option value="8">8%</option>
              {purchase && <option value="0">Pa TVSH</option>}
            </select></label>}
            {lines.length > 1 && <button type="button" className="text-button" aria-label={`Hiq rreshtin ${index + 1}`} onClick={() => setLines(current => current.filter(item => item.key !== line.key))}>Hiq</button>}
          </div>
        </fieldset>)}
        <div className="inventory-actions">
          <button type="button" className="secondary" disabled={lines.length >= 40 || lines.length >= products.length} onClick={() => { setLines(current => [...current, newLine(key)]); setKey(current => current + 1) }}>Shto rresht</button>
          <button>{editing ? 'Ruaj ndryshimet' : 'Ruaj draftin'}</button>
          {editing && <button type="button" className="secondary" onClick={resetForm}>Anulo ndryshimet</button>}
          {retryConflict && <button type="button" className="secondary" onClick={() => {
            if (window.confirm('Kontrolloni listën nëse kërkesa e mëparshme u ruajt. Të pastroni formularin dhe të krijoni një kërkesë të re?')) { resetForm(); reload() }
          }}>Kontrollo listën / nis dokument të ri</button>}
        </div>
      </fieldset>
    </form>}
    {loading && <p role="status">Duke ngarkuar dokumentet…</p>}
    {!loading && documents.length === 0 && !error && <p className="empty">Lista e dokumenteve është bosh.</p>}
    <div className="inventory-list">{documents.map(document => <article className="panel inventory-document" key={document.id}>
      <header>
        <div><h2>#{document.id} · {document.reference}</h2><p>{document.partyName ? `${document.partyName} · ` : ''}{document.date} · Afati {document.dueDate}</p></div>
        <span className="count document-status" data-status={document.status}>{statusLabels[document.status]}{document.status === 'posted' && document.paid != null && document.balance != null && ' · ' + paymentStatus(document, localDate()).label}</span>
      </header>
      {document.vatNumber && document.net != null && document.vat != null &&
        <p>Neto {money.format(document.net)} · TVSH {money.format(document.vat)} · Gjithsej {money.format(document.total!)}</p>}
      <details><summary>Produktet ({document.lines.length}){document.total === undefined ? '' : ` · ${money.format(document.total)}`}</summary>
        <ul>{document.lines.map(line => <li key={line.productId}>{line.sku} · {line.name} × {line.quantity}
          {!!line.vatRate && line.vatAmount != null && ` · TVSH ${line.vatRate}%: ${money.format(line.vatAmount)} · Neto`}
          {line.amount === undefined ? '' : ` · ${money.format(line.amount)}`}</li>)}</ul>
      </details>
      {role !== 'Warehouse' && document.kind === 'sale' && document.status === 'posted' &&
        <InvoiceButton sale={document} />}
      {document.credited !== undefined && document.credited > 0 && <p>Kreditnota: {money.format(document.credited)} · Mbetja: {money.format(document.balance ?? 0)}</p>}
      {canCreate && document.status === 'draft' && <button type="button" className="secondary" disabled={busy || loading} onClick={() => edit(document)}>Ndrysho draftin</button>}
      {(role === 'Administrator' || role === 'Accountant') && document.status === 'posted' && <>
        <button type="button" className="secondary" onClick={() => setReturnDocument(current => current === document.id ? null : document.id)}>{returnDocument === document.id ? 'Mbyll kthimet' : 'Kthimet / kreditnotat'}</button>
        {returnDocument === document.id && <ReturnPanel document={document} onUpdated={updated => setDocuments(current => current.map(item => item.id === updated.id ? updated : item))} />}
      </>}
      {document.actions.length > 0 && <div className="inventory-actions" aria-label={`Veprimet për dokumentin ${document.id}`}>
        {document.actions.map(action => <button key={action} type="button" disabled={busy || loading} className={action === 'cancel' ? 'secondary' : undefined} onClick={() => void act(document.id, action)}>{actionLabels[action]}</button>)}
      </div>}
    </article>)}</div>
    {!loading && moreAvailable && <button type="button" className="secondary inventory-more" disabled={busy} onClick={loadMore}>Shiko më të vjetrat</button>}
  </>
}

function errorMessage(reason: unknown) {
  return reason instanceof Error ? reason.message : 'Kërkesa dështoi.'
}
