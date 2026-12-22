import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div style="max-width: 420px; margin: 80px auto; padding: 24px; border: 1px solid #ddd; border-radius: 8px; font-family: sans-serif;">
      <h2 style="margin-top: 0;">Pronto Pago — Demo</h2>
      <p style="color: #555;">Selecciona un perfil para ingresar:</p>

      <div style="display: flex; flex-direction: column; gap: 12px; margin-top: 20px;">
        <button (click)="login('proveedor1@demo.test')" [disabled]="loading" style="padding: 12px; cursor: pointer;">
          Ingresar como Proveedor (S-001)
        </button>
        <button (click)="login('operador@demo.test')" [disabled]="loading" style="padding: 12px; cursor: pointer;">
          Ingresar como Operador
        </button>
      </div>

      <p *ngIf="error" style="color: #b00020; margin-top: 16px;">{{ error }}</p>
    </div>
  `,
})
export class LoginComponent {
  loading = false;
  error = '';

  constructor(private auth: AuthService, private router: Router) {}

  login(email: string) {
    this.loading = true;
    this.error = '';

    this.auth.demoLogin(email).subscribe({
      next: () => {
        this.loading = false;
        const role = this.auth.getRole();
        this.router.navigate([role === 'OPERATOR' ? '/operator' : '/supplier']);
      },
      error: (err) => {
        this.loading = false;
        this.error = err?.error?.message || 'Error al iniciar sesión. Verifica que la API esté activa.';
      },
    });
  }
}