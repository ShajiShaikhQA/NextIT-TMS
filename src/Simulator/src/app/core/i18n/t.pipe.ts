import { Pipe, PipeTransform } from '@angular/core';
import { t } from './i18n';

/** {{ 'Devices' | t }} or {{ '{count} devices' | t: { count: n } }} – see core/i18n/i18n.ts for where the texts are kept. */
@Pipe({ name: 't' })
export class TranslatePipe implements PipeTransform {
  transform(key: string | null | undefined, params?: Record<string, string | number | null | undefined>): string {
    return key ? t(key, params) : '';
  }
}
