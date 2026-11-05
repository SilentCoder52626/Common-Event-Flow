# CommonEventFlow --- Dynamic Booking System

## Full Project Requirements Document (PRD)

**Document version:** 1.1\
**Status:** Baseline requirements --- technology stack confirmed\
**Product type:** Multi-organizer event discovery, ticketing, slot
reservation, payment and check-in platform\
**Primary region for initial launch:** Nepal, with an architecture that
can support other countries and currencies\
**Client applications:** Responsive web application (React) and backend
API (.NET 8 with FastEndpoints, SQL Server and ASP.NET Core Identity)\

------------------------------------------------------------------------

## 1. Executive Summary

CommonEventFlow is a dynamic booking platform where any registered user can
create and manage events, while other users can discover those events
and reserve tickets or time slots. The platform supports multiple event
types and booking models through configurable event and inventory rules
rather than separate applications for conferences, workshops, webinars,
appointments or similar use cases.

The system supports:

-   Ticket-based booking, such as Early Bird, General, VIP and Student
    tickets.
-   Slot-based booking, such as workshop sessions, appointment times or
    limited-capacity time slots.
-   A combined model in which an event can offer both ticket categories
    and scheduled sessions/slots.
-   Both event-wide capacity and individual ticket/slot capacity limits.
-   Free bookings, simulated payments for development/testing, and real
    payment-provider integrations.
-   Self-service organizer capabilities for every registered user. Admin
    moderation and platform controls remain available.
-   Digital booking confirmations, attendee tickets, QR-based check-in,
    notifications, reporting and operational administration.

The backend is the source of truth for inventory, booking state, payment
state and access permissions. Inventory allocation must remain correct
under concurrent requests, retries, payment delays and service failures.

## 2. Product Vision and Goals

### 2.1 Vision

Provide a reusable booking engine that allows individuals, communities,
businesses and organizations to publish events and accept reliable
online reservations without needing a custom booking system.

### 2.2 Business goals

1.  Allow a registered user to publish and manage an event with minimal
    friction.
2.  Allow visitors to discover public events and understand availability
    and booking conditions.
3.  Support ticket and slot booking without hardcoding a particular
    event category.
4.  Prevent overselling and duplicate reservations.
5.  Provide secure payment processing with traceable transactions.
6.  Give organizers useful attendee, sales, revenue and check-in
    information.
7.  Give administrators the tools to operate, moderate and protect the
    platform.
8.  Build a maintainable foundation for future capabilities such as
    recurring events, assigned seating, memberships and multiple
    currencies.

### 2.3 Success measures

The product should be measurable using metrics such as:

-   Published events and active organizers.
-   Event-detail-to-booking conversion rate.
-   Successful booking and payment rate.
-   Inventory oversell incidents (target: zero).
-   Duplicate payment or duplicate ticket incidents (target: zero).
-   Booking confirmation latency.
-   Payment callback processing latency.
-   Check-in success and duplicate check-in rates.
-   Cancellation, refund and payment-failure rates.
-   API availability, error rate and background-job failure rate.

## 3. Scope

### 3.1 In scope

-   Account registration, authentication and profile management.
-   Organizer capabilities available to any registered user.
-   Event creation, editing, publishing, unpublishing and cancellation.
-   Event categories, locations, online meeting details and event
    schedules.
-   Ticket types and time-slot inventory.
-   Combined ticket-and-slot event configuration.
-   Event-wide and per-ticket/per-slot capacity controls.
-   Public event discovery, search, filtering and event pages.
-   Booking, reservation expiry, confirmation and cancellation.
-   Free, simulated and real payment flows.
-   Payment reconciliation, refunds and transaction records.
-   Digital tickets, QR codes and attendee check-in.
-   Email and in-app notifications, with optional SMS integration.
-   Organizer dashboard and reports.
-   Platform administrator dashboard and moderation.
-   Audit logging, security, privacy and operational monitoring.
-   API documentation, automated tests, deployment and support tooling.

### 3.2 Out of scope for the initial production baseline

These may be introduced as separately approved product increments:

-   Native iOS and Android applications.
-   Blockchain-based tickets.
-   Resale or transfer marketplace.
-   Assigned seat maps and interactive venue seating.
-   Subscription or membership billing.
-   Complex multi-vendor settlement and organizer payouts.
-   Advanced dynamic pricing driven by demand or machine learning.
-   International tax calculation and automated tax filing.
-   Offline-first check-in synchronization across multiple devices.

The architecture should avoid blocking these capabilities, but they are
not mandatory for the first complete release.

## 4. Users, Roles and Permissions

### 4.1 Visitor

A visitor is not authenticated.

Can: - View public event listings and public event details. - Search and
filter events. - View organizer public profiles. - View ticket/slot
availability and booking rules. - Register or sign in.

Cannot: - Create events. - Make a booking unless the product explicitly
enables guest checkout in a later release. - View private attendee or
organizer information.

### 4.2 Registered user / attendee

Every registered user can act as an attendee and can also create events.

Can: - Manage their own profile and account security. - Browse and book
available events. - View their own bookings, tickets, payment records
and notifications. - Download or display their own tickets. - Request
cancellation where permitted. - Submit required attendee details. -
Create and manage events they own. - View attendee information only for
events they are authorized to organize.

### 4.3 Event organizer

There is no separate account type or organizer application process in
the selected baseline. Any registered user can create an event and
becomes its organizer/owner for that event.

Can: - Create, edit, preview, publish and cancel their own events. -
Configure ticket types, slots, capacity, pricing and booking rules. -
View bookings and attendee lists for their own events. - Check in
attendees for their own events. - View event-specific sales, payment and
attendance reports. - Issue permitted cancellations and refunds, subject
to payment-provider capabilities and platform policy. - Invite event
staff in a future increment, subject to permission controls.

Cannot: - Manage events owned by another organizer unless explicitly
granted access. - Change platform-wide settings. - Access payment
credentials or sensitive payment data. - Modify payment-provider
callback results or mark real payments successful without verified
provider evidence.

### 4.4 Platform administrator

Can: - Manage users and platform-level roles. - View, suspend or remove
events that violate platform policy. - Manage event categories, platform
configuration and supported payment providers. - Review bookings,
payment records, refunds and operational exceptions. - Manage reported
content and user complaints. - View platform-wide reports and audit
records. - Suspend organizer privileges or user accounts where policy
permits. - Configure notification templates and system-wide booking
limits.

Administrative actions must be authorized, auditable and reason-coded
where appropriate.

### 4.5 Event staff / check-in operator (future-ready)

The permission model should allow an organizer to grant limited access
to staff, for example: - View attendee list. - Scan and validate
tickets. - Check in attendees. - View limited event information.

Staff must not automatically receive access to financial reports,
payment settings or event ownership controls.

### 4.6 Authorization principles

-   Enforce authorization on the server for every protected operation.
-   Use resource-based authorization for event ownership and event staff
    permissions.
-   A user must not access another user's booking by changing an
    identifier.
-   Public event data and private attendee data must be separated.
-   Administrative privileges must not be inferred from client-supplied
    role values.
-   Record sensitive administrative and organizer actions in the audit
    log.

## 5. Core Product Concepts and Booking Models

### 5.1 Event

An event is the main published activity that users can discover and
book. It contains descriptive information, organizer ownership,
date/time information, venue or online details, booking configuration
and one or more inventory options.

Suggested event types: - Conference. - Workshop. - Seminar. - Webinar. -
Training. - Appointment or consultation event. - Community or social
event. - Other/custom.

Event type is descriptive metadata. It must not dictate a hardcoded
booking workflow.

### 5.2 Ticket-based booking

An event can offer one or more ticket types. Examples:

  Ticket type         Price   Quantity
  ------------- ----------- ----------
  Early Bird        NPR 500         50
  General         NPR 1,000        150
  VIP             NPR 2,500         30
  Student           NPR 300         70

Each ticket type may define: - Name and description. - Price and
currency. - Total quantity allocated. - Sale start and end. - Minimum
and maximum quantity per booking. - Whether the ticket is visible,
active or hidden. - Eligibility or access conditions. - Whether attendee
details are required. - Whether the ticket is complimentary. - Optional
sales code or coupon eligibility.

### 5.3 Slot-based booking

An event can expose one or more bookable slots. Examples include
workshop time slots, appointment windows or multiple webinar sessions.

A slot may define: - Name or label. - Start and end date/time. -
Capacity. - Price, if applicable. - Booking open and close times. -
Minimum and maximum reservations. - Active/disabled status. - Optional
location, room, host or meeting link. - Slot-specific attendee
requirements.

A slot must have a valid time range and must belong to its event. The
system must define whether a booking consumes one slot place per
attendee or a quantity of places.

### 5.4 Combined ticket and slot booking

The platform must support both booking dimensions.

Examples: - A conference attendee selects a General ticket and then
chooses one workshop session. - A paid workshop offers VIP and Standard
ticket classes for each scheduled session. - A webinar offers free
registration for one of several session times.

The event configuration must explicitly define the booking flow and
inventory relationship. A ticket and slot must not accidentally consume
capacity twice or bypass either limit.

