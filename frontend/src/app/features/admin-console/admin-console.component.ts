import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  OnInit,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import {
  FloodReport,
  NewsIngestionResult,
  SystemHealthTelemetry
} from '../../core/models/flood-report.model';
import { FloodApiService } from '../../core/services/flood-api.service';

const ADMIN_KEY_STORAGE = 'bahaguard_admin_key_session';

@Component({
  selector: 'app-admin-console',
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
            <h1 class="text-base sm:text-lg font-extrabold tracking-tight text-white">🛡️ Admin &amp; Operations Console</h1>
            <p class="text-[11px] text-slate-400">Live system telemetry, accredited RSS ingestion control, and incident moderation</p>
          </div>
        </div>
        <button
          type="button"
          (click)="refreshTelemetry()"
          class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-cyan-300 border border-slate-700"
        >
          🔄 Refresh
        </button>
      </header>

      <main class="flex-1 max-w-6xl w-full mx-auto p-4 space-y-5">
        <!-- Health Telemetry Cards -->
        <section class="grid grid-cols-2 lg:grid-cols-4 gap-3">
          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
            <div class="text-[11px] text-slate-400 font-semibold uppercase">API Status</div>
            <div class="text-lg font-extrabold mt-1 text-emerald-400">
              {{ health()?.status || 'Checking...' }}
            </div>
            <div class="text-[11px] text-slate-500 mt-1">
              DB: {{ health()?.database?.connected ? 'Connected' : 'Standby / Offline' }}
            </div>
          </div>

          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
            <div class="text-[11px] text-slate-400 font-semibold uppercase">Active Incidents</div>
            <div class="text-lg font-extrabold mt-1 text-cyan-300">
              {{ health()?.database?.activeReports ?? 0 }}
            </div>
            <div class="text-[11px] text-slate-500 mt-1">Nationwide live pins</div>
          </div>

          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
            <div class="text-[11px] text-slate-400 font-semibold uppercase">Gemini AI</div>
            <div class="text-lg font-extrabold mt-1" [class.text-emerald-400]="health()?.gemini?.configured" [class.text-amber-400]="!health()?.gemini?.configured">
              {{ health()?.gemini?.configured ? 'Configured' : 'Fallback Mode' }}
            </div>
            <div class="text-[11px] text-slate-500 mt-1">{{ health()?.gemini?.model || 'Local Taglish NLP' }}</div>
          </div>

          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4">
            <div class="text-[11px] text-slate-400 font-semibold uppercase">Admin Auth</div>
            <div class="text-lg font-extrabold mt-1" [class.text-emerald-400]="health()?.adminAuthConfigured" [class.text-amber-400]="!health()?.adminAuthConfigured">
              {{ health()?.adminAuthConfigured ? 'Protected' : 'Dev Open' }}
            </div>
            <div class="text-[11px] text-slate-500 mt-1">X-Admin-Api-Key header</div>
          </div>
        </section>

        <!-- Admin Key Auth Bar -->
        <section class="rounded-2xl bg-slate-900 border border-slate-800 p-4 flex flex-col sm:flex-row items-stretch sm:items-center gap-3">
          <div class="flex-1">
            <label class="text-xs font-semibold text-slate-300 block mb-1">Admin API Key (stored in session only)</label>
            <input
              type="password"
              [value]="adminKey()"
              (input)="adminKey.set($any($event.target).value)"
              placeholder="Enter X-Admin-Api-Key to unlock moderation & ingestion..."
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-xs text-white placeholder-slate-500"
            />
          </div>
          <div class="flex items-center gap-2 sm:pt-5">
            <button
              type="button"
              (click)="unlockConsole()"
              class="px-4 py-2 rounded-xl bg-cyan-600 hover:bg-cyan-500 text-xs font-bold text-white"
            >
              🔓 Connect &amp; Load Reports
            </button>
            @if (adminKey()) {
              <button
                type="button"
                (click)="clearKey()"
                class="px-3 py-2 rounded-xl bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-300 border border-slate-700"
              >
                Clear
              </button>
            }
          </div>
        </section>

        @if (statusMessage()) {
          <div class="p-3 rounded-xl bg-slate-900 border border-cyan-700 text-xs text-cyan-200">
            {{ statusMessage() }}
          </div>
        }

        <!-- Operations Grid -->
        <section class="grid grid-cols-1 lg:grid-cols-2 gap-4">
          <!-- RSS Ingestion Trigger -->
          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
            <h2 class="text-sm font-bold text-white">📰 Accredited News &amp; Agency Ingestion</h2>
            <p class="text-xs text-slate-400">
              Poll official PH agencies (PAGASA, MMDA, BFP, PHIVOLCS, NDRRMC) and accredited news feeds immediately.
            </p>
            <button
              type="button"
              (click)="triggerRssIngestion()"
              [disabled]="isIngesting()"
              class="px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-500 disabled:opacity-50 text-xs font-bold text-white"
            >
              {{ isIngesting() ? 'Polling Accredited Feeds...' : '▶ Run Ingestion Cycle Now' }}
            </button>
            @if (lastIngestion(); as ing) {
              <div class="p-3 rounded-xl bg-slate-950 border border-slate-800 text-xs text-slate-300 space-y-1">
                <div>Polled: <b>{{ ing.totalItemsPolled }}</b> · Created: <b class="text-emerald-400">{{ ing.newReportsCreated }}</b> · Merged: <b class="text-cyan-400">{{ ing.duplicatesMerged }}</b></div>
                <div class="text-[11px] text-slate-500">Skipped non-incident: {{ ing.itemsSkippedNonFlood }} · Already ingested: {{ ing.itemsSkippedAlreadyIngested ?? 0 }}</div>
              </div>
            }
          </div>

          <!-- Manual Bulletin Ingest -->
          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
            <h2 class="text-sm font-bold text-white">📢 Direct Official Bulletin Ingest</h2>
            <input
              type="text"
              [value]="bulletinSource()"
              (input)="bulletinSource.set($any($event.target).value)"
              placeholder="Source (e.g., MMDA Advisory, BFP NCR)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-xs text-white"
            />
            <textarea
              rows="2"
              [value]="bulletinText()"
              (input)="bulletinText.set($any($event.target).value)"
              placeholder="Paste official alert text (e.g., MMDA: Waist-deep flood at España cor. Antipolo, not passable to light vehicles)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-xs text-white"
            ></textarea>
            <button
              type="button"
              (click)="submitManualBulletin()"
              [disabled]="!bulletinText().trim() || isSubmittingBulletin()"
              class="px-4 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-500 disabled:opacity-50 text-xs font-bold text-white"
            >
              {{ isSubmittingBulletin() ? 'Analyzing...' : '⚡ Ingest Bulletin' }}
            </button>
          </div>
        </section>

        <!-- Active Reports Moderation Table -->
        <section class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3">
          <div class="flex items-center justify-between">
            <h2 class="text-sm font-bold text-white">📋 Active Incidents Moderation ({{ activeReports().length }})</h2>
            <button
              type="button"
              (click)="loadActiveReports()"
              class="text-xs text-cyan-400 hover:text-cyan-300 font-semibold"
            >
              Reload Table
            </button>
          </div>

          @if (activeReports().length === 0) {
            <p class="text-xs text-slate-400 py-4 text-center">
              No active reports loaded. Enter your Admin API Key (if configured) and click "Connect &amp; Load Reports".
            </p>
          } @else {
            <div class="overflow-x-auto">
              <table class="w-full text-left text-xs border-collapse">
                <thead>
                  <tr class="border-b border-slate-800 text-slate-400">
                    <th class="py-2 pr-3">Hazard</th>
                    <th class="py-2 pr-3">Location</th>
                    <th class="py-2 pr-3">Source Tier</th>
                    <th class="py-2 pr-3">Description</th>
                    <th class="py-2 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  @for (r of activeReports(); track r.id) {
                    <tr class="border-b border-slate-800/60 hover:bg-slate-800/40">
                      <td class="py-2.5 pr-3 font-bold whitespace-nowrap">
                        {{ r.hazardType || 'Flood' }}
                        @if (r.isTrending) {
                          <span class="ml-1 text-orange-400">🔥</span>
                        }
                      </td>
                      <td class="py-2.5 pr-3">
                        <div class="font-semibold text-slate-200">{{ r.extractedLocationName || r.city }}</div>
                        <div class="text-[10px] text-slate-500">{{ r.city }}</div>
                      </td>
                      <td class="py-2.5 pr-3 whitespace-nowrap">
                        <span class="px-2 py-0.5 rounded-full bg-slate-800 text-[10px] text-slate-300">
                          {{ r.sourceTier || 'CitizenReport' }}
                        </span>
                      </td>
                      <td class="py-2.5 pr-3 max-w-xs truncate text-slate-300">{{ r.rawDescription }}</td>
                      <td class="py-2.5 text-right whitespace-nowrap space-x-1.5">
                        <button
                          type="button"
                          (click)="markReceding(r.id)"
                          class="px-2.5 py-1 rounded-lg bg-emerald-800/80 hover:bg-emerald-700 text-[11px] font-semibold text-emerald-100"
                        >
                          ✅ Resolve
                        </button>
                        <button
                          type="button"
                          (click)="dismissReport(r.id)"
                          class="px-2.5 py-1 rounded-lg bg-rose-800/80 hover:bg-rose-700 text-[11px] font-semibold text-rose-100"
                        >
                          🗑️ Dismiss
                        </button>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </section>
      </main>
    </div>
  `
})
export class AdminConsoleComponent implements OnInit {
  private readonly apiService = inject(FloodApiService);
  private readonly destroyRef = inject(DestroyRef);

  public readonly adminKey = signal(
    typeof window !== 'undefined' ? window.sessionStorage.getItem(ADMIN_KEY_STORAGE) || '' : ''
  );
  public readonly health = signal<SystemHealthTelemetry | null>(null);
  public readonly activeReports = signal<FloodReport[]>([]);
  public readonly statusMessage = signal<string | null>(null);
  public readonly isIngesting = signal(false);
  public readonly lastIngestion = signal<NewsIngestionResult | null>(null);
  public readonly bulletinSource = signal('MMDA Advisory');
  public readonly bulletinText = signal('');
  public readonly isSubmittingBulletin = signal(false);

  ngOnInit(): void {
    this.refreshTelemetry();
    if (this.adminKey()) {
      this.loadActiveReports();
    }
  }

  public refreshTelemetry(): void {
    this.apiService
      .getSystemHealth()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (h) => this.health.set(h),
        error: () => this.statusMessage.set('Unable to reach /api/health endpoint.')
      });
  }

  public unlockConsole(): void {
    if (typeof window !== 'undefined') {
      window.sessionStorage.setItem(ADMIN_KEY_STORAGE, this.adminKey());
    }
    this.loadActiveReports();
  }

  public clearKey(): void {
    this.adminKey.set('');
    if (typeof window !== 'undefined') {
      window.sessionStorage.removeItem(ADMIN_KEY_STORAGE);
    }
    this.activeReports.set([]);
  }

  public loadActiveReports(): void {
    this.apiService
      .getActiveReportsAdmin(this.adminKey())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (reports) => {
          this.activeReports.set(reports);
          this.statusMessage.set(`Loaded ${reports.length} active report(s).`);
        },
        error: (err) => {
          this.statusMessage.set(
            err?.status === 401
              ? 'Unauthorized: Invalid or missing X-Admin-Api-Key.'
              : 'Failed to load active reports.'
          );
        }
      });
  }

  public triggerRssIngestion(): void {
    this.isIngesting.set(true);
    this.apiService
      .ingestNewsAlerts(this.adminKey())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.lastIngestion.set(res);
          this.isIngesting.set(false);
          this.statusMessage.set(`Ingestion complete: ${res.newReportsCreated} created, ${res.duplicatesMerged} merged.`);
          this.loadActiveReports();
          this.refreshTelemetry();
        },
        error: (err) => {
          this.isIngesting.set(false);
          this.statusMessage.set(
            err?.status === 401 ? 'Unauthorized: Invalid X-Admin-Api-Key.' : 'RSS ingestion failed.'
          );
        }
      });
  }

  public submitManualBulletin(): void {
    const text = this.bulletinText().trim();
    if (!text) return;
    this.isSubmittingBulletin.set(true);
    this.apiService
      .ingestDirectAlert(text, this.bulletinSource().trim() || 'Official Advisory', this.adminKey())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (report) => {
          this.isSubmittingBulletin.set(false);
          this.bulletinText.set('');
          this.statusMessage.set(`Ingested bulletin: ${report.hazardType || 'Incident'} at ${report.extractedLocationName || report.city}.`);
          this.loadActiveReports();
        },
        error: (err) => {
          this.isSubmittingBulletin.set(false);
          this.statusMessage.set(
            err?.status === 401
              ? 'Unauthorized: Invalid X-Admin-Api-Key.'
              : 'Bulletin was rejected or could not be classified as an active incident.'
          );
        }
      });
  }

  public markReceding(id: string): void {
    this.apiService
      .confirmReport(id, { stillFlooded: false, reporterAlias: 'Admin' })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.activeReports.update((list) => list.filter((r) => r.id !== id));
          this.statusMessage.set('Report marked as Receding/Resolved.');
        },
        error: () => this.statusMessage.set('Failed to update report status.')
      });
  }

  public dismissReport(id: string): void {
    this.apiService
      .dismissReportAdmin(id, this.adminKey())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.activeReports.update((list) => list.filter((r) => r.id !== id));
          this.statusMessage.set('Report dismissed.');
        },
        error: (err) =>
          this.statusMessage.set(
            err?.status === 401 ? 'Unauthorized: Invalid X-Admin-Api-Key.' : 'Failed to dismiss report.'
          )
      });
  }
}
