import { httpResource } from '@angular/common/http';
import { Injectable, computed, inject } from '@angular/core';

import { AppConfig } from './app-config';
import { AuthService } from './auth.service';
import { toDateOnly, todayIn } from './clinic-time';
import { ClinicLocation, Specialty } from './models';

/** Locations and specialties: small, shared catalogues, loaded once per session. */
@Injectable({ providedIn: 'root' })
export class CatalogService {
  private readonly config = inject(AppConfig);
  private readonly auth = inject(AuthService);

  readonly locations = httpResource<ClinicLocation[]>(() =>
    this.auth.role() === null ? undefined : this.config.url('/locations'),
  );

  readonly specialties = httpResource<Specialty[]>(() =>
    this.auth.role() === null ? undefined : this.config.url('/specialties'),
  );

  /** The lists, empty while loading or after an error (a resource's value() throws in the error state). */
  readonly locationList = computed(() => (this.locations.hasValue() ? this.locations.value() : []));
  readonly specialtyList = computed(() => (this.specialties.hasValue() ? this.specialties.value() : []));

  private readonly specialtyNames = computed(() => new Map(this.specialtyList().map((s) => [s.id, s.name])));

  /** The signed-in staff member's location, for the header. */
  readonly myLocation = computed(() => {
    const locationId = this.auth.user()?.locationId;
    return this.locationList().find((l) => l.id === locationId) ?? null;
  });

  /** Today at the staff member's location (ADR-0007), or in the browser's zone until the locations load. */
  clinicToday(): string {
    const timeZone = this.myLocation()?.timeZone;
    return timeZone === undefined ? toDateOnly(new Date()) : todayIn(timeZone);
  }

  specialtyName(id: string): string {
    return this.specialtyNames().get(id) ?? '';
  }
}
