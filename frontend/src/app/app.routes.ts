import { Routes } from '@angular/router';
import { LoginComponent } from './pages/login/login.component';
import { BalanceComponent } from './pages/balance/balance.component';
import { TransferComponent } from './pages/transfer/transfer.component';
import { HistoryComponent } from './pages/history/history.component';
import { authGuard, employeeGuard } from './auth.guard';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  { path: 'balance', component: BalanceComponent, canActivate: [authGuard] },
  { path: 'transfer', component: TransferComponent, canActivate: [employeeGuard] },
  { path: 'history', component: HistoryComponent, canActivate: [authGuard] },
  { path: '', pathMatch: 'full', redirectTo: 'balance' },
  { path: '**', redirectTo: 'balance' }
];
