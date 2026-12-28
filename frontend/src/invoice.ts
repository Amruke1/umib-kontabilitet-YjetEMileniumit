import { jsPDF } from 'jspdf'
import { autoTable } from 'jspdf-autotable'
import type { InventoryDocument, ReturnNote } from './api/inventory'

const number = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 4 })
const euros = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 4 })
const date = (iso: string) => iso.split('-').reverse().join('.')
const ink = '#20173f'
const violet = '#5625ac'

async function star() {
  const image = new Image()
  image.src = '/star.svg'
  await image.decode()
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = 180
  const ctx = canvas.getContext('2d')
  if (!ctx) return null
  ctx.drawImage(image, 0, 0, 180, 180)
  return canvas
}

export async function createInvoice(sale: InventoryDocument) {
  const seller = sale.seller
  if (sale.kind !== 'sale' || sale.status !== 'posted' || !sale.partyName ||
      !seller?.name || !sale.lines.length || typeof sale.total !== 'number' ||
      typeof sale.paid !== 'number' || typeof sale.balance !== 'number') {
    throw new Error('Porosia nuk është e plotë ose nuk është postuar.')
  }
  const taxable = !!sale.vatNumber
  if (taxable && (sale.vat == null || sale.net == null || sale.lines.some(l =>
    (l.vatRate !== 8 && l.vatRate !== 18) || l.vatAmount == null))) throw new Error('TVSH e paplotë.')
  const rows = sale.lines.map(line => {
    if (typeof line.unitPrice !== 'number' || typeof line.amount !== 'number') throw new Error('Mungon çmimi.')
    return [line.name + '\n' + line.sku, number.format(line.quantity), euros.format(line.unitPrice),
      euros.format(line.amount), taxable ? line.vatRate + '%' : '—',
      taxable ? euros.format(line.vatAmount!) : '—']
  })
  const pdf = new jsPDF({ unit: 'mm', format: 'a4', compress: true })
  const id = 'F-' + String(sale.id).padStart(5, '0')
  pdf.setProperties({ title: 'Faturë shitjeje ' + id })
  const logo = await star().catch(() => null)
  function font(size: number, bold = false, color = ink) {
    pdf.setFont('helvetica', bold ? 'bold' : 'normal').setFontSize(size).setTextColor(color)
  }
  function field(value: string, x: number, y: number, width: number) {
    const lines: string[] = pdf.splitTextToSize(value.replace(/\s+/g, ' ').trim(), width)
    pdf.text(lines, x, y)
    return y + lines.length * pdf.getLineHeight() / pdf.internal.scaleFactor
  }

  font(9, true, violet)
  pdf.text('SHITËSI', 16, 45).text('KLIENTI', 116, 45)
  font(12, true)
  let left = field(seller.name, 16, 52, 90)
  let right = field(sale.partyName, 116, 52, 78)
  font(10)
  for (const value of [sale.vatNumber && 'Nr. TVSH: ' + sale.vatNumber, seller.registrationNumber && 'Nr. regjistrimi: ' + seller.registrationNumber,
    seller.address, seller.email, seller.phone]) {
    if (value) left = field(value, 16, left + 1, 90)
  }
  right = field('Referenca: ' + sale.reference, 116, right + 2, 78)
  pdf.text('Data: ' + date(sale.date), 116, right + 2)
  pdf.text('Afati i pagesës: ' + date(sale.dueDate), 116, right + 8)
  const totals: [string, number][] = []
  if (taxable) {
    totals.push(['Neto', sale.net!])
    for (const rate of [8, 18]) {
      const items = sale.lines.filter(l => l.vatRate === rate)
      if (!items.length) continue
      const base = items.reduce((sum, l) => sum + Math.round(l.amount! * 100), 0) / 100
      const tax = items.reduce((sum, l) => sum + Math.round(l.vatAmount! * 100), 0) / 100
      totals.push([`TVSH ${rate}% mbi ${euros.format(base)} EUR`, tax])
    }
    totals.push(['TVSH gjithsej', sale.vat!])
  }
  totals.push(['Totali (EUR)', sale.total])
  if (sale.credited && sale.credited > 0) {
    totals.push(['Kreditnotat (EUR)', sale.credited])
    totals.push(['Totali pas kreditnotave (EUR)', sale.total - sale.credited])
    if (sale.refunded && sale.refunded > 0) totals.push(['Rimbursuar (EUR)', sale.refunded])
  }
  totals.push(['Paguar deri tani (EUR)', sale.paid])
  totals.push(['Mbetur për pagesë (EUR)', sale.balance])
  autoTable(pdf, {
    startY: Math.max(left, right + 9) + 8,
    margin: { top: 40, left: 16, right: 16, bottom: 24 },
    head: [['Produkti / SKU', 'Sasia', 'Çmimi neto', 'Neto', 'Norma', 'TVSH']],
    body: rows,
    foot: totals.map(([label, amount]) => [{ content: label, colSpan: 5 }, euros.format(amount)]),
    showFoot: 'lastPage', rowPageBreak: 'avoid',
    styles: { fontSize: 9, cellPadding: 3, textColor: ink, halign: 'right' },
    columnStyles: { 0: { cellWidth: 50, halign: 'left' }, 1: { cellWidth: 21 }, 2: { cellWidth: 28 }, 3: { cellWidth: 29 }, 4: { cellWidth: 19 }, 5: { cellWidth: 31 } },
    headStyles: { fillColor: ink, textColor: '#ffffff' },
    alternateRowStyles: { fillColor: '#f7f5fc' },
    footStyles: { fillColor: '#eae2ff', textColor: violet, fontSize: 10 },
    didParseCell: cell => {
      if (cell.section === 'head' && cell.column.index === 0) cell.cell.styles.halign = 'left'
    },
  })
  const pages = pdf.getNumberOfPages()
  for (let page = 1; page <= pages; page++) {
    pdf.setPage(page)
    if (logo) pdf.addImage(logo, 'PNG', 16, 12, 16, 16, 'star')
    font(16, true, violet)
    pdf.text('miniERP', logo ? 35 : 16, 23)
    font(19, true)
    pdf.text('Faturë shitjeje', 194, 20, { align: 'right' })
    font(10, true, violet)
    pdf.text(id, 194, 27, { align: 'right' })
    pdf.setDrawColor('#d9d1e9').line(16, 34, 194, 34).line(16, 277, 194, 277)
    font(9)
    pdf.text(taxable ? 'Dokument jofiskal · Shumat në EUR · Çmimet për njësi pa TVSH.' : 'Dokument jofiskal. TVSH-ja nuk është llogaritur.', 16, 284)
    pdf.text(`Faqja ${page} / ${pages}`, 194, 284, { align: 'right' })
    if (seller.reconstructed) {
      font(8)
      pdf.text('Të dhënat e shitësit janë marrë nga profili i disponueshëm gjatë përditësimit.', 16, 288)
    }
  }
  return pdf
}

