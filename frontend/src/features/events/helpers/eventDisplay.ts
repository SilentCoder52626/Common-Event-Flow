import { countryName } from '~features/organizer/helpers/locationForm';
import { formatMoney } from '~features/organizer/helpers/money';
import type { EventCard } from '../types';

/** "12 left", "No places left", or null when there is no limit or nothing is known. */
export const placesText = (left: number | null | undefined): string | null =>
    left === null || left === undefined
        ? null
        : left === 0
          ? 'No places left'
          : `${left.toLocaleString()} left`;

/** "Free", "From NPR 500.00", or null when no price is set up yet. */
export function cardPrice(card: Pick<EventCard, 'fromPrice' | 'currencyCode'>): string | null {
    if (card.fromPrice === null || card.currencyCode === null) return null;
    return card.fromPrice === 0 ? 'Free' : `From ${formatMoney(card.fromPrice, card.currencyCode)}`;
}

/** Where it happens, in a few words: "Pokhara, Nepal", "Online", "Kathmandu, Nepal · Online". */
export function cardPlace(card: Pick<EventCard, 'mode' | 'city' | 'countryCode'>): string {
    const where = [
        card.city,
        card.countryCode ? (countryName(card.countryCode) ?? card.countryCode) : null,
    ]
        .filter(Boolean)
        .join(', ');
    if (card.mode === 'Online') return 'Online';
    if (card.mode === 'Hybrid') return where ? `${where} · Online` : 'In person and online';
    return where || 'In person';
}
