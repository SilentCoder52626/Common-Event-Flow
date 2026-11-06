import { z } from 'zod';

/**
 * Mirrors the server's IdentityPolicy so people see problems while typing. The server remains
 * the authority and re-checks everything.
 */
export const PASSWORD_MIN_LENGTH = 10;
export const PASSWORD_MAX_LENGTH = 128;
const MIN_UNIQUE_CHARS = 4;

export interface PasswordRule {
    id: string;
    label: string;
    test: (password: string) => boolean;
}

export const passwordRules: PasswordRule[] = [
    {
        id: 'length',
        label: `At least ${PASSWORD_MIN_LENGTH} characters`,
        test: (p) => p.length >= PASSWORD_MIN_LENGTH,
    },
    { id: 'upper', label: 'An upper-case letter', test: (p) => /[A-Z]/.test(p) },
    { id: 'lower', label: 'A lower-case letter', test: (p) => /[a-z]/.test(p) },
    { id: 'digit', label: 'A number', test: (p) => /[0-9]/.test(p) },
    {
        id: 'unique',
        label: `At least ${MIN_UNIQUE_CHARS} different characters`,
        test: (p) => new Set(p).size >= MIN_UNIQUE_CHARS,
    },
];

export const newPasswordSchema = z
    .string()
    .max(PASSWORD_MAX_LENGTH, `At most ${PASSWORD_MAX_LENGTH} characters`)
    .refine(
        (p) => passwordRules.every((rule) => rule.test(p)),
        'Choose a password that meets every rule below',
    );
