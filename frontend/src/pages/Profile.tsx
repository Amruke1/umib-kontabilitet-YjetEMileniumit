import { useState } from 'react'
import type { FormEvent } from 'react'
import { updateProfile } from '../api/auth'
import { roleLabels } from '../types/User'
import type { UserAccount } from '../types/User'
import Password from './Password'
import Business from './Business'
import type { BusinessProfile } from '../api/business'

export default function Profile({ user, onUpdated, onAddStaff, onSignOut, signingOut, business, onBusinessSaved }: {
  business: BusinessProfile | null | undefined
  onBusinessSaved: (profile: BusinessProfile) => void
  user: UserAccount
  onUpdated: (user: UserAccount) => void
  onSignOut: () => void
  signingOut: boolean
  onAddStaff: () => void
}) {
  const [displayName, setDisplayName] = useState(user.displayName)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return
    setError(''); setSuccess(false)
    if (!displayName.trim()) { setError('Shkruani emrin e plotë.'); return }
    setSaving(true)
    try {
      const updated = await updateProfile(displayName.trim())
      setDisplayName(updated.displayName)
      onUpdated(updated)
      setSuccess(true)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Profili nuk u ruajt.')
    } finally { setSaving(false) }
  }

  return <>
    <div className="page-heading"><div><p className="eyebrow">LLOGARIA JOTE</p><h1>Profili im</h1><p>Menaxhoni të dhënat e profilit dhe fjalëkalimin.</p></div>
      {user.role === 'Administrator' && <button onClick={onAddStaff}>Shto staf</button>}
    </div>
    <form className="customer-form" onSubmit={submit}>
      <h2>Të dhënat personale</h2>
      <div className="form-fields">
        <label>Emri i plotë<input name="displayName" required maxLength={100} autoComplete="name" value={displayName} onChange={event => { setDisplayName(event.target.value); setSuccess(false) }} disabled={saving} /></label>
        <label>{user.userName.includes('@') ? 'Email' : 'Emri i përdoruesit'}<input value={user.userName} readOnly autoComplete="username" /><small>Identifikuesi që përdorni për hyrje.</small></label>
        <label>Roli<input value={roleLabels[user.role]} readOnly /><small>Lejet menaxhohen nga administratori.</small></label>
      </div>
      <button disabled={saving || displayName.trim() === user.displayName}>{saving ? 'Duke ruajtur…' : 'Ruaj profilin'}</button>
      {error && <p className="message error" role="alert">{error}</p>}
      {success && <p className="message success" role="status">Profili u përditësua me sukses.</p>}
    </form>
    {user.role === 'Administrator' && business && <Business key={business.id} profile={business} onSaved={onBusinessSaved} />}
    <Password />
    <section className="profile-signout" aria-labelledby="signout-heading">
      <div><h2 id="signout-heading">Dil nga llogaria</h2><p>Përfundo sesionin në këtë pajisje.</p></div>
      <button className="danger" onClick={onSignOut} disabled={signingOut}>{signingOut ? 'Duke dalë…' : 'Dil'}</button>
    </section>
  </>
}
