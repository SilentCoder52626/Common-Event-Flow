import type { QueryClient } from '@tanstack/react-query';

/** Dependencies every route loader can use (e.g. to prefetch queries). */
export interface RouterContext {
    queryClient: QueryClient;
}
