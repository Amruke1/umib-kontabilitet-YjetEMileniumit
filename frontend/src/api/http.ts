import { ApiError, readCsrfToken, readJson, responseError } from './httpResponses'
export { ApiError } from './httpResponses'

export const apiUrl = (import.meta.env.VITE_API_URL?.trim() || '').replace(/\/$/, '')

async function send(path: string, init: RequestInit): Promise<Response> {
  try {
    return await fetch(`${apiUrl}${path}`, { ...init, credentials: 'include', cache: 'no-store', signal: init.signal ?? AbortSignal.timeout(20000) })
  } catch {
    throw new ApiError(0, 'Nuk mund të lidhemi me shërbimin. Kontrolloni lidhjen dhe provoni përsëri.')
  }
}

async function reject(response: Response, path: string): Promise<never> {
  if (response.status === 401 && !['/api/auth/login', '/api/auth/setup'].includes(path)) {
    window.dispatchEvent(new Event('mini-erp-session-expired'))
  }
  throw await responseError(response)
}

export async function apiRequest<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  const method = (init.method ?? 'GET').toUpperCase()
  if (!['GET', 'HEAD', 'OPTIONS'].includes(method)) {
    const csrf = await send('/api/auth/csrf', {})
    if (!csrf.ok) return reject(csrf, path)
    headers.set('X-CSRF-TOKEN', await readCsrfToken(csrf))
  }
  const response = await send(path, { ...init, headers })
  if (!response.ok) return reject(response, path)
  return response.status === 204 ? undefined as T : readJson<T>(response)
}
