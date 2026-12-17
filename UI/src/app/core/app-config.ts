import { Injectable } from '@angular/core';

/**
 * Runtime settings read from `/config.json` before the app starts, so one build runs against any API: the container
 * rewrites that file from its environment at start-up.
 */
@Injectable({ providedIn: 'root' })
export class AppConfig {
  private base = '';

  get apiBaseUrl(): string {
    return this.base;
  }

  async load(fetchFn: typeof fetch = fetch): Promise<void> {
    const response = await fetchFn('/config.json', { cache: 'no-store' });
    if (!response.ok) {
      throw new Error(`config.json could not be loaded (${response.status}).`);
    }
    const config = (await response.json()) as { apiBaseUrl?: unknown };
    this.use(config.apiBaseUrl);
  }

  /** Accepts an absolute http(s) URL only: the token is attached to requests under it and nowhere else. */
  use(apiBaseUrl: unknown): void {
    if (typeof apiBaseUrl !== 'string' || !/^https?:\/\/[^/]+/i.test(apiBaseUrl)) {
      throw new Error('config.json: apiBaseUrl must be an absolute http(s) URL.');
    }
    this.base = apiBaseUrl.replace(/\/+$/, '');
  }

  url(path: `/${string}`): string {
    return this.base + path;
  }

  /** True for requests to the API, the only ones that may carry the bearer token. */
  isApiUrl(url: string): boolean {
    return this.base !== '' && url.startsWith(this.base + '/');
  }
}
