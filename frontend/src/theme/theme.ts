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
                // MUI's light orange and blue carry white text at 3.1:1 and 4:1 (status chips such
                // as "Hidden from search"); these darker shades reach 5:1 and 5.9:1 (WCAG 1.4.3).
                warning: { main: '#b45309' },
                info: { main: '#0369a1' },
            },
        },
        dark: {
            palette: {
                primary: { main: '#7aa7ff' },
                secondary: { main: '#5eead4' },
                background: { default: '#0f1115', paper: '#171a21' },
                // MUI's dark red with white text is 3.7:1; dark text on it is 5.7:1 (WCAG 1.4.3),
                // and the red itself stays light enough for error text on the dark background.
                error: { main: '#f44336', contrastText: 'rgba(0, 0, 0, 0.87)' },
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
        // Positioned, so screen-reader-only labels inside (absolutely positioned) are clipped by a
        // table that scrolls sideways instead of escaping it and widening the page on phones.
        MuiTableContainer: {
            styleOverrides: { root: { position: 'relative' } },
        },
        // Locked fields stay greyed, but what they say stays readable (WCAG 1.4.3): organizers
        // need to read the settings that can no longer change.
        MuiFormLabel: {
            styleOverrides: {
                root: ({ theme }) => ({
                    '&.Mui-disabled': { color: theme.vars.palette.text.secondary },
                }),
            },
        },
        MuiInputLabel: {
            styleOverrides: {
                root: ({ theme }) => ({
                    '&.Mui-disabled': { color: theme.vars.palette.text.secondary },
                }),
            },
        },
        MuiFormHelperText: {
            styleOverrides: {
                root: ({ theme }) => ({
                    '&.Mui-disabled': { color: theme.vars.palette.text.secondary },
                }),
            },
        },
        MuiFormControlLabel: {
            styleOverrides: {
                label: ({ theme }) => ({
                    '&.Mui-disabled': { color: theme.vars.palette.text.secondary },
                }),
            },
        },
    },
});
