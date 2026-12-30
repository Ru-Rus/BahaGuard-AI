import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./features/live-map/live-map.component').then((m) => m.LiveMapComponent),
    title: 'AlistoPH - Metro Manila Live Flood Passability'
  },
  {
    path: 'audit',
    loadComponent: () =>
      import('./features/property-auditor/property-auditor.component').then(
        (m) => m.PropertyAuditorComponent
      ),
    title: 'AlistoPH - Multi-Hazard Property Risk Auditor'
  },
  {
    path: 'route-check',
    loadComponent: () =>
      import('./features/route-checker/route-checker.component').then(
        (m) => m.RouteCheckerComponent
      ),
    title: 'AlistoPH - Commuter Safe Route Checker'
  },
  {
    path: 'analytics',
    loadComponent: () =>
      import('./features/analytics-dashboard/analytics-dashboard.component').then(
        (m) => m.AnalyticsDashboardComponent
      ),
    title: 'AlistoPH - Nationwide Incident Analytics & Open Data'
  },
  {
    path: 'help-board',
    loadComponent: () =>
      import('./features/help-board/help-board.component').then(
        (m) => m.HelpBoardComponent
      ),
    title: 'AlistoPH - Community Relief & Rescue Board'
  },
  {
    path: 'admin',
    loadComponent: () =>
      import('./features/admin-console/admin-console.component').then(
        (m) => m.AdminConsoleComponent
      ),
    title: 'AlistoPH - Admin & Operations Console'
  },
  {
    path: '**',
    redirectTo: ''
  }
];