For a combined booking, the system must validate: 1. The selected ticket
is active and on sale. 2. The selected slot belongs to the event and is
bookable. 3. Ticket-level availability is sufficient. 4. Slot-level
availability is sufficient. 5. Event-wide capacity is sufficient. 6.
Per-order and per-user limits are satisfied. 7. The selected combination
is allowed by the event configuration.

The booking record must preserve the selected ticket and slot so that
later changes to event configuration do not rewrite historical bookings.

### 5.5 Capacity model

The selected requirement is to support both total event capacity and
individual ticket/slot capacity.

-   **Event capacity:** maximum number of attendees or reservations the
    event can accommodate.
-   **Ticket capacity:** maximum quantity that can be sold for a
    particular ticket type.
-   **Slot capacity:** maximum quantity that can be booked for a
    particular slot.
-   **Combined inventory:** when a booking consumes both a ticket and a
    slot, it must reserve capacity in both relevant inventories as one
    atomic operation.

Rules: - The sum of allocated ticket quantities should not exceed event
capacity where ticket allocations are defined as exclusive event
inventory. - Slot allocations must follow an explicitly configured
capacity policy. If slots partition the event's total capacity, their
combined allocations must not exceed event capacity. If slots represent
alternative sessions with independent attendance, the event must state
that capacity is per session. - The same attendee must not be counted
twice against event-wide capacity for a single booking unless the
booking quantity represents multiple attendees. - Reserved inventory
must count against availability until the reservation expires or is
released. - Confirmed inventory remains consumed until the booking is
cancelled and the inventory release policy is applied. - Capacity
reductions must not silently invalidate confirmed bookings. The system
must block unsafe reductions or require an explicit resolution workflow.

## 6. Functional Requirements

Priority labels: - **P0:** required for the core production baseline. -
**P1:** important; may follow the first release but should be included
in the product plan. - **P2:** optional or advanced enhancement.

### 6.1 Account and identity management

**FR-ACC-01 (P0):** A visitor can register using the required identity
fields, such as name, email and password.

**FR-ACC-02 (P0):** The system must validate email uniqueness and
enforce password policy, using ASP.NET Core Identity user and password
options (`RequireUniqueEmail`, password complexity and lockout
settings).

**FR-ACC-03 (P0):** Users can sign in and sign out securely.

**FR-ACC-04 (P0):** Users can verify their email address using a
time-limited verification token generated by the ASP.NET Core Identity
token providers.

**FR-ACC-05 (P0):** Users can request a password reset using a
time-limited, single-use token generated by the ASP.NET Core Identity
password-reset token provider.

**FR-ACC-06 (P0):** Users can view and update permitted profile fields.

**FR-ACC-07 (P0):** Users can view and revoke active refresh-token
sessions where supported.

**FR-ACC-08 (P0):** The system must support role/permission-based
authorization for administrators and resource-based authorization for
event ownership.

**FR-ACC-09 (P0):** Every registered user can create an event without a
separate organizer approval workflow.

**FR-ACC-10 (P1):** Users can enable multi-factor authentication using
ASP.NET Core Identity authenticator (TOTP) support and recovery codes.

**FR-ACC-11 (P1):** Users can request account deactivation or deletion,
subject to legal retention requirements for financial records.

### 6.2 Organizer profile

**FR-ORG-01 (P0):** A user can create or complete a public organizer
profile.

**FR-ORG-02 (P0):** An organizer profile can contain display name,
description, logo/avatar, contact details and website/social links.

**FR-ORG-03 (P0):** The system must distinguish public contact details
from private account details.

**FR-ORG-04 (P0):** An organizer can view only events they own or are
explicitly authorized to manage.

**FR-ORG-05 (P1):** Organizers can invite staff and assign scoped event
permissions.

### 6.3 Event management

**FR-EVT-01 (P0):** An organizer can create an event in Draft status.

**FR-EVT-02 (P0):** An event must include a title, description,
category, organizer, event mode, time information and booking
configuration.

**FR-EVT-03 (P0):** Event modes must support Physical, Online and
Hybrid.

**FR-EVT-04 (P0):** Physical events can specify venue name, address,
city/region, map coordinates (optional), and venue instructions.

**FR-EVT-05 (P0):** Online events can specify meeting instructions and a
protected meeting URL. Private meeting links must not be exposed
publicly before the appropriate booking state.

**FR-EVT-06 (P0):** Hybrid events can contain both physical and online
attendance information.

**FR-EVT-07 (P0):** An event can have a cover image and optional gallery
images, subject to file validation and storage policy.

**FR-EVT-08 (P0):** An event can define start and end date/time and its
applicable time zone.

**FR-EVT-09 (P0):** An event can define booking open and booking close
date/time.

**FR-EVT-10 (P0):** An organizer can save a draft, preview it and
publish it.

**FR-EVT-11 (P0):** Publishing must validate all mandatory event,
schedule, inventory and booking configuration.

**FR-EVT-12 (P0):** An organizer can edit an event after publishing,
subject to restrictions for fields that affect existing bookings.

**FR-EVT-13 (P0):** An organizer can cancel an event and provide a
cancellation reason.

**FR-EVT-14 (P0):** The system must notify affected attendees about
cancellation or material schedule changes.

**FR-EVT-15 (P0):** Event status must support Draft, Published,
Unpublished, Cancelled and Completed. An Archived state may be used for
historical presentation.

**FR-EVT-16 (P0):** Public event listings must show only events that are
published and not otherwise hidden or cancelled.

**FR-EVT-17 (P0):** Organizers can define event-wide capacity and the
inventory capacity policy.

**FR-EVT-18 (P1):** Organizers can duplicate an event as a starting
point for a new event.

**FR-EVT-19 (P1):** Organizers can configure event-specific terms,
cancellation policy and attendee instructions.

**FR-EVT-20 (P1):** Organizers can create recurring events and manage
each occurrence independently.

### 6.4 Ticket management

**FR-TKT-01 (P0):** An organizer can add multiple ticket types to an
event.

**FR-TKT-02 (P0):** Each ticket type must have a name, price, currency,
quantity and active status.

**FR-TKT-03 (P0):** Each ticket type can define sale start and end
times.

**FR-TKT-04 (P0):** Each ticket type can define minimum and maximum
quantity per booking.

**FR-TKT-05 (P0):** The system must enforce ticket allocation and event
capacity rules.

**FR-TKT-06 (P0):** The system must prevent booking a ticket before its
sale start or after its sale end.

**FR-TKT-07 (P0):** The system must prevent booking inactive, hidden or
sold-out ticket types.

**FR-TKT-08 (P0):** A ticket price of zero must be supported as a free
ticket.

**FR-TKT-09 (P1):** Ticket types can be complimentary or access-code
restricted.

**FR-TKT-10 (P1):** Organizers can configure ticket eligibility rules,
such as student or invitation-only access.

**FR-TKT-11 (P1):** Organizers can pause sales without deleting ticket
types or historical bookings.

**FR-TKT-12 (P1):** Organizers can configure coupons and promotional
codes.

### 6.5 Slot and session management

**FR-SLT-01 (P0):** An organizer can create one or more slots/sessions
for an event.

**FR-SLT-02 (P0):** Each slot must have a label, start time, end time,
capacity and status.

**FR-SLT-03 (P0):** A slot can have its own price or inherit pricing
from a selected ticket, according to event configuration.

**FR-SLT-04 (P0):** The system must validate slot booking windows and
availability.

**FR-SLT-05 (P0):** A slot must belong to the same event as the booking.

**FR-SLT-06 (P0):** The system must prevent booking a slot that is
inactive, full, outside its booking window or already ended.

**FR-SLT-07 (P0):** Slot capacity and event-wide capacity must be
enforced together where both apply.

**FR-SLT-08 (P1):** Organizers can create multiple sessions on the same
day.

**FR-SLT-09 (P1):** Organizers can configure a maximum number of slots
per attendee or booking.

**FR-SLT-10 (P1):** Organizers can close or cancel an individual slot
and notify affected attendees.

### 6.6 Event discovery and public pages

**FR-DIS-01 (P0):** Visitors can browse published events without signing
in.

**FR-DIS-02 (P0):** Visitors can search by event title and relevant
descriptive text.

**FR-DIS-03 (P0):** Visitors can filter by category, date range,
location, event mode, free/paid and availability.

**FR-DIS-04 (P0):** Results must support pagination or cursor-based
loading.

**FR-DIS-05 (P0):** Each event must have a public detail page with
description, organizer, schedule, venue/online mode, booking rules,
ticket/slot choices and availability.

**FR-DIS-06 (P0):** The public page must clearly show event time zone
and local date/time.

**FR-DIS-07 (P0):** The public page must not expose private attendee
details, internal notes or protected meeting links.

**FR-DIS-08 (P1):** Visitors can browse featured, upcoming and popular
events.

**FR-DIS-09 (P1):** Visitors can view an organizer's public profile and
published events.

**FR-DIS-10 (P1):** Users can save/favourite events.

### 6.7 Booking and reservation lifecycle

**FR-BKG-01 (P0):** An authenticated user can initiate a booking for a
published event.

**FR-BKG-02 (P0):** The booking flow must support ticket selection, slot
selection where configured, quantity and required attendee details.

