import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DecimalPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../api.service';
import { AuthService } from '../../auth.service';
import { WalletBalance } from '../../models';
import { newRequestId } from '../../uuid';

@Component({
  selector: 'app-balance',
  standalone: true,
  imports: [FormsModule, DecimalPipe, RouterLink],
  templateUrl: './balance.component.html'
})
export class BalanceComponent implements OnInit {
  wallet: WalletBalance | null = null;
  loading = true;
  errorMessage = '';

  // Admin tools
  adminWallets: WalletBalance[] = [];
  topUpAmounts: Record<number, number | null> = {};
  adminMessage = '';
  adminError = '';
  actionBusy = false;

  constructor(public auth: AuthService, private api: ApiService) {}

  ngOnInit(): void {
    this.loadBalance();
    if (this.auth.isAdmin) {
      this.loadAdminWallets();
    }
  }

  loadBalance(): void {
    this.loading = true;
    this.errorMessage = '';
    this.api.getBalance().subscribe({
      next: w => {
        this.wallet = w;
        this.loading = false;
      },
      error: err => {
        this.loading = false;
        this.errorMessage = err.error?.error || 'Could not load wallet balance.';
      }
    });
  }

  loadAdminWallets(): void {
    this.api.getAdminWallets().subscribe({
      next: list => (this.adminWallets = list),
      error: err => (this.adminError = err.error?.error || 'Could not load wallets.')
    });
  }

  topUp(target: WalletBalance): void {
    const amount = this.topUpAmounts[target.walletId];
    this.adminError = '';
    this.adminMessage = '';
    if (!amount || amount <= 0) {
      this.adminError = `Enter a positive top-up amount for ${target.username}.`;
      return;
    }

    this.actionBusy = true;
    this.api.topUp(target.walletId, { amount, requestId: newRequestId() }).subscribe({
      next: res => {
        this.actionBusy = false;
        this.topUpAmounts[target.walletId] = null;
        this.adminMessage = `Topped up ${target.username} with ₹${res.amount.toFixed(2)} (Transaction #${res.transactionId}).`;
        this.loadAdminWallets();
        this.loadBalance();
      },
      error: err => {
        this.actionBusy = false;
        this.adminError = err.error?.error || 'Top-up failed.';
      }
    });
  }

  toggleFreeze(target: WalletBalance): void {
    this.adminError = '';
    this.adminMessage = '';
    this.actionBusy = true;

    const call = target.status === 'Frozen'
      ? this.api.activateWallet(target.walletId)
      : this.api.freezeWallet(target.walletId);

    call.subscribe({
      next: updated => {
        this.actionBusy = false;
        this.adminMessage = `${target.username}'s wallet is now ${updated.status}.`;
        this.loadAdminWallets();
        this.loadBalance();
      },
      error: err => {
        this.actionBusy = false;
        this.adminError = err.error?.error || 'Status change failed.';
      }
    });
  }
}
