import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { retry, throwError, timer } from 'rxjs';

/** Wait before the 1st and the 2nd retry. */
const RETRY_DELAYS_MS = [500, 1000];

/**
 * Retries a GET when there was no connection (status 0) or the server failed (5xx).
 * Never a POST: the API may have saved the quote before it failed, so a retry could save it twice.
 */
export const retryInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.method !== 'GET') return next(req);

  return next(req).pipe(
    retry({
      count: RETRY_DELAYS_MS.length,
      delay: (err: unknown, retryNumber) =>
        isTemporary(err) ? timer(RETRY_DELAYS_MS[retryNumber - 1]) : throwError(() => err),
    }),
  );
};

function isTemporary(err: unknown): boolean {
  return err instanceof HttpErrorResponse && (err.status === 0 || err.status >= 500);
}
