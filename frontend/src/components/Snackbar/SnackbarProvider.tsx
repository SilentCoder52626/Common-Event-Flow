import { Alert, Snackbar } from '@mui/material';
import React, { useCallback, useMemo, useState } from 'react';
import { SnackbarContext, type SnackbarApi, type SnackbarSeverity } from './snackbarContext';

interface SnackbarMessage {
    key: number;
    message: string;
    severity: SnackbarSeverity;
}

const AUTO_HIDE_MS: Record<SnackbarSeverity, number | null> = {
    success: 4000,
    info: 5000,
    warning: 7000,
    error: null, // errors stay until dismissed, so they are not missed
};

/** App-wide notifications. Use through the `useMuiSnackbar` hook. */
export const SnackbarProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
    const [current, setCurrent] = useState<SnackbarMessage | null>(null);

    const show = useCallback((message: string, severity: SnackbarSeverity) => {
        setCurrent({ key: Date.now(), message, severity });
    }, []);

    const api = useMemo<SnackbarApi>(
        () => ({
            showSuccess: (message) => show(message, 'success'),
            showError: (message) => show(message, 'error'),
            showInfo: (message) => show(message, 'info'),
            showWarning: (message) => show(message, 'warning'),
        }),
        [show],
    );

    const handleClose = useCallback((_event?: unknown, reason?: string) => {
        if (reason !== 'clickaway') {
            setCurrent(null);
        }
    }, []);

    return (
        <SnackbarContext.Provider value={api}>
            {children}
            <Snackbar
                key={current?.key}
                open={current !== null}
                autoHideDuration={current ? AUTO_HIDE_MS[current.severity] : null}
                onClose={handleClose}
                anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}
            >
                {current ? (
                    <Alert
                        onClose={handleClose}
                        severity={current.severity}
                        variant='filled'
                        sx={{ width: '100%' }}
                    >
                        {current.message}
                    </Alert>
                ) : undefined}
            </Snackbar>
        </SnackbarContext.Provider>
    );
};

export default SnackbarProvider;
