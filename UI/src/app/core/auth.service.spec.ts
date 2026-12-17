import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';

import { AppConfig } from './app-config';
import { AuthService, homeFor } from './auth.service';
import { Me } from './models';

const patient: Me = { userId: 'u1', role: 'Patient', locationId: null, doctorId: null, patientId: 'p1' };

describe('AuthService', () => {
  let auth: AuthService;
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([{ path: 'login', children: [] }])],
    });
    TestBed.inject(AppConfig).use('http://api.test');
    auth = TestBed.inject(AuthService);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  async function signIn(expiresInMs = 3_600_000): Promise<string> {
    const result = auth.signIn('patient001@medicalcenter.local', 'secret');
    backend.expectOne('http://api.test/auth/login').flush({
      accessToken: 'jwt',
      tokenType: 'Bearer',
      expiresAtUtc: new Date(Date.now() + expiresInMs).toISOString(),
    });
    await vi.waitFor(() => {
      const me = backend.expectOne('http://api.test/auth/me');
      expect(me.request.headers.get('Authorization')).toBe('Bearer jwt');
      me.flush(patient);
    });
    return result;
  }

  it('keeps the token in memory only and returns the role home', async () => {
    const storage = vi.spyOn(Storage.prototype, 'setItem');

    expect(await signIn()).toBe('/patient/search');

    expect(auth.token()).toBe('jwt');
    expect(auth.role()).toBe('Patient');
    expect(storage).not.toHaveBeenCalled();
  });

  it('forgets the token on sign-out', async () => {
    await signIn();
    auth.signOut();
    expect(auth.token()).toBeNull();
    expect(auth.user()).toBeNull();
  });

  it('signs out when the token expires', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    await signIn(60_000);

    vi.advanceTimersByTime(60_000);

    expect(auth.token()).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { reason: 'expired' } });
  });

  it('sends each role to its home', () => {
    expect(homeFor('Doctor')).toBe('/doctor/schedule');
    expect(homeFor('Administrator')).toBe('/admin/doctors');
  });
});
