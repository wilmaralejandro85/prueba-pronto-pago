import { Routes } from '@angular/router';
import { LoginComponent } from './pages/login/login.component';
import { SupplierComponent } from './pages/supplier/supplier.component';
import { OperatorComponent } from './pages/operator/operator.component';
import { roleGuard } from './core/role.guard';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  { path: 'supplier', component: SupplierComponent, canActivate: [roleGuard('SUPPLIER')] },
  { path: 'operator', component: OperatorComponent, canActivate: [roleGuard('OPERATOR')] },
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: '**', redirectTo: 'login' },
];