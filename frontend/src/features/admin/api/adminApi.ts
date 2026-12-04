import { apiClient } from '@/lib/apiClient';
import type {
    AdminBooking,
    AdminBookingDetail,
    AdminCategory,
    AdminEvent,
    AdminPayment,
    AdminPaymentDetail,
    AdminRefund,
    AdminUser,
    AdminUserDetail,
    AuditEntry,
    AuditQuery,
    BookingQuery,
    CategoryInput,
    EventQuery,
    ModerationAction,
    Page,
    PaymentExceptions,
    PaymentQuery,
    PlatformSettings,
    RefundInput,
    SettingsInput,
    UserQuery,
    UserStatus,
    AssignableRole,
} from '../types';

export const listPageSize = 20;
export const auditPageSize = 50;

/** Drops empty filters so the address and the request carry only what was chosen. */
const params = (query: object, page: number, pageSize: number): Record<string, unknown> => ({
    ...Object.fromEntries(Object.entries(query).filter(([, v]) => v !== undefined && v !== '')),
    page,
    pageSize,
});

const id = (value: string): string => encodeURIComponent(value);

export const adminApi = {
    async listCategories(): Promise<AdminCategory[]> {
        const { data } = await apiClient.get<AdminCategory[]>('/admin/categories');
        return data;
    },

    async createCategory(input: CategoryInput): Promise<AdminCategory> {
        const { data } = await apiClient.post<AdminCategory>('/admin/categories', input);
        return data;
    },

    async updateCategory(categoryId: string, input: CategoryInput): Promise<AdminCategory> {
        const { data } = await apiClient.put<AdminCategory>(
            `/admin/categories/${id(categoryId)}`,
            input,
        );
        return data;
    },

    async listUsers(query: UserQuery, page: number): Promise<Page<AdminUser>> {
        const { data } = await apiClient.get<Page<AdminUser>>('/admin/users', {
            params: params(query, page, listPageSize),
        });
        return data;
    },

    async getUser(userId: string): Promise<AdminUserDetail> {
        const { data } = await apiClient.get<AdminUserDetail>(`/admin/users/${id(userId)}`);
        return data;
    },

    async setUserStatus(
        userId: string,
        status: UserStatus,
        reason: string,
    ): Promise<AdminUserDetail> {
        const { data } = await apiClient.patch<AdminUserDetail>(
            `/admin/users/${id(userId)}/status`,
            {
                status,
                reason,
            },
        );
        return data;
    },

    async setUserRole(
        userId: string,
        role: AssignableRole,
        reason: string,
    ): Promise<AdminUserDetail> {
        const { data } = await apiClient.put<AdminUserDetail>(`/admin/users/${id(userId)}/role`, {
            role,
            reason,
        });
        return data;
    },

    async listEvents(query: EventQuery, page: number): Promise<Page<AdminEvent>> {
        const { data } = await apiClient.get<Page<AdminEvent>>('/admin/events', {
            params: params(query, page, listPageSize),
        });
        return data;
    },

    async moderateEvent(
        eventId: string,
        action: ModerationAction,
        reason: string,
    ): Promise<AdminEvent> {
        const { data } = await apiClient.post<AdminEvent>(`/admin/events/${id(eventId)}/moderate`, {
            action,
            reason,
        });
        return data;
    },

    async listBookings(query: BookingQuery, page: number): Promise<Page<AdminBooking>> {
        const { data } = await apiClient.get<Page<AdminBooking>>('/admin/bookings', {
            params: params(query, page, listPageSize),
        });
        return data;
    },

    async getBooking(bookingId: string): Promise<AdminBookingDetail> {
        const { data } = await apiClient.get<AdminBookingDetail>(
            `/admin/bookings/${id(bookingId)}`,
        );
        return data;
    },

    async listPayments(query: PaymentQuery, page: number): Promise<Page<AdminPayment>> {
        const { data } = await apiClient.get<Page<AdminPayment>>('/admin/payments', {
            params: params(query, page, listPageSize),
        });
        return data;
    },

    async getPayment(paymentId: string): Promise<AdminPaymentDetail> {
        const { data } = await apiClient.get<AdminPaymentDetail>(
            `/admin/payments/${id(paymentId)}`,
        );
        return data;
    },

    async refundPayment(paymentId: string, input: RefundInput): Promise<AdminRefund> {
        const { data } = await apiClient.post<AdminRefund>(
            `/admin/payments/${id(paymentId)}/refunds`,
            input,
        );
        return data;
    },

    async paymentExceptions(): Promise<PaymentExceptions> {
        const { data } = await apiClient.get<PaymentExceptions>('/admin/payments/exceptions');
        return data;
    },

    async listAudit(query: AuditQuery, page: number): Promise<Page<AuditEntry>> {
        const { data } = await apiClient.get<Page<AuditEntry>>('/admin/audit-logs', {
            params: params(query, page, auditPageSize),
        });
        return data;
    },

    async auditActions(): Promise<string[]> {
        const { data } = await apiClient.get<string[]>('/admin/audit-logs/actions');
        return data;
    },

    async getSettings(): Promise<PlatformSettings> {
        const { data } = await apiClient.get<PlatformSettings>('/admin/settings');
        return data;
    },

    async updateSettings(input: SettingsInput): Promise<PlatformSettings> {
        const { data } = await apiClient.put<PlatformSettings>('/admin/settings', input);
        return data;
    },
};

export const adminKeys = {
    all: ['admin'] as const,
    categories: ['admin', 'categories'] as const,
    users: (query: UserQuery, page: number) => ['admin', 'users', 'list', query, page] as const,
    user: (userId: string) => ['admin', 'users', 'detail', userId] as const,
    userLists: ['admin', 'users', 'list'] as const,
    events: (query: EventQuery, page: number) => ['admin', 'events', query, page] as const,
    eventsAll: ['admin', 'events'] as const,
    bookings: (query: BookingQuery, page: number) =>
        ['admin', 'bookings', 'list', query, page] as const,
    booking: (bookingId: string) => ['admin', 'bookings', 'detail', bookingId] as const,
    bookingsAll: ['admin', 'bookings'] as const,
    payments: (query: PaymentQuery, page: number) =>
        ['admin', 'payments', 'list', query, page] as const,
    payment: (paymentId: string) => ['admin', 'payments', 'detail', paymentId] as const,
    paymentsAll: ['admin', 'payments'] as const,
    exceptions: ['admin', 'payments', 'exceptions'] as const,
    audit: (query: AuditQuery, page: number) => ['admin', 'audit', 'list', query, page] as const,
    auditActions: ['admin', 'audit', 'actions'] as const,
    auditAll: ['admin', 'audit'] as const,
    settings: ['admin', 'settings'] as const,
};
