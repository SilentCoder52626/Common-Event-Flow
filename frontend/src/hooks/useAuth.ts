import { useContext } from 'react';
import { AuthContext, type AuthContextValue } from '~features/auth/context/authContext';

/** The current session. Must be used inside <AuthProvider>. */
export function useAuth(): AuthContextValue {
    const auth = useContext(AuthContext);
    if (!auth) {
        throw new Error('useAuth must be used inside <AuthProvider>.');
    }
    return auth;
}
