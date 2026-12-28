import { apiRequest } from './http'

export type Supplier = {
  id: number
  name: string
  email: string | null
  phone: string | null
  active: boolean
}

export type Product = {
  id: number
  sku: string
  name: string
  stock: number
  reserved: number
  minimumStock: number
  needsRestock: boolean
  salePrice?: number
  averageCost?: number
  stockValue?: number
  active: boolean
}

export type CatalogKind = 'products' | 'suppliers'

type ProductInput = { name: string; sku: string; salePrice: number; minimumStock: number; active: boolean }
type SupplierInput = { name: string; email: string; phone: string; active: boolean }

export function getCatalog(kind: CatalogKind, signal: AbortSignal) {
  return apiRequest<(Product | Supplier)[]>(`/api/${kind}`, { signal })
}

export function saveCatalogEntry(kind: CatalogKind, id: number | null, input: ProductInput | SupplierInput) {
  return apiRequest<Product | Supplier>(`/api/${kind}${id === null ? '' : `/${id}`}`, {
    method: id === null ? 'POST' : 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
}