export function createCreditNote(document: InventoryDocument, note: ReturnNote) {
  const pdf = new jsPDF({ unit: 'mm', format: 'a4', compress: true })
  const id = 'K-' + String(note.id).padStart(5, '0')
  pdf.setProperties({ title: 'Kreditnotë ' + id })
  pdf.setFont('helvetica', 'bold').setFontSize(20).setTextColor(ink)
  pdf.text('Kreditnotë ' + id, 16, 22)
  pdf.setFont('helvetica', 'normal').setFontSize(11)
  let y = 32
  for (const field of [
    'Dokumenti origjinal: ' + (document.kind === 'sale' ? 'F-' + String(document.id).padStart(5, '0') : 'Blerje #' + document.id),
    'Referenca: ' + document.reference,
    'Pala: ' + (document.partyName ?? ''),
    ...(document.seller ? ['Shitësi: ' + document.seller.name] : []),
    ...(document.vatNumber ? ['Nr. TVSH: ' + document.vatNumber] : []),
    'Data: ' + date(note.date), 'Arsyeja: ' + note.reference,
  ]) {
    const lines = pdf.splitTextToSize(field, 178) as string[]
    pdf.text(lines, 16, y)
    y += lines.length * 5 + 1
  }
  autoTable(pdf, {
    startY: y + 4,
    margin: { left: 16, right: 16 },
    head: [['Produkti', 'Sasia', 'Neto', 'Norma', 'TVSH']],
    body: note.lines.map(line => [document.lines.find(item => item.productId === line.productId)?.name ?? String(line.productId),
      number.format(line.quantity), euros.format(line.net), line.vatRate + '%', euros.format(line.vat)]),
    foot: [['Neto', '', '', '', euros.format(note.net)], ['TVSH', '', '', '', euros.format(note.vat)],
      ['Totali EUR', '', '', '', euros.format(note.total)], ['Rimbursimi EUR', '', '', '', euros.format(note.refund)]],
    showFoot: 'lastPage',
    headStyles: { fillColor: ink },
    footStyles: { fillColor: violet, textColor: '#ffffff' },
  })
  for (let page = 1; page <= pdf.getNumberOfPages(); page++) {
    pdf.setPage(page).setFontSize(9)
    pdf.text('Dokument jofiskal · Shumat në EUR', 16, 285)
  }
  return pdf
}
