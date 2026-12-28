import assert from 'node:assert/strict'
import { test } from 'node:test'
import { paymentStatus } from '../src/paymentStatus.ts'
import { createInvoice } from '../src/invoice.ts'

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
