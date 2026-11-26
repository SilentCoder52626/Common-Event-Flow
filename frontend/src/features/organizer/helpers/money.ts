/** "NPR 1,500.00", "Free"; uses the currency's own decimal places. */
export function formatMoney(amount: number, currencyCode: string): string {
    try {
        return new Intl.NumberFormat(undefined, {
            style: 'currency',
            currency: currencyCode,
        }).format(amount);
    } catch {
        return `${currencyCode} ${amount}`;
    }
}

/** True when the amount has at most `decimals` decimal places, as the server requires. */
export function fitsDecimals(value: string, decimals: number): boolean {
    const [, fraction = ''] = value.trim().split('.');
    return fraction.length <= decimals;
}
