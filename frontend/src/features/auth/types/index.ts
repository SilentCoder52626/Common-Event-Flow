/** Signed-in user as returned by the auth endpoints (backend UserResponse). */
export interface AuthUser {
    id: string;
    email: string;
    name: string;
    emailConfirmed: boolean;
    roles: string[];
}

/** Sign-in / refresh response. The refresh token itself is an HttpOnly cookie, never in JS. */
export interface AuthResponse {
    accessToken: string;
    tokenType: 'Bearer';
    expiresAtUtc: string;
    /** Seconds until the access token expires. */
    expiresIn: number;
    sessionId: string;
    user: AuthUser;
}

export interface AcceptedResponse {
    message: string;
}

export interface RegisterRequest {
    name: string;
    email: string;
    password: string;
}

export interface LoginRequest {
    email: string;
    password: string;
}

export interface AccountTokenRequest {
    userId: string;
    token: string;
}

export interface ResetPasswordRequest extends AccountTokenRequest {
    newPassword: string;
}

/** Stable backend error codes the auth screens react to. */
export const AuthErrorCodes = {
    InvalidCredentials: 'INVALID_CREDENTIALS',
    EmailNotConfirmed: 'EMAIL_NOT_CONFIRMED',
    AccountLocked: 'ACCOUNT_LOCKED',
    EmailAlreadyRegistered: 'EMAIL_ALREADY_REGISTERED',
    InvalidOrExpiredToken: 'INVALID_OR_EXPIRED_TOKEN',
    InvalidRefreshToken: 'INVALID_REFRESH_TOKEN',
    RefreshTokenRotated: 'REFRESH_TOKEN_ROTATED',
    RateLimited: 'RATE_LIMITED',
} as const;
