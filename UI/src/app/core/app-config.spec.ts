import { AppConfig } from './app-config';

describe('AppConfig', () => {
  it('trims a trailing slash and builds API URLs', () => {
    const config = new AppConfig();
    config.use('http://api.test/');
    expect(config.url('/slots')).toBe('http://api.test/slots');
  });

  it.each([undefined, '', '/relative', 'javascript:alert(1)', 42])('refuses %s as the API base URL', (value) => {
    expect(() => {
      new AppConfig().use(value);
    }).toThrow();
  });

  it('only treats URLs under the API base as API URLs', () => {
    const config = new AppConfig();
    expect(config.isApiUrl('http://api.test/slots')).toBe(false);
    config.use('http://api.test');
    expect(config.isApiUrl('http://api.test/slots')).toBe(true);
    expect(config.isApiUrl('http://api.test.evil.example/slots')).toBe(false);
    expect(config.isApiUrl('http://other.test/slots')).toBe(false);
  });

  it('loads config.json', async () => {
    const config = new AppConfig();
    const fetchFn = vi.fn().mockResolvedValue(new Response(JSON.stringify({ apiBaseUrl: 'https://api.example' })));
    await config.load(fetchFn as typeof fetch);
    expect(config.apiBaseUrl).toBe('https://api.example');
  });
});
