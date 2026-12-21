import { InjectionToken } from '@angular/core';

/**
 * The ONE place the API base URL lives.
 * Local dev: '/api' is forwarded to http://localhost:5290 by proxy.conf.json.
 * Azure later: change this line to e.g. 'https://<your-app>.azurewebsites.net/api'.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => '/api',
});
