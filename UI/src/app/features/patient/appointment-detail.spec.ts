import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { AppConfig } from '../../core/app-config';
import { Appointment } from '../../core/models';
import { AppointmentDetailPage, PENDING_POLL_MS } from './appointment-detail';

const pending: Appointment = {
  id: 'a1',
  status: 'PendingEligibility',
  slotId: 's1',
  locationId: 'l1',
  locationName: 'Central',
  timeZone: 'America/Mexico_City',
  doctorId: 'd1',
  doctorName: 'Ana Ruiz',
  specialtyName: 'Cardiology',
  patientId: 'p1',
  patientName: 'Pat One',
  startsAtUtc: '2099-01-05T15:00:00Z',
  localStart: '2099-01-05T09:00:00-06:00',
  localEnd: '2099-01-05T09:30:00-06:00',
  holdExpiresAtUtc: '2099-01-01T00:15:00Z',
  cancelledBy: null,
  statusReason: null,
};

/** ADR-0004's 202 path: the page follows a pending booking until the insurer's answer arrives, then stops asking. */
describe('AppointmentDetailPage', () => {
  let backend: HttpTestingController;
  const url = 'http://api.test/appointments/a1';

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    TestBed.configureTestingModule({
      imports: [AppointmentDetailPage],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    TestBed.inject(AppConfig).use('http://api.test');
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    backend.verify();
    vi.useRealTimers();
  });

  it('polls while the insurer has not answered and stops once confirmed', async () => {
    const fixture = TestBed.createComponent(AppointmentDetailPage);
    fixture.componentRef.setInput('id', 'a1');
    TestBed.tick();
    backend.expectOne(url).flush(pending);
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Awaiting insurance confirmation');

    vi.advanceTimersByTime(PENDING_POLL_MS);
    TestBed.tick();
    backend.expectOne(url).flush({ ...pending, status: 'Confirmed', holdExpiresAtUtc: null });
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Confirmed');

    vi.advanceTimersByTime(PENDING_POLL_MS * 3);
    TestBed.tick();
    backend.expectNone(url);
  });

  it('keeps polling after a failed check', async () => {
    const fixture = TestBed.createComponent(AppointmentDetailPage);
    fixture.componentRef.setInput('id', 'a1');
    TestBed.tick();
    backend.expectOne(url).flush(pending);
    await fixture.whenStable();

    vi.advanceTimersByTime(PENDING_POLL_MS);
    TestBed.tick();
    backend.expectOne(url).flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('we will keep checking');

    vi.advanceTimersByTime(PENDING_POLL_MS);
    TestBed.tick();
    backend.expectOne(url).flush({ ...pending, status: 'Confirmed', holdExpiresAtUtc: null });
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Confirmed');
  });

  it('explains a rejection by the insurer', async () => {
    const fixture = TestBed.createComponent(AppointmentDetailPage);
    fixture.componentRef.setInput('id', 'a1');
    TestBed.tick();
    backend.expectOne(url).flush({ ...pending, status: 'Rejected', holdExpiresAtUtc: null });
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('not covered');
    vi.advanceTimersByTime(PENDING_POLL_MS * 2);
    backend.expectNone(url);
  });
});
