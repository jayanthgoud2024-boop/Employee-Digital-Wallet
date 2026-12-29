import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DecimalPipe } from '@angular/common';
import { ApiService } from '../../api.service';
import { HistoryItem, PagedResponse } from '../../models';

@Component({
  selector: 'app-history',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  templateUrl: './history.component.html'
})
export class HistoryComponent implements OnInit {
  fromDate = '';
  toDate = '';
  page = 1;
  pageSize = 10;

  data: PagedResponse<HistoryItem> | null = null;
  loading = false;
  errorMessage = '';

  constructor(private api: ApiService) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading = true;
    this.errorMessage = '';
    this.api.getHistory({
      fromDate: this.fromDate || undefined,
      toDate: this.toDate || undefined,
      page: this.page,
      pageSize: this.pageSize
    }).subscribe({
      next: res => {
        this.data = res;
        this.loading = false;
      },
      error: err => {
        this.loading = false;
        this.errorMessage = err.error?.error || 'Could not load transaction history.';
      }
    });
  }

  applyFilter(): void {
    this.page = 1;
    this.load();
  }

  clearFilter(): void {
    this.fromDate = '';
    this.toDate = '';
    this.page = 1;
    this.load();
  }

  prevPage(): void {
    if (this.page > 1) {
      this.page--;
      this.load();
    }
  }

  nextPage(): void {
    if (this.data && this.page < this.data.totalPages) {
      this.page++;
      this.load();
    }
  }

  onPageSizeChange(): void {
    this.page = 1;
    this.load();
  }

  formatIst(iso: string): string {
    const normalized = iso.endsWith('Z') ? iso : iso + 'Z';
    const d = new Date(normalized);
    return d.toLocaleString('en-IN', {
      timeZone: 'Asia/Kolkata',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: false
    });
  }
}
