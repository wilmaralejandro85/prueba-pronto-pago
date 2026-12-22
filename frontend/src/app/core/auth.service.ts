import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { tap } from 'rxjs/operators';

export interface LoginResponse {
  token: string;
  email: string;
  role: 'SUPPLIER' | 'OPERATOR';
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly apiUrl = 'http://localhost:5069/api/auth/demo-login';
  private readonly tokenKey = 'pp_token';
  private readonly roleKey = 'pp_role';
  private readonly emailKey = 'pp_email';

  constructor(private http: HttpClient) {}

 demoLogin(email: string) {
  return this.http.post<any>(this.apiUrl, { email }).pipe(
    tap((res) => {
      const token = res?.token ?? res?.accessToken ?? '';
      let rawRole = res?.role ?? res?.user?.role ?? '';
      let resolvedEmail = res?.email ?? res?.user?.email ?? email;

      // Si el backend no manda role/email en el JSON, los leemos del payload del JWT
      if (token && (!rawRole || !resolvedEmail)) {
        try {
          const payload = JSON.parse(atob(token.split('.')[1]));
          rawRole =
            rawRole ||
            payload['role'] ||
            payload['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
            '';
          resolvedEmail = resolvedEmail || payload['email'] || email;
        } catch {
          // Si no se puede decodificar, seguimos con lo que vino
        }
      }

      const role = typeof rawRole === 'string' ? rawRole.trim().toUpperCase() : '';

      if (token) localStorage.setItem(this.tokenKey, token);
      else localStorage.removeItem(this.tokenKey);

      if (role) localStorage.setItem(this.roleKey, role);
      else localStorage.removeItem(this.roleKey);

      if (resolvedEmail) localStorage.setItem(this.emailKey, resolvedEmail);
      else localStorage.removeItem(this.emailKey);
    })
  );
}

  getToken(): string | null {
    return localStorage.getItem(this.tokenKey);
  }

 getRole(): string | null {
  const value = localStorage.getItem(this.roleKey);
  return value && value !== 'undefined' && value !== 'null' ? value : null;
}

  getEmail(): string | null {
    return localStorage.getItem(this.emailKey);
  }

  logout(): void {
    localStorage.removeItem(this.tokenKey);
    localStorage.removeItem(this.roleKey);
    localStorage.removeItem(this.emailKey);
  }
}