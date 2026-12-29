import { useEffect, useState } from 'react'
import { apiRequest } from '../api/http'
import { roleLabels } from '../types/User'
import type { Role } from '../types/User'
import './inventory.css'

type Entry = {
  id: number
  actorId: number
  actorName: string
  actorRole: Role
  module: string
  action: string
  targetId: number | null
  statusCode: number
  occurredAt: string
}
type Page = { entries: Entry[]; nextBeforeId: number | null }
type Actor = { id: number; name: string }
type Filters = { module: string; actorId: string; from: string; to: string }
const emptyFilters: Filters = { module: '', actorId: '', from: '', to: '' }

const modules: Record<string, string> = {
  customers: 'Klientët', products: 'Produktet', suppliers: 'Furnitorët', documents: 'Blerjet dhe porositë',
  payments: 'Pagesat', inventory: 'Magazina', accounting: 'Kontabiliteti', users: 'Përdoruesit',
  business: 'Biznesi', security: 'Llogaria dhe siguria',
}
const actions: Record<string, string> = {
  create: 'Krijim', update: 'Përditësim', delete: 'Fshirje', reserve: 'Rezervim stoku',
  confirm: 'Konfirmim', post: 'Postim', cancel: 'Anulim', transition: 'Ndryshim statusi',
  'credit-note': 'Kreditnotë', reverse: 'Kundërregjistrim pagese',
  'create-count': 'Ruajtje numërimi fizik', 'post-count': 'Postim numërimi fizik', 'cancel-count': 'Anulim numërimi fizik',
  'create-period': 'Krijim periudhe', 'update-period': 'Ndryshim i statusit të periudhës',
  'post-journal': 'Postim ditari manual', 'reverse-journal': 'Kundërregjistrim ditari',
  'issue-recovery': 'Gjenerim kodi rikuperimi', 'update-profile': 'Përditësim profili',
  'change-password': 'Ndryshim fjalëkalimi', 'recover-password': 'Rikuperim fjalëkalimi',
  register: 'Regjistrim biznesi', setup: 'Konfigurim fillestar', login: 'Hyrje', logout: 'Dalje',
}
const timestamp = new Intl.DateTimeFormat('sq-XK', {
  dateStyle: 'medium', timeStyle: 'medium', timeZone: 'UTC',
})
const errorMessage = (reason: unknown) => reason instanceof Error ? reason.message : 'Historiku nuk u ngarkua.'

function activityUrl(filters: Filters, cursor?: number) {
  const query = new URLSearchParams()
  if (filters.module) query.set('module', filters.module)
  if (filters.actorId) query.set('actorId', filters.actorId)
  if (filters.from) query.set('from', filters.from)
  if (filters.to) query.set('to', filters.to)
  if (cursor !== undefined) query.set('beforeId', String(cursor))
  return '/api/activity?' + query.toString()
}

