import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { ApiService, NegotiationDto } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';

@Component({
  selector: 'app-operator',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div style="max-width: 1000px; margin: 24px auto; padding: 0 16px; font-family: sans-serif;">
      <header style="display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid #ddd; padding-bottom: 12px;">
        <div>
          <h2 style="margin: 0;">Panel Operador</h2>
          <small style="color: #555;">{{ email }}</small>
        </div>
        <div style="display: flex; gap: 8px;">
          <button (click)="load()">Recargar</button>
          <button (click)="logout()">Salir</button>
        </div>
      </header>

      <p *ngIf="message" style="padding: 10px; background: #e8f5e9; border: 1px solid #a5d6a7; border-radius: 4px;">{{ message }}</p>
      <p *ngIf="error" style="padding: 10px; background: #ffebee; border: 1px solid #ef9a9a; border-radius: 4px;">{{ error }}</p>

      <section style="margin-top: 24px;">
        <h3>Negociaciones fallidas (DISBURSEMENT_FAILED)</h3>

        <p *ngIf="items.length === 0" style="color: #666;">No hay negociaciones pendientes de intervención.</p>

        <table *ngIf="items.length > 0" style="width: 100%; border-collapse: collapse;">
          <thead>
            <tr style="background: #f5f5f5; text-align: left;">
              <th style="padding: 8px; border: 1px solid #ddd;">ID</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Proveedor</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Pagador</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Monto neto</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Acciones</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let n of items">
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.id }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.supplierId }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.payerId }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.totalNetAmount | number:'1.2-2' }}</td>
              <td style="padding: 8px; border: 1px solid #ddd; display: flex; gap: 8px;">
                <button (click)="retry(n.id)" [disabled]="busy">Reintentar</button>
                <button (click)="close(n.id)" [disabled]="busy">Cerrar</button>
              </td>
            </tr>
          </tbody>
        </table>
      </section>
    </div>
  `,
})
export class OperatorComponent implements OnInit {
  email: string | null = null;
  items: NegotiationDto[] = [];
  busy = false;
  message = '';
  error = '';

  constructor(
    private api: ApiService,
    private auth: AuthService,
    private router: Router
  ) {}

  ngOnInit(): void {
    this.email = this.auth.getEmail();
    this.load();
  }

  load(): void {
    this.error = '';
    this.api.getFailedNegotiations().subscribe({
      next: (data) => (this.items = data),
      error: (err) => (this.error = err?.error?.message || 'No se pudieron cargar las negociaciones.'),
    });
  }

  retry(id: string): void {
    this.busy = true;
    this.message = '';
    this.error = '';
    this.api.retryNegotiation(id).subscribe({
      next: () => {
        this.busy = false;
        this.message = `Reintento enviado para ${id}.`;
        this.load();
      },
      error: (err) => {
        this.busy = false;
        this.error = err?.error?.message || 'Error al reintentar.';
      },
    });
  }

  close(id: string): void {
    this.busy = true;
    this.message = '';
    this.error = '';
    this.api.closeNegotiation(id).subscribe({
      next: () => {
        this.busy = false;
        this.message = `Negociación ${id} cerrada y cupo liberado.`;
        this.load();
      },
      error: (err) => {
        this.busy = false;
        this.error = err?.error?.message || 'Error al cerrar.';
      },
    });
  }

  logout(): void {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}