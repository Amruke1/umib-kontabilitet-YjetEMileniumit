import assert from 'node:assert/strict'
import { test } from 'node:test'
import { ApiError, readCsrfToken, readJson, responseError } from '../src/api/httpResponses.ts'

test('validation responses retain field messages, ignoring malformed values', async () => {
  const result = await responseError(Response.json({ errors: {
    name: ['Shkruani emrin.', 7, ''], price: ['Çmimi është i pavlefshëm.'], broken: null,
  } }, { status: 400 }))
  assert.ok(result instanceof ApiError)
  assert.equal(result.status, 400)
  assert.equal(result.message, 'Shkruani emrin. Çmimi është i pavlefshëm.')
})

test('domain conflicts retain their meaningful message and status', async () => {
  const error = await responseError(Response.json({ detail: 'Periudha është e mbyllur.' }, { status: 409 }))
  assert.equal(error.status, 409)
  assert.equal(error.message, 'Periudha është e mbyllur.')
})

test('server failures never expose upstream exception details', async () => {
  const message = 'PRIVATE SQL CONNECTION INFORMATION'
  for (const response of [
    Response.json({ detail: message, errors: { database: [message] } }, { status: 500 }),
    new Response('<html>Gateway error</html>', { status: 502 }),
    new Response('', { status: 503 }),
  ]) {
    const error = await responseError(response)
    assert.ok(error.status >= 500)
    assert.match(error.message, /Shërbimi nuk është i disponueshëm/)
    assert.doesNotMatch(error.message, /PRIVATE|Gateway/)
  }
})

test('malformed client errors retain safe status-specific fallbacks', async () => {
  for (const [status, text] of [[401, 'Hyni'], [403, 'Nuk keni leje'], [404, 'Regjistrimi'], [429, 'Shumë tentativa']]) {
    const error = await responseError(new Response('<html>Invalid response</html>', { status }))
    assert.equal(error.status, status)
    assert.ok(error.message.startsWith(text))
  }
  const error = await responseError(Response.json({ detail: { unexpected: true } }, { status: 400 }))
  assert.match(error.message, /Kërkesa dështoi/)
})

test('invalid successful responses and missing CSRF tokens fail safely', async () => {
  assert.deepEqual(await readJson(Response.json({ id: 1 })), { id: 1 })
  assert.equal(await readCsrfToken(Response.json({ token: 'valid-token' })), 'valid-token')
  await assert.rejects(readJson(new Response('<html>Login page</html>')), { name: 'ApiError', status: 502 })
  for (const body of [{}, { token: 123 }, { token: '   ' }, null]) {
    await assert.rejects(readCsrfToken(Response.json(body)), { name: 'ApiError', status: 502 })
  }
})
