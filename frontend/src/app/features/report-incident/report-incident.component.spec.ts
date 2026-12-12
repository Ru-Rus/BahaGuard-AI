import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ReportIncidentComponent } from './report-incident.component';
import { FloodApiService } from '../../core/services/flood-api.service';
import { FloodReport } from '../../core/models/flood-report.model';

describe('ReportIncidentComponent', () => {
  it('should support hazard switching, reject invalid photo MIME types, and submit valid reports', async () => {
    const submittedPayloads: unknown[] = [];
    const apiMock = {
      submitReport: (req: unknown) => {
        submittedPayloads.push(req);
        return of({ id: 'rep-1', city: 'Baguio City', hazardType: 'Landslide' } as FloodReport);
      }
    };

    await TestBed.configureTestingModule({
      imports: [ReportIncidentComponent],
      providers: [{ provide: FloodApiService, useValue: apiMock }]
    }).compileComponents();

    const fixture = TestBed.createComponent(ReportIncidentComponent);
    fixture.componentRef.setInput('currentLat', 16.4023);
    fixture.componentRef.setInput('currentLng', 120.5960);
    fixture.detectChanges();

    const component = fixture.componentInstance;

    // Switching to Landslide should auto-flag road blocked
    component.selectHazard('Landslide');
    expect(component.selectedHazard()).toBe('Landslide');
    expect(component.form.controls.isRoadBlocked.value).toBe(true);

    // Reject unsupported file MIME type client-side
    const fakePdf = new File(['%PDF-1.4'], 'report.pdf', { type: 'application/pdf' });
    component.onFileSelected({ target: { files: [fakePdf] } } as unknown as Event);
    expect(component.errorMessage()).toContain('JPG, PNG, and WEBP');

    // Fill nationwide city & description and submit
    component.form.patchValue({
      city: 'Baguio City',
      rawDescription: 'Pagguho ng lupa sa Kennon Road, sarado ang kalsada'
    });
    component.onSubmit();

    expect(submittedPayloads.length).toBe(1);
  });
});
