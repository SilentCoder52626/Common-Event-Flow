import { Alert, AlertTitle } from '@mui/material';
import React from 'react';
import { toApiError } from '@/lib/apiError';

interface ApiErrorAlertProps {
    error: unknown;
    title?: string;
    /** Optional action, e.g. a retry or "resend" button. */
    action?: React.ReactNode;
}

/** Shows a server error with its trace reference, so users can quote it to support. */
export const ApiErrorAlert: React.FC<ApiErrorAlertProps> = ({ error, title, action }) => {
    if (!error) {
        return null;
    }
    const apiError = toApiError(error);
    return (
        <Alert severity='error' action={action} role='alert'>
            {title ? <AlertTitle>{title}</AlertTitle> : null}
            {apiError.message}
            {apiError.traceId ? (
                <span style={{ display: 'block', fontSize: '0.8em', opacity: 0.8, marginTop: 4 }}>
                    Reference: {apiError.traceId}
                </span>
            ) : null}
        </Alert>
    );
};

export default ApiErrorAlert;
