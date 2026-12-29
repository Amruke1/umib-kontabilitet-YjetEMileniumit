import Logo from './Logo'
import { useEffect, useState } from 'react'
import Customers from './pages/Customers'
import { getCustomers } from './api/customers'
import type { Customer } from './types/Customer'
import Users from './pages/Users'
import Profile from './pages/Profile'
import Business from './pages/Business'
import { getBusiness } from './api/business'
import type { BusinessProfile } from './api/business'
import Catalog from './pages/Catalog'
import InventoryDocuments from './pages/InventoryDocuments'
import StockHistory from './pages/StockHistory'
import Payments from './pages/Payments'
import Accounting from './pages/Accounting'
import Activity from './pages/Activity'
import Analytics from './pages/Analytics'
import { logout } from './api/auth'
import { ApiError } from './api/http'
import { canReadCustomers, canWriteCustomers, roleLabels } from './types/User'
import type { UserAccount } from './types/User'

const pageTitles = {
  profile: 'Profili im', business: 'Biznesi',
  overview: 'Përmbledhja', customers: 'Klientët', products: 'Produktet', suppliers: 'Furnitorët',
  purchases: 'Blerjet', orders: 'Porositë', stock: 'Magazina', payments: 'Pagesat', accounting: 'Kontabiliteti', users: 'Përdoruesit', activity: 'Aktivitetet', analytics: 'Analitika',
}

