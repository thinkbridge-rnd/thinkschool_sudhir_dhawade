import { InjectionToken } from '@angular/core';

/**
 * The ONE place the API base URL lives.
 * Local dev: '/api' is forwarded to http://localhost:5290 by proxy.conf.json.
 * Azure: stays '/api'. Static Web Apps forwards it to the linked proxy (day-17/quotes-proxy), which
 * adds the managed-identity token. A direct API URL here would skip that token and get 401.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => '/api',
});
