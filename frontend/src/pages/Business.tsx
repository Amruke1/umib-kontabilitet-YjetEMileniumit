import { useState } from 'react'
import type { FormEvent } from 'react'
import { saveBusiness } from '../api/business'
import type { BusinessInput, BusinessProfile } from '../api/business'

export default function Business({ profile, onSaved, onAddStaff }: {
  profile: BusinessProfile | null
  onSaved: (profile: BusinessProfile) => void
  onAddStaff: () => void
}) {
  const [input, setInput] = useState<BusinessInput>({
    name: profile?.name ?? '', registrationNumber: profile?.registrationNumber ?? '',
    email: profile?.email ?? '', phone: profile?.phone ?? '', address: profile?.address ?? '',
  })
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState(false)
  const set = (key: keyof BusinessInput, value: string) => {
    setInput(current => ({ ...current, [key]: value })); setSuccess(false)
  }
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving) return
    setError(''); setSuccess(false)
    if (!input.name.trim()) { setError('Shkruani emrin e biznesit.'); return }
    setSaving(true)
    try {
      const result = await saveBusiness(input)
      if (!result.profile) throw new Error('Të dhënat nuk u ruajtën.')
      onSaved(result.profile); setSuccess(true)
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Ruajtja dështoi.') }
    finally { setSaving(false) }
  }
  return <>
    <div className="page-heading"><div><p className="eyebrow">BIZNESI JUAJ</p><h1>{profile ? 'Të dhënat e biznesit' : 'Mirë se vini në Mini ERP'}</h1>
      <p>{profile ? 'Përditësoni të dhënat e kompanisë suaj.' : 'Filloni me të dhënat e biznesit, pastaj shtoni stafin dhe produktet.'}</p></div></div>
    <form className="customer-form" onSubmit={submit}>
      <h2>{profile ? 'Profili i biznesit' : 'Hapi 1 — Konfiguroni biznesin'}</h2>
      <div className="form-fields">
        <label>Emri i biznesit<input name="businessName" required maxLength={150} autoComplete="organization" value={input.name} onChange={event => set('name', event.target.value)} disabled={saving} /></label>
        <label>Numri i regjistrimit<input maxLength={50} value={input.registrationNumber ?? ''} onChange={event => set('registrationNumber', event.target.value)} disabled={saving} /></label>
        <label>Email i biznesit<input type="email" maxLength={254} autoComplete="email" value={input.email ?? ''} onChange={event => set('email', event.target.value)} disabled={saving} /></label>
        <label>Telefoni<input type="tel" maxLength={30} autoComplete="tel" value={input.phone ?? ''} onChange={event => set('phone', event.target.value)} disabled={saving} /></label>
        <label>Adresa<input maxLength={300} autoComplete="street-address" value={input.address ?? ''} onChange={event => set('address', event.target.value)} disabled={saving} /></label>
        <label>Valuta<input value="EUR (€)" readOnly /></label>
      </div>
      <button disabled={saving}>{saving ? 'Duke ruajtur…' : 'Ruaj të dhënat'}</button>
      {error && <p className="message error" role="alert">{error}</p>}
      {success && <p className="message success" role="status">Të dhënat e biznesit u ruajtën.</p>}
    </form>
    {(profile || success) && <section className="panel"><h2>Hapi 2 — Ekipi juaj</h2><p>Krijoni llogari individuale për stafin dhe caktoni rolin e secilit.</p><button onClick={onAddStaff}>Shto staf</button></section>}
  </>
}
