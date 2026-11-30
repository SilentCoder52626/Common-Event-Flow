import { Button, type ButtonProps } from '@mui/material';
import { createLink } from '@tanstack/react-router';
import React from 'react';

/**
 * An MUI button that is a router link, with typed `to`, `params` and `search` (plain
 * `component={Link}` loses the route types once params are involved).
 */
// eslint-disable-next-line react-refresh/only-export-components -- createLink returns a component; the rule cannot tell
export const ButtonLink = createLink(
    React.forwardRef<HTMLAnchorElement, ButtonProps<'a'>>((props, ref) => (
        <Button component='a' ref={ref} {...props} />
    )),
);

export default ButtonLink;
