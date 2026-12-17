import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { AppConfig } from './app-config';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  const auth = { token: vi.fn<() => string | null>(), signOut: vi.fn() };

  beforeEach(() => {
    auth.token.mockReturnValue('the-token');
    auth.signOut.mockReset();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
      ],
    });
    TestBed.inject(AppConfig).use('http://api.test');
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    backend.verify();
  });

  it('adds the bearer token to API requests', () => {
    http.get('http://api.test/slots').subscribe();
    expect(backend.expectOne('http://api.test/slots').request.headers.get('Authorization')).toBe('Bearer the-token');
  });

  it('never sends the token to another host', () => {
    http.get('https://cdn.example/file.json').subscribe();
    expect(backend.expectOne('https://cdn.example/file.json').request.headers.has('Authorization')).toBe(false);
  });

  it('keeps an Authorization header the caller set', () => {
    http.get('http://api.test/auth/me', { headers: { Authorization: 'Bearer fresh' } }).subscribe();
    expect(backend.expectOne('http://api.test/auth/me').request.headers.get('Authorization')).toBe('Bearer fresh');
  });

  it('ends the session when the API answers 401', () => {
    http.get('http://api.test/slots').subscribe({ error: () => undefined });
    backend.expectOne('http://api.test/slots').flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(auth.signOut).toHaveBeenCalledWith('expired');
  });

  it('leaves the session alone on a 403', () => {
    http.get('http://api.test/admin/doctors').subscribe({ error: () => undefined });
    backend.expectOne('http://api.test/admin/doctors').flush(null, { status: 403, statusText: 'Forbidden' });
    expect(auth.signOut).not.toHaveBeenCalled();
  });
});
