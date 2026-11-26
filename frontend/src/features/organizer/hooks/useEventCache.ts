import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';
import { organizerEventKeys } from '../api/organizerEventsApi';
import type { OrganizerEvent } from '../types';

/**
 * Stores an event the server just returned. Every change (details, location, status) renews the
 * event's version, so the cached copy must always be the latest response, or the next edit would
 * be refused as stale.
 */
export function useEventCache(): (event: OrganizerEvent) => Promise<void> {
    const queryClient = useQueryClient();
    return useCallback(
        async (event: OrganizerEvent) => {
            queryClient.setQueryData(organizerEventKeys.detail(event.id), event);
            await queryClient.invalidateQueries({ queryKey: organizerEventKeys.lists() });
        },
        [queryClient],
    );
}
