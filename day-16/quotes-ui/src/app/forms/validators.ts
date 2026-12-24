import { AbstractControl, ValidationErrors } from '@angular/forms';

/**
 * Fails when the value has characters but all of them are whitespace ("   ", tabs, newlines).
 * Matches the API's string.IsNullOrWhiteSpace check. An empty value is left to Validators.required,
 * so each case gets one error key: '' → required, '   ' → blank.
 */
export function notBlank(control: AbstractControl<string | null>): ValidationErrors | null {
  const value = control.value ?? '';
  return value.length > 0 && value.trim() === '' ? { blank: true } : null;
}
