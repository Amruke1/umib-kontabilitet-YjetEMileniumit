import { useEffect, useRef } from 'react'
import Icon from '../Icon'
import { roleLabels } from '../types/User'
import type { Role } from '../types/User'
import type { Page } from '../navigation'

export default function QuickActions({ role, page, open, onClose, onNavigate, businessName }: {
  role: Role; page: Page; open: boolean; onClose: () => void; onNavigate: (page: Page, create?: boolean) => void; businessName?: string
}) {
  const panel = useRef<HTMLElement>(null)
  const finance = role === 'Administrator' || role === 'Accountant'
  const sales = role === 'Administrator' || role === 'Salesperson'
  const actions: { label: string; icon: string; page: Page; visible: boolean; create?: boolean }[] = [
    { label: 'Porosi e re', icon: 'plus', page: 'orders', visible: sales, create: true },
    { label: 'Klient i ri', icon: 'customers', page: 'customers', visible: sales, create: true },
    { label: 'Artikull i ri', icon: 'products', page: 'products', visible: role === 'Administrator', create: true },
    { label: 'Regjistro pagesë', icon: 'payments', page: 'payments', visible: finance },
    { label: 'Shiko porositë', icon: 'orders', page: 'orders', visible: true },
    { label: 'Menaxho klientët', icon: 'customers', page: 'customers', visible: role !== 'Warehouse' },
    { label: 'Ditari', icon: 'journals', page: 'journals', visible: finance },
    { label: 'Raportet', icon: 'reports', page: 'reports', visible: finance },
    { label: 'Blerje e re', icon: 'purchases', page: 'purchases', visible: finance, create: true },
    { label: 'Furnitorët', icon: 'suppliers', page: 'suppliers', visible: finance },
    { label: 'Kontabiliteti', icon: 'accounting', page: 'accounting', visible: finance },
    { label: 'Stafi', icon: 'users', page: 'users', visible: role === 'Administrator' },
    { label: 'Biznesi', icon: 'business', page: 'business', visible: role === 'Administrator' },
    { label: 'Magazina', icon: 'stock', page: 'stock', visible: true },
  ]
  useEffect(() => {
    if (!open || window.innerWidth > 1100) return
    const previouslyFocused = document.activeElement as HTMLElement | null
    panel.current?.querySelector<HTMLButtonElement>('button')?.focus()
    const keydown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose()
      if (event.key === 'Tab') {
        const buttons = Array.from(panel.current?.querySelectorAll<HTMLButtonElement>('button') ?? [])
        if (!buttons.length) return
        const first = buttons[0], last = buttons[buttons.length - 1]
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus() }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus() }
      }
    }
    document.addEventListener('keydown', keydown)
    return () => { document.removeEventListener('keydown', keydown); previouslyFocused?.focus() }
  }, [open, onClose])
  return <>
    {open && <button className="quick-backdrop" onClick={onClose} aria-label="Mbyll veprimet e shpejta" tabIndex={-1} />}
    <section id="quick-actions" className={`quick-panel ${open ? 'open' : ''}`} ref={panel} aria-label="Veprimet e shpejta">
      <div className="quick-panel-heading"><div><p className="eyebrow">{businessName ?? 'MINI ERP'}</p><h2>Çfarë dëshironi<br />të bëni?</h2><p>Zgjidhni një veprim</p></div><button className="quick-close" onClick={onClose} aria-label="Mbyll veprimet"><Icon name="close" /></button></div>
      <div className="quick-action-grid">{actions.filter(action => action.visible).map(action => <button key={action.label} className={`quick-action ${page === action.page && !action.create ? 'selected' : ''}`} onClick={() => onNavigate(action.page, action.create)}><span><Icon name={action.icon} /></span><strong>{action.label}</strong></button>)}</div>
      <p className="quick-role"><span />{roleLabels[role]}</p>
    </section>
  </>
}
