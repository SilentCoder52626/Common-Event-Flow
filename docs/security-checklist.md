# Security checklist

Status of the security pass (Phase 10.2). Each item names what protects it and the test that
keeps it true. Re-check this list when adding endpoints, payment providers or logging.

## Access to data (IDOR)

| Check | How it holds | Enforced by |
|---|---|---|
| Nothing is open by accident | Endpoints need a signed-in user unless explicitly anonymous; the anonymous list is fixed in a test, so a new one is a deliberate change | `ApiSecurityTests.Only_the_listed_endpoints_are_open_to_anonymous_callers`, `Every_other_endpoint_needs_a_signed_in_user` |
| Anonymous endpoints return only public data | Published, unsuspended events; public organizer fields; event images | `PublicEventPageTests`, `OrganizerProfileServiceTests`, `EventModerationTests` |
| Admin powers stay under `/admin` | Every `/admin` route needs the Admin policy; role changes need SuperAdmin; roles are read from the database per request | `ApiSecurityTests.Admin_routes_need_the_admin_policy…`, `AuthorizationPolicyTests` |
| Personal records belong to the caller | Bookings, payments, tickets, notifications and sessions are looked up with the caller's user id; someone else's gets 404 | `MyBookingsTests`, `PaymentFlowTests`, `TicketIssuanceTests`, `InboxTests`, `SessionServiceTests` |
| Organizer records belong to the event, and the event to the organizer | Every `/organizer/events/{eventId}/…` call checks ownership (`EventAccessGuard`), and nested ids (slot, ticket type, check-in, booking, image) must belong to that event | `EventAccessTests` (all event-scoped operations), per-service tests |
| Refunds | Organizers only for their own events; the administrator path only from `/admin` | `RefundWorkflowTests` |
| Simulated payments | Off in production whatever the configuration; otherwise only the payer's own | `PaymentProviderRegistryTests`, `PaymentFlowTests` |

## Payments

| Check | How it holds | Enforced by |
|---|---|---|
| Forged callbacks and returns | eSewa data must carry a valid HMAC-SHA256 signature over the payment's fields, for our merchant | `EsewaFlowTests` (tampered, other key, other merchant, unsigned fields) |
| A callback alone is never believed | Even a valid one is confirmed with the provider's status API before anything changes | `PaymentCallbackTests.An_authentic_callback_saying_paid_is_still_not_believed_without_the_provider` |
| Replays | Duplicate callbacks are logged and have no effect | `PaymentCallbackTests.A_replayed_callback_has_no_effect…`, `PaymentRaceTests` (8 at once) |
| Wrong amount or transaction | Sent to an administrator ("needs a decision"), never confirmed | `PaymentCallbackTests.A_callback_for_the_wrong_amount…`, `EsewaFlowTests.An_answer_about_another_transaction_is_not_trusted` |

## Price tampering and overselling

| Check | How it holds | Enforced by |
|---|---|---|
| Clients cannot set prices | The booking request has no price fields; prices come from the server's records | `BookingPricingServiceTests.The_request_contract_has_no_way_to_send_a_price` |
| Lines must belong to the event | Tickets and slots of other events, hidden tickets and repeats are refused | `BookingServiceTests.Tickets_and_slots_of_other_events…` |
| No overselling under load | Atomic conditional updates and locks on SQL Server | `BookingRaceTests`, `PaymentRaceTests` (`./scripts/test-concurrency.sh`, CI job) |

## Sign-in and tokens

| Check | How it holds | Enforced by |
|---|---|---|
| Access tokens | HS256 only, signed, issuer, audience and expiry required; kept in memory in the browser, never in storage | `ApiSecurityTests.Protected_and_admin_endpoints_refuse_bad_tokens` (no token, other key, `alg: none`, expired, other audience, garbage) |
| Refresh tokens | HttpOnly, Secure, SameSite=Strict cookie limited to the auth path; hashed and rotated; reuse revokes the session | `SessionServiceTests` |
| Passwords and lockout | 10+ characters with mixed case and a digit; lockout after 5 failures; rate limits on auth endpoints | `IdentityServiceTests`, `RateLimitingTests` |
| Suspension and demotion | Take effect on the next request | `AuthorizationPolicyTests` |

## Headers

| Check | How it holds | Enforced by |
|---|---|---|
| API responses | `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, a deny-everything CSP, COOP, CORP, `Permissions-Policy`, `Cache-Control: no-store` unless the response is cacheable (event images); no `Server` header | `ApiSecurityTests.Every_response_carries_the_security_headers` |
| HTTPS | HSTS for a year (with subdomains) outside development | `ApiSecurityTests.Production_hides_the_api_docs…` |
| API docs | Served in development only (or when `Api:ExposeDocs` is set) | same test |
| Web app | CSP meta tag in production builds: only the app's own scripts, no outside fetches; form posts only to eSewa | `vite.config.ts`; zod runs without code generation (`src/lib/zodConfig.ts`). Every end-to-end journey fails on a content-policy violation (`frontend/e2e/support/fixtures.ts`) |
| Web app, server side | nginx sends the CSP taken from the built page plus `frame-ancestors 'none'`, HSTS, `nosniff`, `X-Frame-Options`, and a `Permissions-Policy` allowing only this site's camera (check-in) | `frontend/nginx/`, checked by `scripts/deploy-staging.sh` |

## Logs and errors

| Check | How it holds | Enforced by |
|---|---|---|
| No secrets in logs | Log statements record ids and outcomes; no placeholder may name a password, token, secret, signature or key, and objects are never dumped whole | `ApiSecurityTests.No_log_statement_can_write_a_password_token_secret_or_a_whole_object` (scans the source) |
| No query strings in logs | Request logs record the path only; the web host's own request lines are off | `Program.cs` logging setup |
| SQL parameters | Never logged (sensitive data logging stays off) | `AddPersistence` |
| Audit snapshots | Secrets are stripped before an audit entry is written | `AuditTrailTests` |
| Errors | Unexpected errors return a generic 500 with a trace id, never the exception | `GlobalExceptionHandlerTests` |

## Still open

- Behind a proxy, client IPs are believed only from `ReverseProxy:KnownNetworks`; production must set it to the web containers' network (see `docs/runbook.md`).
- Dependency audits run in CI on every push (`check-vulnerable-packages.sh`, `npm audit`).