**FR-BKG-03 (P0):** The system must show an order summary with item
prices, fees, discounts, taxes if configured and total payable amount
before confirmation.

**FR-BKG-04 (P0):** The system must validate all inventory and booking
rules on the server at booking time.

**FR-BKG-05 (P0):** The system must create a temporary reservation with
a configurable expiry time when payment is required.

**FR-BKG-06 (P0):** The reservation must hold all applicable event,
ticket and slot inventory atomically.

**FR-BKG-07 (P0):** A successful free booking can be confirmed without a
payment-provider transaction.

**FR-BKG-08 (P0):** A paid booking becomes confirmed only after trusted
payment success is verified.

**FR-BKG-09 (P0):** The system must expire unpaid reservations and
release their inventory.

**FR-BKG-10 (P0):** Users can view their booking history and booking
details.

**FR-BKG-11 (P0):** Users can view the status and payment status of each
booking.

**FR-BKG-12 (P0):** The system must support booking statuses such as
PendingPayment, Reserved, Confirmed, Cancelled, Expired, RefundPending
and Refunded. Exact statuses may be normalized into booking and payment
state machines.

**FR-BKG-13 (P0):** The system must prevent duplicate bookings caused by
repeated submissions or network retries using idempotency controls.

**FR-BKG-14 (P0):** The system must enforce per-user and per-order
quantity limits.

**FR-BKG-15 (P0):** Users must not be able to change the price,
discount, inventory or booking status through client-supplied values.

**FR-BKG-16 (P1):** Users can request cancellation subject to event
policy and booking state.

**FR-BKG-17 (P1):** Organizers can cancel eligible bookings with a
reason and notification.

**FR-BKG-18 (P1):** The system can maintain a waitlist when inventory is
full.

**FR-BKG-19 (P1):** A released place can be offered to the next eligible
waitlisted user for a limited period.

### 6.8 Attendee information

**FR-ATT-01 (P0):** An event can configure whether attendee information
is required.

**FR-ATT-02 (P0):** The platform must support attendee name and email as
baseline fields.

**FR-ATT-03 (P0):** A booking quantity greater than one must be able to
capture attendee information for each attendee where the event requires
individual attendee records.

**FR-ATT-04 (P0):** Organizers can define a limited set of additional
event-specific questions, subject to validation and privacy controls.

**FR-ATT-05 (P0):** Attendee data must be visible only to the attendee,
authorized organizer/staff and authorized administrators.

**FR-ATT-06 (P1):** Support custom question types such as short text,
long text, number, single choice, multiple choice and checkbox.

**FR-ATT-07 (P1):** Organizers can export attendee data subject to
permission and privacy restrictions.

### 6.9 Payments and refunds

**FR-PAY-01 (P0):** The platform must support free bookings and paid
bookings.

**FR-PAY-02 (P0):** The payment architecture must support a simulated
provider for development, testing and demonstrations.

**FR-PAY-03 (P0):** The architecture must support real payment-provider
integrations through provider adapters.

**FR-PAY-04 (P0):** For the initial Nepal market, the integration design
should allow providers such as eSewa and Khalti, subject to merchant
account approval, provider documentation and credentials.

**FR-PAY-05 (P0):** Payment initiation must be associated with a booking
and a unique payment attempt/reference.

**FR-PAY-06 (P0):** Payment success must be verified through a trusted
server-to-server verification or signed callback process supported by
the provider.

**FR-PAY-07 (P0):** The platform must validate callback authenticity,
amount, currency, merchant/reference identifiers and transaction status.

**FR-PAY-08 (P0):** The payment callback handler must be idempotent.
Repeated callbacks must not confirm a booking or record a payment more
than once.

**FR-PAY-09 (P0):** The platform must store payment attempts and
provider transaction references without storing raw card details or
sensitive payment credentials.

**FR-PAY-10 (P0):** Failed, cancelled, pending and successful payment
outcomes must be represented distinctly.

**FR-PAY-11 (P0):** Payment success arriving after reservation expiry
must follow a defined late-payment reconciliation policy. The system
must not silently oversell inventory.

**FR-PAY-12 (P0):** The platform must maintain an auditable payment
transaction history.

**FR-PAY-13 (P1):** Organizers can request or initiate refunds for
eligible bookings, subject to provider capabilities and platform policy.

**FR-PAY-14 (P1):** Refund states must include at least Pending,
Processing, Succeeded and Failed.

**FR-PAY-15 (P1):** Partial refunds should be supported by the domain
model even if the first provider integration only supports full refunds.

**FR-PAY-16 (P1):** The platform should support reconciliation reports
comparing internal transactions with provider settlement/transaction
data.

**FR-PAY-17 (P1):** The platform should support configurable platform
fees and organizer revenue reporting. Actual organizer payouts require a
separately defined settlement process.

### 6.10 Digital tickets and check-in

**FR-CHK-01 (P0):** Each confirmed attendee entitlement must receive a
unique ticket identifier.

**FR-CHK-02 (P0):** The system must generate a QR code or equivalent
signed/unguessable ticket token.

**FR-CHK-03 (P0):** A ticket must be associated with the event, booking
and attendee.

**FR-CHK-04 (P0):** Attendees can view and download their ticket or
confirmation.

**FR-CHK-05 (P0):** Authorized organizers/staff can validate tickets.

**FR-CHK-06 (P0):** A successful check-in must be recorded with
timestamp and operator identity.

**FR-CHK-07 (P0):** A ticket cannot be checked in more than once unless
an authorized correction/re-entry workflow is defined.

**FR-CHK-08 (P0):** Cancelled, refunded, expired or otherwise invalid
tickets must not pass validation.

**FR-CHK-09 (P1):** Provide a mobile-friendly check-in screen using a
device camera.

**FR-CHK-10 (P1):** Support attendee search and manual check-in with
audit logging.

**FR-CHK-11 (P2):** Support offline check-in with secure synchronization
and conflict handling.

### 6.11 Notifications

**FR-NTF-01 (P0):** The platform must send email verification and
password-reset messages.

**FR-NTF-02 (P0):** The platform must send booking confirmation
messages.

**FR-NTF-03 (P0):** The platform must send payment outcome messages.

**FR-NTF-04 (P0):** The platform must notify attendees about event
cancellation or material schedule changes.

**FR-NTF-05 (P0):** The platform must notify organizers about new
bookings and relevant booking changes.

**FR-NTF-06 (P0):** Notifications must be generated asynchronously where
possible so that email-provider latency does not block booking
confirmation.

**FR-NTF-07 (P0):** Failed notification delivery must be logged and
retried according to a bounded retry policy.

**FR-NTF-08 (P1):** Provide an in-app notification inbox with
read/unread state.

**FR-NTF-09 (P1):** Support configurable reminder schedules.

**FR-NTF-10 (P1):** Support SMS or messaging-provider notifications
through an adapter.

**FR-NTF-11 (P1):** Users can manage non-essential notification
preferences.

### 6.12 Organizer dashboard and reporting

**FR-DASH-01 (P0):** Organizers can view a list of their events and
event statuses.

**FR-DASH-02 (P0):** Organizers can view total bookings, confirmed
attendees, reserved/pending bookings, cancellations and remaining
availability per event.

**FR-DASH-03 (P0):** Organizers can view ticket-type and slot-level
sales/availability.

**FR-DASH-04 (P0):** Organizers can view gross booking value, successful
payments, refunds and net figures where the data is available.

**FR-DASH-05 (P0):** Organizers can view attendee lists and booking
details for their own events.

**FR-DASH-06 (P0):** Organizers can view check-in counts and attendance
status.

**FR-DASH-07 (P1):** Organizers can filter reports by date, ticket type,
slot, booking status and payment status.

**FR-DASH-08 (P1):** Organizers can export attendee and sales reports to
CSV or spreadsheet format.

**FR-DASH-09 (P1):** Dashboard metrics must clearly distinguish booking
totals, attendee quantities, gross amount, fees, refunds and net amount.

### 6.13 Platform administration and moderation

**FR-ADM-01 (P0):** Administrators can search, view and manage user
accounts.

**FR-ADM-02 (P0):** Administrators can view and manage events across the
platform.

**FR-ADM-03 (P0):** Administrators can hide, suspend or remove an event
according to moderation policy.

**FR-ADM-04 (P0):** Administrators can manage event categories.

**FR-ADM-05 (P0):** Administrators can inspect booking and payment
records for support and reconciliation.

**FR-ADM-06 (P0):** Administrators can view audit logs for sensitive
actions.

**FR-ADM-07 (P1):** Users can report an event or organizer.

**FR-ADM-08 (P1):** Administrators can review reports and record
moderation outcomes.

**FR-ADM-09 (P1):** Administrators can configure platform-wide limits,
supported currencies and payment-provider availability.

**FR-ADM-10 (P1):** Administrators can view platform-wide operational
and business reports.

### 6.14 Audit and support operations

**FR-AUD-01 (P0):** Record who created and last modified important
records.

**FR-AUD-02 (P0):** Record sensitive changes to event status,
ticket/slot capacity, booking status, payment status, refund status,
permissions and administrator actions.

