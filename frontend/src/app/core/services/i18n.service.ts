import { Injectable, signal } from '@angular/core';

export type AppLanguage = 'en' | 'fil';

const LANG_STORAGE_KEY = 'bahaguard_lang_v1';

const DICTIONARY: Record<AppLanguage, Record<string, string>> = {
  en: {
    subtitle: 'Live Multi-Hazard & Verified Incident Intelligence',
    alertsOn: 'Alerts On',
    alerts: 'Alerts',
    feed: 'Feed',
    hotlines: 'Hotlines',
    sync: 'Sync',
    radarOn: 'Radar On',
    radar: 'Radar',
    sheltersOn: 'Shelters On',
    shelters: 'Shelters',
    places: 'Places',
    route: 'Route',
    analytics: 'Stats',
    auditor: 'Auditor',
    goBag: 'Go-Bag',
    reportIncident: 'Report Incident',
    offlineBanner: 'Offline Mode — Showing cached alerts, Go-Bag checklist & emergency hotlines.',
    checklistTitle: 'Philippine Disaster Go-Bag & Readiness Checklist',
    checklistSubtitle: 'Saved offline on your device for brownouts and typhoons'
  },
  fil: {
    subtitle: 'Live na Impormasyon sa Baha, Sunog, Landslide at Lindol',
    alertsOn: 'Naka-On',
    alerts: 'Alerto',
    feed: 'Balita',
    hotlines: 'Hotline',
    sync: 'I-sync',
    radarOn: 'Radar On',
    radar: 'Ulan',
    sheltersOn: 'Shelter On',
    shelters: 'Evac',
    places: 'Lugar Ko',
    route: 'Ruta',
    analytics: 'Datos',
    auditor: 'Suri',
    goBag: 'Go-Bag',
    reportIncident: 'Mag-ulat',
    offlineBanner: 'Offline Mode — Makikita pa rin ang naka-save na alerto, Go-Bag checklist at mga hotline.',
    checklistTitle: 'Checklist ng Go-Bag at Kahandaan sa Sakuna',
    checklistSubtitle: 'Naka-save offline sa iyong device kahit walang kuryente o internet'
  }
};

@Injectable({
  providedIn: 'root'
})
export class I18nService {
  public readonly lang = signal<AppLanguage>(this.loadInitialLang());

  toggle(): void {
    const next: AppLanguage = this.lang() === 'en' ? 'fil' : 'en';
    this.lang.set(next);
    if (typeof window !== 'undefined' && window.localStorage) {
      try {
        window.localStorage.setItem(LANG_STORAGE_KEY, next);
      } catch {
        // Ignore storage errors
      }
    }
  }

  t(key: string): string {
    return DICTIONARY[this.lang()][key] ?? DICTIONARY.en[key] ?? key;
  }

  private loadInitialLang(): AppLanguage {
    if (typeof window !== 'undefined' && window.localStorage) {
      const saved = window.localStorage.getItem(LANG_STORAGE_KEY);
      if (saved === 'fil' || saved === 'en') return saved;
    }
    return 'en';
  }
}
