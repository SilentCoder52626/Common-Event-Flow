import { z } from 'zod';

export const reasonMin = 10;
export const reasonMax = 500;

/** Every consequential admin action carries a reason; it is kept in the audit log. */
export const reasonField = z
    .string()
    .trim()
    .min(reasonMin, `At least ${reasonMin} characters, so the log explains it later`)
    .max(reasonMax, `At most ${reasonMax} characters`);
