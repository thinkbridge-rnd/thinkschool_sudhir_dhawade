import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, map, tap } from 'rxjs';
import { API_BASE_URL } from '../../environments/api.config';
import { LoginRequest, TokenResponse } from './auth.models';

/**
 * Holds the access token in memory only (a signal), never in localStorage.
 * A page refresh loses it on purpose: the user logs in again.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  readonly loginUrl = `${inject(API_BASE_URL)}/auth/login`;

  private readonly accessToken = signal<string | null>(null);
  readonly token = this.accessToken.asReadonly();
  readonly isLoggedIn = computed(() => this.accessToken() !== null);

  /** Stores only accessToken. Emits nothing useful, so the token never leaves this service. */
  login(request: LoginRequest): Observable<void> {
    const body: LoginRequest = { email: request.email, password: request.password };
    return this.http.post<TokenResponse>(this.loginUrl, body).pipe(
      tap((res) => this.accessToken.set(res.accessToken)),
      map(() => undefined),
    );
  }

  clearToken(): void {
    this.accessToken.set(null);
  }
}
