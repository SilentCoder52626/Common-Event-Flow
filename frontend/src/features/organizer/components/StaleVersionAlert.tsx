import { Alert, Button } from '@mui/material';
import React from 'react';

/** Shown when the server answers STALE_VERSION: someone changed the item since it was opened. */
export const StaleVersionAlert: React.FC<{ what: string; onLoadLatest: () => void }> = ({
    what,
    onLoadLatest,
}) => (
    <Alert
        severity='warning'
        action={
            <Button color='inherit' size='small' onClick={onLoadLatest}>
                Load latest
            </Button>
        }
    >
        This {what} was changed elsewhere since you opened it. Load the latest version, then make
        your change again.
    </Alert>
);

export default StaleVersionAlert;
