import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { authInterceptor } from './auth/auth.interceptor';
import { errorInterceptor } from './http/error.interceptor';
import { retryInterceptor } from './http/retry.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    // Errors come back in reverse order: retry sees them first, error turns the last one into AppError.
    provideHttpClient(
      withFetch(),
      withInterceptors([errorInterceptor, retryInterceptor, authInterceptor]),
    ),
  ],
};
