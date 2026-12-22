import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { ApiService, InvoiceDto, NegotiationDto, QuoteDto } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';

@Component({
  selector: 'app-supplier',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div style="max-width: 1000px; margin: 24px auto; padding: 0 16px; font-family: sans-serif;">
      <header style="display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid #ddd; padding-bottom: 12px;">
        <div>
          <h2 style="margin: 0;">Panel Proveedor</h2>
          <small style="color: #555;">{{ email }}</small>
        </div>
        <div style="display: flex; gap: 8px;">
          <button (click)="loadData()">Recargar</button>
          <button (click)="logout()">Salir</button>
        </div>
      </header>

      <p *ngIf="message" style="padding: 10px; background: #e8f5e9; border: 1px solid #a5d6a7; border-radius: 4px;">{{ message }}</p>
      <p *ngIf="error" style="padding: 10px; background: #ffebee; border: 1px solid #ef9a9a; border-radius: 4px;">{{ error }}</p>

      <section style="margin-top: 24px;">
        <h3>Facturas</h3>
        <table style="width: 100%; border-collapse: collapse;">
          <thead>
            <tr style="background: #f5f5f5; text-align: left;">
              <th style="padding: 8px; border: 1px solid #ddd;">Sel</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Factura</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Pagador</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Monto</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Vencimiento</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Estado</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let inv of invoices">
              <td style="padding: 8px; border: 1px solid #ddd;">
                <input
                  type="checkbox"
                  [checked]="selectedIds.has(inv.id)"
                  [disabled]="inv.status !== 'AVAILABLE' || !!inv.activeNegotiationId"
                  (change)="toggle(inv.id)"
                />
              </td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ inv.id }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ inv.payerId }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ inv.faceAmount | number:'1.2-2' }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ inv.dueDate }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ inv.status }}</td>
            </tr>
          </tbody>
        </table>

        <button (click)="quote()" [disabled]="selectedIds.size === 0 || busy" style="margin-top: 12px; padding: 10px 16px; cursor: pointer;">
          Cotizar seleccionadas ({{ selectedIds.size }})
        </button>
      </section>

      <section *ngIf="currentQuote" style="margin-top: 24px; padding: 16px; border: 1px solid #1976d2; border-radius: 6px; background: #f0f7ff;">
        <h3 style="margin-top: 0;">Cotización {{ currentQuote.negotiationId }}</h3>
        <p><strong>Valor nominal:</strong> {{ currentQuote.totalFaceAmount | number:'1.2-2' }}</p>
        <p><strong>Descuento:</strong> {{ currentQuote.totalDiscount | number:'1.2-2' }}</p>
        <p><strong>Comisión:</strong> {{ currentQuote.totalCommission | number:'1.2-2' }}</p>
        <p><strong>Neto a recibir:</strong> {{ currentQuote.totalNetAmount | number:'1.2-2' }}</p>
        <button (click)="confirmQuote()" [disabled]="busy" style="padding: 10px 16px; cursor: pointer;">
          Confirmar negociación
        </button>
      </section>

      <section style="margin-top: 32px;">
        <h3>Mis Negociaciones</h3>
        <table style="width: 100%; border-collapse: collapse;">
          <thead>
            <tr style="background: #f5f5f5; text-align: left;">
              <th style="padding: 8px; border: 1px solid #ddd;">ID</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Estado</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Nominal</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Neto</th>
              <th style="padding: 8px; border: 1px solid #ddd;">Referencia pago</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let n of negotiations">
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.id }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;"><strong>{{ n.status }}</strong></td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.totalFaceAmount | number:'1.2-2' }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.totalNetAmount | number:'1.2-2' }}</td>
              <td style="padding: 8px; border: 1px solid #ddd;">{{ n.paymentReference || '—' }}</td>
            </tr>
          </tbody>
        </table>
      </section>
    </div>
  `,
})
export class SupplierComponent implements OnInit {
  email: string | null = null;
  invoices: InvoiceDto[] = [];
  negotiations: NegotiationDto[] = [];
  selectedIds = new Set<string>();
  currentQuote: QuoteDto | null = null;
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
    this.loadData();
  }

  loadData(): void {
    this.error = '';
    this.api.getInvoices().subscribe({
      next: (data) => (this.invoices = data),
      error: (err) => (this.error = err?.error?.message || 'No se pudieron cargar las facturas.'),
    });
    this.api.getMyNegotiations().subscribe({
      next: (data) => (this.negotiations = data),
    });
  }

  toggle(id: string): void {
    if (this.selectedIds.has(id)) {
      this.selectedIds.delete(id);
    } else {
      this.selectedIds.add(id);
    }
  }

  quote(): void {
    this.busy = true;
    this.message = '';
    this.error = '';
    this.api.createQuote(Array.from(this.selectedIds)).subscribe({
      next: (q) => {
        this.currentQuote = q;
        this.busy = false;
        this.message = 'Cotización creada correctamente.';
      },
      error: (err) => {
        this.busy = false;
        this.error = err?.error?.message || 'No se pudo cotizar (verifica el plazo de 10 a 120 días).';
      },
    });
  }

  confirmQuote(): void {
    if (!this.currentQuote) return;
    this.busy = true;
    this.message = '';
    this.error = '';
    this.api.confirmNegotiation(this.currentQuote.negotiationId).subscribe({
      next: () => {
        this.busy = false;
        this.message = 'Negociación confirmada. El worker procesará el desembolso.';
        this.selectedIds.clear();
        this.currentQuote = null;
        this.loadData();
      },
      error: (err) => {
        this.busy = false;
        this.error = err?.error?.message || 'Error al confirmar la negociación.';
      },
    });
  }

  logout(): void {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}