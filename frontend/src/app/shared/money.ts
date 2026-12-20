import { formatNumber } from '@angular/common';
import { LOCALE_ID, Pipe, PipeTransform, inject } from '@angular/core';

/**
 * Formats an amount with its ISO currency code and a space, e.g. "MYR 11,111.00".
 * (Angular's built-in currency pipe renders "MYR11,111.00" with no space.)
 * Usage: {{ amount | money: currency }} or {{ amount | money: currency : '1.0-0' }}
 */
@Pipe({ name: 'money' })
export class MoneyPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);

  transform(value: number | string | null | undefined, currency: string, digits = '1.2-2'): string {
    if (value === null || value === undefined || value === '') return '';
    return `${currency} ${formatNumber(Number(value), this.locale, digits)}`;
  }
}