export default function Activity() {
  const [draft, setDraft] = useState<Filters>(emptyFilters)
  const [filters, setFilters] = useState<Filters>(emptyFilters)
  const [actors, setActors] = useState<Actor[]>([])
  const [rows, setRows] = useState<Entry[]>([])
  const [cursor, setCursor] = useState<number | null>(null)
  const [loading, setLoading] = useState(true)
  const [moreLoading, setMoreLoading] = useState(false)
  const [error, setError] = useState('')
  const [actorError, setActorError] = useState('')
  const [version, setVersion] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Actor[]>('/api/activity/actors', { signal: controller.signal })
      .then(data => { if (!controller.signal.aborted) { setActors(data); setActorError('') } })
      .catch(reason => { if (!controller.signal.aborted) setActorError(errorMessage(reason)) })
    return () => controller.abort()
  }, [version])

  useEffect(() => {
    const controller = new AbortController()
    apiRequest<Page>(activityUrl(filters), { signal: controller.signal })
      .then(data => { if (!controller.signal.aborted) { setRows(data.entries); setCursor(data.nextBeforeId) } })
      .catch(reason => { if (!controller.signal.aborted) setError(errorMessage(reason)) })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [filters, version])

  function apply(next: Filters) {
    setLoading(true); setError(''); setRows([]); setCursor(null); setFilters({ ...next }); setVersion(v => v + 1)
  }

  async function more() {
    if (cursor === null || loading || moreLoading) return
    setMoreLoading(true); setError('')
    try {
      const data = await apiRequest<Page>(activityUrl(filters, cursor))
      setRows(old => [...old, ...data.entries]); setCursor(data.nextBeforeId)
    } catch (reason) { setError(errorMessage(reason)) }
    finally { setMoreLoading(false) }
  }

  return <>
    <div className="page-heading">
      <div><h1>Historiku i aktiviteteve</h1><p>Veprimet e suksesshme të përdoruesve në biznesin tuaj.</p></div>
    </div>
    <section className="panel inventory-document">
      <form className="inventory-form" onSubmit={event => { event.preventDefault(); if (!moreLoading) apply(draft) }}>
        <fieldset disabled={loading || moreLoading}>
          <div className="inventory-fields">
            <label>Moduli<select value={draft.module} onChange={event => setDraft(old => ({ ...old, module: event.target.value }))}>
              <option value="">Të gjitha modulet</option>
              {Object.entries(modules).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
            </select></label>
            <label>Përdoruesi<select value={draft.actorId} onChange={event => setDraft(old => ({ ...old, actorId: event.target.value }))}>
              <option value="">Të gjithë përdoruesit</option>
              {actors.map(actor => <option key={actor.id} value={actor.id}>{actor.name} (#{actor.id})</option>)}
            </select></label>
            <label>Nga data (UTC)<input type="date" value={draft.from} max={draft.to || undefined} onChange={event => setDraft(old => ({ ...old, from: event.target.value }))} /></label>
            <label>Deri më (UTC)<input type="date" value={draft.to} min={draft.from || undefined} onChange={event => setDraft(old => ({ ...old, to: event.target.value }))} /></label>
          </div>
          <div className="inventory-actions">
            <button type="submit">Filtro</button>
            <button type="button" className="secondary" onClick={() => { setDraft(emptyFilters); apply(emptyFilters) }}>Pastro filtrat</button>
            <button type="button" className="secondary" onClick={() => apply(filters)}>Rifresko</button>
          </div>
        </fieldset>
      </form>
      {actorError && <p className="message error" role="alert">Filtri i përdoruesve: {actorError}</p>}
      {error && <p className="message error" role="alert">{error}</p>}
      {loading ? <p role="status">Duke ngarkuar historikun…</p> : rows.length === 0 && !error ? <p className="empty">Nuk ka aktivitete për filtrat e zgjedhur.</p> : rows.length > 0 && <>
        <p className="muted">{rows.length} aktivitete të ngarkuara · Koha në UTC</p>
        <div className="table-scroll" tabIndex={0} role="region" aria-label="Historiku i aktiviteteve">
          <table>
            <thead><tr><th>Data dhe ora</th><th>Përdoruesi</th><th>Roli</th><th>Moduli</th><th>Veprimi</th><th>Regjistrimi</th></tr></thead>
            <tbody>{rows.map(row => <tr key={row.id}>
              <td><time dateTime={row.occurredAt}>{timestamp.format(new Date(row.occurredAt))}</time></td>
              <td>{row.actorName} <small className="muted">#{row.actorId}</small></td>
              <td>{roleLabels[row.actorRole] ?? row.actorRole}</td>
              <td>{modules[row.module] ?? row.module}</td><td>{actions[row.action] ?? row.action}</td>
              <td>{row.targetId === null ? '—' : '#' + row.targetId}</td>
            </tr>)}</tbody>
          </table>
        </div>
        {cursor !== null && <button type="button" className="secondary inventory-more" disabled={moreLoading} onClick={() => void more()}>{moreLoading ? 'Duke ngarkuar…' : 'Shfaq më shumë'}</button>}
      </>}
      <p className="muted" style={{ marginTop: 16 }}>Historiku fillon me aktivizimin e modulit. Riprovimet e suksesshme mund të shfaqen si veprime të veçanta.</p>
    </section>
  </>
}
