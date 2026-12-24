import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideRouter, withComponentInputBinding, withViewTransitions } from '@angular/router';
import { routes } from './app.routes';
import { authInterceptor } from './auth/auth.interceptor';
import { errorInterceptor } from './http/error.interceptor';
import { retryInterceptor } from './http/retry.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    provideRouter(
      routes,
      // Route and query params arrive as component inputs (id, returnUrl).
      withComponentInputBinding(),
      withViewTransitions(),
    ),
    // Errors come back in reverse order: retry sees them first, error turns the last one into AppError.
    provideHttpClient(
      withFetch(),
      withInterceptors([errorInterceptor, retryInterceptor, authInterceptor]),
    ),
  ],
};
