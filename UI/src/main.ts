import { bootstrapApplication } from '@angular/platform-browser';

import { App } from './app/app';
import { appConfig } from './app/app.config';

bootstrapApplication(App, appConfig).catch((error: unknown) => {
  // Most likely config.json is missing or invalid: say so instead of leaving a blank page.
  console.error(error);
  document.body.textContent = 'The application could not start. Please try again later.';
});
