/**
 * Design tokens: the raw values behind the MUI theme. Components should reach for theme palette
 * keys (`text.secondary`, `divider`) first and import from here only for values the palette has no
 * slot for (radii by role, the serif face, material tints).
 *
 * Direction: ink and ivory, with champagne used sparingly as the one accent, the way foil is used
 * on a printed ticket. Ink (not the accent) carries primary actions in light mode; in dark mode the
 * roles invert and champagne carries them, so the accent stays rare in both.
 *
 * Every text colour here was checked against the surfaces it sits on (WCAG 1.4.3, at least 4.5:1)
 * and every control border against its surface (WCAG 1.4.11, at least 3:1).
 */

export const ink = {
    950: '#121115',
    900: '#1A1820',
    800: '#25232B',
    700: '#34313A',
} as const;

export const ivory = {
    50: '#FFFFFF',
    100: '#FBF9F4',
    200: '#F7F5F0',
    300: '#EFEBE3',
    400: '#E6E1D8',
} as const;

export const stone = {
    300: '#C9C2B7',
    500: '#8C857C', // control borders on light surfaces (3.6:1)
    600: '#66605A', // secondary text on light surfaces (5.7:1)
    dark300: '#ADA69B', // secondary text on dark surfaces (7:1)
    dark500: '#6E685F', // control borders on dark surfaces (3.1:1)
} as const;

export const champagne = {
    300: '#E8D3A8',
    400: '#D9BC85', // accent and primary actions on dark surfaces
    500: '#C8A465', // decorative only (rules, highlights): not for text on light surfaces
    700: '#7D5C1F', // accent text on light surfaces (5.6:1)
} as const;

/**
 * The printed part of a ticket (date stubs, cover placeholders, the booking-number stub). Ink on
 * light pages; on dark pages ink would vanish into the cards, so it turns warm, like foil
 * (1.5:1 against a dark card, with ivory text at 10.6:1 on it).
 */
export const stub = {
    light: ink[900],
    dark: '#433A2D',
} as const;

export const fonts = {
    sans: '"Instrument Sans Variable", -apple-system, BlinkMacSystemFont, "Segoe UI", system-ui, sans-serif',
    serif: '"Instrument Serif", "Iowan Old Style", "Palatino Linotype", Georgia, serif',
} as const;

/** Corner radii by role: small controls are tighter than the surfaces that hold them. */
export const radius = {
    xs: 6,
    sm: 8,
    md: 10, // inputs
    lg: 14, // cards
    xl: 20, // dialogs, hero surfaces
    pill: 999, // buttons, chips
} as const;

/** Two-layer elevation: a tight contact shadow plus a soft ambient one. */
const shadow = (contact: string, ambient: string): string => `${contact}, ${ambient}`;
const tint = (alpha: number): string => `rgba(26, 24, 32, ${alpha})`;

export const elevation = {
    raised: shadow(`0 1px 2px ${tint(0.05)}`, `0 2px 8px ${tint(0.04)}`),
    hover: shadow(`0 2px 4px ${tint(0.05)}`, `0 12px 28px ${tint(0.09)}`),
    overlay: shadow(`0 2px 6px ${tint(0.06)}`, `0 18px 44px ${tint(0.14)}`),
    modal: shadow(`0 4px 12px ${tint(0.08)}`, `0 32px 80px ${tint(0.22)}`),
} as const;

/** Easing and durations for CSS transitions. Fire-and-forget only; nothing here bounces. */
export const motion = {
    easeOut: 'cubic-bezier(0.22, 1, 0.36, 1)',
    fast: '120ms',
    base: '180ms',
} as const;
