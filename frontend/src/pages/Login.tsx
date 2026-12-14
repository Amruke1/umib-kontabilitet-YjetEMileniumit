import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import Icon from '../Icon'
import { getSetupStatus, login, register, setupAdministrator } from '../api/auth'
import type { UserAccount } from '../types/User'

export default function Login({ onAuthenticated }: { onAuthenticated: (user: UserAccount) => void }) {
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [setupToken, setSetupToken] = useState('')
  const [setup, setSetup] = useState(false)
  const [signup, setSignup] = useState(false)
  const [setupStatus, setSetupStatus] = useState<{ required: boolean; available: boolean; registrationAvailable: boolean } | null>(null)
  const [checking, setChecking] = useState(true)
  const [attempt, setAttempt] = useState(0)
  const [connectionError, setConnectionError] = useState('')
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)
  const [showPassword, setShowPassword] = useState(false)

  useEffect(() => {
    let active = true
    getSetupStatus().then(status => {
      if (active) {
        setSetupStatus(status)
        setSetup(status.required && status.available)
        setSignup(false)
        setConnectionError('')
      }
    }).catch(reason => {
      if (active) setConnectionError(reason instanceof Error ? reason.message : 'Kontrolli i lidhjes dështoi.')
    }).finally(() => { if (active) setChecking(false) })
    return () => { active = false }
  }, [attempt])

  function switchMode() {
    setSetup(value => !value); setSignup(false)
    setError(''); setPassword(''); setConfirmation(''); setSetupToken(''); setShowPassword(false)
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving || checking || connectionError) return
    if ((setup || signup) && password !== confirmation) {
      setError('Fjalëkalimet nuk përputhen.')
      return
    }
    setSaving(true); setError('')
    try {
      const user = setup
        ? await setupAdministrator({ userName: userName.trim(), displayName: displayName.trim(), password, setupToken })
        : signup ? await register({ userName: userName.trim(), displayName: displayName.trim(), password })
        : await login(userName.trim(), password)
      setPassword(''); setConfirmation(''); setSetupToken('')
      onAuthenticated(user)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Hyrja dështoi.')
    } finally { setSaving(false) }
  }

  return <main className="auth-shell">
    <aside className="auth-intro" aria-label="Mini ERP">
      <div className="brand"><span className="brand-mark" aria-hidden="true">m.</span><span>mini<span className="brand-light">erp</span><small>YJET E MILENIUMIT</small></span></div>
      <div className="auth-story"><span className="auth-overline">MË PAK RRËMUJË. MË SHUMË QARTËSI.</span><h2>I gjithë biznesi.<br /><em>Në një hapësirë.</em></h2><p>Klientët, shitjet dhe magazina, të organizuara për ditën tuaj të punës.</p>
        <div className="auth-art" aria-hidden="true"><div className="auth-art-card auth-art-purple"><Icon name="orders" /><span>Shitjet</span><i /><i /></div><div className="auth-art-card auth-art-white"><Icon name="customers" /><span>Klientët</span><div className="art-avatars"><b>AK</b><b>EB</b><b>+</b></div></div><div className="auth-art-card auth-art-lilac"><Icon name="stock" /><span>Magazina</span><div className="art-bars"><i /><i /><i /><i /><i /></div></div></div>
      </div><p className="auth-intro-footer">miniERP · Yjet e Mileniumit</p>
    </aside>
    <section className="auth-card" aria-labelledby="login-heading">
      <p className="auth-kicker">{setup ? 'FILLONI KËTU' : signup ? 'NJË FILLIM I RI' : 'MIRË SE U KTHYET'}</p>
      <h1 id="login-heading">{setup ? 'Krijo administratorin' : signup ? 'Krijo llogari' : 'Hyni në llogari'}</h1>
      <p>{setup ? 'Konfiguroni llogarinë e parë. Më pas mund të krijoni llogaritë e stafit.' : signup ? 'Regjistrohuni për testim. Llogaria juaj do të ketë rolin Shitës.' : setupStatus?.registrationAvailable ? 'Hyni në llogarinë tuaj ose krijoni një të re për testim.' : 'Përdorni llogarinë që ju ka krijuar administratori.'}</p>
      {checking && <p role="status">Duke kontrolluar lidhjen dhe konfigurimin…</p>}
      {connectionError && <div className="message error" role="alert"><p>{connectionError}</p><button type="button" className="text-button" disabled={checking} onClick={() => { setChecking(true); setAttempt(value => value + 1) }}>Provo përsëri</button></div>}
      <form onSubmit={submit} className="auth-form">
        {(setup || signup) && <label>Emri i plotë<input name="displayName" required pattern=".*\S.*" maxLength={100} value={displayName} onChange={event => setDisplayName(event.target.value)} autoComplete="name" disabled={saving} /></label>}
        <label>Emri i përdoruesit<input name="username" required pattern=".*\S.*" minLength={setup || signup ? 3 : undefined} maxLength={100} value={userName} onChange={event => setUserName(event.target.value)} autoComplete="username" autoCapitalize="none" spellCheck={false} disabled={saving} /></label>
        <div className="password-field">
          <label>Fjalëkalimi<input name="password" required type={showPassword ? 'text' : 'password'} minLength={setup || signup ? 12 : undefined} maxLength={128} value={password} onChange={event => setPassword(event.target.value)} autoComplete={setup || signup ? 'new-password' : 'current-password'} disabled={saving} /></label>
          <button type="button" className="secondary" disabled={saving} aria-label={showPassword ? 'Fshih fjalëkalimin' : 'Shfaq fjalëkalimin'} aria-pressed={showPassword} onClick={() => setShowPassword(value => !value)}>{showPassword ? 'Fshih' : 'Shfaq'}</button>
        </div>
        {(setup || signup) && <>
          <small>Të paktën 12 karaktere. Mund të përdorni një frazë.</small>
          <label>Konfirmo fjalëkalimin<input name="confirmPassword" required type={showPassword ? 'text' : 'password'} maxLength={128} value={confirmation} onChange={event => setConfirmation(event.target.value)} autoComplete="new-password" disabled={saving} /></label>
          {setup && <label>Kodi privat i konfigurimit<input name="setupToken" required type="password" maxLength={256} value={setupToken} onChange={event => setSetupToken(event.target.value)} autoComplete="off" disabled={saving} /></label>}
        </>}
        {error && <p className="message error" role="alert">{error}</p>}
        <button className="auth-submit" disabled={saving || checking || !!connectionError || (!setup && !!setupStatus?.required)}>{saving ? 'Ju lutem prisni…' : setup ? 'Krijo administratorin' : signup ? 'Krijo llogari' : 'Hyr' }<Icon name="arrow" /></button>
      </form>
      {setupStatus?.required && (setupStatus.available
        ? <button className="text-button auth-link" disabled={saving} onClick={switchMode}>{setup ? 'Kthehu te hyrja' : 'Konfiguro administratorin e parë'}</button>
        : <p className="auth-note">Llogaria e parë ende nuk është konfiguruar. Përgjegjësi i projektit duhet të aktivizojë konfigurimin.</p>)}
      {setupStatus?.registrationAvailable && <button type="button" className="text-button auth-link" disabled={saving || checking} onClick={() => { setSignup(value => !value); setSetup(false); setPassword(''); setConfirmation(''); setError(''); setShowPassword(false) }}>{signup ? 'Keni llogari? Hyni' : 'Nuk keni llogari? Krijo llogari'}</button>}
      {!setupStatus?.required && !setupStatus?.registrationAvailable && <p className="auth-note">Nuk keni llogari? Kontaktoni administratorin për regjistrim.</p>}
    </section>
  </main>
}
