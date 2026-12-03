import { Link as MuiLink } from '@mui/material';
import { createLink } from '@tanstack/react-router';

/**
 * An MUI text link that is a router link, with typed `to`, `params` and `search` (plain
 * `component={Link}` loses the route types once params are involved).
 */
// eslint-disable-next-line react-refresh/only-export-components -- createLink returns a component; the rule cannot tell
export const TextLink = createLink(MuiLink);

export default TextLink;
