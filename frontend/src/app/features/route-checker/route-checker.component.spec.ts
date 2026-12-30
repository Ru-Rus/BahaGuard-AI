import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { RouteCheckerComponent } from './route-checker.component';
import { FloodApiService } from '../../core/services/flood-api.service';

describe('RouteCheckerComponent', () => {
  it('should create and allow selecting GPS start and presets', async () => {
    const apiMock = {
      searchLocations: () => of([]),
      checkRoute: () =>
        of({
          isSafe: true,
          riskLevel: 'Safe',
          summary: 'No active hazards detected.',
          routeDistanceKm: 6.4,
          bufferMeters: 500,
          totalHazardsOnRoute: 0,
          blockingHazardsCount: 0,
          hazards: []
        })
    };

    await TestBed.configureTestingModule({
      imports: [RouteCheckerComponent],
      providers: [provideRouter([]), { provide: FloodApiService, useValue: apiMock }]
    }).compileComponents();

    const fixture = TestBed.createComponent(RouteCheckerComponent);
    const component = fixture.componentInstance;

    component.useCurrentGpsForStart();
    expect(component.startPoint()).not.toBeNull();
    expect(component.routePresets.length).toBeGreaterThanOrEqual(3);
  });
});
