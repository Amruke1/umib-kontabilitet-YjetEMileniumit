import { useEffect, useState } from 'react'
import Customers from './pages/Customers'
import { getCustomers } from './api/customers'
import { demoCustomers } from './demo'
import type { Customer } from './types/Customer'
import Users from './pages/Users'
import Profile from './pages/Profile'
import Catalog from './pages/Catalog'
import InventoryDocuments from './pages/InventoryDocuments'
import StockHistory from './pages/StockHistory'
import { logout } from './api/auth'
import { ApiError } from './api/http'
import { canReadCustomers, canWriteCustomers, roleLabels } from './types/User'
import type { UserAccount } from './types/User'

const startInDemo = new URLSearchParams(window.location.search).get('demo') === '1'
const pageTitles = {
  profile: 'Profili im',
  overview: 'Përmbledhja', customers: 'Klientët', products: 'Produktet', suppliers: 'Furnitorët',
  purchases: 'Blerjet', orders: 'Porositë', stock: 'Magazina', users: 'Përdoruesit',
}

export default function Workspace({ user, onSignedOut, onProfileUpdated }: { user: UserAccount | null; onSignedOut?: () => void; onProfileUpdated?: (user: UserAccount) => void }) {
  const [page, setPage] = useState<keyof typeof pageTitles>('overview')
  const [demo, setDemo] = useState(startInDemo)
  const canView = demo || (user !== null && canReadCustomers(user))
  const canManage = demo || (user !== null && canWriteCustomers(user))
  const canViewSuppliers = user?.role === 'Administrator' || user?.role === 'Accountant'
  const canViewPurchases = user?.role !== 'Salesperson'
  const [signingOut, setSigningOut] = useState(false)
  const [accountError, setAccountError] = useState('')
  const [customers, setCustomers] = useState<Customer[]>(() => startInDemo ? demoCustomers.map(c => ({ ...c })) : [])
  const [status, setStatus] = useState<'loading' | 'connected' | 'offline'>(startInDemo || user?.role === 'Warehouse' ? 'connected' : 'loading')
  const [refresh, setRefresh] = useState(0)
  useEffect(() => {
    let active = true
    if (demo || !canView) return
    getCustomers().then(data => { if (active) { setCustomers(data); setStatus('connected') } })
      .catch(() => { if (active) setStatus('offline') })
    return () => { active = false }
  }, [demo, refresh, canView])
  function retry() {
    setStatus('loading'); setCustomers([]); setRefresh(v => v + 1)
  }
  function toggleMode() {
    if (demo && !user) { window.location.assign('/'); return }
    setCustomers(demo ? [] : demoCustomers.map(c => ({ ...c })))
    setStatus(demo && user?.role !== 'Warehouse' ? 'loading' : 'connected')
    setDemo(!demo); setPage('overview')
  }
  async function signOut() {
    if (signingOut) return
    setSigningOut(true); setAccountError('')
    try { await logout(); onSignedOut?.() }
    catch (reason) { if (reason instanceof ApiError && reason.status === 401) onSignedOut?.(); else setAccountError(reason instanceof Error ? reason.message : 'Dalja dështoi.') }
    finally { setSigningOut(false) }
  }
  const pageTitle = pageTitles[page]
  const available = status === 'connected'
  const navigation: { page: keyof typeof pageTitles; icon: string; visible: boolean }[] = [
    { page: 'overview', icon: '◫', visible: true },
    { page: 'customers', icon: '♧', visible: canView },
    { page: 'products', icon: '◇', visible: !demo && !!user },
    { page: 'suppliers', icon: '▣', visible: !demo && canViewSuppliers },
    { page: 'purchases', icon: '▧', visible: !demo && !!user && canViewPurchases },
    { page: 'orders', icon: '▤', visible: !demo && !!user },
    { page: 'stock', icon: '▦', visible: !demo && !!user },
    { page: 'users', icon: '◉', visible: !demo && user?.role === 'Administrator' },
  ]
  const visiblePages = navigation.filter(item => item.visible)
  const shortcuts = demo ? ['customers'] : user?.role === 'Warehouse' ? ['stock', 'purchases', 'orders']
    : user?.role === 'Salesperson' ? ['orders', 'customers', 'products'] : ['purchases', 'orders', 'stock']
  function navigate(target: keyof typeof pageTitles) {
    setPage(target)
    document.getElementById('workspace')?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }

  return <div className="app-shell">
    <a className="skip-link" href="#workspace">Kalo te përmbajtja</a>
    <aside className="sidebar">
      <div className="brand"><span className="brand-mark" aria-hidden="true">m.</span><span>mini<span className="brand-light">erp</span><small>YJET E MILENIUMIT</small></span></div>
      <p className="nav-label">Modulet</p>
      <nav aria-label="Navigimi kryesor">{visiblePages.map(item => (
        <button key={item.page} className={`nav-item ${page === item.page ? 'active' : ''}`} onClick={() => navigate(item.page)} aria-current={page === item.page ? 'page' : undefined}>
          <span aria-hidden="true">{item.icon}</span>{pageTitles[item.page]}
          {item.page === 'customers' && <span className="nav-number">{available ? customers.length : '—'}</span>}
        </button>
      ))}</nav>
      <div className="team-label"><span className="avatar" aria-hidden="true">{user?.displayName.trim().split(/\s+/).map(part => part[0]).slice(0, 2).join('') ?? 'YM'}</span><div>{user?.displayName ?? 'Demonstrim'}<small>{user ? roleLabels[user.role] : 'Të dhëna fiktive'}</small></div></div>
      <label className="mobile-nav">Moduli<select value={page} onChange={event => { setPage(event.target.value as keyof typeof pageTitles); window.scrollTo(0, 0) }}>
        {visiblePages.map(item => <option key={item.page} value={item.page}>{pageTitles[item.page]}</option>)}
        {!demo && user && <option value="profile">Profili im</option>}
      </select></label>
    </aside>
    <div className="workspace">
      <header className="topbar"><div><strong>{pageTitle}</strong></div><div className="account-actions">
        {canView && <span className={`connection ${status}`} role="status"><i />{demo ? 'Demonstrim' : available ? 'API e lidhur' : status === 'loading' ? 'Duke u lidhur' : 'API e palidhur'}</span>}
        {user && !demo && <><button className="text-button desktop-account-action" onClick={() => navigate('profile')}>Profili im</button><button className="text-button" disabled={signingOut} onClick={signOut}>{signingOut ? 'Duke dalë…' : 'Dil'}</button></>}
        {!demo && <button className="text-button" onClick={toggleMode}>Hap demonstrimin</button>}
      </div></header>
      {demo && <div className="mode-bar"><p>Ndryshimet në demonstrim nuk ruhen.</p><button className="text-button" onClick={toggleMode}>Kalo te të dhënat reale</button></div>}
      <main id="workspace" tabIndex={-1}>
        {accountError && <p className="message error" role="alert">{accountError}</p>}
        {!demo && user && page === 'stock' ? <StockHistory role={user.role} />
          : !demo && user && (page === 'orders' || (page === 'purchases' && canViewPurchases)) ? <InventoryDocuments key={page} kind={page === 'orders' ? 'sale' : 'purchase'} role={user.role} />
          : !demo && user && (page === 'products' || (page === 'suppliers' && canViewSuppliers)) ? <Catalog key={page} kind={page} role={user.role} />
          : page === 'customers' && canView ? <Customers key={String(demo)} customers={customers} setCustomers={setCustomers} demo={demo} loading={status === 'loading'} connected={available} retry={retry} canManage={canManage} />
          : page === 'users' && user?.role === 'Administrator' && !demo ? <Users currentUser={user} />
          : page === 'profile' && !demo && user ? <Profile user={user} onUpdated={account => onProfileUpdated?.(account)} onAddStaff={() => navigate('users')} /> : <>
          <section className="overview-hero" aria-labelledby="overview-title">
            <div><h1 id="overview-title">Përmbledhja</h1>
              <p>{demo ? 'Shfleto regjistrin me klientë fiktivë.' : user?.role === 'Warehouse' ? 'Kontrollo sasitë dhe lëvizjet e magazinës.' : 'Hap modulet që përdor më shpesh.'}</p>
            </div>
            <div className="overview-links">{visiblePages.filter(item => shortcuts.includes(item.page)).map(item => <button key={item.page} onClick={() => navigate(item.page)}>{pageTitles[item.page]} <span aria-hidden="true">→</span></button>)}</div>
          </section>
          {status === 'offline' && <div className="message error" role="alert">Nuk mund të lidhemi me API-në. <button className="text-button" onClick={retry}>Provo përsëri</button></div>}
          {canView && <section className="stats-grid" aria-label="Përmbledhja e klientëve">
            {[['Klientë gjithsej', customers.length], ['Me email', customers.filter(c => c.email).length], ['Me telefon', customers.filter(c => c.phone).length]].map(([label, value]) => (
              <article className="stat-card" key={label}><p>{label}</p><strong>{available ? value : '—'}</strong></article>
            ))}
          </section>}
          <div className={`overview-grid ${!canView ? 'single-column' : ''}`}>
            {canView && <section className="panel"><div className="panel-heading"><h2>Klientët e regjistruar</h2><button className="text-button" onClick={() => navigate('customers')}>Shiko të gjithë</button></div>
              {!available ? <div className="empty">{status === 'loading' ? 'Duke ngarkuar kontaktet…' : 'Kontaktet nuk janë të qasshme.'}</div> : customers.length === 0 ? <div className="empty">Regjistri është bosh.</div> : <div className="contact-list">{customers.slice(0, 5).map(c => <div className="contact-row" key={c.id}><span className="contact-avatar" aria-hidden="true">{c.name.split(' ').map(part => part[0]).slice(0, 2).join('')}</span><div><strong>{c.name}</strong><small>{c.email ?? c.phone ?? 'Pa të dhëna kontakti'}</small></div><span className="record-id">#{c.id}</span></div>)}</div>}
            </section>}
            {!demo && <section className="flow-panel"><h2>Nga blerja te dorëzimi</h2><ol>
              <li><strong>Pranimi</strong><p>Magazina konfirmon sasitë para postimit të blerjes.</p></li>
              <li><strong>Rezervimi</strong><p>Shitësi rezervon sasinë për porosinë e klientit.</p></li>
              <li><strong>Dorëzimi</strong><p>Magazina konfirmon dorëzimin dhe kontabilisti poston daljen.</p></li>
            </ol></section>}
          </div>
        </>}
        <footer className="workspace-footer"><span>miniERP / Yjet e Mileniumit</span><span>{demo ? 'Demonstrim · Pa ruajtje në databazë' : 'Version zhvillimi'}</span></footer>
      </main>
    </div>
  </div>
}
