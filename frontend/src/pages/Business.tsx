import { NumericInput } from '../NumericInput'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { saveBusiness } from '../api/business'
import type { BusinessInput, BusinessProfile } from '../api/business'

export default function Business({ profile, onSaved, onboarding = false }: {
  profile: BusinessProfile | null
  onSaved: (profile: BusinessProfile) => void
  onboarding?: boolean
}) {
  const [input, setInput] = useState<BusinessInput>({
    vatNumber: profile?.vatNumber ?? '',
    name: profile?.name ?? '', registrationNumber: profile?.registrationNumber ?? '',
    email: profile?.email ?? '', phone: profile?.phone ?? '', address: profile?.address ?? '',
  })
  const [step, setStep] = useState(0)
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
    if (onboarding && step < 2) { setStep(value => value + 1); return }
    setSaving(true)
    try {
      const result = await saveBusiness(input)
      if (!result.profile) throw new Error('Të dhënat nuk u ruajtën.')
      onSaved(result.profile); setSuccess(true)
    } catch (reason) { setError(reason instanceof Error ? reason.message : 'Ruajtja dështoi.') }
    finally { setSaving(false) }
  }
  return <>
    <div className="page-heading"><div><p className="eyebrow">BIZNESI JUAJ</p><h1>{onboarding ? 'Mirë se vini në Mini ERP' : 'Të dhënat e biznesit'}</h1>
      <p>{onboarding ? 'Konfiguroni biznesin në tre hapa. Më vonë mund t’i ndryshoni të dhënat te profili.' : 'Përditësoni të dhënat e kompanisë suaj.'}</p></div></div>
    {onboarding && <ol className="setup-steps" aria-label="Hapat e konfigurimit">{['Biznesi', 'Kontakti', 'Konfirmimi'].map((label, index) => <li key={label} aria-current={step === index ? 'step' : undefined} className={step === index ? 'current' : step > index ? 'complete' : ''}><span>{index + 1}</span>{label}</li>)}</ol>}
    <form className="customer-form" onSubmit={submit}>
      <h2>{onboarding ? ['Emri dhe regjistrimi', 'Si mund t’ju kontaktojnë?', 'Kontrolloni të dhënat'][step] : 'Profili i biznesit'}</h2>
      <div className="form-fields">
        {(!onboarding || step === 0) && <>
          <label>Emri i biznesit<input name="businessName" required maxLength={150} autoComplete="organization" value={input.name} onChange={event => set('name', event.target.value)} disabled={saving} /></label>
          <label>Numri i TVSH-së<NumericInput type="digits" maxLength={50} value={input.vatNumber ?? ''} onChange={event => set('vatNumber', event.target.value)} disabled={saving} /><small>Vetëm për bizneset e regjistruara në TVSH. Vendosni numrin e certifikatës për të aktivizuar normat. Kontrolloni çmimet neto në katalog.</small></label>
          <label>Numri i regjistrimit (opsional)<NumericInput type="digits" maxLength={50} value={input.registrationNumber ?? ''} onChange={event => set('registrationNumber', event.target.value)} disabled={saving} /></label>
        </>}
        {(!onboarding || step === 1) && <>
          <label>Email i biznesit (opsional)<input type="email" maxLength={254} autoComplete="email" value={input.email ?? ''} onChange={event => set('email', event.target.value)} disabled={saving} /></label>
          <label>Telefoni (opsional)<NumericInput type="tel" maxLength={30} autoComplete="tel" value={input.phone ?? ''} onChange={event => set('phone', event.target.value)} disabled={saving} /></label>
          <label>Adresa (opsionale)<input maxLength={300} autoComplete="street-address" value={input.address ?? ''} onChange={event => set('address', event.target.value)} disabled={saving} /></label>
        </>}
        {(!onboarding || step === 2) && <label>Valuta<input value="EUR (€)" readOnly /></label>}
      </div>
      {onboarding && step === 2 && <dl className="setup-review">{[['Biznesi', input.name], ['Numri i regjistrimit', input.registrationNumber], ['Nr. TVSH', input.vatNumber], ['Email', input.email], ['Telefoni', input.phone], ['Adresa', input.address]].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value || 'Nuk është plotësuar'}</dd></div>)}</dl>}
      <div className="setup-buttons">{onboarding && step > 0 && <button type="button" className="secondary" disabled={saving} onClick={() => { setStep(value => value - 1); setError('') }}>Prapa</button>}
        <button key={onboarding ? step : 'save'} disabled={saving}>{saving ? 'Duke ruajtur…' : onboarding ? step < 2 ? 'Vazhdo' : 'Përfundo konfigurimin' : 'Ruaj të dhënat'}</button>
      </div>
      {error && <p className="message error" role="alert">{error}</p>}
      {success && !onboarding && <p className="message success" role="status">Të dhënat e biznesit u ruajtën.</p>}
    </form>
  </>
}
