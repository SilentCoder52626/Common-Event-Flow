import { apiClient } from '@/lib/apiClient';
import type {
    AcceptedResponse,
    AccountTokenRequest,
    AuthResponse,
    AuthUser,
    LoginRequest,
    RegisterRequest,
    ResetPasswordRequest,
} from '../types';

// Auth endpoints never trigger the client's automatic refresh-and-retry: a 401 from them is the
// answer itself (wrong password, ended session), not an expired access token.
const noAutoRefresh = { skipAuthRefresh: true } as const;

export const authApi = {
    async register(body: RegisterRequest): Promise<AuthUser> {
        const { data } = await apiClient.post<AuthUser>('/auth/register', body, noAutoRefresh);
        return data;
    },

    async login(body: LoginRequest): Promise<AuthResponse> {
        const { data } = await apiClient.post<AuthResponse>('/auth/login', body, noAutoRefresh);
        return data;
    },

    /** Uses the HttpOnly refresh cookie; the browser sends it automatically (same origin). */
    async refresh(): Promise<AuthResponse> {
        const { data } = await apiClient.post<AuthResponse>(
            '/auth/refresh',
            undefined,
            noAutoRefresh,
        );
        return data;
    },

    async logout(): Promise<void> {
        await apiClient.post('/auth/logout', undefined, noAutoRefresh);
    },

    async verifyEmail(body: AccountTokenRequest): Promise<void> {
        await apiClient.post('/auth/verify-email', body, noAutoRefresh);
    },

    async resendVerification(email: string): Promise<AcceptedResponse> {
        const { data } = await apiClient.post<AcceptedResponse>(
            '/auth/resend-verification',
            { email },
            noAutoRefresh,
        );
        return data;
    },

    async forgotPassword(email: string): Promise<AcceptedResponse> {
        const { data } = await apiClient.post<AcceptedResponse>(
            '/auth/forgot-password',
            { email },
            noAutoRefresh,
        );
        return data;
    },

    async resetPassword(body: ResetPasswordRequest): Promise<void> {
        await apiClient.post('/auth/reset-password', body, noAutoRefresh);
    },
};