**FR-AUD-03 (P0):** Audit records must include actor, action, target
entity, timestamp and relevant before/after metadata where appropriate.

**FR-AUD-04 (P0):** Do not log passwords, access tokens, payment secrets
or unnecessary personal data.

**FR-AUD-05 (P1):** Provide support notes and internal case references
for payment and booking exceptions.

------------------------------------------------------------------------

## 7. Booking Rules and State Machines

### 7.1 Booking lifecycle

A typical paid booking follows this flow:

1.  User selects event, ticket, slot (if applicable), quantity and
    attendee details.
2.  Backend validates event status, booking window, ticket/slot rules
    and user limits.
3.  Backend atomically reserves all applicable inventory.
4.  Backend creates a booking and payment attempt with an expiry
    deadline.
5.  User is redirected to or shown the payment provider flow.
6.  Provider processes payment.
7.  Backend verifies the provider result.
8.  Backend marks payment successful and booking confirmed in an
    idempotent transaction.
9.  Backend creates attendee ticket entitlements and queues
    notifications.
10. If payment is not completed before expiry, a background process
    expires the reservation and releases inventory.
11. Late payment callbacks are reconciled according to the late-payment
    policy.

### 7.2 Suggested booking states

  -----------------------------------------------------------------------
  State                               Meaning
  ----------------------------------- -----------------------------------
  PendingPayment                      Booking/payment attempt has been
                                      created; payment is not yet
                                      verified

  Reserved                            Inventory is held temporarily

  Confirmed                           Booking is valid and confirmed

  Cancelled                           Booking has been cancelled

  Expired                             Reservation expired before
                                      confirmation

  RefundPending                       Refund process has started

  PartiallyRefunded                   A portion of the payment has been
                                      refunded

  Refunded                            Full refund has succeeded

  PaymentReview                       Payment outcome needs manual or
                                      automated reconciliation
  -----------------------------------------------------------------------

Booking state and payment state should be separate concepts. For
example, a booking may be Confirmed while a later refund is Pending.

### 7.3 Suggested payment states

-   NotRequired.
-   Initiated.
-   Pending.
-   Succeeded.
-   Failed.
-   Cancelled.
-   VerificationFailed.
-   RefundPending.
-   PartiallyRefunded.
-   Refunded.
-   ReconciliationRequired.

### 7.4 Reservation expiry

-   Reservation duration must be configurable.
-   Expiry must be enforced by backend time, not browser timers.
-   Expiry workers must be safe to run more than once.
-   Inventory release must happen exactly once logically, even if jobs
    are retried.
-   A delayed payment callback must not confirm a booking if the
    inventory has already been released and sold to someone else. The
    system must instead apply a documented late-payment policy, such as
    automatic refund or manual reconciliation.

### 7.5 Cancellation policy

An event can define: - Whether attendee cancellation is allowed. -
Cancellation deadline. - Whether cancellation is free or subject to a
fee. - Whether a refund is available and its amount. - Whether organizer
cancellation is permitted. - Whether cancellation returns inventory to
sale.

The platform must show the applicable policy before the user confirms
the booking. The policy snapshot applied to the booking should be
retained for audit and dispute handling.

------------------------------------------------------------------------

## 8. Inventory Integrity and Concurrency Requirements

This is one of the most important technical areas of the platform.

### 8.1 No overselling

The backend/database must guarantee that two concurrent users cannot
reserve the same remaining inventory.

### 8.2 Atomic reservation

When a booking consumes event capacity, ticket capacity and slot
capacity, all relevant capacity updates must succeed together or none
may be committed.

### 8.3 Implementation expectations

The implementation should use database transactions and a
concurrency-safe inventory strategy, such as: - Conditional atomic
updates (for example, update inventory only where remaining capacity is
sufficient). - Row-level locking (for example `UPDLOCK`/`ROWLOCK` hints) or an
appropriate SQL Server isolation level. - Optimistic concurrency tokens
(SQL Server `rowversion`) where suitable. - Unique constraints and
idempotency keys to prevent duplicate processing.

Redis may assist with caching, rate limiting or short-lived
coordination, but it must not be the sole source of truth for paid
inventory unless a carefully designed reconciliation mechanism exists.
SQL Server transaction state must remain authoritative.

### 8.4 Inventory accounting

For each inventory unit, distinguish: - Total capacity. - Temporarily
reserved quantity. - Confirmed/consumed quantity. - Released quantity,
where useful for reporting.

Availability must be derived consistently and must never become
negative.

### 8.5 Concurrency tests (testing Priority 2)

These tests are testing Priority 2 (see Section 17). When implemented,
automated tests should simulate concurrent attempts to book the final
available places and prove that: - No more than the allowed capacity is
reserved. - No inventory counter becomes negative. - A failed
multi-inventory reservation leaves all inventories unchanged. -
Duplicate requests do not create duplicate bookings. - Expiry and
payment callback races do not double-release or double-consume
inventory.

------------------------------------------------------------------------

## 9. Business Rules

1.  Only published and bookable events can receive new bookings.
2.  Every event has exactly one owning organizer in the initial
    baseline.
3.  Any registered user can create an event.
4.  An organizer can manage only events they own, unless explicitly
    granted additional permissions.
5.  Ticket and slot inventories belong to one event.
6.  Ticket/slot selections must comply with the event's configured
    booking model.
7.  Event capacity and individual ticket/slot capacity must be enforced
    together when configured.
8.  A booking's price, currency, event title, ticket label, slot details
    and cancellation terms should be snapshotted where needed for
    historical accuracy.
9.  The client must never be trusted to calculate payable totals.
10. Free bookings must not create a fake successful payment transaction.
11. Paid bookings must not become confirmed solely because the browser
    returns to a success page.
12. Only verified payment-provider evidence can mark a real payment
    successful.
13. Simulated payments must be clearly identified as test/simulation
    transactions and disabled in production unless explicitly enabled
    for a controlled test environment.
14. A booking confirmation must create the required attendee ticket
    entitlements exactly once.
15. A ticket can be checked in only if it is valid for the event and not
    already checked in.
16. Event cancellation must trigger a defined attendee communication and
    payment/refund workflow.
17. Event changes must not silently alter historical booking facts.
18. All time comparisons must use unambiguous time-zone-aware values.
19. Inventory must not be released more than once.
20. Administrative overrides must be authorized and audited.

------------------------------------------------------------------------

## 10. Non-Functional Requirements

### 10.1 Performance

-   Public event listing and event detail APIs should be designed for
    low-latency reads and pagination.
-   The API should avoid N+1 database queries.
-   Frequently read public event/category data may be cached.
-   Booking and payment correctness must take priority over cache speed.
-   Background work must not block interactive API requests
    unnecessarily.
-   Performance targets should be validated through load tests before
    production launch.

Suggested initial targets (to be confirmed through testing): - Typical
read API response: p95 under 500 ms under the agreed baseline load. -
Booking API response before external payment redirect: p95 under 1
second, excluding provider latency. - No overselling under the defined
concurrency test profile. - Dashboard/report queries should use
appropriate indexes and, where necessary, pre-aggregated data.

### 10.2 Availability and resilience

-   The system should recover safely from API, worker, database and
    payment-provider interruptions.
-   Background jobs must be retryable and idempotent.
-   Use bounded retries with exponential backoff and dead-letter/error
    handling where supported.
-   External provider outages must not corrupt booking or payment state.
-   Health endpoints must distinguish application health from dependency
    health.
-   Define backup, restore and disaster-recovery procedures before
    production.

### 10.3 Security

-   Use HTTPS in all deployed environments.
-   Hash passwords using the ASP.NET Core Identity password hasher;
    never implement custom password storage.
-   Enable ASP.NET Core Identity account lockout for repeated failed
    sign-in attempts.
-   Use short-lived access tokens and securely managed refresh tokens.
-   Store secrets in environment-specific secret management, not source
    control.
-   Validate and authorize every API request.
-   Apply rate limits to login, registration, password reset, booking
    creation and payment initiation.
-   Validate uploaded files by type, size and content where feasible.
-   Protect against SQL injection, XSS, CSRF where cookie-based flows
    apply, SSRF and insecure direct object references.
-   Verify payment callbacks and protect against replay.
-   Avoid storing card numbers, CVV or other prohibited payment data.
-   Apply secure headers and a restrictive Content Security Policy where
    appropriate.
-   Keep dependencies patched and scan the application and container
    images.

### 10.4 Privacy and data protection

-   Collect only attendee information needed for the event.
-   Explain why custom attendee fields are collected.
-   Restrict organizer access to event-related attendee data.
-   Define retention periods for attendee data, audit records and
    financial records.
-   Support account deletion/deactivation while retaining records where
    legally or financially required.
-   Do not expose attendee lists publicly.
-   Protect private online meeting links and downloadable attendee
    exports.

### 10.5 Accessibility and usability

-   Responsive layout for desktop, tablet and mobile.
-   Keyboard-accessible forms and controls.
-   Clear labels, validation errors and status messages.
-   Sufficient contrast and accessible focus indicators.
-   Do not rely on color alone to communicate booking or payment status.
-   Provide clear date, time zone, price, fee and cancellation-policy
    information.

### 10.6 Maintainability and observability

