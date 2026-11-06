import type { QueryClient } from '@tanstack/react-query';
import type { AuthContextValue } from '~features/auth/context/authContext';

/** Dependencies every route can use: in loaders, and in beforeLoad guards (auth). */
export interface RouterContext {
    queryClient: QueryClient;
    auth: AuthContextValue;
}
