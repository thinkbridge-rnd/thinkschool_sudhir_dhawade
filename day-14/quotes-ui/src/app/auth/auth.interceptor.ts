import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { API_BASE_URL } from '../../environments/api.config';
import { AuthService } from './auth.service';

/**
 * Adds "Authorization: Bearer <token>" to API requests, only when a token exists.
 * Never to the login request, and never to URLs outside the API.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const apiBase = inject(API_BASE_URL);
  const token = auth.token();

  const isApi = req.url === apiBase || req.url.startsWith(`${apiBase}/`);
  if (!token || !isApi || req.url === auth.loginUrl) return next(req);

  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};
