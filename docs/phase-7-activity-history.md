# Phase 7 — Business activity history

## User experience

Administrators have a new **Aktivitetet** page in the existing workspace. It
shows the server-recorded time (UTC), authenticated username and user ID,
role at the time of the action, module, action and relevant record ID.
Filter by module, employee or inclusive UTC calendar dates. Newest recorded
IDs are first; each page contains up to 50 rows with cursor-based pagination.
The employee filter includes historical employees who have recorded activities.
Other roles cannot view the page or read its API.

## Scope and privacy

Records cover successful requests to create/update/delete customers, create or
update products and suppliers, create/edit/transition documents, create credit
notes, register/reverse payments, create/post/cancel stock counts, manage
accounting periods and manual journals, manage staff, update business and
account profiles, register/setup businesses, log in/out, change/recover
passwords and issue recovery codes.

For a related action such as a credit note, the recorded ID may identify the
parent document. Not every action has a numeric record ID. Historical role and
username are snapshots, not live lookups. Usernames themselves are identity
metadata and should be treated as private business information.

Only allowlisted action names, workspace identity, numeric record identifiers,
actor metadata, success status and server timestamp are stored. Passwords,
recovery codes, session tokens, request/response bodies, customer details,
product prices, IP addresses and arbitrary URLs are not logged. Failed
requests and read-only requests are outside this feature.

## Storage and reliability

The additive auth migration `20261229140000_AddActivityEvents` creates
`auth.activity_events`, workspace-scoped indexes and an append-only trigger.
The workspace ID for reads is obtained exclusively from authenticated claims.
This supports existing and newly registered businesses without changes to their
accounting ledgers or product/stock tables. No data is reconstructed before
installation.

There are no edit/delete APIs for activity rows. The trigger prevents
accidental UPDATE, DELETE and TRUNCATE, but a privileged database owner can
still administer the schema. This is a best-effort application activity history,
not a legally certified or tamper-proof audit system. The insert uses an
independent connection after a successful application operation. If recording
fails, a sanitized server error is logged; the already-committed business
operation remains successful. An interrupted request or secondary database
failure can therefore leave a gap. Successful idempotent retries are separate
activity events, not necessarily additional financial transactions.

## Endpoints

- GET /api/activity — administrator only; optional module, actorId, from,
  to and beforeId filters. Response: entries and nextBeforeId.
- GET /api/activity/actors — administrator only; actor IDs and their latest
  recorded names in the current business.

## Verification

Five added PostgreSQL integration tests cover actor/target attribution,
historical role, private payload exclusion, stock-count successes and retries,
role and workspace isolation, authentication history, cursor/date filters and
append-only protection. Expected suite size: 72 backend tests (existing 67 +
5); the existing four frontend tests remain unchanged.

Manual demo: use the separate local review database. Log in as administrator,
create a new physical count for Laptop Demo (leave quantity at its current
value, 4), save the draft, then cancel it without changing stock. Open
Aktivitetet and filter by Magazina; verify the two events and the active
employee. Switch modules and try an empty date filter. Login/logout and product
updates appear in their corresponding modules. Confirm restricted employees
cannot access the page or endpoints.

The online migration should be deployed only after all checks pass and a
recent production backup has been verified by restoring it separately.
Never run the integration tests against an online or real business database.
Rollback of the activity migration deliberately refuses to destroy history.
