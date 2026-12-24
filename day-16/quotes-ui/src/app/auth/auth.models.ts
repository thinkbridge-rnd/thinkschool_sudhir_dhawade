/** POST /api/auth/login body. */
export interface LoginRequest {
  email: string;
  password: string;
}

/** POST /api/auth/login 200 body. Only accessToken is used; refresh is out of scope. */
export interface TokenResponse {
  accessToken: string;
  expiresIn: number;
  refreshToken: string;
  refreshExpiresInDays: number;
}
