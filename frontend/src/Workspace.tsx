import { useEffect, useState } from 'react'
import Icon from './Icon'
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
import { logout } from './api/auth'
import { ApiError } from './api/http'
import { canReadCustomers, canWriteCustomers, roleLabels } from './types/User'
import type { UserAccount } from './types/User'

const pageTitles = {
  profile: 'Profili im', business: 'Biznesi',
  overview: 'Përmbledhja', customers: 'Klientët', products: 'Produktet', suppliers: 'Furnitorët',
  purchases: 'Blerjet', orders: 'Porositë', stock: 'Magazina', payments: 'Pagesat', accounting: 'Kontabiliteti', users: 'Përdoruesit',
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
      if (!result.profile && user.role === 'Administrator') setPage('business')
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
    { page: 'overview', icon: '◫', visible: true },
    { page: 'customers', icon: '♧', visible: canView },
    { page: 'products', icon: '◇', visible: !!user },
    { page: 'suppliers', icon: '▣', visible: canViewSuppliers },
    { page: 'purchases', icon: '▧', visible: !!user && canViewPurchases },
    { page: 'orders', icon: '▤', visible: !!user },
    { page: 'stock', icon: '▦', visible: !!user },
    { page: 'payments', icon: '€', visible: canViewSuppliers },
    { page: 'accounting', icon: '▥', visible: canViewSuppliers },
    { page: 'business', icon: '▣', visible: user.role === 'Administrator' },
    { page: 'users', icon: '◉', visible: user?.role === 'Administrator' },
  ]
  const visiblePages = navigation.filter(item => item.visible)
  const shortcuts = user?.role === 'Warehouse' ? ['stock', 'purchases', 'orders']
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
      <p className="nav-label">{business?.name ?? 'Modulet'}</p>
      <nav aria-label="Navigimi kryesor">{visiblePages.map(item => (
        <button key={item.page} className={`nav-item ${page === item.page ? 'active' : ''}`} onClick={() => navigate(item.page)} title={pageTitles[item.page]} aria-label={pageTitles[item.page]} aria-current={page === item.page ? 'page' : undefined}>
          <Icon name={item.page} /><span className="nav-item-label">{pageTitles[item.page]}</span>
          {item.page === 'customers' && <span className="nav-number">{available ? customers.length : '—'}</span>}
        </button>
      ))}</nav>
      <button type="button" className="team-label" title="Profili im" aria-label="Hap profilin tim" onClick={() => navigate('profile')}><span className="avatar" aria-hidden="true">{user?.displayName.trim().split(/\s+/).map(part => part[0]).slice(0, 2).join('') ?? 'YM'}</span><div>{user.displayName}<small>{roleLabels[user.role]}</small></div></button>
      <label className="mobile-nav">Moduli<select value={page} onChange={event => { setPage(event.target.value as keyof typeof pageTitles); window.scrollTo(0, 0) }}>
        {visiblePages.map(item => <option key={item.page} value={item.page}>{pageTitles[item.page]}</option>)}
        {user && <option value="profile">Profili im</option>}
      </select></label>
    </aside>
    <div className="workspace">
      <header className="topbar"><div><strong>{pageTitle}</strong></div><div className="account-actions">
        {canView && <span className={`connection ${status}`} role="status"><i />{available ? 'Të dhënat u përditësuan' : status === 'loading' ? 'Duke ngarkuar' : 'Lidhja u ndërpre'}</span>}
        {user && <><button className="profile-pill desktop-account-action" onClick={() => navigate('profile')}><span className="avatar" aria-hidden="true">{user.displayName.trim().split(/\s+/).map(part => part[0]).slice(0, 2).join('')}</span><span>{user.displayName}</span><Icon name="chevron" /></button><button className="text-button logout-button" title="Dil nga llogaria" disabled={signingOut} onClick={signOut}><Icon name="logout" />{signingOut ? 'Duke dalë…' : 'Dil'}</button></>}
      </div></header>
      <main id="workspace" tabIndex={-1}>
        {businessError && <p className="message error" role="alert">{businessError} <button className="text-button" onClick={() => setBusinessAttempt(value => value + 1)}>Provo përsëri</button></p>}
        {accountError && <p className="message error" role="alert">{accountError}</p>}
        {page === 'business' && user.role === 'Administrator' ? (business === undefined ? <p role="status">Duke ngarkuar biznesin…</p> : <Business key={business?.id ?? 'new'} profile={business} onSaved={setBusiness} onAddStaff={() => navigate('users')} />)
          : page === 'payments' && canViewSuppliers ? <Payments />
          : page === 'accounting' && canViewSuppliers ? <Accounting />
          : user && page === 'stock' ? <StockHistory role={user.role} />
          : user && (page === 'orders' || (page === 'purchases' && canViewPurchases)) ? <InventoryDocuments key={page} kind={page === 'orders' ? 'sale' : 'purchase'} role={user.role} />
          : user && (page === 'products' || (page === 'suppliers' && canViewSuppliers)) ? <Catalog key={page} kind={page} role={user.role} />
          : page === 'customers' && canView ? <Customers customers={customers} setCustomers={setCustomers} loading={status === 'loading'} connected={available} retry={retry} canManage={canManage} />
          : page === 'users' && user?.role === 'Administrator' ? <Users currentUser={user} />
          : page === 'profile' && user ? <Profile user={user} onUpdated={account => onProfileUpdated?.(account)} onAddStaff={() => navigate('users')} /> : <>
          <section className="overview-hero" aria-labelledby="overview-title">
            <div><p className="eyebrow">{business?.name ?? 'HAPËSIRA JUAJ E PUNËS'}</p><h1 id="overview-title">Mirë se erdhët, {user.displayName.trim().split(/\s+/)[0]}.</h1>
              <p>{user?.role === 'Warehouse' ? 'Kontrollo sasitë dhe lëvizjet e magazinës.' : 'Hap modulet që përdor më shpesh.'}</p>
            </div>
            <div className="overview-links">{visiblePages.filter(item => shortcuts.includes(item.page)).map(item => <button key={item.page} onClick={() => navigate(item.page)}>{pageTitles[item.page]} <Icon name="arrow" /></button>)}</div>
          </section>
          {status === 'offline' && <div className="message error" role="alert">Nuk mund të lidhemi me API-në. <button className="text-button" onClick={retry}>Provo përsëri</button></div>}
          {canView && <section className="stats-grid" aria-label="Përmbledhja e klientëve">
            {[['Klientë gjithsej', customers.length], ['Me email', customers.filter(c => c.email).length], ['Me telefon', customers.filter(c => c.phone).length]].map(([label, value], index) => (
              <article className="stat-card" key={label}><div className="stat-card-top"><span className="stat-icon"><Icon name={['customers', 'mail', 'phone'][index]} /></span><span className="stat-marker" aria-hidden="true">↗</span></div><strong>{available ? value : '—'}</strong><p>{label}</p></article>
            ))}
          </section>}
          <div className={`overview-grid ${!canView ? 'single-column' : ''}`}>
            {canView && <section className="panel"><div className="panel-heading"><h2>Klientët e regjistruar</h2><button className="text-button" onClick={() => navigate('customers')}>Shiko të gjithë</button></div>
              {!available ? <div className="empty">{status === 'loading' ? 'Duke ngarkuar kontaktet…' : 'Kontaktet nuk janë të qasshme.'}</div> : customers.length === 0 ? <div className="empty">Regjistri është bosh.</div> : <div className="contact-list">{customers.slice(0, 5).map(c => <div className="contact-row" key={c.id}><span className="contact-avatar" aria-hidden="true">{c.name.split(' ').map(part => part[0]).slice(0, 2).join('')}</span><div><strong>{c.name}</strong><small>{c.email ?? c.phone ?? 'Pa të dhëna kontakti'}</small></div><span className="record-id">#{c.id}</span></div>)}</div>}
            </section>}
            <section className="flow-panel"><span className="flow-icon"><Icon name="orders" /></span><p className="eyebrow">RRJEDHA E PUNËS</p><h2>Nga blerja<br />te dorëzimi.</h2><ol>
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
