import { useState } from 'react'
import type { FormEvent } from 'react'
import { changePassword, issueRecoveryCode } from '../api/auth'

export default function Password() {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState(false)
  const [recoveryPassword, setRecoveryPassword] = useState('')
  const [recoveryCode, setRecoveryCode] = useState('')
  const [recoveryError, setRecoveryError] = useState('')
  const [issuing, setIssuing] = useState(false)
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return
    setError(''); setSuccess(false)
    if (next !== confirmation) { setError('Fjalëkalimet e reja nuk përputhen.'); return }
    setSaving(true)
    try {
      await changePassword(current, next)
      setCurrent(''); setNext(''); setConfirmation(''); setRecoveryCode(''); setSuccess(true)
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Ndryshimi dështoi.') }
    finally { setSaving(false) }
  }
  async function recovery(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (issuing) return
    setIssuing(true); setRecoveryError(''); setRecoveryCode('')
    try {
      setRecoveryCode((await issueRecoveryCode(recoveryPassword)).code)
      setRecoveryPassword('')
    } catch (reason) { setRecoveryError(reason instanceof Error ? reason.message : 'Kodi nuk u krijua.') }
    finally { setIssuing(false) }
  }
  return <>
    <div className="page-heading"><div><p className="eyebrow">LLOGARIA JOTE</p><h1>Ndrysho fjalëkalimin</h1></div></div>
    <form className="customer-form" onSubmit={submit}><div className="form-fields">
      <label>Fjalëkalimi aktual<input required type="password" maxLength={128} autoComplete="current-password" value={current} onChange={event => setCurrent(event.target.value)} disabled={saving} /></label>
      <label>Fjalëkalimi i ri<input required type="password" minLength={12} maxLength={128} autoComplete="new-password" value={next} onChange={event => setNext(event.target.value)} disabled={saving} /></label>
      <label>Përsërit fjalëkalimin e ri<input required type="password" minLength={12} maxLength={128} autoComplete="new-password" value={confirmation} onChange={event => setConfirmation(event.target.value)} disabled={saving} /></label>
    </div><button disabled={saving}>{saving ? 'Duke ruajtur…' : 'Ruaj fjalëkalimin'}</button></form>
    {error && <p className="message error" role="alert">{error}</p>}
    {success && <p className="message success" role="status">Fjalëkalimi u ndryshua me sukses.</p>}
    <form className="customer-form" onSubmit={recovery}>
      <h2>Kodi i rikuperimit</h2>
      <p>Ruajeni kodin privatisht për rastin kur harroni fjalëkalimin. Kodi përdoret një herë; krijimi i një kodi të ri çaktivizon të vjetrin.</p>
      <label>Fjalëkalimi aktual<input type="password" required maxLength={128} autoComplete="current-password" value={recoveryPassword} onChange={e => setRecoveryPassword(e.target.value)} disabled={issuing} /></label>
      <button disabled={issuing}>{issuing ? 'Duke krijuar…' : 'Krijo kodin e rikuperimit'}</button>
      {recoveryError && <p role="alert" className="message error">{recoveryError}</p>}
      {recoveryCode && <div className="message success"><label>Kopjojeni tani. Kodi nuk shfaqet përsëri.<input readOnly value={recoveryCode} onFocus={e => e.target.select()} /></label><button type="button" className="secondary" onClick={() => setRecoveryCode('')}>E ruajta kodin</button></div>}
    </form>
  </>
}
