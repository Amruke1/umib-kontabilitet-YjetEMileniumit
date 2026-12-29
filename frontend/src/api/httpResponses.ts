// Shared, dependency-free response decoding. Used by the browser and Node tests.
export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

const unavailable = 'Shërbimi nuk është i disponueshëm. Kontrolloni gjendjen dhe provoni përsëri.'
const invalidResponse = 'Përgjigjja e shërbimit nuk është e vlefshme. Kontrolloni gjendjen dhe provoni përsëri.'

function fallback(status: number): string {
  if (status === 401) return 'Hyni në llogari për të vazhduar.'
  if (status === 403) return 'Nuk keni leje për këtë veprim.'
  if (status === 404) return 'Regjistrimi nuk ekziston më. Rifreskoni listën.'
  if (status === 429) return 'Shumë tentativa. Provoni përsëri pas një minute.'
  if (status >= 500) return unavailable
  return 'Kërkesa dështoi. Rifreskoni faqen dhe provoni përsëri.'
}

function record(value: unknown): Record<string, unknown> | undefined {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? value as Record<string, unknown> : undefined
}

export async function responseError(response: Response): Promise<ApiError> {
  // Never surface upstream/internal server error details to users.
  if (response.status >= 500) return new ApiError(response.status, fallback(response.status))
  const problem = record(await response.json().catch(() => null))
  const errors = record(problem?.errors)
  const messages = errors ? Object.values(errors).flatMap(value => Array.isArray(value)
    ? value.filter((item): item is string => typeof item === 'string' && item.trim().length > 0)
    : []) : []
  const detail = typeof problem?.detail === 'string' && problem.detail.trim() ? problem.detail : undefined
  return new ApiError(response.status, messages.length ? messages.join(' ') : detail ?? fallback(response.status))
}

export async function readJson<T>(response: Response): Promise<T> {
  try {
    return await response.json() as T
  } catch {
    throw new ApiError(502, invalidResponse)
  }
}

export async function readCsrfToken(response: Response): Promise<string> {
  const token = record(await readJson<unknown>(response))?.token
  if (typeof token !== 'string' || !token.trim())
    throw new ApiError(502, invalidResponse)
  return token
}