-   Use structured logging with correlation IDs.
-   Capture metrics for booking attempts, reservation failures, payment
    outcomes, callback failures, inventory conflicts and background-job
    retries.
-   Use distributed tracing where the deployment environment supports
    it.
-   Keep business rules in application/domain services rather than UI
    components.
-   Maintain automated unit tests as the testing Priority 1. Other
    test types are testing Priority 2, and integration testing is out of
    scope (see Section 17).
-   Version APIs and document breaking changes.

### 10.7 Localization and currency

-   The initial user experience should support English.
-   The architecture should allow additional languages, including
    Nepali, without redesign.
-   Store timestamps in UTC and retain the relevant event time zone.
-   Store currency as an explicit ISO currency code with decimal
    precision rules.
-   Do not assume all currencies use the same decimal places.
-   The initial Nepal configuration can use NPR; multi-currency support
    must be deliberately enabled and tested.

------------------------------------------------------------------------

## 11. Recommended Technical Architecture

### 11.1 Architectural style

Start with a **modular monolith** rather than microservices. This
provides clear domain boundaries and deployment simplicity while
retaining the ability to extract modules later if scale or team
structure requires it.

Recommended logical modules: 1. Identity and Access. 2. Organizer and
User Profiles. 3. Event Catalog. 4. Ticket and Slot Inventory. 5.
Booking and Reservation. 6. Payment and Refund. 7. Ticketing and
Check-in. 8. Notification. 9. Reporting. 10. Administration and Audit.

Each module should own its application logic and persistence boundaries.
Avoid a single large service class or unrestricted cross-module database
access.

### 11.2 Suggested technology stack

**Backend** - .NET 8 (LTS) ASP.NET Core Web API. - C#. -
**FastEndpoints** for API endpoint definition (REPR pattern: one
request, one endpoint, one response), instead of MVC controllers or raw
Minimal APIs. - FastEndpoints built-in FluentValidation integration
(`Validator<TRequest>`) for request validation. - Entity Framework Core
8 for standard persistence. - **Microsoft SQL Server** as the primary
relational database. - **ASP.NET Core Identity** for user accounts,
password hashing, roles, claims, email confirmation, password reset,
lockout and MFA, persisted through
`IdentityDbContext`/EF Core in SQL Server. - ASP.NET Core
authentication/authorization with JWT bearer access tokens and refresh
tokens (FastEndpoints.Security may be used for token creation). -
OpenAPI/Swagger documentation via FastEndpoints.Swagger.

**Frontend** - React. - TypeScript. - Vite or an equivalent modern build
system. - A consistent component library and form-validation approach. -
Responsive attendee, organizer and admin experiences.

**Infrastructure** - Docker and Docker Compose for local development. -
Redis for caching, rate limiting and selected short-lived coordination
needs. - A durable background-job/message mechanism for notifications,
reservation expiry and payment reconciliation. - Object storage for
event images and generated ticket documents. - An email delivery
provider. - CI/CD pipeline and environment-specific configuration.

### 11.3 Background processing

Use background processing for: - Reservation expiry. - Email and in-app
notification delivery. - Payment reconciliation. - Refund status polling
where required. - Event reminders. - Report generation and exports. -
Cleanup of expired temporary data.

Jobs must be idempotent and observable. A job failure must not silently
lose a booking confirmation or inventory release.

### 11.4 Payment provider abstraction

Define a provider interface that separates platform booking logic from
provider-specific APIs. The abstraction should cover: - Initiate
payment. - Verify payment. - Process callback/webhook. - Query
transaction status. - Initiate refund. - Query refund status.

Implement: - Simulated payment provider. - Real provider adapters
(e.g. eSewa and Khalti after credentials and merchant onboarding are
available).

Provider-specific signature, redirect, callback and verification rules
must be implemented from current official provider documentation. Never
assume all providers share the same callback contract.

### 11.5 API design principles

-   Use resource-oriented REST endpoints implemented as FastEndpoints
    endpoint classes, grouped per module.
-   Declare authorization (roles, policies, permissions) in each
    endpoint's `Configure()` method; endpoints are secure by default and
    anonymous access must be explicit (`AllowAnonymous()`).
-   Use DTOs rather than exposing database entities.
-   Validate request shape and business rules on the server.
-   Return consistent error responses with machine-readable error codes.
-   Use pagination for list endpoints.
-   Use idempotency keys for operations that create bookings or payment
    attempts.
-   Use optimistic concurrency or ETags for event edits where
    appropriate.
-   Keep internal identifiers and public ticket tokens distinct.
-   Document authorization requirements for every endpoint.

------------------------------------------------------------------------

## 12. Suggested Domain Model

The following is a logical starting model, not a final physical database
schema. Fields, relationships and normalization should be finalized
during detailed design.

### 12.1 Identity and organizer

-   **ApplicationUser** (extends ASP.NET Core Identity
    `IdentityUser<Guid>`): inherits Id, UserName, Email,
    NormalizedEmail, EmailConfirmed, PasswordHash, SecurityStamp,
    PhoneNumber, TwoFactorEnabled, LockoutEnd, AccessFailedCount; adds
    Name, Status, CreatedAt, UpdatedAt.
-   **ASP.NET Core Identity tables:** Roles, UserRoles, UserClaims,
    RoleClaims, UserLogins and UserTokens, managed by
    `IdentityDbContext` in SQL Server.
-   **RefreshToken:** Id, UserId, TokenHash, ExpiresAt, RevokedAt,
    CreatedAt.
-   **OrganizerProfile:** Id, UserId, DisplayName, Description, LogoUrl,
    PublicEmail, Website, CreatedAt, UpdatedAt.
-   **EventStaffPermission (future):** Id, EventId, UserId, Permission,
    GrantedByUserId, CreatedAt.

### 12.2 Event catalog

-   **Event:** Id, OrganizerUserId, CategoryId, Title, Slug,
    Description, EventMode, Status, StartAtUtc, EndAtUtc, TimeZoneId,
    BookingOpensAtUtc, BookingClosesAtUtc, Capacity, CapacityPolicy,
    BookingModel, VenueId, OnlineMeetingConfiguration, CoverImageUrl,
    CancellationPolicyId, PublishedAt, CreatedAt, UpdatedAt, RowVersion.
-   **EventCategory:** Id, Name, Slug, Description, IsActive.
-   **EventVenue:** Id, EventId, VenueName, Address, City, Region,
    CountryCode, Latitude, Longitude, Instructions.
-   **EventMedia:** Id, EventId, FileUrl, MediaType, SortOrder.
-   **EventPolicySnapshot / EventPolicy:** Id, EventId,
    CancellationAllowed, CancellationDeadline, RefundPolicy, TermsText,
    Version.
-   **EventCustomField:** Id, EventId, Label, FieldType, IsRequired,
    OptionsJson, SortOrder, IsActive.

### 12.3 Inventory

-   **TicketType:** Id, EventId, Name, Description, Price, CurrencyCode,
    AllocatedQuantity, MinPerOrder, MaxPerOrder, SalesStartAtUtc,
    SalesEndAtUtc, Status, IsComplimentary.
-   **EventSlot:** Id, EventId, Name, Description, StartAtUtc, EndAtUtc,
    Capacity, Price, CurrencyCode, SalesStartAtUtc, SalesEndAtUtc,
    Status.
-   **InventoryReservation:** Id, BookingId, EventId, TicketTypeId
    (nullable), EventSlotId (nullable), Quantity, Status, ExpiresAtUtc,
    ReleasedAtUtc, CreatedAt.
-   **Inventory ledger (recommended):** Id, EventId, TicketTypeId
    (nullable), EventSlotId (nullable), BookingId, MovementType,
    Quantity, CreatedAt, ReferenceId.

Inventory counters may be stored for efficient atomic updates, but the
system should retain enough transactional evidence to reconcile and
audit them.

### 12.4 Booking and attendee

-   **Booking:** Id, PublicBookingNumber, UserId, EventId, Status,
    Subtotal, DiscountAmount, FeeAmount, TaxAmount, TotalAmount,
    CurrencyCode, IdempotencyKey, ExpiresAtUtc, ConfirmedAtUtc,
    CancelledAtUtc, CreatedAt, UpdatedAt.
-   **BookingItem:** Id, BookingId, TicketTypeId (nullable), EventSlotId
    (nullable), DescriptionSnapshot, UnitPrice, Quantity, LineTotal,
    CurrencyCode.
-   **Attendee:** Id, BookingId, UserId (nullable), FullName, Email,
    Phone (optional), CreatedAt.
-   **AttendeeResponse:** Id, AttendeeId, EventCustomFieldId, Value.
-   **BookingStatusHistory:** Id, BookingId, OldStatus, NewStatus,
    ChangedBy, Reason, CreatedAt.

A booking may have multiple attendees. The model must make it possible
to issue a separate ticket entitlement per attendee when required.

### 12.5 Payment and refund

-   **Payment:** Id, BookingId, Provider, ProviderTransactionId,
    MerchantReference, Amount, CurrencyCode, Status, InitiatedAt,
    VerifiedAt, FailureCode, FailureMessage.
