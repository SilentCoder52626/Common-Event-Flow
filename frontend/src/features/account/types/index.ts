/** GET/PUT /users/me (backend ProfileResponse). */
export interface Profile {
    id: string;
    email: string;
    emailConfirmed: boolean;
    name: string;
    phoneNumber: string | null;
    roles: string[];
    createdAtUtc: string;
}

export interface UpdateProfileRequest {
    name: string;
    phoneNumber: string | null;
}

/** GET /users/me/sessions item. */
export interface Session {
    id: string;
    createdAtUtc: string;
    lastUsedAtUtc: string;
    expiresAtUtc: string;
    userAgent: string | null;
    ipAddress: string | null;
    isCurrent: boolean;
}