export default function Workspace({ user, onSignedOut, onProfileUpdated }: { user: UserAccount; onSignedOut?: () => void; onProfileUpdated?: (user: UserAccount) => void }) {
  const [page, setPage] = useState<keyof typeof pageTitles>('overview')
  const [business, setBusiness] = useState<BusinessProfile | null | undefined>(undefined)
  const [businessError, setBusinessError] = useState('')
  const [businessAttempt, setBusinessAttempt] = useState(0)
  useEffect(() => {
    let active = true
    getBusiness().then(result => {
      if (!active) return
      setBusiness(result.profile); setBusinessError('')

    }).catch(reason => { if (active) setBusinessError(reason instanceof Error ? reason.message : 'Të dhënat e biznesit nuk u ngarkuan.') })
    return () => { active = false }
  }, [businessAttempt, user.role])
  const canView = canReadCustomers(user)
  const canManage = canWriteCustomers(user)
  const canViewSuppliers = user?.role === 'Administrator' || user?.role === 'Accountant'
  const canViewPurchases = user?.role !== 'Salesperson'
  const [signingOut, setSigningOut] = useState(false)
  const [accountError, setAccountError] = useState('')
  const [customers, setCustomers] = useState<Customer[]>([])
  const [status, setStatus] = useState<'loading' | 'connected' | 'offline'>(user.role === 'Warehouse' ? 'connected' : 'loading')
  const [refresh, setRefresh] = useState(0)
  useEffect(() => {
    let active = true
    if (!canView) return
    getCustomers().then(data => { if (active) { setCustomers(data); setStatus('connected') } })
      .catch(() => { if (active) setStatus('offline') })
    return () => { active = false }
  }, [refresh, canView])
  function retry() {
    setStatus('loading'); setCustomers([]); setRefresh(v => v + 1)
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
    { page: 'overview', icon: 'layout', visible: true },
    { page: 'customers', icon: 'user', visible: canView },
    { page: 'products', icon: 'box', visible: !!user },
    { page: 'suppliers', icon: 'delivery', visible: canViewSuppliers },
    { page: 'purchases', icon: 'clipboard', visible: !!user && canViewPurchases },
    { page: 'orders', icon: 'online-shopping', visible: !!user },
    { page: 'stock', icon: 'warehouse', visible: !!user },
    { page: 'payments', icon: 'wallet', visible: canViewSuppliers },
    { page: 'accounting', icon: 'building', visible: canViewSuppliers },
    { page: 'analytics', icon: 'layout', visible: canViewSuppliers },
    { page: 'users', icon: 'user', visible: user?.role === 'Administrator' },
    { page: 'activity', icon: 'clipboard', visible: user?.role === 'Administrator' },
  ]
  const visiblePages = navigation.filter(item => item.visible)
  const shortcuts = user?.role === 'Warehouse' ? ['stock', 'purchases', 'orders']
    : user?.role === 'Salesperson' ? ['orders', 'customers', 'products'] : ['purchases', 'orders', 'stock']
  function navigate(target: keyof typeof pageTitles) {
    setPage(target)
    document.getElementById('workspace')?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }

  if (user.role === 'Administrator' && (business === undefined || business === null)) {
    return <div className="business-onboarding"><header><Logo /><button className="text-button" onClick={signOut} disabled={signingOut}>Dil</button></header><main>
      {accountError && <p className="message error" role="alert">{accountError}</p>}
      {businessError ? <div className="message error" role="alert">{businessError}<button onClick={() => setBusinessAttempt(value => value + 1)}>Provo përsëri</button></div>
        : business === undefined ? <p role="status">Duke ngarkuar biznesin…</p>
        : <Business profile={null} onboarding onSaved={profile => { setBusiness(profile); setPage('overview') }} />}
    </main></div>
  }

  return <div className="app-shell">
    <a className="skip-link" href="#workspace">Kalo te përmbajtja</a>
    <aside className="sidebar">
      <Logo />
      <p className="nav-label">{business?.name ?? 'Modulet'}</p>
      <nav aria-label="Navigimi kryesor">{visiblePages.map(item => (
        <button key={item.page} className={`nav-item ${page === item.page ? 'active' : ''}`} onClick={() => navigate(item.page)} aria-current={page === item.page ? 'page' : undefined}>
          <span className="module-icon" aria-hidden="true" style={{ maskImage: `url(/icons/${item.icon}.webp)` }} />{pageTitles[item.page]}
          {item.page === 'customers' && <span className="nav-number">{available ? customers.length : '—'}</span>}
        </button>
      ))}</nav>
      <div className="team-label"><span className="avatar" aria-hidden="true">{user?.displayName.trim().split(/\s+/).map(part => part[0]).slice(0, 2).join('') ?? 'YM'}</span><div>{user.displayName}<small>{roleLabels[user.role]}</small></div></div>
      <label className="mobile-nav">Moduli<select value={page} onChange={event => { setPage(event.target.value as keyof typeof pageTitles); window.scrollTo(0, 0) }}>
        {visiblePages.map(item => <option key={item.page} value={item.page}>{pageTitles[item.page]}</option>)}
        {user && <option value="profile">Profili im</option>}
      </select></label>
    </aside>
    <div className="workspace">
      <header className="topbar"><div><strong>{pageTitle}</strong></div><div className="account-actions">
        <button className="profile-icon-button" onClick={() => navigate('profile')} aria-label="Profili im" title="Profili im" aria-current={page === 'profile' ? 'page' : undefined}>
          <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><circle cx="12" cy="8" r="4" /><path d="M4 21v-2a8 8 0 0 1 16 0v2" /></svg>
        </button>
      </div></header>
      <main id="workspace" tabIndex={-1}>
        {businessError && <p className="message error" role="alert">{businessError} <button className="text-button" onClick={() => setBusinessAttempt(value => value + 1)}>Provo përsëri</button></p>}
        {accountError && <p className="message error" role="alert">{accountError}</p>}
        {page === 'payments' && canViewSuppliers ? <Payments />
          : page === 'accounting' && canViewSuppliers ? <Accounting />
          : page === 'analytics' && canViewSuppliers ? <Analytics />
          : user && page === 'stock' ? <StockHistory role={user.role} />
          : user && (page === 'orders' || (page === 'purchases' && canViewPurchases)) ? <InventoryDocuments business={business} key={page} kind={page === 'orders' ? 'sale' : 'purchase'} role={user.role} />
          : user && (page === 'products' || (page === 'suppliers' && canViewSuppliers)) ? <Catalog key={page} kind={page} role={user.role} />
          : page === 'customers' && canView ? <Customers customers={customers} setCustomers={setCustomers} loading={status === 'loading'} connected={available} retry={retry} canManage={canManage} />
          : page === 'activity' && user?.role === 'Administrator' ? <Activity />
          : page === 'users' && user?.role === 'Administrator' ? <Users currentUser={user} />
          : page === 'profile' && user ? <Profile user={user} onUpdated={account => onProfileUpdated?.(account)} onAddStaff={() => navigate('users')} onSignOut={signOut} signingOut={signingOut} business={business} onBusinessSaved={setBusiness} /> : <>
          <section className="overview-hero" aria-labelledby="overview-title">
            <div><h1 id="overview-title">Përmbledhja</h1>
              <p>{user?.role === 'Warehouse' ? 'Kontrollo sasitë dhe lëvizjet e magazinës.' : 'Hap modulet që përdor më shpesh.'}</p>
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
              {!available ? <div className="empty">{status === 'loading' ? 'Duke ngarkuar kontaktet…' : 'Kontaktet nuk janë të qasshme.'}</div> : customers.length === 0 ? <div className="empty">Regjistri është bosh.</div> : <div className="contact-list">{customers.slice(0, 5).map(c => <div className="contact-row" key={c.id}><span className="contact-avatar" aria-hidden="true">{c.name.split(' ').map(part => part[0]).slice(0, 2).join('')}</span><div><strong>{c.name}</strong><small>{c.email && <span className="contact-email-icon" aria-hidden="true" />}{c.email ?? c.phone ?? 'Pa të dhëna kontakti'}</small></div><span className="record-id">#{c.id}</span></div>)}</div>}
            </section>}
            <section className="flow-panel"><h2>Nga blerja te dorëzimi</h2><ol>
              <li><strong>Pranimi</strong><p>Magazina konfirmon sasitë para postimit të blerjes.</p></li>
              <li><strong>Rezervimi</strong><p>Shitësi rezervon sasinë për porosinë e klientit.</p></li>
              <li><strong>Dorëzimi</strong><p>Magazina konfirmon dorëzimin dhe kontabilisti poston daljen.</p></li>
            </ol></section>
          </div>
        </>}
        <footer className="workspace-footer"><span>miniERP / Yjet e Mileniumit</span><span>Llogari e autentikuar</span></footer>
      </main>
    </div>
  </div>
}
