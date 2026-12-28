import { useEffect, useState } from 'react'
import { getCatalog } from '../api/catalog'
import type { Product } from '../api/catalog'
import { getStockMovements, inventoryPageSize } from '../api/inventory'
import type { StockMovement } from '../api/inventory'
import type { Role } from '../types/User'
import StockCounts from './StockCounts'

const quantityFormat = new Intl.NumberFormat('sq-XK', { maximumFractionDigits: 4 })
const valueFormat = new Intl.NumberFormat('sq-XK', { style: 'currency', currency: 'EUR', maximumFractionDigits: 4 })

export default function StockHistory({ role }: { role: Role }) {
  const showValue = role === 'Administrator' || role === 'Accountant'
  const [products, setProducts] = useState<Product[]>([])
  const [movements, setMovements] = useState<StockMovement[]>([])
  const [product, setProduct] = useState('')
  const [loading, setLoading] = useState(true)
  const [loadingMore, setLoadingMore] = useState(false)
  const [more, setMore] = useState(false)
  const [error, setError] = useState('')
  const [refresh, setRefresh] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getCatalog('products', controller.signal)
      .then(items => { if (!controller.signal.aborted) setProducts(items.filter((item): item is Product => 'sku' in item)) })
      .catch(reason => { if (!controller.signal.aborted) setError(message(reason)) })
    return () => controller.abort()
  }, [refresh])

  useEffect(() => {
    const controller = new AbortController()
    getStockMovements(product ? Number(product) : undefined, undefined, controller.signal)
      .then(rows => {
        if (controller.signal.aborted) return
        setMovements(rows)
        setMore(rows.length === inventoryPageSize)
      }).catch(reason => { if (!controller.signal.aborted) setError(message(reason)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [product, refresh])

  async function loadMore() {
    const last = movements.at(-1)
    if (!last || loadingMore) return
    setLoadingMore(true)
    try {
      const rows = await getStockMovements(product ? Number(product) : undefined, last.id)
      setMovements(current => [...current, ...rows])
      setMore(rows.length === inventoryPageSize)
    } catch (reason) { setError(message(reason)) }
    finally { setLoadingMore(false) }
  }

  return <>
    <div className="page-heading"><div><h1>Magazina</h1><p>Lëvizjet e stokut dhe numërimi fizik i inventarit.</p></div></div>
    {error && <p className="message error" role="alert">{error} <button className="text-button" disabled={loading || loadingMore} onClick={() => { setError(''); setLoading(true); setRefresh(value => value + 1) }}>Provo përsëri</button></p>}
    {role !== 'Salesperson' && <StockCounts role={role} products={products} onRefresh={() => { setLoading(true); setRefresh(value => value + 1) }} />}
    <section className="table-panel">
      <div className="panel-heading"><label>Produkti<select value={product} disabled={loadingMore} onChange={event => { setProduct(event.target.value); setLoading(true); setError('') }}>
        <option value="">Të gjitha produktet</option>
        {products.map(item => <option key={item.id} value={item.id}>{item.sku} · {item.name}</option>)}
      </select></label></div>
      {loading ? <p className="empty" role="status">Duke ngarkuar lëvizjet…</p> : !error && movements.length === 0 ? <p className="empty">Nuk ka lëvizje stoku.</p> :
        <div className="table-scroll" tabIndex={0} role="region" aria-label="Historiku i lëvizjeve">
          <table><caption className="visually-hidden">Historiku i lëvizjeve të stokut</caption>
            <thead><tr><th scope="col">Data</th><th scope="col">Produkti</th><th scope="col">Burimi</th><th scope="col">Sasia</th>
              {showValue && <><th scope="col">Kosto/njësi</th><th scope="col">Vlera</th></>}
            </tr></thead>
            <tbody>{movements.map(row => <tr key={row.id}>
              <td>{row.date}</td><th scope="row">{row.sku} · {row.name}</th><td>{row.stockCountId != null ? `Numërimi #${row.stockCountId}` : `Dokumenti #${row.documentId}`}{row.returnId != null && ` · Kthimi #${row.returnId}`}</td><td>{row.quantity > 0 ? '+' : ''}{quantityFormat.format(row.quantity)}</td>
              {showValue && <><td>{money(row.unitCost)}</td><td>{money(row.value)}</td></>}
            </tr>)}</tbody>
          </table>
        </div>}
    </section>
    {!loading && more && <button type="button" className="secondary inventory-more" disabled={loadingMore} onClick={loadMore}>Shiko më të vjetrat</button>}
  </>
}

function money(value?: number) {
  return value === undefined ? '—' : valueFormat.format(value)
}

function message(reason: unknown) {
  return reason instanceof Error ? reason.message : 'Lista nuk u ngarkua.'
}
