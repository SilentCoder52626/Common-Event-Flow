/** Sections of the event workspace, addressable as `?tab=…` (details is the default). */
export const workspaceTabs = [
    'details',
    'location',
    'tickets',
    'slots',
    'media',
    'policy',
    'attendees',
    'preview',
] as const;
export type WorkspaceTab = (typeof workspaceTabs)[number];
