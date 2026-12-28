import Logo from './Logo'
import { useCallback, useEffect, useState } from 'react'
import Customers from './pages/Customers'
import { getCustomers } from './api/customers'
import type { Customer } from './types/Customer'
import Users from './pages/Users'
import Profile from './pages/Profile'
import Business from './pages/Business'
import Dashboard from './pages/Dashboard'
import AnimatedSidebar from './components/AnimatedSidebar'
import QuickActions from './components/QuickActions'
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
import { pageTitles } from './navigation'
import type { NavigationItem, Page } from './navigation'
import Icon from './Icon'
import { flushSync } from 'react-dom'
import './redesign.css'

export default function Workspace({ user, onSignedOut, onProfileUpdated }: { user: UserAccount; onSignedOut?: () => void; onProfileUpdated?: (user: UserAccount) => void }) {
  const [page, setPage] = useState<Page>('overview')
  const [revision, setRevision] = useState(0)
  const [quickOpen, setQuickOpen] = useState(() => window.innerWidth > 1100)
  const [createFocus, setCreateFocus] = useState(false)
  const [paymentDocument, setPaymentDocument] = useState<number | undefined>()
  const [business, setBusiness] = useState<BusinessProfile | null | undefined>(undefined)
  const [businessError, setBusinessError] = useState('')
  const [businessAttempt, setBusinessAttempt] = useState(0)
  const [signingOut, setSigningOut] = useState(false)
  const [accountError, setAccountError] = useState('')
  const [customers, setCustomers] = useState<Customer[]>([])
  const [status, setStatus] = useState<'loading' | 'connected' | 'offline'>(user.role === 'Warehouse' ? 'connected' : 'loading')
  const [refresh, setRefresh] = useState(0)
  const canView = canReadCustomers(user), canManage = canWriteCustomers(user)
  const finance = user.role === 'Administrator' || user.role === 'Accountant'
  const canViewPurchases = user.role !== 'Salesperson'
  const closeQuick = useCallback(() => setQuickOpen(false), [])
  useEffect(() => {
    let active = true
    getBusiness().then(result => {
      if (!active) return
      setBusiness(result.profile); setBusinessError('')
    }).catch(reason => { if (active) setBusinessError(reason instanceof Error ? reason.message : 'Të dhënat e biznesit nuk u ngarkuan.') })
    return () => { active = false }
  }, [businessAttempt, user.role])
  useEffect(() => {
    let active = true
    if (!canView) return
    getCustomers().then(data => { if (active) { setCustomers(data); setStatus('connected') } })
      .catch(() => { if (active) setStatus('offline') })
    return () => { active = false }
  }, [refresh, canView])
  useEffect(() => {
    if (!createFocus) return
    const frame = requestAnimationFrame(() => document.querySelector<HTMLInputElement>('#workspace form input:not([readonly])')?.focus())
    return () => cancelAnimationFrame(frame)
  }, [page, revision, createFocus])
  function retry() { setStatus('loading'); setCustomers([]); setRefresh(value => value + 1) }
  async function signOut() {
    if (signingOut) return
    setSigningOut(true); setAccountError('')
    try { await logout(); onSignedOut?.() }
    catch (reason) { if (reason instanceof ApiError && reason.status === 401) onSignedOut?.(); else setAccountError(reason instanceof Error ? reason.message : 'Dalja dështoi.') }
    finally { setSigningOut(false) }
  }
  function navigate(target: Page, create = false, documentId?: number) {
    const update = () => {
      setPage(target); setCreateFocus(create); setPaymentDocument(documentId)
      if (create) setRevision(value => value + 1)
      if (window.innerWidth <= 1100) setQuickOpen(false)
    }
    if (document.startViewTransition && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) document.startViewTransition(() => flushSync(update))
    else update()
    document.getElementById('workspace')?.focus({ preventScroll: true })
    window.scrollTo({ top: 0, behavior: 'instant' })
  }
  const items: NavigationItem[] = [
    { page: 'overview', visible: true }, { page: 'orders', visible: true },
    { page: 'customers', visible: canView }, { page: 'products', visible: true },
    { page: 'payments', visible: finance }, { page: 'journals', visible: finance },
    { page: 'reports', visible: finance }, { page: 'purchases', visible: canViewPurchases },
  ]
  if (user.role === 'Administrator' && (business === undefined || business === null)) {
    return <div className="business-onboarding"><header><Logo /><button className="text-button" onClick={signOut} disabled={signingOut}>Dil</button></header><main>
      {accountError && <p className="message error" role="alert">{accountError}</p>}
      {businessError ? <div className="message error" role="alert">{businessError}<button onClick={() => setBusinessAttempt(value => value + 1)}>Provo përsëri</button></div>
        : business === undefined ? <p role="status">Duke ngarkuar biznesin…</p>
        : <Business profile={null} onboarding onSaved={profile => { setBusiness(profile); setPage('overview') }} />}
    </main></div>
  }

  const initials = user.displayName.trim().split(/\s+/).map(word => word[0]).slice(0, 2).join('')
  return <div className={`orbit-shell ${quickOpen ? 'actions-open' : 'actions-closed'}`}>
    <a className="skip-link" href="#workspace">Kalo te përmbajtja</a>
    <AnimatedSidebar items={items} page={page} user={user} onNavigate={target => navigate(target)} onToggle={() => setQuickOpen(value => !value)} open={quickOpen} />
    <QuickActions role={user.role} page={page} open={quickOpen} onClose={closeQuick} onNavigate={navigate} businessName={business?.name} />
    <div className="orbit-workspace">
      <header className="orbit-topbar"><div className="orbit-breadcrumb"><Logo /><span>/</span><strong>{pageTitles[page]}</strong></div><div className="orbit-account"><span className="role-chip">{roleLabels[user.role]}</span><button className="profile-pill" onClick={() => navigate('profile')}><span className="avatar" aria-hidden="true">{initials}</span><span>{user.displayName}</span><Icon name="chevron" /></button></div></header>
      <main id="workspace" tabIndex={-1} className="orbit-main">
        {businessError && <p className="message error" role="alert">{businessError} <button className="text-button" onClick={() => setBusinessAttempt(value => value + 1)}>Provo përsëri</button></p>}
        {accountError && <p className="message error" role="alert">{accountError}</p>}
        <div className="page-transition" key={`${page}:${revision}`}>
          {page === 'overview' ? <Dashboard role={user.role} customers={customers} customersLoading={status === 'loading'} customersAvailable={status === 'connected'} onNavigate={(target, documentId) => navigate(target, false, documentId)} />
          : page === 'payments' && finance ? <Payments initialDocumentId={paymentDocument} />
          : (page === 'accounting' || page === 'journals' || page === 'reports') && finance ? <Accounting initialTab={page === 'reports' ? 'reports' : page === 'journals' ? 'journals' : 'accounts'} />
          : page === 'stock' ? <StockHistory role={user.role} />
          : (page === 'orders' || (page === 'purchases' && canViewPurchases)) ? <InventoryDocuments business={business} kind={page === 'orders' ? 'sale' : 'purchase'} role={user.role} />
          : (page === 'products' || (page === 'suppliers' && finance)) ? <Catalog kind={page} role={user.role} />
          : page === 'customers' && canView ? <Customers customers={customers} setCustomers={setCustomers} loading={status === 'loading'} connected={status === 'connected'} retry={retry} canManage={canManage} />
          : page === 'users' && user.role === 'Administrator' ? <Users currentUser={user} />
          : page === 'profile' ? <Profile user={user} onUpdated={account => onProfileUpdated?.(account)} business={business} onBusinessSaved={setBusiness} onSignOut={signOut} signingOut={signingOut} onAddStaff={() => navigate('users', true)} /> : <p className="message">Nuk keni leje për këtë faqe.</p>}
        </div>
        <footer className="workspace-footer"><span>{business?.name ?? 'Yjet e Mileniumit'} · miniERP</span><span>Hapësira juaj e punës</span></footer>
      </main>
    </div>
  </div>
}
