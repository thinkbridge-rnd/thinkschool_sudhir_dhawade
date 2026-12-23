import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, throwError } from 'rxjs';
import { ValidationProblem } from '../quotes/quote.models';

/** Every failed request reaches the screens as this. status 0 = no connection. */
export interface AppError {
  status: number;
  message: string;
}

const UNKNOWN_ERROR = 'Something went wrong.';

/** Must be registered before retryInterceptor, so it only sees the error left after the retries. */
export const errorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(catchError((err: unknown) => throwError(() => toAppError(err))));

function toAppError(err: unknown): AppError {
  if (!(err instanceof HttpErrorResponse)) return { status: 0, message: UNKNOWN_ERROR };
  return { status: err.status, message: friendlyMessage(err) };
}

function friendlyMessage(err: HttpErrorResponse): string {
  if (err.status === 0) return 'Network error: could not reach the API.';
  if (err.status === 401) return 'You are not logged in.';
  if (err.status === 403) return 'You are not allowed to do this.';
  if (err.status === 404) return 'Not found.';
  // The body of a 5xx is never shown: it can contain server details.
  if (err.status >= 500) return 'The server had a problem. Please try again later.';

  const body = err.error as ValidationProblem | null;
  const fieldMessages = Object.values(body?.errors ?? {}).flat();
  return fieldMessages.join(' ') || body?.title || UNKNOWN_ERROR;
}