-   **PaymentAttempt:** Id, PaymentId, AttemptNumber, IdempotencyKey,
    RequestReference, ProviderResponseReference, Status, CreatedAt.
-   **PaymentCallbackLog:** Id, Provider, ExternalEventId, PayloadHash,
    ReceivedAt, ProcessingStatus, FailureReason.
-   **Refund:** Id, PaymentId, BookingId, Amount, CurrencyCode, Reason,
    ProviderRefundReference, Status, RequestedAt, CompletedAt.
-   **PaymentReconciliationRecord:** Id, Provider, ExternalReference,
    InternalPaymentId, ReconciliationStatus, DifferenceAmount,
    CheckedAt.

Do not persist raw card data, CVV, provider secrets or full sensitive
authentication payloads.

### 12.6 Ticket and check-in

-   **IssuedTicket:** Id, BookingId, AttendeeId, EventId, TicketTypeId
    (nullable), EventSlotId (nullable), PublicTicketCode, TokenHash,
    Status, IssuedAt.
-   **CheckIn:** Id, IssuedTicketId, CheckedInAt, CheckedInByUserId,
    CheckInMethod, Status, CorrectionReason.

The QR code should contain a secure token or opaque identifier, not
personally identifiable information or an easily guessable sequential
database ID.

### 12.7 Notifications, audit and administration

-   **Notification:** Id, UserId, Type, Channel, Subject, BodyReference,
    Status, CreatedAt, ReadAt.
-   **NotificationDeliveryAttempt:** Id, NotificationId, Provider,
    AttemptNumber, Status, Error, AttemptedAt.
-   **AuditLog:** Id, ActorUserId, Action, EntityType, EntityId,
    CorrelationId, BeforeJson, AfterJson, CreatedAt.
-   **EventReport:** Id, EventId, ReportedByUserId, Reason, Description,
    Status, ReviewedByUserId, ReviewedAt.
-   **PlatformSetting:** Id, Key, Value, UpdatedByUserId, UpdatedAt.

### 12.8 Important database constraints and indexes

At minimum, evaluate: - Unique normalized user email (enforced through
ASP.NET Core Identity `NormalizedEmail`). - Unique event
slug within the chosen scope. - Unique public booking number. - Unique
idempotency key within the correct user/operation scope. - Unique
provider transaction identifier where provider semantics allow. - Unique
public ticket code. - Unique check-in per issued ticket. - Foreign keys
for event ownership and inventory relationships. - Check constraints for
non-negative prices and quantities. - Indexes on event status/start
date/category/location. - Indexes on event organizer and booking
status/date. - Indexes on ticket/slot inventory lookups. - Indexes on
payment provider references and callback event identifiers. - Indexes on
ticket validation codes.

Exact constraints must reflect the selected inventory accounting
strategy and provider callback semantics.

------------------------------------------------------------------------

## 13. Key User Journeys

### 13.1 Organizer creates and publishes an event

1.  User registers and verifies email.
2.  User completes organizer profile if desired.
3.  User opens the organizer dashboard.
4.  User creates an event draft.
5.  User enters event details, mode, date/time and location/online
    information.
6.  User selects Ticket, Slot or Combined booking model.
7.  User defines total capacity and relevant ticket/slot capacities.
8.  User configures booking windows, per-order limits and cancellation
    policy.
9.  User previews the public event page.
10. User publishes the event.
11. System validates configuration and makes the event discoverable.

### 13.2 Attendee books a free ticket

1.  Visitor discovers an event.
2.  Visitor signs in or registers.
3.  User selects ticket/slot and quantity.
4.  User supplies attendee details.
5.  Backend validates and atomically reserves inventory.
6.  Since the total is zero, the booking is confirmed without payment.
7.  The system issues ticket entitlements.
8.  Confirmation notification is queued.
9.  User can view/download tickets.

### 13.3 Attendee books a paid ticket

1.  User selects event inventory and attendee details.
2.  Backend validates availability and creates a temporary reservation.
3.  Backend creates a payment attempt.
4.  User completes payment with the selected provider.
5.  Provider sends callback or the backend verifies transaction status.
6.  Backend validates provider evidence and processes the result
    idempotently.
7.  Booking is confirmed and tickets are issued.
8.  Notifications are sent asynchronously.

### 13.4 Attendee books a slot

1.  User opens the event schedule.
2.  User selects an available slot.
3.  User selects quantity and any ticket type required by the event.
4.  Backend validates slot, event and ticket capacity.
5.  Backend reserves all relevant inventory atomically.
6.  Booking is confirmed immediately for free bookings or after verified
    payment for paid bookings.

### 13.5 Organizer checks in attendees

1.  Organizer/staff signs in.
2.  User selects an event they are authorized to manage.
3.  User opens the check-in interface.
4.  User scans a QR code or searches by booking/ticket reference.
5.  Backend validates ticket status, event association and prior
    check-in.
6.  Backend records the check-in and operator.
7.  Interface displays a clear success or failure result.

### 13.6 Organizer cancels an event

1.  Organizer selects Cancel Event and enters a reason.
2.  Backend checks permissions and current event state.
3.  Event is marked cancelled.
4.  New bookings are blocked.
5.  Existing bookings are identified.
6.  Notifications are queued.
7.  Refund eligibility is evaluated and refund actions are created where
    policy requires.
8.  Organizer and administrators can monitor refund completion and
    exceptions.

------------------------------------------------------------------------

## 14. User Interface Requirements

No visual design assets or images are prescribed in this document. The
following are functional screen requirements.

### 14.1 Public screens

-   Home / event discovery.
-   Event search results.
-   Event detail.
-   Organizer public profile.
-   Sign in.
-   Registration.
-   Email verification.
-   Password reset.

### 14.2 Attendee screens

-   Attendee dashboard.
-   My bookings.
-   Booking detail.
-   Payment status/result.
-   My tickets.
-   Ticket detail / QR display.
-   Profile and security settings.
-   Notification inbox.

### 14.3 Organizer screens

-   Organizer dashboard.
-   Organizer profile editor.
-   My events.
-   Create/edit event wizard or structured form.
-   Event preview.
-   Ticket type management.
-   Slot/session management.
-   Booking/attendee list.
-   Booking detail.
-   Check-in screen.
-   Sales and attendance reports.
-   Event settings and cancellation workflow.

### 14.4 Administrator screens

-   Platform dashboard.
-   User management.
-   Event moderation.
-   Category management.
-   Booking/payment lookup.
-   Refund/reconciliation monitoring.
-   Report review.
-   Platform settings.
-   Audit log viewer.

### 14.5 Form and interaction behavior

-   Display field-level validation and business-rule errors.
-   Confirm destructive operations.
-   Prevent duplicate submissions while an operation is in progress.
-   Clearly distinguish Draft, Published, Sold Out, Cancelled and
    Completed events.
-   Show the currency and total payable amount before payment.
-   Show reservation expiry information when a temporary hold exists.
-   Never indicate payment success based only on a frontend redirect.

------------------------------------------------------------------------

## 15. API Requirements --- Initial Endpoint Catalogue

The following is a logical endpoint catalogue. Exact route names and
DTOs are to be finalized during API design.

### 15.1 Authentication and users

-   `POST /api/v1/auth/register`
-   `POST /api/v1/auth/login`
-   `POST /api/v1/auth/refresh`
-   `POST /api/v1/auth/logout`
-   `POST /api/v1/auth/verify-email`
-   `POST /api/v1/auth/forgot-password`
-   `POST /api/v1/auth/reset-password`
-   `GET /api/v1/users/me`
-   `PUT /api/v1/users/me`
-   `GET /api/v1/users/me/sessions`
-   `DELETE /api/v1/users/me/sessions/{sessionId}`

### 15.2 Organizer profile

-   `GET /api/v1/organizers/me`
-   `POST /api/v1/organizers/me`
-   `PUT /api/v1/organizers/me`
-   `GET /api/v1/organizers/{organizerId}`

### 15.3 Public events

-   `GET /api/v1/events`
-   `GET /api/v1/events/{slug}`
-   `GET /api/v1/events/featured`
-   `GET /api/v1/events/upcoming`
-   `GET /api/v1/categories`
-   `GET /api/v1/organizers/{organizerId}/events`

### 15.4 Organizer event management

-   `GET /api/v1/organizer/events`
-   `POST /api/v1/organizer/events`
-   `GET /api/v1/organizer/events/{eventId}`
-   `PUT /api/v1/organizer/events/{eventId}`
-   `POST /api/v1/organizer/events/{eventId}/publish`
-   `POST /api/v1/organizer/events/{eventId}/unpublish`
-   `POST /api/v1/organizer/events/{eventId}/cancel`
-   `POST /api/v1/organizer/events/{eventId}/complete`

### 15.5 Ticket and slot management

-   `POST /api/v1/organizer/events/{eventId}/tickets`
-   `PUT /api/v1/organizer/events/{eventId}/tickets/{ticketId}`
-   `DELETE /api/v1/organizer/events/{eventId}/tickets/{ticketId}`
-   `POST /api/v1/organizer/events/{eventId}/slots`
-   `PUT /api/v1/organizer/events/{eventId}/slots/{slotId}`
-   `POST /api/v1/organizer/events/{eventId}/slots/{slotId}/close`
-   `POST /api/v1/organizer/events/{eventId}/slots/{slotId}/cancel`

