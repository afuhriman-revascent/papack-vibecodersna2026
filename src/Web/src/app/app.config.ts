import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { routes } from './app.routes';
import { PackService } from './pack.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    provideHttpClient(),
    // Start loading the sample order list at startup. Returns nothing, so the app does not wait for it.
    provideAppInitializer(() => {
      inject(PackService).preloadSamples();
    }),
  ],
};
