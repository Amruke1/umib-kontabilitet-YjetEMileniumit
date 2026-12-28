import assert from 'node:assert/strict'
import { test } from 'node:test'
import { paymentStatus } from '../src/paymentStatus.ts'
import { createCreditNote, createInvoice } from '../src/invoice.ts'
import { visiblePaymentDocuments } from '../src/paymentDocuments.ts'

const base = {
  id: 7, kind: 'sale', status: 'posted', date: '2031-01-01', dueDate: '2031-01-15',
  reference: 'QA-7', partyName: 'Customer QA', total: 118, net: 100, vat: 18, vatNumber: '12345',
  lines: [{ productId: 1, sku: 'QA', name: 'Product', quantity: 1, unitPrice: 100, amount: 100, vatRate: 18, vatAmount: 18 }],
  seller: { name: 'Original seller', registrationNumber: '1111', email: null, phone: null, address: 'Original address', reconstructed: false },
  actions: [],
}

test('dashboard distinguishes unpaid, partially paid, paid, and overdue invoices', () => {
  const today = '2031-01-10'
  assert.equal(paymentStatus({ ...base, paid: 0, balance: 118 }, today).label, 'E papaguar')
  assert.equal(paymentStatus({ ...base, paid: 40, balance: 78 }, today).type, 'partial')
  assert.equal(paymentStatus({ ...base, paid: 118, balance: 0 }, today).type, 'paid')
  const overdue = paymentStatus({ ...base, paid: 40, balance: 78 }, '2031-01-16')
  assert.equal(overdue.type, 'overdue')
  assert.match(overdue.label, /Pjesërisht e paguar/)
  assert.equal(paymentStatus({ ...base, paid: 0, balance: 118 }, '2031-01-16').label, 'E papaguar · e vonuar')
  assert.equal(paymentStatus({ ...base, status: 'posted' }, today).label, 'Postuar')
})

test('PDF uses saved seller and shows current partial and full payments', async () => {
  for (const [paid, balance] of [[0, 118], [40, 78], [118, 0]]) {
    const pdf = await createInvoice({ ...base, paid, balance })
    const text = pdf.internal.pages.flat().join('\n')
    assert.match(text, /Original seller/)
    assert.match(text, /Original address/)
    assert.match(text, /Paguar deri tani/)
    assert.match(text, /TVSH 18%/)
    assert.ok(text.includes(new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2 }).format(paid)))
    assert.ok(text.includes(new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2 }).format(balance)))
    assert.ok(pdf.output('arraybuffer').byteLength > 1000)
  }
})

test('credit notes preserve original invoice totals and display refunds', async () => {
  const returned = { ...base, paid: 0, balance: 0, credited: 118, refunded: 118 }
  assert.equal(paymentStatus(returned, '2031-01-10').label, 'E kthyer plotësisht')
  const pdf = await createInvoice(returned)
  const text = pdf.internal.pages.flat().join('\n')
  assert.match(text, /Kreditnotat/)
  assert.match(text, /Rimbursuar/)
  assert.match(text, /Totali pas kreditnotave/)
  const credit = createCreditNote(base, { id: 1, documentId: base.id, date: base.date, reference: 'Kthim',
    net: 100, vat: 18, total: 118, refund: 118, refundMethod: 'bank',
    lines: [{ productId: 1, quantity: 1, net: 100, vat: 18, vatRate: 18 }] })
  assert.ok(credit.output('arraybuffer').byteLength > 1000)
  assert.match(credit.internal.pages.flat().join('\n'), /F-00007/)
})

test('an older payment document remains visible after the first page is refreshed', () => {
  const page = Array.from({ length: 50 }, (_, index) => ({ id: 100 - index, kind: 'sale', paid: 0 }))
  const older = { id: 15, kind: 'sale', paid: 40 }
  const visible = visiblePaymentDocuments(page, older, 'sale')
  assert.equal(visible[0].id, 15)
  assert.equal(visible[0].paid, 40)
  assert.equal(page.at(-1).id, 51)
  const overlapping = visiblePaymentDocuments([...page, { ...older, paid: 0 }], older, 'sale')
  assert.equal(overlapping.filter(document => document.id === 15).length, 1)
  assert.equal(overlapping.at(-1).paid, 40)
  assert.equal(visiblePaymentDocuments(page, older, 'purchase').length, page.length)
})