Deletion should be restricted when historical bookings reference an
inventory item. Prefer deactivation/archival over destructive deletion.

### 15.6 Booking

-   `POST /api/v1/bookings`
-   `GET /api/v1/bookings`
-   `GET /api/v1/bookings/{bookingId}`
-   `POST /api/v1/bookings/{bookingId}/cancel`
-   `GET /api/v1/bookings/{bookingId}/tickets`
-   `GET /api/v1/events/{eventId}/availability`

Booking creation should accept an idempotency key and selected inventory
identifiers. The backend must calculate prices and validate capacity.

### 15.7 Payments

-   `POST /api/v1/bookings/{bookingId}/payments`
-   `GET /api/v1/payments/{paymentId}`
-   `POST /api/v1/payments/{paymentId}/verify` (where appropriate for
    the provider flow)
-   `POST /api/v1/payments/webhooks/{provider}`
-   `POST /api/v1/payments/{paymentId}/refunds`
-   `GET /api/v1/organizer/events/{eventId}/payments`

Webhook endpoints must be provider-specific where their signature and
payload requirements differ.

### 15.8 Tickets and check-in

-   `GET /api/v1/tickets/{ticketCode}`
-   `POST /api/v1/organizer/events/{eventId}/check-ins/validate`
-   `POST /api/v1/organizer/events/{eventId}/check-ins`
-   `GET /api/v1/organizer/events/{eventId}/check-ins`

Public ticket endpoints must not disclose private attendee information
without authorization.

### 15.9 Notifications and reports

-   `GET /api/v1/notifications`
-   `POST /api/v1/notifications/{notificationId}/read`
-   `GET /api/v1/organizer/events/{eventId}/reports/summary`
-   `GET /api/v1/organizer/events/{eventId}/reports/attendees`
-   `GET /api/v1/organizer/events/{eventId}/reports/sales`
-   `GET /api/v1/admin/reports/summary`

### 15.10 Administration

-   `GET /api/v1/admin/users`
-   `PATCH /api/v1/admin/users/{userId}/status`
-   `GET /api/v1/admin/events`
-   `POST /api/v1/admin/events/{eventId}/moderate`
-   `GET /api/v1/admin/bookings`
-   `GET /api/v1/admin/payments`
-   `GET /api/v1/admin/audit-logs`
-   `POST /api/v1/admin/categories`
-   `PUT /api/v1/admin/categories/{categoryId}`

------------------------------------------------------------------------

## 16. Error Handling and Idempotency

### 16.1 Consistent API errors

Use a consistent error response format, preferably aligned with Problem
Details (RFC 9457 or the supported ASP.NET Core equivalent), with: -
HTTP status. - Stable application error code. - Human-readable
message. - Correlation/trace identifier. - Optional field validation
errors.

Example application error codes: - `EVENT_NOT_BOOKABLE` -
`BOOKING_WINDOW_CLOSED` - `TICKET_SOLD_OUT` - `SLOT_SOLD_OUT` -
`EVENT_CAPACITY_EXCEEDED` - `BOOKING_LIMIT_EXCEEDED` -
`RESERVATION_EXPIRED` - `PAYMENT_VERIFICATION_FAILED` -
`DUPLICATE_REQUEST` - `TICKET_ALREADY_CHECKED_IN` -
`FORBIDDEN_EVENT_ACCESS`

### 16.2 Idempotent operations

At minimum, design idempotency for: - Booking creation. - Payment
initiation. - Payment callbacks/webhooks. - Reservation expiry. - Ticket
issuance. - Refund initiation. - Check-in recording where retry behavior
could otherwise create duplicate records.

Idempotency keys must be scoped, persisted and protected by unique
constraints. A request retry should return the existing operation result
where safe.

------------------------------------------------------------------------

## 17. Testing and Quality Assurance

Testing priorities: - **Priority 1:** unit tests. Required for every
feature and a release blocker. - **Priority 2:** end-to-end, security,
load and concurrency tests. Planned after unit test coverage is in
place; not a release blocker. - Integration tests are out of scope.

### 17.1 Unit tests (Priority 1)

Cover: - Event publication rules. - Ticket and slot booking
eligibility. - Capacity calculations. - Price and fee calculation. -
Cancellation and refund policy. - Booking and payment state
transitions. - Permission rules. - Reservation expiry decisions. -
Ticket validity and check-in rules.

### 17.2 Integration tests (out of scope)

Integration testing will not be performed for this project. Critical
behavior that would otherwise be covered by integration tests (database
transactions, atomic inventory reservation, payment callback handling,
authorization across organizer-owned resources) must instead be covered
primarily through unit tests (Priority 1), with end-to-end, security,
load and concurrency tests as Priority 2.

### 17.3 End-to-end tests (Priority 2)

Cover: - Registration and login. - Organizer creates and publishes a
ticket event. - Organizer creates and publishes a slot event. -
Organizer creates a combined ticket/slot event. - User makes a free
booking. - User makes a simulated paid booking. - User completes a real
provider sandbox payment. - Failed and expired payments release
inventory correctly. - User cancels an eligible booking. - Organizer
checks in an attendee. - Administrator moderates an event.

### 17.4 Security tests (Priority 2)

-   Unauthorized access to another user's booking.
-   Unauthorized access to another organizer's event.
-   Role escalation attempts.
-   Forged payment callbacks.
-   Callback replay.
-   Price tampering.
-   Quantity tampering.
-   Ticket token guessing/reuse.
-   File upload abuse.
-   Rate-limit enforcement.
-   Sensitive data exposure in logs and API responses.

### 17.5 Load and concurrency tests (Priority 2)

-   High-volume event listing.
-   Many users attempting to book the last few places.
-   Simultaneous ticket and slot reservations.
-   Payment callbacks arriving repeatedly or out of order.
-   Expiry worker running concurrently with payment verification.
-   Dashboard queries for events with large attendee lists.

------------------------------------------------------------------------

## 18. Deployment and Environment Requirements

### 18.1 Environments

Maintain separate: - Local development. - Automated test/CI. -
Staging/UAT. - Production.

Each environment must have separate database credentials,
payment-provider credentials, signing keys, email configuration and
storage configuration.

### 18.2 Containerization

Provide Dockerfiles and a local Docker Compose setup for the application
dependencies. The local environment should be reproducible from
documented configuration.

### 18.3 CI/CD

Pipeline should: 1. Restore dependencies. 2. Build backend and frontend.
3. Run formatting/static analysis checks. 4. Run unit
tests. 5. Run security/dependency checks. 6. Build container images. 7.
Deploy to staging after successful validation. 8. Require appropriate
approval before production deployment. 9. Run database migrations using
a controlled deployment step. 10. Support rollback or forward-fix
procedures.

### 18.4 Database operations

-   Use versioned EF Core migrations against SQL Server.
-   Back up the database regularly.
-   Test restoration, not just backup creation.
-   Monitor slow queries and connection pool usage.
-   Use least-privilege database accounts.
-   Avoid running destructive schema changes without a migration and
    recovery plan.

### 18.5 Observability

Provide: - Structured application logs. - Request correlation IDs. -
Error tracking. - API latency and throughput metrics. - Database health
and query monitoring. - Queue/job depth and failure metrics. - Payment
callback monitoring. - Booking and inventory consistency alerts.

------------------------------------------------------------------------

## 19. Configuration Requirements

The following should be configurable without code changes where
practical:

-   Platform name and public URLs.
-   Default time zone and supported currencies.
-   Reservation hold duration.
-   Maximum tickets per order.
-   Maximum bookings per user/event.
-   Booking and event cancellation policies.
-   Payment provider availability by environment.
-   Simulated payment enablement.
-   Payment callback verification configuration.
-   Platform fee rules.
-   Email provider and templates.
-   Notification retry policy.
-   File upload limits and accepted formats.
-   Event categories.
-   Rate limits.
-   Data retention policies.
-   Feature flags for staged release.

Configuration values that affect an existing booking must be snapshotted
or versioned where necessary.

------------------------------------------------------------------------

## 20. Risks and Mitigations

  -----------------------------------------------------------------------
  Risk                    Impact                  Mitigation
  ----------------------- ----------------------- -----------------------
  Concurrent booking      Financial loss and loss Atomic database
  oversells inventory     of trust                reservation,
                                                  concurrency tests and
                                                  inventory
                                                  reconciliation

  Payment callback is     Fraudulent confirmation Signature verification,
  forged or replayed                              provider verification,
                                                  idempotency and audit
                                                  logs

  Payment succeeds after  Payment taken without   Late-payment policy,
  reservation expires     available place         reconciliation and
                                                  refund workflow

  Provider is unavailable Users cannot complete   Clear pending/failure
                          paid bookings           states, retries where
                                                  safe and provider
                                                  health monitoring

  Organizer reduces       Existing bookings       Block unsafe changes or
  capacity after sales    exceed new capacity     require an explicit
                                                  resolution process

  Event is cancelled      Attendee                Cancellation workflow,
                          dissatisfaction and     bulk notifications and
                          refund workload         refund tracking

  Sensitive attendee data Privacy and legal risk  Resource authorization,
  is exposed                                      least privilege, data
                                                  minimization and audit

  Notification provider   Users miss important    Durable notification
  fails                   updates                 queue, retries and
                                                  failure dashboard

  Duplicate requests      Inventory and payment   Idempotency keys and
  create duplicate orders inconsistencies         database uniqueness

  Time-zone mistakes      Missed sessions and     UTC storage, explicit
  cause incorrect event   disputes                event time zone and
  times                                           end-to-end time-zone
                                                  tests

  Scope grows too quickly Delayed delivery and    Modular architecture,
                          complexity              prioritized releases
                                                  and explicit change
                                                  control
  -----------------------------------------------------------------------

