import { NumericInput } from '../NumericInput'
import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { getCatalog, saveCatalogEntry } from '../api/catalog'
import type { CatalogKind, Product, Supplier } from '../api/catalog'
import type { Role } from '../types/User'
import './catalog.css'

const emptyForm = { name: '', sku: '', salePrice: '', minimumStock: '0', email: '', phone: '', active: true }
const euro = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 4 })
const quantity = new Intl.NumberFormat('sq-XK', { maximumFractionDigits: 4 })

export default function Catalog({ kind, role }: { kind: CatalogKind; role: Role }) {
  const isProducts = kind === 'products'
  const canEdit = role === 'Administrator'
  const showPrice = isProducts && role !== 'Warehouse'
  const showCost = isProducts && (role === 'Administrator' || role === 'Accountant')
  const title = isProducts ? 'Produktet' : 'Furnitorët'
  const [entries, setEntries] = useState<(Product | Supplier)[]>([])
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [saving, setSaving] = useState(false)
  const [saveError, setSaveError] = useState('')
  const [success, setSuccess] = useState('')
  const [refresh, setRefresh] = useState(0)
  const [search, setSearch] = useState('')
  const [lowStockOnly, setLowStockOnly] = useState(false)
  const [editing, setEditing] = useState<number | null>(null)
  const [form, setForm] = useState(emptyForm)
  const nameField = useRef<HTMLInputElement>(null)

  useEffect(() => {
    const controller = new AbortController()
    getCatalog(kind, controller.signal)
      .then(data => { if (!controller.signal.aborted) setEntries(data) })
      .catch(error => { if (!controller.signal.aborted) setLoadError(message(error)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [kind, refresh])

  function retry() {
    setLoadError('')
    setLoading(true)
    setRefresh(value => value + 1)
  }

  function setField<K extends keyof typeof emptyForm>(field: K, value: (typeof emptyForm)[K]) {
    setForm(current => ({ ...current, [field]: value }))
  }

  function resetForm() {
    setForm(emptyForm)
    setEditing(null)
    setSaveError('')
  }

  function edit(entry: Product | Supplier) {
    setEditing(entry.id)
    setSaveError('')
    setSuccess('')
    setForm('sku' in entry
      ? { ...emptyForm, name: entry.name, sku: entry.sku, salePrice: String(entry.salePrice ?? ''), minimumStock: String(entry.minimumStock), active: entry.active }
      : { ...emptyForm, name: entry.name, email: entry.email ?? '', phone: entry.phone ?? '', active: entry.active })
    nameField.current?.focus()
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving || !canEdit) return
    setSaving(true)
    setSaveError('')
    setSuccess('')
    try {
      const { name, active } = form
      const entry = await saveCatalogEntry(kind, editing, isProducts
        ? { name, active, sku: form.sku, salePrice: Number(form.salePrice), minimumStock: Number(form.minimumStock) }
        : { name, active, email: form.email, phone: form.phone })
      setEntries(current => [...current.filter(item => item.id !== entry.id), entry])
      setSearch('')
      setLowStockOnly(false)
      setSuccess(isProducts ? 'Produkti u ruajt.' : 'Furnitori u ruajt.')
      resetForm()
    } catch (error) {
      setSaveError(message(error))
    } finally {
      setSaving(false)
    }
  }

  const query = search.trim().toLowerCase()
  const sortKey = (entry: Product | Supplier) => 'sku' in entry ? entry.sku : entry.name
  const lowStockCount = entries.filter(entry => 'sku' in entry && entry.needsRestock).length
  const visible = entries.filter(entry => (!isProducts || !lowStockOnly || ('sku' in entry && entry.needsRestock))
    && (entry.name.toLowerCase().includes(query) || ('sku' in entry && entry.sku.toLowerCase().includes(query))))
    .sort((first, second) => sortKey(first).localeCompare(sortKey(second), 'sq') || first.id - second.id)

  return <>
    <div className="page-heading"><div><h1>{title}</h1><p>{isProducts
      ? 'Shiko katalogun, stokun dhe sasitë e rezervuara.'
      : 'Shiko regjistrin dhe kontaktet e furnitorëve.'}</p></div></div>
    {canEdit && <form className="customer-form" onSubmit={submit}>
      <h2>{editing !== null
        ? isProducts ? 'Ndrysho produktin' : 'Ndrysho furnitorin'
        : isProducts ? 'Shto produkt' : 'Shto furnitor'}</h2>
      <div className="form-fields">
        <label>Emri<input ref={nameField} required maxLength={150} value={form.name} onChange={event => setField('name', event.target.value)} disabled={saving} /></label>
        {isProducts ? <>
          <label>SKU<input required maxLength={50} value={form.sku} onChange={event => setField('sku', event.target.value)} disabled={saving} /></label>
          <label>Çmimi i shitjes pa TVSH (EUR)<NumericInput required type="number" min="0.0001" max="9999999999.9999" step="0.0001" value={form.salePrice} onChange={event => setField('salePrice', event.target.value)} disabled={saving} /></label>
          <label>Stoku minimal<NumericInput required type="number" min="0" max="9999999999.9999" step="0.0001" value={form.minimumStock} onChange={event => setField('minimumStock', event.target.value)} disabled={saving} aria-describedby="minimum-stock-help" /><small id="minimum-stock-help" className="muted">0 = sinjal kur stoku i lirë është zero.</small></label>
        </> : <>
          <label>Email<input type="email" maxLength={254} value={form.email} onChange={event => setField('email', event.target.value)} disabled={saving} /></label>
          <label>Telefoni<NumericInput type="tel" maxLength={30} value={form.phone} onChange={event => setField('phone', event.target.value)} disabled={saving} /></label>
        </>}
      </div>
      {editing !== null && <label className="checkbox-field"><input type="checkbox" checked={form.active} onChange={event => setField('active', event.target.checked)} disabled={saving} />Aktiv</label>}
      <div className="catalog-actions">
        <button disabled={saving || loading || Boolean(loadError)}>{saving ? 'Duke ruajtur…' : 'Ruaj'}</button>
        {editing !== null && <button type="button" className="secondary" onClick={resetForm} disabled={saving}>Anulo</button>}
      </div>
      {saveError && <p className="message error" role="alert">{saveError}</p>}
      {success && <p className="message success" role="status">{success}</p>}
    </form>}
    {loadError && <p className="message error" role="alert">{loadError} <button className="text-button" onClick={retry}>Provo përsëri</button></p>}
    {loading && <p role="status">Duke ngarkuar listën…</p>}
    {!loading && !loadError && <section className="table-panel">
      <div className="panel-heading"><label>Kërko <input type="search" value={search} onChange={event => setSearch(event.target.value)} placeholder={isProducts ? 'Emër ose SKU' : 'Emri i furnitorit'} /></label>
        {isProducts && <button type="button" className={lowStockOnly ? '' : 'secondary'} aria-pressed={lowStockOnly} onClick={() => setLowStockOnly(value => !value)}>Stok i ulët ({lowStockCount})</button>}
      </div>
      {visible.length === 0 ? <p className="empty">{query ? 'Nuk u gjet asnjë rezultat.' : lowStockOnly && isProducts ? 'Nuk ka produkte me stok të ulët.' : 'Lista është bosh.'}</p> :
        <div className="table-scroll" tabIndex={0} role="region" aria-label={title}>
          <table>
            <caption className="visually-hidden">{title}</caption>
            <thead><tr>
              <th scope="col">Emri</th>
              {isProducts ? <>
                <th scope="col">SKU</th><th scope="col">Stoku</th><th scope="col">Rezervuar</th><th scope="col">I disponueshëm</th><th scope="col">Minimumi</th>
                {showPrice && <th scope="col">Çmimi i shitjes</th>}
                {showCost && <><th scope="col">Kosto mesatare</th><th scope="col">Vlera e stokut</th></>}
              </> : <><th scope="col">Email</th><th scope="col">Telefoni</th></>}
              <th scope="col">Statusi</th>{canEdit && <th scope="col">Veprimet</th>}
            </tr></thead>
            <tbody>{visible.map(entry => <tr key={entry.id}>
              <th scope="row">{entry.name}</th>
              {'sku' in entry ? <>
                <td>{entry.sku}</td><td>{quantity.format(entry.stock)}</td><td>{quantity.format(entry.reserved)}</td><td>{quantity.format(entry.stock - entry.reserved)}{entry.needsRestock && <span className="low-stock-badge">Stok i ulët</span>}</td><td>{quantity.format(entry.minimumStock)}</td>
                {showPrice && <td>{money(entry.salePrice)}</td>}
                {showCost && <><td>{money(entry.averageCost)}</td><td>{money(entry.stockValue)}</td></>}
              </> : <><td>{entry.email ?? '—'}</td><td>{entry.phone ?? '—'}</td></>}
              <td><span className="count catalog-status" data-active={entry.active}>{entry.active ? 'Aktiv' : 'Joaktiv'}</span></td>
              {canEdit && <td className="row-actions"><button disabled={saving} onClick={() => edit(entry)} aria-label={`Ndrysho ${entry.name}`}>Ndrysho</button></td>}
            </tr>)}</tbody>
          </table>
        </div>}
    </section>}
  </>
}

function money(value: number | undefined) {
  return value === undefined ? '—' : euro.format(value)
}

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Kërkesa dështoi.'
}
