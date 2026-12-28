import { apiRequest } from './http'

export type DocumentKind = 'purchase' | 'sale'
export type DocumentStatus = 'draft' | 'reserved' | 'ready' | 'posted' | 'cancelled' | 'reversed'
export type InventoryAction = 'reserve' | 'confirm' | 'post' | 'cancel'

type DocumentLine = {
  productId: number
  sku: string
  name: string
  quantity: number
  unitPrice?: number
  vatRate?: number
  vatAmount?: number
  amount?: number
}

export type InventoryDocument = {
  id: number
  kind: DocumentKind
  status: DocumentStatus
  date: string
  dueDate: string
  reference: string
  partyName?: string
  net?: number
  vat?: number
  vatNumber?: string
  total?: number
  seller?: {
    name: string
    registrationNumber: string | null
    email: string | null
    phone: string | null
    address: string | null
    reconstructed: boolean
  }
  paid?: number
  balance?: number
  credited?: number
  refunded?: number
  partyId?: number
  draftVersion?: number
  lines: DocumentLine[]
  actions: InventoryAction[]
}

export type StockMovement = {
  id: number
  productId: number
  sku: string
  name: string
  documentId: number | null
  returnId?: number | null
  stockCountId?: number | null
  date: string
  quantity: number
  unitCost?: number
  value?: number
}

export type NewDocument = {
  kind: DocumentKind
  requestId: string
  partyId: number
  date: string
  dueDate: string
  reference: string
  draftVersion?: number
  lines: { productId: number; quantity: number; unitPrice?: number; vatRate: number }[]
}

export const inventoryPageSize = 50

export function getDocuments(kind: DocumentKind, beforeId?: number, signal?: AbortSignal) {
  const query = new URLSearchParams({ kind })
  if (beforeId !== undefined) query.set('beforeId', String(beforeId))
  return apiRequest<InventoryDocument[]>(`/api/documents?${query}`, { signal })
}

export function getDocument(id: number) {
  return apiRequest<InventoryDocument>(`/api/documents/${id}`)
}

export function createDocument(input: NewDocument) {
  return apiRequest<InventoryDocument>('/api/documents', {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input),
  })
}

export function editDocument(id: number, input: NewDocument) {
  return apiRequest<InventoryDocument>(`/api/documents/${id}`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input),
  })
}

export type ReturnNote = {
  id: number; documentId: number; date: string; reference: string; net: number; vat: number;
  total: number; refund: number; refundMethod: 'cash' | 'bank' | null;
  lines: { productId: number; quantity: number; net: number; vat: number; vatRate: number }[]
}
export function getReturns(id: number, signal?: AbortSignal) {
  return apiRequest<ReturnNote[]>(`/api/documents/${id}/returns`, { signal })
}
export function postReturn(id: number, input: { requestId: string; date: string; reference: string;
  refundMethod: 'cash' | 'bank' | null; lines: { productId: number; quantity: number }[] }) {
  return apiRequest<ReturnNote>(`/api/documents/${id}/returns`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(input),
  })
}

export function changeDocument(id: number, action: InventoryAction) {
  return apiRequest<InventoryDocument>(`/api/documents/${id}/actions/${action}`, { method: 'POST' })
}

export function getStockMovements(productId?: number, beforeId?: number, signal?: AbortSignal) {
  const query = new URLSearchParams()
  if (productId !== undefined) query.set('productId', String(productId))
  if (beforeId !== undefined) query.set('beforeId', String(beforeId))
  return apiRequest<StockMovement[]>(`/api/stock-movements?${query}`, { signal })
}
