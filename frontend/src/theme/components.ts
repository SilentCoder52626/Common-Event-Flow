import type { Components, CssVarsTheme, Theme as MuiTheme } from '@mui/material/styles';
import { champagne, elevation, ink, ivory, motion, radius, stone } from './tokens';

/** The theme as component overrides see it when CSS variables are on (`theme.vars` is set). */
type Theme = Omit<MuiTheme, 'components' | 'palette'> & CssVarsTheme;

const transition = (...properties: string[]): string =>
    properties.map((p) => `${p} ${motion.base} ${motion.easeOut}`).join(', ');

/**
 * Keyboard focus is drawn as an outline. Ripples are off app-wide, and MUI uses the ripple as its
 * focus cue, so every focusable ButtonBase gets this instead (WCAG 2.4.7).
 */
const focusRing = (theme: Theme) => ({
    outline: `2px solid ${theme.vars.palette.primary.main}`,
    outlineOffset: 2,
});

/** Locked fields stay greyed, but what they say stays readable (WCAG 1.4.3). */
const readableWhenDisabled = ({ theme }: { theme: Theme }) => ({
    '&.Mui-disabled': { color: theme.vars.palette.text.secondary },
});

export const components: Components<Theme> = {
    MuiCssBaseline: {
        styleOverrides: {
            html: {
                WebkitFontSmoothing: 'antialiased',
                MozOsxFontSmoothing: 'grayscale',
                textRendering: 'optimizeLegibility',
            },
            'h1, h2, h3': { textWrap: 'balance' },
            '::selection': { backgroundColor: champagne[300], color: ink[900] },
            // Gentler, not gone: state changes still show, without sliding or pulsing. Spinners
            // keep turning, because they are the only sign that something is still happening.
            '@media (prefers-reduced-motion: reduce)': {
                '*, *::before, *::after': {
                    transitionDuration: '0.01ms !important',
                    scrollBehavior: 'auto !important',
                },
                '.MuiSkeleton-root': { animation: 'none !important' },
            },
        },
    },

    MuiButtonBase: {
        defaultProps: { disableRipple: true },
        styleOverrides: {
            root: ({ theme }) => ({ '&.Mui-focusVisible': focusRing(theme) }),
        },
    },

    MuiButton: {
        defaultProps: { disableElevation: true },
        styleOverrides: {
            root: ({ theme }) => ({
                borderRadius: radius.pill,
                minHeight: 40,
                paddingInline: 18,
                transition: `${transition('background-color', 'border-color', 'color', 'box-shadow')}, transform ${motion.fast} ${motion.easeOut}`,
                // Feedback on press, not only on release.
                '&:active:not(.Mui-disabled)': { transform: 'scale(0.98)' },
                variants: [
                    {
                        props: { variant: 'contained', color: 'primary' },
                        style: {
                            '&:hover': { backgroundColor: ink[800] },
                            ...theme.applyStyles('dark', {
                                '&:hover': { backgroundColor: champagne[300] },
                            }),
                        },
                    },
                    {
                        props: { variant: 'outlined', color: 'primary' },
                        style: {
                            borderColor: stone[300],
                            '&:hover': {
                                borderColor: theme.vars.palette.text.primary,
                                backgroundColor: theme.vars.palette.action.hover,
                            },
                            ...theme.applyStyles('dark', {
                                borderColor: 'rgba(242, 238, 230, 0.28)',
                            }),
                        },
                    },
                    {
                        props: { variant: 'text' },
                        style: { paddingInline: 12 },
                    },
                ],
            }),
            sizeSmall: { minHeight: 32, paddingInline: 12, fontSize: '0.8125rem' },
            sizeLarge: { minHeight: 48, paddingInline: 24, fontSize: '1rem' },
        },
    },

    MuiIconButton: {
        styleOverrides: {
            root: { transition: transition('background-color', 'color') },
        },
    },

    MuiPaper: {
        styleOverrides: {
            rounded: { borderRadius: radius.lg },
        },
    },

    MuiCard: {
        defaultProps: { variant: 'outlined' },
    },

    MuiOutlinedInput: {
        styleOverrides: {
            root: ({ theme }) => ({
                borderRadius: radius.md,
                backgroundColor: theme.vars.palette.background.paper,
                '& .MuiOutlinedInput-notchedOutline': {
                    borderColor: stone[500],
                    transition: transition('border-color'),
                },
                '&:hover:not(.Mui-disabled):not(.Mui-error):not(.Mui-focused) .MuiOutlinedInput-notchedOutline':
                    { borderColor: theme.vars.palette.text.primary },
                '&.Mui-focused:not(.Mui-error) .MuiOutlinedInput-notchedOutline': {
                    borderColor: theme.vars.palette.primary.main,
                },
                ...theme.applyStyles('dark', {
                    '& .MuiOutlinedInput-notchedOutline': { borderColor: stone.dark500 },
                }),
            }),
        },
    },

    MuiFormLabel: { styleOverrides: { root: readableWhenDisabled } },
    MuiInputLabel: { styleOverrides: { root: readableWhenDisabled } },
    MuiFormHelperText: { styleOverrides: { root: readableWhenDisabled } },
    MuiFormControlLabel: { styleOverrides: { label: readableWhenDisabled } },

    MuiChip: {
        styleOverrides: {
            root: { borderRadius: radius.pill, fontWeight: 500 },
            outlined: ({ theme }) => ({
                borderColor: stone[300],
                ...theme.applyStyles('dark', { borderColor: 'rgba(242, 238, 230, 0.24)' }),
            }),
        },
    },

    MuiBackdrop: {
        styleOverrides: {
            root: {
                '&:not(.MuiBackdrop-invisible)': { backgroundColor: 'rgba(18, 17, 21, 0.52)' },
            },
        },
    },

    MuiDialog: {
        styleOverrides: {
            paper: ({ theme }) => ({
                borderRadius: radius.xl,
                backgroundImage: 'none',
                boxShadow: elevation.modal,
                // Phones: the dialog keeps a visible margin, so it still reads as a layer.
                [theme.breakpoints.down('sm')]: {
                    margin: 16,
                    width: 'calc(100% - 32px)',
                    maxHeight: 'calc(100% - 32px)',
                },
            }),
        },
    },
    MuiDialogTitle: {
        styleOverrides: {
            root: {
                fontSize: '1.25rem',
                fontWeight: 600,
                letterSpacing: '-0.01em',
                padding: '20px 24px 8px',
            },
        },
    },
    MuiDialogActions: {
        styleOverrides: { root: { padding: '12px 24px 20px' } },
    },

    MuiPopover: {
        styleOverrides: {
            paper: ({ theme }) => ({
                border: `1px solid ${theme.vars.palette.divider}`,
                boxShadow: elevation.overlay,
            }),
        },
    },
    MuiMenu: {
        styleOverrides: {
            paper: { marginTop: 6, minWidth: 200 },
            list: { padding: 6 },
        },
    },
    MuiMenuItem: {
        styleOverrides: {
            root: {
                borderRadius: radius.sm,
                minHeight: 44, // a comfortable target at every width
                '&.Mui-focusVisible': { outlineOffset: -2 },
            },
        },
    },
    MuiListItemButton: {
        styleOverrides: {
            root: { borderRadius: radius.sm, '&.Mui-focusVisible': { outlineOffset: -2 } },
        },
    },

    MuiTooltip: {
        styleOverrides: {
            tooltip: ({ theme }) => ({
                backgroundColor: ink[900],
                color: ivory[100],
                fontSize: '0.75rem',
                fontWeight: 500,
                borderRadius: radius.xs,
                padding: '6px 10px',
                ...theme.applyStyles('dark', { backgroundColor: '#F2EEE6', color: ink[900] }),
            }),
        },
    },

    // Positioned, so screen-reader-only labels inside (absolutely positioned) are clipped by a
    // table that scrolls sideways instead of escaping it and widening the page on phones.
    MuiTableContainer: {
        styleOverrides: { root: { position: 'relative' } },
    },
    MuiTableCell: {
        styleOverrides: {
            root: ({ theme }) => ({
                borderColor: theme.vars.palette.divider,
                fontVariantNumeric: 'tabular-nums',
            }),
            head: ({ theme }) => ({
                fontWeight: 600,
                fontSize: '0.8125rem',
                color: theme.vars.palette.text.secondary,
                backgroundColor: theme.vars.palette.action.hover,
            }),
        },
    },

    MuiTabs: {
        styleOverrides: {
            indicator: { height: 2, borderRadius: 2 },
        },
    },
    MuiTab: {
        styleOverrides: {
            root: ({ theme }) => ({
                textTransform: 'none',
                fontWeight: 500,
                fontSize: '0.9375rem',
                minHeight: 48,
                '&.Mui-selected': { color: theme.vars.palette.text.primary, fontWeight: 600 },
                '&.Mui-focusVisible': { outlineOffset: -2 },
            }),
        },
    },

    MuiAlert: {
        styleOverrides: { root: { borderRadius: radius.md } },
    },

    MuiLink: {
        styleOverrides: {
            root: ({ theme }) => ({
                textUnderlineOffset: '0.2em',
                textDecorationThickness: '1px',
                transition: transition('text-decoration-color', 'color'),
                '&:hover': { textDecorationColor: 'currentColor' },
                '&:focus-visible': { ...focusRing(theme), borderRadius: 2 },
            }),
        },
    },

    MuiPaginationItem: {
        styleOverrides: { root: { borderRadius: radius.pill } },
    },

    MuiSkeleton: {
        styleOverrides: { rounded: { borderRadius: radius.sm } },
    },

    MuiLinearProgress: {
        styleOverrides: { root: { borderRadius: radius.pill } },
    },

    MuiDrawer: {
        styleOverrides: { paper: { backgroundImage: 'none' } },
    },
};
