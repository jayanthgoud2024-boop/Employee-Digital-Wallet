import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DecimalPipe } from '@angular/common';
import { ApiService } from '../../api.service';
import { AuthService } from '../../auth.service';
import { Recipient, TransactionResult } from '../../models';
import { newRequestId } from '../../uuid';

@Component({
  selector: 'app-transfer',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  templateUrl: './transfer.component.html'
})
export class TransferComponent implements OnInit {
  recipients: Recipient[] = [];
  receiverUsername = '';
  amount: number | null = null;

  // Generated once and reused for every retry of this transfer.
  // Only reset when the user explicitly starts a NEW transfer via "New Transfer".
  requestId: string = newRequestId();

  loading = false;
  errorMessage = '';
  successMessage = '';
  lastResult: TransactionResult | null = null;
  submitCount = 0;

  constructor(private api: ApiService, public auth: AuthService) {}

  ngOnInit(): void {
    this.api.getRecipients().subscribe({
      next: list => {
        this.recipients = list;
        if (list.length > 0 && !this.receiverUsername) {
          this.receiverUsername = list[0].username;
        }
      },
      error: err => {
        this.errorMessage = err.error?.error || 'Could not load recipients.';
      }
    });
  }

  submit(): void {
    this.errorMessage = '';
    this.successMessage = '';
    this.lastResult = null;

    if (!this.receiverUsername) {
      this.errorMessage = 'Please select a recipient.';
      return;
    }
    if (this.receiverUsername === this.auth.currentUser?.username) {
      this.errorMessage = 'You cannot transfer money to yourself.';
      return;
    }
    if (this.amount === null || this.amount <= 0 || Math.round(this.amount * 100) !== this.amount * 100) {
      this.errorMessage = 'Amount must be greater than 0 with at most 2 decimal places.';
      return;
    }

    this.loading = true;
    this.submitCount++;

    // Always sends the same this.requestId, even on retry after failure or timeout.
    this.api.transfer({
      receiverUsername: this.receiverUsername,
      amount: this.amount,
      requestId: this.requestId
    }).subscribe({
      next: res => {
        this.loading = false;
        this.lastResult = res;
        if (res.isDuplicate) {
          this.successMessage = `Retry recognized: original transaction #${res.transactionId} returned. Money was NOT transferred a second time.`;
        } else {
          this.successMessage = `Transfer successful! Transaction #${res.transactionId}.`;
        }
      },
      error: err => {
        this.loading = false;
        const serverMsg = err.error?.error;
        if (err.status === 0 || err.status >= 500) {
          this.errorMessage = `Network/server error: the transfer outcome may be unknown. Click Retry — it will reuse the SAME request ID (${this.requestId}) so money is never transferred twice.`;
        } else {
          this.errorMessage = `${serverMsg || 'Transfer failed.'} (Retrying will reuse request ID ${this.requestId}.)`;
        }
      }
    });
  }

  startNewTransfer(): void {
    this.requestId = newRequestId();
    this.submitCount = 0;
    this.errorMessage = '';
    this.successMessage = '';
    this.lastResult = null;
    this.amount = null;
  }
}
