import { Pipe, PipeTransform } from '@angular/core';

import { clinicDateTime, clinicTime, formatDate } from '../core/clinic-time';

@Pipe({ name: 'clinicDateTime' })
export class ClinicDateTimePipe implements PipeTransform {
  transform(instant: string, timeZone: string): string {
    return clinicDateTime(instant, timeZone);
  }
}

@Pipe({ name: 'clinicTime' })
export class ClinicTimePipe implements PipeTransform {
  transform(instant: string, timeZone: string): string {
    return clinicTime(instant, timeZone);
  }
}

@Pipe({ name: 'localDate' })
export class LocalDatePipe implements PipeTransform {
  transform(date: string, style: 'short' | 'long' = 'short'): string {
    return formatDate(date, style);
  }
}
