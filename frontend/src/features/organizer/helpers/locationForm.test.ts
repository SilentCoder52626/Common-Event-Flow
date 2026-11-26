import { draftEvent } from '../testing/fixtures';
import {
    countryName,
    locationFormSchema,
    locationFromEvent,
    toLocationRequest,
    type LocationFormValues,
} from './locationForm';

const venue = {
    venueName: 'Hotel Annapurna',
    addressLine: 'Durbar Marg',
    city: 'Kathmandu',
    region: '',
    countryCode: 'np',
    latitude: '27.7172',
    longitude: '85.324',
    venueInstructions: '',
};
const online = { platform: 'Zoom', joinUrl: 'https://zoom.us/j/123', joinInstructions: '' };
const values = (overrides: Partial<LocationFormValues>): LocationFormValues => ({
    ...locationFromEvent(draftEvent()),
    ...venue,
    ...online,
    ...overrides,
});
const errorsOf = (v: LocationFormValues): string[] => {
    const result = locationFormSchema.safeParse(v);
    return result.success ? [] : result.error.issues.map((i) => i.path.join('.')).sort();
};

describe('location form', () => {
    it('sends only what the mode uses', () => {
        expect(toLocationRequest(values({ mode: 'Physical' }))).toEqual({
            mode: 'Physical',
            venue: {
                venueName: 'Hotel Annapurna',
                addressLine: 'Durbar Marg',
                city: 'Kathmandu',
                region: null,
                countryCode: 'NP',
                latitude: 27.7172,
                longitude: 85.324,
                instructions: null,
            },
            online: null,
        });
        expect(toLocationRequest(values({ mode: 'Online' }))).toEqual({
            mode: 'Online',
            venue: null,
            online: { platform: 'Zoom', joinUrl: 'https://zoom.us/j/123', joinInstructions: null },
        });
        const hybrid = toLocationRequest(values({ mode: 'Hybrid' }));
        expect(hybrid.venue).not.toBeNull();
        expect(hybrid.online).not.toBeNull();
    });

    it('requires the venue for in-person events and the platform for online ones', () => {
        const blank = { venueName: '', addressLine: '', city: '', countryCode: '', platform: '' };
        expect(errorsOf(values({ mode: 'Physical', ...blank }))).toEqual([
            'addressLine',
            'city',
            'countryCode',
            'venueName',
        ]);
        expect(errorsOf(values({ mode: 'Online', ...blank }))).toEqual(['platform']);
    });

    it('checks coordinates and the join link', () => {
        expect(errorsOf(values({ latitude: '27.7', longitude: '' }))).toEqual(['longitude']);
        expect(errorsOf(values({ latitude: '91', longitude: '85' }))).toEqual(['latitude']);
        expect(errorsOf(values({ mode: 'Online', joinUrl: 'http://zoom.us/j/1' }))).toEqual([
            'joinUrl',
        ]);
        expect(errorsOf(values({ mode: 'Online', joinUrl: '' }))).toEqual([]);
    });

    it('starts from the event’s saved location, defaulting the country to Nepal', () => {
        expect(locationFromEvent(draftEvent())).toMatchObject({
            mode: 'Physical',
            countryCode: 'NP',
            venueName: '',
        });
        expect(
            locationFromEvent(
                draftEvent({
                    mode: 'Online',
                    online: {
                        platform: 'GoogleMeet',
                        joinUrl: 'https://meet.google.com/x',
                        joinInstructions: null,
                    },
                }),
            ),
        ).toMatchObject({
            mode: 'Online',
            platform: 'GoogleMeet',
            joinUrl: 'https://meet.google.com/x',
        });
    });

    it('names countries from their codes', () => {
        expect(countryName('np')).toBe('Nepal');
        expect(countryName('N')).toBeNull();
    });
});
