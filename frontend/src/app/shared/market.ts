import { Pipe, PipeTransform } from '@angular/core';

/**
 * Display name for a market code from the API, e.g. "HongKong" → "Hong Kong".
 * The API keeps stable enum codes (part of the contract); spacing is purely presentation.
 */
export function marketLabel(market: string | null | undefined): string {
  return (market ?? '').replace(/([a-z])([A-Z])/g, '$1 $2');
}

@Pipe({ name: 'market' })
export class MarketPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return marketLabel(value);
  }
}
