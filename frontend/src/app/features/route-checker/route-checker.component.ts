import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import * as L from 'leaflet';
import { LocationSearchResult, RouteCheckResponse, RouteCoordinate } from '../../core/models/flood-report.model';
import { FloodApiService } from '../../core/services/flood-api.service';
import { GeolocationService } from '../../core/services/geolocation.service';

interface RoutePoint {
  label: string;
  lat: number;
  lng: number;
}

@Component({
  selector: 'app-route-checker',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-screen bg-slate-950 text-slate-100 flex flex-col">
      <!-- Top Bar -->
      <header class="border-b border-slate-800 bg-slate-900/90 backdrop-blur px-4 py-3 flex items-center justify-between gap-3">
        <div class="flex items-center gap-3">
          <a routerLink="/" class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-200 border border-slate-700">
            ← Live Map
          </a>
          <div>
            <h1 class="text-base sm:text-lg font-extrabold tracking-tight text-white">🛣️ Commuter Safe Route Checker</h1>
            <p class="text-[11px] text-slate-400">Scan any Philippine corridor for active Flood, Fire, Landslide, Earthquake &amp; Roadblock hazards</p>
          </div>
        </div>
        <div class="flex items-center gap-2">
          <a routerLink="/audit" class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-cyan-300 border border-slate-700">
            🏠 Risk Audit
          </a>
          <a routerLink="/admin" class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-300 border border-slate-700">
            🛡️ Admin
          </a>
        </div>
      </header>

      <main class="flex-1 max-w-6xl w-full mx-auto p-4 grid grid-cols-1 lg:grid-cols-12 gap-4">
        <!-- Left Panel: Route Form & Results -->
        <section class="lg:col-span-5 space-y-4">
          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-4">
            <h2 class="text-sm font-bold text-slate-200">1. Select Route Corridor</h2>

            <!-- Start Input -->
            <div class="space-y-1.5 relative">
              <div class="flex items-center justify-between">
                <label class="text-xs font-semibold text-slate-300">Start Location</label>
                <button
                  type="button"
                  (click)="useCurrentGpsForStart()"
                  class="text-[11px] text-cyan-400 hover:text-cyan-300 font-semibold"
                >
                  📍 Use My GPS
                </button>
              </div>
              <input
                type="text"
                [value]="startQuery()"
                (input)="onSearchInput('start', $any($event.target).value)"
                placeholder="e.g. España Blvd, Manila"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-cyan-500"
              />
              @if (startResults().length > 0) {
                <div class="absolute z-30 left-0 right-0 mt-1 rounded-xl bg-slate-900 border border-slate-700 shadow-2xl overflow-hidden">
                  @for (loc of startResults(); track loc.displayName) {
                    <button
                      type="button"
                      (click)="selectPoint('start', loc)"
                      class="w-full text-left px-3 py-2 hover:bg-slate-800 text-xs text-slate-200 border-b border-slate-800 last:border-b-0"
                    >
                      <div class="font-semibold">{{ loc.displayName }}</div>
                      <div class="text-[10px] text-slate-400">{{ loc.city }}</div>
                    </button>
                  }
                </div>
              }
              @if (startPoint(); as sp) {
                <div class="text-[11px] text-emerald-400">✓ {{ sp.label }} ({{ sp.lat.toFixed(4) }}, {{ sp.lng.toFixed(4) }})</div>
              }
            </div>

            <!-- Destination Input -->
            <div class="space-y-1.5 relative">
              <label class="text-xs font-semibold text-slate-300">Destination</label>
              <input
                type="text"
                [value]="endQuery()"
                (input)="onSearchInput('end', $any($event.target).value)"
                placeholder="e.g. Ayala Ave, Makati or SM North EDSA"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-cyan-500"
              />
              @if (endResults().length > 0) {
                <div class="absolute z-30 left-0 right-0 mt-1 rounded-xl bg-slate-900 border border-slate-700 shadow-2xl overflow-hidden">
                  @for (loc of endResults(); track loc.displayName) {
                    <button
                      type="button"
                      (click)="selectPoint('end', loc)"
                      class="w-full text-left px-3 py-2 hover:bg-slate-800 text-xs text-slate-200 border-b border-slate-800 last:border-b-0"
                    >
                      <div class="font-semibold">{{ loc.displayName }}</div>
                      <div class="text-[10px] text-slate-400">{{ loc.city }}</div>
                    </button>
                  }
                </div>
              }
              @if (endPoint(); as ep) {
                <div class="text-[11px] text-emerald-400">✓ {{ ep.label }} ({{ ep.lat.toFixed(4) }}, {{ ep.lng.toFixed(4) }})</div>
              }
            </div>

            <!-- Quick Presets -->
            <div class="flex flex-wrap gap-1.5">
              @for (preset of routePresets; track preset.label) {
                <button
                  type="button"
                  (click)="applyPreset(preset)"
                  class="px-2.5 py-1 rounded-full bg-slate-800 hover:bg-slate-700 text-[11px] text-slate-300 border border-slate-700"
                >
                  {{ preset.label }}
                </button>
              }
            </div>

            <!-- Vehicle & Buffer -->
            <div class="grid grid-cols-2 gap-3">
              <div>
                <label class="text-xs font-semibold text-slate-300 block mb-1">Vehicle Type</label>
                <select
                  [value]="vehicleType()"
                  (change)="vehicleType.set($any($event.target).value)"
                  class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-xs text-white"
                >
                  <option value="Motorcycle">🏍️ Motorcycle</option>
                  <option value="Sedan">🚗 Sedan</option>
                  <option value="SUV">🚙 SUV / Jeepney</option>
                  <option value="Truck">🚛 Truck</option>
                </select>
              </div>
              <div>
                <label class="text-xs font-semibold text-slate-300 block mb-1">Scan Buffer ({{ bufferMeters() }}m)</label>
                <input
                  type="range"
                  min="250"
                  max="2000"
                  step="250"
                  [value]="bufferMeters()"
                  (input)="bufferMeters.set(+$any($event.target).value)"
                  class="w-full accent-cyan-500 mt-2"
                />
              </div>
            </div>

            <button
              type="button"
              (click)="runRouteCheck()"
              [disabled]="!startPoint() || !endPoint() || isChecking()"
              class="w-full py-2.5 rounded-xl bg-cyan-600 hover:bg-cyan-500 disabled:opacity-50 text-white font-bold text-sm transition"
            >
              {{ isChecking() ? 'Scanning Corridor...' : '🔍 Check Corridor Safety' }}
            </button>

            @if (errorMessage()) {
              <div class="p-3 rounded-xl bg-rose-950/70 border border-rose-700 text-xs text-rose-200">
                {{ errorMessage() }}
              </div>
            }
          </div>

          <!-- Verdict Card -->
          @if (result(); as res) {
            <div
              class="rounded-2xl border p-4 space-y-3"
              [class.bg-emerald-950/60]="res.riskLevel === 'Safe'"
              [class.border-emerald-600]="res.riskLevel === 'Safe'"
              [class.bg-amber-950/60]="res.riskLevel === 'Caution'"
              [class.border-amber-500]="res.riskLevel === 'Caution'"
              [class.bg-rose-950/70]="res.riskLevel === 'Avoid'"
              [class.border-rose-500]="res.riskLevel === 'Avoid'"
            >
              <div class="flex items-center justify-between">
                <span class="text-base font-extrabold">
                  @if (res.riskLevel === 'Safe') { ✅ SAFE CORRIDOR }
                  @else if (res.riskLevel === 'Caution') { ⚠️ PROCEED WITH CAUTION }
                  @else { 🛑 AVOID / REROUTE }
                </span>
                <span class="text-xs font-semibold px-2.5 py-0.5 rounded-full bg-slate-900/80 text-slate-200">
                  {{ res.routeDistanceKm }} km
                </span>
              </div>
              <p class="text-xs text-slate-200">{{ res.summary }}</p>

              @if (res.hazards.length > 0) {
                <div class="space-y-2 max-h-64 overflow-y-auto pr-1">
                  @for (h of res.hazards; track h.report.id) {
                    <div class="p-3 rounded-xl bg-slate-900/90 border border-slate-700 text-xs space-y-1">
                      <div class="flex items-center justify-between gap-2">
                        <span class="font-bold text-white">
                          {{ h.report.hazardType || 'Flood' }} · {{ h.report.extractedLocationName || h.report.city }}
                        </span>
                        <span
                          class="px-2 py-0.5 rounded-full text-[10px] font-bold"
                          [class.bg-rose-600]="h.isBlocking"
                          [class.bg-amber-600]="!h.isBlocking"
                        >
                          {{ h.isBlocking ? 'BLOCKING' : 'NEARBY' }} · {{ h.distanceToRouteMeters }}m
                        </span>
                      </div>
                      <p class="text-slate-300">{{ h.reason }}</p>
                    </div>
                  }
                </div>
              }
            </div>
          }
        </section>

        <!-- Right Panel: Route Map -->
        <section class="lg:col-span-7 rounded-2xl overflow-hidden border border-slate-800 bg-slate-900 min-h-[420px] relative">
          <div #routeMapContainer class="w-full h-full min-h-[420px]"></div>
        </section>
      </main>
    </div>
  `
})
export class RouteCheckerComponent implements AfterViewInit {
  private readonly mapContainer = viewChild.required<ElementRef<HTMLDivElement>>('routeMapContainer');
  private readonly apiService = inject(FloodApiService);
  private readonly geoService = inject(GeolocationService);
  private readonly destroyRef = inject(DestroyRef);

  private map: L.Map | null = null;
  private overlayLayer: L.LayerGroup | null = null;
  private searchTimers: Record<'start' | 'end', ReturnType<typeof setTimeout> | null> = {
    start: null,
    end: null
  };

  public readonly startQuery = signal('');
  public readonly endQuery = signal('');
  public readonly startResults = signal<LocationSearchResult[]>([]);
  public readonly endResults = signal<LocationSearchResult[]>([]);
  public readonly startPoint = signal<RoutePoint | null>(null);
  public readonly endPoint = signal<RoutePoint | null>(null);
  public readonly vehicleType = signal('Sedan');
  public readonly bufferMeters = signal(500);
  public readonly isChecking = signal(false);
  public readonly errorMessage = signal<string | null>(null);
  public readonly result = signal<RouteCheckResponse | null>(null);

  public readonly routePresets = [
    {
      label: 'España → Makati CBD',
      start: { label: 'España Blvd, Manila', lat: 14.6091, lng: 120.9896 },
      end: { label: 'Ayala Ave, Makati', lat: 14.5547, lng: 121.0244 }
    },
    {
      label: 'Marikina → Ortigas',
      start: { label: 'Marikina Riverbanks', lat: 14.6316, lng: 121.0807 },
      end: { label: 'Ortigas Center, Pasig', lat: 14.5869, lng: 121.0614 }
    },
    {
      label: 'Cebu City → Mandaue',
      start: { label: 'Cebu City Center', lat: 10.3157, lng: 123.8854 },
      end: { label: 'Mandaue City', lat: 10.3236, lng: 123.9223 }
    }
  ];

  ngAfterViewInit(): void {
    this.map = L.map(this.mapContainer().nativeElement, {
      center: [14.5995, 120.9842],
      zoom: 12
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '© OpenStreetMap contributors'
    }).addTo(this.map);

    this.overlayLayer = L.layerGroup().addTo(this.map);

    this.destroyRef.onDestroy(() => {
      if (this.searchTimers.start) clearTimeout(this.searchTimers.start);
      if (this.searchTimers.end) clearTimeout(this.searchTimers.end);
      if (this.map) {
        this.map.remove();
        this.map = null;
      }
    });
  }

  public useCurrentGpsForStart(): void {
    this.geoService.requestCurrentPosition();
    const coords = this.geoService.currentCoords();
    this.startPoint.set({ label: 'My Current GPS', lat: coords.lat, lng: coords.lng });
    this.startQuery.set('My Current GPS');
    this.startResults.set([]);
  }

  public applyPreset(preset: { start: RoutePoint; end: RoutePoint }): void {
    this.startPoint.set(preset.start);
    this.endPoint.set(preset.end);
    this.startQuery.set(preset.start.label);
    this.endQuery.set(preset.end.label);
    this.startResults.set([]);
    this.endResults.set([]);
    this.runRouteCheck();
  }

  public onSearchInput(which: 'start' | 'end', value: string): void {
    if (which === 'start') {
      this.startQuery.set(value);
    } else {
      this.endQuery.set(value);
    }

    if (this.searchTimers[which]) {
      clearTimeout(this.searchTimers[which]!);
    }

    const trimmed = value.trim();
    if (trimmed.length < 2) {
      if (which === 'start') this.startResults.set([]);
      else this.endResults.set([]);
      return;
    }

    this.searchTimers[which] = setTimeout(() => {
      this.apiService
        .searchLocations(trimmed, 5)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (items) => {
            if (which === 'start') this.startResults.set(items);
            else this.endResults.set(items);
          },
          error: () => {
            if (which === 'start') this.startResults.set([]);
            else this.endResults.set([]);
          }
        });
    }, 300);
  }

  public selectPoint(which: 'start' | 'end', loc: LocationSearchResult): void {
    const pt: RoutePoint = { label: loc.displayName, lat: loc.latitude, lng: loc.longitude };
    if (which === 'start') {
      this.startPoint.set(pt);
      this.startQuery.set(loc.displayName);
      this.startResults.set([]);
    } else {
      this.endPoint.set(pt);
      this.endQuery.set(loc.displayName);
      this.endResults.set([]);
    }
  }

  public readonly routingMode = signal<'OSRM Road Route' | 'Direct Corridor'>('OSRM Road Route');

  public async runRouteCheck(): Promise<void> {
    const start = this.startPoint();
    const end = this.endPoint();
    if (!start || !end) return;

    this.isChecking.set(true);
    this.errorMessage.set(null);

    const roadLatLngs = await this.fetchOsrmRoadGeometry(start, end);
    const waypoints: RouteCoordinate[] = this.downsampleWaypoints(roadLatLngs, 60).map(([lat, lng]) => ({
      latitude: lat,
      longitude: lng
    }));

    this.apiService
      .checkRoute({
        startLatitude: start.lat,
        startLongitude: start.lng,
        endLatitude: end.lat,
        endLongitude: end.lng,
        vehicleType: this.vehicleType(),
        bufferMeters: this.bufferMeters(),
        waypoints
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.result.set(res);
          this.isChecking.set(false);
          this.renderRouteOnMap(start, end, roadLatLngs, res);
        },
        error: () => {
          this.errorMessage.set('Could not check corridor right now. Please try again.');
          this.isChecking.set(false);
        }
      });
  }

  private async fetchOsrmRoadGeometry(start: RoutePoint, end: RoutePoint): Promise<[number, number][]> {
    const fallback: [number, number][] = [
      [start.lat, start.lng],
      [end.lat, end.lng]
    ];

    try {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 5000);
      const url = `https://router.project-osrm.org/route/v1/driving/${start.lng},${start.lat};${end.lng},${end.lat}?overview=full&geometries=geojson`;
      const response = await fetch(url, { signal: controller.signal });
      clearTimeout(timeout);

      if (!response.ok) {
        this.routingMode.set('Direct Corridor');
        return fallback;
      }

      const data = await response.json();
      const coords: [number, number][] | undefined = data?.routes?.[0]?.geometry?.coordinates;
      if (!Array.isArray(coords) || coords.length < 2) {
        this.routingMode.set('Direct Corridor');
        return fallback;
      }

      this.routingMode.set('OSRM Road Route');
      // GeoJSON uses [lng, lat]; Leaflet uses [lat, lng]
      return coords.map(([lng, lat]) => [lat, lng]);
    } catch {
      this.routingMode.set('Direct Corridor');
      return fallback;
    }
  }

  private downsampleWaypoints(points: [number, number][], maxPoints: number): [number, number][] {
    if (points.length <= maxPoints) return points;
    const step = (points.length - 1) / (maxPoints - 1);
    const sampled: [number, number][] = [];
    for (let i = 0; i < maxPoints; i++) {
      sampled.push(points[Math.round(i * step)]);
    }
    return sampled;
  }

  private renderRouteOnMap(
    start: RoutePoint,
    end: RoutePoint,
    roadLatLngs: [number, number][],
    res: RouteCheckResponse
  ): void {
    if (!this.map || !this.overlayLayer) return;
    this.overlayLayer.clearLayers();

    const lineColor = res.riskLevel === 'Avoid' ? '#f43f5e' : res.riskLevel === 'Caution' ? '#f59e0b' : '#10b981';

    const polyline = L.polyline(roadLatLngs, {
      color: lineColor,
      weight: 5,
      opacity: 0.9,
      dashArray: res.riskLevel === 'Avoid' ? '8,8' : undefined
    }).addTo(this.overlayLayer);

    L.circleMarker([start.lat, start.lng], {
      radius: 8,
      color: '#ffffff',
      fillColor: '#06b6d4',
      fillOpacity: 1
    })
      .bindPopup(`<b>Start:</b> ${this.escapeHtml(start.label)}<br/><small>${this.escapeHtml(this.routingMode())}</small>`)
      .addTo(this.overlayLayer);

    L.circleMarker([end.lat, end.lng], {
      radius: 8,
      color: '#ffffff',
      fillColor: '#8b5cf6',
      fillOpacity: 1
    })
      .bindPopup(`<b>Destination:</b> ${this.escapeHtml(end.label)}`)
      .addTo(this.overlayLayer);

    for (const match of res.hazards) {
      L.circleMarker([match.report.latitude, match.report.longitude], {
        radius: 9,
        color: '#ffffff',
        fillColor: match.isBlocking ? '#e11d48' : '#f59e0b',
        fillOpacity: 0.95
      })
        .bindPopup(
          `<b>${this.escapeHtml(match.report.hazardType || 'Flood')}</b><br/>${this.escapeHtml(match.report.extractedLocationName || match.report.city)}<br/>${this.escapeHtml(match.reason)}`
        )
        .addTo(this.overlayLayer);
    }

    this.map.fitBounds(polyline.getBounds(), { padding: [50, 50] });
  }

  private escapeHtml(text: string | undefined | null): string {
    if (!text) return '';
    return text
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');
  }
}
