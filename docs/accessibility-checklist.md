# Accessibility and responsive checklist

Status of the accessibility and responsive review (Phase 10.4). Target: WCAG 2.1 level AA. Each
item names what holds it and the test that keeps it true.

## What is checked automatically

`frontend/e2e/accessibility.spec.ts` visits 30 pages and states as a visitor, an attendee, an
organizer and an administrator. The list covers search, the event page, sign-in and sign-up, bookings,
tickets, the account page, the event workspace, reports, check-in, every admin page, and two open
dialogs. Each page runs at four settings:

| Setting | Size |
|---|---|
| Phone | 320 × 700 (the WCAG reflow width, also a 1280px screen at 400% zoom) |
| Tablet | 768 × 1024 |
| Desktop, light | 1280 × 800 |
| Desktop, dark | 1280 × 800 |

On every page it runs axe-core against the WCAG 2.0 and 2.1 A and AA rules, checks that the page
never scrolls sideways, and checks that the page title names the page. Problems from all pages are reported together.

`frontend/e2e/keyboard.spec.ts` covers what axe cannot judge:

| Check | WCAG |
|---|---|
| The first Tab reaches a visible "Skip to main content" link that moves focus to the page | 2.4.1 |
| The account menu opens from the keyboard, focuses its first item, and Escape returns focus | 2.1.1, 2.4.3 |
| Dialogs take focus, keep it while open and return it on close | 2.4.3 |
| A place can be booked with the keyboard alone | 2.1.1 |

All of these run with the other end-to-end tests (`./scripts/test-e2e.sh`, and in CI).

## What the review fixed

| Problem | Fix | WCAG |
|---|---|---|
| Screen-reader-only text was as wide as its container: MUI reads `width: 1` as 100% | `lib/a11y.ts` uses `1px` and the standard clipping. It had made sign-up and two admin pages scroll sideways | 1.4.10 |
| Hidden table headers escaped their scrolling table and widened the page on phones | Table containers are positioned (theme) | 1.4.10 |
| On phones the account menu was pushed off-screen | The top bar fits 320px: smaller brand, "Explore" becomes an icon, and the colour mode moves into the account menu | 1.4.10 |
| The account button showed initials its name did not contain | It is named "Account menu for <name>, <initials>" | 2.5.3 |
| The bell's hidden "0" badge counted as visible text | No badge text at zero | 2.5.3 |
| Opening the account menu with the keyboard focused nothing | The name and email header is skipped when choosing focus | 2.4.3 |
| Locked fields (after publishing) had labels too faint to read | Labels and help text of disabled fields use the secondary text colour (theme) | 1.4.3 |
| Red buttons in dark mode had white text at 3.7:1 | Dark text on red in dark mode (5.7:1) | 1.4.3 |
| The report's money list had a divider directly inside `<dl>` | The divider is a border on the row | 1.3.1 |
| A table that scrolls sideways, with nothing focusable inside, could not be scrolled by keyboard | `ScrollTable` takes focus, shows a focus ring and is a named region | 2.1.1 |
| Big amounts broke inside the number on phones ("NPR 0.0" / "0") | Amounts wrap only at the space, with a smaller size on phones | 1.4.10 |
| The workspace tabs scrolled with no sign of more on phones | Scroll arrows show on phones too | 1.3.1 (discoverability) |
| Every page had the same title, "CommonEventFlow" | Pages are titled after their main heading, e.g. "Kathmandu Design Sprint \| CommonEventFlow" (`useTitleFromHeading`); the scan checks each one | 2.4.2 |

## Already in place

- **Semantics:** headings, landmarks, labelled forms; no information by colour alone (status chips
  carry words); charts have a text summary and a table view.
- **Focus:** a visible focus indicator (MUI focus styles); dialogs and menus manage focus.
- **Errors:** form errors are announced with the field; server errors appear in alerts.
- **Language:** `<html lang="en">`.

## Needs a person (not automatable)

These are worth doing before launch, and again after large UI changes:

- A pass with a screen reader on each main journey: VoiceOver on macOS and iOS, NVDA on Windows.
- Real phones (iOS Safari, Android Chrome); the tests use Chromium only.
- Text enlarged to 200% in browser settings (not zoom) on the booking and workspace pages.
- The check-in camera scanner with a real device; the manual search is the accessible alternative.
- `prefers-reduced-motion`: animations are short MUI transitions; confirm none is essential.
