import assert from 'node:assert/strict'
import { test } from 'node:test'
import { analyticsCsvCell, barGeometry, calendarMonths, chartRange } from '../src/analyticsMath.ts'

test('mixed positive and negative chart bars share one correct zero baseline', () => {
  const range = chartRange([-25, 75, 0])
  assert.equal(range.zero, 25)
  assert.deepEqual(barGeometry(-25, range), { bottom: 0, height: 25 })
  assert.deepEqual(barGeometry(75, range), { bottom: 25, height: 75 })
  assert.deepEqual(barGeometry(0, range), { bottom: 25, height: 0 })
})

test('one-sided and empty charts preserve sign and avoid zero division', () => {
  const positive = chartRange([100, 50])
  assert.equal(positive.zero, 0)
  assert.deepEqual(barGeometry(50, positive), { bottom: 0, height: 50 })
  const negative = chartRange([-100, -50])
  assert.equal(negative.zero, 100)
  assert.deepEqual(barGeometry(-50, negative), { bottom: 50, height: 50 })
  assert.deepEqual(barGeometry(0, chartRange([0, 0])), { bottom: 0, height: 0 })
})

test('calendar month limit counts partial months and crosses year boundaries', () => {
  assert.equal(calendarMonths('2026-01-31', '2026-02-01'), 2)
  assert.equal(calendarMonths('2025-01-01', '2026-12-31'), 24)
  assert.equal(calendarMonths('2025-01-01', '2027-01-01'), 25)
  assert.equal(calendarMonths('2026-12-01', '2026-12-29'), 1)
})

test('analytics CSV escapes spreadsheet formulas and keeps signed numeric values', () => {
  for (const value of ['=SUM(A1:A2)', '  +1', '\tHello', '\u0001@SUM(A1)', '-unsafe'])
    assert.ok(analyticsCsvCell(value).startsWith('"\''))
  assert.equal(analyticsCsvCell('Laptop "Demo"'), '"Laptop ""Demo"""')
  assert.equal(analyticsCsvCell(-125.5), '-125.5')
  assert.equal(analyticsCsvCell(null), '')
  assert.equal(analyticsCsvCell(''), '""')
})
