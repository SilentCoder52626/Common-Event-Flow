/**
 * Hides content visually but keeps it for screen readers (e.g. a table's "Actions" header).
 * Sizes are strings on purpose: in MUI's `sx`, a number ≤ 1 means a fraction, so `width: 1` would
 * be 100% (it was, and every hidden label stretched its container).
 */
export const visuallyHidden = {
    position: 'absolute',
    width: '1px',
    height: '1px',
    padding: 0,
    margin: '-1px',
    border: 0,
    overflow: 'hidden',
    clip: 'rect(0 0 0 0)',
    clipPath: 'inset(50%)',
    whiteSpace: 'nowrap',
} as const;
