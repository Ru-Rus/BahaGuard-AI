import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AdminConsoleComponent } from './admin-console.component';
import { FloodApiService } from '../../core/services/flood-api.service';

describe('AdminConsoleComponent', () => {
  it('should render system health telemetry on init', async () => {
    sessionStorage.clear();
    const apiMock = {
      getSystemHealth: () =>
        of({
          status: 'Healthy',
          service: 'BahaGuard.Api',
          timestamp: new Date().toISOString(),
          database: { connected: true, activeReports: 9 },
          gemini: { configured: true, model: 'gemini-2.5-flash' },
          adminAuthConfigured: true
        }),
      getActiveReportsAdmin: () => of([])
    };

    await TestBed.configureTestingModule({
      imports: [AdminConsoleComponent],
      providers: [provideRouter([]), { provide: FloodApiService, useValue: apiMock }]
    }).compileComponents();

    const fixture = TestBed.createComponent(AdminConsoleComponent);
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('Healthy');
    expect(text).toContain('gemini-2.5-flash');
    expect(text).toContain('Protected');
  });
});
