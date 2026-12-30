import { TestBed } from '@angular/core/testing';
import { WatchlistService } from './watchlist.service';
import { FloodReport } from '../models/flood-report.model';

describe('WatchlistService', () => {
  let service: WatchlistService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    service = TestBed.inject(WatchlistService);
  });

  it('should add, match nearby incidents, and remove watched places', () => {
    const added = service.addPlace({
      label: 'Home - Marikina',
      city: 'Marikina',
      latitude: 14.6316,
      longitude: 121.0807,
      radiusMeters: 3000
    });

    expect(service.places().length).toBe(1);

    // Nearby incident (~500m away) should match
    const matchedNear = service.findMatchingPlaces(14.635, 121.081);
    expect(matchedNear.length).toBe(1);
    expect(matchedNear[0].label).toBe('Home - Marikina');

    // Distant incident (Cebu) should not match
    const matchedFar = service.findMatchingPlaces(10.3157, 123.8854);
    expect(matchedFar.length).toBe(0);

    const mockReports = [
      { id: '1', latitude: 14.634, longitude: 121.082 } as FloodReport,
      { id: '2', latitude: 10.3157, longitude: 123.8854 } as FloodReport
    ];
    expect(service.countActiveIncidentsNear(added, mockReports)).toBe(1);

    service.removePlace(added.id);
    expect(service.places().length).toBe(0);
  });
});
