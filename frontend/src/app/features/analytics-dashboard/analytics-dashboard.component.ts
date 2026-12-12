import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  OnInit,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { IncidentAnalytics } from '../../core/models/flood-report.model';
import { FloodApiService } from '../../core/services/flood-api.service';

@Component({
  selector: 'app-analytics-dashboard',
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
            <h1 class="text-base sm:text-lg font-extrabold tracking-tight text-white">📊 Nationwide Incident Analytics &amp; Open Data</h1>
            <p class="text-[11px] text-slate-400">Multi-hazard trends, affected Philippine cities, and LGU GeoJSON/CSV exports</p>
          </div>
        </div>

        <div class="flex items-center gap-1.5 no-print">
          <button
            type="button"
            (click)="setWindow(7)"
            [class]="windowDays() === 7 ? 'bg-cyan-600 text-white' : 'bg-slate-800 text-slate-300'"
            class="px-3 py-1.5 rounded-lg text-xs font-bold border border-slate-700"
          >
            7 Days
          </button>
          <button
            type="button"
            (click)="setWindow(30)"
            [class]="windowDays() === 30 ? 'bg-cyan-600 text-white' : 'bg-slate-800 text-slate-300'"
            class="px-3 py-1.5 rounded-lg text-xs font-bold border border-slate-700"
          >
            30 Days
          </button>
          <button
            type="button"
            (click)="printReport()"
            class="px-3 py-1.5 rounded-lg text-xs font-bold bg-emerald-600 hover:bg-emerald-500 text-white"
          >
            🖨️ Print / PDF
          </button>
        </div>
      </header>

      <main class="flex-1 max-w-6xl w-full mx-auto p-4 space-y-5">
        @if (isLoading()) {
          <div class="text-center py-12 text-slate-400 text-sm">Loading nationwide analytics...</div>
        } @else if (analytics(); as data) {
          <!-- KPI Cards -->
          <section class="grid grid-cols-2 lg:grid-cols-4 gap-3">
            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
              <div class="text-[11px] uppercase font-semibold text-slate-400">Incidents ({{ data.windowDays }}d)</div>
              <div class="text-2xl font-extrabold text-white mt-1">{{ data.totalIncidents }}</div>
              <div class="text-[11px] text-slate-500 mt-1">Excludes dismissed spam</div>
            </div>

            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
              <div class="text-[11px] uppercase font-semibold text-slate-400">Active Right Now</div>
              <div class="text-2xl font-extrabold text-cyan-400 mt-1">{{ data.activeIncidents }}</div>
              <div class="text-[11px] text-slate-500 mt-1">Live on nationwide map</div>
            </div>

            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
              <div class="text-[11px] uppercase font-semibold text-slate-400">Verified Sources</div>
              <div class="text-2xl font-extrabold text-emerald-400 mt-1">{{ data.verifiedPercentage }}%</div>
              <div class="text-[11px] text-slate-500 mt-1">Official Agency + Accredited News</div>
            </div>

            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
              <div class="text-[11px] uppercase font-semibold text-slate-400">Top Affected City</div>
              <div class="text-lg font-extrabold text-amber-300 mt-1 truncate">
                {{ data.topCities.length > 0 ? data.topCities[0].city : 'None' }}
              </div>
              <div class="text-[11px] text-slate-500 mt-1">
                {{ data.topCities.length > 0 ? data.topCities[0].count + ' report(s)' : 'All clear' }}
              </div>
            </div>
          </section>

          <!-- Daily Trend Bar Chart -->
          <section class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
            <div class="flex items-center justify-between">
              <h2 class="text-sm font-bold text-white">📈 Daily Incident Volume ({{ data.windowDays }}-Day Trend)</h2>
              <span class="text-[11px] text-slate-400">UTC Dates</span>
            </div>
            <div class="h-44 flex items-end gap-1.5 pt-4 overflow-x-auto">
              @for (day of data.dailyTrend; track day.date) {
                <div class="flex-1 min-w-[26px] flex flex-col items-center gap-1 group">
                  <span class="text-[10px] font-bold text-cyan-300 opacity-80">{{ day.total }}</span>
                  <div
                    class="w-full max-w-[36px] rounded-t-lg bg-gradient-to-t from-cyan-600 to-blue-400 transition-all"
                    [style.height.px]="getBarHeight(day.total)"
                    [title]="day.date + ': ' + day.total + ' total (Flood ' + day.flood + ', Fire ' + day.fire + ', Landslide ' + day.landslide + ')'"
                  ></div>
                  <span class="text-[9px] text-slate-500">{{ day.date.slice(5) }}</span>
                </div>
              }
            </div>
          </section>

          <!-- Hazard Breakdown & Top Cities -->
          <section class="grid grid-cols-1 lg:grid-cols-2 gap-4">
            <!-- Hazard & Source Breakdown -->
            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-4">
              <h2 class="text-sm font-bold text-white">🧭 Hazard Distribution</h2>
              <div class="space-y-2.5">
                @for (h of hazardRows(); track h.key) {
                  <div class="space-y-1">
                    <div class="flex justify-between text-xs">
                      <span class="font-semibold text-slate-200">{{ h.emoji }} {{ h.key }}</span>
                      <span class="text-slate-400 font-bold">{{ h.count }}</span>
                    </div>
                    <div class="h-2 rounded-full bg-slate-800 overflow-hidden">
                      <div
                        class="h-full rounded-full"
                        [class]="h.barClass"
                        [style.width.%]="data.totalIncidents > 0 ? (h.count * 100) / data.totalIncidents : 0"
                      ></div>
                    </div>
                  </div>
                }
              </div>

              <div class="pt-2 border-t border-slate-800 grid grid-cols-3 gap-2 text-center">
                <div class="p-2 rounded-xl bg-slate-950 border border-slate-800">
                  <div class="text-[10px] text-slate-400">🏛️ Official</div>
                  <div class="text-sm font-extrabold text-emerald-400">{{ data.bySourceTier['OfficialAgency'] || 0 }}</div>
                </div>
                <div class="p-2 rounded-xl bg-slate-950 border border-slate-800">
                  <div class="text-[10px] text-slate-400">📰 News</div>
                  <div class="text-sm font-extrabold text-cyan-400">{{ data.bySourceTier['AccreditedNews'] || 0 }}</div>
                </div>
                <div class="p-2 rounded-xl bg-slate-950 border border-slate-800">
                  <div class="text-[10px] text-slate-400">👥 Citizen</div>
                  <div class="text-sm font-extrabold text-amber-400">{{ data.bySourceTier['CitizenReport'] || 0 }}</div>
                </div>
              </div>
            </div>

            <!-- Top Affected Cities -->
            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
              <h2 class="text-sm font-bold text-white">🏙️ Top Affected Philippine Cities</h2>
              @if (data.topCities.length === 0) {
                <p class="text-xs text-slate-400 py-6 text-center">No incidents recorded in this window.</p>
              } @else {
                <div class="space-y-2">
                  @for (c of data.topCities; track c.city) {
                    <div class="flex items-center justify-between px-3 py-2 rounded-xl bg-slate-950 border border-slate-800 text-xs">
                      <span class="font-bold text-slate-200">{{ c.city }}</span>
                      <div class="flex items-center gap-2">
                        @if (c.criticalCount > 0) {
                          <span class="px-2 py-0.5 rounded-full bg-rose-500/20 text-rose-300 text-[10px] font-bold">
                            {{ c.criticalCount }} High/Critical
                          </span>
                        }
                        <span class="px-2 py-0.5 rounded-full bg-slate-800 text-cyan-300 font-bold">
                          {{ c.count }}
                        </span>
                      </div>
                    </div>
                  }
                </div>
              }
            </div>
          </section>

          <!-- Open Data Export & Embed Widget -->
          <section class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
            <h2 class="text-sm font-bold text-white">🌍 Open Data Feeds &amp; LGU Embeddable Map</h2>
            <p class="text-xs text-slate-400">
              Download live active Philippine hazard data in standard GIS/spreadsheet formats or embed the live map directly on barangay/LGU portals.
            </p>
            <div class="flex flex-wrap gap-2">
              <a
                [href]="geoJsonUrl"
                target="_blank"
                rel="noopener"
                class="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-500 text-xs font-bold text-white"
              >
                🗺️ Download GeoJSON (QGIS / ArcGIS)
              </a>
              <a
                [href]="csvUrl"
                target="_blank"
                rel="noopener"
                class="px-3.5 py-2 rounded-xl bg-cyan-600 hover:bg-cyan-500 text-xs font-bold text-white"
              >
                📄 Download CSV (Excel / Sheets)
              </a>
              <button
                type="button"
                (click)="copyEmbedCode()"
                class="px-3.5 py-2 rounded-xl bg-slate-800 hover:bg-slate-700 text-xs font-bold text-slate-200 border border-slate-700"
              >
                {{ embedCopied() ? '✅ Embed Code Copied!' : '📋 Copy Iframe Embed Code' }}
              </button>
            </div>
          </section>
        }
      </main>
    </div>
  `
})
export class AnalyticsDashboardComponent implements OnInit {
  private readonly apiService = inject(FloodApiService);
  private readonly destroyRef = inject(DestroyRef);

  public readonly windowDays = signal<number>(7);
  public readonly isLoading = signal<boolean>(true);
  public readonly analytics = signal<IncidentAnalytics | null>(null);
  public readonly embedCopied = signal<boolean>(false);

  public readonly geoJsonUrl = this.apiService.getGeoJsonExportUrl();
  public readonly csvUrl = this.apiService.getCsvExportUrl();

  public readonly hazardRows = computed(() => {
    const map = this.analytics()?.byHazardType ?? {};
    return [
      { key: 'Flood', emoji: '🌊', count: map['Flood'] || 0, barClass: 'bg-cyan-500' },
      { key: 'Fire', emoji: '🔥', count: map['Fire'] || 0, barClass: 'bg-rose-500' },
      { key: 'Landslide', emoji: '⛰️', count: map['Landslide'] || 0, barClass: 'bg-amber-500' },
      { key: 'Earthquake', emoji: '🌋', count: map['Earthquake'] || 0, barClass: 'bg-purple-500' },
      { key: 'Roadblock', emoji: '🚧', count: map['Roadblock'] || 0, barClass: 'bg-orange-400' }
    ];
  });

  private readonly maxDailyTotal = computed(() => {
    const trend = this.analytics()?.dailyTrend ?? [];
    return Math.max(1, ...trend.map((d) => d.total));
  });

  ngOnInit(): void {
    this.loadAnalytics(7);
  }

  public setWindow(days: number): void {
    this.windowDays.set(days);
    this.loadAnalytics(days);
  }

  public getBarHeight(total: number): number {
    if (total <= 0) return 4;
    return Math.max(8, Math.round((total / this.maxDailyTotal()) * 120));
  }

  public copyEmbedCode(): void {
    const origin = typeof window !== 'undefined' ? window.location.origin : 'https://bahaguard.app';
    const snippet = `<iframe src="${origin}/?embed=1" width="100%" height="560" style="border:0;border-radius:12px;" loading="lazy" title="BahaGuard AI Live PH Hazard Map"></iframe>`;
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(snippet).then(() => {
        this.embedCopied.set(true);
        setTimeout(() => this.embedCopied.set(false), 2500);
      });
    }
  }

  public printReport(): void {
    if (typeof window !== 'undefined') {
      window.print();
    }
  }

  private loadAnalytics(days: number): void {
    this.isLoading.set(true);
    this.apiService
      .getIncidentAnalytics(days)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (data) => {
          this.analytics.set(data);
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false)
      });
  }
}
