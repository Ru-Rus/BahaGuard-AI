import { TestBed } from '@angular/core/testing';
import { I18nService } from './i18n.service';

describe('I18nService', () => {
  let service: I18nService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    service = TestBed.inject(I18nService);
  });

  it('should default to English and toggle cleanly to Filipino and back', () => {
    expect(service.lang()).toBe('en');
    expect(service.t('reportIncident')).toBe('Report Incident');

    service.toggle();
    expect(service.lang()).toBe('fil');
    expect(service.t('reportIncident')).toBe('Mag-ulat');
    expect(localStorage.getItem('bahaguard_lang_v1')).toBe('fil');

    service.toggle();
    expect(service.lang()).toBe('en');
  });
});
