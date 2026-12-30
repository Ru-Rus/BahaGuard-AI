import { Injectable, signal } from '@angular/core';
import { FloodReport, WatchedPlace } from '../models/flood-report.model';

const STORAGE_KEY = 'bahaguard_watched_places_v1';

@Injectable({
  providedIn: 'root'
})
export class WatchlistService {
  public readonly places = signal<WatchedPlace[]>(this.loadFromStorage());

  addPlace(place: Omit<WatchedPlace, 'id'>): WatchedPlace {
    const created: WatchedPlace = {
      ...place,
      id: typeof crypto !== 'undefined' && 'randomUUID' in crypto
        ? crypto.randomUUID()
        : `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
    };
    const updated = [...this.places(), created];
    this.places.set(updated);
    this.saveToStorage(updated);
    return created;
  }

  removePlace(id: string): void {
    const updated = this.places().filter((p) => p.id !== id);
    this.places.set(updated);
    this.saveToStorage(updated);
  }

  findMatchingPlaces(lat: number, lng: number): WatchedPlace[] {
    return this.places().filter((p) =>
      this.haversineMeters(lat, lng, p.latitude, p.longitude) <= p.radiusMeters
    );
  }

  countActiveIncidentsNear(place: WatchedPlace, reports: FloodReport[]): number {
    return reports.filter((r) =>
      this.haversineMeters(r.latitude, r.longitude, place.latitude, place.longitude) <= place.radiusMeters
    ).length;
  }

  private haversineMeters(lat1: number, lon1: number, lat2: number, lon2: number): number {
    const R = 6371000;
    const dLat = ((lat2 - lat1) * Math.PI) / 180;
    const dLon = ((lon2 - lon1) * Math.PI) / 180;
    const a =
      Math.sin(dLat / 2) * Math.sin(dLat / 2) +
      Math.cos((lat1 * Math.PI) / 180) *
        Math.cos((lat2 * Math.PI) / 180) *
        Math.sin(dLon / 2) *
        Math.sin(dLon / 2);
    const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
    return R * c;
  }

  private loadFromStorage(): WatchedPlace[] {
    if (typeof window === 'undefined' || !window.localStorage) {
      return [];
    }
    try {
      const raw = window.localStorage.getItem(STORAGE_KEY);
      if (!raw) return [];
      const parsed = JSON.parse(raw);
      return Array.isArray(parsed) ? parsed : [];
    } catch {
      return [];
    }
  }

  private saveToStorage(places: WatchedPlace[]): void {
    if (typeof window === 'undefined' || !window.localStorage) {
      return;
    }
    try {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(places));
    } catch {
      // Ignore storage quota errors
    }
  }
}