------------------------------------------------------------------------

## 21. Acceptance Criteria for the Complete Core Product

The core product can be considered functionally complete when all of the
following are demonstrated:

1.  A user can register, verify email and sign in.
2.  Any registered user can create an organizer profile and publish an
    event.
3.  An organizer can configure a ticket-only event.
4.  An organizer can configure a slot-only event.
5.  An organizer can configure a combined ticket-and-slot event.
6.  Event-wide capacity and individual ticket/slot capacity are
    enforced.
7.  Visitors can search, filter and view public events.
8.  An attendee can complete a free booking.
9.  An attendee can complete a simulated paid booking.
10. A sandbox integration with at least one real payment provider can be
    completed when merchant credentials are available.
11. A booking is confirmed only after the correct business/payment
    conditions are satisfied.
12. Concurrent requests cannot oversell inventory.
13. Expired reservations release inventory exactly once.
14. Duplicate requests and repeated payment callbacks do not create
    duplicate effects.
15. Confirmed bookings generate unique attendee tickets.
16. Authorized event staff can validate and check in tickets.
17. Organizers can view attendee, booking, sales and attendance
    information for their own events.
18. Attendees can view their own booking and ticket history.
19. Event cancellation blocks new bookings and triggers the configured
    notification/refund workflow.
20. Administrators can manage users, categories, events and operational
    exceptions.
21. Sensitive actions are logged and protected by authorization.
22. Unit tests (testing Priority 1) cover critical booking, payment,
    inventory and permission rules.
23. The system can be deployed reproducibly to staging and production
    environments.
24. Monitoring, backups and recovery procedures are documented and
    tested.

------------------------------------------------------------------------

## 22. Recommended Delivery Phases

Delivery should be planned around domain complexity, quality gates and production
readiness.

### Phase 1 --- Product foundation

-   Confirm detailed business rules and terminology.
-   Finalize booking model and capacity policy.
-   Define architecture and module boundaries.
-   Establish repository structure, CI, Docker and environments.
-   Implement identity, authorization and organizer profiles.
-   Implement event categories and event lifecycle.

**Exit criteria:** Users can authenticate and create/manage draft events
with secure ownership boundaries.

### Phase 2 --- Dynamic event and inventory engine

-   Implement ticket-only event configuration.
-   Implement slot-only event configuration.
-   Implement combined ticket-and-slot configuration.
-   Implement event-wide and per-inventory capacity.
-   Implement booking windows, quantity limits and event validation.
-   Add unit tests for capacity and reservation rules (Priority 1).
-   Add atomic reservation and concurrency tests (Priority 2).

**Exit criteria:** All supported booking models pass capacity and
reservation unit tests.

### Phase 3 --- Booking lifecycle

-   Implement attendee details.
-   Implement free booking.
-   Implement paid reservation and expiry.
-   Implement booking history and booking state transitions.
-   Implement idempotency and booking audit history.

**Exit criteria:** Free and pending paid booking flows work reliably,
including retries and expiry.

### Phase 4 --- Payment integrations

-   Implement simulated payment provider.
-   Implement provider abstraction.
-   Integrate real payment provider sandbox(s).
-   Implement callback verification and reconciliation.
-   Implement refund workflow.
-   Add unit tests for payment state transitions (Priority 1).
-   Add payment security and failure tests (Priority 2).

**Exit criteria:** Payment state is trustworthy, auditable and
independent of browser redirect claims.

### Phase 5 --- Ticketing and communications

-   Implement ticket issuance and QR token.
-   Implement ticket display/download.
-   Implement check-in validation and recording.
-   Implement email and in-app notifications.
-   Implement background processing, retries and operational visibility.

**Exit criteria:** A confirmed attendee can receive a ticket and be
checked in exactly once.

### Phase 6 --- Dashboards and administration

-   Implement organizer dashboards and reports.
-   Implement attendee management and exports.
-   Implement admin user/event/category management.
-   Implement moderation and audit log viewer.
-   Implement support/reconciliation screens.

**Exit criteria:** Organizers and administrators can operate the
platform without direct database intervention for routine tasks.

### Phase 7 --- Production hardening

-   Complete security review and threat modelling.
-   Complete performance and concurrency testing (testing Priority 2).
-   Validate accessibility and responsive behavior.
-   Configure monitoring, alerting, backup and restore.
-   Complete staging/UAT and production deployment procedures.
-   Document operations and support runbooks.

**Exit criteria:** The product meets agreed service, security, recovery
and acceptance targets.

### Phase 8 --- Product enhancements

Potential enhancements: - Waitlists and automated seat offers. - Coupons
and promotional campaigns. - Recurring events and multi-session
schedules. - Assigned seating. - Organizer staff and granular
permissions. - Multi-currency and localization. - Advanced analytics. -
Organizer payouts and settlement. - Offline check-in. - Mobile
applications.

------------------------------------------------------------------------

## 23. Open Decisions to Finalize Before Detailed Implementation

The selected product decisions are fixed in this baseline:

  -----------------------------------------------------------------------
  Decision                            Selected requirement
  ----------------------------------- -----------------------------------
  Booking model                       Both ticket-based and slot-based,
                                      including combined events

  Capacity                            Both event-wide capacity and
                                      individual ticket/slot capacity

  Payment                             Real and simulated payments

  Organizer eligibility               Any registered user can create
                                      events
  -----------------------------------------------------------------------

The following details still require product-owner decisions before
implementation:

1.  **Guest checkout:** Is sign-in mandatory, or may visitors book using
    email without an account?
2.  **Reservation duration:** How long should unpaid inventory be held?
3.  **Currency policy:** Is NPR the only currency at launch, or should
    organizers choose from multiple currencies?
4.  **Platform fee:** Will the platform charge a fixed fee, percentage
    fee, both or neither?
5.  **Payment provider launch order:** Which real provider should be
    integrated first, based on merchant availability and business
    priority?
6.  **Refund policy:** Are refunds organizer-controlled,
    platform-controlled or policy-driven?
7.  **Organizer payouts:** Will payments settle directly to organizers,
    or will the platform collect and settle later?
8.  **Attendee cancellation:** Can attendees cancel confirmed free
    bookings and paid bookings? What are the deadlines and fees?
9.  **Capacity semantics for slots:** Are slots independent sessions
    with their own capacity, or subdivisions of one shared event
    capacity? The event must explicitly choose the policy.
10. **Combined booking semantics:** Does one booking require exactly one
    ticket type and one slot, or can a booking contain multiple ticket
    types and multiple slots?
11. **Tax and service fees:** Are taxes/service charges included in
    displayed prices or added at checkout?
12. **Event moderation:** Are events published immediately, or can
    administrators review reported/high-risk events after publication?
13. **Data retention:** How long should attendee and operational records
    be retained?
14. **Notification channels:** Which email/SMS providers and delivery
    policies will be used?
15. **Language support:** Is English sufficient for launch, or is Nepali
    required at launch?

These decisions should be recorded as explicit configuration and
business rules rather than left as undocumented assumptions.

------------------------------------------------------------------------

## 24. Definition of Done

A feature is not complete merely because its UI and happy path work. A
feature is done when:

-   Requirements and acceptance criteria are satisfied.
-   Server-side validation and authorization are implemented.
-   Business rules are covered by unit tests (testing Priority 1).
-   Failure, retry and duplicate-request behavior is considered.
-   Database migrations and constraints are included.
-   Logs and operational metrics are appropriate.
-   API documentation is updated.
-   UI loading, empty, error and success states are implemented.
-   Accessibility and responsive behavior are checked.
-   Sensitive data is protected.
-   The feature is reviewed and deployable through the CI/CD pipeline.

------------------------------------------------------------------------

## 25. Final Product Summary

CommonEventFlow is a multi-organizer, configurable event booking platform. Any
registered user can publish an event. Attendees can book tickets,
reserve slots or complete a combined booking. Every event can enforce a
total capacity as well as individual ticket and slot capacities. The
platform supports free bookings, simulated payments and real
payment-provider integrations. Confirmed bookings generate secure
digital tickets and support check-in. Organizers receive event-level
operational and financial reporting, while administrators manage
platform users, categories, moderation and exceptions.

The central engineering requirement is correctness across inventory,
booking and payment state. The system must remain safe under concurrent
bookings, duplicate requests, delayed callbacks, payment failures,
reservation expiry and event cancellation. The recommended
modular-monolith architecture provides a maintainable starting point
without prematurely introducing distributed-system complexity.
