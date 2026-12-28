import { useEffect, useState } from 'react'
import { apiRequest } from '../api/http'

type Period = {
  id: number
  start: string
  end: string
  closed: boolean
}

type Account = {
  code: string
  name: string
  category: string
}

type Movement = {
  id: number
  journalId: number
  date: string
  description: string
  source: string
  debit: number
  credit: number
  balance: number
}

type LedgerResult = {
  account: Account
  from: string
  to: string
  openingBalance: number
  closingBalance: number
  totalDebit: number
  totalCredit: number
  entries: Movement[]
}

const money = new Intl.NumberFormat('sq-XK', {
  style: 'currency',
  currency: 'EUR',
})

const today = () => new Date().toLocaleDateString('sv-SE')

const errorMessage = (reason: unknown) =>
  reason instanceof Error
    ? reason.message
    : 'Veprimi dështoi.'

const json = (method: string, value: unknown) => ({
  method,
  headers: {
    'Content-Type': 'application/json',
  },
  body: JSON.stringify(value),
})

const balanceLabel = (n: number) =>
  `${money.format(Math.abs(n))}${n > 0 ? ' D' : n < 0 ? ' K' : ''}`

export function PeriodManagement() {
  const [periods, setPeriods] = useState<Period[] | null>(null)
  const [start, setStart] = useState(
    () => `${today().slice(0, 7)}-01`
  )
  const [end, setEnd] = useState(today)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')

  useEffect(() => {
    const controller = new AbortController()

    apiRequest<Period[]>('/api/accounting/periods', {
      signal: controller.signal,
    })
      .then(data => {
        if (!controller.signal.aborted) {
          setPeriods(data)
        }
      })
      .catch(reason => {
        if (!controller.signal.aborted) {
          setError(errorMessage(reason))
        }
      })

    return () => controller.abort()
  }, [])

  async function mutate(
    path: string,
    method: string,
    body: unknown
  ) {
    if (busy) return

    setBusy(true)
    setMessage('')
    setError('')

    try {
      await apiRequest<Period>(
        path,
        json(method, body)
      )

      setMessage('Periudha u ruajt.')

      setPeriods(
        await apiRequest<Period[]>('/api/accounting/periods')
      )
    } catch (reason) {
      setError(errorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section
      className="panel inventory-document"
      style={{ marginTop: 16 }}
    >
      <h2>Periudhat kontabël</h2>

      <p>
        Periudhat e mbyllura nuk lejojnë postime të reja
        financiare. Datat jashtë periudhave të mbyllura
        mbeten të hapura. Mbyllja nuk transferon
        automatikisht fitimin.
      </p>

      <form
        onSubmit={e => {
          e.preventDefault()

          if (start && end && start <= end) {
            void mutate(
              '/api/accounting/periods',
              'POST',
              { start, end }
            )
          }
        }}
      >
        <div className="inventory-fields">
          <label>
            Nga
            <input
              type="date"
              required
              value={start}
              disabled={busy}
              onChange={e => setStart(e.target.value)}
            />
          </label>

          <label>
            Deri
            <input
              type="date"
              required
              min={start}
              value={end}
              disabled={busy}
              onChange={e => setEnd(e.target.value)}
            />
          </label>
        </div>

        <div className="inventory-actions">
          <button
            disabled={
              busy ||
              !start ||
              !end ||
              start > end
            }
          >
            Krijo periudhën
          </button>
        </div>
      </form>

      {message && (
        <p className="message success" role="status">
          {message}
        </p>
      )}

      {error && (
        <p className="message error" role="alert">
          {error}
        </p>
      )}

      {!periods ? (
        !error && <p role="status">Duke ngarkuar…</p>
      ) : periods.length === 0 ? (
        <p className="empty">
          Nuk ka periudha të regjistruara.
        </p>
      ) : (
        <div
          className="table-scroll"
          tabIndex={0}
          role="region"
          aria-label="Periudhat kontabël"
        >
          <table>
            <thead>
              <tr>
                <th>ID</th>
                <th>Nga</th>
                <th>Deri</th>
                <th>Statusi</th>
                <th>Veprimet</th>
              </tr>
            </thead>

            <tbody>
              {periods.map(p => (
                <tr key={p.id}>
                  <td>{p.id}</td>
                  <td>{p.start}</td>
                  <td>{p.end}</td>

                  <td>
                    {p.closed ? 'Mbyllur' : 'Hapur'}
                  </td>

                  <td>
                    <button
                      className="secondary"
                      type="button"
                      disabled={busy}
                      onClick={() => {
                        const confirmed = window.confirm(
                          p.closed
                            ? 'Të rihapet periudha? Postimet financiare do të lejohen.'
                            : 'Të mbyllet periudha? Postimet e reja financiare në këtë interval do të bllokohen.'
                        )

                        if (confirmed) {
                          void mutate(
                            `/api/accounting/periods/${p.id}/state`,
                            'PUT',
                            { closed: !p.closed }
                          )
                        }
                      }}
                    >
                      {p.closed ? 'Rihap' : 'Mbyll'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

// Escape user-controlled cells so spreadsheet
// programs do not execute formulas.
function csvText(value: string) {
  let index = 0

  while (
    index < value.length &&
    (
      value.charCodeAt(index) <= 31 ||
      /\s/.test(value.charAt(index))
    )
  ) {
    index++
  }

  const formula =
    index < value.length &&
    '=+-@'.includes(value.charAt(index))

  const startsWithControl =
    ['\t', '\r', '\n'].includes(value.charAt(0))

  const safe =
    formula || startsWithControl
      ? `'${value}`
      : value

  return `"${safe.replaceAll('"', '""')}"`
}

function downloadLedger(data: LedgerResult) {
  const number = (n: number) => n.toFixed(2)

  const header = [
    'Data',
    'Ditari',
    'Kodi',
    'Llogaria',
    'Pershkrimi',
    'Burimi',
    'Debit EUR',
    'Kredit EUR',
    'Saldo D-K EUR',
  ]
    .map(csvText)
    .join(',')

  const prefix = [
    csvText(data.account.code),
    csvText(data.account.name),
  ]

  const opening = [
    data.from,
    '',
    ...prefix,
    csvText('Saldo fillestare'),
    '',
    '',
    '',
    number(data.openingBalance),
  ].join(',')

  const closing = [
    data.to,
    '',
    ...prefix,
    csvText('Saldo perfundimtare'),
    '',
    number(data.totalDebit),
    number(data.totalCredit),
    number(data.closingBalance),
  ].join(',')

  const rows = data.entries.map(l =>
    [
      l.date,
      l.journalId,
      ...prefix,
      csvText(l.description),
      csvText(l.source),
      number(l.debit),
      number(l.credit),
      number(l.balance),
    ].join(',')
  )

  const blob = new Blob(
    [
      '\uFEFF',
      [header, opening, ...rows, closing].join('\r\n'),
    ],
    {
      type: 'text/csv;charset=utf-8',
    }
  )

  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')

  link.href = url
  link.download =
    `kartela-${data.account.code}-${data.from}-${data.to}.csv`

  document.body.appendChild(link)
  link.click()
  link.remove()

  setTimeout(
    () => URL.revokeObjectURL(url),
    1000
  )
}

export function Ledger() {
  const [accounts, setAccounts] = useState<Account[]>([])
  const [code, setCode] = useState('1010')

  const [from, setFrom] = useState(
    () => `${today().slice(0, 4)}-01-01`
  )

  const [to, setTo] = useState(today)

  const [result, setResult] =
    useState<LedgerResult | null>(null)

  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    const controller = new AbortController()

    apiRequest<{ accounts: Account[] }>(
      '/api/accounting/trial-balance',
      {
        signal: controller.signal,
      }
    )
      .then(data => {
        if (!controller.signal.aborted) {
          setAccounts(data.accounts)
        }
      })
      .catch(reason => {
        if (!controller.signal.aborted) {
          setError(errorMessage(reason))
        }
      })

    return () => controller.abort()
  }, [])

  async function load() {
    if (
      !code ||
      !from ||
      !to ||
      from > to ||
      busy
    ) {
      return
    }

    setBusy(true)
    setError('')
    setResult(null)

    try {
      setResult(
        await apiRequest<LedgerResult>(
          `/api/accounting/ledger?${new URLSearchParams({
            code,
            from,
            to,
          })}`
        )
      )
    } catch (reason) {
      setError(errorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section
      className="panel inventory-document"
      style={{ marginTop: 16 }}
    >
      <h2>Libri kryesor — Kartela e llogarisë</h2>

      <p>
        Saldo fillestare para datës së parë;
        lëvizjet e postuara brenda intervalit;
        saldo rrjedhëse dhe përfundimtare.
        D = debit, K = kredit.
      </p>

      <form
        onSubmit={e => {
          e.preventDefault()
          void load()
        }}
      >
        <div className="inventory-fields">
          <label>
            Llogaria

            <select
              value={code}
              disabled={busy}
              onChange={e => {
                setCode(e.target.value)
                setResult(null)
              }}
            >
              {accounts.map(a => (
                <option
                  key={a.code}
                  value={a.code}
                >
                  {a.code} – {a.name}
                </option>
              ))}
            </select>
          </label>

          <label>
            Nga

            <input
              type="date"
              required
              disabled={busy}
              value={from}
              onChange={e => {
                setFrom(e.target.value)
                setResult(null)
              }}
            />
          </label>

          <label>
            Deri

            <input
              type="date"
              required
              min={from}
              disabled={busy}
              value={to}
              onChange={e => {
                setTo(e.target.value)
                setResult(null)
              }}
            />
          </label>
        </div>

        <div className="inventory-actions">
          <button
            disabled={
              busy ||
              !accounts.length ||
              !from ||
              !to ||
              from > to
            }
          >
            {busy
              ? 'Duke ngarkuar…'
              : 'Shfaq kartelën'}
          </button>

          <button
            type="button"
            className="secondary"
            disabled={!result || busy}
            onClick={() => {
              if (result) {
                downloadLedger(result)
              }
            }}
          >
            Eksporto CSV
          </button>
        </div>
      </form>

      {error && (
        <p className="message error" role="alert">
          {error}
        </p>
      )}

      {result && (
        <>
          <h3>
            {result.account.code} – {result.account.name}
          </h3>

          <p>
            {result.from} – {result.to}
          </p>

          <div className="stats-grid">
            {[
              [
                'Saldo fillestare',
                balanceLabel(result.openingBalance),
              ],
              [
                'Lëvizje debit',
                money.format(result.totalDebit),
              ],
              [
                'Lëvizje kredit',
                money.format(result.totalCredit),
              ],
              [
                'Saldo përfundimtare',
                balanceLabel(result.closingBalance),
              ],
            ].map(([label, value]) => (
              <article
                key={label}
                className="stat-card"
              >
                <p>{label}</p>
                <strong>{value}</strong>
              </article>
            ))}
          </div>

          <div
            className="table-scroll"
            tabIndex={0}
            role="region"
            aria-label="Kartela e llogarisë"
          >
            <table>
              <thead>
                <tr>
                  <th>Data</th>
                  <th>Ditari</th>
                  <th>Përshkrimi</th>
                  <th>Debit</th>
                  <th>Kredit</th>
                  <th>Saldo</th>
                </tr>
              </thead>

              <tbody>
                {result.entries.map(l => (
                  <tr key={l.id}>
                    <td>{l.date}</td>
                    <td>#{l.journalId}</td>
                    <td>{l.description}</td>

                    <td>
                      {money.format(l.debit)}
                    </td>

                    <td>
                      {money.format(l.credit)}
                    </td>

                    <td>
                      {balanceLabel(l.balance)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {result.entries.length === 0 && (
            <p className="empty">
              Nuk ka lëvizje në intervalin e zgjedhur.
            </p>
          )}

          <p className="muted">
            CSV me UTF-8; në Excel zgjidhni presjen
            si ndarës nëse kolonat nuk ndahen
            automatikisht. Saldo pozitive = debit,
            negative = kredit.
          </p>
        </>
      )}
    </section>
  )
}
