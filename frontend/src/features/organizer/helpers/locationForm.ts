import { z } from 'zod';
import type { EventMode, MeetingPlatform, OrganizerEvent, SetLocationRequest } from '../types';

/** Limits mirrored from the backend (EventVenue, EventOnlineAccess). */
export const LocationLimits = {
    venueName: 150,
    addressLine: 250,
    city: 100,
    region: 100,
    instructions: 1000,
    joinUrl: 500,
    joinInstructions: 1000,
} as const;

export const meetingPlatformLabels: Record<MeetingPlatform, string> = {
    Zoom: 'Zoom',
    GoogleMeet: 'Google Meet',
    MicrosoftTeams: 'Microsoft Teams',
    YouTubeLive: 'YouTube Live',
    Other: 'Other',
};

const text = (max: number) =>
    z.string().trim().max(max, `At most ${max.toLocaleString()} characters`);
const coordinate = (limit: number) =>
    z
        .string()
        .trim()
        .refine((v) => v === '' || (/^-?\d+(\.\d+)?$/.test(v) && Math.abs(Number(v)) <= limit), {
            message: `A number from -${limit} to ${limit}`,
        });

export const locationFormSchema = z
    .object({
        mode: z.enum(['Physical', 'Online', 'Hybrid']),
        venueName: text(LocationLimits.venueName),
        addressLine: text(LocationLimits.addressLine),
        city: text(LocationLimits.city),
        region: text(LocationLimits.region),
        countryCode: z.string().trim(),
        latitude: coordinate(90),
        longitude: coordinate(180),
        venueInstructions: text(LocationLimits.instructions),
        platform: z.string(),
        joinUrl: text(LocationLimits.joinUrl),
        joinInstructions: text(LocationLimits.joinInstructions),
    })
    .superRefine((v, ctx) => {
        const add = (path: string, message: string): void => {
            ctx.addIssue({ code: 'custom', path: [path], message });
        };
        if (v.mode !== 'Online') {
            if (!v.venueName) add('venueName', 'Enter the venue name');
            if (!v.addressLine) add('addressLine', 'Enter the address');
            if (!v.city) add('city', 'Enter the city');
            if (!/^[A-Za-z]{2}$/.test(v.countryCode)) add('countryCode', 'Two letters, e.g. NP');
            if ((v.latitude === '') !== (v.longitude === ''))
                add('longitude', 'Give both coordinates, or neither');
        }
        if (v.mode !== 'Physical') {
            if (!v.platform) add('platform', 'Choose the meeting platform');
            if (v.joinUrl && !/^https:\/\/[^\s]+\.[^\s]+/i.test(v.joinUrl)) {
                add('joinUrl', 'Must be an https:// link');
            }
        }
    });

export type LocationFormValues = z.infer<typeof locationFormSchema>;

/** Server field names (dotted) → form field names, for showing server errors in place. */
export const locationServerFields: Record<string, keyof LocationFormValues> = {
    mode: 'mode',
    'venue.venueName': 'venueName',
    'venue.addressLine': 'addressLine',
    'venue.city': 'city',
    'venue.region': 'region',
    'venue.countryCode': 'countryCode',
    'venue.latitude': 'latitude',
    'venue.longitude': 'longitude',
    'venue.instructions': 'venueInstructions',
    'online.platform': 'platform',
    'online.joinUrl': 'joinUrl',
    'online.joinInstructions': 'joinInstructions',
};

export function locationFromEvent(
    event: OrganizerEvent,
    defaultCountry = 'NP',
): LocationFormValues {
    const v = event.venue;
    const o = event.online;
    return {
        mode: event.mode,
        venueName: v?.venueName ?? '',
        addressLine: v?.addressLine ?? '',
        city: v?.city ?? '',
        region: v?.region ?? '',
        countryCode: v?.countryCode ?? defaultCountry,
        latitude: v?.latitude?.toString() ?? '',
        longitude: v?.longitude?.toString() ?? '',
        venueInstructions: v?.instructions ?? '',
        platform: o?.platform ?? '',
        joinUrl: o?.joinUrl ?? '',
        joinInstructions: o?.joinInstructions ?? '',
    };
}

const orNull = (value: string): string | null => (value.trim() === '' ? null : value.trim());

/** Only the parts the mode uses are sent: the server rejects a venue for online events, and so on. */
export function toLocationRequest(v: LocationFormValues): SetLocationRequest {
    const mode = v.mode as EventMode;
    return {
        mode,
        venue:
            mode === 'Online'
                ? null
                : {
                      venueName: v.venueName.trim(),
                      addressLine: v.addressLine.trim(),
                      city: v.city.trim(),
                      region: orNull(v.region),
                      countryCode: v.countryCode.trim().toUpperCase(),
                      latitude: v.latitude.trim() === '' ? null : Number(v.latitude),
                      longitude: v.longitude.trim() === '' ? null : Number(v.longitude),
                      instructions: orNull(v.venueInstructions),
                  },
        online:
            mode === 'Physical'
                ? null
                : {
                      platform: v.platform as MeetingPlatform,
                      joinUrl: orNull(v.joinUrl),
                      joinInstructions: orNull(v.joinInstructions),
                  },
    };
}

/** "NP" → "Nepal", using the browser's own region names. */
export function countryName(code: string): string | null {
    if (!/^[A-Za-z]{2}$/.test(code)) return null;
    try {
        const name = new Intl.DisplayNames(undefined, { type: 'region' }).of(code.toUpperCase());
        return name && name !== code.toUpperCase() ? name : null;
    } catch {
        return null;
    }
}
