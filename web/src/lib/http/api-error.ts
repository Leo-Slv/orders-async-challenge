/** Failures that carry no ProblemDetails, so the client names them. */
export type ClientErrorCode = 'network_error' | 'timeout' | 'invalid_response';

interface ApiErrorOptions {
  status: number | null;
  code: string;
  fieldErrors?: Record<string, string[]>;
  cause?: unknown;
}

export class ApiError extends Error {
  override readonly name = 'ApiError';
  /** Null when no response arrived. */
  readonly status: number | null;
  /** The `code` of the ProblemDetails, or a {@link ClientErrorCode}. */
  readonly code: string;
  readonly fieldErrors: Record<string, string[]>;

  constructor({ status, code, fieldErrors = {}, cause }: ApiErrorOptions) {
    super(`API request failed: ${code} (status ${status ?? 'none'})`, {
      cause,
    });
    this.status = status;
    this.code = code;
    this.fieldErrors = fieldErrors;
  }
}

/** Only a 4xx proves that the API refused the request. Otherwise it may have been carried out. */
export function wasRefused(error: unknown): boolean {
  return (
    error instanceof ApiError &&
    error.status !== null &&
    error.status >= 400 &&
    error.status < 500
  );
}

/** Failures that may go away by themselves. */
export function isTransient(error: unknown): boolean {
  return (
    error instanceof ApiError &&
    (error.code === ('network_error' satisfies ClientErrorCode) ||
      error.code === ('timeout' satisfies ClientErrorCode) ||
      (error.status !== null && error.status >= 500))
  );
}
