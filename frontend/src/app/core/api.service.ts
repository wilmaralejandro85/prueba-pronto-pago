import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';

export interface InvoiceDto {
  id: string;
  payerId: string;
  faceAmount: number;
  dueDate: string;
  status: string;
  activeNegotiationId: string | null;
}

export interface QuoteDto {
  negotiationId: string;
  status: string;
  payerId: string;
  valueDate: string;
  expiresAt: string;
  totalFaceAmount: number;
  totalDiscount: number;
  totalCommission: number;
  totalNetAmount: number;
}

export interface NegotiationDto {
  id: string;
  supplierId?: string;
  payerId: string;
  status: string;
  totalFaceAmount: number;
  totalDiscount?: number;
  totalCommission?: number;
  totalNetAmount: number;
  paymentReference: string | null;
  updatedAt: string;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly baseUrl = 'http://localhost:5069/api';

  constructor(private http: HttpClient) {}

  // Proveedor
  getInvoices() {
    return this.http.get<InvoiceDto[]>(`${this.baseUrl}/invoices`);
  }

  createQuote(invoiceIds: string[]) {
    return this.http.post<QuoteDto>(`${this.baseUrl}/negotiations/quotes`, { invoiceIds });
  }

  confirmNegotiation(id: string) {
    return this.http.post(`${this.baseUrl}/negotiations/${id}/confirm`, {});
  }

  getMyNegotiations() {
    return this.http.get<NegotiationDto[]>(`${this.baseUrl}/negotiations`);
  }

  // Operador
  getFailedNegotiations() {
    return this.http.get<NegotiationDto[]>(
      `${this.baseUrl}/operator/negotiations?status=DISBURSEMENT_FAILED`
    );
  }

  retryNegotiation(id: string) {
    return this.http.post(`${this.baseUrl}/operator/negotiations/${id}/retry`, {});
  }

  closeNegotiation(id: string) {
    return this.http.post(`${this.baseUrl}/operator/negotiations/${id}/close`, {});
  }
}