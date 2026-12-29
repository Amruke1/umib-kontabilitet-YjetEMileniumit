# Phase 9 — Security, reliability and release readiness

## Changes

- All API and health responses and HTML pages are sent with Cache-Control:
  no-store. Existing static asset cache policies are preserved. Response
  headers prevent framing, disable MIME sniffing, restrict base/object
  contexts and suppress referrers. This is not a full script CSP.
- Unexpected exceptions outside Development use generic JSON problem
  responses instead of internal exception text. Built-in server logging
  remains available for authorized operators.
- Password changes use the existing authentication rate limit as well as
  requiring the current password and CSRF token.
- Frontend error decoding handles malformed and non-JSON responses, preserves
  meaningful validation/conflict messages, validates CSRF response tokens and
  avoids displaying internal server errors. No automatic mutation retries
  are introduced: after a network failure, check whether the operation
  already succeeded before retrying.
- CI checks npm advisories and fails for high/critical severity vulnerabilities.
  Review actual advisory output instead of applying forced package updates.
- README, current scope and onboarding descriptions reflect Phases 1–8.

No schema migration, new dependency, layout redesign or configuration change
is required. The current authentication limit is in-process and based on the
server-observed IP; a proxy may cause users to share a limit. Distributed rate
limiting, proxy-specific trust configuration, a full penetration test and a
strict script CSP are outside this update. These controls reduce risk but do
not constitute a security certification. Private server logs and backups
still require access control.

## Release gate (complete in this order)

- [ ] Confirm latest main includes Phases 1–8 and this change; main is clean.
- [ ] Local dedicated PostgreSQL integration and isolated response tests pass
  (expected 80 backend tests, 0 failures, 0 skipped).
- [ ] Frontend build and lint succeed; 13 frontend tests pass. Review npm audit
  and .NET build warnings (do not ignore new warnings or advisories).
- [ ] CI checks on the pull request pass, including the new audit step.
- [ ] Ensure an authorized teammate verifies a recent restorable production
  backup on a separate database/branch. Never run integration tests or test
  reset commands against Neon production. Prior phases include migrations.
- [ ] After merge, confirm Render deploys the intended main commit and the
  runtime is healthy. Check /health and /health/ready return HTTP 200.
- [ ] On the HTTPS deployment, confirm login, logout, profile, one fictional
  demo business, role permissions, PDF and analytics CSV. Do not use real
  customer or financial information for university tests.
- [ ] Open the app in a second browser session; confirm a distinct business
  cannot read the first business's customers, products, staff or finances.
- [ ] Confirm anonymous API requests return 401; a Warehouse employee cannot
  access accounting/analytics/activity/staff or see product prices.
  Requests without CSRF must not change data.
- [ ] Confirm browser Network view shows Cache-Control: no-store and security
  headers on API success/errors. HTML pages are not cached by the app server.
- [ ] Confirm logout and account changes invalidate previous sessions;
  test failed operation feedback with the local server unavailable.
- [ ] Preserve final screenshots, application architecture/ERD, academic report,
  role demonstration and contribution history for the university submission.

## Demonstration script: fictional TechZone business (fresh, no VAT)

Use a local/demo business with zero balances. Do not reset a real database.
Use one posting date or chronological dates in an open period.

1. Administrator: create a product Laptop Demo, unique SKU, selling price
   EUR 500, minimum stock 3; add a demo supplier and customer.
2. Post purchase of 5 laptops at EUR 350 each, no VAT, total EUR 1,750.
   Inventory quantity 5; value EUR 1,750; supplier payable EUR 1,750.
3. Salesperson creates order for 1 laptop at EUR 500; reserve and deliver
   using the permitted roles. Quantity 4, inventory EUR 1,400,
   receivable EUR 500, product gross profit EUR 150.
4. Accountant registers a partial bank receipt of EUR 200. Invoice status
   is partial and receivable becomes EUR 300. Download the invoice PDF.
5. Count the physical stock as 3 and post the one-unit shortage.
   Adjustment expense EUR 350; inventory 3 units / EUR 1,050.
   Minimum-stock alert appears at or below 3 available units.
6. Open Kontabiliteti and verify journals balance. Analytics over the same
   interval shows revenue EUR 500, cost and expenses EUR 700, profit before
   tax EUR -200, margin -40%, net cash change EUR +200, posted invoices 1.
   Product profitability: net sales EUR 500, cost EUR 350, gross profit
   EUR 150, margin 30%. General stock adjustment expense is not part of
   product gross profit. Balance sheet: assets EUR 1,550 (bank 200,
   receivables 300, inventory 1,050); supplier liabilities EUR 1,750 and
   result EUR -200, assuming no other transactions.
7. Administrator opens Aktivitetet and filters by user and module.
   Download CSV and compare values to posted reports.
8. Show the same catalog as Warehouse (no price/cost), as Salesperson
   (sale price, no cost), and as Accountant (financial access).
   Try a prohibited action without changing any real data.

The example assumes no starting balances or other transactions. Reusing the
existing TechZone demo will produce different totals if it already contains
other documents. It is not a statutory accounting or VAT statement.

## Test coverage added

Two isolated HTTP pipeline tests cover generic error responses, security
headers, HTML/API cache prevention and unchanged public asset caching.
One PostgreSQL integration test exercises the real API with success, health,
401, 403 and CSRF validation failure. Five frontend tests verify validation
and domain messages, safe 5xx responses, malformed errors, JSON parsing and
CSRF token validation. The release gate must be completed on the actual
repository with its configured test database before merging.
