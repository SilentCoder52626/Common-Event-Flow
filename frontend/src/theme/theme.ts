import { createTheme } from '@mui/material/styles';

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
                primary: { main: '#1f5fbf' },
                secondary: { main: '#0f766e' },
                background: { default: '#f6f7f9', paper: '#ffffff' },
            },
        },
        dark: {
            palette: {
                primary: { main: '#7aa7ff' },
                secondary: { main: '#5eead4' },
                background: { default: '#0f1115', paper: '#171a21' },
            },
        },
    },
    shape: { borderRadius: 10 },
    typography: {
        fontFamily:
            'Inter, system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif',
        h1: { fontSize: '2.25rem', fontWeight: 700, letterSpacing: '-0.02em' },
        h2: { fontSize: '1.75rem', fontWeight: 700, letterSpacing: '-0.01em' },
        h3: { fontSize: '1.375rem', fontWeight: 600 },
        button: { textTransform: 'none', fontWeight: 600 },
    },
    components: {
        MuiButtonBase: {
            defaultProps: { disableRipple: false },
        },
        MuiButton: {
            defaultProps: { disableElevation: true },
        },
        MuiCard: {
            defaultProps: { variant: 'outlined' },
        },
    },
});
