import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { notificationKeys, notificationsApi } from '../api/notificationsApi';

/** How often the bell asks for news while the tab is open (it also asks when the tab regains focus). */
export const unreadPollMs = 60_000;

export function useUnreadCount(enabled: boolean) {
    return useQuery({
        queryKey: notificationKeys.unreadCount,
        queryFn: () => notificationsApi.unreadCount(),
        enabled,
        refetchInterval: unreadPollMs,
        refetchOnWindowFocus: true,
        staleTime: 15_000,
    });
}

/** Marking read refreshes every inbox view and the bell. */
export function useMarkRead() {
    const queryClient = useQueryClient();
    const done = () => queryClient.invalidateQueries({ queryKey: notificationKeys.all });
    const markRead = useMutation({
        mutationFn: (id: string) => notificationsApi.markRead(id),
        onSuccess: done,
    });
    const markAllRead = useMutation({
        mutationFn: () => notificationsApi.markAllRead(),
        onSuccess: done,
    });
    return { markRead, markAllRead };
}
