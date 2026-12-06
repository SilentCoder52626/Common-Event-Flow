import { createTheme, type Shadows } from '@mui/material/styles';
import { components } from './components';
import { champagne, elevation, fonts, ink, ivory, radius, stone } from './tokens';

/** MUI wants 25 levels; ours collapse onto four, by what the surface is (see tokens.elevation). */
const shadows = Array.from({ length: 25 }, (_, level) => {
    if (level === 0) return 'none';
    if (level <= 2) return elevation.raised;
    if (level <= 4) return elevation.hover;
    if (level <= 16) return elevation.overlay;
    return elevation.modal;
}) as Shadows;

/**
 * Application theme. Light and dark schemes follow the user's OS setting by default and use CSS
 * variables, so switching schemes does not re-render the tree.
 * Status colours are never the only signal (PRD §10.5): always pair them with text or an icon.
 */
export const theme = createTheme({
    cssVariables: { colorSchemeSelector: 'class' },
    colorSchemes: {
        light: {
            palette: {
                primary: {
                    main: ink[900],
                    light: ink[700],
                    dark: ink[950],
                    contrastText: ivory[100],
                },
                secondary: { main: champagne[700], contrastText: ivory[50] },
                background: { default: ivory[200], paper: ivory[50] },
                text: { primary: ink[900], secondary: stone[600] },
                divider: ivory[400],
                // All four carry white text at 5.7:1 or more, and read as text on paper (WCAG 1.4.3).
                success: { main: '#2E6B4E' },
                warning: { main: '#9A5512' },
                error: { main: '#B3261E' },
                info: { main: '#2D5F8B' },
                action: { hover: 'rgba(26, 24, 32, 0.045)', selected: 'rgba(26, 24, 32, 0.08)' },
            },
        },
        dark: {
            palette: {
                primary: {
                    main: champagne[400],
                    light: champagne[300],
                    dark: champagne[500],
                    contrastText: ink[900],
                },
                secondary: { main: champagne[300], contrastText: ink[900] },
                background: { default: ink[950], paper: '#1C1B20' },
                text: { primary: '#F2EEE6', secondary: stone.dark300 },
                divider: 'rgba(242, 238, 230, 0.12)',
                // Light enough to read on the dark surfaces; they carry dark text when filled.
                success: { main: '#6FCF9A' },
                warning: { main: '#F0B35A' },
                error: { main: '#F2827A', contrastText: 'rgba(0, 0, 0, 0.87)' },
                info: { main: '#7DB7EA' },
            },
        },
    },
    shape: { borderRadius: radius.sm },
    shadows,
    typography: {
        fontFamily: fonts.sans,
        // Display headings are serif and tight; working headings are sans. Tracking tightens as
        // size grows and leading loosens as size shrinks.
        h1: {
            fontFamily: fonts.serif,
            fontWeight: 400,
            fontSize: 'clamp(2rem, 1.55rem + 1.5vw, 2.75rem)',
            lineHeight: 1.08,
            letterSpacing: '-0.015em',
        },
        h2: {
            fontFamily: fonts.serif,
            fontWeight: 400,
            fontSize: 'clamp(1.625rem, 1.35rem + 0.9vw, 2.125rem)',
            lineHeight: 1.12,
            letterSpacing: '-0.01em',
        },
        h3: { fontSize: '1.375rem', fontWeight: 600, lineHeight: 1.25, letterSpacing: '-0.014em' },
        h4: { fontSize: '1.25rem', fontWeight: 600, lineHeight: 1.3, letterSpacing: '-0.012em' },
        h5: { fontSize: '1.125rem', fontWeight: 600, lineHeight: 1.3, letterSpacing: '-0.01em' },
        h6: { fontSize: '1rem', fontWeight: 600, lineHeight: 1.35, letterSpacing: '-0.005em' },
        subtitle1: { fontSize: '1rem', fontWeight: 500, lineHeight: 1.5 },
        subtitle2: { fontSize: '0.875rem', fontWeight: 600, lineHeight: 1.45 },
        body1: { fontSize: '1rem', lineHeight: 1.6 },
        body2: { fontSize: '0.875rem', lineHeight: 1.55 },
        button: { textTransform: 'none', fontWeight: 600, letterSpacing: 0 },
        caption: { fontSize: '0.75rem', lineHeight: 1.45, letterSpacing: '0.01em' },
        overline: { fontWeight: 600, letterSpacing: '0.08em', lineHeight: 1.6 },
    },
    components,
});
