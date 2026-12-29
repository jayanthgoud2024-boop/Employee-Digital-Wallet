import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './auth.service';
import { HistoryItem, PagedResponse, Recipient, TransactionResult, WalletBalance } from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  constructor(private http: HttpClient) {}

  getBalance(): Observable<WalletBalance> {
    return this.http.get<WalletBalance>(`${API_BASE_URL}/api/wallet/balance`);
  }

  getRecipients(): Observable<Recipient[]> {
    return this.http.get<Recipient[]>(`${API_BASE_URL}/api/wallet/recipients`);
  }

  transfer(payload: { receiverUsername: string; amount: number; requestId: string }): Observable<TransactionResult> {
    return this.http.post<TransactionResult>(`${API_BASE_URL}/api/wallet/transfer`, payload);
  }

  getHistory(options: {
    fromDate?: string;
    toDate?: string;
    page: number;
    pageSize: number;
  }): Observable<PagedResponse<HistoryItem>> {
    let params = new HttpParams()
      .set('page', options.page)
      .set('pageSize', options.pageSize);

    if (options.fromDate) params = params.set('fromDate', options.fromDate);
    if (options.toDate) params = params.set('toDate', options.toDate);

    return this.http.get<PagedResponse<HistoryItem>>(`${API_BASE_URL}/api/wallet/history`, { params });
  }

  getAdminWallets(): Observable<WalletBalance[]> {
    return this.http.get<WalletBalance[]>(`${API_BASE_URL}/api/admin/wallets`);
  }

  topUp(walletId: number, payload: { amount: number; requestId?: string }): Observable<TransactionResult> {
    return this.http.post<TransactionResult>(`${API_BASE_URL}/api/admin/wallets/${walletId}/top-up`, payload);
  }

  freezeWallet(walletId: number): Observable<WalletBalance> {
    return this.http.post<WalletBalance>(`${API_BASE_URL}/api/admin/wallets/${walletId}/freeze`, {});
  }

  activateWallet(walletId: number): Observable<WalletBalance> {
    return this.http.post<WalletBalance>(`${API_BASE_URL}/api/admin/wallets/${walletId}/activate`, {});
  }
}
