import { z } from 'zod';

/**
 * Validate without generating code. zod otherwise probes whether `new Function` is allowed, and
 * under the app's content policy (no eval) browsers report that probe as a violation even though
 * zod handles the refusal. Imported first in main.tsx, before any schema is used.
 */
z.config({ jitless: true });
