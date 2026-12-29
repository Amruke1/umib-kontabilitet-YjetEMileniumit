# Phase 8 — Advanced business analytics

## User experience

The existing Albanian workspace adds **Analitika**, available to Administrator
and Accountant. The default report is year-to-date. Choose an inclusive date
interval of up to 24 calendar months, change the product ranking by net sales,
net quantity or gross profit, or use this-year/this-month shortcuts.

- Six KPIs: revenue, combined cost/expenses, profit before tax, profit margin,
  net cash movement, original posted sales invoice count.
- Monthly charts with signed values and a zero baseline, exact-value tables,
  and zero-filled calendar months.
- Top five product visualization and up to twenty ranked product rows,
  including sold, returned and net quantities, net sales, cost, gross profit
  and gross margin.
- CSV export includes report dates, totals, monthly values, selected ranking
  rows and reconciliation information. Product text is formula-escaped.

## Accounting definitions

All financial indicators are based on sealed journals falling within the
requested dates. Revenue, cost (5000) and other expenses use the same
account categories and signs as the financial reports. Profit is before tax;
margin is undefined if revenue is zero or negative. Invoice count covers
original posted sales only, not drafts, payments, or credit notes.

Cash is net change in accounts 1000 and 1010. Internal transfers cancel;
payments, refunds and reversing entries affect their own journal dates.
It is neither closing cash balance nor operating cash flow.

Product statistics use immutable sales document lines and credit note lines,
joined to their sealed journals. Net sales exclude VAT. Original product cost
is the value of the original stock movement, not current average cost or list
price. Credit notes subtract their stored net, quantity and cost on their own
posting dates, so a return-only period may be negative. Product labels use
the current catalogue; grouping uses the stable product ID.

Product gross profit excludes general expenses, so it is not business net
profit; product margins are undefined when net sales are nonpositive. If a
legacy sale lacks exactly one matching historical stock movement, its
affected product cost, profit and margin are null, not guessed or presented
as zero. The report flags incomplete cost attribution across all products.
Returns use their stored historical cost. Product totals include all matching
products, not just the top 20. Difference fields compare all-product net
sales to account 4000 and net cost to account 5000. A nonzero difference or
missing cost requires investigation; it is not corrected automatically.
Currencies are EUR. This is analytical reporting, not forecasting.

## API and safety

GET /api/analytics?from=YYYY-MM-DD&to=YYYY-MM-DD&sort=revenue

Sort values: revenue (default), quantity, profit; unknown profit ranks last.
The endpoint uses the existing workspace-scoped SQL helper and a single
repeatable-read snapshot for all queries. Finance roles only; no request
parameter can select another workspace. The response is read-only and
non-cacheable. Date inputs are validated and the ranking is capped at 20
rows. No new schema, dependencies, database migrations or changes to prior
workflows. There is no precomputed cache or large-dataset benchmark yet.

## Verification

Five new PostgreSQL integration tests verify:
1. historical prices/costs, VAT exclusion, draft exclusion, dated returns,
   payment reversal, zero-filled month, ranking criteria, reconciliation with
   existing financial reports;
2. invalid filters, 24-month limit, empty workspace and finance permissions;
3. separate business data with overlapping IDs;
4. null and warning when an original cost movement is missing;
5. top-20 ranking with totals across all 21 products.

Four new dependency-free Node tests verify signed chart geometry, all-zero
values, calendar month limits and CSV formula escaping.

Expected suite: 77 backend tests (72 + 5), 8 frontend tests (4 + 4).
Only the four new dependency-free frontend tests have been run in the
preparation environment. Full runtime validation must run locally against
mini_erp_tests, never a production or demonstration database.

Manual test in the local review business: open Analitika as an administrator
or accountant, set current dates, check the summary against Kontabiliteti >
Raportet financiare for the same dates. If no sale exists, use a legitimate
demo sale of one unit of Laptop Demo with price EUR 500 and historical cost
EUR 350, then post using the existing workflow. Product net revenue should
be EUR 500, cost EUR 350, gross profit EUR 150 (assuming no earlier sales or
returns in the selected interval). Earlier stock count expenses can affect
overall business profit; do not confuse it with product gross profit.
Test changing ranking, date filters, CSV download and staff access.
