import { useContext } from 'react';
import { SnackbarContext, type SnackbarApi } from '~components/Snackbar/snackbarContext';

/** Show user notifications. Must be used inside `SnackbarProvider`. */
export function useMuiSnackbar(): SnackbarApi {
    const api = useContext(SnackbarContext);
    if (!api) {
        throw new Error('useMuiSnackbar must be used inside <SnackbarProvider>.');
    }
    return api;
}
