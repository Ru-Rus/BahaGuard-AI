import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AnalyticsDashboardComponent } from './analytics-dashboard.component';
import { FloodApiService } from '../../core/services/flood-api.service';
import { IncidentAnalytics } from '../../core/models/flood-report.model';

describe('AnalyticsDashboardComponent', () => {
  const mockAnalytics: IncidentAnalytics = {
    windowDays: 7,
    totalIncidents: 12,
    activeIncidents: 5,
    verifiedPercentage: 83.3,
    byHazardType: { Flood: 6, Fire: 3, Landslide: 2, Earthquake: 1, Roadblock: 0 },
    bySourceTier: { OfficialAgency: 6, AccreditedNews: 4, CitizenReport: 2 },
    topCities: [{ city: 'Manila', count: 5, criticalCount: 2 }],
    dailyTrend: [
      { date: '2026-12-10', total: 4, flood: 2, fire: 1, landslide: 1, earthquake: 0, roadblock: 0 }
    ],
    generatedAtUtc: new Date().toISOString()
  };

  it('should load and display 7-day analytics metrics and top city', async () => {
    const apiMock = {
      getIncidentAnalytics: () => of(mockAnalytics),
      getGeoJsonExportUrl: () => '/api/incidents/export.geojson',
      getCsvExportUrl: () => '/api/incidents/export.csv'
    };

    await TestBed.configureTestingModule({
      imports: [AnalyticsDashboardComponent],
      providers: [provideRouter([]), { provide: FloodApiService, useValue: apiMock }]
    }).compileComponents();

    const fixture = TestBed.createComponent(AnalyticsDashboardComponent);
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('12');
    expect(text).toContain('83.3%');
    expect(text).toContain('Manila');
  });
});
