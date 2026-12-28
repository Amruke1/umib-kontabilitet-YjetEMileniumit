import Landing from './Landing'
import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { getSetupStatus, login, recoverPassword, register, setupAdministrator } from '../api/auth'
import type { UserAccount } from '../types/User'

export default function Login({ onAuthenticated }: { onAuthenticated: (user: UserAccount) => void }) {
  const [home, setHome] = useState(true)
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
  const [recovering, setRecovering] = useState(false)
  const [code, setCode] = useState('')
  const [message, setMessage] = useState('')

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
    if ((setup || signup || recovering) && password !== confirmation) {
      setError('Fjalëkalimet nuk përputhen.')
      return
    }
    setSaving(true); setError('')
    try {
      if (recovering) {
        await recoverPassword(userName.trim(), code.trim(), password)
        setRecovering(false); setCode(''); setPassword(''); setConfirmation('')
        setMessage('Fjalëkalimi u rikuperua. Hyni me fjalëkalimin e ri.')
        return
      }
      const user = setup
        ? await setupAdministrator({ userName: userName.trim(), displayName: displayName.trim(), password, setupToken })
        : signup ? await register({ userName: userName.trim(), displayName: displayName.trim(), password })
        : await login(userName.trim(), password)
      setPassword(''); setConfirmation(''); setSetupToken('')
      onAuthenticated(user)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message.replace('Emri i përdoruesit ose', 'Emaili ose') : 'Hyrja dështoi.')
    } finally { setSaving(false) }
  }

  if (home) return <Landing register={!!setupStatus?.registrationAvailable && !setupStatus.required && !connectionError}
    enter={create => { setSignup(create); setHome(false); window.scrollTo(0, 0) }} />

  return <main className="auth-shell">
    <aside className="auth-intro" aria-label="Mini ERP">
      <img className="erp-star" src="/star.svg" alt="Mini ERP" />
      <div><h2>Blerjet, shitjet dhe stoku.</h2><p>Hyni për të hapur modulet e rolit tuaj.</p></div>
    </aside>
    <section className="auth-card" aria-labelledby="login-heading">
      <button className="text-button back-home" disabled={saving} onClick={() => {
        setPassword(''); setConfirmation(''); setSetupToken(''); setCode(''); setRecovering(false); setError(''); setMessage(''); setShowPassword(false); setHome(true)
      }}>&larr; Faqja kryesore</button>
      <h1 id="login-heading">{recovering ? 'Rikupero fjalëkalimin' : setup ? 'Krijo administratorin' : signup ? 'Krijo llogari' : 'Hyr në Mini ERP'}</h1>
      <p>{recovering ? 'Përdorni kodin privat që keni ruajtur nga profili. Anëtarët e stafit mund të kërkojnë një kod nga administratori i biznesit.' : setup ? 'Konfiguroni llogarinë e parë. Më pas mund të krijoni llogaritë e stafit.' : signup ? 'Krijoni biznesin tuaj në Mini ERP. Llogaria juaj do të jetë administratori i biznesit.' : setupStatus?.registrationAvailable ? 'Hyni në llogarinë tuaj ose krijoni një biznes të ri.' : 'Përdorni llogarinë që ju ka krijuar administratori.'}</p>
      {checking && <p role="status">Duke kontrolluar lidhjen dhe konfigurimin…</p>}
      {connectionError && <div className="message error" role="alert"><p>{connectionError}</p><button type="button" className="text-button" disabled={checking} onClick={() => { setChecking(true); setAttempt(value => value + 1) }}>Provo përsëri</button></div>}
      <form onSubmit={submit} className="auth-form">
        {(setup || signup) && <label>Emri i plotë<input name="displayName" required pattern=".*\S.*" maxLength={100} value={displayName} onChange={event => setDisplayName(event.target.value)} autoComplete="name" disabled={saving} /></label>}
        <label>Email<input name="username" type={setup || signup ? 'email' : 'text'} inputMode="email" placeholder="emri@shembull.com" required pattern=".*\S.*" minLength={setup || signup ? 3 : undefined} maxLength={100} value={userName} onChange={event => setUserName(event.target.value)} autoComplete="username" autoCapitalize="none" spellCheck={false} disabled={saving} /></label>
        {recovering && <label>Kodi i rikuperimit<input required maxLength={48} minLength={48} autoComplete="off" value={code} onChange={e => setCode(e.target.value)} disabled={saving} /></label>}
        <div className="password-field">
          <label>{recovering ? 'Fjalëkalimi i ri' : 'Fjalëkalimi'}<input name="password" required type={showPassword ? 'text' : 'password'} minLength={setup || signup || recovering ? 12 : undefined} maxLength={128} value={password} onChange={event => setPassword(event.target.value)} autoComplete={setup || signup || recovering ? 'new-password' : 'current-password'} disabled={saving} /></label>
          <button type="button" className="secondary" disabled={saving} aria-label={showPassword ? 'Fshih fjalëkalimin' : 'Shfaq fjalëkalimin'} aria-pressed={showPassword} onClick={() => setShowPassword(value => !value)}>{showPassword ? 'Fshih' : 'Shfaq'}</button>
        </div>
        {(setup || signup || recovering) && <>
          <small>Të paktën 12 karaktere. Mund të përdorni një frazë.</small>
          <label>Konfirmo fjalëkalimin<input name="confirmPassword" required type={showPassword ? 'text' : 'password'} maxLength={128} value={confirmation} onChange={event => setConfirmation(event.target.value)} autoComplete="new-password" disabled={saving} /></label>
          {setup && <label>Kodi privat i konfigurimit<input name="setupToken" required type="password" maxLength={256} value={setupToken} onChange={event => setSetupToken(event.target.value)} autoComplete="off" disabled={saving} /></label>}
        </>}
        {error && <p className="message error" role="alert">{error}</p>}
        {message && <p className="message success" role="status">{message}</p>}
        <button disabled={saving || checking || !!connectionError || (!setup && !!setupStatus?.required)}>{saving ? 'Ju lutem prisni…' : recovering ? 'Rikupero fjalëkalimin' : setup ? 'Krijo administratorin' : signup ? 'Krijo llogari' : 'Hyr'}</button>
      </form>
      {!setup && !signup && <button className="text-button auth-link" disabled={saving || checking} onClick={() => {
        setRecovering(value => !value); setCode(''); setPassword(''); setConfirmation(''); setError(''); setMessage('')
      }}>{recovering ? 'Kthehu te hyrja' : 'Harruat fjalëkalimin?'}</button>}
      {setupStatus?.required && (setupStatus.available
        ? <button className="text-button auth-link" disabled={saving} onClick={switchMode}>{setup ? 'Kthehu te hyrja' : 'Konfiguro administratorin e parë'}</button>
        : <p className="auth-note">Llogaria e parë ende nuk është konfiguruar. Përgjegjësi i projektit duhet të aktivizojë konfigurimin.</p>)}
      {setupStatus?.registrationAvailable && !recovering && <button type="button" className="text-button auth-link" disabled={saving || checking} onClick={() => { setSignup(value => !value); setSetup(false); setPassword(''); setConfirmation(''); setError(''); setMessage(''); setShowPassword(false) }}>{signup ? 'Keni llogari? Hyni' : 'Nuk keni llogari? Krijo llogari'}</button>}
      {!setupStatus?.required && !setupStatus?.registrationAvailable && <p className="auth-note">Nuk keni llogari? Kontaktoni administratorin për regjistrim.</p>}
    </section>
  </main>
}
