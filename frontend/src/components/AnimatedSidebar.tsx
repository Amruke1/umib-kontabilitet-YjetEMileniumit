import { Fragment, useLayoutEffect, useRef, useState } from 'react'
import Icon from '../Icon'
import { pageTitles } from '../navigation'
import type { NavigationItem, Page } from '../navigation'
import type { UserAccount } from '../types/User'
import { CurvedIndicator } from './Motion'

export default function AnimatedSidebar({ items, page, user, onNavigate, onToggle, onLogout, signingOut, open }: {
  items: NavigationItem[]; page: Page; user: UserAccount; onNavigate: (page: Page) => void
  onToggle: () => void; onLogout: () => void; signingOut: boolean; open: boolean
}) {
  const track = useRef<HTMLElement>(null)
  const [position, setPosition] = useState(48)
  const [horizontal, setHorizontal] = useState(false)
  useLayoutEffect(() => {
    const rail = track.current
    if (!rail) return
    const measure = () => {
      const mobile = window.innerWidth <= 700
      setHorizontal(mobile)
      let selected = rail.querySelector<HTMLElement>(`[data-page="${page}"]`)
      if (!selected || getComputedStyle(selected).display === 'none') selected = rail.querySelector<HTMLElement>('.rail-toggle')
      if (!selected) return
      const bounds = rail.getBoundingClientRect(), item = selected.getBoundingClientRect()
      setPosition(mobile ? item.left - bounds.left + item.width / 2 - 34 : item.top - bounds.top + rail.scrollTop + item.height / 2 - 36)
    }
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(rail)
    window.addEventListener('resize', measure)
    return () => { observer.disconnect(); window.removeEventListener('resize', measure) }
  }, [page, items.length, open])
  const initials = user.displayName.trim().split(/\s+/).map(word => word[0]).slice(0, 2).join('')
  return <aside className="orbit-sidebar">
    <button className="orbit-logo" title="Përmbledhja" aria-label="Hap përmbledhjen" onClick={() => onNavigate('overview')}>m<span>.</span></button>
    <nav className="orbit-rail" aria-label="Navigimi kryesor" ref={track}>
      <CurvedIndicator position={position} horizontal={horizontal} />
      <button className={`rail-toggle ${open ? 'is-open' : ''}`} aria-label={open ? 'Mbyll veprimet e shpejta' : 'Hap veprimet e shpejta'} aria-expanded={open} aria-controls="quick-actions" onClick={onToggle}><Icon name="menu" /></button>
      {items.filter(item => item.visible).map(item => <Fragment key={item.page}><button data-page={item.page} className={`orbit-nav-item ${page === item.page ? 'active' : ''}`} aria-label={pageTitles[item.page]} title={pageTitles[item.page]} aria-current={page === item.page ? 'page' : undefined} onClick={() => onNavigate(item.page)}><Icon name={item.page} /></button>{item.page === 'overview' && <button className="orbit-nav-item rail-create" title="Krijo të re" aria-label="Hap veprimet për krijim" onClick={onToggle}><Icon name="plus" /></button>}</Fragment>)}
      <div className="rail-account"><button data-page="profile" className={`orbit-nav-item rail-avatar ${page === 'profile' ? 'active' : ''}`} title="Profili im" aria-label="Profili im" onClick={() => onNavigate('profile')}>{initials}</button><button className="orbit-nav-item rail-logout" title="Dil" aria-label="Dil nga llogaria" onClick={onLogout} disabled={signingOut}><Icon name="logout" /></button></div>
    </nav>
  </aside>
}
