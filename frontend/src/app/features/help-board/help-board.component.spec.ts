import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { HelpBoardComponent } from './help-board.component';
import { FloodApiService } from '../../core/services/flood-api.service';

describe('HelpBoardComponent', () => {
  it('should render active community relief posts', async () => {
    const apiMock = {
      getHelpBoard: () =>
        of([
          {
            id: '1',
            category: 'Offering Shelter',
            title: 'Barangay Hall Open for Evacuees',
            details: 'Dry shelter with drinking water and charging stations',
            city: 'Marikina City',
            urgency: 'Normal',
            status: 'Active',
            createdAtUtc: new Date().toISOString(),
            expiresAtUtc: new Date().toISOString()
          }
        ]),
      createHelpRequest: () => of(),
      resolveHelpRequest: () => of()
    };

    await TestBed.configureTestingModule({
      imports: [HelpBoardComponent],
      providers: [provideRouter([]), { provide: FloodApiService, useValue: apiMock }]
    }).compileComponents();

    const fixture = TestBed.createComponent(HelpBoardComponent);
    fixture.detectChanges();

    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('Barangay Hall Open for Evacuees');
    expect(text).toContain('Marikina City');
  });
});
