import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, Subject } from 'rxjs';
import { HelpBoardComponent } from './help-board.component';
import { FloodApiService } from '../../core/services/flood-api.service';
import { SignalRService } from '../../core/services/signalr.service';
import { HelpRequest } from '../../core/models/flood-report.model';

describe('HelpBoardComponent', () => {
  it('should render active posts and react to live SignalR updates', async () => {
    const helpBoardUpdate$ = new Subject<HelpRequest>();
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
      providers: [
        provideRouter([]),
        { provide: FloodApiService, useValue: apiMock },
        { provide: SignalRService, useValue: { helpBoardUpdate$ } }
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(HelpBoardComponent);
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Barangay Hall Open for Evacuees');

    // Push a live SignalR update
    helpBoardUpdate$.next({
      id: '2',
      category: 'Needs Rescue',
      title: 'Live SignalR Rescue Alert',
      details: 'Stranded near river',
      city: 'Pasig City',
      urgency: 'Critical',
      status: 'Active',
      createdAtUtc: new Date().toISOString(),
      expiresAtUtc: new Date().toISOString()
    });
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Live SignalR Rescue Alert');
  });
});
