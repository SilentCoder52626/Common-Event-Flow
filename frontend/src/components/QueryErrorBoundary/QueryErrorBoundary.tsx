import { Alert, Button } from '@mui/material';
import { QueryErrorResetBoundary } from '@tanstack/react-query';
import React from 'react';
import { toApiError } from '@/lib/apiError';

interface BoundaryProps {
    children: React.ReactNode;
    onReset: () => void;
    fallbackTitle: string;
}

interface BoundaryState {
    error: unknown;
}

class ErrorBoundary extends React.Component<BoundaryProps, BoundaryState> {
    override state: BoundaryState = { error: null };

    static getDerivedStateFromError(error: unknown): BoundaryState {
        return { error };
    }

    private readonly reset = (): void => {
        this.props.onReset();
        this.setState({ error: null });
    };

    override render(): React.ReactNode {
        if (this.state.error === null) {
            return this.props.children;
        }
        const apiError = toApiError(this.state.error);
        return (
            <Alert
                severity='error'
                action={
                    <Button color='inherit' size='small' onClick={this.reset}>
                        Try again
                    </Button>
                }
            >
                <strong>{this.props.fallbackTitle}</strong> {apiError.message}
                {apiError.traceId ? ` (reference: ${apiError.traceId})` : null}
            </Alert>
        );
    }
}

interface QueryErrorBoundaryProps {
    children: React.ReactNode;
    fallbackTitle?: string;
}

/**
 * Catches errors thrown by `useSuspenseQuery` below it and offers a retry that refetches.
 * Shows the server trace ID so users can quote it to support.
 */
export const QueryErrorBoundary: React.FC<QueryErrorBoundaryProps> = ({
    children,
    fallbackTitle = 'Could not load this section.',
}) => (
    <QueryErrorResetBoundary>
        {({ reset }) => (
            <ErrorBoundary onReset={reset} fallbackTitle={fallbackTitle}>
                {children}
            </ErrorBoundary>
        )}
    </QueryErrorResetBoundary>
);

export default QueryErrorBoundary;
